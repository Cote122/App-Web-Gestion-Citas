/*
    HU-21: Plan de seguimiento.
    Script idempotente para bases existentes.
*/

SET XACT_ABORT ON;
GO

IF OBJECT_ID(N'dbo.FollowUpPlans', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.FollowUpPlans
    (
        Id UNIQUEIDENTIFIER NOT NULL
            CONSTRAINT DF_FollowUpPlans_Id DEFAULT (NEWID()),
        MedicalRecordId UNIQUEIDENTIFIER NOT NULL,
        AppointmentId UNIQUEIDENTIFIER NOT NULL,
        PatientId UNIQUEIDENTIFIER NOT NULL,
        ProfessionalId UNIQUEIDENTIFIER NOT NULL,
        Content NVARCHAR(2000) NOT NULL,
        NextControlDate DATE NULL,
        IsVisibleToPatient BIT NOT NULL
            CONSTRAINT DF_FollowUpPlans_IsVisibleToPatient DEFAULT (0),
        CreatedAt DATETIMEOFFSET(7) NOT NULL
            CONSTRAINT DF_FollowUpPlans_CreatedAt
            DEFAULT (SWITCHOFFSET(SYSDATETIMEOFFSET(), '-05:00')),
        UpdatedAt DATETIMEOFFSET(7) NULL,

        CONSTRAINT PK_FollowUpPlans PRIMARY KEY (Id),
        CONSTRAINT CK_FollowUpPlans_Content_NotEmpty
            CHECK (LEN(LTRIM(RTRIM(Content))) > 0)
    );
END;
GO

IF NOT EXISTS
(
    SELECT 1 FROM sys.check_constraints
    WHERE name = N'CK_FollowUpPlans_Content_NotEmpty'
      AND parent_object_id = OBJECT_ID(N'dbo.FollowUpPlans')
)
BEGIN
    ALTER TABLE dbo.FollowUpPlans WITH CHECK
    ADD CONSTRAINT CK_FollowUpPlans_Content_NotEmpty
        CHECK (LEN(LTRIM(RTRIM(Content))) > 0);
END;
GO

IF NOT EXISTS
(
    SELECT 1 FROM sys.foreign_keys
    WHERE name = N'FK_FollowUpPlans_MedicalRecords'
      AND parent_object_id = OBJECT_ID(N'dbo.FollowUpPlans')
)
BEGIN
    ALTER TABLE dbo.FollowUpPlans WITH CHECK
    ADD CONSTRAINT FK_FollowUpPlans_MedicalRecords
        FOREIGN KEY (MedicalRecordId) REFERENCES dbo.MedicalRecords(Id);
END;
GO

IF NOT EXISTS
(
    SELECT 1 FROM sys.foreign_keys
    WHERE name = N'FK_FollowUpPlans_Appointments'
      AND parent_object_id = OBJECT_ID(N'dbo.FollowUpPlans')
)
BEGIN
    ALTER TABLE dbo.FollowUpPlans WITH CHECK
    ADD CONSTRAINT FK_FollowUpPlans_Appointments
        FOREIGN KEY (AppointmentId) REFERENCES dbo.Appointments(Id);
END;
GO

IF NOT EXISTS
(
    SELECT 1 FROM sys.foreign_keys
    WHERE name = N'FK_FollowUpPlans_Users'
      AND parent_object_id = OBJECT_ID(N'dbo.FollowUpPlans')
)
BEGIN
    ALTER TABLE dbo.FollowUpPlans WITH CHECK
    ADD CONSTRAINT FK_FollowUpPlans_Users
        FOREIGN KEY (PatientId) REFERENCES dbo.Users(Id);
END;
GO

IF NOT EXISTS
(
    SELECT 1 FROM sys.foreign_keys
    WHERE name = N'FK_FollowUpPlans_Professionals'
      AND parent_object_id = OBJECT_ID(N'dbo.FollowUpPlans')
)
BEGIN
    ALTER TABLE dbo.FollowUpPlans WITH CHECK
    ADD CONSTRAINT FK_FollowUpPlans_Professionals
        FOREIGN KEY (ProfessionalId) REFERENCES dbo.Professionals(Id);
END;
GO

IF NOT EXISTS
(
    SELECT 1 FROM sys.indexes
    WHERE name = N'UX_FollowUpPlans_MedicalRecordId'
      AND object_id = OBJECT_ID(N'dbo.FollowUpPlans')
)
BEGIN
    CREATE UNIQUE INDEX UX_FollowUpPlans_MedicalRecordId
        ON dbo.FollowUpPlans(MedicalRecordId);
END;
GO

IF NOT EXISTS
(
    SELECT 1 FROM sys.indexes
    WHERE name = N'UX_FollowUpPlans_AppointmentId'
      AND object_id = OBJECT_ID(N'dbo.FollowUpPlans')
)
BEGIN
    CREATE UNIQUE INDEX UX_FollowUpPlans_AppointmentId
        ON dbo.FollowUpPlans(AppointmentId);
END;
GO

IF NOT EXISTS
(
    SELECT 1 FROM sys.indexes
    WHERE name = N'IX_FollowUpPlans_Patient_Visibility_CreatedAt'
      AND object_id = OBJECT_ID(N'dbo.FollowUpPlans')
)
BEGIN
    CREATE INDEX IX_FollowUpPlans_Patient_Visibility_CreatedAt
        ON dbo.FollowUpPlans(PatientId, IsVisibleToPatient, CreatedAt DESC);
END;
GO

SELECT
    CASE WHEN OBJECT_ID(N'dbo.FollowUpPlans', N'U') IS NOT NULL
        THEN 'OK' ELSE 'FALTA' END AS FollowUpPlans,
    (SELECT COUNT(*) FROM sys.foreign_keys
        WHERE parent_object_id = OBJECT_ID(N'dbo.FollowUpPlans')) AS ForeignKeys,
    (SELECT COUNT(*) FROM sys.indexes
        WHERE object_id = OBJECT_ID(N'dbo.FollowUpPlans')
          AND name LIKE N'%FollowUpPlans%') AS Indexes;
GO
