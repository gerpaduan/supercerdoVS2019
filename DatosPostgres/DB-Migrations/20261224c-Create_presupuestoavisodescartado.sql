-- Avisos de presupuestos por vencer o vencidos: quien descarto cada uno (2026-12-24, ver docs/DECISIONS.md, 2026-12-24 (d)).
-- El descarte es por usuario y para siempre: vale para el presupuesto, aunque despues se extienda y vuelva a vencer.
-- Aditiva e idempotente. ORDEN DE DEPLOY: correr ANTES de publicar el codigo, conectado a 'carnisys' con carnisys_admin.

CREATE TABLE IF NOT EXISTS presupuestoavisodescartado (
    idempresa   integer   NOT NULL,
    idusuario   integer   NOT NULL,
    idexpendio  integer   NOT NULL,
    creado      timestamp NOT NULL DEFAULT now(),
    PRIMARY KEY (idempresa, idusuario, idexpendio)
);

ALTER TABLE presupuestoavisodescartado ENABLE ROW LEVEL SECURITY;
DROP POLICY IF EXISTS presupuestoavisodescartado_rls ON presupuestoavisodescartado;
CREATE POLICY presupuestoavisodescartado_rls ON presupuestoavisodescartado FOR ALL
    USING (current_setting('app.id_empresa', true) IS NOT NULL AND current_setting('app.id_empresa', true) <> ''
           AND idempresa = current_setting('app.id_empresa', true)::int)
    WITH CHECK (idempresa = current_setting('app.id_empresa', true)::int);

GRANT SELECT, INSERT, UPDATE ON presupuestoavisodescartado TO carnisys_user, cs_admin_pg;

-- Reversion: DROP TABLE presupuestoavisodescartado;
