using System.Globalization;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using HatakAlert_API.Configuration;
using HatakAlert_API.Models;

namespace HatakAlert_API.Services;

public sealed class EGovPayClient(HttpClient httpClient, IApplicationConfig config) : IEGovPayClient
{
    private const string ApiTokenHeader = "X-eGovPay-Token";

    public Task<EGovPayGatewayResponse> CreateTransactionAsync(
        string transactionId,
        decimal amount,
        IReadOnlyList<EGovPayItem> items,
        CreateEGovPayPaymentRequest request,
        CancellationToken cancellationToken = default)
    {
        var apiToken = config.EGovPayApiToken;
        var payload = new EGovPayCreateTransactionRequest(
            items,
            amount,
            config.EGovPaySettlementTemplateUuid,
            config.EGovPayRedirectUrl,
            transactionId,
            config.EGovPayCallbackUrl,
            CreateDigest(amount, transactionId, apiToken),
            "PHP",
            NullIfWhiteSpace(request.Mobile),
            NullIfWhiteSpace(request.Email),
            NullIfWhiteSpace(request.Name));

        return SendAsync(HttpMethod.Post, "api/v1/transaction", payload, apiToken, cancellationToken);
    }

    public Task<EGovPayGatewayResponse> GetTransactionAsync(Guid transactionUuid, CancellationToken cancellationToken = default) =>
        SendAsync(HttpMethod.Get, $"api/v1/transaction/{transactionUuid:D}", null,
            config.EGovPayApiToken, cancellationToken);

    public Task<EGovPayGatewayResponse> VoidTransactionAsync(Guid transactionUuid, CancellationToken cancellationToken = default) =>
        SendAsync(HttpMethod.Put, $"api/v1/transaction/{transactionUuid:D}/void", null,
            config.EGovPayApiToken, cancellationToken);

    private async Task<EGovPayGatewayResponse> SendAsync(
        HttpMethod method,
        string relativePath,
        object? payload,
        string apiToken,
        CancellationToken cancellationToken)
    {
        var baseUrl = config.EGovPayBaseUrl.TrimEnd('/') + "/";
        using var request = new HttpRequestMessage(method, new Uri(new Uri(baseUrl), relativePath));
        request.Headers.Add(ApiTokenHeader, apiToken);
        if (payload is not null) request.Content = JsonContent.Create(payload);

        using var response = await httpClient.SendAsync(request, cancellationToken);
        var body = await response.Content.ReadAsStringAsync(cancellationToken);
        if (string.IsNullOrWhiteSpace(body))
            return new EGovPayGatewayResponse(response.StatusCode, null, null);

        try
        {
            using var document = JsonDocument.Parse(body);
            return new EGovPayGatewayResponse(response.StatusCode, document.RootElement.Clone(), null);
        }
        catch (JsonException)
        {
            return new EGovPayGatewayResponse(response.StatusCode, null, body);
        }
    }

    private static string CreateDigest(decimal amount, string transactionId, string apiToken)
    {
        var amountText = amount.ToString("0.############################", CultureInfo.InvariantCulture);
        var message = Encoding.UTF8.GetBytes($"{amountText}|{transactionId}");
        var key = Encoding.UTF8.GetBytes(apiToken);
        return Convert.ToHexString(HMACSHA256.HashData(key, message)).ToLowerInvariant();
    }

    private static string? NullIfWhiteSpace(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
