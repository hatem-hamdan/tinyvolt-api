-- Sold count + customer reviews.
-- Display rating stays 4.5 and is never averaged from customer reviews.
-- Run this on Somee. Do not run 003_FinalTinyVolt.sql.

IF NOT EXISTS (SELECT 1 FROM dbo.StoreSettings WHERE SettingKey = N'SoldCount')
    INSERT INTO dbo.StoreSettings (SettingKey, SettingValue) VALUES (N'SoldCount', N'1842');

IF NOT EXISTS (SELECT 1 FROM dbo.StoreSettings WHERE SettingKey = N'DisplayRating')
    INSERT INTO dbo.StoreSettings (SettingKey, SettingValue) VALUES (N'DisplayRating', N'4.5');

IF NOT EXISTS (SELECT 1 FROM dbo.StoreSettings WHERE SettingKey = N'DisplayReviewCount')
    INSERT INTO dbo.StoreSettings (SettingKey, SettingValue) VALUES (N'DisplayReviewCount', N'86');
GO

IF OBJECT_ID(N'dbo.ProductReviews', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.ProductReviews
    (
        ReviewID int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_ProductReviews PRIMARY KEY,
        UserID int NOT NULL,
        Storefront varchar(20) NOT NULL,
        Stars tinyint NOT NULL,
        Body nvarchar(400) NOT NULL,
        CreatedAt datetime NOT NULL CONSTRAINT DF_ProductReviews_CreatedAt DEFAULT (GETUTCDATE()),
        CONSTRAINT FK_ProductReviews_Users FOREIGN KEY (UserID) REFERENCES dbo.Users (UserID),
        CONSTRAINT CK_ProductReviews_Stars CHECK (Stars BETWEEN 1 AND 5),
        CONSTRAINT CK_ProductReviews_Storefront CHECK (Storefront IN ('main', 'mini')),
        CONSTRAINT UQ_ProductReviews_UserStorefront UNIQUE (UserID, Storefront)
    );
END
GO

IF OBJECT_ID(N'dbo.trg_Orders_BumpSoldCount', N'TR') IS NULL
BEGIN
    EXEC(N'
    CREATE TRIGGER dbo.trg_Orders_BumpSoldCount
    ON dbo.Orders
    AFTER INSERT, UPDATE
    AS
    BEGIN
        SET NOCOUNT ON;

        DECLARE @new int = (
            SELECT COUNT(*)
            FROM inserted i
            LEFT JOIN deleted d ON d.OrderID = i.OrderID
            WHERE i.Status = N''Placed''
              AND (d.OrderID IS NULL OR ISNULL(d.Status, N'''') <> N''Placed'')
        );

        IF @new > 0
        BEGIN
            UPDATE dbo.StoreSettings
            SET SettingValue = CONVERT(varchar(20),
                CASE
                    WHEN ISNUMERIC(SettingValue) = 1 THEN CONVERT(int, SettingValue)
                    ELSE 1842
                END + @new)
            WHERE SettingKey = N''SoldCount'';
        END
    END
    ');
END
GO
