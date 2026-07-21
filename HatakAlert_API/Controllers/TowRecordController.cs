using System.Data;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using HatakAlert_API.Data;
using HatakAlert_API.Models;
using HatakAlert_API.Services;

namespace HatakAlert_API.Controllers;

[ApiController]
[Route("api/tows")]
public sealed class TowRecordController : ControllerBase
{
    private readonly ISqlStoredProcedureExecutor _spExecutor;
    private readonly IEGovPayClient _eGovPayClient;

    public TowRecordController(
        ISqlStoredProcedureExecutor spExecutor,
        IEGovPayClient eGovPayClient)
    {
        _spExecutor = spExecutor;
        _eGovPayClient = eGovPayClient;
    }

    /// <summary>
    /// Create an eGovPay hosted checkout session using the amount stored for the tow record.
    /// </summary>
    [HttpPost("{id}/payments")]
    public async Task<IActionResult> CreatePaymentSession(
        string id,
        [FromBody] CreateEGovPayPaymentRequest request,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(id))
        {
            return BadRequest(new { message = "TowRecordId is required." });
        }

        if (request is null)
        {
            return BadRequest(new { message = "Invalid payment session request payload." });
        }

        var towRecord = await GetTowRecordAsync(id, cancellationToken);
        if (towRecord is null)
        {
            return NotFound(new { message = $"Tow record not found for ID '{id}'." });
        }

        if (towRecord.IsPaid == true)
        {
            return Conflict(new { message = $"Tow record '{id}' is already paid." });
        }

        if (towRecord.TotalFineAmount <= 0)
        {
            return UnprocessableEntity(new { message = "The tow record does not have a payable amount." });
        }

        var transactionId = CreateMerchantTransactionId(id);
        var items = new[]
        {
            new EGovPayItem($"HatakAlert tow charges - {towRecord.PlateNumber}", towRecord.TotalFineAmount)
        };

        var gatewayResponse = await _eGovPayClient.CreateTransactionAsync(
            transactionId,
            towRecord.TotalFineAmount,
            items,
            request,
            cancellationToken);

        if (!gatewayResponse.IsSuccessStatusCode)
        {
            return ToGatewayActionResult(gatewayResponse);
        }

        if (!TryReadCreatedTransaction(gatewayResponse.Payload, out var paymentUuid, out var checkoutUrl, out var refNo))
        {
            return StatusCode(502, new { message = "eGovPay returned an invalid create-transaction response." });
        }

