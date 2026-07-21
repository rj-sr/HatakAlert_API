using System;
using System.Data;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using HatakAlert_API.Data;
using HatakAlert_API.Models;

namespace HatakAlert_API.Controllers;

[ApiController]
[Route("api/dashboard")]
public sealed class DashboardController : ControllerBase
{
    private readonly ISqlStoredProcedureExecutor _spExecutor;

    public DashboardController(ISqlStoredProcedureExecutor spExecutor)
    {
        _spExecutor = spExecutor;
    }

    /// <summary>
    /// Fetch dynamic operations metrics for the Staff Portal Dashboard
    /// </summary>
    [HttpGet("stats")]
    public async Task<IActionResult> GetStats(CancellationToken cancellationToken)
    {
        var facilityId = await GetUserFacilityIdAsync(cancellationToken);
        
        var parameters = facilityId != null 
            ? new[] { new SqlParameter("@ImpoundFacilityId", facilityId) } 
            : null;

        var stats = await _spExecutor.QuerySingleOrDefaultAsync(
            "sp_GetDashboardStats",
            reader => new DashboardStatsDto(
                ActiveTows: reader.GetInt32(reader.GetOrdinal("ActiveTows")),
                ImpoundedCount: reader.GetInt32(reader.GetOrdinal("ImpoundedCount")),
                ReadyForReleaseCount: reader.GetInt32(reader.GetOrdinal("ReadyForReleaseCount")),
                RevenueCollected: reader.GetDecimal(reader.GetOrdinal("RevenueCollected"))
            ),
            parameters,
            cancellationToken: cancellationToken);

        return Ok(stats ?? new DashboardStatsDto(0, 0, 0, 0));
    }

    private async Task<string?> GetUserFacilityIdAsync(CancellationToken cancellationToken)
    {
        if (Request.Headers.TryGetValue("X-User-Id", out var userIdValues) && 
            !string.IsNullOrWhiteSpace(userIdValues.ToString()))
        {
            var userId = userIdValues.ToString();
            var user = await _spExecutor.QuerySingleOrDefaultAsync(
                "sp_GetUserById",
                reader => new {
                    ImpoundFacilityId = reader.IsDBNull(reader.GetOrdinal("ImpoundFacilityId")) ? null : reader.GetString(reader.GetOrdinal("ImpoundFacilityId"))
                },
                new[] { new SqlParameter("@UserAccountId", userId) },
                cancellationToken);

            return user?.ImpoundFacilityId;
        }

        if (Request.Headers.TryGetValue("X-Username", out var usernameValues) && 
            !string.IsNullOrWhiteSpace(usernameValues.ToString()))
        {
            var username = usernameValues.ToString();
            var user = await _spExecutor.QuerySingleOrDefaultAsync(
                "sp_GetUserByUsername",
                reader => new {
                    ImpoundFacilityId = reader.IsDBNull(reader.GetOrdinal("ImpoundFacilityId")) ? null : reader.GetString(reader.GetOrdinal("ImpoundFacilityId"))
                },
                new[] { new SqlParameter("@Username", username) },
                cancellationToken);

            return user?.ImpoundFacilityId;
        }

        return null;
    }
}
