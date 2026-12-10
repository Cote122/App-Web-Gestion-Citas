namespace GestionCitas.Api.Models;

public enum AppointmentStatus
{
    Confirmada,
    Cancelada,
    Reprogramada,
    Atendida
}

public enum WaitlistStatus
{
    Activa,
    Asignada,
    Notificada,
    Cerrada
}

public enum AttendanceConfirmationStatus
{
    Pendiente,
    Confirmada,
    NoAsistira
}

public enum AppointmentChangeRequestType
{
    Cancelacion,
    Reprogramacion
}

public enum AppointmentChangeRequestStatus
{
    PendienteAprobacion,
    Aprobada,
    Rechazada
}

public enum PaymentStatus
{
    Pendiente,
    EnProceso,
    Pagado,
    Fallido
}

public enum PaymentMethod
{
    Pendiente,
    PayPal,
    Efectivo
}

public enum PaymentChannel
{
    Pendiente,
    PayPal,
    Tarjeta,
    Efectivo
}

public enum PaymentAttemptStatus
{
    Creado,
    Capturado,
    Fallido,
    Cancelado,
    Reemplazado
}

public enum PaymentRefundStatus
{
    Pendiente,
    Completado,
    Fallido
}
