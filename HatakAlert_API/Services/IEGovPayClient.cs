using System.Net;
using System.Text.Json;
using HatakAlert_API.Models;

namespace HatakAlert_API.Services;

public interface IEGovPayClient
{
    Task<EGovPayGatewayResponse> CreateTransactionAsync(
        string transactionId,
        decimal amount,
        IReadOnlyList<EGovPayItem> items,
        CreateEGovPayPaymentRequest request,
        CancellationToken cancellationToken = default);

    Task<EGovPayGatewayResponse> GetTransactionAsync(
        Guid transactionUuid,
        CancellationToken cancellationToken = default);

    Task<EGovPayGatewayResponse> VoidTransactionAsync(
        Guid transactionUuid,
        CancellationToken cancellationToken = default);
}

public sealed record EGovPayGatewayResponse(
    HttpStatusCode StatusCode,
    JsonElement? Payload,
    string? RawBody)
{
    public bool IsSuccessStatusCode => (int)StatusCode is >= 200 and <= 299;
}
