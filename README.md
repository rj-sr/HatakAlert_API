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

## Run

```powershell
dotnet run --project HatakAlert_API/HatakAlert_API.csproj
```

In Development, Swagger UI is available at `https://localhost:7263/swagger` using the HTTPS launch profile.

The default stored-procedure command timeout is configured through `Database:CommandTimeoutSeconds` in `appsettings.json`.

## Mobile API

The MAUI app consumes the mobile backend-for-frontend routes under `/api/mobile`. These routes combine Hatak tow data with the configured MockLTO service and only return the vehicle fields needed by the app.

Set `MockLto:BaseUrl` when MockLTO is not hosted at the default URL in `appsettings.json`.

The available mobile routes cover verification, home/recent activity, tracked vehicles, plate search, tow summary, map, full details, route, evidence, release instructions, status history, payment details, notifications, and eGovPay checkout/status.

### eGovPay configuration

Keep the API token on the server:

```powershell
dotnet user-secrets set "EGovPay:ApiToken" "YOUR_TOKEN" --project HatakAlert_API/HatakAlert_API.csproj
```

Configure these non-secret values through configuration or environment variables:

- `EGovPay:BaseUrl`
- `EGovPay:SettlementTemplateUuid`
- `EGovPay:RedirectUrl`
- `EGovPay:CallbackUrl`
- `EGovPay:AppReturnUrl` (defaults to `hatakalert://payment/result`)

If they are not configured, the payment-session endpoint returns HTTP 503 while the rest of the mobile API remains available.

For a public API hosted at `https://api.example.gov.ph`, configure:

```json
{
  "EGovPay": {
    "RedirectUrl": "https://api.example.gov.ph/api/payments/egovpay/return",
    "CallbackUrl": "https://api.example.gov.ph/api/payments/egovpay/callback",
    "AppReturnUrl": "hatakalert://payment/result"
  }
}
```

The return endpoint redirects the browser to the app deep link. The callback endpoint
does not trust callback status fields; it queries eGovPay using the server-side API token
before acknowledging the notification.
