# Tutoring CRM — WebAPI

ASP.NET Core backend, database configuration, API contracts and shared domain documentation.
The [mobile/web application](https://github.com/JStec0312/Tutoring-CRM-Mobile) has its own repository and CI.

## Local development

Use the .NET 10 SDK and Docker for local SQL Server/RabbitMQ and integration tests. See [backend bootstrap](docs/technical_docs/backend_docs/bootstrap.md), [environment configuration](docs/technical_docs/enviroments.md) and `.env.example` before starting local dependencies. Keep secrets in local configuration.

```sh
cd TutoringManagementSystem
dotnet restore
dotnet build --no-restore
dotnet test Tutoring.UnitTest/Tutoring.UnitTest.csproj --no-build
dotnet test Tutoring.IntegrationTests/Tutoring.IntegrationTests.csproj --no-build
dotnet run --project Tutoring.Api --launch-profile http
```

The local API listens on http://localhost:5106. OpenAPI/Scalar are enabled only in Local. Endpoint implementations and backend user-story documentation remain the source of API contracts.

## Working with both repositories

```text
TutoringCRM/                   # no parent Git repository
  webapi/                     # Tutoring-CRM-System checkout
  mobile/                     # Tutoring-CRM-Mobile checkout
```

Clone each repository separately and open `TutoringCRM.code-workspace` from this backend checkout. Each checkout has its own branches and remote.

Existing issues remain at their original URLs in this repository. Open new backend/shared infrastructure issues here and new client issues in the mobile repository. Cross-repository work should link both issues. Shared domain, database and security documentation stay here; client documentation lives with mobile.

## Deployment

**API CI** runs on pushes to `dev` and PRs targeting `dev`. **Build API** checks a `dev` commit and publishes its image and saved Compose. **Deploy API** accepts its build ID and deploys that exact pair without rebuilding. To return to an older version, deploy its build ID through the same workflow. Deployment always skips migrations and automatically restores the running version if it fails. See the [API workflow walkthrough](docs/api-deployment.md). Web deployment lives in the mobile repository. [Server controller documentation](deployment/dev/README.md) covers the common lock and failure recovery.

See [split and cutover status](docs/repository-split.md) before merging this migration.
