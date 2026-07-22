using System.Collections.Concurrent;
using System.Security.Cryptography;
using HatakAlert_API.Models;

namespace HatakAlert_API.Services;

public sealed record CitizenSession(Guid CitizenAccountId, string Email, string DisplayName, string PlateNumber, DateTime ExpiresAtUtc);

public interface ICitizenSessionStore
{
    (string Token, CitizenSession Session) Create(CitizenAccount account);
    CitizenSession? Get(string token);
}

public sealed class CitizenSessionStore : ICitizenSessionStore
{
    private readonly ConcurrentDictionary<string, CitizenSession> _sessions = new();

    public (string Token, CitizenSession Session) Create(CitizenAccount account)
    {
        var token = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        var session = new CitizenSession(account.CitizenAccountId, account.Email, account.FullName, account.PlateNumber, DateTime.UtcNow.AddHours(8));
        _sessions[token] = session;
        return (token, session);
    }

    public CitizenSession? Get(string token)
    {
        if (!_sessions.TryGetValue(token, out var session)) return null;
        if (session.ExpiresAtUtc > DateTime.UtcNow) return session;
        _sessions.TryRemove(token, out _);
        return null;
    }
}
