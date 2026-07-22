using HatakAlert_API.Configuration;
using HatakAlert_API.Models;
using Microsoft.Data.SqlClient;

namespace HatakAlert_API.Services;

public interface ICitizenAccountRepository
{
    Task<CitizenAccount?> FindByEmailAsync(string email, CancellationToken cancellationToken);
    Task<CitizenAccount> CreateAsync(CitizenAccount account, CancellationToken cancellationToken);
}

public sealed class CitizenAccountRepository(IApplicationConfig config) : ICitizenAccountRepository
{
    public async Task<CitizenAccount?> FindByEmailAsync(string email, CancellationToken cancellationToken)
    {
        await using var connection = new SqlConnection(config.SqlConnectionString);
        await connection.OpenAsync(cancellationToken);
        await EnsureSchemaAsync(connection, cancellationToken);
        await using var command = new SqlCommand("""
            SELECT CitizenAccountId, Email, PasswordHash, FullName, PlateNumber,
                   NationalIdHash, EVerifyReference, IdentityVerifiedAtUtc, CreatedAtUtc
            FROM dbo.CITIZEN_ACCOUNT WHERE NormalizedEmail = @NormalizedEmail
            """, connection);
        command.Parameters.AddWithValue("@NormalizedEmail", email.Trim().ToUpperInvariant());
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        return await reader.ReadAsync(cancellationToken) ? Map(reader) : null;
    }

    public async Task<CitizenAccount> CreateAsync(CitizenAccount account, CancellationToken cancellationToken)
    {
        await using var connection = new SqlConnection(config.SqlConnectionString);
        await connection.OpenAsync(cancellationToken);
        await EnsureSchemaAsync(connection, cancellationToken);
        await using var command = new SqlCommand("""
            INSERT dbo.CITIZEN_ACCOUNT
                (CitizenAccountId, Email, NormalizedEmail, PasswordHash, FullName, PlateNumber,
                 NationalIdHash, EVerifyReference, IdentityVerifiedAtUtc, CreatedAtUtc)
            VALUES
                (@Id, @Email, @NormalizedEmail, @PasswordHash, @FullName, @PlateNumber,
                 @NationalIdHash, @Reference, @VerifiedAt, @CreatedAt)
            """, connection);
        command.Parameters.AddWithValue("@Id", account.CitizenAccountId);
        command.Parameters.AddWithValue("@Email", account.Email);
        command.Parameters.AddWithValue("@NormalizedEmail", account.Email.ToUpperInvariant());
        command.Parameters.AddWithValue("@PasswordHash", account.PasswordHash);
        command.Parameters.AddWithValue("@FullName", account.FullName);
        command.Parameters.AddWithValue("@PlateNumber", account.PlateNumber);
        command.Parameters.AddWithValue("@NationalIdHash", account.NationalIdHash);
        command.Parameters.AddWithValue("@Reference", (object?)account.EVerifyReference ?? DBNull.Value);
        command.Parameters.AddWithValue("@VerifiedAt", account.IdentityVerifiedAtUtc);
        command.Parameters.AddWithValue("@CreatedAt", account.CreatedAtUtc);
        await command.ExecuteNonQueryAsync(cancellationToken);
        return account;
    }

    private static CitizenAccount Map(SqlDataReader reader) => new(
        reader.GetGuid(0), reader.GetString(1), reader.GetString(2), reader.GetString(3),
        reader.GetString(4), reader.GetString(5),
        reader.IsDBNull(6) ? null : reader.GetString(6), reader.GetDateTime(7), reader.GetDateTime(8));

    private static async Task EnsureSchemaAsync(SqlConnection connection, CancellationToken cancellationToken)
    {
        await using var command = new SqlCommand("""
            IF OBJECT_ID('dbo.CITIZEN_ACCOUNT', 'U') IS NULL
            BEGIN
                CREATE TABLE dbo.CITIZEN_ACCOUNT
                (
                    CitizenAccountId UNIQUEIDENTIFIER NOT NULL PRIMARY KEY,
                    Email NVARCHAR(256) NOT NULL,
                    NormalizedEmail NVARCHAR(256) NOT NULL UNIQUE,
                    PasswordHash NVARCHAR(512) NOT NULL,
                    FullName NVARCHAR(200) NOT NULL,
                    PlateNumber VARCHAR(20) NOT NULL,
                    NationalIdHash CHAR(64) NOT NULL,
                    EVerifyReference NVARCHAR(100) NULL,
                    IdentityVerifiedAtUtc DATETIME2 NOT NULL,
                    CreatedAtUtc DATETIME2 NOT NULL
                );
                CREATE INDEX IX_CITIZEN_ACCOUNT_PlateNumber ON dbo.CITIZEN_ACCOUNT(PlateNumber);
            END
            """, connection);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }
}
