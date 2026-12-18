-- Empresas demo (2026-12-18, ver docs/DECISIONS.md "Empresas demo para mostrar a clientes"):
-- una empresa marcada es_demo sirve para que un cliente pruebe el sistema dentro de la base de
-- produccion. Si contrata, se le saca la marca y sigue con lo que cargo; si no, se elimina.
--
-- Regla dura en la base (no solo en la pantalla): una empresa demo SOLO puede facturar en
-- homologacion de AFIP. AFIP.AfipEntorno.EsHomologacion considera homologacion cualquier valor que
-- contenga "HOMO" (vacio = produccion), y el CHECK usa el mismo criterio. Asi ningun camino
-- (pantalla, script, otra sesion) puede dejar una demo emitiendo comprobantes reales.
--
-- Idempotente. Correr conectado a 'carnisys' con el rol carnisys_admin (dueno de las tablas).
-- Va ANTES que el codigo nuevo (el codigo lee/escribe empresas.es_demo).

ALTER TABLE empresas
    ADD COLUMN IF NOT EXISTS es_demo boolean NOT NULL DEFAULT false;

DO $$
BEGIN
    IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'ck_empresas_demo_solo_homologacion') THEN
        ALTER TABLE empresas
            ADD CONSTRAINT ck_empresas_demo_solo_homologacion
            CHECK (NOT es_demo OR upper(coalesce(entorno_homo_prod, '')) LIKE '%HOMO%');
    END IF;
END $$;

-- "Copiar productos de una empresa demo" al dar de alta una empresa corre con el rol de
-- super-admin (SET LOCAL ROLE carnisys_sysadmin_bypass). BYPASSRLS no exime de los GRANT de
-- objeto: corte ya los tiene; tiposproducto (los tipos propios de la demo) no.
GRANT SELECT, INSERT ON tiposproducto TO carnisys_sysadmin_bypass;
