/*
    HU 36: Valoración de atención médica
    Crea la tabla AppointmentFeedbacks si no existe.
*/

-- 1. Crear tabla.
IF OBJECT_ID(N'dbo.AppointmentFeedbacks', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.AppointmentFeedbacks
    (
        Id UNIQUEIDENTIFIER NOT NULL
            CONSTRAINT DF_AppointmentFeedbacks_Id
            DEFAULT (NEWID()),

        AppointmentId UNIQUEIDENTIFIER NOT NULL,

        Rating INT NOT NULL,

        Comment NVARCHAR(1000) NULL,

        CreatedAt DATETIMEOFFSET(7) NOT NULL
            CONSTRAINT DF_AppointmentFeedbacks_CreatedAt
            DEFAULT (
                TODATETIMEOFFSET(SYSUTCDATETIME(), '-05:00')
            ),

        CONSTRAINT PK_AppointmentFeedbacks
            PRIMARY KEY (Id)
    );
END;
GO

-- 2. Validar que la puntuación esté entre 1 y 5.
IF NOT EXISTS
(
    SELECT 1
    FROM sys.check_constraints
    WHERE name = N'CK_AppointmentFeedbacks_Rating'
      AND parent_object_id = OBJECT_ID(N'dbo.AppointmentFeedbacks')
)
BEGIN
    ALTER TABLE dbo.AppointmentFeedbacks
    WITH CHECK ADD CONSTRAINT CK_AppointmentFeedbacks_Rating
        CHECK (Rating >= 1 AND Rating <= 5);
END;
GO

-- 3. Relacionar la valoración con su cita.
IF NOT EXISTS
(
    SELECT 1
    FROM sys.foreign_keys
    WHERE name = N'FK_AppointmentFeedbacks_Appointments'
      AND parent_object_id = OBJECT_ID(N'dbo.AppointmentFeedbacks')
)
BEGIN
    ALTER TABLE dbo.AppointmentFeedbacks
    WITH CHECK ADD CONSTRAINT FK_AppointmentFeedbacks_Appointments
        FOREIGN KEY (AppointmentId)
        REFERENCES dbo.Appointments(Id);
END;
GO

-- 4. Garantizar una sola valoración por cita.
IF NOT EXISTS
(
    SELECT 1
    FROM sys.indexes
    WHERE name = N'UX_AppointmentFeedbacks_AppointmentId'
      AND object_id = OBJECT_ID(N'dbo.AppointmentFeedbacks')
)
BEGIN
    CREATE UNIQUE INDEX UX_AppointmentFeedbacks_AppointmentId
        ON dbo.AppointmentFeedbacks(AppointmentId);
END;
GO