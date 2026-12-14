-- Drops every currency check on Orders, even if SQL Server named it something else.
-- Then allows SAR. Run this on Somee. Do not run 003_FinalTinyVolt.sql.

DECLARE @sql nvarchar(max) = N'';

SELECT @sql = @sql + N'ALTER TABLE dbo.Orders DROP CONSTRAINT ' + QUOTENAME(name) + N';'
FROM sys.check_constraints
WHERE parent_object_id = OBJECT_ID(N'dbo.Orders')
  AND definition LIKE N'%Currency%'
  AND definition NOT LIKE N'%SAR%';

IF @sql <> N''
    EXEC sp_executesql @sql;

IF NOT EXISTS (
    SELECT 1
    FROM sys.check_constraints
    WHERE parent_object_id = OBJECT_ID(N'dbo.Orders')
      AND definition LIKE N'%SAR%'
)
    ALTER TABLE dbo.Orders ADD CONSTRAINT CK_Orders_Currency CHECK (Currency IN ('USD', 'GBP', 'SAR'));

IF OBJECT_ID(N'dbo.trg_Orders_BumpSoldCount', N'TR') IS NOT NULL
    DROP TRIGGER dbo.trg_Orders_BumpSoldCount;
