namespace HatakAlert_API.Models;

public record DashboardStatsDto(
    int ActiveTows,
    int ImpoundedCount,
    int ReadyForReleaseCount,
    decimal RevenueCollected);

public record LoginRequest(
    string Username,
    string Password);

public record LoginResponseDto(
    string UserAccountId,
    string Username,
    int UserRoleId,
    string RoleCode,
    string RoleName,
    string? OfficerBadgeNumber,
    string? ImpoundFacilityId,
    DateTime CreatedAt);

public record StatusLogDto(
    long StatusLogId,
    string TowRecordId,
    string StatusCode,
    string StatusName,
    string ChangedByBadge,
    string Remarks,
    DateTime LoggedAt);
