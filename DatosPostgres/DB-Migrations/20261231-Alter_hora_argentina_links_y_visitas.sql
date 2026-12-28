-- Hora argentina en los links de comprobantes y en las visitas (2026-12-27, ver docs/DECISIONS.md "Visitas y publicidad").
-- La base de la VPS trabaja en UTC: now() guardaba 3 horas de mas (fecha de envio, vencimiento, mes y dia de la visita).
-- Se fija la hora en las funciones y en los valores por defecto de estas dos tablas; el resto de la base no cambia.
-- Aditiva e idempotente. ORDEN DE DEPLOY: despues de 20261230, junto con el codigo, con el rol carnisys_admin.

ALTER TABLE comprobantelink ALTER COLUMN creado SET DEFAULT (now() AT TIME ZONE 'America/Argentina/Buenos_Aires');
ALTER TABLE visitaweb ALTER COLUMN fecha SET DEFAULT (now() AT TIME ZONE 'America/Argentina/Buenos_Aires');

ALTER FUNCTION comprobantelink_ver(text) SET timezone = 'America/Argentina/Buenos_Aires';
ALTER FUNCTION comprobantelink_descargar(text) SET timezone = 'America/Argentina/Buenos_Aires';
ALTER FUNCTION comprobantelink_visto(text) SET timezone = 'America/Argentina/Buenos_Aires';
ALTER FUNCTION visitaweb_hash(text) SET timezone = 'America/Argentina/Buenos_Aires';
ALTER FUNCTION visitaweb_registrar(text, text, text, text, boolean) SET timezone = 'America/Argentina/Buenos_Aires';
ALTER FUNCTION visitaweb_escribio(text) SET timezone = 'America/Argentina/Buenos_Aires';
