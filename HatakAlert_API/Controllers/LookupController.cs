using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using HatakAlert_API.Data;
using HatakAlert_API.Models;

namespace HatakAlert_API.Controllers;

[ApiController]
[Route("api/lookup")]
public sealed class LookupController : ControllerBase
{
    private readonly ISqlStoredProcedureExecutor _spExecutor;

    public LookupController(ISqlStoredProcedureExecutor spExecutor)
    {
        _spExecutor = spExecutor;
    }

    /// <summary>
    /// Fetch all violation types and their standard fines (sp_GetAllViolationTypes)
    /// </summary>
    [HttpGet("violations")]
    public async Task<IActionResult> GetViolations(CancellationToken cancellationToken)
    {
        var records = await _spExecutor.QueryAsync(
            "sp_GetAllViolationTypes",
            reader => new LookupViolationDto(
                ViolationTypeId: reader.GetInt32(reader.GetOrdinal("ViolationTypeId")),
                Code: reader.GetString(reader.GetOrdinal("Code")),
                Name: reader.GetString(reader.GetOrdinal("Name")),
                StandardFineAmount: reader.GetDecimal(reader.GetOrdinal("StandardFineAmount"))
            ),
            cancellationToken: cancellationToken);

        return Ok(records);
    }

    /// <summary>
    /// Fetch all active impound yards and storage fees (sp_GetAllImpoundFacilities)
    /// </summary>
    [HttpGet("facilities")]
    public async Task<IActionResult> GetFacilities(CancellationToken cancellationToken)
    {
        var records = await _spExecutor.QueryAsync(
            "sp_GetAllImpoundFacilities",
            reader => new LookupFacilityDto(
                ImpoundFacilityId: reader.GetString(reader.GetOrdinal("ImpoundFacilityId")),
                Name: reader.GetString(reader.GetOrdinal("Name")),
                Address: reader.GetString(reader.GetOrdinal("Address")),
                ContactNumber: reader.GetString(reader.GetOrdinal("ContactNumber")),
                Latitude: reader.GetDouble(reader.GetOrdinal("Latitude")),
                Longitude: reader.GetDouble(reader.GetOrdinal("Longitude")),
                DailyStorageFee: reader.GetDecimal(reader.GetOrdinal("DailyStorageFee")),
                OperatingHoursName: reader.GetString(reader.GetOrdinal("OperatingHoursName"))
            ),
            cancellationToken: cancellationToken);

        return Ok(records);
    }
}
