-- Borrado completo de una empresa (2026-12-18, ver docs/DECISIONS.md "Borrado de empresas" y
-- docs/03-modulos/administracion-sistema.md). Lo usa la pantalla Administracion del sistema >
-- Empresas > Eliminar (solo superadministrador).
--
-- Por que funciones SECURITY DEFINER y no GRANT DELETE tabla por tabla:
--   - La base no tiene claves foraneas hacia empresas: borrar "en cascada" no existe, hay que borrar
--     explicitamente en cada una de las ~91 tablas con columna idempresa.
--   - Las funciones arman la lista de tablas EN EL MOMENTO desde el catalogo (toda tabla con columna
--     idempresa), asi una tabla nueva que se agregue despues entra sola, sin acordarse de darle permisos.
--   - Corren como el dueno de las tablas (carnisys_admin, sin FORCE RLS: RLS no lo filtra) y solo las
--     puede ejecutar carnisys_sysadmin_bypass (el rol del modulo de superadministracion).
--   - Las reglas duras (nunca la empresa 0, ni la empresa propia, ni una empresa con un
--     superadministrador, y una empresa real solo desactivada y con copia reciente) estan ADENTRO de
--     la funcion: ningun camino (pantalla, script, otra sesion) puede saltearlas.
--
-- Cada DELETE lleva WHERE idempresa = <id> explicito: las filas con idempresa = 0 son datos compartidos
-- por todas las empresas y no se tocan nunca.
--
-- Fuera de alcance a proposito: certificados_arca_cuit (va por CUIT, puede compartirse), los archivos
-- .pfx en disco (AFIP/<cuit>/) y mp_webhook_eventos (sin empresa). Se dejan como estan.
--
-- Idempotente. Correr conectado a 'carnisys' con el rol carnisys_admin (dueno de las tablas).
-- Va ANTES que el codigo nuevo.

-- 1) Registro de copias y borrados. Sin columna "idempresa" a proposito: si la tuviera, el propio
--    borrado la encontraria en el catalogo y borraria su registro. Sin RLS: es de la plataforma.
--    Solo SELECT/INSERT para la app: el registro no se edita ni se borra.
CREATE TABLE IF NOT EXISTS empresas_borrado_registro (
    id                 bigint GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    idempresa_afectada integer     NOT NULL,
    accion             text        NOT NULL CHECK (accion IN ('copia', 'borrado')),
    razonsocial        text,
    cuit               bigint,
    es_demo            boolean,
    idusuario          integer,
    usuario            text,
    fechahora          timestamptz NOT NULL DEFAULT now(),
    filas_por_tabla    jsonb,
    total_filas        bigint
);
CREATE INDEX IF NOT EXISTS ix_empresas_borrado_registro_empresa
    ON empresas_borrado_registro (idempresa_afectada, accion, fechahora);

REVOKE ALL ON empresas_borrado_registro FROM PUBLIC;
GRANT SELECT, INSERT ON empresas_borrado_registro TO carnisys_sysadmin_bypass;
GRANT USAGE, SELECT ON SEQUENCE empresas_borrado_registro_id_seq TO carnisys_sysadmin_bypass;

-- 2) Tablas de una empresa, en el orden en que hay que borrarlas: primero las que apuntan a otra con
--    clave foranea (ej. ventataralinea antes que ventataraepisodio). "orden" = cuantos niveles de tablas
--    hijas tiene encima; se borra de menor a mayor. empresas no va: se borra al final, aparte.
CREATE OR REPLACE FUNCTION empresa_borrado_tablas()
RETURNS TABLE (tabla text, orden integer)
LANGUAGE sql STABLE SECURITY DEFINER
SET search_path = public, pg_temp
AS $$
    WITH RECURSIVE
    t AS (
        SELECT c.oid, c.relname::text AS relname
        FROM pg_class c
        JOIN pg_attribute a ON a.attrelid = c.oid AND a.attname = 'idempresa' AND NOT a.attisdropped
        WHERE c.relnamespace = 'public'::regnamespace AND c.relkind = 'r' AND c.relname <> 'empresas'
    ),
    fk AS (  -- hijo -> padre, sin autorreferencias (esas se resuelven en el mismo DELETE)
        SELECT DISTINCT conrelid AS hijo, confrelid AS padre
        FROM pg_constraint
        WHERE contype = 'f' AND conrelid <> confrelid
    ),
    nivel AS (
        SELECT t.oid, 0 AS n FROM t
        UNION ALL
        SELECT fk.padre, nivel.n + 1
        FROM nivel JOIN fk ON fk.hijo = nivel.oid
        WHERE nivel.n < 50  -- corta un ciclo de claves foraneas en vez de colgarse
    )
    SELECT t.relname, max(nivel.n)::integer
    FROM t JOIN nivel ON nivel.oid = t.oid
    GROUP BY t.relname;
