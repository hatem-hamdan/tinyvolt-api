/*
    Run inside the existing hosted database.
    Stock is the number of pieces on hand for each color and capacity.
    The UPDATE is dynamic so SQL Server compiles it after the column exists.
*/

IF COL_LENGTH(N'dbo.Variants', N'Stock') IS NULL
    EXEC(N'ALTER TABLE dbo.Variants ADD Stock int NOT NULL CONSTRAINT DF_Variants_Stock DEFAULT 0; UPDATE dbo.Variants SET Stock = 1 WHERE Color = N''Black'' AND Capacity IN (N''2000 mAh'', N''4000 mAh'');');
GO

IF NOT EXISTS (SELECT 1 FROM sys.check_constraints WHERE name = N'CK_Variants_Stock')
    ALTER TABLE dbo.Variants ADD CONSTRAINT CK_Variants_Stock CHECK (Stock >= 0);
GO
