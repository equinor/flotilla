# Flotilla backend

The backend of Flotilla is an ASP.NET application. See the [.NET documentation](https://docs.microsoft.com/en-us/dotnet/fundamentals/) for framework concepts.

For development conventions and gotchas, see [best_practices.md](./best_practices.md).

## Prerequisites

- [.NET SDK 10.x](https://dotnet.microsoft.com/download)
- [`dotnet-ef`](https://docs.microsoft.com/en-us/ef/core/cli/dotnet), if you need to work with migrations:

  ```bash
  dotnet tool install --global dotnet-ef
  ```

## Configuration

The backend reads environment variables from `backend/api/.env`. Create it by running [`setup.sh`](../setup.sh) from the repository root, or by copying the template manually:

```bash
cp api/.env.example api/.env
```

Set `Local__DevUserId` to your own user id for local development.

## Run

Common commands are defined in the [Makefile](./Makefile):

```bash
make run       # dotnet run --project api
make build     # dotnet build api
make test      # dotnet test
make format    # dotnet csharpier format .
```

Swagger is served at <http://localhost:8000/swagger>.

To run the backend in Docker together with the rest of the stack, see the [root README](../README.md#quick-start).

## Connecting to the development database

By default the backend runs against an in-memory database. To use the development database instead, add the following to `backend/api/.env`:

```bash
Database__UseInMemoryDatabase=false
Database__PostgreSqlConnectionString=...
```

The connection string is found in the key vault in the development resource group in Azure. Remember to add your IP address to the accepted IPs for connecting to the database.

Outside the test and local PostgreSQL-container paths, Staging and Production require token authentication for runtime PostgreSQL access. Synchronous token-setup failures stop startup without falling back to `Database:PostgreSqlConnectionString`; `Database:SeedExampleDataPostgres=true` is rejected before database setup because it uses that connection string. Token refresh behavior is unchanged. Development/local connection strings and password access (including pgAdmin), local example-data seeding, and the separate EF design-time/CI migration connection-string path remain supported.

## Database migrations (EF Core)

The database model lives in [`api/Database/Models`](./api/Database/Models) and we use [Entity Framework Core](https://docs.microsoft.com/en-us/ef/core/) as an O/RM. When changing the model, add a [migration](https://docs.microsoft.com/en-us/ef/core/managing-schemas/migrations/).

Create a new migration (make sure you have the latest `main` and that no one else is adding a migration at the same time):

```bash
make migration name=AddTableNamePropertyName
```

This adds files under `backend/api/Migrations` that must be committed. Adding a migration does not modify any database — it only describes the changes.

To discard a migration you're not happy with:

```bash
dotnet ef migrations remove
```

### Applying migrations

- **Development**: after merging a PR that touches `backend/api/Migrations`, manually run the ["Run database migrations (Development)"](https://github.com/equinor/flotilla/actions/workflows/run_development_migrations.yml) workflow.
- **Staging / Production**: applied automatically by the [deploy_to_staging](https://github.com/equinor/flotilla/blob/main/.github/workflows/deploy_to_staging.yml) and [promote_to_production](https://github.com/equinor/flotilla/blob/main/.github/workflows/promote_to_production.yml) workflows.

## Authentication

The backend validates access tokens against Microsoft Entra ID by default. `Authentication:Provider` selects the issuer: `EntraId` (default), or `Oidc` for any conformant OpenID Connect issuer given by `AzureAd:Authority`.

This is not a way to turn authentication off — issuer, audience, signature, lifetime and roles are validated under either value. An `http://` authority is accepted only in the `Local` and `IntegrationTest` environments and fails at startup anywhere else. Ordinary frontend user sign-in still uses Entra ID; the device mode below does not require that user sign-in.

### Dashboard device credentials

Dashboard devices use a separate, opt-in authentication scheme and a browser setup
page at `/device` (under the frontend base route, if configured). An administrator
issues a credential scoped to the screen's installations; someone enters it once in
the screen's browser profile. The dashboard can then reopen without employee sign-in.
Ordinary users retain their existing Entra sign-in and delegated downstream access.

Apply the `AddDashboardDevices` database migration before enabling
`DashboardDevices__Enabled=true`. It is **false by default**. With the feature enabled:

| Endpoint | Authentication | Behavior |
| --- | --- | --- |
| `POST /auth/devices` | Existing Entra/OIDC token with `Role.Admin` | Issues a credential, returned only in this response |
| `GET /auth/devices` | Existing Entra/OIDC token with `Role.Admin` | Lists device metadata, scope, expiry and revocation; never credentials or hashes |
| `DELETE /auth/devices/{id}` | Existing Entra/OIDC token with `Role.Admin` | Revokes the credential, retaining the device record |
| `GET /auth/devices/me` | Device credential in `Authorization: Bearer <credential>` | Returns the existing user-roles response shape, with only installation read access |

Issuance requires `name` (1-100 characters), `installationCodes` (existing
three-character ASCII alphanumeric codes), and an explicit future `expiresAt`
timestamp. Codes are normalized and deduplicated. There is no implicit lifetime,
administrator permission, or all-installations option. Use a distinct credential per
screen. To rotate or replace a lost credential, issue a replacement and revoke the old
device record.

Credentials contain 256 random bits; only their SHA-256 hashes are persisted.
Authentication reads the database on every request and rejects expired, revoked,
unknown, or unscoped devices. Revocation blocks subsequent authentication, not an
already-running request. No cookies, refresh tokens, JWT signing keys, or query-string
credentials are used. Device responses are marked `Cache-Control: no-store`.

The browser-only mode deliberately persists the credential in **localStorage** in
that browser profile. This is JavaScript-readable, not an OS-protected or hardware-bound
credential store: an XSS vulnerability, browser extension, copied profile, or someone
with local access can copy it and obtain the same read access. Use a dedicated managed
browser profile, restrict device/extension access, choose a bounded expiry, and revoke
lost screens. Use HTTPS outside isolated local testing. Never put credentials in URLs,
frontend build configuration, logs, screenshots, or source control. Forgetting the
credential in one browser does not revoke copies; administrators revoke the server-side
device record to invalidate all copies.

The enabled device read routes are explicitly selected, not every `GET` or `Role.Any`
endpoint:

- `GET /installations`, `GET /robots`, `GET /robots/installation-code/{code}`,
  `GET /robots/{id}`, and `GET /inspectionAreas/installation/{code}`.
- `GET /missions/definitions`, `GET /missions/definitions/{id}`,
  `GET /missions/definitions/auto-scheduled`, `GET /missions/runs`, and
  `GET /missions/runs/{id}`.
- The three `GET /pointilla/map/...` routes, after checking the plant belongs to an
  installation readable by the device.
- SARA inspection list and detail reads under `/dashboard/sara/api/inspection-record`.
  The list requires one exact `InstallationCode`; ID routes are scoped server-side too.

Robot commands, scheduling mutations, administration, inspection-area updates, SARA
feedback mutations, media-stream access, and Flotilla's `POST /submit-feedback` are not
enabled for device credentials. Existing `Role.ReadOnly.<CODE>` claims are reused only
on the selected routes; they do not enable the separate SARA Observer role in Flotilla.

Device live updates use `/hub/device`, with **LongPolling only** so the bearer is sent
in a header rather than a WebSocket/SSE URL. SignalR's negotiate/handshake transport
requests use POST, but expose no robot-control or business mutation methods. Each poll
is authenticated again. Revocation or expiry rejects the next request; an already
running poll can finish within its 15-second timeout. Connections join installation
read groups, never the unscoped interactive-user broadcast group. Ordinary `/hub`
connections retain their existing transports and write-scoped subscriptions.

Disabling the feature rejects all device authentication and hides the management
endpoints from authenticated administrators. Device credentials are deliberately not
registered as a fallback to ordinary JWT authentication. Additional read endpoints must
explicitly opt in with `DashboardRead` and enforce their resource's
installation scope; do not enable this scheme globally on `Role.Any`.

#### Downstream application access and rollout

The device identity is local to Flotilla. It must not be sent to SARA, Pointilla, or
Entra as though it were an Entra token. Device read endpoints acquire a backend
application token through `IDownstreamApi.CallApiForAppAsync`, after checking local
device scope. They do not fall back to delegated-user access or forward arbitrary
URLs, methods, headers, or installation-scope values from the browser.

Configure these independently from the ordinary delegated `Pointilla` settings:

```text
DashboardDevices__Sara__BaseUrl=https://<approved-sara-api>/
DashboardDevices__Sara__Scopes__0=<verified-sara-identifier-uri>/.default
DashboardDevices__Pointilla__BaseUrl=https://<approved-pointilla-api>/
DashboardDevices__Pointilla__Scopes__0=<verified-pointilla-application-scope>
```

Missing/invalid application configuration returns 503; downstream access failures
return an error, not empty successful dashboard data. HTTP API URLs are accepted only
in `Local` and `IntegrationTest`. The existing backend workload identity or explicitly
configured local client credentials perform token acquisition; no Entra client secret
is stored in the browser.

- **SARA:** reuse the existing installation-scoped `Role.Observer.<CODE>` roles.
  Their analysis-feedback permissions are accepted for this use case; these are not
  strictly read-only roles. No new SARA role is needed.
  Verify app-only Observer behavior against the deployed API, enable `Application`
  membership on the approved existing roles while preserving their `User` membership
  and role IDs, and assign only approved installations to the backend service
  principal. Confirm the resource identifier URI and use its `/.default` scope, not a
  delegated scope. Deploy the companion SARA `InstallationScope` support first:
  Flotilla supplies its verified device installations as repeated query values.
  SARA narrows both outer records and all-linked nested analyses before pagination
  and generating SAS URLs, even when the backend app has broader grants. Flotilla
  rejects successful responses without the exact `X-Inspection-Installation-Scope`
  acknowledgement, so older SARA deployments fail closed rather than silently ignoring
  scope. The existing substring `InstallationCode` filter alone is not authorization.
  Returned SAS image links have their own lifetime and are not revoked by revoking a
  device credential. The proxy does not expose analysis feedback; accepting that downstream permission does not
  enable Flotilla's separate Teams-feedback endpoint or any robot commands.
- **Infrastructure:** the companion role-provisioning changes in
  `equinor/robotics-infrastructure/automation/appRegistration` support explicit
  application membership and dry-run-first service-principal assignments. Assignments
  require verified service-principal **object IDs** and application-role IDs; they are
  not Azure subscription RBAC grants or group assignments. Review existing broader
  grants as Entra application permissions are additive.
- **Pointilla:** application-read support, the correct API registration, role values,
  resource identifier URI/audience, and consent authority still need owner confirmation.
  Ordinary-user Flotilla calls POMAS with a delegated `access_as_user` scope. Do not
  substitute a Pointilla frontend/BFF registration or blindly change that scope to
  `/.default`.

The backend already has an environment-specific workload identity. Confirm its deployed
federation and downstream assignments before relying on it; infrastructure currently
uses the `robotics` Kubernetes service account across multiple workloads, so an added
grant is not necessarily isolated to the backend alone. Neither this feature flag nor
the companion code changes create or verify live Entra grants.

Before production rollout, verify application tokens against the deployed APIs,
out-of-installation and unauthorized mutation denials, browser credential handling,
and live updates/revocation. A local OIDC issuer and explicit local map fixtures can
exercise the browser/backend flow, but cannot verify production Entra grants,
Pointilla application support, or organizational approval of browser credential storage.

#### Set up a screen

1. Deploy the scope-aware SARA API, verify backend application grants/configuration,
   apply the Flotilla migration, then enable `DashboardDevices__Enabled=true`.
2. With a normal administrator token, call `POST /auth/devices`, for example with
   `{"name":"NLS display","installationCodes":["NLS"],"expiresAt":"<future RFC 3339 timestamp>"}`.
   Securely transfer the once-returned `credential`; keep the returned device ID for revocation.
3. Open the frontend's `/device` page in a dedicated browser profile. Enter the
   credential, select the installation, and open the dashboard.
4. Reload/reopen that same profile to check persistence and normal data/live updates.
   Test an installation outside the device's grant and a robot-write endpoint: neither
   may expose data or perform a mutation.
5. To decommission or rotate, revoke with `DELETE /auth/devices/{id}` using an
   administrator token, and forget the credential in the browser. Confirm the display
   returns to setup on its next authenticated request.

### Robot registration and installation permissions

In `Local` (used by Tilt), MQTT automatically registers robots and updates their
host/port. The installation must already exist. Keep this mode on trusted local networks.

In all other environments, register robots through the administrator-only
`POST /robots` API and update endpoints through `PUT /robots/{id}`. This includes
`Development`, used by the Compose backend. Verify existing endpoints before rollout.

Robot commands and scheduling require installation write access in addition to
the global operator role.

### Running against a local Keycloak

```bash
make keycloak     # docker compose --profile keycloak up keycloak
```

Keycloak comes up on `http://localhost:8080` with the same realm the integration tests use. The realm is read from `../armada/robotics_integration_tests/custom_realms`; set `KEYCLOAK_REALM_DIR` if armada is not checked out beside this repository. Then add to `backend/api/.env`:

```
Authentication__Provider=Oidc
AzureAd__Authority=http://localhost:8080/realms/robotics
AzureAd__ClientId=flotilla-test
AzureAd__ClientSecret=flotilla-test-secret
Isar__Scopes__0=isar-api
Pointilla__Scopes__0=pointilla-api
```

The realm's `dev` user (password `dev`) holds `Role.Admin` and the per-installation roles. A token for calling the API directly, or from Swagger:

```bash
curl -s -X POST http://localhost:8080/realms/robotics/protocol/openid-connect/token \
  -d grant_type=client_credentials \
  -d client_id=integration-tests \
  -d client_secret=integration-tests-secret \
  -d scope=flotilla-api | jq -r .access_token
```

Request one `*-api` scope at a time: two audience mappers make Keycloak emit `aud` as an array, which ISAR rejects.

The armada integration tests run the backend against the same realm, under `ASPNETCORE_ENVIRONMENT=IntegrationTest`. That environment has no appsettings file here on purpose: its configuration is passed in as environment variables from [`armada/robotics_integration_tests/custom_containers/flotilla_backend.py`](https://github.com/equinor/armada/blob/main/robotics_integration_tests/custom_containers/flotilla_backend.py), alongside the realm that defines the clients and scopes. Change it there, not here.

## Monitoring

The backend is instrumented with [OpenTelemetry](https://opentelemetry.io/). Traces, metrics, and logs are exported via OTLP to a Grafana-compatible backend.

Locally, telemetry can be inspected in the Aspire dashboard at <http://localhost:18888>. It is started as part of `make compose`, or on its own together with the broker and the OpenTelemetry collector:

```bash
make broker-aspire
```
