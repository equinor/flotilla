using Api.Authentication;
using Api.Services;
using Microsoft.AspNetCore.SignalR;

namespace Api.SignalRHubs
{
    public interface ISignalRClient { }

    public class SignalRHub(IAccessRoleService accessRoleService, IConfiguration configuration)
        : Hub<ISignalRClient>
    {
        public const string InteractiveGroup = "interactive-users";

        /// <summary>
        /// Called when a new connection is made.
        /// </summary>
        public override async Task OnConnectedAsync()
        {
            if (Context.User != null)
            {
                bool isDevice = DashboardDeviceAuthenticationHandler.IsDevice(Context.User);
                var installationCodes = await accessRoleService.GetAllowedInstallationCodes(
                    Context.User,
                    isDevice ? AccessMode.Read : AccessMode.Write
                );

                if (Environment.GetEnvironmentVariable("ASPNETCORE_ENVIRONMENT") == "Local")
                {
                    string? localDevUser = configuration
                        .GetSection("Local")
                        .GetValue<string?>("DevUserId");
                    if (localDevUser is null || localDevUser.Equals("", StringComparison.Ordinal))
                        throw new HubException(
                            "Running in development mode, but missing Local_DevUserId value in environment"
                        );

                    if (!isDevice)
                        await Groups.AddToGroupAsync(Context.ConnectionId, localDevUser);
                    foreach (string installationCode in installationCodes)
                        await Groups.AddToGroupAsync(
                            Context.ConnectionId,
                            localDevUser + installationCode.ToUpperInvariant()
                        );
                }
                else
                {
                    if (!isDevice)
                        await Groups.AddToGroupAsync(Context.ConnectionId, InteractiveGroup);
                    foreach (string installationCode in installationCodes)
                        await Groups.AddToGroupAsync(
                            Context.ConnectionId,
                            installationCode.ToUpperInvariant()
                        );
                }
            }

            await base.OnConnectedAsync();
        }
    }
}
