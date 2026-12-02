using Api.Configurations;
using Microsoft.Identity.Abstractions;

namespace Api.Services
{
    public interface IDashboardApiClient
    {
        Task<HttpResponseMessage> Get(
            string serviceName,
            string relativePath,
            CancellationToken cancellationToken
        );
    }

    public class DashboardApiClient(
        IDownstreamApi downstreamApi,
        IConfiguration configuration,
        IHostEnvironment environment
    ) : IDashboardApiClient
    {
        public const string Sara = "DashboardSaraApi";
        public const string Pointilla = "DashboardPointillaApi";

        public async Task<HttpResponseMessage> Get(
            string serviceName,
            string relativePath,
            CancellationToken cancellationToken
        )
        {
            string section = serviceName switch
            {
                Sara => "DashboardDevices:Sara",
                Pointilla => "DashboardDevices:Pointilla",
                _ => throw new ArgumentOutOfRangeException(nameof(serviceName)),
            };
            string[]? scopes = configuration.GetSection($"{section}:Scopes").Get<string[]>();
            if (
                scopes is not { Length: > 0 }
                || scopes.Any(string.IsNullOrWhiteSpace)
                || !Uri.TryCreate(
                    configuration[$"{section}:BaseUrl"],
                    UriKind.Absolute,
                    out var uri
                )
                || uri.UserInfo.Length != 0
                || uri.Query.Length != 0
                || uri.Fragment.Length != 0
                || (
                    uri.Scheme != Uri.UriSchemeHttps
                    && !(uri.Scheme == Uri.UriSchemeHttp && environment.AllowsInsecureMetadata())
                )
            )
                throw new DashboardConfigurationException(
                    $"{section} requires an API BaseUrl and application Scopes. HTTP is only allowed locally."
                );

            try
            {
                // Never pass the incoming device credential to a downstream service.
                return await downstreamApi.CallApiForAppAsync(
                    serviceName,
                    options =>
                    {
                        options.HttpMethod = HttpMethod.Get.Method;
                        options.RelativePath = relativePath;
                    },
                    cancellationToken: cancellationToken
                );
            }
            catch (HttpRequestException exception)
            {
                throw new DashboardDependencyException(
                    "The dashboard data service could not be reached.",
                    exception
                );
            }
        }
    }

    public class DashboardConfigurationException(string message) : Exception(message);

    public class DashboardDependencyException(string message, Exception? inner = null)
        : Exception(message, inner);
}
