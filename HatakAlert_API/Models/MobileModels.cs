namespace HatakAlert_API.Models;

public sealed record MobileVerificationResponse(string State);

public sealed record MobileHomeResponse(
    string UserName,
    MobileRecentActivity? RecentActivity);

public sealed record MobileRecentActivity(
    string PlateNumber,
    string VehicleDescription,
    string Status,
    string Location,
    string ActivityDate,
    string TowRecordId);

public sealed record MobilePlateSearchResponse(
    string Status,
    string PlateNumber,
    string? TowRecordId = null,
    string? VehicleDescription = null,
    string? TowDate = null,
    string? PaymentStatus = null);

public sealed record MobileTowSummary(
    string Id,
    string PlateNumber,
    string VehicleDescription,
    string PaymentStatus,
    decimal AmountDue,
    string Violation,
    string TowedOn,
    string TowLocation,
    string ImpoundFacility,
    string ReferenceNumber,
    IReadOnlyList<MobileChecklistItem> RecoveryChecklist,
    MobileMapLocation MapLocation);

public sealed record MobileChecklistItem(string Question, string Answer, bool IsComplete);

public sealed record MobileMapLocation(
    double Latitude,
    double Longitude,
    string Name,
    string Hours,
    string Address,
    string PhoneNumber);

public sealed record MobileTowDetails(
    string TowRecordId,
    string ReferenceNumber,
    string PlateNumber,
    string VehicleDescription,
    string PaymentStatus,
    string TowedOn,
    string Violation,
    string ViolationCode,
    string TowingOfficer,
    string TowingLocation,
    string ImpoundFacility,
    decimal TowFee,
    decimal Penalty,
    IReadOnlyList<MobileProgressStep> Progress);

public sealed record MobileProgressStep(string Label, bool IsComplete, bool IsCurrent);

public sealed record MobileTowRoute(
    double OriginLatitude,
    double OriginLongitude,
    string OriginName,
    string OriginAddress,
    string EstimatedTime,
    string Distance,
    MobileMapLocation Destination);

public sealed record MobilePhotoEvidence(
    string TowRecordId,
    string ReferenceNumber,
    string PlateNumber,
    string VehicleDescription,
    string PaymentStatus,
    string TowedOn,
    string CapturedOn,
    string CapturedBy,
    string TowingLocation,
    string Violation,
    IReadOnlyList<string> PhotoUrls);

public sealed record MobileReleaseDetails(
    string TowRecordId,
    string ReferenceNumber,
    string FacilityName,
    string FacilityAddress,
    string OperatingDays,
    string OperatingHours,
    MobileMapLocation MapLocation,
    IReadOnlyList<MobileReleaseRequirement> Requirements);

public sealed record MobileReleaseRequirement(string Title, string Description);

public sealed record MobileTrackedVehicle(
    string TowRecordId,
    string PlateNumber,
    string VehicleDescription,
    string Status,
    string ImpoundFacility,
    string TowedOn,
    string ReferenceNumber);

public sealed record MobileVehicleStatus(
    string TowRecordId,
    string ReferenceNumber,
    string PlateNumber,
    string VehicleDescription,
    string Status,
    string TowedOn,
    IReadOnlyList<MobileVehicleStatusStep> Steps);

public sealed record MobileVehicleStatusStep(
    string Title,
    string Description,
    string Timestamp,
    bool IsComplete,
    bool IsCurrent,
    bool HasConnector);

public sealed record MobilePaymentDetails(
    string TowRecordId,
    string PlateNumber,
    decimal TotalAmount,
    IReadOnlyList<MobilePaymentFee> Fees,
    IReadOnlyList<MobilePaymentMethod> PaymentMethods);

public sealed record MobilePaymentFee(string Label, decimal Amount, bool IsTotal = false);

public sealed record MobilePaymentMethod(string Id, string Name);

public sealed record MobileNotification(
    string Id,
    string Title,
    string Message,
    string TimeAgo,
    string IconText,
    string AccentColor,
    bool IsRead,
    string? TowRecordId,
    string Destination);

public sealed record LtoVehicleSummary(
    string PlateNumber,
    string Make,
    string SeriesModel,
    string BodyType,
    string? Color,
    short ModelYear,
    string RegisteredOwnerFullName,
    string? RegisteredOwnerNationalId);
