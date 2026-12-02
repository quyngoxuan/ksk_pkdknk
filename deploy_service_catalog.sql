/* Danh mục dịch vụ khám và xét nghiệm */
SET XACT_ABORT ON;
BEGIN TRANSACTION;
GO

IF OBJECT_ID(N'dbo.ServiceCatalogs', N'U') IS NULL
CREATE TABLE dbo.ServiceCatalogs (
    ID INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_ServiceCatalogs PRIMARY KEY,
    NameService NVARCHAR(2000) NOT NULL,
    [Desc] NVARCHAR(2000) NULL,
    IsActive BIT NOT NULL CONSTRAINT DF_ServiceCatalogs_IsActive DEFAULT 1,
    CreatedAt DATETIME2(0) NOT NULL CONSTRAINT DF_ServiceCatalogs_CreatedAt DEFAULT SYSDATETIME(),
    UpdatedAt DATETIME2(0) NULL
);
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_ServiceCatalogs_IsActive_NameService' AND object_id = OBJECT_ID(N'dbo.ServiceCatalogs'))
CREATE INDEX IX_ServiceCatalogs_IsActive_NameService ON dbo.ServiceCatalogs(IsActive, NameService);
GO

COMMIT TRANSACTION;
GO
