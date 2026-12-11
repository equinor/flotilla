using System;
using System.Security.Claims;
using System.Threading.Tasks;
using Api.Database.Context;
using Api.Database.Models;
using Api.Services;
using Api.Test.Database;
using Api.Test.Mocks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Testcontainers.PostgreSql;
using Xunit;

namespace Api.Test.Services;

public class AccessRoleServiceTest : IAsyncLifetime
{
    public required DatabaseUtilities DatabaseUtilities;
    public required PostgreSqlContainer Container;
    public required IAccessRoleService AccessRoleService;
    public required FlotillaDbContext Context;
    public required MockHttpContextAccessor HttpContextAccessor;

    public async ValueTask InitializeAsync()
    {
        (Container, string cs, var _) = await TestSetupHelpers.ConfigurePostgreSqlDatabase();

        var factory = TestSetupHelpers.ConfigureWebApplicationFactory(
            postgreSqlConnectionString: cs
        );
        var sp = TestSetupHelpers.ConfigureServiceProvider(factory);

        Context = TestSetupHelpers.ConfigurePostgreSqlContext(cs);
        DatabaseUtilities = sp.GetRequiredService<DatabaseUtilities>();
        AccessRoleService = sp.GetRequiredService<IAccessRoleService>();

        HttpContextAccessor = (MockHttpContextAccessor)
            sp.GetRequiredService<IHttpContextAccessor>();
    }

    public ValueTask DisposeAsync()
    {
        GC.SuppressFinalize(this);
        return ValueTask.CompletedTask;
    }

    [Fact]
    public async Task GetAllowedInstallationCodes_ReadMode_WithReadOnlyRole_ReturnsHUA()
    {
        var identity = new ClaimsIdentity(
            [new Claim(ClaimTypes.Role, "Role.ReadOnly.HUA")],
            "TestAuth"
        );

        var user = new ClaimsPrincipal(identity);

        var result = await AccessRoleService.GetAllowedInstallationCodes(user, AccessMode.Read);

        Assert.Single(result);
        Assert.Equal("HUA", result[0]);
    }

    [Fact]
    public async Task GetAllowedInstallationCodes_ReadMode_WithUserRole_ReturnsHUA()
    {
        var identity = new ClaimsIdentity(
            [new Claim(ClaimTypes.Role, "Role.User.HUA")],
            "TestAuth"
        );

        var user = new ClaimsPrincipal(identity);

        var result = await AccessRoleService.GetAllowedInstallationCodes(user, AccessMode.Read);

        Assert.Single(result);
        Assert.Equal("HUA", result[0]);
    }

    [Fact]
    public async Task GetAllowedInstallationCodes_WriteMode_WithUserRole_ReturnsHUA()
    {
        var identity = new ClaimsIdentity(
            [new Claim(ClaimTypes.Role, "Role.User.HUA")],
            "TestAuth"
        );

        var user = new ClaimsPrincipal(identity);

        var result = await AccessRoleService.GetAllowedInstallationCodes(user, AccessMode.Write);

        Assert.Single(result);
        Assert.Equal("HUA", result[0]);
    }

    [Fact]
    public async Task GetAllowedInstallationCodes_WithInstallationInRoute_ReturnsOnlyThatInstallation()
    {
        HttpContextAccessor.SetHttpContextRoles(["Role.User.HUA", "Role.User.KAA"]);
        var request = new DefaultHttpContext();
        request.Request.RouteValues[Api.Services.AccessRoleService.INSTALLATION_CODE_ROUTE_KEY] =
            "kaa";
        HttpContextAccessor.HttpContext = request;

        var result = await AccessRoleService.GetAllowedInstallationCodes(AccessMode.Read);

        Assert.Equal(["KAA"], result);
    }

    [Fact]
    public async Task GetAllowedInstallationCodes_WriteMode_WithReadOnlyRole_ReturnsEmpty()
    {
        var identity = new ClaimsIdentity(
            [new Claim(ClaimTypes.Role, "Role.ReadOnly.HUA")],
            "TestAuth"
        );
        var user = new ClaimsPrincipal(identity);

        var result = await AccessRoleService.GetAllowedInstallationCodes(user, AccessMode.Write);

        Assert.Empty(result);
    }
}

public class InstallationAccessPolicyTest
{
    [Theory]
    [InlineData("Role.Admin", AccessMode.Write, true)]
    [InlineData("Role.User.HUA", AccessMode.Write, true)]
    [InlineData("Role.ReadOnly.HUA", AccessMode.Write, false)]
    [InlineData("Role.ReadOnly.HUA", AccessMode.Read, true)]
    [InlineData("Role.User", AccessMode.Read, false)]
    [InlineData("Role.ReadOnly", AccessMode.Read, false)]
    public void HasAnyInstallationAccess(string role, AccessMode accessMode, bool expected)
    {
        var user = new ClaimsPrincipal(
            new ClaimsIdentity([new Claim(ClaimTypes.Role, role)], "TestAuth")
        );

        Assert.Equal(expected, AccessRoleService.HasAnyInstallationAccess(user, accessMode));
    }

    [Theory]
    [InlineData("Role.Admin", "kaa", AccessMode.Write, true)]
    [InlineData("Role.User.KAA", "kaa", AccessMode.Write, true)]
    [InlineData("Role.User.HUA", "kaa", AccessMode.Read, false)]
    [InlineData("Role.ReadOnly.KAA", "kaa", AccessMode.Read, true)]
    [InlineData("Role.ReadOnly.KAA", "kaa", AccessMode.Write, false)]
    [InlineData("Role.ReadOnly.HUA", null, AccessMode.Read, true)]
    public void HasRequestedInstallationAccess(
        string role,
        string? routeInstallationCode,
        AccessMode accessMode,
        bool expected
    )
    {
        var user = new ClaimsPrincipal(
            new ClaimsIdentity([new Claim(ClaimTypes.Role, role)], "TestAuth")
        );
        var httpContext = new DefaultHttpContext();
        if (routeInstallationCode is not null)
            httpContext.Request.RouteValues[AccessRoleService.INSTALLATION_CODE_ROUTE_KEY] =
                routeInstallationCode;
        var context = new AuthorizationHandlerContext([], user, httpContext);

        Assert.Equal(
            expected,
            AccessRoleService.HasRequestedInstallationAccess(context, accessMode)
        );
    }
}
