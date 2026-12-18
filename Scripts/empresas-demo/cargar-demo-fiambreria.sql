-- Carga los productos de "Demo Fiambreria" (2026-12-18, ver docs/DECISIONS.md "Empresas demo para
-- mostrar a clientes"). Como en panaderia, el catalogo global no tiene filas limpias de fiambres y
-- quesos (miles por marca y por super, con codigos internos de balanza), asi que la lista es propia:
-- 38 productos tipicos con nombre generico, codigos 1 a 38, precio aproximado a fines de 2026
-- (fuentes y criterio en docs/DECISIONS.md). pesable = precio por kilo; si no, por unidad.
-- IVA 21%: fiambres y embutidos son preparados y quesos y encurtidos no estan en el art. 28 de la
-- Ley de IVA (t.o. 1997) art. 28 inc. a), texto vigente de Infoleg leido el 2026-12-18.
--
-- Uso (la empresa ya tiene que existir y estar marcada como demo):
--   psql -h <host> -U carnisys_user -d carnisys -v ON_ERROR_STOP=1 -v idempresa=<id> -f cargar-demo-fiambreria.sql
-- Corre con el rol de la app: fija el tenant con set_config (RLS). Re-ejecutable: no duplica codigos ni tipos.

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

INSERT INTO tiposproducto (tipo, orden, reservadosistema, creado, idempresa)
SELECT v.tipo, v.orden, false, now(), :idempresa
FROM (VALUES ('FIAMBRES', 1), ('QUESOS', 2), ('ENCURTIDOS', 3)) AS v(tipo, orden)
WHERE NOT EXISTS (SELECT 1 FROM tiposproducto t
                  WHERE t.idempresa IN (0, :idempresa) AND upper(t.tipo) = v.tipo);

INSERT INTO corte
    (idempresa, codigo, corte, tipo, idcortemaestro, porcentaje, preciokg, porcentajehueso,
     independiente, desvioestandar, creado, mayorista, encierrestock, promedio, habilitado,
     idalicuotaiva, alicuotaiva, ingresorapidoembutido, nivel, pesable)
SELECT :idempresa, v.codigo, v.nombre, v.tipo, 0, 0, v.precio, 0, 1, 0, now(), false, true, 0, true,
       5, 21, false, 0, v.pesable
FROM (VALUES
    ( 1, 'Jamón cocido',                    'FIAMBRES',   11600, true),
    ( 2, 'Jamón cocido natural premium',    'FIAMBRES',   15000, true),
    ( 3, 'Jamón crudo',                     'FIAMBRES',   22000, true),
    ( 4, 'Paleta cocida',                   'FIAMBRES',    8500, true),
    ( 5, 'Queso de cerdo',                  'FIAMBRES',    7500, true),
    ( 6, 'Mortadela',                       'FIAMBRES',    9200, true),
    ( 7, 'Mortadela con pistacho',          'FIAMBRES',   11000, true),
    ( 8, 'Salame Milán',                    'FIAMBRES',   15000, true),
    ( 9, 'Salamín picado fino',             'FIAMBRES',   16000, true),
    (10, 'Salame tandilero',                'FIAMBRES',   20000, true),
    (11, 'Longaniza calabresa',             'FIAMBRES',   16000, true),
    (12, 'Bondiola',                        'FIAMBRES',   20000, true),
    (13, 'Lomito ahumado',                  'FIAMBRES',   22000, true),
    (14, 'Panceta ahumada',                 'FIAMBRES',   14000, true),
    (15, 'Pastrón',                         'FIAMBRES',   18000, true),
    (16, 'Matambre arrollado',              'FIAMBRES',   14000, true),
    (17, 'Leberwurst',                      'FIAMBRES',    7000, true),
    (18, 'Salchichón primavera',            'FIAMBRES',    9000, true),
    (19, 'Pechuga de pavita',               'FIAMBRES',   16000, true),
    (20, 'Arrollado de pollo',              'FIAMBRES',   12000, true),
    (21, 'Salchichas x 6',                  'FIAMBRES',    2500, false),
    (22, 'Queso de máquina',                'QUESOS',     10500, true),
    (23, 'Queso cremoso',                   'QUESOS',      9000, true),
    (24, 'Muzzarella',                      'QUESOS',      8500, true),
    (25, 'Queso pategrás',                  'QUESOS',     15000, true),
    (26, 'Queso gouda',                     'QUESOS',     15000, true),
    (27, 'Queso fontina',                   'QUESOS',     15000, true),
    (28, 'Queso provolone',                 'QUESOS',     17000, true),
    (29, 'Queso sardo',                     'QUESOS',     16000, true),
    (30, 'Queso reggianito',                'QUESOS',     18000, true),
    (31, 'Queso azul',                      'QUESOS',     20000, true),
    (32, 'Queso rallado',                   'QUESOS',     20000, true),
    (33, 'Ricota',                          'QUESOS',      6000, true),
    (34, 'Aceitunas verdes',                'ENCURTIDOS',  7000, true),
    (35, 'Aceitunas negras',                'ENCURTIDOS',  8000, true),
    (36, 'Berenjenas en escabeche',         'ENCURTIDOS', 10000, true),
    (37, 'Pickles',                         'ENCURTIDOS',  6000, true),
    (38, 'Morrones asados',                 'ENCURTIDOS', 10000, true)
) AS v(codigo, nombre, tipo, precio, pesable)
WHERE NOT EXISTS (SELECT 1 FROM corte c WHERE c.idempresa = :idempresa AND c.codigo = v.codigo);

DO $$
DECLARE n int;
BEGIN
    SELECT count(*) INTO n FROM corte
    WHERE idempresa = current_setting('app.id_empresa')::int AND codigo BETWEEN 1 AND 38;
    IF n <> 38 THEN
        RAISE EXCEPTION 'Se esperaban 38 productos (codigos 1 a 38) y hay %', n;
    END IF;
END $$;

COMMIT;
