SET QUOTED_IDENTIFIER ON;
GO
USE TinyVolt;
GO

IF COL_LENGTH(N'dbo.Orders', N'PaypalOrderId') IS NULL
BEGIN
    ALTER TABLE dbo.Orders ADD PaypalOrderId varchar(40) NULL;
END
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'UQ_Orders_PaypalOrderId' AND object_id = OBJECT_ID(N'dbo.Orders'))
    CREATE UNIQUE INDEX UQ_Orders_PaypalOrderId ON dbo.Orders (PaypalOrderId) WHERE PaypalOrderId IS NOT NULL;
GO
