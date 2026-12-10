using System.ComponentModel.DataAnnotations;

namespace GestionCitas.Api.Services.Payments;

public class PayPalOptions
{
    [Required, Url]
    public string BaseUrl { get; set; } = "https://api-m.sandbox.paypal.com";

    public string ClientId { get; set; } = string.Empty;
    public string ClientSecret { get; set; } = string.Empty;
    public string WebhookId { get; set; } = string.Empty;

    [RegularExpression("^[A-Z]{3}$")]
    public string Currency { get; set; } = "USD";

    [RegularExpression("^[A-Z]{3}$")]
    public string LocalCurrency { get; set; } = "PEN";

    [Range(typeof(decimal), "0.000001", "1000000")]
    public decimal PenPerUsd { get; set; } = 3.50m;
}
