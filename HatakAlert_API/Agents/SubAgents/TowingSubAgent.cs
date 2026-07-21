using System.ComponentModel;
using System.Text.Json;
using Microsoft.Agents.AI;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.AI;
using HatakAlert_API.Data;

namespace HatakAlert_API.Agents.SubAgents;

public sealed class TowingSubAgent : IHatAlertSubAgent
{
    public ChatClientAgent Agent { get; }
    private readonly ISqlStoredProcedureExecutor _spExecutor;

    public TowingSubAgent(IChatClient chatClient, ISqlStoredProcedureExecutor spExecutor)
    {
        _spExecutor = spExecutor;

        Agent = new ChatClientAgent(
            chatClient,
            name: "towing_agent",
            instructions: """
            You are a Towing and Vehicle Recovery Specialist for HatakAlert.
            You answer inquiries about whether a vehicle has been towed, the current lifecycle status of the tow, and the history log.

            Rules:
            1. Always request the plate number if the user hasn't provided one.
            2. Normalize plate numbers by removing spaces and hyphens before lookup.
            3. Never invent or fabricate records, locations, violations, or status events.
            4. If the database returns no records, state clearly: "Walang towing record na nahanap para sa plate na ito."
            5. Present outputs neatly using standard markdown tables when presenting vehicle profile info or history timelines.
            """,
            tools:
            [
                AIFunctionFactory.Create(
                    method: typeof(TowingSubAgent).GetMethod(nameof(LookupVehicleByPlate), System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!,
                    target: this,
                    options: new AIFunctionFactoryOptions
                    {
                        Name = "LookupVehicleByPlate",
                        Description = "Queries the towing registry database by plate number to find if the vehicle was towed, where it is located, standard fine, and current status."
                    }
                ),
                AIFunctionFactory.Create(
                    method: typeof(TowingSubAgent).GetMethod(nameof(GetVehicleStatusHistory), System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!,
                    target: this,
                    options: new AIFunctionFactoryOptions
                    {
                        Name = "GetVehicleStatusHistory",
                        Description = "Queries the history of status transitions (e.g. TOWED -> IMPOUNDED -> PAID -> RELEASED) for a vehicle given its TowRecordId."
                    }
                )
            ]);
    }

    private async Task<string> LookupVehicleByPlate(
        [Description("The vehicle plate number to lookup (e.g., 'ABC 1234' or 'ABC1234')")]
        string plateNumber)
    {
        if (string.IsNullOrWhiteSpace(plateNumber))
        {
            return "Plate number is required for lookup.";
        }

        var parameters = new[]
        {
            new SqlParameter("@PlateNumber", plateNumber)
        };

        try
        {
            var records = await _spExecutor.QueryAsync(
                "sp_SearchTowRecordByPlate",
                reader => new
                {
                    TowRecordId = reader.GetString(reader.GetOrdinal("TowRecordId")),
                    PlateNumber = reader.GetString(reader.GetOrdinal("PlateNumber")),
                    StreetAddress = reader.GetString(reader.GetOrdinal("StreetAddress")),
                    TowLatitude = reader.GetDouble(reader.GetOrdinal("TowLatitude")),
                    TowLongitude = reader.GetDouble(reader.GetOrdinal("TowLongitude")),
                    PhotoEvidenceUrl = reader.GetString(reader.GetOrdinal("PhotoEvidenceUrl")),
                    TotalFineAmount = reader.GetDecimal(reader.GetOrdinal("TotalFineAmount")),
                    TowedAt = reader.GetDateTime(reader.GetOrdinal("TowedAt")),
                    TowStatusCode = reader.GetString(reader.GetOrdinal("TowStatusCode")),
                    TowStatusName = reader.GetString(reader.GetOrdinal("TowStatusName")),
                    ViolationName = reader.GetString(reader.GetOrdinal("ViolationName")),
                    ImpoundFacilityName = reader.GetString(reader.GetOrdinal("ImpoundFacilityName")),
                    ImpoundFacilityAddress = reader.GetString(reader.GetOrdinal("ImpoundFacilityAddress")),
                    DailyStorageFee = reader.GetDecimal(reader.GetOrdinal("DailyStorageFee")),
                    OperatingHoursName = reader.GetString(reader.GetOrdinal("OperatingHoursName")),
                    IsPaid = reader.IsDBNull(reader.GetOrdinal("IsPaid")) ? (bool?)null : reader.GetBoolean(reader.GetOrdinal("IsPaid")),
                    PaidAt = reader.IsDBNull(reader.GetOrdinal("PaidAt")) ? (DateTime?)null : reader.GetDateTime(reader.GetOrdinal("PaidAt"))
                },
                parameters);

            if (records.Count == 0)
            {
                return $"No towing record found for plate number '{plateNumber}'.";
            }

            return JsonSerializer.Serialize(records);
        }
        catch (Exception ex)
        {
            return $"Error performing database lookup: {ex.Message}";
        }
    }

    private async Task<string> GetVehicleStatusHistory(
        [Description("The TowRecordId of the vehicle (e.g. 'TR-12345')")]
        string towRecordId)
    {
        if (string.IsNullOrWhiteSpace(towRecordId))
        {
            return "TowRecordId is required.";
        }

        var parameters = new[]
        {
            new SqlParameter("@TowRecordId", towRecordId)
        };

        try
        {
            var logs = await _spExecutor.QueryAsync(
                "sp_GetTowStatusHistory",
                reader => new
                {
                    StatusLogId = reader.GetInt64(reader.GetOrdinal("StatusLogId")),
                    TowRecordId = reader.GetString(reader.GetOrdinal("TowRecordId")),
                    StatusCode = reader.GetString(reader.GetOrdinal("StatusCode")),
                    StatusName = reader.GetString(reader.GetOrdinal("StatusName")),
                    ChangedByBadge = reader.GetString(reader.GetOrdinal("ChangedByBadge")),
                    Remarks = reader.IsDBNull(reader.GetOrdinal("Remarks")) ? string.Empty : reader.GetString(reader.GetOrdinal("Remarks")),
                    LoggedAt = reader.GetDateTime(reader.GetOrdinal("LoggedAt"))
                },
                parameters);

            if (logs.Count == 0)
            {
                return "No status log history found.";
            }

            return JsonSerializer.Serialize(logs);
        }
        catch (Exception ex)
        {
            return $"Error performing status history lookup: {ex.Message}";
        }
    }
}
