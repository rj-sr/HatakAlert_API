using Microsoft.AspNetCore.Mvc;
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
        var stats = await _spExecutor.QuerySingleOrDefaultAsync(
            "sp_GetDashboardStats",
            reader => new DashboardStatsDto(
                ActiveTows: reader.GetInt32(reader.GetOrdinal("ActiveTows")),
                ImpoundedCount: reader.GetInt32(reader.GetOrdinal("ImpoundedCount")),
                ReadyForReleaseCount: reader.GetInt32(reader.GetOrdinal("ReadyForReleaseCount")),
                RevenueCollected: reader.GetDecimal(reader.GetOrdinal("RevenueCollected"))
            ),
            cancellationToken: cancellationToken);

        return Ok(stats ?? new DashboardStatsDto(0, 0, 0, 0));
    }
}
