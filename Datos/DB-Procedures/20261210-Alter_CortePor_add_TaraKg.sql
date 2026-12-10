-- Tara de balanza por linea en las pantallas de carga (2026-12-10, ver docs/DECISIONS.md "Taras de balanza"): la tara que
-- tenia la balanza al pesar cada linea de un Movimiento, un Stock o un Elaborado desde WebCore (NULL = sin tara, tipeada o
-- linea vieja). Bases SuperCerdo de SM y SL. Los SP agregarCortePorMovimiento / agregarCortePorCompra /
-- agregarCortePorEmbutido NO se tocan (el CarniSys de escritorio los sigue llamando igual): WebCore inserta con el SP y
-- despues completa taraKg. Aditivo e idempotente.
-- ORDEN DE DEPLOY: correr ANTES de publicar el codigo de WebCore (sin la columna la tara no se guarda).

IF COL_LENGTH('dbo.CortePorMovimiento', 'taraKg') IS NULL
    ALTER TABLE dbo.CortePorMovimiento ADD taraKg decimal(10,3) NULL;
GO

IF COL_LENGTH('dbo.CortePorCompra', 'taraKg') IS NULL
    ALTER TABLE dbo.CortePorCompra ADD taraKg decimal(10,3) NULL;
GO

IF COL_LENGTH('dbo.CortePorEmbutido', 'taraKg') IS NULL
    ALTER TABLE dbo.CortePorEmbutido ADD taraKg decimal(10,3) NULL;
GO
