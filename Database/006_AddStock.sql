/*
    Run inside the existing hosted database.
    Each step is its own batch so SQL Server sees the new column before using it.
*/

IF COL_LENGTH(N'dbo.Variants', N'Stock') IS NULL
    ALTER TABLE dbo.Variants ADD Stock int NOT NULL CONSTRAINT DF_Variants_Stock DEFAULT 0;
GO

UPDATE dbo.Variants
SET Stock = 1
WHERE Color = N'Black'
  AND Capacity IN (N'2000 mAh', N'4000 mAh')
  AND Stock = 0
  AND NOT EXISTS (SELECT 1 FROM dbo.Variants WHERE Color = N'Black' AND Stock > 0);
GO

IF NOT EXISTS (SELECT 1 FROM sys.check_constraints WHERE name = N'CK_Variants_Stock')
    ALTER TABLE dbo.Variants ADD CONSTRAINT CK_Variants_Stock CHECK (Stock >= 0);
GO
