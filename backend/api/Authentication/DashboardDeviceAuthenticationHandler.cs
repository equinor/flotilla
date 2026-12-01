using System.Net.Http.Headers;
using System.Security.Claims;
using System.Text.Encodings.Web;
using Api.Services;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Options;

namespace Api.Authentication
{
    public class DashboardDeviceAuthenticationHandler(
        IOptionsMonitor<AuthenticationSchemeOptions> options,
        ILoggerFactory logger,
        UrlEncoder encoder,
        IConfiguration configuration,
        IDashboardDeviceService devices
    ) : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
    {
        public const string SchemeName = "DashboardDevice";
        public const string EnabledKey = "DashboardDevices:Enabled";

        public static bool IsDevice(ClaimsPrincipal user) =>
            user.Identities.Any(identity =>
                identity.IsAuthenticated && identity.AuthenticationType == SchemeName
            );

        protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
        {
            if (!configuration.GetValue<bool>(EnabledKey))
                return AuthenticateResult.Fail("Dashboard device authentication is disabled.");

            if (
                !AuthenticationHeaderValue.TryParse(Request.Headers.Authorization, out var header)
                || !string.Equals(header.Scheme, "Bearer", StringComparison.OrdinalIgnoreCase)
                || string.IsNullOrEmpty(header.Parameter)
            )
                return AuthenticateResult.NoResult();

            var device = await devices.Authenticate(header.Parameter, Context.RequestAborted);
            if (device is null || device.Installations.Count == 0)
                return AuthenticateResult.Fail("Invalid or inactive dashboard device credential.");

            Response.Headers.CacheControl = "no-store";
            List<Claim> claims =
            [
                new(ClaimTypes.NameIdentifier, device.Id.ToString()),
                new(ClaimTypes.Name, device.Name),
            ];
            claims.AddRange(
                device.Installations.Select(i => new Claim(
                    ClaimTypes.Role,
                    $"Role.ReadOnly.{i.InstallationCode.ToUpperInvariant()}"
                ))
            );
            var principal = new ClaimsPrincipal(new ClaimsIdentity(claims, SchemeName));
            return AuthenticateResult.Success(
                new AuthenticationTicket(
                    principal,
                    new AuthenticationProperties { ExpiresUtc = device.ExpiresAt },
                    SchemeName
                )
            );
        }

        protected override Task HandleChallengeAsync(AuthenticationProperties properties)
        {
            Response.StatusCode = StatusCodes.Status401Unauthorized;
            Response.Headers.WWWAuthenticate = "Bearer";
            return Task.CompletedTask;
        }
    }
}
