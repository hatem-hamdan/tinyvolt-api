-- Allows Saudi orders to store Currency = SAR.
-- Run this on Somee. Do not run 003_FinalTinyVolt.sql.

IF EXISTS (
    SELECT 1
    FROM sys.check_constraints
    WHERE name = 'CK_Orders_Currency'
      AND parent_object_id = OBJECT_ID('dbo.Orders')
)
BEGIN
    ALTER TABLE dbo.Orders DROP CONSTRAINT CK_Orders_Currency;
END
GO

ALTER TABLE dbo.Orders
ADD CONSTRAINT CK_Orders_Currency
CHECK (Currency IN ('USD', 'GBP', 'SAR'));
GO
