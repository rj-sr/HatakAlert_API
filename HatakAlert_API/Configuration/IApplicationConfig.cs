namespace HatakAlert_API.Configuration;

public interface IApplicationConfig
{
    string SqlConnectionString { get; }

    int SqlCommandTimeoutSeconds { get; }

    string OpenAiApiKey { get; }

    string OpenAiModel { get; }

    string? OpenAiBaseUrl { get; }
}
