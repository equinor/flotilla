using System;
using System.Collections.Generic;
using Api.Database.Context;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Xunit;

namespace Api.Test.Database
{
    public class DesignTimeContextFactoryTests
    {
        private const string PasswordConnection =
            "Host=localhost;Database=fallback;Username=local;Password=dummy-password";

        private static IConfiguration BuildConfiguration(Dictionary<string, string?> values) =>
            new ConfigurationBuilder().AddInMemoryCollection(values).Build();

        [Fact]
        public void CreateDbContext_UsesConnectionString_ByDefault()
        {
            var config = BuildConfiguration(
                new() { ["Database:postgresConnectionString"] = PasswordConnection }
            );

            using var context = DesignTimeContextFactory.CreateDbContext(config);

            Assert.Contains("fallback", context.Database.GetDbConnection().ConnectionString);
        }

        [Fact]
        public void CreateDbContext_RequireAppRegIdentity_DoesNotFallBackToConnectionString()
        {
            var config = BuildConfiguration(
                new()
                {
                    ["Database:RequireAppRegIdentity"] = "true",
                    ["Database:AllowedAuthMethods:0"] = "ConnectionString",
                    ["Database:postgresConnectionString"] = PasswordConnection,
                }
            );

            var exception = Assert.Throws<InvalidOperationException>(() =>
                DesignTimeContextFactory.CreateDbContext(config)
            );

            Assert.Contains("no connection-string fallback", exception.Message);
        }
    }
}
