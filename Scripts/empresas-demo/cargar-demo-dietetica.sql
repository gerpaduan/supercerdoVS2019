-- Carga los productos de "Demo Dietetica" (2026-12-18, ver docs/DECISIONS.md "Empresas demo para
-- mostrar a clientes"). Lista propia (el catalogo global no tiene filas limpias de este rubro: miles
-- copiadas de supermercados, repetidas y con codigos internos de balanza): 37 productos sueltos por kilo: frutos secos, semillas, legumbres y cereales, harinas y varios.
-- Codigos 1 a 37, precio aproximado a fines de 2026 (fuentes y criterio en docs/DECISIONS.md).
-- pesable = precio por kilo; si no, el precio es por unidad / caja / docena segun el nombre.
-- IVA segun Ley de IVA (t.o. 1997) art. 28 inc. a), texto vigente de Infoleg leido el 2026-12-18: 10,5% para "granos -cereales y oleaginosos, excluido arroz- y legumbres
-- secas -porotos, arvejas y lentejas-" (punto 5) y harina de trigo de la partida 11.01 (punto 6): lentejas,
-- porotos, semillas oleaginosas (chia, lino, girasol, sesamo, zapallo) y harina integral de trigo. Quinoa al
-- 10,5% como cereal de la NCM (dudoso). Al 21%: garbanzos (la ley nombra solo porotos, arvejas y lentejas),
-- arroz (excluido expreso), miel fraccionada (la ley dice "miel de abejas a granel"), frutos secos, avena
-- arrollada, granola, otras harinas y el resto (no estan en el art. 28).
-- Columna iva_reducido: true = 10,5% (idalicuotaiva 4), false = 21% (idalicuotaiva 5).
--
-- Uso (la empresa ya tiene que existir y estar marcada como demo):
--   psql -h <host> -U carnisys_user -d carnisys -v ON_ERROR_STOP=1 -v idempresa=<id> -f cargar-demo-dietetica.sql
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
FROM (VALUES ('FRUTOS SECOS', 1), ('SEMILLAS', 2), ('LEGUMBRES Y CEREALES', 3), ('HARINAS', 4), ('VARIOS', 5)) AS v(tipo, orden)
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
    ( 1, 'Almendras',                 'FRUTOS SECOS',          25500, true, false),
    ( 2, 'Nueces mariposa',           'FRUTOS SECOS',          21000, true, false),
    ( 3, 'Castañas de cajú',          'FRUTOS SECOS',          19000, true, false),
    ( 4, 'Avellanas',                 'FRUTOS SECOS',          26000, true, false),
    ( 5, 'Pistachos',                 'FRUTOS SECOS',          38000, true, false),
    ( 6, 'Maní tostado sin sal',      'FRUTOS SECOS',           6000, true, false),
    ( 7, 'Mix de frutos secos',       'FRUTOS SECOS',          20000, true, false),
    ( 8, 'Pasas de uva',              'FRUTOS SECOS',           8000, true, false),
    ( 9, 'Dátiles',                   'FRUTOS SECOS',          14000, true, false),
    (10, 'Ciruelas desecadas',        'FRUTOS SECOS',           9000, true, false),
    (11, 'Orejones de durazno',       'FRUTOS SECOS',          15000, true, false),
    (12, 'Higos secos',               'FRUTOS SECOS',          16000, true, false),
    (13, 'Coco rallado',              'FRUTOS SECOS',          10000, true, false),
    (14, 'Arándanos deshidratados',   'FRUTOS SECOS',          18000, true, false),
    (15, 'Chía',                      'SEMILLAS',               7000, true, true),
    (16, 'Lino',                      'SEMILLAS',               4000, true, true),
    (17, 'Girasol pelado',            'SEMILLAS',               6000, true, true),
    (18, 'Sésamo integral',           'SEMILLAS',               7000, true, true),
    (19, 'Mix de semillas',           'SEMILLAS',               7000, true, true),
    (20, 'Semillas de zapallo',       'SEMILLAS',              16000, true, true),
    (21, 'Lentejas',                  'LEGUMBRES Y CEREALES',   4000, true, true),
    (22, 'Garbanzos',                 'LEGUMBRES Y CEREALES',   4500, true, false),
    (23, 'Porotos negros',            'LEGUMBRES Y CEREALES',   5000, true, true),
    (24, 'Porotos alubia',            'LEGUMBRES Y CEREALES',   5500, true, true),
    (25, 'Arroz integral',            'LEGUMBRES Y CEREALES',   3500, true, false),
    (26, 'Quinoa',                    'LEGUMBRES Y CEREALES',   9000, true, true),
    (27, 'Avena arrollada',           'LEGUMBRES Y CEREALES',   4300, true, false),
    (28, 'Granola',                   'LEGUMBRES Y CEREALES',   9000, true, false),
    (29, 'Copos de maíz sin azúcar',  'LEGUMBRES Y CEREALES',   7000, true, false),
    (30, 'Harina integral',           'HARINAS',                2000, true, true),
    (31, 'Harina de garbanzo',        'HARINAS',                5000, true, false),
    (32, 'Harina de almendras',       'HARINAS',               28000, true, false),
    (33, 'Polenta',                   'HARINAS',                2000, true, false),
    (34, 'Miel',                      'VARIOS',                 9000, true, false),
    (35, 'Azúcar mascabo',            'VARIOS',                 5000, true, false),
    (36, 'Cacao amargo',              'VARIOS',                18000, true, false),
    (37, 'Levadura de cerveza',       'VARIOS',                15000, true, false)
) AS v(codigo, nombre, tipo, precio, pesable, iva_reducido)
WHERE NOT EXISTS (SELECT 1 FROM corte c WHERE c.idempresa = :idempresa AND c.codigo = v.codigo);

-- Control: tienen que quedar los 37 (codigos 1..37).
DO $$
DECLARE n int;
BEGIN
    SELECT count(*) INTO n FROM corte
    WHERE idempresa = current_setting('app.id_empresa')::int AND codigo BETWEEN 1 AND 37;
    IF n <> 37 THEN
        RAISE EXCEPTION 'Se esperaban 37 productos (codigos 1 a 37) y hay %', n;
    END IF;
END $$;

COMMIT;
