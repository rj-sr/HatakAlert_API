using System;
using System.Data;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using HatakAlert_API.Data;
using HatakAlert_API.Models;

using System.IO;
using Microsoft.AspNetCore.Hosting;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;

namespace HatakAlert_API.Controllers;

[ApiController]
[Route("api/tows")]
public sealed class TowRecordController : ControllerBase
{
    private readonly ISqlStoredProcedureExecutor _spExecutor;
    private readonly IWebHostEnvironment _webHostEnvironment;

    public TowRecordController(ISqlStoredProcedureExecutor spExecutor, IWebHostEnvironment webHostEnvironment)
    {
        _spExecutor = spExecutor;
        _webHostEnvironment = webHostEnvironment;
    }

    /// <summary>
    /// Fetch all tow records ordered by towed date (sp_GetAllTowRecords)
    /// </summary>
    [HttpGet]
    public async Task<IActionResult> GetAllTowRecords(CancellationToken cancellationToken)
    {
        var facilityId = await GetUserFacilityIdAsync(cancellationToken);
        
        var parameters = facilityId != null 
            ? new[] { new SqlParameter("@ImpoundFacilityId", facilityId) } 
            : null;

        var records = await _spExecutor.QueryAsync(
            "sp_GetAllTowRecords",
            MapToDetailDto,
            parameters,
            cancellationToken);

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

        var facilityId = await GetUserFacilityIdAsync(cancellationToken);

        var parameters = new[]
        {
            new SqlParameter("@TowRecordId", id),
            new SqlParameter("@ImpoundFacilityId", (object?)facilityId ?? DBNull.Value)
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

        var facilityId = await GetUserFacilityIdAsync(cancellationToken);

        // First, check if the record exists and matches the user's facility (if isolated)
        if (facilityId != null)
        {
            var checkParams = new[]
            {
                new SqlParameter("@TowRecordId", id),
                new SqlParameter("@ImpoundFacilityId", facilityId)
            };

            var record = await _spExecutor.QuerySingleOrDefaultAsync(
                "sp_GetTowRecordById",
                MapToDetailDto,
                checkParams,
                cancellationToken);

            if (record is null)
            {
                return NotFound(new { message = $"Tow record not found for ID '{id}'." });
            }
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

        var facilityId = await GetUserFacilityIdAsync(cancellationToken);
        if (facilityId != null && request.ImpoundFacilityId != facilityId)
        {
            return BadRequest(new { message = $"You can only create tow records for your assigned facility: '{facilityId}'." });
        }

        // Handle base64 photo upload
        string finalPhotoUrl = request.PhotoEvidenceUrl;
        if (!string.IsNullOrWhiteSpace(request.PhotoBase64))
        {
            try
            {
                var base64Data = request.PhotoBase64;
                if (base64Data.Contains(","))
                {
                    base64Data = base64Data.Split(',')[1];
                }

                var imageBytes = Convert.FromBase64String(base64Data);
                var extension = !string.IsNullOrWhiteSpace(request.PhotoExtension) 
                    ? request.PhotoExtension.Trim() 
                    : ".jpg";

                if (!extension.StartsWith("."))
                {
                    extension = "." + extension;
                }

                var uploadsFolder = Path.Combine(_webHostEnvironment.WebRootPath ?? Path.Combine(Directory.GetCurrentDirectory(), "wwwroot"), "uploads", "evidence");
                if (!Directory.Exists(uploadsFolder))
                {
                    Directory.CreateDirectory(uploadsFolder);
                }

                var uniqueFileName = $"{Guid.NewGuid()}{extension}";
                var filePath = Path.Combine(uploadsFolder, uniqueFileName);
                await System.IO.File.WriteAllBytesAsync(filePath, imageBytes, cancellationToken);

                finalPhotoUrl = $"/uploads/evidence/{uniqueFileName}";
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { message = $"Error saving uploaded evidence photo: {ex.Message}" });
            }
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
            new SqlParameter("@PhotoEvidenceUrl", finalPhotoUrl),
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

        // Trigger asynchronous background owner alert
        _ = Task.Run(() => SendTowingSmsAlertAsync(createdRecord.PlateNumber, createdRecord.ImpoundFacilityName, createdRecord.ViolationName));

        return CreatedAtAction(
            nameof(GetTowRecordById),
            new { id = generatedId },
            createdRecord);
    }

    private async Task SendTowingSmsAlertAsync(string plateNumber, string facilityName, string violationName)
    {
        try
        {
            using var client = new HttpClient();
            
            // 1. Fetch from Mock LTO API
            var ltoUrl = $"https://mocklto-api.onrender.com/api/lto-vehicle-records/by-plate/{Uri.EscapeDataString(plateNumber)}";
            var ltoResponse = await client.GetAsync(ltoUrl);
            if (!ltoResponse.IsSuccessStatusCode)
            {
                return;
            }

            var jsonString = await ltoResponse.Content.ReadAsStringAsync();
            using var doc = JsonDocument.Parse(jsonString);
            var root = doc.RootElement;

            // Find contact/phone number field dynamically
            string? contactNumber = null;
            if (root.TryGetProperty("mobileNumber", out var mobileProp))
            {
                contactNumber = mobileProp.GetString();
            }

            if (string.IsNullOrWhiteSpace(contactNumber))
            {
                foreach (var prop in root.EnumerateObject())
                {
                    var name = prop.Name.ToLower();
                    if (name.Contains("contact") || name.Contains("phone") || name.Contains("mobile") || name.Equals("number"))
                    {
                        contactNumber = prop.Value.GetString();
                        break;
                    }
                }
            }

            // Fallback check if it was nested under registeredOwner
            if (string.IsNullOrWhiteSpace(contactNumber) && root.TryGetProperty("registeredOwner", out var ownerElement))
            {
                foreach (var prop in ownerElement.EnumerateObject())
                {
                    var name = prop.Name.ToLower();
                    if (name.Contains("contact") || name.Contains("phone") || name.Contains("mobile"))
                    {
                        contactNumber = prop.Value.GetString();
                        break;
                    }
                }
            }

            if (string.IsNullOrWhiteSpace(contactNumber))
            {
                if (root.TryGetProperty("registeredOwnerContactNumber", out var rocnProp))
                {
                    contactNumber = rocnProp.GetString();
                }
                else if (root.TryGetProperty("contactNumber", out var cnProp))
                {
                    contactNumber = cnProp.GetString();
                }
            }

            if (string.IsNullOrWhiteSpace(contactNumber))
            {
                return;
            }

            // Sanitize number: remove spaces for SMS API compatibility
            contactNumber = contactNumber.Replace(" ", "").Trim();

            // 2. Post SMS using eMessage API
            var smsUrl = "https://ws-message.e.gov.ph/messaging/v1/sms/push";
            var message = $"HatakAlert: Your vehicle with Plate Number {plateNumber} has been towed to {facilityName} due to {violationName}. Please visit the HatakAlert portal to settle your fine.";
            
            var smsPayload = new
            {
                number = contactNumber,
                message = message
            };

            using var smsRequest = new HttpRequestMessage(HttpMethod.Post, smsUrl)
            {
                Content = JsonContent.Create(smsPayload)
            };
            smsRequest.Headers.Add("X-EMESSAGE-Auth", "40419e47290ae8488a0a796b7c4c66aa");

            await client.SendAsync(smsRequest);
        }
        catch (Exception)
        {
            // Fail silently to prevent crashing CreateTowRecord response
        }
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

        var facilityId = await GetUserFacilityIdAsync(cancellationToken);

        var parameters = new[]
        {
            new SqlParameter("@PlateNumber", plate),
            new SqlParameter("@ImpoundFacilityId", (object?)facilityId ?? DBNull.Value)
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

        var facilityId = await GetUserFacilityIdAsync(cancellationToken);

        // Check if the record exists and belongs to the user's facility (if isolated)
        if (facilityId != null)
        {
            var checkParams = new[]
            {
                new SqlParameter("@TowRecordId", id),
                new SqlParameter("@ImpoundFacilityId", facilityId)
            };

            var record = await _spExecutor.QuerySingleOrDefaultAsync(
                "sp_GetTowRecordById",
                MapToDetailDto,
                checkParams,
                cancellationToken);

            if (record is null)
            {
                return NotFound(new { message = $"Tow record '{id}' not found or you do not have permission to modify it." });
            }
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

        var facilityId = await GetUserFacilityIdAsync(cancellationToken);

        // Check if the record exists and belongs to the user's facility (if isolated)
        if (facilityId != null)
        {
            var checkParams = new[]
            {
                new SqlParameter("@TowRecordId", id),
                new SqlParameter("@ImpoundFacilityId", facilityId)
            };

            var record = await _spExecutor.QuerySingleOrDefaultAsync(
                "sp_GetTowRecordById",
                MapToDetailDto,
                checkParams,
                cancellationToken);

            if (record is null)
            {
                return NotFound(new { message = $"Tow record '{id}' not found or you do not have permission to process payment for it." });
            }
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
        var facilityId = await GetUserFacilityIdAsync(cancellationToken);

        // Check if the record exists and belongs to the user's facility (if isolated)
        if (facilityId != null)
        {
            var checkParams = new[]
            {
                new SqlParameter("@TowRecordId", id),
                new SqlParameter("@ImpoundFacilityId", facilityId)
            };

            var record = await _spExecutor.QuerySingleOrDefaultAsync(
                "sp_GetTowRecordById",
                MapToDetailDto,
                checkParams,
                cancellationToken);

            if (record is null)
            {
                return NotFound(new { message = $"Tow record '{id}' not found or you do not have permission to delete it." });
            }
        }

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

    private async Task<string?> GetUserFacilityIdAsync(CancellationToken cancellationToken)
    {
        if (Request.Headers.TryGetValue("X-User-Id", out var userIdValues) && 
            !string.IsNullOrWhiteSpace(userIdValues.ToString()))
        {
            var userId = userIdValues.ToString();
            var user = await _spExecutor.QuerySingleOrDefaultAsync(
                "sp_GetUserById",
                reader => new {
                    ImpoundFacilityId = reader.IsDBNull(reader.GetOrdinal("ImpoundFacilityId")) ? null : reader.GetString(reader.GetOrdinal("ImpoundFacilityId"))
                },
                new[] { new SqlParameter("@UserAccountId", userId) },
                cancellationToken);

            return user?.ImpoundFacilityId;
        }

        if (Request.Headers.TryGetValue("X-Username", out var usernameValues) && 
            !string.IsNullOrWhiteSpace(usernameValues.ToString()))
        {
            var username = usernameValues.ToString();
            var user = await _spExecutor.QuerySingleOrDefaultAsync(
                "sp_GetUserByUsername",
                reader => new {
                    ImpoundFacilityId = reader.IsDBNull(reader.GetOrdinal("ImpoundFacilityId")) ? null : reader.GetString(reader.GetOrdinal("ImpoundFacilityId"))
                },
                new[] { new SqlParameter("@Username", username) },
                cancellationToken);

            return user?.ImpoundFacilityId;
        }

        return null;
    }

    internal static TowRecordDetailDto MapToDetailDto(SqlDataReader reader) => new()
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
}
