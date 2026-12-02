using Microsoft.Data.SqlClient;

namespace CivicVoice.UserAdmin;

public static class ProductionConnectionValidator
{
    public const string ExpectedServer = "civicvoice-sql-2026.database.windows.net";

    public static void Validate(string? connectionString, string expectedDatabase, string settingName)
    {
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            throw new InvalidOperationException($"Required setting '{settingName}' is missing.");
        }

        SqlConnectionStringBuilder builder;
        try
        {
            builder = new SqlConnectionStringBuilder(connectionString);
        }
        catch (ArgumentException)
        {
            throw new InvalidOperationException($"Setting '{settingName}' is not a valid SQL Server connection string.");
        }

        var host = builder.DataSource.Trim();
        if (host.StartsWith("tcp:", StringComparison.OrdinalIgnoreCase))
        {
            host = host[4..];
        }

        host = host.Split(',', 2)[0].Trim();
        if (!string.Equals(host, ExpectedServer, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException(
                $"Setting '{settingName}' must target the approved production SQL server.");
        }

        if (!string.Equals(builder.InitialCatalog, expectedDatabase, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException(
                $"Setting '{settingName}' must target database '{expectedDatabase}'.");
        }

        var encryptValue = builder.ContainsKey("Encrypt") ? builder["Encrypt"]?.ToString() : null;
        var encrypted = bool.TryParse(encryptValue, out var encryptFlag)
            ? encryptFlag
            : string.Equals(encryptValue, "Mandatory", StringComparison.OrdinalIgnoreCase)
                || string.Equals(encryptValue, "Strict", StringComparison.OrdinalIgnoreCase);

        if (!encrypted || builder.TrustServerCertificate)
        {
            throw new InvalidOperationException(
                $"Setting '{settingName}' must require encryption and validate the SQL server certificate.");
        }
    }
}
