using System.Collections.Concurrent;
using System.Data;
using System.Globalization;
using System.Text.RegularExpressions;
using HatakAlert_API.Data;
using HatakAlert_API.Models;
using HatakAlert_API.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;

namespace HatakAlert_API.Controllers;

[ApiController]
[Route("api/mobile")]
public sealed partial class MobileController(
    ISqlStoredProcedureExecutor spExecutor,
    ILtoVehicleClient ltoVehicleClient) : ControllerBase
{
    private static readonly ConcurrentDictionary<string, DateTime> ReadAllAt = new();

    private static readonly string[] LifecycleCodes =
    [
        "TOWED",
        "IMPOUNDED",
        "AWAITING_PAYMENT",
        "PAID",
        "READY_FOR_RELEASE",
        "RELEASED"
    ];

    private static readonly string[] LifecycleLabels =
    [
        "Towed",
        "Impounded",
        "Awaiting\nPayment",
        "Paid",
        "Ready for\nRelease",
        "Released"
    ];

    [HttpGet("verification")]
    public async Task<ActionResult<MobileVerificationResponse>> Verify(CancellationToken cancellationToken)
    {
        await GetAllRecordsAsync(cancellationToken);
        return Ok(new MobileVerificationResponse("success"));
    }

    [HttpGet("home")]
    public async Task<ActionResult<MobileHomeResponse>> GetHome(CancellationToken cancellationToken)
    {
        var record = (await GetVisibleRecordsAsync(cancellationToken)).FirstOrDefault();
        MobileRecentActivity? activity = null;

        if (record is not null)
        {
            var vehicle = await GetVehicleSafelyAsync(record.PlateNumber, cancellationToken);
            activity = new MobileRecentActivity(
                record.PlateNumber,
                DescribeVehicle(vehicle),
                DisplayStatus(record),
                record.StreetAddress,
                FormatActivityDate(record.TowedAt),
                record.TowRecordId);
        }

        return Ok(new MobileHomeResponse(GetDisplayName(), activity));
    }

    [HttpGet("vehicles")]
    public async Task<ActionResult<IReadOnlyList<MobileTrackedVehicle>>> GetTrackedVehicles(
        CancellationToken cancellationToken)
    {
        var records = (await GetVisibleRecordsAsync(cancellationToken))
            .Where(record => !record.TowStatusCode.Equals("RELEASED", StringComparison.OrdinalIgnoreCase))
            .GroupBy(record => NormalizePlate(record.PlateNumber))
            .Select(group => group.OrderByDescending(record => record.TowedAt).First())
            .ToArray();

        var vehicles = await Task.WhenAll(records.Select(async record =>
        {
            var vehicle = await GetVehicleSafelyAsync(record.PlateNumber, cancellationToken);
            return new MobileTrackedVehicle(
                record.TowRecordId,
                record.PlateNumber,
                DescribeVehicle(vehicle),
                DisplayStatus(record).ToUpperInvariant(),
                record.ImpoundFacilityName,
                $"Towed on {record.TowedAt:MMM d, yyyy} · {record.TowedAt:h:mm tt}",
                $"Reference No.: {ReferenceNumber(record)}");
        }));

        return Ok(vehicles);
    }

    [HttpGet("tows/search")]
    public async Task<ActionResult<MobilePlateSearchResponse>> SearchByPlate(
        [FromQuery] string plate,
        CancellationToken cancellationToken)
    {
        var normalized = NormalizePlate(plate);
        if (!IsValidPlate(normalized))
        {
            return Ok(new MobilePlateSearchResponse("invalid", plate.Trim().ToUpperInvariant()));
        }

        var parameters = new[]
        {
            new SqlParameter("@PlateNumber", SqlDbType.VarChar, 50) { Value = plate.Trim() },
            new SqlParameter("@ImpoundFacilityId", SqlDbType.VarChar, 50) { Value = DBNull.Value }
        };

        var matches = await spExecutor.QueryAsync(
            "sp_SearchTowRecordByPlate",
            TowRecordController.MapToDetailDto,
            parameters,
            cancellationToken);

        var record = matches
            .Where(candidate => NormalizePlate(candidate.PlateNumber) == normalized)
            .Where(IsVisible)
            .OrderByDescending(candidate => candidate.TowedAt)
            .FirstOrDefault();

        if (record is null)
        {
            return Ok(new MobilePlateSearchResponse("noRecord", plate.Trim().ToUpperInvariant()));
        }

        var vehicle = await GetVehicleSafelyAsync(record.PlateNumber, cancellationToken);
        return Ok(new MobilePlateSearchResponse(
            "success",
            record.PlateNumber,
            record.TowRecordId,
            DescribeVehicle(vehicle),
            record.TowedAt.ToString("MMMM d, yyyy, h:mm tt", CultureInfo.InvariantCulture),
            DisplayStatus(record)));
    }

    [HttpGet("tows/{id}/summary")]
    public async Task<ActionResult<MobileTowSummary>> GetTowSummary(
        string id,
        CancellationToken cancellationToken)
    {
        var record = await GetVisibleRecordAsync(id, cancellationToken);
        if (record is null)
        {
            return NotFound(new { message = $"Tow record '{id}' was not found." });
        }

        var vehicle = await GetVehicleSafelyAsync(record.PlateNumber, cancellationToken);
        var isPaid = record.IsPaid == true;
        var hasEvidence = !string.IsNullOrWhiteSpace(record.PhotoEvidenceUrl);

        return Ok(new MobileTowSummary(
            record.TowRecordId,
            record.PlateNumber,
            DescribeVehicle(vehicle),
            DisplayStatus(record),
            isPaid ? 0 : record.TotalFineAmount,
            record.ViolationName,
            record.TowedAt.ToString("MMMM d, yyyy, h:mm tt", CultureInfo.InvariantCulture),
            record.StreetAddress,
            record.ImpoundFacilityName,
            ReferenceNumber(record),
            [
                new("Was my vehicle towed?", "Yes — record confirmed", true),
                new("Why was it towed?", record.ViolationName, true),
                new("Where is it now?", record.ImpoundFacilityName, true),
                new("Is there evidence?", hasEvidence ? "Photo evidence is on record" : "No photo is currently available", hasEvidence),
                new("How do I recover it?", isPaid ? "Payment completed" : $"Pay ₱{record.TotalFineAmount:N0} via eGovPay", isPaid)
            ],
            MapLocation(record)));
    }

    [HttpGet("tows/{id}/map")]
    public async Task<ActionResult<MobileMapLocation>> GetMap(
        string id,
        CancellationToken cancellationToken)
    {
        var record = await GetVisibleRecordAsync(id, cancellationToken);
        return record is null
            ? NotFound(new { message = $"Tow record '{id}' was not found." })
            : Ok(MapLocation(record));
    }

    [HttpGet("tows/{id}/details")]
    public async Task<ActionResult<MobileTowDetails>> GetDetails(
        string id,
        CancellationToken cancellationToken)
    {
        var record = await GetVisibleRecordAsync(id, cancellationToken);
        if (record is null)
        {
            return NotFound(new { message = $"Tow record '{id}' was not found." });
        }

        var vehicle = await GetVehicleSafelyAsync(record.PlateNumber, cancellationToken);
        var fees = CalculateFees(record);
        var currentIndex = LifecycleIndex(record.TowStatusCode);

        return Ok(new MobileTowDetails(
            record.TowRecordId,
            ReferenceNumber(record),
            record.PlateNumber,
            DescribeVehicle(vehicle, multiline: true),
            DisplayStatus(record).ToUpperInvariant(),
            record.TowedAt.ToString("MMMM d, yyyy\nh:mm tt", CultureInfo.InvariantCulture),
            record.ViolationName,
            record.ViolationCode,
            record.OfficerName,
            record.StreetAddress,
            record.ImpoundFacilityName,
            fees.Towing,
            fees.Violation + fees.Storage,
            LifecycleLabels.Select((label, index) =>
                new MobileProgressStep(label, index < currentIndex, index == currentIndex)).ToArray()));
    }

    [HttpGet("tows/{id}/route")]
    public async Task<ActionResult<MobileTowRoute>> GetRoute(
        string id,
        CancellationToken cancellationToken)
    {
        var record = await GetVisibleRecordAsync(id, cancellationToken);
        if (record is null)
        {
            return NotFound(new { message = $"Tow record '{id}' was not found." });
        }

        var distance = HaversineKilometres(
            record.TowLatitude,
            record.TowLongitude,
            record.ImpoundLatitude,
            record.ImpoundLongitude);
        var minutes = Math.Max(1, (int)Math.Ceiling(distance / 25d * 60d));

        return Ok(new MobileTowRoute(
            record.TowLatitude,
            record.TowLongitude,
            record.StreetAddress,
            record.StreetAddress,
            $"{minutes} min",
            $"{distance:N1} km",
            MapLocation(record)));
    }

    [HttpGet("tows/{id}/evidence")]
    public async Task<ActionResult<MobilePhotoEvidence>> GetEvidence(
        string id,
        CancellationToken cancellationToken)
    {
        var record = await GetVisibleRecordAsync(id, cancellationToken);
        if (record is null)
        {
            return NotFound(new { message = $"Tow record '{id}' was not found." });
        }

        var vehicle = await GetVehicleSafelyAsync(record.PlateNumber, cancellationToken);
        var photos = string.IsNullOrWhiteSpace(record.PhotoEvidenceUrl)
            ? []
            : new[] { AbsoluteMediaUrl(record.PhotoEvidenceUrl) };

        return Ok(new MobilePhotoEvidence(
            record.TowRecordId,
            ReferenceNumber(record),
            record.PlateNumber,
            DescribeVehicle(vehicle, multiline: true),
            DisplayStatus(record).ToUpperInvariant(),
            record.TowedAt.ToString("MMMM d, yyyy\nh:mm tt", CultureInfo.InvariantCulture),
            record.TowedAt.ToString("MMMM d, yyyy - h:mm tt", CultureInfo.InvariantCulture),
            record.OfficerName,
            record.StreetAddress,
            record.ViolationName,
            photos));
    }

    [HttpGet("tows/{id}/release-details")]
    public async Task<ActionResult<MobileReleaseDetails>> GetReleaseDetails(
        string id,
        CancellationToken cancellationToken)
    {
        var record = await GetVisibleRecordAsync(id, cancellationToken);
        if (record is null)
        {
            return NotFound(new { message = $"Tow record '{id}' was not found." });
        }

        var (days, hours) = SplitOperatingHours(record.OperatingHoursCode, record.OperatingHoursName);
        return Ok(new MobileReleaseDetails(
            record.TowRecordId,
            ReferenceNumber(record),
            record.ImpoundFacilityName,
            record.ImpoundFacilityAddress,
            days,
            hours,
            MapLocation(record),
            [
                new("Proof of Payment", "Full payment of towing, storage, and violation charges."),
                new("Valid Government ID", "A valid government-issued ID of the registered owner."),
                new("Original OR/CR", "The vehicle's original receipt and certificate of registration."),
                new("Vehicle Keys", "Bring the vehicle keys for turnover."),
                new("Authorization Letter (if representative)", "Signed authorization and a valid ID of the representative.")
            ]));
    }

    [HttpGet("tows/{id}/status-history")]
    public async Task<ActionResult<MobileVehicleStatus>> GetStatusHistory(
        string id,
        CancellationToken cancellationToken)
    {
        var record = await GetVisibleRecordAsync(id, cancellationToken);
        if (record is null)
        {
            return NotFound(new { message = $"Tow record '{id}' was not found." });
        }

        var history = await GetHistoryAsync(id, cancellationToken);
        var vehicle = await GetVehicleSafelyAsync(record.PlateNumber, cancellationToken);
        var currentIndex = LifecycleIndex(record.TowStatusCode);
        var historyByCode = history
            .GroupBy(log => log.StatusCode, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(group => group.Key, group => group.OrderBy(log => log.LoggedAt).Last(), StringComparer.OrdinalIgnoreCase);

        var steps = LifecycleCodes.Select((code, index) =>
        {
            historyByCode.TryGetValue(code, out var log);
            var timestamp = log is not null
                ? log.LoggedAt.ToString("MMMM d, yyyy\nh:mm tt", CultureInfo.InvariantCulture)
                : index == 0
                    ? record.TowedAt.ToString("MMMM d, yyyy\nh:mm tt", CultureInfo.InvariantCulture)
                    : "--";

            return new MobileVehicleStatusStep(
                LifecycleLabels[index].Replace("\n", " "),
                StatusDescription(code),
                timestamp,
                index < currentIndex,
                index == currentIndex,
                index < LifecycleCodes.Length - 1);
        }).ToArray();

        return Ok(new MobileVehicleStatus(
            record.TowRecordId,
            ReferenceNumber(record),
            record.PlateNumber,
            DescribeVehicle(vehicle, multiline: true),
            DisplayStatus(record).ToUpperInvariant(),
            record.TowedAt.ToString("MMMM d, yyyy\nh:mm tt", CultureInfo.InvariantCulture),
            steps));
    }

    [HttpGet("tows/{id}/payment-details")]
    public async Task<ActionResult<MobilePaymentDetails>> GetPaymentDetails(
        string id,
        CancellationToken cancellationToken)
    {
        var record = await GetVisibleRecordAsync(id, cancellationToken);
        if (record is null)
        {
            return NotFound(new { message = $"Tow record '{id}' was not found." });
        }

        var fees = CalculateFees(record);
        var rows = new List<MobilePaymentFee>();
        if (fees.Towing > 0) rows.Add(new("Towing Fee", fees.Towing));
        if (fees.Storage > 0) rows.Add(new("Storage Fee", fees.Storage));
        if (fees.Violation > 0) rows.Add(new("Violation Fine", fees.Violation));
        rows.Add(new("Total", record.IsPaid == true ? 0 : record.TotalFineAmount, true));

        return Ok(new MobilePaymentDetails(
            record.TowRecordId,
            record.PlateNumber,
            record.IsPaid == true ? 0 : record.TotalFineAmount,
            rows,
            [new("egovpay", "Pay through eGovPay")]));
    }

    [HttpGet("notifications")]
    public async Task<ActionResult<IReadOnlyList<MobileNotification>>> GetNotifications(
        CancellationToken cancellationToken)
    {
        var readAt = ReadAllAt.GetValueOrDefault(GetClientId());
        var records = await GetVisibleRecordsAsync(cancellationToken);
        var notifications = records
            .Select(CreateNotification)
            .Where(notification => notification is not null)
            .Cast<(MobileNotification Item, DateTime OccurredAt)>()
            .OrderByDescending(notification => notification.OccurredAt)
            .Take(30)
            .Select(notification => notification.Item with { IsRead = notification.OccurredAt <= readAt })
            .ToArray();

        return Ok(notifications);
    }

    [HttpPut("notifications/read-all")]
    public IActionResult MarkAllNotificationsRead()
    {
        ReadAllAt[GetClientId()] = DateTime.Now;
        return NoContent();
    }

    private async Task<IReadOnlyList<TowRecordDetailDto>> GetAllRecordsAsync(CancellationToken cancellationToken) =>
        await spExecutor.QueryAsync(
            "sp_GetAllTowRecords",
            TowRecordController.MapToDetailDto,
            cancellationToken: cancellationToken);

    private async Task<IReadOnlyList<TowRecordDetailDto>> GetVisibleRecordsAsync(CancellationToken cancellationToken) =>
        (await GetAllRecordsAsync(cancellationToken)).Where(IsVisible).ToArray();

    private async Task<TowRecordDetailDto?> GetVisibleRecordAsync(
        string id,
        CancellationToken cancellationToken)
    {
        var parameters = new[]
        {
            new SqlParameter("@TowRecordId", SqlDbType.VarChar, 50) { Value = id },
            new SqlParameter("@ImpoundFacilityId", SqlDbType.VarChar, 50) { Value = DBNull.Value }
        };

        var record = await spExecutor.QuerySingleOrDefaultAsync(
            "sp_GetTowRecordById",
            TowRecordController.MapToDetailDto,
            parameters,
            cancellationToken);

        return record is not null && IsVisible(record) ? record : null;
    }

    private async Task<IReadOnlyList<StatusLogDto>> GetHistoryAsync(
        string id,
        CancellationToken cancellationToken)
    {
        return await spExecutor.QueryAsync(
            "sp_GetTowStatusHistory",
            reader => new StatusLogDto(
                reader.GetInt64(reader.GetOrdinal("StatusLogId")),
                reader.GetString(reader.GetOrdinal("TowRecordId")),
                reader.GetString(reader.GetOrdinal("StatusCode")),
                reader.GetString(reader.GetOrdinal("StatusName")),
                reader.GetString(reader.GetOrdinal("ChangedByBadge")),
                reader.IsDBNull(reader.GetOrdinal("Remarks")) ? string.Empty : reader.GetString(reader.GetOrdinal("Remarks")),
                reader.GetDateTime(reader.GetOrdinal("LoggedAt"))),
            [new SqlParameter("@TowRecordId", SqlDbType.VarChar, 50) { Value = id }],
            cancellationToken);
    }

    private bool IsVisible(TowRecordDetailDto record)
    {
        var session = HttpContext.Items[nameof(CitizenSession)] as CitizenSession;
        return session is not null && NormalizePlate(session.PlateNumber) == NormalizePlate(record.PlateNumber);
    }

    private async Task<LtoVehicleSummary?> GetVehicleSafelyAsync(
        string plate,
        CancellationToken cancellationToken)
    {
        try
        {
            return await ltoVehicleClient.GetByPlateAsync(plate, cancellationToken);
        }
        catch (HttpRequestException)
        {
            return null;
        }
        catch (TaskCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return null;
        }
    }

    private MobileMapLocation MapLocation(TowRecordDetailDto record) => new(
        record.ImpoundLatitude,
        record.ImpoundLongitude,
        record.ImpoundFacilityName,
        record.OperatingHoursName,
        record.ImpoundFacilityAddress,
        record.ImpoundContactNumber);

    private string AbsoluteMediaUrl(string value)
    {
        if (Uri.TryCreate(value, UriKind.Absolute, out var absolute))
        {
            return absolute.ToString();
        }

        return $"{Request.Scheme}://{Request.Host}/{value.TrimStart('/')}";
    }

    private (MobileNotification Item, DateTime OccurredAt)? CreateNotification(TowRecordDetailDto record)
    {
        var status = record.TowStatusCode.ToUpperInvariant();
        var (title, message, icon, color, destination) = status switch
        {
            "READY_FOR_RELEASE" => (
                "Ready for Release",
                $"Your vehicle is ready for release at {record.ImpoundFacilityName}. Please bring the required documents.",
                "▣", "#159B39", "readyForRelease"),
            "PAID" => (
                "Payment Received",
                $"Your payment of ₱{record.AmountPaid ?? record.TotalFineAmount:N0} has been received.",
                "✓", "#159B39", "none"),
            "AWAITING_PAYMENT" => (
                "Payment Due",
                $"Total amount due: ₱{record.TotalFineAmount:N0}. Pay now to prevent additional storage fees.",
                "—", "#F0BB00", "none"),
            "IMPOUNDED" => (
                "Vehicle Impounded",
                $"Your vehicle has arrived at {record.ImpoundFacilityName}. Storage fees now apply.",
                "!", "#F0BB00", "none"),
            "TOWED" or "IN_TRANSIT" => (
                "Vehicle Towed",
                $"Your vehicle {record.PlateNumber} was towed from {record.StreetAddress}.",
                "!", "#FF1725", "none"),
            _ => (string.Empty, string.Empty, string.Empty, string.Empty, string.Empty)
        };

        if (title.Length == 0)
        {
            return null;
        }

        var occurredAt = record.PaidAt ?? record.TowedAt;
        return (new MobileNotification(
            $"{record.TowRecordId}-{status}",
            title,
            message,
            TimeAgo(occurredAt),
            icon,
            color,
            false,
            record.TowRecordId,
            destination), occurredAt);
    }

    private string GetDisplayName()
    {
        return (HttpContext.Items[nameof(CitizenSession)] as CitizenSession)?.DisplayName ?? "Citizen";
    }

    private string GetClientId()
    {
        return (HttpContext.Items[nameof(CitizenSession)] as CitizenSession)?.CitizenAccountId.ToString("N") ?? "anonymous";
    }

    private static string DescribeVehicle(LtoVehicleSummary? vehicle, bool multiline = false)
    {
        if (vehicle is null)
        {
            return "Vehicle details unavailable";
        }

        var separator = multiline ? "\n" : " · ";
        var details = string.Join(" · ", new[] { vehicle.Color, vehicle.BodyType }
            .Where(value => !string.IsNullOrWhiteSpace(value)));
        return $"{vehicle.ModelYear} {vehicle.Make} {vehicle.SeriesModel}{separator}{details}".TrimEnd(' ', '·');
    }

    private static string DisplayStatus(TowRecordDetailDto record) =>
        record.IsPaid == true && !string.IsNullOrWhiteSpace(record.PaymentStatusName)
            ? record.PaymentStatusName
            : record.TowStatusName;

    private static string ReferenceNumber(TowRecordDetailDto record) =>
        string.IsNullOrWhiteSpace(record.ReceiptNumber) ? record.TowRecordId : record.ReceiptNumber;

    private static string NormalizePlate(string? plate) =>
        string.Concat((plate ?? string.Empty).Where(char.IsLetterOrDigit)).ToUpperInvariant();

    private static bool IsValidPlate(string plate) =>
        plate.Length is >= 5 and <= 8 &&
        plate.Any(char.IsLetter) &&
        plate.Any(char.IsDigit) &&
        PlatePattern().IsMatch(plate);

    private static string FormatActivityDate(DateTime value) =>
        value.Date == DateTime.Today ? "Today" : value.ToString("MMM d, yyyy", CultureInfo.InvariantCulture);

    private static int LifecycleIndex(string statusCode) => statusCode.ToUpperInvariant() switch
    {
        "TOWED" or "IN_TRANSIT" => 0,
        "IMPOUNDED" => 1,
        "AWAITING_PAYMENT" => 2,
        "PAID" => 3,
        "READY_FOR_RELEASE" => 4,
        "RELEASED" => 5,
        _ => 0
    };

    private static string StatusDescription(string statusCode) => statusCode switch
    {
        "TOWED" => "Vehicle has been towed.",
        "IMPOUNDED" => "Vehicle has been received at the impound facility.",
        "AWAITING_PAYMENT" => "Please settle the applicable fees to proceed.",
        "PAID" => "Payment confirmed.",
        "READY_FOR_RELEASE" => "Vehicle is ready to be released.",
        "RELEASED" => "Vehicle has been released to the owner.",
        _ => string.Empty
    };

    private static (string Days, string Hours) SplitOperatingHours(string code, string name) =>
        code.ToUpperInvariant() switch
        {
            "TWENTY_FOUR_SEVEN" => ("Monday - Sunday", "24 Hours"),
            "BUSINESS_HOURS" => ("Monday - Friday", "8:00 AM - 5:00 PM"),
            "EXTENDED" => ("Monday - Sunday", "6:00 AM - 10:00 PM"),
            _ => ("Please contact the facility", name)
        };

    private static FeeBreakdown CalculateFees(TowRecordDetailDto record)
    {
        var total = Math.Max(0, record.TotalFineAmount);
        var violation = Math.Min(total, Math.Max(0, record.StandardFineAmount));
        var remaining = total - violation;
        var billableDays = Math.Max(1, (DateTime.Today - record.TowedAt.Date).Days + 1);
        var storage = Math.Min(remaining, Math.Max(0, record.DailyStorageFee * billableDays));
        var towing = Math.Max(0, total - violation - storage);
        return new FeeBreakdown(towing, storage, violation);
    }

    private static double HaversineKilometres(double lat1, double lon1, double lat2, double lon2)
    {
        const double radius = 6371d;
        var dLat = DegreesToRadians(lat2 - lat1);
        var dLon = DegreesToRadians(lon2 - lon1);
        var a = Math.Pow(Math.Sin(dLat / 2), 2) +
                Math.Cos(DegreesToRadians(lat1)) * Math.Cos(DegreesToRadians(lat2)) *
                Math.Pow(Math.Sin(dLon / 2), 2);
        return radius * 2 * Math.Atan2(Math.Sqrt(a), Math.Sqrt(1 - a));
    }

    private static double DegreesToRadians(double value) => value * Math.PI / 180d;

    private static string TimeAgo(DateTime value)
    {
        var elapsed = DateTime.Now - value;
        if (elapsed.TotalMinutes < 1) return "Just now";
        if (elapsed.TotalHours < 1) return $"{Math.Max(1, (int)elapsed.TotalMinutes)}m ago";
        if (elapsed.TotalDays < 1) return $"{Math.Max(1, (int)elapsed.TotalHours)}h ago";
        return $"{Math.Max(1, (int)elapsed.TotalDays)}d ago";
    }

    [GeneratedRegex("^[A-Z0-9]+$")]
    private static partial Regex PlatePattern();

    private sealed record FeeBreakdown(decimal Towing, decimal Storage, decimal Violation);
}
