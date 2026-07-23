using System.Text.Json;
using HatakAlert_API.Configuration;
using HatakAlert_API.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;

namespace HatakAlert_API.Controllers;

[ApiController]
[Route("api/payments/egovpay")]
public sealed class EGovPayWebhookController(
    IEGovPayClient eGovPayClient,
    IApplicationConfig config,
    ILogger<EGovPayWebhookController> logger) : ControllerBase
{
    private static readonly HashSet<string> SuccessfulStatuses =
        new(StringComparer.OrdinalIgnoreCase)
        {
            "PAID",
            "SUCCESS",
            "COMPLETED"
        };

    /// <summary>
    /// Browser return target after the hosted eGovPay checkout.
    /// </summary>
    [HttpGet("return")]
    public IActionResult PaymentReturn([FromQuery] Guid? transactionUuid = null)
    {
        Response.Headers.CacheControl = "no-store";

        var appReturnUrl = config.EGovPayAppReturnUrl;
        if (transactionUuid is null)
            return Redirect(appReturnUrl);

        return Redirect(QueryHelpers.AddQueryString(
            appReturnUrl,
            "transactionUuid",
            transactionUuid.Value.ToString("D")));
    }

    /// <summary>
    /// Receives eGovPay status notifications and verifies them with eGovPay.
    /// </summary>
    [HttpPost("callback")]
    public async Task<IActionResult> PaymentCallback(
        [FromBody] JsonElement notification,
        CancellationToken cancellationToken)
    {
        if (!TryGetTransactionUuid(notification, out var transactionUuid))
        {
            logger.LogWarning("Received an eGovPay callback without a transaction UUID.");
            return BadRequest(new { message = "Transaction UUID is required." });
        }

        EGovPayGatewayResponse verification;
        try
        {
            verification = await eGovPayClient.GetTransactionAsync(
                transactionUuid,
                cancellationToken);
        }
        catch (InvalidOperationException)
        {
            logger.LogError("eGovPay is not configured while processing callback {TransactionUuid}.",
                transactionUuid);
            return StatusCode(StatusCodes.Status503ServiceUnavailable,
                new { message = "eGovPay is not configured on the HatakAlert server." });
        }
        catch (HttpRequestException)
        {
            logger.LogWarning("Could not reach eGovPay to verify callback {TransactionUuid}.",
                transactionUuid);
            return StatusCode(StatusCodes.Status502BadGateway,
                new { message = "The eGovPay transaction could not be verified." });
        }

        if (!verification.IsSuccessStatusCode)
        {
            logger.LogWarning(
                "eGovPay verification failed for {TransactionUuid} with HTTP {StatusCode}.",
                transactionUuid,
                (int)verification.StatusCode);
            return StatusCode(StatusCodes.Status502BadGateway,
                new { message = "The eGovPay transaction could not be verified." });
        }

        if (!TryReadVerifiedTransaction(
                verification.Payload,
                out var merchantTransactionId,
                out var paymentStatus))
        {
            logger.LogWarning("eGovPay returned an invalid transaction response for {TransactionUuid}.",
                transactionUuid);
            return StatusCode(StatusCodes.Status502BadGateway,
                new { message = "eGovPay returned an invalid transaction response." });
        }

        if (!merchantTransactionId.StartsWith("HATAK-", StringComparison.Ordinal))
        {
            logger.LogWarning("Rejected non-HatakAlert eGovPay transaction {TransactionUuid}.",
                transactionUuid);
            return BadRequest(new { message = "The transaction does not belong to HatakAlert." });
        }

        var isPaid = SuccessfulStatuses.Contains(paymentStatus);

        // TODO: Persist the verified transaction status idempotently when the
        // eGovPay callback contract and local payment-status mapping are finalized.
        // Never use an amount or payment status taken directly from notification.

        logger.LogInformation(
            "Verified eGovPay callback {TransactionUuid} with status {PaymentStatus}.",
            transactionUuid,
            paymentStatus);

        return Ok(new
        {
            message = "Callback received.",
            transactionUuid,
            paymentStatus,
            isPaid
        });
    }

    private static bool TryGetTransactionUuid(
        JsonElement notification,
        out Guid transactionUuid)
    {
        transactionUuid = Guid.Empty;
        if (notification.ValueKind != JsonValueKind.Object)
            return false;

        if (TryReadGuid(notification, "uuid", out transactionUuid) ||
            TryReadGuid(notification, "transaction_uuid", out transactionUuid))
            return true;

        if (notification.TryGetProperty("data", out var data) &&
            data.ValueKind == JsonValueKind.Object &&
            TryReadGuid(data, "uuid", out transactionUuid))
            return true;

        return notification.TryGetProperty("transaction", out var transaction) &&
               transaction.ValueKind == JsonValueKind.Object &&
               TryReadGuid(transaction, "uuid", out transactionUuid);
    }

    private static bool TryReadGuid(
        JsonElement element,
        string propertyName,
        out Guid value)
    {
        value = Guid.Empty;
        return element.TryGetProperty(propertyName, out var property) &&
               property.ValueKind == JsonValueKind.String &&
               Guid.TryParse(property.GetString(), out value);
    }

    private static bool TryReadVerifiedTransaction(
        JsonElement? payload,
        out string merchantTransactionId,
        out string paymentStatus)
    {
        merchantTransactionId = string.Empty;
        paymentStatus = string.Empty;

        if (payload is not { ValueKind: JsonValueKind.Object } root ||
            !root.TryGetProperty("data", out var data) ||
            data.ValueKind != JsonValueKind.Object ||
            !data.TryGetProperty("txnid", out var transactionIdElement) ||
            !data.TryGetProperty("payment_status", out var statusElement))
            return false;

        merchantTransactionId = transactionIdElement.GetString() ?? string.Empty;
        paymentStatus = statusElement.GetString() ?? string.Empty;
        return !string.IsNullOrWhiteSpace(merchantTransactionId) &&
               !string.IsNullOrWhiteSpace(paymentStatus);
    }
}
