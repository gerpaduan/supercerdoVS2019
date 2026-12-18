-- Carga los productos de "Demo Pescaderia" (2026-12-18, ver docs/DECISIONS.md "Empresas demo para
-- mostrar a clientes"). Lista propia (el catalogo global no tiene filas limpias de este rubro: miles
-- copiadas de supermercados, repetidas y con codigos internos de balanza): 24 productos por kilo: pescados, mariscos y elaborados.
-- Codigos 1 a 24, precio aproximado a fines de 2026 (fuentes y criterio en docs/DECISIONS.md).
-- pesable = precio por kilo; si no, el precio es por unidad / caja / docena segun el nombre.
-- IVA segun Ley de IVA (t.o. 1997) art. 28 inc. a), texto vigente de Infoleg leido el 2026-12-18: pescados y mariscos no estan en el art. 28 (solo carnes de
-- especies aviar, cunicula, bovina, ovina, porcina, camelida y caprina): todo al 21%.
-- Columna iva_reducido: true = 10,5% (idalicuotaiva 4), false = 21% (idalicuotaiva 5).
--
-- Uso (la empresa ya tiene que existir y estar marcada como demo):
--   psql -h <host> -U carnisys_user -d carnisys -v ON_ERROR_STOP=1 -v idempresa=<id> -f cargar-demo-pescaderia.sql
-- Corre con el rol de la app: fija el tenant con set_config (RLS). Re-ejecutable: no duplica codigos ni tipos.
-- Generado desde un molde comun: si se cambia la estructura, cambiar los 4 scripts de lista propia igual.

\set ON_ERROR_STOP on
-- Los nombres llevan tildes: el archivo es UTF-8 (psql en Windows usa otra codificacion por defecto).
SET client_encoding = 'UTF8';
BEGIN;

SELECT set_config('app.id_empresa', :'idempresa', true);

-- Guarda: nunca cargar productos de demo en una empresa real.
DO $$
BEGIN
    IF NOT EXISTS (SELECT 1 FROM empresas
                   WHERE idempresa = current_setting('app.id_empresa')::int AND es_demo) THEN
        RAISE EXCEPTION 'La empresa % no existe o no es demo', current_setting('app.id_empresa');
    END IF;
END $$;

-- Tipos propios (los que ya existen como globales, idempresa = 0, no se duplican).
INSERT INTO tiposproducto (tipo, orden, reservadosistema, creado, idempresa)
SELECT v.tipo, v.orden, false, now(), :idempresa
FROM (VALUES ('PESCADOS', 1), ('MARISCOS', 2), ('ELABORADO', 3)) AS v(tipo, orden)
WHERE NOT EXISTS (SELECT 1 FROM tiposproducto t
                  WHERE t.idempresa IN (0, :idempresa) AND upper(t.tipo) = v.tipo);

INSERT INTO corte
    (idempresa, codigo, corte, tipo, idcortemaestro, porcentaje, preciokg, porcentajehueso,
     independiente, desvioestandar, creado, mayorista, encierrestock, promedio, habilitado,
     idalicuotaiva, alicuotaiva, ingresorapidoembutido, nivel, pesable)
SELECT :idempresa, v.codigo, v.nombre, v.tipo, 0, 0, v.precio, 0, 1, 0, now(), false, true, 0, true,
       CASE WHEN v.iva_reducido THEN 4 ELSE 5 END, CASE WHEN v.iva_reducido THEN 10.5 ELSE 21 END,
       false, 0, v.pesable
FROM (VALUES
    ( 1, 'Filet de merluza',       'PESCADOS',              14000, true, false),
    ( 2, 'Merluza despinada',      'PESCADOS',              15000, true, false),
    ( 3, 'Merluza entera',         'PESCADOS',               7000, true, false),
    ( 4, 'Filet de abadejo',       'PESCADOS',              22000, true, false),
    ( 5, 'Filet de lenguado',      'PESCADOS',              24000, true, false),
    ( 6, 'Filet de brótola',       'PESCADOS',              13000, true, false),
    ( 7, 'Salmón rosado',          'PESCADOS',              42000, true, false),
    ( 8, 'Trucha',                 'PESCADOS',              25000, true, false),
    ( 9, 'Filet de pejerrey',      'PESCADOS',              18000, true, false),
    (10, 'Corvina',                'PESCADOS',               9000, true, false),
    (11, 'Atún fresco',            'PESCADOS',              35000, true, false),
    (12, 'Mero',                   'PESCADOS',              28000, true, false),
    (13, 'Cornalitos',             'PESCADOS',               8000, true, false),
    (14, 'Langostinos',            'MARISCOS',              32000, true, false),
    (15, 'Camarones',              'MARISCOS',              22000, true, false),
    (16, 'Calamar entero',         'MARISCOS',              17000, true, false),
    (17, 'Tubos de calamar',       'MARISCOS',              22000, true, false),
    (18, 'Rabas',                  'MARISCOS',              20000, true, false),
    (19, 'Mejillones',             'MARISCOS',               9000, true, false),
    (20, 'Pulpo',                  'MARISCOS',              45000, true, false),
    (21, 'Cazuela de mariscos',    'MARISCOS',              20000, true, false),
    (22, 'Milanesas de merluza',   'ELABORADO',             15000, true, false),
    (23, 'Medallones de merluza',  'ELABORADO',             13000, true, false),
    (24, 'Kanikama',               'ELABORADO',             12000, true, false)
) AS v(codigo, nombre, tipo, precio, pesable, iva_reducido)
WHERE NOT EXISTS (SELECT 1 FROM corte c WHERE c.idempresa = :idempresa AND c.codigo = v.codigo);

-- Control: tienen que quedar los 24 (codigos 1..24).
DO $$
DECLARE n int;
BEGIN
    SELECT count(*) INTO n FROM corte
    WHERE idempresa = current_setting('app.id_empresa')::int AND codigo BETWEEN 1 AND 24;
    IF n <> 24 THEN
        RAISE EXCEPTION 'Se esperaban 24 productos (codigos 1 a 24) y hay %', n;
    END IF;
END $$;

COMMIT;
