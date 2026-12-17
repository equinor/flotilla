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

Outside the test and local PostgreSQL-container paths, Staging and Production require token authentication for runtime PostgreSQL access. Synchronous token-setup failures stop startup without falling back to `Database:PostgreSqlConnectionString`; `Database:SeedExampleDataPostgres=true` is rejected before database setup because it uses that connection string. Token refresh behavior is unchanged. Development/local connection strings and password access (including pgAdmin), local example-data seeding, and the local EF design-time connection-string path (`make migration`) remain supported.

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

Migrations are applied in the cluster, not from GitHub Actions. Each environment's Argo CD application runs a `flotilla-migrations` Job as a PreSync hook before rolling out the backend. The Job uses the same image tag as the backend, the backend's Workload Identity and its `FlotillaBackendAuth*` PostgreSQL role. A failed migration prevents the rollout, and syncing the same version again is safe because EF Core only applies pending migrations.

The [deploy_to_development](https://github.com/equinor/flotilla/blob/main/.github/workflows/deploy_to_development.yml), [deploy_to_staging](https://github.com/equinor/flotilla/blob/main/.github/workflows/deploy_to_staging.yml) and [promote_to_production](https://github.com/equinor/flotilla/blob/main/.github/workflows/promote_to_production.yml) workflows build (or copy) the `robotics/flotilla-migrations` image from [`Dockerfile.migrations`](./Dockerfile.migrations) and update its tag together with the backend's in `robotics-infrastructure`. Check the Argo CD sync result and hook logs to confirm that migrations succeeded.

The Job runs the [`migration-runner`](./migration-runner), which uses [`DesignTimeContextFactory`](./api/Database/Context/DesignTimeContextFactory.cs) with `Database__RequireAppRegIdentity=true` (set in the Job manifest in `robotics-infrastructure`). It then only authenticates with an Entra ID token and cannot fall back to a password connection string. Locally, `make migration` still resolves the connection string from the key vault.

The runner logs each applied migration's ID, duration and declared schema operations to the console and, when `OpenTelemetry:OtelExporterOtlpEndpoint` is set, as OpenTelemetry logs under the `flotilla-migrations` service. Custom SQL is reported as present without inferring its effects. Failures log the migration ID and exception and fail the Job.

The migration role needs database access, `CREATE` on `public`, and ownership of the migration-managed tables (including `__EFMigrationsHistory`) and sequences.

## Authentication

The backend validates access tokens against Microsoft Entra ID by default. `Authentication:Provider` selects the issuer: `EntraId` (default), or `Oidc` for any conformant OpenID Connect issuer given by `AzureAd:Authority`.

This is not a way to turn authentication off — issuer, audience, signature, lifetime and roles are validated under either value. An `http://` authority is accepted only in the `Local` and `IntegrationTest` environments and fails at startup anywhere else. The frontend selects its issuer separately, with `VITE_AUTH_AUTHORITY`; see the [frontend README](../frontend/README.md#signing-in-at-another-openid-connect-issuer).

### Robot registration and installation permissions

Robots are registered over MQTT in every environment; there is no API for it.
When an ISAR instance publishes its robot-info message and its ISAR ID is unknown,
the backend registers the robot (or restores it if it was deprecated). The
installation in the message must already exist. Later robot-info messages update
the registered robot's host/port, installation and capabilities.

The backend sends its authenticated ISAR requests to the host/port from these
messages, so publish access to the ISAR robot-info topic must be restricted with
broker ACLs. They are the only control over who can register or redirect a robot.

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

## Add and run a stored mission

Requires compatible ISAR/robot support for `stored_mission`, an installed mission UID, and operator write access to the installation.

Create a definition with `POST /missions/definitions`:

```json
{
  "name": "Daily diagnostics",
  "installationCode": "YOUR_INSTALLATION",
  "inspectionAreaId": "EXISTING_INSPECTION_AREA_ID",
  "robotMissionId": "DiagnosticRoutine",
  "isAdHoc": false,
  "tasks": []
}
```

Use the returned definition ID in `POST /missions/schedule/{definitionId}` with `{"robotId":"ROBOT_ID"}`; the robot must be in that inspection area.
For daily runs, select all seven days and a time under the definition's **Automated scheduling**.

## Monitoring

The backend is instrumented with [OpenTelemetry](https://opentelemetry.io/). Traces, metrics, and logs are exported via OTLP to a Grafana-compatible backend.

Locally, telemetry can be inspected in the Aspire dashboard at <http://localhost:18888>. It is started as part of `make compose`, or on its own together with the broker and the OpenTelemetry collector:

```bash
make broker-aspire
```
