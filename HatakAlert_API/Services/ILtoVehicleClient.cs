using HatakAlert_API.Models;

namespace HatakAlert_API.Services;

public interface ILtoVehicleClient
{
    Task<LtoVehicleSummary?> GetByPlateAsync(
        string plateNumber,
        CancellationToken cancellationToken = default);
}
