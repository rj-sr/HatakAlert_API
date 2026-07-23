using System.Net.Mail;
using System.Security.Cryptography;
using System.Text;
using HatakAlert_API.Configuration;
using HatakAlert_API.Models;
using Microsoft.AspNetCore.Identity;

namespace HatakAlert_API.Services;

public interface ICitizenAuthService
{
    Task<CitizenAuthResponse> RegisterAsync(CitizenRegisterRequest request, CancellationToken cancellationToken);
    Task<CitizenAuthResponse?> LoginAsync(CitizenLoginRequest request, CancellationToken cancellationToken);
}

public sealed class CitizenAuthService(
    IEVerifyClient eVerify,
    ILtoVehicleClient lto,
    ICitizenAccountRepository accounts,
    ICitizenSessionStore sessions,
    IPasswordHasher<CitizenAccount> passwordHasher,
    IApplicationConfig config) : ICitizenAuthService
{
    public async Task<CitizenAuthResponse> RegisterAsync(CitizenRegisterRequest request, CancellationToken cancellationToken)
    {
        var email = NormalizeEmail(request.Email);
        if (!request.ConsentGranted) throw new CitizenRegistrationException("Consent is required for identity verification.");
        if (request.Password?.Length < 10) throw new CitizenRegistrationException("Password must contain at least 10 characters.");
        if (await accounts.FindByEmailAsync(email, cancellationToken) is not null)
            throw new CitizenRegistrationException("An account already exists for this email.");

        var plate = NormalizePlate(request.PlateNumber);
        var vehicle = await lto.GetByPlateAsync(plate, cancellationToken)
            ?? throw new CitizenRegistrationException("No registered MockLTO vehicle was found for that plate number.");
        var identity = await eVerify.CheckQrAsync(request.NationalIdQrValue, cancellationToken);

        if (string.IsNullOrWhiteSpace(vehicle.RegisteredOwnerNationalId))
            throw new CitizenRegistrationException("The MockLTO owner record does not include a National ID for verification.");
        if (NormalizeIdentifier(vehicle.RegisteredOwnerNationalId) != NormalizeIdentifier(identity.Pcn))
            throw new CitizenRegistrationException("The verified National ID does not match the MockLTO owner record.");

        var now = DateTime.UtcNow;
        var account = new CitizenAccount(Guid.NewGuid(), email, string.Empty, vehicle.RegisteredOwnerFullName, plate,
            HashIdentifier(identity.Pcn, config.IdentityHashKey), identity.Reference, now, now);
        account = account with { PasswordHash = passwordHasher.HashPassword(account, request.Password!) };
        await accounts.CreateAsync(account, cancellationToken);
        return CreateResponse(account);
    }

    public async Task<CitizenAuthResponse?> LoginAsync(CitizenLoginRequest request, CancellationToken cancellationToken)
    {
        var account = await accounts.FindByEmailAsync(NormalizeEmail(request.Email), cancellationToken);
        if (account is null) return null;
        var result = passwordHasher.VerifyHashedPassword(account, account.PasswordHash, request.Password);
        return result == PasswordVerificationResult.Failed ? null : CreateResponse(account);
    }

    private CitizenAuthResponse CreateResponse(CitizenAccount account)
    {
        var (token, session) = sessions.Create(account);
        return new CitizenAuthResponse(token, session.ExpiresAtUtc, account.FullName, account.PlateNumber, true);
    }

    private static string NormalizeEmail(string value)
    {
        try { return new MailAddress(value.Trim()).Address.ToLowerInvariant(); }
        catch { throw new CitizenRegistrationException("Enter a valid email address."); }
    }

    private static string NormalizePlate(string value) => new(value.Where(char.IsLetterOrDigit).Select(char.ToUpperInvariant).ToArray());
    private static string NormalizeIdentifier(string value) => new(value.Where(char.IsLetterOrDigit).Select(char.ToUpperInvariant).ToArray());

    private static string HashIdentifier(string value, string key)
    {
        using var hmac = new HMACSHA256(Encoding.UTF8.GetBytes(key));
        return Convert.ToHexString(hmac.ComputeHash(Encoding.UTF8.GetBytes(NormalizeIdentifier(value))));
    }
}

public sealed class CitizenRegistrationException(string message) : Exception(message);
