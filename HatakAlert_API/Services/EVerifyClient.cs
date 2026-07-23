using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using HatakAlert_API.Configuration;
using HatakAlert_API.Models;

namespace HatakAlert_API.Services;

public sealed class EVerifyClient(HttpClient httpClient, IApplicationConfig config) : IEVerifyClient
{
    private readonly SemaphoreSlim _tokenLock = new(1, 1);
    private string? _accessToken;
    private DateTime _accessTokenExpiresAtUtc;

    public async Task<VerifiedNationalIdentity> CheckQrAsync(
        string rawQrValue,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(rawQrValue))
            throw new EVerifyException("A National ID QR value is required.");

        var token = await GetAccessTokenAsync(cancellationToken);
        using var request = new HttpRequestMessage(HttpMethod.Post, "api/query/qr/check")
        {
            Content = JsonContent.Create(new { value = rawQrValue.Trim() })
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);

        using var response = await httpClient.SendAsync(request, cancellationToken);
        using var document = await ReadDocumentAsync(response, cancellationToken);
        if (!response.IsSuccessStatusCode)
            throw new EVerifyException(ReadMessage(document.RootElement) ?? "National ID QR verification failed.");

        var root = document.RootElement;
        var firstName = FindString(root, "first_name", "firstName");
        var middleName = FindString(root, "middle_name", "middleName");
        var lastName = FindString(root, "last_name", "lastName");
        var suffix = FindString(root, "suffix");
        var fullName = FindString(root, "full_name", "fullName", "name")
            ?? string.Join(' ', new[] { firstName, middleName, lastName, suffix }
                .Where(value => !string.IsNullOrWhiteSpace(value)));
        var pcn = FindString(root, "pcn", "philsys_card_number", "philsysCardNumber");
        if (string.IsNullOrWhiteSpace(pcn))
            throw new EVerifyException("The verified QR response did not include a PCN.");

        return new VerifiedNationalIdentity(
            string.IsNullOrWhiteSpace(fullName) ? null : fullName.Trim(),
            firstName,
            middleName,
            lastName,
            suffix,
            pcn.Trim(),
            FindString(root, "reference", "reference_number", "referenceNumber"));
    }

    private async Task<string> GetAccessTokenAsync(CancellationToken cancellationToken)
    {
        if (_accessToken is not null && _accessTokenExpiresAtUtc > DateTime.UtcNow.AddMinutes(1))
            return _accessToken;

        await _tokenLock.WaitAsync(cancellationToken);
        try
        {
            if (_accessToken is not null && _accessTokenExpiresAtUtc > DateTime.UtcNow.AddMinutes(1))
                return _accessToken;

            using var response = await httpClient.PostAsJsonAsync(
                "api/auth",
                new { client_id = config.EVerifyClientId, client_secret = config.EVerifyClientSecret },
                cancellationToken);
            using var document = await ReadDocumentAsync(response, cancellationToken);
            if (!response.IsSuccessStatusCode)
                throw new EVerifyException("Unable to authenticate with eVerify.");

            _accessToken = FindString(document.RootElement, "access_token", "accessToken")
                ?? throw new EVerifyException("eVerify returned no access token.");

            var expiresAt = FindString(document.RootElement, "expires_at", "expiresAt");
            _accessTokenExpiresAtUtc = long.TryParse(expiresAt, out var unixSeconds)
                ? DateTimeOffset.FromUnixTimeSeconds(unixSeconds).UtcDateTime
                : DateTime.UtcNow.AddMinutes(25);
            return _accessToken;
        }
        finally
        {
            _tokenLock.Release();
        }
    }

    private static async Task<JsonDocument> ReadDocumentAsync(
        HttpResponseMessage response,
        CancellationToken cancellationToken)
    {
        var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
        return await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken);
    }

    private static string? ReadMessage(JsonElement root) =>
        FindString(root, "message", "error", "detail");

    private static string? FindString(JsonElement element, params string[] names)
    {
        if (element.ValueKind == JsonValueKind.Object)
        {
            foreach (var property in element.EnumerateObject())
            {
                if (names.Any(name => property.Name.Equals(name, StringComparison.OrdinalIgnoreCase)) &&
                    property.Value.ValueKind is JsonValueKind.String or JsonValueKind.Number)
                    return property.Value.ToString();

                var nested = FindString(property.Value, names);
                if (!string.IsNullOrWhiteSpace(nested)) return nested;
            }
        }
        else if (element.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in element.EnumerateArray())
            {
                var nested = FindString(item, names);
                if (!string.IsNullOrWhiteSpace(nested)) return nested;
            }
        }

        return null;
    }
}

public sealed class EVerifyException(string message) : Exception(message);
