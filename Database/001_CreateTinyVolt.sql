IF DB_ID(N'TinyVolt') IS NULL
BEGIN
    CREATE DATABASE TinyVolt;
END
GO

USE TinyVolt;
GO

IF OBJECT_ID(N'dbo.Users', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.Users
    (
        UserID int IDENTITY(1, 1) NOT NULL,
        FullName nvarchar(100) NOT NULL,
        Email varchar(255) NOT NULL,
        PasswordHash varchar(255) NULL,
        Provider varchar(20) NOT NULL,
        CreatedAt datetime NOT NULL CONSTRAINT DF_Users_CreatedAt DEFAULT (GETDATE()),
        CONSTRAINT PK_Users PRIMARY KEY (UserID),
        CONSTRAINT UQ_Users_Email UNIQUE (Email),
        CONSTRAINT CK_Users_Provider CHECK (Provider = 'email' OR Provider = 'google')
    );
END
GO

IF OBJECT_ID(N'dbo.Products', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.Products
    (
        ProductID int IDENTITY(1, 1) NOT NULL,
        Name nvarchar(150) NOT NULL,
        Description nvarchar(1000) NOT NULL,
        Image1 varchar(500) NULL,
        Image2 varchar(500) NULL,
        Image3 varchar(500) NULL,
        CONSTRAINT PK_Products PRIMARY KEY (ProductID)
    );
END
GO

IF OBJECT_ID(N'dbo.Variants', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.Variants
    (
        VariantID int IDENTITY(1, 1) NOT NULL,
        ProductID int NOT NULL,
        Color varchar(20) NOT NULL,
        Capacity varchar(20) NOT NULL,
        PriceUSD decimal(10, 2) NOT NULL,
        PriceGBP decimal(10, 2) NOT NULL,
        CONSTRAINT PK_Variants PRIMARY KEY (VariantID),
        CONSTRAINT FK_Variants_Products FOREIGN KEY (ProductID) REFERENCES dbo.Products (ProductID),
        CONSTRAINT UQ_Variants_Product_Color_Capacity UNIQUE (ProductID, Color, Capacity),
        CONSTRAINT CK_Variants_Color CHECK (Color = 'Black' OR Color = 'White'),
        CONSTRAINT CK_Variants_Capacity CHECK (Capacity = '2000 mAh' OR Capacity = '4000 mAh'),
        CONSTRAINT CK_Variants_PriceUSD CHECK (PriceUSD >= 0),
        CONSTRAINT CK_Variants_PriceGBP CHECK (PriceGBP >= 0)
    );
END
GO

IF OBJECT_ID(N'dbo.Orders', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.Orders
    (
        OrderID int IDENTITY(1, 1) NOT NULL,
        OrderNumber varchar(20) NOT NULL,
        UserID int NOT NULL,
        FullName nvarchar(100) NOT NULL,
        Email varchar(255) NOT NULL,
        AddressLine nvarchar(255) NOT NULL,
        City nvarchar(100) NOT NULL,
        PostalCode varchar(20) NOT NULL,
        Country nvarchar(100) NOT NULL,
        Currency char(3) NOT NULL,
        Total decimal(10, 2) NOT NULL,
        Status varchar(20) NOT NULL CONSTRAINT DF_Orders_Status DEFAULT ('Placed'),
        TrackingNumber varchar(50) NULL,
        PaypalOrderId varchar(40) NULL,
        CreatedAt datetime NOT NULL CONSTRAINT DF_Orders_CreatedAt DEFAULT (GETDATE()),
        CONSTRAINT PK_Orders PRIMARY KEY (OrderID),
        CONSTRAINT UQ_Orders_OrderNumber UNIQUE (OrderNumber),
        CONSTRAINT FK_Orders_Users FOREIGN KEY (UserID) REFERENCES dbo.Users (UserID),
        CONSTRAINT CK_Orders_Currency CHECK (Currency = 'USD' OR Currency = 'GBP'),
        CONSTRAINT CK_Orders_Total CHECK (Total >= 0),
        CONSTRAINT CK_Orders_Status CHECK (Status = 'Placed' OR Status = 'Preparing' OR Status = 'Shipped' OR Status = 'Delivered')
    );
END
GO

SET QUOTED_IDENTIFIER ON;
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'UQ_Orders_PaypalOrderId' AND object_id = OBJECT_ID(N'dbo.Orders'))
    CREATE UNIQUE INDEX UQ_Orders_PaypalOrderId ON dbo.Orders (PaypalOrderId) WHERE PaypalOrderId IS NOT NULL;
GO

IF OBJECT_ID(N'dbo.OrderItems', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.OrderItems
    (
        OrderItemID int IDENTITY(1, 1) NOT NULL,
        OrderID int NOT NULL,
        VariantID int NOT NULL,
        Color varchar(20) NOT NULL,
        Capacity varchar(20) NOT NULL,
        Quantity int NOT NULL,
        UnitPrice decimal(10, 2) NOT NULL,
        LineTotal decimal(10, 2) NOT NULL,
        CONSTRAINT PK_OrderItems PRIMARY KEY (OrderItemID),
        CONSTRAINT FK_OrderItems_Orders FOREIGN KEY (OrderID) REFERENCES dbo.Orders (OrderID),
        CONSTRAINT FK_OrderItems_Variants FOREIGN KEY (VariantID) REFERENCES dbo.Variants (VariantID),
        CONSTRAINT CK_OrderItems_Quantity CHECK (Quantity > 0),
        CONSTRAINT CK_OrderItems_UnitPrice CHECK (UnitPrice >= 0),
        CONSTRAINT CK_OrderItems_LineTotal CHECK (LineTotal >= 0)
    );
END
GO

IF NOT EXISTS (SELECT 1 FROM dbo.Products)
BEGIN
    INSERT INTO dbo.Products (Name, Description)
    VALUES
    (
        N'Keychain Power Bank',
        N'A pocket-sized power bank with built-in Lightning and USB-C cables, a keyring loop, and an LED flashlight.'
    );
END
GO

DECLARE @ProductID int = (SELECT TOP (1) ProductID FROM dbo.Products ORDER BY ProductID);

IF NOT EXISTS (SELECT 1 FROM dbo.Variants WHERE ProductID = @ProductID AND Color = 'Black' AND Capacity = '2000 mAh')
    INSERT INTO dbo.Variants (ProductID, Color, Capacity, PriceUSD, PriceGBP) VALUES (@ProductID, 'Black', '2000 mAh', 17.99, 14.99);

IF NOT EXISTS (SELECT 1 FROM dbo.Variants WHERE ProductID = @ProductID AND Color = 'White' AND Capacity = '2000 mAh')
    INSERT INTO dbo.Variants (ProductID, Color, Capacity, PriceUSD, PriceGBP) VALUES (@ProductID, 'White', '2000 mAh', 17.99, 14.99);

IF NOT EXISTS (SELECT 1 FROM dbo.Variants WHERE ProductID = @ProductID AND Color = 'Black' AND Capacity = '4000 mAh')
    INSERT INTO dbo.Variants (ProductID, Color, Capacity, PriceUSD, PriceGBP) VALUES (@ProductID, 'Black', '4000 mAh', 24.99, 19.99);

IF NOT EXISTS (SELECT 1 FROM dbo.Variants WHERE ProductID = @ProductID AND Color = 'White' AND Capacity = '4000 mAh')
    INSERT INTO dbo.Variants (ProductID, Color, Capacity, PriceUSD, PriceGBP) VALUES (@ProductID, 'White', '4000 mAh', 24.99, 19.99);
GO
