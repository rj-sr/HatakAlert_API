# HatakAlert API

ASP.NET Core API with Swagger UI and SQL Server ADO.NET helpers for stored-procedure-based data access.

## Prerequisites

- .NET 10 SDK
- Microsoft SQL Server

## Configure local secrets

The SQL connection string is required at `ConnectionStrings:DefaultConnection`. Keep it out of `appsettings.json` and configure it with ASP.NET Core user secrets from the repository root:

```powershell
dotnet user-secrets set "ConnectionStrings:DefaultConnection" "Server=YOUR_SERVER;Database=YOUR_DATABASE;User Id=YOUR_USER;Password=YOUR_PASSWORD;TrustServerCertificate=True" --project HatakAlert_API/HatakAlert_API.csproj
```

For Windows authentication, a typical local value is:

```powershell
dotnet user-secrets set "ConnectionStrings:DefaultConnection" "Server=YOUR_SERVER;Database=YOUR_DATABASE;Trusted_Connection=True;TrustServerCertificate=True" --project HatakAlert_API/HatakAlert_API.csproj
```

List the configured secret keys:

```powershell
dotnet user-secrets list --project HatakAlert_API/HatakAlert_API.csproj
```

Do not paste real credentials into tracked configuration files, source code, commits, issues, or pull requests.

For deployed environments, provide the same setting through the environment variable `ConnectionStrings__DefaultConnection` or another ASP.NET Core configuration provider.

### eGovPay

The eGovPay API token is server-only. Configure it with user secrets instead of placing it in the mobile app or `appsettings.json`:

```powershell
dotnet user-secrets set "EGovPay:ApiToken" "test_YOUR_TOKEN" --project HatakAlert_API/HatakAlert_API.csproj
```

Set these non-secret values in local configuration or through environment variables:

- `EGovPay:BaseUrl` - the eGovPay API base URL supplied for your environment.
- `EGovPay:SettlementTemplateUuid` - the settlement template UUID assigned to HatakAlert.
- `EGovPay:RedirectUrl` - the absolute URL eGovPay opens after checkout.
- `EGovPay:CallbackUrl` - the absolute Hatak API URL registered for transaction status notifications.

The mobile-facing routes are:

- `POST /api/tows/{id}/payments` - generates the hosted checkout link. The API reads the amount from the tow record and creates the HMAC digest.
- `GET /api/tows/{id}/payments/{transactionUuid}` - retrieves the latest transaction details from eGovPay.
- `PUT /api/tows/{id}/payments/{transactionUuid}/void` - voids a transaction after verifying it belongs to the tow record.

The attached eGovPay documentation identifies the callback URL as required but does not define its request body or signature. Add the callback handler only after eGovPay supplies that contract; do not mark a tow record paid from unverified mobile input.

## Run

```powershell
dotnet run --project HatakAlert_API/HatakAlert_API.csproj
```

In Development, Swagger UI is available at `https://localhost:7263/swagger` using the HTTPS launch profile.

The default stored-procedure command timeout is configured through `Database:CommandTimeoutSeconds` in `appsettings.json`.
