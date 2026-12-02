-- Chạy một lần trên cơ sở dữ liệu KSK trước khi triển khai API mới.
IF COL_LENGTH('dbo.PatientExamCampaigns', 'DocumentIssued') IS NULL
    ALTER TABLE dbo.PatientExamCampaigns ADD DocumentIssued BIT NOT NULL CONSTRAINT DF_PatientExamCampaigns_DocumentIssued DEFAULT (0) WITH VALUES;
IF COL_LENGTH('dbo.PatientExamCampaigns', 'DocumentReceived') IS NULL
    ALTER TABLE dbo.PatientExamCampaigns ADD DocumentReceived BIT NOT NULL CONSTRAINT DF_PatientExamCampaigns_DocumentReceived DEFAULT (0) WITH VALUES;
