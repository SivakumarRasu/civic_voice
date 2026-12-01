using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.IdentityModel.Tokens;

namespace CivicVoice.Web.Controllers;

[ApiController]
[Route("api/auth")]
[Authorize]
public sealed class ApiTokenController(
    IAntiforgery antiforgery,
    IConfiguration configuration) : ControllerBase
{
    [HttpGet("antiforgery")]
    public IActionResult GetAntiforgeryToken()
    {
        var tokens = antiforgery.GetAndStoreTokens(HttpContext);
        Response.Headers.CacheControl = "no-store";
        return Ok(new { token = tokens.RequestToken });
    }

    [HttpPost("token")]
    [ValidateAntiForgeryToken]
    public IActionResult CreateApiToken()
    {
        var key = configuration["Authentication:SigningKey"];
        var issuer = configuration["Authentication:Issuer"];
        var audience = configuration["Authentication:Audience"];
        if (string.IsNullOrWhiteSpace(key) || Encoding.UTF8.GetByteCount(key) < 32 ||
            string.IsNullOrWhiteSpace(issuer) || string.IsNullOrWhiteSpace(audience))
        {
            return Problem(
                statusCode: StatusCodes.Status503ServiceUnavailable,
                title: "API token issuance is not configured.");
        }

        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrWhiteSpace(userId))
        {
            return Forbid();
        }

        var claims = new List<Claim>
        {
            new("sub", userId),
            new("name", User.Identity?.Name ?? userId)
        };
        claims.AddRange(User.FindAll(ClaimTypes.Role).Select(role => new Claim("role", role.Value)));

        var expiresAt = DateTime.UtcNow.AddMinutes(15);
        var credentials = new SigningCredentials(
            new SymmetricSecurityKey(Encoding.UTF8.GetBytes(key)),
            SecurityAlgorithms.HmacSha256);
        var token = new JwtSecurityToken(
            issuer, audience, claims, DateTime.UtcNow, expiresAt, credentials);
        Response.Headers.CacheControl = "no-store";
        return Ok(new
        {
            accessToken = new JwtSecurityTokenHandler().WriteToken(token),
            tokenType = "Bearer",
            expiresAtUtc = expiresAt
        });
    }
}
