/* Liên kết đơn vị với danh mục dịch vụ */
SET XACT_ABORT ON;
BEGIN TRANSACTION;
GO

IF COL_LENGTH(N'dbo.Companys', N'IDServiceCatalogs') IS NULL
ALTER TABLE dbo.Companys ADD IDServiceCatalogs INT NULL;
GO

IF NOT EXISTS (SELECT 1 FROM sys.foreign_keys WHERE name = N'FK_Companys_ServiceCatalogs')
    AND OBJECT_ID(N'dbo.ServiceCatalogs', N'U') IS NOT NULL
ALTER TABLE dbo.Companys
ADD CONSTRAINT FK_Companys_ServiceCatalogs
FOREIGN KEY (IDServiceCatalogs) REFERENCES dbo.ServiceCatalogs(ID);
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_Companys_IDServiceCatalogs' AND object_id = OBJECT_ID(N'dbo.Companys'))
CREATE INDEX IX_Companys_IDServiceCatalogs ON dbo.Companys(IDServiceCatalogs);
GO

COMMIT TRANSACTION;
GO
