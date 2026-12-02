using System.Security.Cryptography;
using System.Text;
using Api.Controllers.Models;
using Api.Database.Context;
using Api.Database.Models;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;

namespace Api.Services
{
    public interface IDashboardDeviceService
    {
        Task<IssuedDashboardDeviceResponse> Issue(
            CreateDashboardDeviceQuery query,
            CancellationToken cancellationToken
        );
        Task<List<DashboardDeviceResponse>> ReadAll(CancellationToken cancellationToken);
        Task<bool> Revoke(Guid id, CancellationToken cancellationToken);
        Task<DashboardDevice?> Authenticate(string credential, CancellationToken cancellationToken);
    }

    public class DashboardDeviceService(
        FlotillaDbContext context,
        TimeProvider timeProvider,
        ILogger<DashboardDeviceService> logger
    ) : IDashboardDeviceService
    {
        public const string CredentialPrefix = "flotilla_device_";

        public async Task<IssuedDashboardDeviceResponse> Issue(
            CreateDashboardDeviceQuery query,
            CancellationToken cancellationToken
        )
        {
            var now = timeProvider.GetUtcNow();
            if (string.IsNullOrWhiteSpace(query.Name) || query.Name.Length > 100)
                throw new ArgumentException("Device name must contain 1 to 100 characters.");
            if (query.ExpiresAt <= now)
                throw new ArgumentException("An explicit future expiry is required.");
            if (
                query.InstallationCodes is not { Length: > 0 }
                || query.InstallationCodes.Any(code =>
                    code is null || code.Length != 3 || !code.All(char.IsAsciiLetterOrDigit)
                )
            )
                throw new ArgumentException(
                    "Installation codes must contain exactly three ASCII letters or digits."
                );

            var codes = query
                .InstallationCodes.Select(c => c.ToUpperInvariant())
                .Distinct()
                .ToArray();
            var installations = await context
                .Installations.AsTracking()
                .Where(i => codes.Contains(i.InstallationCode.ToUpper()))
                .ToListAsync(cancellationToken);
            if (installations.Count != codes.Length)
                throw new ArgumentException("Every requested installation must exist.");

            string credential =
                CredentialPrefix + WebEncoders.Base64UrlEncode(RandomNumberGenerator.GetBytes(32));
            var device = new DashboardDevice
            {
                Name = query.Name.Trim(),
                CredentialHash = HashCredential(credential),
                CreatedAt = now,
                ExpiresAt = query.ExpiresAt.ToUniversalTime(),
                Installations = installations,
            };
            context.DashboardDevices.Add(device);
            await context.SaveChangesAsync(cancellationToken);
            logger.LogInformation("Issued dashboard credential for device {DeviceId}", device.Id);
            return new IssuedDashboardDeviceResponse(ToResponse(device), credential);
        }

        public async Task<List<DashboardDeviceResponse>> ReadAll(
            CancellationToken cancellationToken
        )
        {
            var devices = await context
                .DashboardDevices.Include(d => d.Installations)
                .OrderBy(d => d.CreatedAt)
                .ToListAsync(cancellationToken);
            return devices.Select(ToResponse).ToList();
        }

        public async Task<bool> Revoke(Guid id, CancellationToken cancellationToken)
        {
            var device = await context
                .DashboardDevices.AsTracking()
                .SingleOrDefaultAsync(d => d.Id == id, cancellationToken);
            if (device is null)
                return false;
            device.RevokedAt ??= timeProvider.GetUtcNow();
            await context.SaveChangesAsync(cancellationToken);
            logger.LogInformation("Revoked dashboard credential for device {DeviceId}", id);
            return true;
        }

        public async Task<DashboardDevice?> Authenticate(
            string credential,
            CancellationToken cancellationToken
        )
        {
            if (
                !credential.StartsWith(CredentialPrefix, StringComparison.Ordinal)
                || credential.Length != CredentialPrefix.Length + 43
                || credential[CredentialPrefix.Length..]
                    .Any(c => !char.IsAsciiLetterOrDigit(c) && c != '-' && c != '_')
            )
                return null;

            var hash = HashCredential(credential);
            var now = timeProvider.GetUtcNow();
            return await context
                .DashboardDevices.Include(d => d.Installations)
                .SingleOrDefaultAsync(
                    d => d.CredentialHash == hash && d.RevokedAt == null && d.ExpiresAt > now,
                    cancellationToken
                );
        }

        private static string HashCredential(string credential) =>
            Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(credential)));

        private static DashboardDeviceResponse ToResponse(DashboardDevice device) =>
            new(
                device.Id,
                device.Name,
                device
                    .Installations.Select(i => i.InstallationCode.ToUpperInvariant())
                    .Order()
                    .ToArray(),
                device.CreatedAt,
                device.ExpiresAt,
                device.RevokedAt
            );
    }
}
