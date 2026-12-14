/*
    Run inside the existing hosted database.
    Records store visits and add-to-bag events for the admin panel.
*/

IF OBJECT_ID(N'dbo.Visits', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.Visits
    (
        VisitID int IDENTITY(1, 1) NOT NULL,
        IpAddress varchar(45) NOT NULL,
        CreatedAt datetime NOT NULL CONSTRAINT DF_Visits_CreatedAt DEFAULT (GETDATE()),
        CONSTRAINT PK_Visits PRIMARY KEY (VisitID)
    );
END
GO

IF OBJECT_ID(N'dbo.CartEvents', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.CartEvents
    (
        CartEventID int IDENTITY(1, 1) NOT NULL,
        UserID int NULL,
        VariantID int NOT NULL,
        Quantity int NOT NULL,
        IpAddress varchar(45) NULL,
        CreatedAt datetime NOT NULL CONSTRAINT DF_CartEvents_CreatedAt DEFAULT (GETDATE()),
        CONSTRAINT PK_CartEvents PRIMARY KEY (CartEventID),
        CONSTRAINT FK_CartEvents_Users FOREIGN KEY (UserID) REFERENCES dbo.Users (UserID),
        CONSTRAINT FK_CartEvents_Variants FOREIGN KEY (VariantID) REFERENCES dbo.Variants (VariantID),
        CONSTRAINT CK_CartEvents_Quantity CHECK (Quantity > 0)
    );
END
ELSE IF COL_LENGTH(N'dbo.CartEvents', N'IpAddress') IS NULL
BEGIN
    ALTER TABLE dbo.CartEvents ADD IpAddress varchar(45) NULL;
END
GO
