-- Carga los productos de "Demo Fabrica de Pastas" (2026-12-18, ver docs/DECISIONS.md "Empresas demo para
-- mostrar a clientes"). Lista propia (el catalogo global no tiene filas limpias de este rubro: miles
-- copiadas de supermercados, repetidas y con codigos internos de balanza): 25 productos: pastas simples por kilo, rellenas por caja o docena, tapas y salsas.
-- Codigos 1 a 25, precio aproximado a fines de 2026 (fuentes y criterio en docs/DECISIONS.md).
-- pesable = precio por kilo; si no, el precio es por unidad / caja / docena segun el nombre.
-- IVA segun Ley de IVA (t.o. 1997) art. 28 inc. a), texto vigente de Infoleg leido el 2026-12-18: las pastas no estan en el art. 28 (el punto 6 es solo harina de
-- trigo y el 7 pan, galletas, facturas, galletitas y bizcochos): todo al 21%.
-- Columna iva_reducido: true = 10,5% (idalicuotaiva 4), false = 21% (idalicuotaiva 5).
--
-- Uso (la empresa ya tiene que existir y estar marcada como demo):
--   psql -h <host> -U carnisys_user -d carnisys -v ON_ERROR_STOP=1 -v idempresa=<id> -f cargar-demo-fabrica-de-pastas.sql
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
FROM (VALUES ('PASTAS SIMPLES', 1), ('PASTAS RELLENAS', 2), ('TAPAS', 3), ('SALSAS', 4)) AS v(tipo, orden)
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
    ( 1, 'Tallarines al huevo',                       'PASTAS SIMPLES',         9000, true, false),
    ( 2, 'Tallarines de espinaca',                    'PASTAS SIMPLES',         9500, true, false),
    ( 3, 'Cintas',                                    'PASTAS SIMPLES',         9000, true, false),
    ( 4, 'Ñoquis de papa',                            'PASTAS SIMPLES',         8000, true, false),
    ( 5, 'Ñoquis de espinaca',                        'PASTAS SIMPLES',         8500, true, false),
    ( 6, 'Ñoquis de calabaza',                        'PASTAS SIMPLES',         8500, true, false),
    ( 7, 'Ravioles de ricota (caja)',                 'PASTAS RELLENAS',        6500, false, false),
    ( 8, 'Ravioles de verdura (caja)',                'PASTAS RELLENAS',        6000, false, false),
    ( 9, 'Ravioles de carne y verdura (caja)',        'PASTAS RELLENAS',        6500, false, false),
    (10, 'Ravioles de pollo y verdura (caja)',        'PASTAS RELLENAS',        6500, false, false),
    (11, 'Sorrentinos de jamón y queso (docena)',     'PASTAS RELLENAS',        9000, false, false),
    (12, 'Sorrentinos de calabaza y queso (docena)',  'PASTAS RELLENAS',        9000, false, false),
    (13, 'Capelettis de pollo',                       'PASTAS RELLENAS',       15000, true, false),
    (14, 'Agnolottis de ricota y nuez',               'PASTAS RELLENAS',       16000, true, false),
    (15, 'Canelones de verdura (docena)',             'PASTAS RELLENAS',       14000, false, false),
    (16, 'Lasaña de carne (bandeja 1 kg)',            'PASTAS RELLENAS',       16000, false, false),
    (17, 'Tapas de empanada criollas x 12',           'TAPAS',                  2500, false, false),
    (18, 'Tapas de empanada hojaldre x 12',           'TAPAS',                  2800, false, false),
    (19, 'Tapas de pascualina x 2',                   'TAPAS',                  2800, false, false),
    (20, 'Salsa fileto (pote 500 g)',                 'SALSAS',                 4500, false, false),
    (21, 'Salsa bolognesa (pote 500 g)',              'SALSAS',                 6500, false, false),
    (22, 'Salsa cuatro quesos (pote 500 g)',          'SALSAS',                 7000, false, false),
    (23, 'Salsa blanca (pote 500 g)',                 'SALSAS',                 5000, false, false),
    (24, 'Pesto (pote 200 g)',                        'SALSAS',                 5500, false, false),
    (25, 'Queso rallado',                             'SALSAS',                20000, true, false)
) AS v(codigo, nombre, tipo, precio, pesable, iva_reducido)
WHERE NOT EXISTS (SELECT 1 FROM corte c WHERE c.idempresa = :idempresa AND c.codigo = v.codigo);

-- Control: tienen que quedar los 25 (codigos 1..25).
DO $$
DECLARE n int;
BEGIN
    SELECT count(*) INTO n FROM corte
    WHERE idempresa = current_setting('app.id_empresa')::int AND codigo BETWEEN 1 AND 25;
    IF n <> 25 THEN
        RAISE EXCEPTION 'Se esperaban 25 productos (codigos 1 a 25) y hay %', n;
    END IF;
END $$;

COMMIT;
