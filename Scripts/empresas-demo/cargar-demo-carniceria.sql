-- Carga los productos de "Demo Carniceria" (2026-12-18, ver docs/DECISIONS.md "Empresas demo para
-- mostrar a clientes"), desde el catalogo global:
--   codigos  1-32  vacuno (catalogo 50-81), cada corte colgado de "Media Res Vacuna" (codigo 1);
--   codigos 33-54  cerdo  (catalogo 1-22), con " Cerdo" al final del nombre (pedido del usuario:
--                  "Carre Cerdo", "Costilla Cerdo"...), colgados de "Media Res Cerdo" (codigo 33);
--   codigos 55-57  Chorizo, Morcilla y Salchicha Parrillera (catalogo 100, 104 y 106).
-- Precio por kilo aproximado del AMBA a noviembre de 2026 (fuentes y criterio en docs/DECISIONS.md).
-- Porcentajes de desposte, IVA, pesable y demas columnas: tal cual el catalogo global, salvo el IVA de
-- chorizo, morcilla y salchicha: el catalogo los trae al 10,5% pero son embutidos, un "preparado" que el
-- art. 28 punto 2 de la Ley de IVA (texto vigente de Infoleg leido el 2026-12-18) deja afuera: 21%.
--
-- Uso (la empresa ya tiene que existir, marcada como demo y como carniceria):
--   psql -h <host> -U carnisys_user -d carnisys -v ON_ERROR_STOP=1 -v idempresa=<id> -f cargar-demo-carniceria.sql
-- Corre con el rol de la app: fija el tenant con set_config (RLS). Re-ejecutable: no duplica codigos.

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

-- 1) Todos los productos, sin jerarquia todavia (idcortemaestro = 0).
--    tipo_catalogo + codigo_catalogo identifican la fila (los codigos del catalogo se repiten entre tipos).
CREATE TEMP TABLE demo_carniceria (
    tipo_catalogo text, codigo_catalogo bigint, codigo_nuevo bigint, precio double precision,
    sufijo text, codigo_maestro_nuevo bigint
) ON COMMIT DROP;

INSERT INTO demo_carniceria VALUES
    -- Vacuno
    ('VACUNO', 50,  1,  9500, '', NULL), -- Media Res Vacuna
    ('VACUNO', 51,  2, 17200, '', 1),    -- Asado
    ('VACUNO', 52,  3, 12000, '', 1),    -- Azotillo y candelero o cogote
    ('VACUNO', 53,  4, 21000, '', 1),    -- Bife angosto
    ('VACUNO', 54,  5, 19000, '', 1),    -- Bife ancho
    ('VACUNO', 55,  6, 15000, '', 1),    -- Tapa de bife ancho
    ('VACUNO', 56,  7, 18500, '', 1),    -- Bola de lomo
    ('VACUNO', 57,  8, 18000, '', 1),    -- Cuadrada o carnaza de cola
    ('VACUNO', 58,  9, 21000, '', 1),    -- Cuadril
    ('VACUNO', 59, 10, 23000, '', 1),    -- Tapa de cuadril o picana
    ('VACUNO', 60, 11, 24100, '', 1),    -- Colita de cuadril
    ('VACUNO', 61, 12, 11600, '', 1),    -- Falda con hueso
    ('VACUNO', 62, 13, 13000, '', 1),    -- Falda sin hueso
    ('VACUNO', 63, 14, 28800, '', 1),    -- Lomo
    ('VACUNO', 64, 15, 15000, '', 1),    -- Marucha
    ('VACUNO', 65, 16, 10800, '', 1),    -- Recortes de carne o carne para picada
    ('VACUNO', 66, 17, 19000, '', 1),    -- Matambre
    ('VACUNO', 67, 18, 21000, '', 1),    -- Nalga
    ('VACUNO', 68, 19, 17000, '', 1),    -- Tapa de nalga
    ('VACUNO', 69, 20, 10500, '', 1),    -- Brazuelo u osobuco delantero
    ('VACUNO', 70, 21, 11000, '', 1),    -- Garron u osobuco trasero
    ('VACUNO', 71, 22,  5000, '', 1),    -- Huesos con carne
    ('VACUNO', 72, 23, 17000, '', 1),    -- Paleta o carnaza de paleta
    ('VACUNO', 73, 24, 17000, '', 1),    -- Palomita o chingolo
    ('VACUNO', 74, 25, 22000, '', 1),    -- Peceto
    ('VACUNO', 75, 26, 15000, '', 1),    -- Roast beef o aguja sin hueso
    ('VACUNO', 76, 27,  5500, '', 1),    -- Espinazo
    ('VACUNO', 77, 28, 15000, '', 1),    -- Tortuguita
    ('VACUNO', 78, 29, 19500, '', 1),    -- Vacio
    ('VACUNO', 79, 30, 24000, '', 1),    -- Entrana fina
    ('VACUNO', 80, 31,  1500, '', 1),    -- Huesos limpios
    ('VACUNO', 81, 32,  2000, '', 1),    -- Grasa y sebo de recorte
    -- Cerdo
    ('CERDO',  1, 33,  5500, ' Cerdo', NULL), -- Media Res
    ('CERDO',  2, 34,  8000, ' Cerdo', 33),   -- Carre
    ('CERDO',  3, 35,  2500, ' Cerdo', 33),   -- Cabeza
    ('CERDO',  4, 36,  7500, ' Cerdo', 33),   -- Costilla
    ('CERDO',  5, 37,  8500, ' Cerdo', 33),   -- Churrasquito
    ('CERDO',  6, 38,  2000, ' Cerdo', 33),   -- Cuero
    ('CERDO',  7, 39,  2500, ' Cerdo', 33),   -- Grasa p/Chicharron
    ('CERDO',  8, 40,  9000, ' Cerdo', 33),   -- Matambre
    ('CERDO',  9, 41,  5500, ' Cerdo', 33),   -- Osobucco
    ('CERDO', 10, 42,  7000, ' Cerdo', 33),   -- Paleta
    ('CERDO', 11, 43,  3000, ' Cerdo', 33),   -- Patita
    ('CERDO', 12, 44,  7500, ' Cerdo', 33),   -- Pechito
    ('CERDO', 13, 45,  4500, ' Cerdo', 33),   -- Puchero
    ('CERDO', 14, 46,  9500, ' Cerdo', 33),   -- Pulpa Bondiola
    ('CERDO', 15, 47,  6000, ' Cerdo', 33),   -- Recorte
    ('CERDO', 16, 48,  3000, ' Cerdo', 33),   -- Rinon
    ('CERDO', 17, 49,  5000, ' Cerdo', 33),   -- Tocino
    ('CERDO', 18, 50,  7500, ' Cerdo', 33),   -- Pernil
    ('CERDO', 19, 51,  2500, ' Cerdo', 33),   -- Unto
    ('CERDO', 20, 52,  3500, ' Cerdo', 33),   -- Rabo
    ('CERDO', 21, 53,  9000, ' Cerdo', 33),   -- Solomillo Sucio
    ('CERDO', 22, 54,  5000, ' Cerdo', 33),   -- Lengua
    -- Embutidos
    ('ELABORADO', 100, 55, 7300, '', NULL),   -- Chorizo
    ('ELABORADO', 104, 56, 6900, '', NULL),   -- Morcilla
    ('ELABORADO', 106, 57, 7800, '', NULL);   -- Salchicha Parrillera

