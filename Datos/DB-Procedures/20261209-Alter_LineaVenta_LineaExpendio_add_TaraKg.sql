-- Tara de balanza por linea (2026-12-09, ver docs/DECISIONS.md "Taras de balanza"): la tara que tenia la balanza al pesar
-- cada linea en el POS de WebCore (NULL = sin tara, tipeada, de etiqueta o venta vieja). Bases SuperCerdo de SM y SL.
-- Los SP agregarLineaVenta / agregarLineaExpendio NO se tocan (el CarniSys de escritorio los sigue llamando igual): WebCore
-- inserta con el SP y despues completa taraKg con un UPDATE por id. Aditivo e idempotente.
-- ORDEN DE DEPLOY: correr ANTES de publicar el codigo de WebCore (si no, el UPDATE falla con "nombre de columna no valido").

IF COL_LENGTH('dbo.LineaVenta', 'taraKg') IS NULL
    ALTER TABLE dbo.LineaVenta ADD taraKg decimal(10,3) NULL;
GO

IF COL_LENGTH('dbo.LineaExpendio', 'taraKg') IS NULL
    ALTER TABLE dbo.LineaExpendio ADD taraKg decimal(10,3) NULL;
GO
