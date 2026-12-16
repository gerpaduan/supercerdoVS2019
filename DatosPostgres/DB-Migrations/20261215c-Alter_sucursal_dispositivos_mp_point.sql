-- Mercado Pago Point por titular (2026-12-15, ver docs/DECISIONS.md "Mercado Pago Point por titular"):
--  - sucursal.permitirpointsotrostitulares: si la sucursal ademas de los Points de su titular activo puede usar los de
--    otros titulares de la empresa (apagado por defecto). Sin titular activo se ven todos igual.
--  - dispositivosseguros.idsucursal / idpointpredeterminado: la "caja" es la PC autorizada; su Point por defecto.
-- Aditiva e idempotente; no cambia nada de lo que ya funciona (columnas nuevas con default / nulas).
-- Rol: carnisys_admin.

ALTER TABLE sucursal ADD COLUMN IF NOT EXISTS permitirpointsotrostitulares boolean NOT NULL DEFAULT false;

ALTER TABLE dispositivosseguros ADD COLUMN IF NOT EXISTS idsucursal integer;
ALTER TABLE dispositivosseguros ADD COLUMN IF NOT EXISTS idpointpredeterminado integer;
