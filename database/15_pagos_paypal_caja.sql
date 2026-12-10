/*
  Pagos de citas con PayPal Sandbox y registro de efectivo por Caja.
  Script idempotente: crea tablas, índices y completa pagos pendientes para
  citas cuya asistencia ya fue confirmada antes del despliegue.
*/
SET XACT_ABORT ON;

BEGIN TRY
    BEGIN TRANSACTION;

    IF OBJECT_ID(N'dbo.Payments', N'U') IS NULL
    BEGIN
        CREATE TABLE dbo.Payments
        (
            Id UNIQUEIDENTIFIER NOT NULL CONSTRAINT PK_Payments PRIMARY KEY,
            AppointmentId UNIQUEIDENTIFIER NOT NULL,
            Amount DECIMAL(10,2) NOT NULL,
            Currency NVARCHAR(3) NOT NULL CONSTRAINT DF_Payments_Currency DEFAULT N'PEN',
            Status NVARCHAR(20) NOT NULL CONSTRAINT DF_Payments_Status DEFAULT N'Pendiente',
            Method NVARCHAR(20) NOT NULL CONSTRAINT DF_Payments_Method DEFAULT N'Pendiente',
            Channel NVARCHAR(20) NOT NULL CONSTRAINT DF_Payments_Channel DEFAULT N'Pendiente',
            ReceiptNumber NVARCHAR(40) NULL,
            FailureReason NVARCHAR(500) NULL,
            Notes NVARCHAR(500) NULL,
            RegisteredByCashierId UNIQUEIDENTIFIER NULL,
            CreatedAt DATETIMEOFFSET NOT NULL CONSTRAINT DF_Payments_CreatedAt
                DEFAULT SWITCHOFFSET(SYSDATETIMEOFFSET(), '-05:00'),
            UpdatedAt DATETIMEOFFSET NULL,
            PaidAt DATETIMEOFFSET NULL,
            CONSTRAINT FK_Payments_Appointments FOREIGN KEY (AppointmentId)
                REFERENCES dbo.Appointments(Id),
            CONSTRAINT FK_Payments_Cashier FOREIGN KEY (RegisteredByCashierId)
                REFERENCES dbo.Users(Id),
            CONSTRAINT CK_Payments_Amount CHECK (Amount >= 0),
            CONSTRAINT CK_Payments_Currency CHECK (LEN(Currency) = 3),
            CONSTRAINT CK_Payments_Status CHECK (Status IN (N'Pendiente', N'EnProceso', N'Pagado', N'Fallido')),
            CONSTRAINT CK_Payments_Method CHECK (Method IN (N'Pendiente', N'PayPal', N'Efectivo')),
            CONSTRAINT CK_Payments_Channel CHECK (Channel IN (N'Pendiente', N'PayPal', N'Tarjeta', N'Efectivo')),
            CONSTRAINT CK_Payments_PaidData CHECK
            (
                (Status = N'Pagado' AND Method <> N'Pendiente' AND PaidAt IS NOT NULL AND ReceiptNumber IS NOT NULL)
                OR Status <> N'Pagado'
            )
        );
    END;

    /* Completa instalaciones parciales o versiones anteriores de Payments. */
    IF COL_LENGTH(N'dbo.Payments', N'ReceiptNumber') IS NULL
        ALTER TABLE dbo.Payments ADD ReceiptNumber NVARCHAR(40) NULL;

    IF COL_LENGTH(N'dbo.Payments', N'FailureReason') IS NULL
        ALTER TABLE dbo.Payments ADD FailureReason NVARCHAR(500) NULL;

    IF COL_LENGTH(N'dbo.Payments', N'Notes') IS NULL
        ALTER TABLE dbo.Payments ADD Notes NVARCHAR(500) NULL;

    IF COL_LENGTH(N'dbo.Payments', N'RegisteredByCashierId') IS NULL
        ALTER TABLE dbo.Payments ADD RegisteredByCashierId UNIQUEIDENTIFIER NULL;

    IF COL_LENGTH(N'dbo.Payments', N'UpdatedAt') IS NULL
        ALTER TABLE dbo.Payments ADD UpdatedAt DATETIMEOFFSET NULL;

    IF COL_LENGTH(N'dbo.Payments', N'PaidAt') IS NULL
        ALTER TABLE dbo.Payments ADD PaidAt DATETIMEOFFSET NULL;

    IF COL_LENGTH(N'dbo.Payments', N'Channel') IS NULL
        EXEC(N'ALTER TABLE dbo.Payments ADD Channel NVARCHAR(20) NOT NULL
               CONSTRAINT DF_Payments_Channel DEFAULT N''Pendiente'';');

    EXEC(N'UPDATE dbo.Payments
           SET Channel = CASE Method
               WHEN N''Efectivo'' THEN N''Efectivo''
               WHEN N''PayPal'' THEN N''PayPal''
               ELSE N''Pendiente''
           END
           WHERE Channel = N''Pendiente'';');

    IF NOT EXISTS
    (
        SELECT 1 FROM sys.check_constraints
        WHERE parent_object_id = OBJECT_ID(N'dbo.Payments')
          AND name = N'CK_Payments_Channel'
    )
        EXEC(N'ALTER TABLE dbo.Payments WITH CHECK ADD CONSTRAINT CK_Payments_Channel
               CHECK (Channel IN (N''Pendiente'', N''PayPal'', N''Tarjeta'', N''Efectivo''));');

    /* Algunas instalaciones anteriores guardaban PatientId directamente en
       Payments como obligatorio. El modelo actual lo obtiene desde la cita;
       conservar la columna como opcional evita perder datos históricos y
       permite que tanto esta carga como EF inserten el esquema vigente. */
    IF EXISTS
    (
        SELECT 1
        FROM sys.columns c
        INNER JOIN sys.types t ON t.user_type_id = c.user_type_id
        WHERE c.object_id = OBJECT_ID(N'dbo.Payments')
          AND c.name = N'PatientId'
          AND c.is_nullable = 0
          AND t.name = N'uniqueidentifier'
    )
        EXEC(N'ALTER TABLE dbo.Payments
               ALTER COLUMN PatientId UNIQUEIDENTIFIER NULL;');

    IF NOT EXISTS
    (
        SELECT 1
        FROM sys.foreign_keys
        WHERE parent_object_id = OBJECT_ID(N'dbo.Payments')
          AND name = N'FK_Payments_Cashier'
    )
        EXEC(N'ALTER TABLE dbo.Payments WITH CHECK
               ADD CONSTRAINT FK_Payments_Cashier
               FOREIGN KEY (RegisteredByCashierId) REFERENCES dbo.Users(Id);');

    IF OBJECT_ID(N'dbo.PaymentAttempts', N'U') IS NULL
    BEGIN
        CREATE TABLE dbo.PaymentAttempts
        (
            Id UNIQUEIDENTIFIER NOT NULL CONSTRAINT PK_PaymentAttempts PRIMARY KEY,
            PaymentId UNIQUEIDENTIFIER NOT NULL,
            AttemptNumber INT NOT NULL,
            ProviderOrderId NVARCHAR(64) NOT NULL,
            ApprovalUrl NVARCHAR(1200) NOT NULL,
            ChargedAmount DECIMAL(10,2) NOT NULL,
            ChargedCurrency NVARCHAR(3) NOT NULL,
            ExchangeRate DECIMAL(12,6) NOT NULL,
            CaptureId NVARCHAR(64) NULL,
            Status NVARCHAR(20) NOT NULL CONSTRAINT DF_PaymentAttempts_Status DEFAULT N'Creado',
            Channel NVARCHAR(20) NOT NULL CONSTRAINT DF_PaymentAttempts_Channel DEFAULT N'PayPal',
            FailureReason NVARCHAR(500) NULL,
            CreatedAt DATETIMEOFFSET NOT NULL CONSTRAINT DF_PaymentAttempts_CreatedAt
                DEFAULT SWITCHOFFSET(SYSDATETIMEOFFSET(), '-05:00'),
            CompletedAt DATETIMEOFFSET NULL,
            CONSTRAINT FK_PaymentAttempts_Payments FOREIGN KEY (PaymentId)
                REFERENCES dbo.Payments(Id),
            CONSTRAINT CK_PaymentAttempts_Number CHECK (AttemptNumber > 0),
            CONSTRAINT CK_PaymentAttempts_ChargedAmount CHECK (ChargedAmount > 0),
            CONSTRAINT CK_PaymentAttempts_ChargedCurrency CHECK (LEN(ChargedCurrency) = 3),
            CONSTRAINT CK_PaymentAttempts_ExchangeRate CHECK (ExchangeRate > 0),
            CONSTRAINT CK_PaymentAttempts_Status CHECK
                (Status IN (N'Creado', N'Capturado', N'Fallido', N'Cancelado', N'Reemplazado')),
            CONSTRAINT CK_PaymentAttempts_Channel CHECK (Channel IN (N'PayPal', N'Tarjeta'))
        );
    END;

    IF COL_LENGTH(N'dbo.PaymentAttempts', N'ChargedAmount') IS NULL
        ALTER TABLE dbo.PaymentAttempts ADD ChargedAmount DECIMAL(10,2) NOT NULL
            CONSTRAINT DF_PaymentAttempts_ChargedAmount DEFAULT 0;

    IF COL_LENGTH(N'dbo.PaymentAttempts', N'ChargedCurrency') IS NULL
        ALTER TABLE dbo.PaymentAttempts ADD ChargedCurrency NVARCHAR(3) NOT NULL
            CONSTRAINT DF_PaymentAttempts_ChargedCurrency DEFAULT N'USD';

    IF COL_LENGTH(N'dbo.PaymentAttempts', N'ExchangeRate') IS NULL
        ALTER TABLE dbo.PaymentAttempts ADD ExchangeRate DECIMAL(12,6) NOT NULL
            CONSTRAINT DF_PaymentAttempts_ExchangeRate DEFAULT 1;

    IF COL_LENGTH(N'dbo.PaymentAttempts', N'Channel') IS NULL
        EXEC(N'ALTER TABLE dbo.PaymentAttempts ADD Channel NVARCHAR(20) NOT NULL
               CONSTRAINT DF_PaymentAttempts_Channel DEFAULT N''PayPal'';');

    IF NOT EXISTS
    (
        SELECT 1 FROM sys.check_constraints
        WHERE parent_object_id = OBJECT_ID(N'dbo.PaymentAttempts')
          AND name = N'CK_PaymentAttempts_Channel'
    )
        EXEC(N'ALTER TABLE dbo.PaymentAttempts WITH CHECK ADD CONSTRAINT CK_PaymentAttempts_Channel
               CHECK (Channel IN (N''PayPal'', N''Tarjeta''));');

    /* Corrige pagos pendientes creados por una versión anterior, siempre que
       todavía no tengan una orden enviada a PayPal. */
    UPDATE pay
       SET Currency = N'PEN'
    FROM dbo.Payments pay
    WHERE pay.Currency = N'USD'
      AND pay.Status <> N'Pagado'
      AND NOT EXISTS
          (SELECT 1 FROM dbo.PaymentAttempts pa WHERE pa.PaymentId = pay.Id);

    UPDATE pa
       SET ChargedAmount = CASE
               WHEN pay.Currency = N'PEN' THEN ROUND(pay.Amount / 3.50, 2)
               ELSE pay.Amount
           END,
           ChargedCurrency = N'USD',
           ExchangeRate = CASE WHEN pay.Currency = N'PEN' THEN 3.50 ELSE 1 END
    FROM dbo.PaymentAttempts pa
    INNER JOIN dbo.Payments pay ON pay.Id = pa.PaymentId
    WHERE pa.ChargedAmount = 0;

    IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'dbo.Payments') AND name = N'UX_Payments_AppointmentId')
        CREATE UNIQUE INDEX UX_Payments_AppointmentId ON dbo.Payments(AppointmentId);

    IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'dbo.Payments') AND name = N'UX_Payments_ReceiptNumber')
        EXEC(N'CREATE UNIQUE INDEX UX_Payments_ReceiptNumber
               ON dbo.Payments(ReceiptNumber)
               WHERE ReceiptNumber IS NOT NULL;');

    IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'dbo.PaymentAttempts') AND name = N'UX_PaymentAttempts_ProviderOrderId')
        CREATE UNIQUE INDEX UX_PaymentAttempts_ProviderOrderId ON dbo.PaymentAttempts(ProviderOrderId);

    IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'dbo.PaymentAttempts') AND name = N'UX_PaymentAttempts_Payment_Number')
        CREATE UNIQUE INDEX UX_PaymentAttempts_Payment_Number ON dbo.PaymentAttempts(PaymentId, AttemptNumber);

    IF OBJECT_ID(N'dbo.PaymentRefunds', N'U') IS NULL
    BEGIN
        CREATE TABLE dbo.PaymentRefunds
        (
            Id UNIQUEIDENTIFIER NOT NULL CONSTRAINT PK_PaymentRefunds PRIMARY KEY,
            PaymentId UNIQUEIDENTIFIER NOT NULL,
            RefundNumber NVARCHAR(40) NOT NULL,
            Amount DECIMAL(10,2) NOT NULL,
            Currency NVARCHAR(3) NOT NULL,
            ProviderAmount DECIMAL(10,2) NULL,
            ProviderCurrency NVARCHAR(3) NULL,
            ProviderRefundId NVARCHAR(64) NULL,
            Status NVARCHAR(20) NOT NULL CONSTRAINT DF_PaymentRefunds_Status DEFAULT N'Pendiente',
            Reason NVARCHAR(500) NOT NULL,
            FailureReason NVARCHAR(500) NULL,
            RequestedByCashierId UNIQUEIDENTIFIER NOT NULL,
            RequestedAt DATETIMEOFFSET NOT NULL CONSTRAINT DF_PaymentRefunds_RequestedAt
                DEFAULT SWITCHOFFSET(SYSDATETIMEOFFSET(), '-05:00'),
            CompletedAt DATETIMEOFFSET NULL,
            CONSTRAINT FK_PaymentRefunds_Payments FOREIGN KEY (PaymentId) REFERENCES dbo.Payments(Id),
            CONSTRAINT FK_PaymentRefunds_Cashier FOREIGN KEY (RequestedByCashierId) REFERENCES dbo.Users(Id),
            CONSTRAINT CK_PaymentRefunds_Amount CHECK (Amount > 0),
            CONSTRAINT CK_PaymentRefunds_Currency CHECK (LEN(Currency) = 3),
            CONSTRAINT CK_PaymentRefunds_ProviderCurrency CHECK
                (ProviderCurrency IS NULL OR LEN(ProviderCurrency) = 3),
            CONSTRAINT CK_PaymentRefunds_Status CHECK
                (Status IN (N'Pendiente', N'Completado', N'Fallido')),
            CONSTRAINT CK_PaymentRefunds_CompletedData CHECK
                ((Status = N'Completado' AND CompletedAt IS NOT NULL) OR Status <> N'Completado')
        );

        CREATE UNIQUE INDEX UX_PaymentRefunds_PaymentId ON dbo.PaymentRefunds(PaymentId);
        CREATE UNIQUE INDEX UX_PaymentRefunds_RefundNumber ON dbo.PaymentRefunds(RefundNumber);
        CREATE UNIQUE INDEX UX_PaymentRefunds_ProviderRefundId
            ON dbo.PaymentRefunds(ProviderRefundId) WHERE ProviderRefundId IS NOT NULL;
        CREATE INDEX IX_PaymentRefunds_Status_CompletedAt ON dbo.PaymentRefunds(Status, CompletedAt);
    END;

    /* Channel usa su DEFAULT Pendiente. No se referencia aquí porque, en una
       instalación existente, la columna se agrega dinámicamente más arriba y
       SQL Server compila todo el lote antes de ejecutar ese ALTER TABLE. */
    INSERT INTO dbo.Payments
    (
        Id, AppointmentId, Amount, Currency, Status, Method, CreatedAt
    )
    SELECT
        NEWID(), a.Id, s.Price, N'PEN', N'Pendiente', N'Pendiente',
        SWITCHOFFSET(SYSDATETIMEOFFSET(), '-05:00')
    FROM dbo.Appointments a
    INNER JOIN dbo.AvailabilitySlots av ON av.Id = a.SlotId
    INNER JOIN dbo.Professionals p ON p.Id = av.ProfessionalId
    INNER JOIN dbo.Specialties s ON s.Id = p.SpecialtyId
    WHERE a.Status = N'Confirmada'
      AND a.AttendanceStatus = N'Confirmada'
      AND NOT EXISTS (SELECT 1 FROM dbo.Payments pay WHERE pay.AppointmentId = a.Id);

    COMMIT TRANSACTION;

    SELECT
        CASE WHEN OBJECT_ID(N'dbo.Payments', N'U') IS NOT NULL THEN N'OK' ELSE N'FALTA' END AS Payments,
        CASE WHEN OBJECT_ID(N'dbo.PaymentAttempts', N'U') IS NOT NULL THEN N'OK' ELSE N'FALTA' END AS PaymentAttempts,
        CASE WHEN OBJECT_ID(N'dbo.PaymentRefunds', N'U') IS NOT NULL THEN N'OK' ELSE N'FALTA' END AS PaymentRefunds,
        (SELECT COUNT(*) FROM dbo.Payments) AS PagosRegistrados;
END TRY
BEGIN CATCH
    IF XACT_STATE() <> 0 ROLLBACK TRANSACTION;
    THROW;
END CATCH;
