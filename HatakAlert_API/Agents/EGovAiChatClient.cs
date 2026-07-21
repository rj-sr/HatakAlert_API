using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.AI;
using HatakAlert_API.Configuration;

namespace HatakAlert_API.Agents;

public sealed class EGovAiChatClient : IChatClient
{
    private readonly HttpClient _httpClient;
    private readonly IApplicationConfig _config;

    public EGovAiChatClient(HttpClient httpClient, IApplicationConfig config)
    {
        _httpClient = httpClient;
        _config = config;
        
        Metadata = new ChatClientMetadata("eGovAI");
    }

    public ChatClientMetadata Metadata { get; }

    public async Task<ChatResponse> GetResponseAsync(
        IEnumerable<ChatMessage> chatMessages,
        ChatOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        // 1. Format the conversation history into a single flat prompt string
        var promptBuilder = new StringBuilder();
        foreach (var message in chatMessages)
        {
            if (message.Role == ChatRole.System)
            {
                promptBuilder.AppendLine($"[Instructions]: {message.Text}");
            }
            else if (message.Role == ChatRole.User)
            {
                promptBuilder.AppendLine($"Citizen: {message.Text}");
            }
            else if (message.Role == ChatRole.Assistant)
            {
                promptBuilder.AppendLine($"AIDAR: {message.Text}");
            }
        }

        // 2. Prepare HTTP POST Request
        string baseUrl = _config.OpenAiBaseUrl?.TrimEnd('/') ?? "https://egov-staging.gov.ph";
        string endpoint = baseUrl.Contains("/generate", StringComparison.OrdinalIgnoreCase)
            ? baseUrl
            : $"{baseUrl}/api/v1/egov/integration/ai_assistant/generate";

        using var request = new HttpRequestMessage(HttpMethod.Post, endpoint);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _config.OpenAiApiKey);
        request.Headers.Add("User-Agent", "HatakAlert_API/1.0");
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        
        Console.WriteLine($"[EGovAiChatClient] BaseUrl: '{baseUrl}' | Target Endpoint: '{endpoint}' | ApiKey Length: {_config.OpenAiApiKey?.Length ?? 0}");

        var payload = new
        {
            prompt = promptBuilder.ToString(),
            category = "PH"
        };
        
        string jsonBody = JsonSerializer.Serialize(payload);
        request.Content = new StringContent(jsonBody, Encoding.UTF8, "application/json");

        // 3. Execute HTTP Call
        using var response = await _httpClient.SendAsync(request, cancellationToken);
        
        if (!response.IsSuccessStatusCode)
        {
            string errorContent = await response.Content.ReadAsStringAsync(cancellationToken);
            throw new HttpRequestException($"eGovAI API returned HTTP {response.StatusCode}: {errorContent}");
        }

        string rawResponseJson = await response.Content.ReadAsStringAsync(cancellationToken);
        string aiReplyText = ParseAiResponseText(rawResponseJson);

        // 4. Return as ChatResponse DTO
        var chatMessage = new ChatMessage(ChatRole.Assistant, aiReplyText);
        return new ChatResponse(chatMessage);
    }

    public IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(
        IEnumerable<ChatMessage> chatMessages,
        ChatOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        throw new NotSupportedException("Streaming is not supported by the eGovAI integration gateway.");
    }

    public object? GetService(Type serviceType, object? serviceKey = null)
    {
        return serviceType.IsInstanceOfType(this) ? this : null;
    }

    public void Dispose()
    {
        // Lifecycle managed by DI container
    }

    private static string ParseAiResponseText(string json)
    {
        try
        {
            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;

            if (root.TryGetProperty("data", out var dataProp))
            {
                return dataProp.GetString() ?? json;
            }
            if (root.TryGetProperty("content", out var contentProp))
            {
                return contentProp.GetString() ?? json;
            }
            if (root.TryGetProperty("response", out var respProp))
            {
                return respProp.GetString() ?? json;
            }
            if (root.TryGetProperty("text", out var textProp))
            {
                return textProp.GetString() ?? json;
            }
            if (root.TryGetProperty("generated_text", out var genProp))
            {
                return genProp.GetString() ?? json;
            }

            return json;
        }
        catch
        {
            return json;
        }
    }
}
