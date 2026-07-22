using HatakAlert_API.Models;
using HatakAlert_API.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;

namespace HatakAlert_API.Controllers;

[ApiController]
[Route("api/citizen-auth")]
public sealed class CitizenAuthController(ICitizenAuthService auth) : ControllerBase
{
    [HttpPost("register")]
    public async Task<ActionResult<CitizenAuthResponse>> Register(CitizenRegisterRequest request, CancellationToken cancellationToken)
    {
        try { return Ok(await auth.RegisterAsync(request, cancellationToken)); }
        catch (CitizenRegistrationException ex) { return BadRequest(new { message = ex.Message }); }
        catch (EVerifyException ex) { return UnprocessableEntity(new { message = ex.Message }); }
        catch (SqlException ex) when (ex.Number is 2601 or 2627) { return Conflict(new { message = "An account already exists for this email." }); }
    }

    [HttpPost("login")]
    public async Task<ActionResult<CitizenAuthResponse>> Login(CitizenLoginRequest request, CancellationToken cancellationToken)
    {
        var result = await auth.LoginAsync(request, cancellationToken);
        return result is null ? Unauthorized(new { message = "Invalid email or password." }) : Ok(result);
    }
}
