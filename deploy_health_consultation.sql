/* Thêm nội dung tư vấn vào phần Kết luận của hồ sơ khám sức khỏe. */
SET XACT_ABORT ON;
BEGIN TRANSACTION;
GO

IF COL_LENGTH(N'dbo.HealthExams', N'HealthConsultation') IS NULL
BEGIN
    ALTER TABLE dbo.HealthExams ADD HealthConsultation NVARCHAR(MAX) NULL;
END;
GO

COMMIT TRANSACTION;
GO
