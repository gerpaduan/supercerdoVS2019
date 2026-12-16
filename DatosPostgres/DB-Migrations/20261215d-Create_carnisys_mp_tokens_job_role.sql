-- Rol del job diario que renueva los tokens de Mercado Pago de TODAS las empresas (2026-12-15, ver docs/DECISIONS.md
-- "Mercado Pago Point por titular"). Pedido del usuario: el job usa un rol restringido que solo lee y actualiza
-- mp_cuentas.
--
-- CORRER COMO SUPERUSUARIO (postgres): carnisys_admin no tiene CREATEROLE (verificado el 2026-12-15 contra la base
-- local: "Solo los roles con el atributo CREATEROLE pueden crear roles"), mismo caso que 20260821b / 20260825b.
-- Requiere que 20261215b (tablas mp_*) ya este aplicada. Idempotente.
--
-- A diferencia de carnisys_usuarios_bypass NO es BYPASSRLS: ve todas las filas SOLO por la policy propia de abajo, que
-- existe unicamente en mp_cuentas. En cualquier otra tabla no tiene GRANT y, aunque se le diera uno por error, la RLS
-- por idempresa lo seguiria filtrando. NOLOGIN: nadie se conecta con este rol; se asume con SET LOCAL ROLE desde una
-- sesion de carnisys_user (ver DatosPostgres/MpCuentaPg.cs) y el efecto muere con la transaccion.

DO $$
BEGIN
    IF NOT EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'carnisys_mp_tokens_job') THEN
        CREATE ROLE carnisys_mp_tokens_job NOLOGIN;
    END IF;
END $$;

GRANT SELECT, UPDATE ON mp_cuentas TO carnisys_mp_tokens_job;

DROP POLICY IF EXISTS mp_cuentas_job ON mp_cuentas;
CREATE POLICY mp_cuentas_job ON mp_cuentas FOR ALL TO carnisys_mp_tokens_job USING (true) WITH CHECK (true);

-- INHERIT FALSE es OBLIGATORIO (Postgres 16+): una policy "TO rol" alcanza tambien a los miembros que heredan el rol.
-- Con la membresia comun, carnisys_user veia las cuentas de TODAS las empresas aun con el tenant fijado (encontrado
-- probando esta migracion contra la base local el 2026-12-15). Sin herencia, la policy solo aplica despues del
-- SET LOCAL ROLE explicito; SET TRUE es lo que permite ese SET ROLE. Si la membresia ya existia, GRANT la actualiza.
GRANT carnisys_mp_tokens_job TO carnisys_user WITH INHERIT FALSE, SET TRUE;
