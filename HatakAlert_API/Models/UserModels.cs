using System;

namespace HatakAlert_API.Models;

public record CreateUserRequest(
    string Username,
    string Password,
    int UserRoleId,
    string? OfficerBadgeNumber = null,
    string? ImpoundFacilityId = null
);

public record ResetPasswordRequest(
    string Username,
    string NewPassword
);

public record VerifyLoginRequest(
    string Username,
    string Password
);

public record UserDto(
    string UserAccountId,
    string Username,
    int UserRoleId,
    string? OfficerBadgeNumber,
    string? ImpoundFacilityId,
    DateTime CreatedAt
);
