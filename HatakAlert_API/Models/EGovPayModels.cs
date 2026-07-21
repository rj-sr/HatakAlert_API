using System.Text.Json.Serialization;

namespace HatakAlert_API.Models;

public sealed record CreateEGovPayPaymentRequest(
    string? Mobile,
    string? Email,
    string? Name);

public sealed record EGovPayPaymentSessionResponse(
    string TowRecordId,
    string TransactionId,
    Guid PaymentUuid,
    string CheckoutUrl,
    string? ReferenceNumber);

public sealed record EGovPayItem(
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("amount")] decimal Amount);

internal sealed record EGovPayCreateTransactionRequest(
    [property: JsonPropertyName("items")] IReadOnlyList<EGovPayItem> Items,
    [property: JsonPropertyName("amount")] decimal Amount,
    [property: JsonPropertyName("settlement_template_uuid")] Guid SettlementTemplateUuid,
    [property: JsonPropertyName("redirect_url")] string RedirectUrl,
    [property: JsonPropertyName("txnid")] string TransactionId,
    [property: JsonPropertyName("callback_url")] string CallbackUrl,
    [property: JsonPropertyName("digest")] string Digest,
    [property: JsonPropertyName("currency")] string Currency,
    [property: JsonPropertyName("mobile")]
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Mobile,
    [property: JsonPropertyName("email")]
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Email,
    [property: JsonPropertyName("name")]
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Name);
