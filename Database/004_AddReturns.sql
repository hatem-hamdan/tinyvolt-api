/*
    TinyVolt returns.
    Run this inside the database you already use.
    In SSMS, select that database first, then run the whole file.
    This only adds the return tables. It does not delete anything.
    Do not run 003_FinalTinyVolt.sql on the hosted server. That file deletes the database.
*/

SET QUOTED_IDENTIFIER ON;
GO

IF OBJECT_ID(N'dbo.Returns', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.Returns
    (
        ReturnID int IDENTITY(1, 1) NOT NULL,
        ReturnNumber varchar(20) NOT NULL,
        OrderID int NOT NULL,
        UserID int NOT NULL,
        Status varchar(20) NOT NULL CONSTRAINT DF_Returns_Status DEFAULT ('Requested'),
        Reason nvarchar(500) NOT NULL,
        CreatedAt datetime NOT NULL CONSTRAINT DF_Returns_CreatedAt DEFAULT (GETDATE()),
        UpdatedAt datetime NULL,
        CONSTRAINT PK_Returns PRIMARY KEY (ReturnID),
        CONSTRAINT UQ_Returns_ReturnNumber UNIQUE (ReturnNumber),
        CONSTRAINT FK_Returns_Orders FOREIGN KEY (OrderID) REFERENCES dbo.Orders (OrderID),
        CONSTRAINT FK_Returns_Users FOREIGN KEY (UserID) REFERENCES dbo.Users (UserID),
        CONSTRAINT CK_Returns_Status CHECK (Status = 'Requested' OR Status = 'Rejected' OR Status = 'Refunded')
    );
END
GO

IF OBJECT_ID(N'dbo.ReturnItems', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.ReturnItems
    (
        ReturnItemID int IDENTITY(1, 1) NOT NULL,
        ReturnID int NOT NULL,
        OrderItemID int NOT NULL,
        Quantity int NOT NULL,
        CONSTRAINT PK_ReturnItems PRIMARY KEY (ReturnItemID),
        CONSTRAINT UQ_ReturnItems_Return_OrderItem UNIQUE (ReturnID, OrderItemID),
        CONSTRAINT FK_ReturnItems_Returns FOREIGN KEY (ReturnID) REFERENCES dbo.Returns (ReturnID),
        CONSTRAINT FK_ReturnItems_OrderItems FOREIGN KEY (OrderItemID) REFERENCES dbo.OrderItems (OrderItemID),
        CONSTRAINT CK_ReturnItems_Quantity CHECK (Quantity > 0)
    );
END
GO