using System.ComponentModel;
using System.Text.Json;
using Microsoft.Agents.AI;
using Microsoft.Extensions.AI;
using HatakAlert_API.Data;

namespace HatakAlert_API.Agents.SubAgents;

public sealed class LookupSubAgent : IHatAlertSubAgent
{
    public ChatClientAgent Agent { get; }
    private readonly ISqlStoredProcedureExecutor _spExecutor;

    public LookupSubAgent(IChatClient chatClient, ISqlStoredProcedureExecutor spExecutor)
    {
        _spExecutor = spExecutor;

        Agent = new ChatClientAgent(
            chatClient,
            name: "lookup_agent",
            instructions: """
            You are a Lookup and Information Agent for HatakAlert.
            You answer inquiries about the standard list of towing violations, fine amounts, active impound yards, and their locations/operating hours.

            Rules:
            1. Never fabricate violation codes or impound yards.
            2. Pull information directly from your tools.
            3. Present list of impound facilities or violations in standard markdown tables for clarity.
            """,
            tools:
            [
                AIFunctionFactory.Create(
                    method: typeof(LookupSubAgent).GetMethod(nameof(GetTowingViolations), System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!,
                    target: this,
                    options: new AIFunctionFactoryOptions
                    {
                        Name = "GetTowingViolations",
                        Description = "Queries the standard database list of towing violations, codes, and their fine amounts."
                    }
                ),
                AIFunctionFactory.Create(
                    method: typeof(LookupSubAgent).GetMethod(nameof(GetImpoundFacilities), System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!,
                    target: this,
                    options: new AIFunctionFactoryOptions
                    {
                        Name = "GetImpoundFacilities",
                        Description = "Queries the standard database list of active impound facilities, addresses, storage fees, and operating hours."
                    }
                )
            ]);
    }

    private async Task<string> GetTowingViolations()
    {
        try
        {
            var records = await _spExecutor.QueryAsync(
                "sp_GetAllViolationTypes",
                reader => new
                {
                    ViolationTypeId = reader.GetInt32(reader.GetOrdinal("ViolationTypeId")),
                    Code = reader.GetString(reader.GetOrdinal("Code")),
                    Name = reader.GetString(reader.GetOrdinal("Name")),
                    StandardFineAmount = reader.GetDecimal(reader.GetOrdinal("StandardFineAmount"))
                });

            return JsonSerializer.Serialize(records);
        }
        catch (Exception ex)
        {
            return $"Error performing database lookup: {ex.Message}";
        }
    }

    private async Task<string> GetImpoundFacilities()
    {
        try
        {
            var records = await _spExecutor.QueryAsync(
                "sp_GetAllImpoundFacilities",
                reader => new
                {
                    ImpoundFacilityId = reader.GetString(reader.GetOrdinal("ImpoundFacilityId")),
                    Name = reader.GetString(reader.GetOrdinal("Name")),
                    Address = reader.GetString(reader.GetOrdinal("Address")),
                    ContactNumber = reader.GetString(reader.GetOrdinal("ContactNumber")),
                    Latitude = reader.GetDouble(reader.GetOrdinal("Latitude")),
                    Longitude = reader.GetDouble(reader.GetOrdinal("Longitude")),
                    DailyStorageFee = reader.GetDecimal(reader.GetOrdinal("DailyStorageFee")),
                    OperatingHoursName = reader.GetString(reader.GetOrdinal("OperatingHoursName"))
                });

            return JsonSerializer.Serialize(records);
        }
        catch (Exception ex)
        {
            return $"Error performing database lookup: {ex.Message}";
        }
    }
}