$$;

-- 3) Vista previa: cuantas filas se borrarian en cada tabla (solo las que tienen alguna).
CREATE OR REPLACE FUNCTION empresa_borrado_conteo(p_idempresa integer)
RETURNS TABLE (tabla text, filas bigint)
LANGUAGE plpgsql STABLE SECURITY DEFINER
SET search_path = public, pg_temp
AS $$
DECLARE
    r record;
    n bigint;
BEGIN
    IF p_idempresa IS NULL OR p_idempresa <= 0 THEN
        RAISE EXCEPTION 'Empresa invalida: %', p_idempresa;
    END IF;

    -- Registro de ubicacion de login: no tiene idempresa, va por los usuarios de la empresa.
    SELECT count(*) INTO n FROM loginubicacionlog l
    WHERE l.idusuario IN (SELECT u.id FROM usuarios u WHERE u.idempresa = p_idempresa);
    IF n > 0 THEN tabla := 'loginubicacionlog'; filas := n; RETURN NEXT; END IF;

    FOR r IN SELECT bt.tabla, bt.orden FROM empresa_borrado_tablas() bt ORDER BY bt.orden, bt.tabla LOOP
        EXECUTE format('SELECT count(*) FROM %I WHERE idempresa = $1', r.tabla) INTO n USING p_idempresa;
        IF n > 0 THEN tabla := r.tabla; filas := n; RETURN NEXT; END IF;
    END LOOP;

    SELECT count(*) INTO n FROM empresas e WHERE e.idempresa = p_idempresa;
    IF n > 0 THEN tabla := 'empresas'; filas := n; RETURN NEXT; END IF;
END;
$$;

-- 4) Copia: las filas de UNA tabla de la empresa como JSON, para bajarlas antes de borrar. Se llama
--    tabla por tabla para no armar toda la empresa en memoria. Saca las columnas con claves, hashes y
--    tokens: la copia es para conservar los datos del negocio (comprobantes, ventas, clientes), no las
--    credenciales.
CREATE OR REPLACE FUNCTION empresa_copia_filas(p_idempresa integer, p_tabla text)
RETURNS SETOF jsonb
LANGUAGE plpgsql STABLE SECURITY DEFINER
SET search_path = public, pg_temp
AS $$
DECLARE
    columnas_sensibles text[] := ARRAY['clave', 'clave_protegida', 'passwordhash', 'passwordsalt', 'pinhash',
                                       'pinsalt', 'tokenhash', 'accesstokencifrado', 'refreshtokencifrado'];
BEGIN
    IF p_idempresa IS NULL OR p_idempresa <= 0 THEN
        RAISE EXCEPTION 'Empresa invalida: %', p_idempresa;
    END IF;

    IF p_tabla = 'loginubicacionlog' THEN
        RETURN QUERY SELECT to_jsonb(l) FROM loginubicacionlog l
                     WHERE l.idusuario IN (SELECT u.id FROM usuarios u WHERE u.idempresa = p_idempresa);
        RETURN;
    END IF;

    -- Solo tablas de la empresa (la lista sale del catalogo, nunca del texto recibido tal cual).
    IF p_tabla IS DISTINCT FROM 'empresas'
       AND NOT EXISTS (SELECT 1 FROM empresa_borrado_tablas() bt WHERE bt.tabla = p_tabla) THEN
        RAISE EXCEPTION 'La tabla % no es una tabla de empresa', p_tabla;
    END IF;

    RETURN QUERY EXECUTE format('SELECT to_jsonb(t) - $2 FROM %I t WHERE idempresa = $1', p_tabla)
        USING p_idempresa, columnas_sensibles;
END;
$$;

-- 5) Borrado. Todo en la transaccion de quien llama: si algo falla no se borra nada.
--    p_horas_copia: cuanto vale una copia para habilitar el borrado de una empresa real (lo pasa la app
--    desde su configuracion).
CREATE OR REPLACE FUNCTION empresa_borrar(p_idempresa integer, p_idusuario integer, p_usuario text,
                                          p_horas_copia integer)
RETURNS TABLE (tabla text, filas bigint)
LANGUAGE plpgsql VOLATILE SECURITY DEFINER
SET search_path = public, pg_temp
AS $$
DECLARE
    e         empresas%ROWTYPE;
    r         record;
    n         bigint;
    detalle   jsonb := '{}'::jsonb;
    total     bigint := 0;
