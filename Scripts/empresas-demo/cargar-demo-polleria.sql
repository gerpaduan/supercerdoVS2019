-- Carga los productos de "Demo Polleria" (2026-12-18, ver docs/DECISIONS.md "Empresas demo para
-- mostrar a clientes"). Lista propia (el catalogo global no tiene filas limpias de este rubro: miles
-- copiadas de supermercados, repetidas y con codigos internos de balanza): 23 productos: pollo fresco por kilo, elaborados de pollo y huevos.
-- Codigos 1 a 23, precio aproximado a fines de 2026 (fuentes y criterio en docs/DECISIONS.md).
-- pesable = precio por kilo; si no, el precio es por unidad / caja / docena segun el nombre.
-- IVA segun Ley de IVA (t.o. 1997) art. 28 inc. a), texto vigente de Infoleg leido el 2026-12-18: 10,5% para animales de la especie aviar y sus "carnes y despojos
-- comestibles... frescos, refrigerados o congelados" sin "coccion o elaboracion que los constituya en un
-- preparado" (puntos 1 y 2). Elaborados (milanesas, nuggets, hamburguesas...) son preparados: 21%. Huevos:
-- no estan en el art. 28, 21%.
-- Columna iva_reducido: true = 10,5% (idalicuotaiva 4), false = 21% (idalicuotaiva 5).
--
-- Uso (la empresa ya tiene que existir y estar marcada como demo):
--   psql -h <host> -U carnisys_user -d carnisys -v ON_ERROR_STOP=1 -v idempresa=<id> -f cargar-demo-polleria.sql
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
FROM (VALUES ('POLLO', 1), ('ELABORADO', 2), ('HUEVOS', 3)) AS v(tipo, orden)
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
    ( 1, 'Pollo entero',                 'POLLO',                  6000, true, true),
    ( 2, 'Pollo trozado',                'POLLO',                  6500, true, true),
    ( 3, 'Pechuga con hueso',            'POLLO',                  9500, true, true),
    ( 4, 'Suprema',                      'POLLO',                 14500, true, true),
    ( 5, 'Pata y muslo',                 'POLLO',                  8000, true, true),
    ( 6, 'Muslo',                        'POLLO',                  8500, true, true),
    ( 7, 'Pata',                         'POLLO',                  7500, true, true),
    ( 8, 'Alitas',                       'POLLO',                  5500, true, true),
    ( 9, 'Carcasa',                      'POLLO',                  1500, true, true),
    (10, 'Menudos (hígado y corazón)',   'POLLO',                  3500, true, true),
    (11, 'Mollejas de pollo',            'POLLO',                  6000, true, true),
    (12, 'Pollo deshuesado',             'POLLO',                 12000, true, true),
    (13, 'Milanesas de pollo',           'ELABORADO',             12500, true, false),
    (14, 'Milanesas de pollo rellenas',  'ELABORADO',             15000, true, false),
    (15, 'Patitas de pollo rebozadas',   'ELABORADO',             11000, true, false),
    (16, 'Nuggets de pollo',             'ELABORADO',             12000, true, false),
    (17, 'Hamburguesas de pollo',        'ELABORADO',              8000, true, false),
    (18, 'Arrollado de pollo',           'ELABORADO',             13000, true, false),
    (19, 'Brochetas de pollo',           'ELABORADO',             13000, true, false),
    (20, 'Chorizo de pollo',             'ELABORADO',              9000, true, false),
    (21, 'Huevos blancos (docena)',      'HUEVOS',                 2800, false, false),
    (22, 'Huevos de color (docena)',     'HUEVOS',                 3200, false, false),
    (23, 'Maple de huevos x 30',         'HUEVOS',                 5500, false, false)
) AS v(codigo, nombre, tipo, precio, pesable, iva_reducido)
WHERE NOT EXISTS (SELECT 1 FROM corte c WHERE c.idempresa = :idempresa AND c.codigo = v.codigo);

-- Control: tienen que quedar los 23 (codigos 1..23).
DO $$
DECLARE n int;
BEGIN
    SELECT count(*) INTO n FROM corte
    WHERE idempresa = current_setting('app.id_empresa')::int AND codigo BETWEEN 1 AND 23;
    IF n <> 23 THEN
        RAISE EXCEPTION 'Se esperaban 23 productos (codigos 1 a 23) y hay %', n;
    END IF;
END $$;

COMMIT;
