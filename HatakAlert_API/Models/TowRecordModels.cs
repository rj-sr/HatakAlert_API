namespace HatakAlert_API.Models;

public record CreateTowRecordRequest(
    string PlateNumber,
    int ViolationTypeId,
    string OfficerBadgeNumber,
    string ImpoundFacilityId,
    string StreetAddress,
    double Longitude,
    double Latitude,
    string PhotoEvidenceUrl,
    decimal TotalFineAmount,
    string? PhotoBase64 = null,
    string? PhotoExtension = null);

public record UpdateTowStatusRequest(
    int TowStatusId,
    string ChangedByBadge,
    string Remarks);

public record ProcessPaymentRequest(
    int PaymentGatewayId,
    int PaymentMethodId,
    decimal AmountPaid,
    string PayerAccountName);

public record ProcessPaymentResponse(
    string PaymentTransactionId,
    string ReceiptNumber,
    TowRecordDetailDto TowRecordDetails);

public class TowRecordDetailDto
{
    public string TowRecordId { get; set; } = string.Empty;
    public string PlateNumber { get; set; } = string.Empty;
    public string StreetAddress { get; set; } = string.Empty;
    public double TowLatitude { get; set; }
    public double TowLongitude { get; set; }
    public string PhotoEvidenceUrl { get; set; } = string.Empty;
    public decimal TotalFineAmount { get; set; }
    public DateTime TowedAt { get; set; }

    // Tow Status
    public int TowStatusId { get; set; }
    public string TowStatusCode { get; set; } = string.Empty;
    public string TowStatusName { get; set; } = string.Empty;

    // Violation Details
    public int ViolationTypeId { get; set; }
    public string ViolationCode { get; set; } = string.Empty;
    public string ViolationName { get; set; } = string.Empty;
    public decimal StandardFineAmount { get; set; }

    // Officer & Agency Details
    public string OfficerBadgeNumber { get; set; } = string.Empty;
    public string OfficerName { get; set; } = string.Empty;
    public int AgencyId { get; set; }
    public string AgencyCode { get; set; } = string.Empty;
    public string AgencyName { get; set; } = string.Empty;
    public int TowingOperatorId { get; set; }
    public string TowingOperatorName { get; set; } = string.Empty;
    public string OperatorContact { get; set; } = string.Empty;

    // Impound Facility Details
    public string ImpoundFacilityId { get; set; } = string.Empty;
    public string ImpoundFacilityName { get; set; } = string.Empty;
    public string ImpoundFacilityAddress { get; set; } = string.Empty;
    public string ImpoundContactNumber { get; set; } = string.Empty;
    public double ImpoundLatitude { get; set; }
    public double ImpoundLongitude { get; set; }
    public decimal DailyStorageFee { get; set; }
    public int OperatingHoursTypeId { get; set; }
    public string OperatingHoursCode { get; set; } = string.Empty;
    public string OperatingHoursName { get; set; } = string.Empty;

    // Payment Details (Optional / Settled)
    public string? PaymentTransactionId { get; set; }
    public string? ReceiptNumber { get; set; }
    public string? PaymentGatewayName { get; set; }
    public string? PaymentMethodName { get; set; }
    public decimal? AmountPaid { get; set; }
    public string? PayerAccountName { get; set; }
    public string? PaymentStatusCode { get; set; }
    public string? PaymentStatusName { get; set; }
    public bool? IsPaid { get; set; }
    public DateTime? PaidAt { get; set; }
}

public record LookupViolationDto(
    int ViolationTypeId,
    string Code,
    string Name,
    decimal StandardFineAmount);

public record LookupFacilityDto(
    string ImpoundFacilityId,
    string Name,
    string Address,
    string ContactNumber,
    double Latitude,
    double Longitude,
    decimal DailyStorageFee,
    string OperatingHoursName);
