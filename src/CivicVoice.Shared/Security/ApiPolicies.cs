namespace CivicVoice.Shared.Security;

public static class ApiPolicies
{
    public const string Service = "Service";
    public const string CommissionerOrService = "CommissionerOrService";
    public const string SigningKeyConfiguration = "Authentication:SigningKey";
    public const string IssuerConfiguration = "Authentication:Issuer";
    public const string AudienceConfiguration = "Authentication:Audience";
    public const string ServiceKeyConfiguration = "ServiceAuthentication:ApiKey";
    public const string ServiceKeyHeader = "X-Service-Key";
}
