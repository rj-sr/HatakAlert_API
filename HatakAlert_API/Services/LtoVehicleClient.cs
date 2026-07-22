using System.Net;
using System.Net.Http.Json;
using HatakAlert_API.Models;

namespace HatakAlert_API.Services;

public sealed class LtoVehicleClient(HttpClient httpClient) : ILtoVehicleClient
{
    public async Task<LtoVehicleSummary?> GetByPlateAsync(
        string plateNumber,
        CancellationToken cancellationToken = default)
    {
        using var response = await httpClient.GetAsync(
            $"api/lto-vehicle-records/by-plate/{Uri.EscapeDataString(plateNumber)}",
            cancellationToken);

        if (response.StatusCode == HttpStatusCode.NotFound)
        {
            return null;
        }

        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<LtoVehicleSummary>(
            cancellationToken: cancellationToken);
    }
}
