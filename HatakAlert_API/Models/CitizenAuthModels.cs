namespace HatakAlert_API.Models;

public sealed record CitizenRegisterRequest(
    string Email,
    string Password,
    string PlateNumber,
    string NationalIdQrValue,
    bool ConsentGranted);

public sealed record CitizenLoginRequest(string Email, string Password);

public sealed record CitizenAuthResponse(
    string SessionToken,
    DateTime ExpiresAtUtc,
    string DisplayName,
    string PlateNumber,
    bool IdentityVerified);

public sealed record CitizenAccount(
    Guid CitizenAccountId,
    string Email,
    string PasswordHash,
    string FullName,
    string PlateNumber,
    string NationalIdHash,
    string? EVerifyReference,
    DateTime IdentityVerifiedAtUtc,
    DateTime CreatedAtUtc);

public sealed record VerifiedNationalIdentity(
    string FullName,
    string? FirstName,
    string? MiddleName,
    string? LastName,
    string? Suffix,
    string? Pcn,
    string? Reference);
