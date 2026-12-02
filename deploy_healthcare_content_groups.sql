/* Danh mục: Nhóm nội dung khám - Xét nghiệm */
SET XACT_ABORT ON;
BEGIN TRANSACTION;
GO

IF OBJECT_ID(N'dbo.HealthcareContentGroups', N'U') IS NULL
CREATE TABLE dbo.HealthcareContentGroups (
    ContentGroupId BIGINT IDENTITY(1,1) NOT NULL CONSTRAINT PK_HealthcareContentGroups PRIMARY KEY,
    LegacyContentId BIGINT NULL,
    Code VARCHAR(50) NOT NULL,
    Name NVARCHAR(300) NOT NULL,
    ParentId BIGINT NULL,
    Note NVARCHAR(1000) NULL,
    IsActive BIT NOT NULL CONSTRAINT DF_HealthcareContentGroups_IsActive DEFAULT 1,
    IsDeleted BIT NOT NULL CONSTRAINT DF_HealthcareContentGroups_IsDeleted DEFAULT 0,
    SortOrder INT NOT NULL CONSTRAINT DF_HealthcareContentGroups_SortOrder DEFAULT 0,
    IllnessesId BIGINT NULL,
    IllnessId BIGINT NULL,
    TestId BIGINT NULL,
    CreatedAt DATETIME2(0) NOT NULL CONSTRAINT DF_HealthcareContentGroups_CreatedAt DEFAULT SYSDATETIME(),
    UpdatedAt DATETIME2(0) NULL,
    CONSTRAINT FK_HealthcareContentGroups_Parent FOREIGN KEY (ParentId)
        REFERENCES dbo.HealthcareContentGroups(ContentGroupId)
);
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'UX_HealthcareContentGroups_Code' AND object_id = OBJECT_ID(N'dbo.HealthcareContentGroups'))
CREATE UNIQUE INDEX UX_HealthcareContentGroups_Code ON dbo.HealthcareContentGroups(Code);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'UX_HealthcareContentGroups_LegacyContentId' AND object_id = OBJECT_ID(N'dbo.HealthcareContentGroups'))
CREATE UNIQUE INDEX UX_HealthcareContentGroups_LegacyContentId ON dbo.HealthcareContentGroups(LegacyContentId) WHERE LegacyContentId IS NOT NULL;
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_HealthcareContentGroups_Parent' AND object_id = OBJECT_ID(N'dbo.HealthcareContentGroups'))
CREATE INDEX IX_HealthcareContentGroups_Parent ON dbo.HealthcareContentGroups(ParentId, SortOrder, Name);
GO

COMMIT TRANSACTION;
GO
