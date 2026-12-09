/*
  HU-33 Bitácora de auditoría.
  Ejecutar sobre GestionCitasDb ANTES de levantar el backend de esta rama.

  El script es idempotente: crea la tabla AuditLogs y su índice solo si no existen.
  No modifica ni borra datos de otras tablas.
  Si la tabla falta, la API sigue funcionando, pero no guarda la bitácora
  (el aviso queda en el registro de la API).
*/

USE [GestionCitasDb];
GO

IF OBJECT_ID('dbo.AuditLogs', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.AuditLogs
    (
        Id UNIQUEIDENTIFIER NOT NULL CONSTRAINT PK_AuditLogs PRIMARY KEY,
        CreatedAt DATETIMEOFFSET NOT NULL,
        UserId UNIQUEIDENTIFIER NULL,
        UserName NVARCHAR(200) NULL,
        UserRole NVARCHAR(50) NULL,
        Category NVARCHAR(40) NOT NULL,
        [Action] NVARCHAR(100) NOT NULL,
        Detail NVARCHAR(500) NOT NULL
    );
END;
GO

IF NOT EXISTS (
    SELECT 1 FROM sys.indexes
    WHERE name = 'IX_AuditLogs_CreatedAt' AND object_id = OBJECT_ID('dbo.AuditLogs')
)
BEGIN
    CREATE INDEX IX_AuditLogs_CreatedAt ON dbo.AuditLogs (CreatedAt);
END;
GO

SELECT
    CASE WHEN OBJECT_ID('dbo.AuditLogs', 'U') IS NOT NULL THEN 'OK' ELSE 'FALTA' END AS AuditLogs;
GO
