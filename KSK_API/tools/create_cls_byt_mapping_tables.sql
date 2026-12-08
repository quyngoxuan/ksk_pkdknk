USE [PKNK_KSK];
GO
SET XACT_ABORT ON;
GO
IF OBJECT_ID(N'dbo.ClsBytMappings', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.ClsBytMappings (
        MappingId BIGINT IDENTITY(1,1) NOT NULL CONSTRAINT PK_ClsBytMappings PRIMARY KEY,
        TestCode VARCHAR(50) NOT NULL,
        ComponentCode VARCHAR(50) NOT NULL,
        ComponentName NVARCHAR(200) NULL,
        MaDichVu NVARCHAR(32) NOT NULL,
        MaChiSo NVARCHAR(16) NOT NULL,
        MethodNote NVARCHAR(500) NULL,
        IsApproved BIT NOT NULL CONSTRAINT DF_ClsBytMappings_IsApproved DEFAULT (0),
        ApprovedAt DATETIME2 NULL,
        UpdatedAt DATETIME2 NOT NULL CONSTRAINT DF_ClsBytMappings_UpdatedAt DEFAULT (SYSDATETIME()),
        CONSTRAINT UQ_ClsBytMappings_TestComponent UNIQUE (TestCode, ComponentCode),
        CONSTRAINT FK_ClsBytMappings_Service FOREIGN KEY (MaDichVu)
            REFERENCES dbo.ma_dich_vu_byt (ma_dich_vu),
        CONSTRAINT FK_ClsBytMappings_Indicator FOREIGN KEY (MaChiSo)
            REFERENCES dbo.ma_chi_so_byt (ma_chi_so)
    );
END;
GO
IF OBJECT_ID(N'dbo.ExamParaclinicalIndicators', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.ExamParaclinicalIndicators (
        IndicatorResultId BIGINT IDENTITY(1,1) NOT NULL CONSTRAINT PK_ExamParaclinicalIndicators PRIMARY KEY,
        ParaclinicalResultId BIGINT NOT NULL,
        ComponentCode VARCHAR(50) NOT NULL,
        ComponentName NVARCHAR(200) NOT NULL,
        ResultValue NVARCHAR(1000) NULL,
        Unit NVARCHAR(50) NULL,
        ReferenceRange NVARCHAR(200) NULL,
        Conclusion NVARCHAR(1000) NULL,
        SourceType VARCHAR(20) NOT NULL,
        SourceSystem VARCHAR(100) NULL,
        SourceRecordKey NVARCHAR(200) NULL,
        CreatedAt DATETIME2 NOT NULL CONSTRAINT DF_ExamParaclinicalIndicators_CreatedAt DEFAULT (SYSDATETIME()),
        UpdatedAt DATETIME2 NOT NULL CONSTRAINT DF_ExamParaclinicalIndicators_UpdatedAt DEFAULT (SYSDATETIME()),
        CONSTRAINT UQ_ExamParaclinicalIndicators_ParentComponent UNIQUE (ParaclinicalResultId, ComponentCode),
        CONSTRAINT FK_ExamParaclinicalIndicators_Parent FOREIGN KEY (ParaclinicalResultId)
            REFERENCES dbo.ExamParaclinicalResults (ParaclinicalResultId),
        CONSTRAINT CK_ExamParaclinicalIndicators_SourceType CHECK (SourceType IN ('Manual', 'API'))
    );
    CREATE INDEX IX_ExamParaclinicalIndicators_SourceRecord
        ON dbo.ExamParaclinicalIndicators (SourceSystem, SourceRecordKey)
        WHERE SourceRecordKey IS NOT NULL;
END;
GO
SELECT N'ClsBytMappings' AS TableName, COUNT(*) AS TotalRows FROM dbo.ClsBytMappings
UNION ALL
SELECT N'ExamParaclinicalIndicators', COUNT(*) FROM dbo.ExamParaclinicalIndicators;
GO
