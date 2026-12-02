/* Bổ sung số tiền thanh toán cho từng gói/dịch vụ khám. */
IF COL_LENGTH(N'dbo.ServiceCatalogs', N'PriceAmount') IS NULL
BEGIN
    ALTER TABLE dbo.ServiceCatalogs ADD PriceAmount DECIMAL(18,0) NULL;
END
GO
