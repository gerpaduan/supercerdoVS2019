-- Carga los productos de "Demo Verduleria" (2026-12-18, ver docs/DECISIONS.md "Empresas demo para
-- mostrar a clientes"): las 40 frutas y verduras del catalogo global (tipos FRUTA y
-- VERDURA / HORTALIZA, codigos 300-339) recodificadas del 1 al 40, con precio por kilo aproximado
-- del mercado argentino a noviembre de 2026 (fuentes y criterio en docs/DECISIONS.md).
--
-- Uso (la empresa ya tiene que existir y estar marcada como demo; se crea desde
-- Administracion del sistema > Nueva empresa > "Es empresa demo"):
--   psql -h <host> -U carnisys_user -d carnisys -v ON_ERROR_STOP=1 -v idempresa=<id> -f cargar-demo-verduleria.sql
-- Corre con el rol de la app (carnisys_user): fija el tenant con set_config, asi que la RLS de
-- corte/tiposproducto solo deja escribir en esa empresa.
-- Re-ejecutable: no duplica codigos ni tipos que la empresa ya tenga.

\set ON_ERROR_STOP on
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

-- Tipos propios de la demo (FRUTA / VERDURA en vez del global "FRUTAS / VEGETALES"), para filtrar.
INSERT INTO tiposproducto (tipo, orden, reservadosistema, creado, idempresa)
SELECT v.tipo, v.orden, false, now(), :idempresa
FROM (VALUES ('FRUTA', 1), ('VERDURA', 2)) AS v(tipo, orden)
WHERE NOT EXISTS (SELECT 1 FROM tiposproducto t
                  WHERE t.idempresa IN (0, :idempresa) AND upper(t.tipo) = v.tipo);

-- codigo_catalogo -> codigo nuevo, precio por kilo (pesos, redondeado a $100).
INSERT INTO corte
    (idempresa, codigo, corte, tipo, idcortemaestro, porcentaje, preciokg, porcentajehueso,
     independiente, desvioestandar, creado, mayorista, encierrestock, promedio, habilitado,
     idalicuotaiva, alicuotaiva, ingresorapidoembutido, nivel, pesable, puntostock)
SELECT :idempresa, v.codigo_nuevo, g.corte,
       CASE WHEN g.tipo = 'FRUTA' THEN 'FRUTA' ELSE 'VERDURA' END,
       0, g.porcentaje, v.precio, g.porcentajehueso, g.independiente, g.desvioestandar, now(),
       g.mayorista, g.encierrestock, g.promedio, true, g.idalicuotaiva, g.alicuotaiva,
       g.ingresorapidoembutido, g.nivel, g.pesable, g.puntostock
FROM (VALUES
    (300,  1, 3200), -- Papa
    (301,  2, 4300), -- Tomate
    (302,  3, 2000), -- Cebolla
    (303,  4, 3200), -- Banana
    (304,  5, 1400), -- Naranja
    (305,  6, 4700), -- Manzana
    (306,  7, 1800), -- Zapallo anco
    (307,  8, 2000), -- Zanahoria
    (308,  9, 2100), -- Limon
    (309, 10, 4000), -- Lechuga
    (310, 11, 2500), -- Batata
    (311, 12, 2000), -- Mandarina
    (312, 13, 3800), -- Pera
    (313, 14, 3000), -- Zapallito verde
    (314, 15, 3500), -- Morron
    (315, 16, 6000), -- Uva
    (316, 17, 1500), -- Sandia
    (317, 18, 2500), -- Melon
    (318, 19, 4500), -- Durazno
    (319, 20, 9000), -- Ajo
    (320, 21, 3000), -- Acelga
    (321, 22, 2500), -- Choclo
    (322, 23, 3000), -- Berenjena
    (323, 24, 1800), -- Repollo blanco
    (324, 25, 3000), -- Pepino
    (325, 26, 4500), -- Espinaca
    (326, 27, 2200), -- Remolacha
    (327, 28, 5000), -- Cebolla de verdeo
    (328, 29, 6500), -- Frutilla
    (329, 30, 4500), -- Ciruela
    (330, 31, 2000), -- Pomelo
    (331, 32, 6000), -- Kiwi
    (332, 33, 7000), -- Palta
    (333, 34, 5000), -- Brocoli
    (334, 35, 6000), -- Perejil
    (335, 36, 3500), -- Apio
    (336, 37, 3500), -- Coliflor
    (337, 38, 8000), -- Rucula
    (338, 39, 4000), -- Anana
    (339, 40, 7000)  -- Mango
) AS v(codigo_catalogo, codigo_nuevo, precio)
JOIN catalogoglobalproducto g
  ON g.codigo = v.codigo_catalogo AND g.tipo IN ('FRUTA', 'VERDURA / HORTALIZA')
WHERE NOT EXISTS (SELECT 1 FROM corte c WHERE c.idempresa = :idempresa AND c.codigo = v.codigo_nuevo);

-- Control: tienen que quedar los 40 (codigos 1..40). Si el catalogo global cambio, falla y no carga nada.
DO $$
DECLARE n int;
BEGIN
    SELECT count(*) INTO n FROM corte
    WHERE idempresa = current_setting('app.id_empresa')::int AND codigo BETWEEN 1 AND 40;
    IF n <> 40 THEN
        RAISE EXCEPTION 'Se esperaban 40 productos (codigos 1 a 40) y hay %', n;
    END IF;
END $$;

COMMIT;
