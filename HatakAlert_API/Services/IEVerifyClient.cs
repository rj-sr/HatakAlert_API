using HatakAlert_API.Models;

namespace HatakAlert_API.Services;

public interface IEVerifyClient
{
    Task<VerifiedNationalIdentity> CheckQrAsync(
        string rawQrValue,
        CancellationToken cancellationToken = default);
}
