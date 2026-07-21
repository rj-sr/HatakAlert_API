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
