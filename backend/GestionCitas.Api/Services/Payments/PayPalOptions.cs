using System.ComponentModel.DataAnnotations;

namespace GestionCitas.Api.Services.Payments;

public class PayPalOptions
{
    [Required, Url]
    public string BaseUrl { get; set; } = "https://api-m.sandbox.paypal.com";

    public string ClientId { get; set; } = string.Empty;
    public string ClientSecret { get; set; } = string.Empty;

    [RegularExpression("^[A-Z]{3}$")]
    public string Currency { get; set; } = "USD";
}
