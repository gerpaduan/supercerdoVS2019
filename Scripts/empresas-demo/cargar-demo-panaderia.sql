-- Carga los productos de "Demo Panaderia" (2026-12-18, ver docs/DECISIONS.md "Empresas demo para
-- mostrar a clientes"). A diferencia de verduleria/carniceria, el catalogo global NO tiene filas
-- limpias de panificacion: tiene miles copiadas de supermercados (la misma "Baguette" ~60 veces, con
-- codigos internos de balanza de cada super). Por eso la lista es propia: 45 productos tipicos de
-- panaderia con nombre generico, codigos 1 a 45, precio aproximado del AMBA a fines de 2026
-- (fuentes y criterio en docs/DECISIONS.md). pesable = se vende por kilo (precio por kg); si no,
-- el precio es por unidad / docena segun el nombre.
-- IVA segun Ley de IVA (t.o. 1997) art. 28 inc. a), texto vigente de Infoleg leido el 2026-12-18, punto 7: 10,5% solo para "pan, galletas, facturas de panaderia y/o
-- pasteleria y galletitas y bizcochos, elaborados exclusivamente con harina de trigo, sin envasar
-- previamente" (arts. 726, 727, 755, 757 y 760 del Codigo Alimentario). Por eso van al 21%: lo envasado,
-- lo que no es de harina de trigo (chipa: almidon de mandioca; alfajores de maicena) y los preparados con
-- relleno o cobertura (sandwiches de miga, tortas, tartas, lemon pie, masas finas, prepizza, fugazza,
-- churros) y el pan rallado (no esta en esos articulos). Dudosos dejados al 10,5% como galletitas/bizcochos
-- del art. 760 (palmeritas, pepas, masas secas, budines, brownie) y pan integral con semillas.
-- Columna iva_reducido: true = 10,5% (idalicuotaiva 4), false = 21% (idalicuotaiva 5).
--
-- Uso (la empresa ya tiene que existir y estar marcada como demo):
--   psql -h <host> -U carnisys_user -d carnisys -v ON_ERROR_STOP=1 -v idempresa=<id> -f cargar-demo-panaderia.sql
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
FROM (VALUES ('PAN', 1), ('FACTURAS', 2), ('CONFITERIA', 3), ('VARIOS', 4)) AS v(tipo, orden)
WHERE NOT EXISTS (SELECT 1 FROM tiposproducto t
                  WHERE t.idempresa IN (0, :idempresa) AND upper(t.tipo) = v.tipo);

INSERT INTO corte
    (idempresa, codigo, corte, tipo, idcortemaestro, porcentaje, preciokg, porcentajehueso,
     independiente, desvioestandar, creado, mayorista, encierrestock, promedio, habilitado,
     idalicuotaiva, alicuotaiva, ingresorapidoembutido, nivel, pesable)
SELECT :idempresa, v.codigo, v.nombre, v.tipo, 0, 0, v.precio, 0, 1, 0, now(), false, true, 0, true,
       CASE WHEN v.iva_reducido THEN 4 ELSE 5 END, CASE WHEN v.iva_reducido THEN 10.5 ELSE 21 END, false, 0, v.pesable
FROM (VALUES
    ( 1, 'Pan francés',                        'PAN',         5500, true, true),
    ( 2, 'Flauta',                             'PAN',         5500, true, true),
    ( 3, 'Mignón',                             'PAN',         6000, true, true),
    ( 4, 'Felipe',                             'PAN',         6000, true, true),
    ( 5, 'Pan de campo',                       'PAN',         6500, true, true),
    ( 6, 'Pan de salvado',                     'PAN',         7000, true, true),
    ( 7, 'Pan integral con semillas',          'PAN',         8000, true, true),
    ( 8, 'Baguette (unidad)',                  'PAN',         1800, false, true),
    ( 9, 'Pan lactal casero (unidad)',         'PAN',         4500, false, true),
    (10, 'Pan de hamburguesa x 6',             'PAN',         3500, false, false),
    (11, 'Pan de pancho x 6',                  'PAN',         3000, false, false),
    (12, 'Galleta de campo',                   'PAN',         7000, true, true),
    (13, 'Grisines',                           'PAN',         9000, true, true),
    (14, 'Bizcochitos de grasa',               'PAN',         9000, true, true),
    (15, 'Bizcochitos de manteca',             'PAN',        11000, true, true),
    (16, 'Criollitos',                         'PAN',         9000, true, true),
    (17, 'Chipá',                              'PAN',        14000, true, false),
    (18, 'Prepizza (unidad)',                  'PAN',         2500, false, false),
    (19, 'Fugazza (unidad)',                   'PAN',         4500, false, false),
    (20, 'Medialunas de manteca (docena)',     'FACTURAS',   12000, false, true),
    (21, 'Medialunas de grasa (docena)',       'FACTURAS',   11000, false, true),
    (22, 'Medialuna de manteca (unidad)',      'FACTURAS',    1100, false, true),
    (23, 'Facturas surtidas (docena)',         'FACTURAS',   14000, false, true),
    (24, 'Factura surtida (unidad)',           'FACTURAS',    1300, false, true),
    (25, 'Vigilantes (docena)',                'FACTURAS',   13000, false, true),
    (26, 'Bolas de fraile (docena)',           'FACTURAS',   15000, false, true),
    (27, 'Tortitas negras (docena)',           'FACTURAS',   12000, false, true),
    (28, 'Churros (docena)',                   'FACTURAS',    8000, false, false),
    (29, 'Palmeritas',                         'CONFITERIA', 14000, true, true),
    (30, 'Pepas',                              'CONFITERIA', 10000, true, true),
    (31, 'Masas secas',                        'CONFITERIA', 18000, true, true),
    (32, 'Masas finas',                        'CONFITERIA', 28000, true, false),
    (33, 'Alfajores de maicena (docena)',      'CONFITERIA', 12000, false, false),
    (34, 'Budín inglés (unidad)',              'CONFITERIA',  5500, false, true),
    (35, 'Budín de limón (unidad)',            'CONFITERIA',  5500, false, true),
    (36, 'Brownie (unidad)',                   'CONFITERIA',  2500, false, true),
    (37, 'Pastafrola (unidad)',                'CONFITERIA', 10000, false, false),
    (38, 'Tarta de ricota (unidad)',           'CONFITERIA', 15000, false, false),
    (39, 'Lemon pie (unidad)',                 'CONFITERIA', 18000, false, false),
    (40, 'Torta de cumpleaños',                'CONFITERIA', 25000, true, false),
    (41, 'Pan dulce con frutas 500 g',         'CONFITERIA',  9000, false, false),
    (42, 'Sándwiches de miga jamón y queso (docena)', 'VARIOS', 18000, false, false),
    (43, 'Sándwiches de miga surtidos (docena)',      'VARIOS', 20000, false, false),
    (44, 'Tapas de empanada x 12',             'VARIOS',      2500, false, false),
    (45, 'Pan rallado',                        'VARIOS',      4000, true, false)
) AS v(codigo, nombre, tipo, precio, pesable, iva_reducido)
WHERE NOT EXISTS (SELECT 1 FROM corte c WHERE c.idempresa = :idempresa AND c.codigo = v.codigo);

DO $$
DECLARE n int;
BEGIN
    SELECT count(*) INTO n FROM corte
    WHERE idempresa = current_setting('app.id_empresa')::int AND codigo BETWEEN 1 AND 45;
    IF n <> 45 THEN
        RAISE EXCEPTION 'Se esperaban 45 productos (codigos 1 a 45) y hay %', n;
    END IF;
END $$;

COMMIT;