BEGIN
    IF p_idempresa IS NULL OR p_idempresa <= 0 THEN
        RAISE EXCEPTION 'Empresa invalida: %', p_idempresa;
    END IF;

    -- Bloquea la fila de la empresa: nadie la edita mientras se borra.
    SELECT * INTO e FROM empresas WHERE idempresa = p_idempresa FOR UPDATE;
    IF NOT FOUND THEN
        RAISE EXCEPTION 'La empresa % no existe', p_idempresa;
    END IF;
    IF e.empresa_propia THEN
        RAISE EXCEPTION 'La empresa % es la empresa propia de la plataforma: no se puede borrar', p_idempresa;
    END IF;
    IF EXISTS (SELECT 1 FROM usuarios u WHERE u.idempresa = p_idempresa AND u.superadmin) THEN
        RAISE EXCEPTION 'La empresa % tiene un superadministrador: no se puede borrar', p_idempresa;
    END IF;
    IF NOT e.es_demo THEN
        IF COALESCE(e.activa, 1) <> 0 THEN
            RAISE EXCEPTION 'La empresa % no es demo y esta activa: desactivala antes de borrarla', p_idempresa;
        END IF;
        IF NOT EXISTS (SELECT 1 FROM empresas_borrado_registro b
                       WHERE b.idempresa_afectada = p_idempresa AND b.accion = 'copia'
                         AND b.fechahora >= now() - make_interval(hours => GREATEST(COALESCE(p_horas_copia, 0), 0))) THEN
            RAISE EXCEPTION 'La empresa % no es demo: falta bajar la copia de sus datos (ultimas % horas)',
                p_idempresa, p_horas_copia;
        END IF;
    END IF;

    -- Primero lo que cuelga de los usuarios (sin idempresa propio), mientras los usuarios existen.
    DELETE FROM loginubicacionlog l
    WHERE l.idusuario IN (SELECT u.id FROM usuarios u WHERE u.idempresa = p_idempresa);
    GET DIAGNOSTICS n = ROW_COUNT;
    IF n > 0 THEN
        tabla := 'loginubicacionlog'; filas := n; RETURN NEXT;
        detalle := detalle || jsonb_build_object('loginubicacionlog', n); total := total + n;
    END IF;

    FOR r IN SELECT bt.tabla, bt.orden FROM empresa_borrado_tablas() bt ORDER BY bt.orden, bt.tabla LOOP
        EXECUTE format('DELETE FROM %I WHERE idempresa = $1', r.tabla) USING p_idempresa;
        GET DIAGNOSTICS n = ROW_COUNT;
        IF n > 0 THEN
            tabla := r.tabla; filas := n; RETURN NEXT;
            detalle := detalle || jsonb_build_object(r.tabla, n); total := total + n;
        END IF;
    END LOOP;

    DELETE FROM empresas WHERE idempresa = p_idempresa;
    tabla := 'empresas'; filas := 1; RETURN NEXT;
    detalle := detalle || jsonb_build_object('empresas', 1); total := total + 1;

    INSERT INTO empresas_borrado_registro
        (idempresa_afectada, accion, razonsocial, cuit, es_demo, idusuario, usuario, filas_por_tabla, total_filas)
    VALUES (p_idempresa, 'borrado', e.razonsocialafip, e.cuit, e.es_demo, p_idusuario, p_usuario, detalle, total);
END;
$$;

-- Las funciones nacen ejecutables por PUBLIC: se cierran y se abren solo al rol de superadministracion.
REVOKE ALL ON FUNCTION empresa_borrado_tablas() FROM PUBLIC;
REVOKE ALL ON FUNCTION empresa_borrado_conteo(integer) FROM PUBLIC;
REVOKE ALL ON FUNCTION empresa_copia_filas(integer, text) FROM PUBLIC;
REVOKE ALL ON FUNCTION empresa_borrar(integer, integer, text, integer) FROM PUBLIC;
GRANT EXECUTE ON FUNCTION empresa_borrado_tablas() TO carnisys_sysadmin_bypass;
GRANT EXECUTE ON FUNCTION empresa_borrado_conteo(integer) TO carnisys_sysadmin_bypass;
GRANT EXECUTE ON FUNCTION empresa_copia_filas(integer, text) TO carnisys_sysadmin_bypass;
GRANT EXECUTE ON FUNCTION empresa_borrar(integer, integer, text, integer) TO carnisys_sysadmin_bypass;
