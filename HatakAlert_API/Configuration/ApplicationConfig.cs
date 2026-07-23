namespace HatakAlert_API.Configuration;

public sealed class ApplicationConfig : IApplicationConfig
{
    private const string SqlCommandTimeoutKey = "Database:CommandTimeoutSeconds";
    private const int DefaultSqlCommandTimeoutSeconds = 30;

    private readonly IConfiguration _configuration;

    public ApplicationConfig(IConfiguration configuration)
    {
        _configuration = configuration;
    }

    public string SqlConnectionString => GetRequiredSecret(SecretKeys.SqlConnectionString);

    public string OpenAiApiKey => GetRequiredSecret(SecretKeys.OpenAiApiKey);

    public string OpenAiModel => _configuration[SecretKeys.OpenAiModel] ?? "gpt-4o-mini";

    public string? OpenAiBaseUrl => _configuration[SecretKeys.OpenAiBaseUrl];

    public string EGovPayBaseUrl => GetRequiredValue(SecretKeys.EGovPayBaseUrl);

    public string EGovPayApiToken => GetRequiredSecret(SecretKeys.EGovPayApiToken);

    public Guid EGovPaySettlementTemplateUuid => GetRequiredGuid(SecretKeys.EGovPaySettlementTemplateUuid);

    public string EGovPayRedirectUrl => GetRequiredAbsoluteUrl(SecretKeys.EGovPayRedirectUrl);

    public string EGovPayCallbackUrl => GetRequiredAbsoluteUrl(SecretKeys.EGovPayCallbackUrl);

    public string EGovPayAppReturnUrl => GetRequiredAbsoluteUrl(SecretKeys.EGovPayAppReturnUrl);

    public string EVerifyBaseUrl => GetRequiredAbsoluteUrl(SecretKeys.EVerifyBaseUrl);
    public string EVerifyClientId => GetRequiredSecret(SecretKeys.EVerifyClientId);
    public string EVerifyClientSecret => GetRequiredSecret(SecretKeys.EVerifyClientSecret);
    public string IdentityHashKey => GetRequiredSecret(SecretKeys.IdentityHashKey);

    public int SqlCommandTimeoutSeconds
    {
        get
        {
            var timeout = _configuration.GetValue(
                SqlCommandTimeoutKey,
                DefaultSqlCommandTimeoutSeconds);

            return timeout > 0
                ? timeout
                : throw new InvalidOperationException(
                    $"Configuration value '{SqlCommandTimeoutKey}' must be greater than zero.");
        }
    }

    private string GetRequiredSecret(string key)
    {
        var value = _configuration[key];

        return !string.IsNullOrWhiteSpace(value)
            ? value
            : throw new InvalidOperationException(
                $"Required secret '{key}' is not configured. " +
                "Set it with ASP.NET Core user secrets or an environment variable.");
    }

    private string GetRequiredValue(string key)
    {
        var value = _configuration[key];
        return !string.IsNullOrWhiteSpace(value)
            ? value
            : throw new InvalidOperationException($"Required configuration value '{key}' is not configured.");
    }

    private Guid GetRequiredGuid(string key)
    {
        var value = GetRequiredValue(key);
        return Guid.TryParse(value, out var result)
            ? result
            : throw new InvalidOperationException($"Configuration value '{key}' must be a valid UUID.");
    }

    private string GetRequiredAbsoluteUrl(string key)
    {
        var value = GetRequiredValue(key);
        return Uri.TryCreate(value, UriKind.Absolute, out _)
            ? value
            : throw new InvalidOperationException($"Configuration value '{key}' must be an absolute URL.");
    }
}