INSERT INTO corte
    (idempresa, codigo, corte, tipo, idcortemaestro, porcentaje, preciokg, porcentajehueso,
     independiente, desvioestandar, creado, mayorista, encierrestock, promedio, habilitado,
     idalicuotaiva, alicuotaiva, ingresorapidoembutido, nivel, pesable, puntostock)
SELECT :idempresa, v.codigo_nuevo, g.corte || v.sufijo, g.tipo, 0, g.porcentaje, v.precio,
       g.porcentajehueso, g.independiente, g.desvioestandar, now(), g.mayorista, g.encierrestock,
       g.promedio, true,
       CASE WHEN v.tipo_catalogo = 'ELABORADO' THEN 5 ELSE g.idalicuotaiva END,
       CASE WHEN v.tipo_catalogo = 'ELABORADO' THEN 21 ELSE g.alicuotaiva END,
       g.ingresorapidoembutido, g.nivel,
       g.pesable, g.puntostock
FROM demo_carniceria v
JOIN catalogoglobalproducto g ON g.tipo = v.tipo_catalogo AND g.codigo = v.codigo_catalogo
WHERE NOT EXISTS (SELECT 1 FROM corte c WHERE c.idempresa = :idempresa AND c.codigo = v.codigo_nuevo);

-- 2) Jerarquia: cada corte cuelga de su media res (por codigo nuevo dentro de la empresa).
UPDATE corte c
SET idcortemaestro = m.idcorte
FROM demo_carniceria v
JOIN corte m ON m.idempresa = :idempresa AND m.codigo = v.codigo_maestro_nuevo
WHERE c.idempresa = :idempresa AND c.codigo = v.codigo_nuevo AND v.codigo_maestro_nuevo IS NOT NULL;

-- Control: 57 productos (codigos 1..57) y 52 colgados de una media res (31 cortes vacunos + 21 de cerdo;
-- las 2 medias reses y los 3 embutidos quedan como raiz).
DO $$
DECLARE n int; hijos int;
BEGIN
    SELECT count(*) INTO n FROM corte
    WHERE idempresa = current_setting('app.id_empresa')::int AND codigo BETWEEN 1 AND 57;
    SELECT count(*) INTO hijos FROM corte
    WHERE idempresa = current_setting('app.id_empresa')::int AND codigo BETWEEN 1 AND 57 AND idcortemaestro > 0;
    IF n <> 57 OR hijos <> 52 THEN
        RAISE EXCEPTION 'Se esperaban 57 productos y 52 cortes colgados de una media res; hay % y %', n, hijos;
    END IF;
END $$;

COMMIT;
