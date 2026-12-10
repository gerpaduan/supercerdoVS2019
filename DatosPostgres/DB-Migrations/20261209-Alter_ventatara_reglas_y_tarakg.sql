-- Reglas de tara de balanza (2026-12-09, ver docs/DECISIONS.md "Taras de balanza"). Reemplaza el "cruce sin cero" del
-- 2026-12-07: el POS ya no registra episodios de negativo, sino ADVERTENCIAS de las reglas de tara y como las resolvio el cajero.
--  - ventataraepisodio.tipo suma TARA_VENTA_ANTERIOR, TARA_CONSUMIDA, TARA_REPETIDA, TARA_VENCIDA (los viejos quedan para las
--    filas ya guardadas en la VPS; 20261207 ya esta desplegada y no se edita).
--  - ventataraepisodio.motivocierre suma CONFIRMADA (registro igual) y DESCARTADA (volvio a tarar, movio la bolsa o cambio de
--    producto). Columna nueva confirmacion: ESPACIO o BOTON, solo con CONFIRMADA.
--  - lineaventa.tarakg / lineaexpendio.tarakg: tara que tenia la balanza al pesar la linea (NULL = sin tara o no pesada).
-- Aditiva e idempotente. ORDEN DE DEPLOY: correr ANTES de publicar el codigo, conectado a 'carnisys' con carnisys_admin.

ALTER TABLE ventataraepisodio DROP CONSTRAINT IF EXISTS ck_ventataraepisodio_tipo;
ALTER TABLE ventataraepisodio ADD CONSTRAINT ck_ventataraepisodio_tipo CHECK (tipo IN (
    'TARA_VENTA_ANTERIOR', 'TARA_CONSUMIDA', 'TARA_REPETIDA', 'TARA_VENCIDA',
    'CRUCE_SIN_CERO', 'VENTA_PREVIA_A_NEGATIVO', 'TARA_QUITADA_EN_NEGATIVO'));

ALTER TABLE ventataraepisodio DROP CONSTRAINT IF EXISTS ck_ventataraepisodio_motivo;
ALTER TABLE ventataraepisodio ADD CONSTRAINT ck_ventataraepisodio_motivo CHECK (motivocierre IN (
    'CONFIRMADA', 'DESCARTADA', 'CIERRE_PESTANA', 'CERO', 'TARA_BORRADA', 'SALIDA'));

ALTER TABLE ventataraepisodio ADD COLUMN IF NOT EXISTS confirmacion varchar(10);
ALTER TABLE ventataraepisodio DROP CONSTRAINT IF EXISTS ck_ventataraepisodio_confirmacion;
ALTER TABLE ventataraepisodio ADD CONSTRAINT ck_ventataraepisodio_confirmacion CHECK (confirmacion IS NULL OR confirmacion IN ('ESPACIO', 'BOTON'));

ALTER TABLE lineaventa ADD COLUMN IF NOT EXISTS tarakg numeric(10,3);
ALTER TABLE lineaexpendio ADD COLUMN IF NOT EXISTS tarakg numeric(10,3);
