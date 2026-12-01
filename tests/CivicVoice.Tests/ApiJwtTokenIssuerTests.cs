using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using CivicVoice.Web.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;

namespace CivicVoice.Tests;

public class ApiJwtTokenIssuerTests
{
    private const string SigningKey = "a-development-signing-key-that-is-at-least-32-bytes";

    [Fact]
    public void Create_IncludesSubjectRoleIssuerAndShortExpiry()
    {
        var issuer = CreateIssuer();
        var principal = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim(ClaimTypes.NameIdentifier, "citizen-1"),
            new Claim(ClaimTypes.Name, "citizen@example.test"),
            new Claim(ClaimTypes.Role, "Citizen")
        ], "Identity.Application"));

        var token = new JwtSecurityTokenHandler().ReadJwtToken(issuer.Create(principal));

        Assert.Equal("CivicVoice.MVC", token.Issuer);
        Assert.Contains("CivicVoice.Api", token.Audiences);
        Assert.Equal("citizen-1", token.Subject);
        Assert.Contains(token.Claims, claim => claim.Type == "role" && claim.Value == "Citizen");
        Assert.True(token.ValidTo <= DateTime.UtcNow.AddMinutes(10));
        Assert.True(token.ValidTo > DateTime.UtcNow.AddMinutes(9));
    }

    [Fact]
    public async Task DelegatingHandler_SetsBearerTokenOnlyForAuthenticatedPrincipal()
    {
        var accessor = new HttpContextAccessor
        {
            HttpContext = new DefaultHttpContext
            {
                User = new ClaimsPrincipal(new ClaimsIdentity(
                [
                    new Claim(ClaimTypes.NameIdentifier, "citizen-1"),
                    new Claim(ClaimTypes.Role, "Citizen")
                ], "Identity.Application"))
            }
        };
        var captureHandler = new CaptureHandler();
        var handler = new ApiJwtDelegatingHandler(accessor, CreateIssuer())
        {
            InnerHandler = captureHandler
        };

        using var invoker = new HttpMessageInvoker(handler);
        using var response = await invoker.SendAsync(new HttpRequestMessage(HttpMethod.Get, "https://api.test/"),
            CancellationToken.None);

        Assert.NotNull(captureHandler.Authorization);
        Assert.Equal("Bearer", captureHandler.Authorization.Scheme);
        Assert.False(string.IsNullOrWhiteSpace(captureHandler.Authorization.Parameter));
    }

    [Fact]
    public void Create_RejectsMissingSubject()
    {
        var issuer = CreateIssuer();
        var principal = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim(ClaimTypes.Name, "anonymous")], "Identity.Application"));

        Assert.Throws<InvalidOperationException>(() => issuer.Create(principal));
    }

    private static ApiJwtTokenIssuer CreateIssuer()
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(
            new Dictionary<string, string?>
            {
                ["Authentication:SigningKey"] = SigningKey,
                ["Authentication:Issuer"] = "CivicVoice.MVC",
                ["Authentication:Audience"] = "CivicVoice.Api"
            }).Build();

        return new ApiJwtTokenIssuer(configuration, TimeProvider.System);
    }

    private sealed class CaptureHandler : HttpMessageHandler
    {
        public System.Net.Http.Headers.AuthenticationHeaderValue? Authorization { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Authorization = request.Headers.Authorization;
            return Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.OK));
        }
    }
}
