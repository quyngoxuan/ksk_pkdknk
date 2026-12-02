/*
Allow one CCCD/identity number to have one administrative profile per company.
Run this once on existing databases before deploying the API change.
*/
SET NOCOUNT ON;
GO

IF EXISTS (
    SELECT 1
    FROM sys.indexes
    WHERE name = N'UX_Patients_IdentityNumber'
      AND object_id = OBJECT_ID(N'dbo.Patients')
)
BEGIN
    DROP INDEX UX_Patients_IdentityNumber ON dbo.Patients;
END
GO

IF NOT EXISTS (
    SELECT 1
    FROM sys.indexes
    WHERE name = N'UX_Patients_MST_IdentityNumber'
      AND object_id = OBJECT_ID(N'dbo.Patients')
)
BEGIN
    CREATE UNIQUE INDEX UX_Patients_MST_IdentityNumber
        ON dbo.Patients(MST, IdentityNumber)
        WHERE IdentityNumber IS NOT NULL;
END
GO

SELECT name AS IndexName, is_unique AS IsUnique
FROM sys.indexes
WHERE object_id = OBJECT_ID(N'dbo.Patients')
  AND name IN (N'UX_Patients_IdentityNumber', N'UX_Patients_MST_IdentityNumber');
GO
