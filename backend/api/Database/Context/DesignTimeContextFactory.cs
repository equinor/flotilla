using Api.Configurations;
using Azure.Core;
using Azure.Identity;
using Azure.Security.KeyVault.Secrets;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Npgsql;

namespace Api.Database.Context
{
    /// <summary>
    /// This class is not called by anything explicitly, but is used by EF core when adding migrations and updating database.
    /// It is also used by the migration runner, which applies migrations in the cluster.
    /// </summary>
    public class DesignTimeContextFactory : IDesignTimeDbContextFactory<FlotillaDbContext>
    {
        private const string AzurePostgresScope =
            "https://ossrdbms-aad.database.windows.net/.default";

        // We cannot use dependency injection directly in this class, hence the "manual" extraction of the config variables
        // Followed this tutorial: https://blog.tonysneed.com/2018/12/20/idesigntimedbcontextfactory-and-dependency-injection-a-love-story/
        public FlotillaDbContext CreateDbContext(string[] args)
        {
            // Get environment
            string environment = Environment.GetEnvironmentVariable("ASPNETCORE_ENVIRONMENT")!;

            string projectPath = Path.Combine(
                Directory.GetParent(Directory.GetCurrentDirectory())!.FullName,
                "api"
            );

            // Build config
            var config = new ConfigurationBuilder()
                .SetBasePath(projectPath)
                .AddJsonFile("appsettings.json", optional: false, reloadOnChange: true)
                .AddJsonFile($"appsettings.{environment}.json", optional: true)
                .AddEnvironmentVariables()
                .Build();

            return CreateDbContext(config);
        }

        public static FlotillaDbContext CreateDbContext(IConfiguration config)
        {
            string[] allowedDbAuthMethods = config
                .GetSection("Database:AllowedAuthMethods")
                .Get<string[]>()
                ?? [];
            if (allowedDbAuthMethods.Length == 0)
            {
                allowedDbAuthMethods = ["ConnectionString"];
            }

            // The migration Job's identity-only mode must override the entire configured array:
            // environment variables for index 0 do not remove later JSON entries.
            bool requireAppRegIdentity = config.GetValue<bool>("Database:RequireAppRegIdentity");
            if (requireAppRegIdentity)
            {
                allowedDbAuthMethods = ["AppRegIdentity"];
            }

            Console.WriteLine(
                $"Design-time DB auth methods to try (in order): {string.Join(", ", allowedDbAuthMethods)}"
            );

            string? connectionString = null;
            var errors = new List<(string method, Exception ex)>();

            foreach (string method in allowedDbAuthMethods)
            {
                if (!string.IsNullOrEmpty(connectionString))
                    break;

                if (string.Equals(method, "AppRegIdentity", StringComparison.OrdinalIgnoreCase))
                {
                    try
                    {
                        connectionString = BuildAppRegIdentityConnectionString(config);
                        Console.WriteLine(
                            "Design-time: AppRegIdentity connection string built successfully."
                        );
                    }
                    catch (Exception ex)
                    {
                        if (requireAppRegIdentity)
                        {
                            throw new InvalidOperationException(
                                "Design-time: AppRegIdentity is required; no connection-string fallback is permitted.",
                                ex
                            );
                        }
                        Console.WriteLine(
                            $"Design-time: AppRegIdentity failed: {ex.GetType().Name}: {ex.Message}. "
                                + "Trying next method..."
                        );
                        errors.Add(("AppRegIdentity", ex));
                    }
                }
                else if (
                    string.Equals(method, "ConnectionString", StringComparison.OrdinalIgnoreCase)
                )
                {
                    try
                    {
                        connectionString = ResolveKeyVaultConnectionString(config);
                        Console.WriteLine("Design-time: ConnectionString resolved successfully.");
                    }
                    catch (Exception ex)
                    {
                        Console.WriteLine(
                            $"Design-time: ConnectionString failed: {ex.GetType().Name}: {ex.Message}. "
                                + "Trying next method..."
                        );
                        errors.Add(("ConnectionString", ex));
                    }
                }
                else
                {
                    Console.WriteLine(
                        $"Design-time: Unknown database auth method '{method}' in "
                            + "Database:AllowedAuthMethods; expected 'AppRegIdentity' or 'ConnectionString'."
                    );
                }
            }

            if (string.IsNullOrEmpty(connectionString))
            {
                var summary = string.Join(
                    "; ",
                    errors.Select(e => $"{e.method}: {e.ex.GetType().Name}: {e.ex.Message}")
                );
                throw new InvalidOperationException(
                    "Design-time: All database authentication methods failed. "
                        + $"Tried: {string.Join(", ", allowedDbAuthMethods)}. Details: {summary}"
                );
            }

            var optionsBuilder = new DbContextOptionsBuilder<FlotillaDbContext>();

            // Setting splitting behavior explicitly to avoid warning
            optionsBuilder.UseNpgsql(connectionString, o =>
                o.UseQuerySplittingBehavior(QuerySplittingBehavior.SingleQuery)
            );

            return new FlotillaDbContext(optionsBuilder.Options);
        }

        private static string BuildAppRegIdentityConnectionString(IConfiguration config)
        {
            var server = config["Database:Server"];
            var postgresDb = config["Database:PostgresDatabase"];
            var dbUser = config["Database:User"];

            if (
                string.IsNullOrWhiteSpace(server)
                || string.IsNullOrWhiteSpace(postgresDb)
                || string.IsNullOrWhiteSpace(dbUser)
            )
            {
                throw new InvalidOperationException(
                    "Database:Server, Database:PostgresDatabase and Database:User must all be "
                        + "non-empty for AppRegIdentity auth."
                );
            }

            var credential = CustomServiceConfigurations.CreateCredential(config);

            Console.WriteLine("Design-time: Requesting Entra ID token...");
            var token = credential.GetToken(
                new TokenRequestContext([AzurePostgresScope]),
                CancellationToken.None
            );

            return new NpgsqlConnectionStringBuilder
            {
                Host = $"{server}.postgres.database.azure.com",
                Database = postgresDb,
                Username = dbUser,
                Password = token.Token,
                SslMode = SslMode.VerifyFull,
            }.ToString();
        }

        private static string ResolveKeyVaultConnectionString(IConfiguration config)
        {
            string? connectionString = config.GetSection("Database")["postgresConnectionString"];

            if (string.IsNullOrEmpty(connectionString))
            {
                string? keyVaultUri = config.GetSection("KeyVault")["VaultUri"]
                    ?? throw new KeyNotFoundException("No key vault in config");

                var keyVault = new SecretClient(
                    new Uri(keyVaultUri),
                    new DefaultAzureCredential(new DefaultAzureCredentialOptions())
                );

                connectionString = keyVault
                    .GetSecret("Database--PostgreSqlConnectionString")
                    .Value.Value;
            }

            if (string.IsNullOrEmpty(connectionString))
            {
                throw new InvalidOperationException(
                    "Database:postgresConnectionString is empty and could not be resolved from Key Vault."
                );
            }

            return connectionString;
        }
    }
}
