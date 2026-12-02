/* Danh mục chức danh và bác sĩ */
SET XACT_ABORT ON;
BEGIN TRANSACTION;
GO

IF OBJECT_ID(N'dbo.TitleCatalogs', N'U') IS NULL
CREATE TABLE dbo.TitleCatalogs (
    ID INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_TitleCatalogs PRIMARY KEY,
    NameTitle NVARCHAR(300) NOT NULL,
    IsActive BIT NOT NULL CONSTRAINT DF_TitleCatalogs_IsActive DEFAULT 1,
    CreatedAt DATETIME2(0) NOT NULL CONSTRAINT DF_TitleCatalogs_CreatedAt DEFAULT SYSDATETIME(),
    UpdatedAt DATETIME2(0) NULL
);
GO

IF OBJECT_ID(N'dbo.DoctorCatalogs', N'U') IS NULL
CREATE TABLE dbo.DoctorCatalogs (
    ID INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_DoctorCatalogs PRIMARY KEY,
    NameDoctor NVARCHAR(300) NOT NULL,
    TitleId INT NULL,
    IsActive BIT NOT NULL CONSTRAINT DF_DoctorCatalogs_IsActive DEFAULT 1,
    CreatedAt DATETIME2(0) NOT NULL CONSTRAINT DF_DoctorCatalogs_CreatedAt DEFAULT SYSDATETIME(),
    UpdatedAt DATETIME2(0) NULL,
    CONSTRAINT FK_DoctorCatalogs_TitleCatalogs FOREIGN KEY (TitleId) REFERENCES dbo.TitleCatalogs(ID)
);
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_TitleCatalogs_IsActive_NameTitle' AND object_id = OBJECT_ID(N'dbo.TitleCatalogs'))
CREATE INDEX IX_TitleCatalogs_IsActive_NameTitle ON dbo.TitleCatalogs(IsActive, NameTitle);
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_DoctorCatalogs_IsActive_NameDoctor' AND object_id = OBJECT_ID(N'dbo.DoctorCatalogs'))
CREATE INDEX IX_DoctorCatalogs_IsActive_NameDoctor ON dbo.DoctorCatalogs(IsActive, NameDoctor);
GO

COMMIT TRANSACTION;
GO
