/*
    TinyVolt, full database, built from scratch.
    This deletes the existing TinyVolt database and creates it again.
    Run the whole file in SSMS.

    After it finishes, make your account an admin once that account exists:
    UPDATE dbo.Users SET Role = 'Admin' WHERE Email = 'you@example.com';
*/

USE master;
GO

IF DB_ID(N'TinyVolt') IS NOT NULL
BEGIN
    ALTER DATABASE TinyVolt SET SINGLE_USER WITH ROLLBACK IMMEDIATE;
    DROP DATABASE TinyVolt;
END
GO

CREATE DATABASE TinyVolt;
GO

USE TinyVolt;
GO

SET QUOTED_IDENTIFIER ON;
GO

CREATE TABLE dbo.Users
(
    UserID int IDENTITY(1, 1) NOT NULL,
    FullName nvarchar(100) NOT NULL,
    Email varchar(255) NOT NULL,
    PasswordHash varchar(255) NULL,
    Provider varchar(20) NOT NULL,
    Role varchar(20) NOT NULL CONSTRAINT DF_Users_Role DEFAULT ('Customer'),
    CreatedAt datetime NOT NULL CONSTRAINT DF_Users_CreatedAt DEFAULT (GETDATE()),
    CONSTRAINT PK_Users PRIMARY KEY (UserID),
    CONSTRAINT UQ_Users_Email UNIQUE (Email),
    CONSTRAINT CK_Users_Provider CHECK (Provider = 'email' OR Provider = 'google'),
    CONSTRAINT CK_Users_Role CHECK (Role = 'Customer' OR Role = 'Admin')
);
GO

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
GO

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
GO

CREATE TABLE dbo.Orders
(
    OrderID int IDENTITY(1, 1) NOT NULL,
    OrderNumber varchar(20) NOT NULL,
    UserID int NOT NULL,
    FullName nvarchar(100) NOT NULL,
    Email varchar(255) NOT NULL,
    Phone nvarchar(30) NULL,
    AddressLine nvarchar(255) NOT NULL,
    City nvarchar(100) NOT NULL,
    Region nvarchar(100) NULL,
    PostalCode varchar(20) NOT NULL,
    Country nvarchar(100) NOT NULL,
    Currency char(3) NOT NULL,
    ShippingAmount decimal(10, 2) NOT NULL CONSTRAINT DF_Orders_ShippingAmount DEFAULT (0),
    Total decimal(10, 2) NOT NULL,
    Status varchar(20) NOT NULL CONSTRAINT DF_Orders_Status DEFAULT ('Placed'),
    TrackingNumber varchar(50) NULL,
    PaypalOrderId varchar(40) NULL,
    CreatedAt datetime NOT NULL CONSTRAINT DF_Orders_CreatedAt DEFAULT (GETDATE()),
    CONSTRAINT PK_Orders PRIMARY KEY (OrderID),
    CONSTRAINT UQ_Orders_OrderNumber UNIQUE (OrderNumber),
    CONSTRAINT FK_Orders_Users FOREIGN KEY (UserID) REFERENCES dbo.Users (UserID),
    CONSTRAINT CK_Orders_Currency CHECK (Currency = 'USD' OR Currency = 'GBP'),
    CONSTRAINT CK_Orders_ShippingAmount CHECK (ShippingAmount >= 0),
    CONSTRAINT CK_Orders_Total CHECK (Total >= 0),
    CONSTRAINT CK_Orders_Status CHECK (Status = 'Placed' OR Status = 'Preparing' OR Status = 'Shipped' OR Status = 'Delivered')
);
GO

CREATE UNIQUE INDEX UQ_Orders_PaypalOrderId
    ON dbo.Orders (PaypalOrderId)
    WHERE PaypalOrderId IS NOT NULL;
GO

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
GO

CREATE TABLE dbo.OrderMessages
(
    MessageID int IDENTITY(1, 1) NOT NULL,
    OrderID int NOT NULL,
    SenderUserID int NOT NULL,
    SenderRole varchar(20) NOT NULL,
    Body nvarchar(1000) NOT NULL,
    CreatedAt datetime NOT NULL CONSTRAINT DF_OrderMessages_CreatedAt DEFAULT (GETDATE()),
    CONSTRAINT PK_OrderMessages PRIMARY KEY (MessageID),
    CONSTRAINT FK_OrderMessages_Orders FOREIGN KEY (OrderID) REFERENCES dbo.Orders (OrderID),
    CONSTRAINT FK_OrderMessages_Users FOREIGN KEY (SenderUserID) REFERENCES dbo.Users (UserID),
    CONSTRAINT CK_OrderMessages_SenderRole CHECK (SenderRole = 'Customer' OR SenderRole = 'Admin')
);
GO

CREATE TABLE dbo.CartEvents
(
    CartEventID int IDENTITY(1, 1) NOT NULL,
    UserID int NULL,
    VariantID int NOT NULL,
    Quantity int NOT NULL,
    CreatedAt datetime NOT NULL CONSTRAINT DF_CartEvents_CreatedAt DEFAULT (GETDATE()),
    CONSTRAINT PK_CartEvents PRIMARY KEY (CartEventID),
    CONSTRAINT FK_CartEvents_Users FOREIGN KEY (UserID) REFERENCES dbo.Users (UserID),
    CONSTRAINT FK_CartEvents_Variants FOREIGN KEY (VariantID) REFERENCES dbo.Variants (VariantID),
    CONSTRAINT CK_CartEvents_Quantity CHECK (Quantity > 0)
);
GO

CREATE TABLE dbo.Visits
(
    VisitID int IDENTITY(1, 1) NOT NULL,
    IpAddress varchar(45) NOT NULL,
    CreatedAt datetime NOT NULL CONSTRAINT DF_Visits_CreatedAt DEFAULT (GETDATE()),
    CONSTRAINT PK_Visits PRIMARY KEY (VisitID)
);
GO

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
GO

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
GO

INSERT INTO dbo.Products (Name, Description)
VALUES
(
    N'Keychain Power Bank',
    N'A pocket-sized power bank with built-in Lightning and USB-C cables, a keyring loop, and an LED flashlight.'
);
GO

DECLARE @ProductID int = (SELECT ProductID FROM dbo.Products);

INSERT INTO dbo.Variants (ProductID, Color, Capacity, PriceUSD, PriceGBP)
VALUES
    (@ProductID, 'Black', '2000 mAh', 24.99, 19.99),
    (@ProductID, 'White', '2000 mAh', 24.99, 19.99),
    (@ProductID, 'Black', '4000 mAh', 34.99, 27.99),
    (@ProductID, 'White', '4000 mAh', 34.99, 27.99);
GO