        return StatusCode(StatusCodes.Status201Created, new EGovPayPaymentSessionResponse(
            TowRecordId: id,
            TransactionId: transactionId,
            PaymentUuid: paymentUuid,
            CheckoutUrl: checkoutUrl,
            ReferenceNumber: refNo));
    }

    /// <summary>
    /// Fetch the latest eGovPay status for a transaction.
    /// </summary>
    [HttpGet("{id}/payments/{transactionUuid:guid}")]
    public async Task<IActionResult> GetPaymentStatus(
        string id,
        Guid transactionUuid,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(id))
        {
            return BadRequest(new { message = "TowRecordId is required." });
        }

        var gatewayResponse = await _eGovPayClient.GetTransactionAsync(transactionUuid, cancellationToken);
        if (gatewayResponse.IsSuccessStatusCode && !TransactionBelongsToTowRecord(gatewayResponse.Payload, id))
        {
            return NotFound(new { message = $"Payment transaction was not found for tow record '{id}'." });
        }

        return ToGatewayActionResult(gatewayResponse);
    }

    /// <summary>
    /// Void an eGovPay transaction that has not been completed.
    /// </summary>
    [HttpPut("{id}/payments/{transactionUuid:guid}/void")]
    public async Task<IActionResult> VoidPayment(
        string id,
        Guid transactionUuid,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(id))
        {
            return BadRequest(new { message = "TowRecordId is required." });
        }

        var statusResponse = await _eGovPayClient.GetTransactionAsync(transactionUuid, cancellationToken);
        if (!statusResponse.IsSuccessStatusCode)
        {
            return ToGatewayActionResult(statusResponse);
        }

        if (!TransactionBelongsToTowRecord(statusResponse.Payload, id))
        {
            return NotFound(new { message = $"Payment transaction was not found for tow record '{id}'." });
        }

        var voidResponse = await _eGovPayClient.VoidTransactionAsync(transactionUuid, cancellationToken);
        return ToGatewayActionResult(voidResponse);
    }

    /// <summary>
    /// Fetch all tow records ordered by towed date (sp_GetAllTowRecords)
    /// </summary>
    [HttpGet]
    public async Task<IActionResult> GetAllTowRecords(CancellationToken cancellationToken)
    {
        var records = await _spExecutor.QueryAsync(
            "sp_GetAllTowRecords",
            MapToDetailDto,
            cancellationToken: cancellationToken);

        return Ok(records);
    }

    /// <summary>
    /// Fetch detailed tow record by ID (sp_GetTowRecordById)
    /// </summary>
    [HttpGet("{id}")]
    public async Task<IActionResult> GetTowRecordById(string id, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(id))
        {
            return BadRequest(new { message = "TowRecordId is required." });
        }

        var parameters = new[]
        {
            new SqlParameter("@TowRecordId", id)
        };

        var record = await _spExecutor.QuerySingleOrDefaultAsync(
            "sp_GetTowRecordById",
            MapToDetailDto,
            parameters,
            cancellationToken);

        if (record is null)
        {
            return NotFound(new { message = $"Tow record not found for ID '{id}'." });
        }

        return Ok(record);
    }

    /// <summary>
    /// Fetch audit/status change history log for a vehicle (sp_GetTowStatusHistory)
    /// </summary>
    [HttpGet("{id}/history")]
    public async Task<IActionResult> GetTowStatusHistory(string id, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(id))
        {
            return BadRequest(new { message = "TowRecordId is required." });
        }

        var parameters = new[]
        {
            new SqlParameter("@TowRecordId", id)
        };

        var logs = await _spExecutor.QueryAsync(
            "sp_GetTowStatusHistory",
            reader => new StatusLogDto(
                StatusLogId: reader.GetInt64(reader.GetOrdinal("StatusLogId")),
                TowRecordId: reader.GetString(reader.GetOrdinal("TowRecordId")),
                StatusCode: reader.GetString(reader.GetOrdinal("StatusCode")),
                StatusName: reader.GetString(reader.GetOrdinal("StatusName")),
                ChangedByBadge: reader.GetString(reader.GetOrdinal("ChangedByBadge")),
                Remarks: reader.IsDBNull(reader.GetOrdinal("Remarks")) ? string.Empty : reader.GetString(reader.GetOrdinal("Remarks")),
                LoggedAt: reader.GetDateTime(reader.GetOrdinal("LoggedAt"))
            ),
            parameters,
            cancellationToken);

        return Ok(logs);
    }

    /// <summary>
    /// Create new tow record (sp_CreateTowRecord)
    /// </summary>
    [HttpPost]
    public async Task<IActionResult> CreateTowRecord([FromBody] CreateTowRecordRequest request, CancellationToken cancellationToken)
    {
        if (request is null)
        {
            return BadRequest(new { message = "Invalid request payload." });
        }

        if (string.IsNullOrWhiteSpace(request.PlateNumber))
        {
            return BadRequest(new { message = "Plate number is required." });
        }

        var outputParam = new SqlParameter("@NewTowRecordId", SqlDbType.VarChar, 50)
        {
            Direction = ParameterDirection.Output
        };

        var parameters = new[]
        {
            new SqlParameter("@PlateNumber", request.PlateNumber),
            new SqlParameter("@ViolationTypeId", request.ViolationTypeId),
            new SqlParameter("@OfficerBadgeNumber", request.OfficerBadgeNumber),
            new SqlParameter("@ImpoundFacilityId", request.ImpoundFacilityId),
            new SqlParameter("@StreetAddress", request.StreetAddress),
            new SqlParameter("@Longitude", request.Longitude),
            new SqlParameter("@Latitude", request.Latitude),
            new SqlParameter("@PhotoEvidenceUrl", request.PhotoEvidenceUrl),
            new SqlParameter("@TotalFineAmount", request.TotalFineAmount),
            outputParam
        };

        var createdRecord = await _spExecutor.QuerySingleOrDefaultAsync(
            "sp_CreateTowRecord",
            MapToDetailDto,
            parameters,
            cancellationToken);

        string generatedId = outputParam.Value?.ToString() ?? createdRecord?.TowRecordId ?? string.Empty;

        if (createdRecord is null)
        {
            return StatusCode(500, new { message = "Failed to create tow record in database." });
        }

        return CreatedAtAction(
            nameof(GetTowRecordById),
            new { id = generatedId },
            createdRecord);
    }

    /// <summary>
    /// Search tow record by Plate Number (sp_SearchTowRecordByPlate)
    /// </summary>
    [HttpGet("search/plate")]
    public async Task<IActionResult> SearchTowRecordByPlate([FromQuery] string plate, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(plate))
        {
            return BadRequest(new { message = "Plate number query parameter is required." });
        }

        var parameters = new[]
        {
            new SqlParameter("@PlateNumber", plate)
        };

        var records = await _spExecutor.QueryAsync(
            "sp_SearchTowRecordByPlate",
            MapToDetailDto,
            parameters,
            cancellationToken);

        return Ok(records);
    }

    /// <summary>
    /// Update vehicle tow status lifecycle (sp_UpdateTowStatus)
    /// </summary>
    [HttpPut("{id}/status")]
    public async Task<IActionResult> UpdateTowStatus(string id, [FromBody] UpdateTowStatusRequest request, CancellationToken cancellationToken)
    {
        if (request is null)
        {
            return BadRequest(new { message = "Invalid status request body." });
        }

        var parameters = new[]
        {
            new SqlParameter("@TowRecordId", id),
            new SqlParameter("@TowStatusId", request.TowStatusId),
            new SqlParameter("@ChangedByBadge", request.ChangedByBadge),
            new SqlParameter("@Remarks", request.Remarks)
        };

        var updatedRecord = await _spExecutor.QuerySingleOrDefaultAsync(
            "sp_UpdateTowStatus",
            MapToDetailDto,
            parameters,
            cancellationToken);

        if (updatedRecord is null)
        {
            return NotFound(new { message = $"Failed to update status for TowRecordId '{id}'." });
        }

        return Ok(updatedRecord);
    }

    /// <summary>
    /// Process eGovPay payment transaction for a towed vehicle (sp_ProcessPaymentTransaction)
    /// </summary>
    [HttpPost("{id}/pay")]
    public async Task<IActionResult> ProcessPayment(string id, [FromBody] ProcessPaymentRequest request, CancellationToken cancellationToken)
    {
        if (request is null)
        {
            return BadRequest(new { message = "Invalid payment checkout request payload." });
        }

        var paramTransactionId = new SqlParameter("@PaymentTransactionId", SqlDbType.VarChar, 50) { Direction = ParameterDirection.Output };
        var paramReceiptNumber = new SqlParameter("@ReceiptNumber", SqlDbType.VarChar, 100) { Direction = ParameterDirection.Output };

        var parameters = new[]
        {
            new SqlParameter("@TowRecordId", id),
            new SqlParameter("@PaymentGatewayId", request.PaymentGatewayId),
            new SqlParameter("@PaymentMethodId", request.PaymentMethodId),
            new SqlParameter("@AmountPaid", request.AmountPaid),
            new SqlParameter("@PayerAccountName", request.PayerAccountName),
            paramTransactionId,
            paramReceiptNumber
        };

        var updatedRecord = await _spExecutor.QuerySingleOrDefaultAsync(
            "sp_ProcessPaymentTransaction",
            MapToDetailDto,
            parameters,
            cancellationToken);

        string generatedTxId = paramTransactionId.Value?.ToString() ?? string.Empty;
        string generatedReceipt = paramReceiptNumber.Value?.ToString() ?? string.Empty;

        if (updatedRecord is null)
        {
            return StatusCode(500, new { message = "Failed to settle payment transaction." });
        }

        return Ok(new ProcessPaymentResponse(
            PaymentTransactionId: generatedTxId,
            ReceiptNumber: generatedReceipt,
            TowRecordDetails: updatedRecord));
    }

    /// <summary>
    /// Delete a tow record from the database (sp_DeleteTowRecord)
    /// </summary>
    [HttpDelete("{id}")]
    public async Task<IActionResult> DeleteTowRecord(string id, CancellationToken cancellationToken)
    {
        var parameters = new[]
        {
            new SqlParameter("@TowRecordId", id)
        };

        var result = await _spExecutor.ExecuteScalarAsync<string>(
            "sp_DeleteTowRecord",
            parameters,
            cancellationToken);

        return Ok(new { message = $"Tow record '{id}' deleted successfully." });
    }

    private static TowRecordDetailDto MapToDetailDto(SqlDataReader reader) => new()
    {
        TowRecordId = reader.GetString(reader.GetOrdinal("TowRecordId")),
        PlateNumber = reader.GetString(reader.GetOrdinal("PlateNumber")),
        StreetAddress = reader.GetString(reader.GetOrdinal("StreetAddress")),
        TowLatitude = reader.GetDouble(reader.GetOrdinal("TowLatitude")),
        TowLongitude = reader.GetDouble(reader.GetOrdinal("TowLongitude")),
        PhotoEvidenceUrl = reader.GetString(reader.GetOrdinal("PhotoEvidenceUrl")),
        TotalFineAmount = reader.GetDecimal(reader.GetOrdinal("TotalFineAmount")),
        TowedAt = reader.GetDateTime(reader.GetOrdinal("TowedAt")),
        
        TowStatusId = reader.GetInt32(reader.GetOrdinal("TowStatusId")),
        TowStatusCode = reader.GetString(reader.GetOrdinal("TowStatusCode")),
        TowStatusName = reader.GetString(reader.GetOrdinal("TowStatusName")),
        
        ViolationTypeId = reader.GetInt32(reader.GetOrdinal("ViolationTypeId")),
        ViolationCode = reader.GetString(reader.GetOrdinal("ViolationCode")),
        ViolationName = reader.GetString(reader.GetOrdinal("ViolationName")),
        StandardFineAmount = reader.GetDecimal(reader.GetOrdinal("StandardFineAmount")),
        
        OfficerBadgeNumber = reader.GetString(reader.GetOrdinal("OfficerBadgeNumber")),
        OfficerName = reader.GetString(reader.GetOrdinal("OfficerName")),
        AgencyId = reader.GetInt32(reader.GetOrdinal("AgencyId")),
        AgencyCode = reader.GetString(reader.GetOrdinal("AgencyCode")),
        AgencyName = reader.GetString(reader.GetOrdinal("AgencyName")),
        
        TowingOperatorId = reader.GetInt32(reader.GetOrdinal("TowingOperatorId")),
        TowingOperatorName = reader.GetString(reader.GetOrdinal("TowingOperatorName")),
        OperatorContact = reader.GetString(reader.GetOrdinal("OperatorContact")),
        
        ImpoundFacilityId = reader.GetString(reader.GetOrdinal("ImpoundFacilityId")),
        ImpoundFacilityName = reader.GetString(reader.GetOrdinal("ImpoundFacilityName")),
        ImpoundFacilityAddress = reader.GetString(reader.GetOrdinal("ImpoundFacilityAddress")),
        ImpoundContactNumber = reader.GetString(reader.GetOrdinal("ImpoundContactNumber")),
        ImpoundLatitude = reader.GetDouble(reader.GetOrdinal("ImpoundLatitude")),
        ImpoundLongitude = reader.GetDouble(reader.GetOrdinal("ImpoundLongitude")),
        DailyStorageFee = reader.GetDecimal(reader.GetOrdinal("DailyStorageFee")),
        OperatingHoursTypeId = reader.GetInt32(reader.GetOrdinal("OperatingHoursTypeId")),
        OperatingHoursCode = reader.GetString(reader.GetOrdinal("OperatingHoursCode")),
        OperatingHoursName = reader.GetString(reader.GetOrdinal("OperatingHoursName")),

        PaymentTransactionId = reader.IsDBNull(reader.GetOrdinal("PaymentTransactionId")) ? null : reader.GetString(reader.GetOrdinal("PaymentTransactionId")),
        ReceiptNumber = reader.IsDBNull(reader.GetOrdinal("ReceiptNumber")) ? null : reader.GetString(reader.GetOrdinal("ReceiptNumber")),
        PaymentGatewayName = reader.IsDBNull(reader.GetOrdinal("PaymentGatewayName")) ? null : reader.GetString(reader.GetOrdinal("PaymentGatewayName")),
        PaymentMethodName = reader.IsDBNull(reader.GetOrdinal("PaymentMethodName")) ? null : reader.GetString(reader.GetOrdinal("PaymentMethodName")),
        AmountPaid = reader.IsDBNull(reader.GetOrdinal("AmountPaid")) ? null : reader.GetDecimal(reader.GetOrdinal("AmountPaid")),
        PayerAccountName = reader.IsDBNull(reader.GetOrdinal("PayerAccountName")) ? null : reader.GetString(reader.GetOrdinal("PayerAccountName")),
        PaymentStatusCode = reader.IsDBNull(reader.GetOrdinal("PaymentStatusCode")) ? null : reader.GetString(reader.GetOrdinal("PaymentStatusCode")),
        PaymentStatusName = reader.IsDBNull(reader.GetOrdinal("PaymentStatusName")) ? null : reader.GetString(reader.GetOrdinal("PaymentStatusName")),
        IsPaid = reader.IsDBNull(reader.GetOrdinal("IsPaid")) ? null : reader.GetBoolean(reader.GetOrdinal("IsPaid")),
        PaidAt = reader.IsDBNull(reader.GetOrdinal("PaidAt")) ? null : reader.GetDateTime(reader.GetOrdinal("PaidAt"))
    };

    private Task<TowRecordDetailDto?> GetTowRecordAsync(string id, CancellationToken cancellationToken)
    {
        var parameters = new[] { new SqlParameter("@TowRecordId", id) };
        return _spExecutor.QuerySingleOrDefaultAsync(
            "sp_GetTowRecordById",
            MapToDetailDto,
            parameters,
            cancellationToken);
    }

    private IActionResult ToGatewayActionResult(EGovPayGatewayResponse response)
    {
        if (response.Payload is { } payload)
        {
            return StatusCode((int)response.StatusCode, payload);
        }

        return StatusCode((int)response.StatusCode, new
        {
            message = "eGovPay returned a non-JSON response.",
            gatewayResponse = response.RawBody
        });
    }

    private static string CreateMerchantTransactionId(string towRecordId)
    {
        return $"HATAK-{GetTransactionRecordPart(towRecordId)}-{Guid.NewGuid():N}";
    }

    private static bool TransactionBelongsToTowRecord(
        System.Text.Json.JsonElement? payload,
        string towRecordId)
    {
        if (payload is not { ValueKind: System.Text.Json.JsonValueKind.Object } root ||
            !root.TryGetProperty("data", out var data) ||
            !data.TryGetProperty("txnid", out var transactionIdElement))
        {
            return false;
        }

        var expectedPrefix = $"HATAK-{GetTransactionRecordPart(towRecordId)}-";
        return transactionIdElement.GetString()?.StartsWith(expectedPrefix, StringComparison.Ordinal) == true;
    }

    private static string GetTransactionRecordPart(string towRecordId)
    {
        var safeTowRecordId = SanitizeTowRecordId(towRecordId);
        return string.IsNullOrWhiteSpace(safeTowRecordId) ? "TOW" : safeTowRecordId;
    }

    private static string SanitizeTowRecordId(string towRecordId) =>
        new(towRecordId
            .Where(character => char.IsLetterOrDigit(character) || character is '-' or '_')
            .ToArray());

    private static bool TryReadCreatedTransaction(
        System.Text.Json.JsonElement? payload,
        out Guid paymentUuid,
        out string checkoutUrl,
        out string? referenceNumber)
    {
        paymentUuid = Guid.Empty;
        checkoutUrl = string.Empty;
        referenceNumber = null;

        if (payload is not { ValueKind: System.Text.Json.JsonValueKind.Object } root ||
            !root.TryGetProperty("data", out var data) ||
            !data.TryGetProperty("uuid", out var uuidElement) ||
            !Guid.TryParse(uuidElement.GetString(), out paymentUuid) ||
            !data.TryGetProperty("url", out var urlElement))
        {
            return false;
        }

        var url = urlElement.GetString();
        if (string.IsNullOrWhiteSpace(url))
        {
            return false;
        }

        checkoutUrl = url;

        if (data.TryGetProperty("channel", out var channel) &&
            channel.TryGetProperty("refno", out var refNoElement))
        {
            referenceNumber = refNoElement.GetString();
        }

        return true;
    }
}
