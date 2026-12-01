using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using Microsoft.IdentityModel.Tokens;

namespace CivicVoice.Web.Services;

public sealed class ApiJwtTokenIssuer(IConfiguration configuration, TimeProvider timeProvider)
{
    public string Create(ClaimsPrincipal principal)
    {
        var userId = principal.FindFirstValue(ClaimTypes.NameIdentifier);
        var key = configuration["Authentication:SigningKey"];
        var issuer = configuration["Authentication:Issuer"];
        var audience = configuration["Authentication:Audience"];
        if (string.IsNullOrWhiteSpace(userId) ||
            string.IsNullOrWhiteSpace(key) || Encoding.UTF8.GetByteCount(key) < 32 ||
            string.IsNullOrWhiteSpace(issuer) || string.IsNullOrWhiteSpace(audience))
        {
            throw new InvalidOperationException(
                "Authenticated API requests require a valid subject, issuer, audience and 32-byte signing key.");
        }

        var now = timeProvider.GetUtcNow().UtcDateTime;
        var claims = new List<Claim>
        {
            new("sub", userId),
            new("name", principal.Identity?.Name ?? userId)
        };
        claims.AddRange(principal.FindAll(ClaimTypes.Role)
            .Select(role => new Claim("role", role.Value)));

        var credentials = new SigningCredentials(
            new SymmetricSecurityKey(Encoding.UTF8.GetBytes(key)),
            SecurityAlgorithms.HmacSha256);
        var token = new JwtSecurityToken(
            issuer, audience, claims, now, now.AddMinutes(10), credentials);
        return new JwtSecurityTokenHandler().WriteToken(token);
    }
}

public sealed class ApiJwtDelegatingHandler(
    IHttpContextAccessor httpContextAccessor,
    ApiJwtTokenIssuer tokenIssuer) : DelegatingHandler
{
    protected override Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var principal = httpContextAccessor.HttpContext?.User;
        if (principal?.Identity?.IsAuthenticated == true)
        {
            request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue(
                "Bearer", tokenIssuer.Create(principal));
        }

        return base.SendAsync(request, cancellationToken);
    }
}
