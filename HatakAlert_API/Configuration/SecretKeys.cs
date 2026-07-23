namespace HatakAlert_API.Configuration;

public static class SecretKeys
{
    public const string SqlConnectionString = "ConnectionStrings:DefaultConnection";
    public const string OpenAiApiKey = "OpenAI:ApiKey";
    public const string OpenAiModel = "OpenAI:Model";
    public const string OpenAiBaseUrl = "OpenAI:BaseUrl";
    public const string EGovPayBaseUrl = "EGovPay:BaseUrl";
    public const string EGovPayApiToken = "EGovPay:ApiToken";
    public const string EGovPaySettlementTemplateUuid = "EGovPay:SettlementTemplateUuid";
    public const string EGovPayRedirectUrl = "EGovPay:RedirectUrl";
    public const string EGovPayCallbackUrl = "EGovPay:CallbackUrl";
    public const string EGovPayAppReturnUrl = "EGovPay:AppReturnUrl";
    public const string EVerifyBaseUrl = "EVerify:BaseUrl";
    public const string EVerifyClientId = "EVerify:ClientId";
    public const string EVerifyClientSecret = "EVerify:ClientSecret";
    public const string IdentityHashKey = "Authentication:IdentityHashKey";
}
