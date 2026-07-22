using System.Data;
using System.Text.Json;
using HatakAlert_API.Data;
using HatakAlert_API.Models;
using HatakAlert_API.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;

namespace HatakAlert_API.Controllers;

[ApiController]
[Route("api/mobile/tows/{id}/payments")]
public sealed class MobilePaymentsController(
    ISqlStoredProcedureExecutor spExecutor,
    IEGovPayClient eGovPayClient) : ControllerBase
{
    [HttpPost]
    public async Task<IActionResult> CreatePaymentSession(
        string id,
        [FromBody] CreateEGovPayPaymentRequest request,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(id) || request is null)
            return BadRequest(new { message = "A tow record and payment request are required." });

        var towRecord = await GetTowRecordAsync(id, cancellationToken);
        if (towRecord is null)
            return NotFound(new { message = $"Tow record '{id}' was not found." });
        if (towRecord.IsPaid == true)
            return Conflict(new { message = $"Tow record '{id}' is already paid." });
        if (towRecord.TotalFineAmount <= 0)
            return UnprocessableEntity(new { message = "The tow record does not have a payable amount." });

        var transactionId = $"HATAK-{SafeRecordPart(id)}-{Guid.NewGuid():N}";
        EGovPayGatewayResponse gatewayResponse;
        try
        {
            gatewayResponse = await eGovPayClient.CreateTransactionAsync(
                transactionId,
                towRecord.TotalFineAmount,
                [new EGovPayItem($"HatakAlert tow charges - {towRecord.PlateNumber}", towRecord.TotalFineAmount)],
                request,
                cancellationToken);
        }
        catch (InvalidOperationException)
        {
            return StatusCode(StatusCodes.Status503ServiceUnavailable,
                new { message = "eGovPay is not configured on the HatakAlert server." });
        }
        catch (HttpRequestException)
        {
            return StatusCode(StatusCodes.Status502BadGateway,
                new { message = "The eGovPay service could not be reached." });
        }

        if (!gatewayResponse.IsSuccessStatusCode)
            return GatewayResult(gatewayResponse);

        if (!TryReadCreatedTransaction(gatewayResponse.Payload, out var uuid, out var checkoutUrl, out var reference))
            return StatusCode(502, new { message = "eGovPay returned an invalid checkout response." });

        return StatusCode(StatusCodes.Status201Created, new EGovPayPaymentSessionResponse(
            id, transactionId, uuid, checkoutUrl, reference));
    }

    [HttpGet("{transactionUuid:guid}")]
    public async Task<IActionResult> GetPaymentStatus(
        string id,
        Guid transactionUuid,
        CancellationToken cancellationToken)
    {
        EGovPayGatewayResponse response;
        try
        {
            response = await eGovPayClient.GetTransactionAsync(transactionUuid, cancellationToken);
        }
        catch (InvalidOperationException)
        {
            return StatusCode(StatusCodes.Status503ServiceUnavailable,
                new { message = "eGovPay is not configured on the HatakAlert server." });
        }
        catch (HttpRequestException)
        {
            return StatusCode(StatusCodes.Status502BadGateway,
                new { message = "The eGovPay service could not be reached." });
        }

        if (response.IsSuccessStatusCode && !TransactionBelongsToTowRecord(response.Payload, id))
            return NotFound(new { message = "The payment does not belong to this tow record." });

        return GatewayResult(response);
    }

    [HttpPut("{transactionUuid:guid}/void")]
    public async Task<IActionResult> VoidPayment(
        string id,
        Guid transactionUuid,
        CancellationToken cancellationToken)
    {
        try
        {
            var status = await eGovPayClient.GetTransactionAsync(transactionUuid, cancellationToken);
            if (!status.IsSuccessStatusCode) return GatewayResult(status);
            if (!TransactionBelongsToTowRecord(status.Payload, id))
                return NotFound(new { message = "The payment does not belong to this tow record." });

            return GatewayResult(await eGovPayClient.VoidTransactionAsync(transactionUuid, cancellationToken));
        }
        catch (InvalidOperationException)
        {
            return StatusCode(StatusCodes.Status503ServiceUnavailable,
                new { message = "eGovPay is not configured on the HatakAlert server." });
        }
        catch (HttpRequestException)
        {
            return StatusCode(StatusCodes.Status502BadGateway,
                new { message = "The eGovPay service could not be reached." });
        }
    }

    private Task<TowRecordDetailDto?> GetTowRecordAsync(string id, CancellationToken cancellationToken) =>
        spExecutor.QuerySingleOrDefaultAsync(
            "sp_GetTowRecordById",
            TowRecordController.MapToDetailDto,
            [new SqlParameter("@TowRecordId", SqlDbType.VarChar, 50) { Value = id }],
            cancellationToken);

    private IActionResult GatewayResult(EGovPayGatewayResponse response)
    {
        if (response.Payload is { } payload)
            return StatusCode((int)response.StatusCode, payload);

        return StatusCode((int)response.StatusCode, new
        {
            message = "eGovPay returned a non-JSON response.",
            gatewayResponse = response.RawBody
        });
    }

    private static bool TryReadCreatedTransaction(
        JsonElement? payload,
        out Guid paymentUuid,
        out string checkoutUrl,
        out string? referenceNumber)
    {
        paymentUuid = Guid.Empty;
        checkoutUrl = string.Empty;
        referenceNumber = null;

        if (payload is not { ValueKind: JsonValueKind.Object } root ||
            !root.TryGetProperty("data", out var data) ||
            !data.TryGetProperty("uuid", out var uuidElement) ||
            !Guid.TryParse(uuidElement.GetString(), out paymentUuid) ||
            !data.TryGetProperty("url", out var urlElement) ||
            string.IsNullOrWhiteSpace(urlElement.GetString()))
            return false;

        checkoutUrl = urlElement.GetString()!;
        if (data.TryGetProperty("channel", out var channel) &&
            channel.TryGetProperty("refno", out var refNo))
            referenceNumber = refNo.GetString();

        return true;
    }

    private static bool TransactionBelongsToTowRecord(JsonElement? payload, string towRecordId)
    {
        if (payload is not { ValueKind: JsonValueKind.Object } root ||
            !root.TryGetProperty("data", out var data) ||
            !data.TryGetProperty("txnid", out var transactionId))
            return false;

        return transactionId.GetString()?.StartsWith(
            $"HATAK-{SafeRecordPart(towRecordId)}-",
            StringComparison.Ordinal) == true;
    }

    private static string SafeRecordPart(string towRecordId)
    {
        var value = new string(towRecordId
            .Where(character => char.IsLetterOrDigit(character) || character is '-' or '_')
            .ToArray());
        return string.IsNullOrWhiteSpace(value) ? "TOW" : value;
    }
}
