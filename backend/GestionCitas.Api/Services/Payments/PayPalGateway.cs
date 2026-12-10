using System.Globalization;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Options;

namespace GestionCitas.Api.Services.Payments;

public class PayPalGateway(
    HttpClient http,
    IOptions<PayPalOptions> options,
    ILogger<PayPalGateway> logger) : IPayPalGateway
{
    private readonly PayPalOptions settings = options.Value;
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public async Task<string> CreateBrowserSafeClientTokenAsync(
        CancellationToken cancellationToken = default)
    {
        EnsureConfigured();
        return await OAuthTokenAsync(
            new Dictionary<string, string>
            {
                ["grant_type"] = "client_credentials",
                ["response_type"] = "client_token",
                ["intent"] = "sdk_init"
            },
            "PayPal no devolvió un token válido para inicializar el checkout.",
            cancellationToken);
    }

    public async Task<PayPalOrderResult> CreateOrderAsync(
        decimal amount,
        string currency,
        string referenceId,
        string description,
        string? returnUrl,
        string? cancelUrl,
        string idempotencyKey,
        CancellationToken cancellationToken = default)
    {
        var purchaseUnits = new[]
        {
            new
            {
                reference_id = referenceId,
                custom_id = referenceId,
                description,
                amount = new
                {
                    currency_code = currency,
                    value = amount.ToString("0.00", CultureInfo.InvariantCulture)
                }
            }
        };

        object body = new
        {
            intent = "CAPTURE",
            purchase_units = purchaseUnits
        };

        if (!string.IsNullOrWhiteSpace(returnUrl) && !string.IsNullOrWhiteSpace(cancelUrl))
        {
            body = new
            {
                intent = "CAPTURE",
                purchase_units = purchaseUnits,
                payment_source = new
                {
                    paypal = new
                    {
                        experience_context = new
                        {
                            payment_method_preference = "IMMEDIATE_PAYMENT_REQUIRED",
                            landing_page = "LOGIN",
                            user_action = "PAY_NOW",
                            return_url = returnUrl,
                            cancel_url = cancelUrl
                        }
                    }
                }
            };
        }

        using var request = await AuthorizedRequestAsync(HttpMethod.Post, "/v2/checkout/orders", cancellationToken);
        request.Headers.Add("PayPal-Request-Id", idempotencyKey);
        request.Headers.Add("Prefer", "return=representation");
        request.Content = JsonContent.Create(body);

        return await SendOrderRequestAsync(request, cancellationToken);
    }

    public async Task<PayPalOrderResult> CaptureOrderAsync(
        string orderId,
        string idempotencyKey,
        CancellationToken cancellationToken = default)
    {
        using var request = await AuthorizedRequestAsync(
            HttpMethod.Post,
            $"/v2/checkout/orders/{Uri.EscapeDataString(orderId)}/capture",
            cancellationToken);
        request.Headers.Add("PayPal-Request-Id", idempotencyKey);
        request.Headers.Add("Prefer", "return=representation");
        request.Content = JsonContent.Create(new { });

        return await SendOrderRequestAsync(request, cancellationToken);
    }

    public async Task<PayPalOrderResult> GetOrderAsync(
        string orderId,
        CancellationToken cancellationToken = default)
    {
        using var request = await AuthorizedRequestAsync(
            HttpMethod.Get,
            $"/v2/checkout/orders/{Uri.EscapeDataString(orderId)}",
            cancellationToken);

        return await SendOrderRequestAsync(request, cancellationToken);
    }

    public async Task<PayPalRefundResult> RefundCaptureAsync(
        string captureId,
        string idempotencyKey,
        CancellationToken cancellationToken = default)
    {
        using var request = await AuthorizedRequestAsync(
            HttpMethod.Post,
            $"/v2/payments/captures/{Uri.EscapeDataString(captureId)}/refund",
            cancellationToken);
        request.Headers.Add("PayPal-Request-Id", idempotencyKey);
        request.Headers.Add("Prefer", "return=representation");
        request.Content = JsonContent.Create(new { });

        using var response = await http.SendAsync(request, cancellationToken);
        var json = await response.Content.ReadAsStringAsync(cancellationToken);
        if (!response.IsSuccessStatusCode)
            throw BuildException(response, json, "PayPal no pudo procesar la devolución.");

        var refund = JsonSerializer.Deserialize<RefundResponse>(json, JsonOptions)
            ?? throw new PayPalGatewayException("PayPal devolvió una respuesta vacía al solicitar la devolución.");
        decimal? amount = decimal.TryParse(refund.Amount?.Value, NumberStyles.Number,
            CultureInfo.InvariantCulture, out var parsed) ? parsed : null;
        return new PayPalRefundResult(
            refund.Id ?? string.Empty,
            refund.Status ?? string.Empty,
            amount,
            refund.Amount?.CurrencyCode);
    }

    public async Task<bool> VerifyWebhookSignatureAsync(
        PayPalWebhookHeaders headers,
        string webhookEventJson,
        CancellationToken cancellationToken = default)
    {
        EnsureConfigured();
        if (string.IsNullOrWhiteSpace(settings.WebhookId))
            throw new PayPalGatewayException(
                "El webhook de PayPal aún no está configurado. Registra PayPal:WebhookId en el backend.");

        using var webhookEvent = JsonDocument.Parse(webhookEventJson);
        using var request = await AuthorizedRequestAsync(
            HttpMethod.Post,
            "/v1/notifications/verify-webhook-signature",
            cancellationToken);
        request.Content = JsonContent.Create(new
        {
            transmission_id = headers.TransmissionId,
            transmission_time = headers.TransmissionTime,
            cert_url = headers.CertificateUrl,
            auth_algo = headers.AuthenticationAlgorithm,
            transmission_sig = headers.TransmissionSignature,
            webhook_id = settings.WebhookId,
            webhook_event = webhookEvent.RootElement.Clone()
        });

        using var response = await http.SendAsync(request, cancellationToken);
        var json = await response.Content.ReadAsStringAsync(cancellationToken);
        if (!response.IsSuccessStatusCode)
            throw BuildException(response, json, "PayPal no pudo verificar la firma del webhook.");

        var verification = JsonSerializer.Deserialize<WebhookVerificationResponse>(json, JsonOptions);
        return string.Equals(
            verification?.VerificationStatus,
            "SUCCESS",
            StringComparison.OrdinalIgnoreCase);
    }

    private async Task<HttpRequestMessage> AuthorizedRequestAsync(
        HttpMethod method,
        string path,
        CancellationToken cancellationToken)
    {
        EnsureConfigured();
        var token = await AccessTokenAsync(cancellationToken);
        var request = new HttpRequestMessage(method, settings.BaseUrl.TrimEnd('/') + path);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        return request;
    }

    private async Task<string> AccessTokenAsync(CancellationToken cancellationToken)
    {
        return await OAuthTokenAsync(
            new Dictionary<string, string> { ["grant_type"] = "client_credentials" },
            "PayPal no devolvió un token de acceso válido.",
            cancellationToken);
    }

    private async Task<string> OAuthTokenAsync(
        IReadOnlyDictionary<string, string> form,
        string invalidTokenMessage,
        CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(
            HttpMethod.Post,
            settings.BaseUrl.TrimEnd('/') + "/v1/oauth2/token");
        var credentials = Convert.ToBase64String(
            Encoding.UTF8.GetBytes($"{settings.ClientId}:{settings.ClientSecret}"));
        request.Headers.Authorization = new AuthenticationHeaderValue("Basic", credentials);
        request.Content = new FormUrlEncodedContent(form);

        using var response = await http.SendAsync(request, cancellationToken);
        var json = await response.Content.ReadAsStringAsync(cancellationToken);
        if (!response.IsSuccessStatusCode)
            throw BuildException(response, json, "PayPal rechazó las credenciales configuradas.");

        var token = JsonSerializer.Deserialize<AccessTokenResponse>(json, JsonOptions)?.AccessToken;
        if (string.IsNullOrWhiteSpace(token))
            throw new PayPalGatewayException(invalidTokenMessage);

        return token;
    }

    private async Task<PayPalOrderResult> SendOrderRequestAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        using var response = await http.SendAsync(request, cancellationToken);
        var json = await response.Content.ReadAsStringAsync(cancellationToken);
        if (!response.IsSuccessStatusCode)
            throw BuildException(response, json, "PayPal no pudo procesar la operación.");

        var order = JsonSerializer.Deserialize<OrderResponse>(json, JsonOptions)
            ?? throw new PayPalGatewayException("PayPal devolvió una respuesta vacía.");
        var capture = order.PurchaseUnits?
            .SelectMany(x => x.Payments?.Captures ?? [])
            .FirstOrDefault();
        decimal? amount = null;
        if (decimal.TryParse(capture?.Amount?.Value, NumberStyles.Number, CultureInfo.InvariantCulture, out var parsed))
            amount = parsed;

        return new PayPalOrderResult(
            order.Id ?? string.Empty,
            order.Status ?? string.Empty,
            order.Links?.FirstOrDefault(x => string.Equals(x.Rel, "payer-action", StringComparison.OrdinalIgnoreCase))?.Href
                ?? order.Links?.FirstOrDefault(x => string.Equals(x.Rel, "approve", StringComparison.OrdinalIgnoreCase))?.Href,
            capture?.Id,
            amount,
            capture?.Amount?.CurrencyCode,
            order.PaymentSource?.Card.HasValue == true
                ? "Tarjeta"
                : order.PaymentSource?.PayPal.HasValue == true ? "PayPal" : null);
    }

    private PayPalGatewayException BuildException(
        HttpResponseMessage response,
        string json,
        string fallback)
    {
        try
        {
            var error = JsonSerializer.Deserialize<ErrorResponse>(json, JsonOptions);
            logger.LogWarning(
                "PayPal respondió {StatusCode}. Nombre: {Name}. DebugId: {DebugId}. Detalles: {Details}",
                (int)response.StatusCode,
                error?.Name,
                error?.DebugId,
                string.Join("; ", error?.Details?.Select(x => $"{x.Issue}: {x.Description}") ?? []));
            return new PayPalGatewayException(error?.Message ?? fallback, error?.DebugId);
        }
        catch (JsonException exception)
        {
            logger.LogWarning(exception, "PayPal respondió {StatusCode} con un cuerpo no reconocido.", (int)response.StatusCode);
            return new PayPalGatewayException(fallback, inner: exception);
        }
    }

    private void EnsureConfigured()
    {
        if (string.IsNullOrWhiteSpace(settings.ClientId) || string.IsNullOrWhiteSpace(settings.ClientSecret))
            throw new PayPalGatewayException(
                "PayPal Sandbox aún no está configurado. Registra PayPal:ClientId y PayPal:ClientSecret en el backend.");
    }

    private sealed record AccessTokenResponse([property: JsonPropertyName("access_token")] string? AccessToken);
    private sealed record WebhookVerificationResponse(
        [property: JsonPropertyName("verification_status")] string? VerificationStatus);

    private sealed class OrderResponse
    {
        public string? Id { get; set; }
        public string? Status { get; set; }

        [JsonPropertyName("purchase_units")]
        public List<PurchaseUnit>? PurchaseUnits { get; set; }

        public List<Link>? Links { get; set; }

        [JsonPropertyName("payment_source")]
        public PaymentSource? PaymentSource { get; set; }
    }

    private sealed class PaymentSource
    {
        public JsonElement? Card { get; set; }
        public JsonElement? PayPal { get; set; }
    }

    private sealed class PurchaseUnit
    {
        public Payments? Payments { get; set; }
    }

    private sealed class Payments
    {
        public List<Capture>? Captures { get; set; }
    }

    private sealed class Capture
    {
        public string? Id { get; set; }
        public Money? Amount { get; set; }
    }

    private sealed class Money
    {
        [JsonPropertyName("currency_code")]
        public string? CurrencyCode { get; set; }

        public string? Value { get; set; }
    }

    private sealed class RefundResponse
    {
        public string? Id { get; set; }
        public string? Status { get; set; }
        public Money? Amount { get; set; }
    }

    private sealed class Link
    {
        public string? Href { get; set; }
        public string? Rel { get; set; }
    }

    private sealed class ErrorResponse
    {
        public string? Name { get; set; }
        public string? Message { get; set; }

        [JsonPropertyName("debug_id")]
        public string? DebugId { get; set; }

        public List<ErrorDetail>? Details { get; set; }
    }

    private sealed class ErrorDetail
    {
        public string? Issue { get; set; }
        public string? Description { get; set; }
    }
}
