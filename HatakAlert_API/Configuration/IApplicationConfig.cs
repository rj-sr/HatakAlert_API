namespace HatakAlert_API.Configuration;

public interface IApplicationConfig
{
    string SqlConnectionString { get; }

    int SqlCommandTimeoutSeconds { get; }

    string OpenAiApiKey { get; }

    string OpenAiModel { get; }

    string? OpenAiBaseUrl { get; }

    string EGovPayBaseUrl { get; }

    string EGovPayApiToken { get; }

    Guid EGovPaySettlementTemplateUuid { get; }

    string EGovPayRedirectUrl { get; }

    string EGovPayCallbackUrl { get; }

    string EGovPayAppReturnUrl { get; }

    string EVerifyBaseUrl { get; }
    string EVerifyClientId { get; }
    string EVerifyClientSecret { get; }
    string IdentityHashKey { get; }
}
