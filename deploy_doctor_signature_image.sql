-- Chạy một lần trên cơ sở dữ liệu KSK đang sử dụng.
IF OBJECT_ID(N'dbo.DoctorCatalogs', N'U') IS NULL
    THROW 50000, N'Chưa có bảng DoctorCatalogs.', 1;
IF COL_LENGTH('dbo.DoctorCatalogs', 'SignatureImageBase64') IS NULL
    ALTER TABLE dbo.DoctorCatalogs ADD SignatureImageBase64 VARCHAR(MAX) NULL;
