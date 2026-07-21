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
[Route("api/account")]
public sealed class UserController : ControllerBase
{
    private readonly ISqlStoredProcedureExecutor _spExecutor;

    public UserController(ISqlStoredProcedureExecutor spExecutor)
    {
        _spExecutor = spExecutor;
    }

    /// <summary>
    /// Create a new user account with hashed password (sp_CreateUserAccount)
    /// </summary>
    [HttpPost("create")]
    public async Task<IActionResult> CreateUser([FromBody] CreateUserRequest request, CancellationToken cancellationToken)
    {
        if (request is null)
        {
            return BadRequest(new { message = "Invalid request payload." });
        }

        if (string.IsNullOrWhiteSpace(request.Username) || string.IsNullOrWhiteSpace(request.Password))
        {
            return BadRequest(new { message = "Username and Password are required." });
        }

        var parameters = new[]
        {
            new SqlParameter("@Username", request.Username),
            new SqlParameter("@Password", request.Password),
            new SqlParameter("@UserRoleId", request.UserRoleId),
            new SqlParameter("@OfficerBadgeNumber", (object?)request.OfficerBadgeNumber ?? DBNull.Value),
            new SqlParameter("@ImpoundFacilityId", (object?)request.ImpoundFacilityId ?? DBNull.Value)
        };

        try
        {
            var user = await _spExecutor.QuerySingleOrDefaultAsync(
                "sp_CreateUserAccount",
                MapToUserDto,
                parameters,
                cancellationToken
            );

            if (user is null)
            {
                return StatusCode(500, new { message = "Failed to create user account." });
            }

            return CreatedAtAction(nameof(GetUserByUsername), new { username = user.Username }, user);
        }
        catch (SqlException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    /// <summary>
    /// Verify login credentials (sp_VerifyUserLogin)
    /// </summary>
    [HttpPost("login")]
    public async Task<IActionResult> Login([FromBody] VerifyLoginRequest request, CancellationToken cancellationToken)
    {
        if (request is null)
        {
            return BadRequest(new { message = "Invalid request payload." });
        }

        if (string.IsNullOrWhiteSpace(request.Username) || string.IsNullOrWhiteSpace(request.Password))
        {
            return BadRequest(new { message = "Username and Password are required." });
        }

        var parameters = new[]
        {
            new SqlParameter("@Username", request.Username),
            new SqlParameter("@Password", request.Password)
        };

        var user = await _spExecutor.QuerySingleOrDefaultAsync(
            "sp_VerifyUserLogin",
            MapToUserDto,
            parameters,
            cancellationToken
        );

        if (user is null)
        {
            return Unauthorized(new { message = "Invalid username or password." });
        }

        return Ok(user);
    }

    /// <summary>
    /// Reset user password / password recovery (sp_ResetUserPassword)
    /// </summary>
    [HttpPost("reset-password")]
    public async Task<IActionResult> ResetPassword([FromBody] ResetPasswordRequest request, CancellationToken cancellationToken)
    {
        if (request is null)
        {
            return BadRequest(new { message = "Invalid request payload." });
        }

        if (string.IsNullOrWhiteSpace(request.Username) || string.IsNullOrWhiteSpace(request.NewPassword))
        {
            return BadRequest(new { message = "Username and New Password are required." });
        }

        var parameters = new[]
        {
            new SqlParameter("@Username", request.Username),
            new SqlParameter("@NewPassword", request.NewPassword)
        };

        try
        {
            var user = await _spExecutor.QuerySingleOrDefaultAsync(
                "sp_ResetUserPassword",
                MapToUserDto,
                parameters,
                cancellationToken
            );

            if (user is null)
            {
                return NotFound(new { message = "User account not found." });
            }

            return Ok(user);
        }
        catch (SqlException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    /// <summary>
    /// Delete user account (sp_DeleteUserAccount)
    /// </summary>
    [HttpDelete("{username}")]
    public async Task<IActionResult> DeleteUser(string username, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(username))
        {
            return BadRequest(new { message = "Username is required." });
        }

        var parameters = new[]
        {
            new SqlParameter("@Username", username)
        };

        try
        {
            var result = await _spExecutor.ExecuteScalarAsync<int>(
                "sp_DeleteUserAccount",
                parameters,
                cancellationToken
            );

            return Ok(new { message = $"User account '{username}' deleted successfully." });
        }
        catch (SqlException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    /// <summary>
    /// Get user by username (sp_GetUserByUsername)
    /// </summary>
    [HttpGet("{username}")]
    public async Task<IActionResult> GetUserByUsername(string username, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(username))
        {
            return BadRequest(new { message = "Username is required." });
        }

        var parameters = new[]
        {
            new SqlParameter("@Username", username)
        };

        var user = await _spExecutor.QuerySingleOrDefaultAsync(
            "sp_GetUserByUsername",
            MapToUserDto,
            parameters,
            cancellationToken
        );

        if (user is null)
        {
            return NotFound(new { message = "User not found." });
        }

        return Ok(user);
    }

    private static UserDto MapToUserDto(SqlDataReader reader) => new(
        UserAccountId: reader.GetString(reader.GetOrdinal("UserAccountId")),
        Username: reader.GetString(reader.GetOrdinal("Username")),
        UserRoleId: reader.GetInt32(reader.GetOrdinal("UserRoleId")),
        OfficerBadgeNumber: reader.IsDBNull(reader.GetOrdinal("OfficerBadgeNumber")) ? null : reader.GetString(reader.GetOrdinal("OfficerBadgeNumber")),
        ImpoundFacilityId: reader.IsDBNull(reader.GetOrdinal("ImpoundFacilityId")) ? null : reader.GetString(reader.GetOrdinal("ImpoundFacilityId")),
        CreatedAt: reader.GetDateTime(reader.GetOrdinal("CreatedAt"))
    );
}
