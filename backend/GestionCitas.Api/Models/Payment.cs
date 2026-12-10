using System.ComponentModel.DataAnnotations;
using GestionCitas.Api.Common;

namespace GestionCitas.Api.Models;

public class Payment
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public Guid AppointmentId { get; set; }
    public Appointment Appointment { get; set; } = null!;

    public decimal Amount { get; set; }

    [MaxLength(3)]
    public string Currency { get; set; } = "PEN";

    public PaymentStatus Status { get; set; } = PaymentStatus.Pendiente;
    public PaymentMethod Method { get; set; } = PaymentMethod.Pendiente;
    public PaymentChannel Channel { get; set; } = PaymentChannel.Pendiente;

    [MaxLength(40)]
    public string? ReceiptNumber { get; set; }

    [MaxLength(500)]
    public string? FailureReason { get; set; }

    [MaxLength(500)]
    public string? Notes { get; set; }

    public Guid? RegisteredByCashierId { get; set; }
    public User? RegisteredByCashier { get; set; }

    public DateTimeOffset CreatedAt { get; set; } = PeruClock.Now;
    public DateTimeOffset? UpdatedAt { get; set; }
    public DateTimeOffset? PaidAt { get; set; }

    public ICollection<PaymentAttempt> Attempts { get; set; } = [];
    public PaymentRefund? Refund { get; set; }
}

public class PaymentAttempt
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public Guid PaymentId { get; set; }
    public Payment Payment { get; set; } = null!;

    public int AttemptNumber { get; set; }

    [MaxLength(64)]
    public string ProviderOrderId { get; set; } = string.Empty;

    [MaxLength(1200)]
    public string ApprovalUrl { get; set; } = string.Empty;

    public decimal ChargedAmount { get; set; }

    [MaxLength(3)]
    public string ChargedCurrency { get; set; } = "USD";

    public decimal ExchangeRate { get; set; } = 1m;

    [MaxLength(64)]
    public string? CaptureId { get; set; }

    public PaymentAttemptStatus Status { get; set; } = PaymentAttemptStatus.Creado;
    public PaymentChannel Channel { get; set; } = PaymentChannel.PayPal;

    [MaxLength(500)]
    public string? FailureReason { get; set; }

    public DateTimeOffset CreatedAt { get; set; } = PeruClock.Now;
    public DateTimeOffset? CompletedAt { get; set; }
}

public class PaymentRefund
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid PaymentId { get; set; }
    public Payment Payment { get; set; } = null!;

    [MaxLength(40)]
    public string RefundNumber { get; set; } = string.Empty;
    public decimal Amount { get; set; }
    [MaxLength(3)]
    public string Currency { get; set; } = "PEN";
    public decimal? ProviderAmount { get; set; }
    [MaxLength(3)]
    public string? ProviderCurrency { get; set; }
    [MaxLength(64)]
    public string? ProviderRefundId { get; set; }
    public PaymentRefundStatus Status { get; set; } = PaymentRefundStatus.Pendiente;
    [MaxLength(500)]
    public string Reason { get; set; } = string.Empty;
    [MaxLength(500)]
    public string? FailureReason { get; set; }
    public Guid RequestedByCashierId { get; set; }
    public User RequestedByCashier { get; set; } = null!;
    public DateTimeOffset RequestedAt { get; set; } = PeruClock.Now;
    public DateTimeOffset? CompletedAt { get; set; }
}
