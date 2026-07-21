using System.ClientModel;
using OpenAI;
using Microsoft.Extensions.AI;
using HatakAlert_API.Configuration;
using HatakAlert_API.Data;
using HatakAlert_API.Agents.Orchestrator;
using HatakAlert_API.Agents.SubAgents;
using HatakAlert_API.Agents;
using HatakAlert_API.Services;

var builder = WebApplication.CreateBuilder(args);

// 1. ADD SERVICES TO CONTAINER
builder.Services.AddControllers();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();
builder.Services.AddHttpClient();
builder.Services.AddHttpClient<IEGovPayClient, EGovPayClient>();

// Register strongly-typed app settings config
builder.Services.AddSingleton<IApplicationConfig, ApplicationConfig>();

// Register SQL Server Stored Procedure Executor
builder.Services.AddSingleton<ISqlStoredProcedureExecutor, SqlStoredProcedureExecutor>();

// 2. CONFIGURE MICROSOFT AGENTS FRAMEWORK (MAF) & OPENAI
builder.Services.AddSingleton(sp =>
{
    var config = sp.GetRequiredService<IApplicationConfig>();
    var options = new OpenAIClientOptions();
    if (!string.IsNullOrWhiteSpace(config.OpenAiBaseUrl))
    {
        options.Endpoint = new Uri(config.OpenAiBaseUrl);
    }
    return new OpenAIClient(new ApiKeyCredential(config.OpenAiApiKey), options);
});

builder.Services.AddChatClient(sp =>
{
    var config = sp.GetRequiredService<IApplicationConfig>();
    var httpClientFactory = sp.GetRequiredService<IHttpClientFactory>();
    var httpClient = httpClientFactory.CreateClient();

    // Use EGovAiChatClient if a custom base URL is configured
    if (!string.IsNullOrWhiteSpace(config.OpenAiBaseUrl) && 
        !config.OpenAiBaseUrl.Contains("api.openai.com", StringComparison.OrdinalIgnoreCase))
    {
        return new EGovAiChatClient(httpClient, config);
    }

    var openAiClient = sp.GetRequiredService<OpenAIClient>();
    return openAiClient.GetChatClient(config.OpenAiModel).AsIChatClient();
})
.UseFunctionInvocation();

// Register MAF Specialist Subagents
builder.Services.AddSingleton<TowingSubAgent>();
builder.Services.AddSingleton<LookupSubAgent>();
builder.Services.AddSingleton<KnowledgeSubAgent>();

// Register HatakOrchestrator Coordinator
builder.Services.AddSingleton<HatakOrchestrator>();

// 3. BUILD APPLICATION
var app = builder.Build();

// Configure the HTTP request pipeline.
if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseHttpsRedirection();
app.UseAuthorization();
app.MapControllers();

app.Run();
