-- Control de stock provisorio (2026-12-24, ver docs/DECISIONS.md): tipo de registro nuevo 'Control Stock' en compras (no cuenta
-- para el stock) y el ajuste que sale de el, con constancia por producto de lo que calculo el sistema y lo que se toco a mano.
-- Aditiva e idempotente: todas las columnas aceptan NULL y los registros existentes no cambian.
-- ORDEN DE DEPLOY: correr ANTES de publicar el codigo, conectado a 'carnisys' con carnisys_admin.

-- Resultado del control al guardarlo (kg que faltaron y sobraron, en positivo) y cierre contra el que se comparo.
-- NULL = el registro no es un control o la sucursal no tenia un cierre anterior.
ALTER TABLE compras ADD COLUMN IF NOT EXISTS controlfalta numeric(14,3);
ALTER TABLE compras ADD COLUMN IF NOT EXISTS controlsobra numeric(14,3);
ALTER TABLE compras ADD COLUMN IF NOT EXISTS controlcierre timestamp without time zone;

-- Lineas de un ajuste generado desde un control: cantidad que calculo el sistema y, si se cambio a mano, quien y cuando.
ALTER TABLE corteporcompra ADD COLUMN IF NOT EXISTS cantcalculada numeric(14,3);
ALTER TABLE corteporcompra ADD COLUMN IF NOT EXISTS modificadopor integer;
ALTER TABLE corteporcompra ADD COLUMN IF NOT EXISTS modificadofecha timestamp without time zone;
