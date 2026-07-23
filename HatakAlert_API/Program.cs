using System.ClientModel;
using OpenAI;
using Microsoft.Extensions.AI;
using HatakAlert_API.Configuration;
using HatakAlert_API.Data;
using HatakAlert_API.Agents.Orchestrator;
using HatakAlert_API.Agents.SubAgents;
using HatakAlert_API.Agents;
using HatakAlert_API.Services;
using HatakAlert_API.Models;
using Microsoft.AspNetCore.Identity;

var builder = WebApplication.CreateBuilder(args);

// 1. ADD SERVICES TO CONTAINER
builder.Services.AddControllers();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();
builder.Services.AddHttpClient();
builder.Services.AddHttpClient<ILtoVehicleClient, LtoVehicleClient>(client =>
{
    var baseUrl = builder.Configuration["MockLto:BaseUrl"] ?? "https://mocklto-api.onrender.com/";
    client.BaseAddress = new Uri(baseUrl.TrimEnd('/') + "/");
    client.Timeout = TimeSpan.FromSeconds(15);
});
builder.Services.AddHttpClient<IEGovPayClient, EGovPayClient>();
builder.Services.AddHttpClient<IEVerifyClient, EVerifyClient>((services, client) =>
{
    var config = services.GetRequiredService<IApplicationConfig>();
    client.BaseAddress = new Uri(config.EVerifyBaseUrl.TrimEnd('/') + "/");
    client.Timeout = TimeSpan.FromSeconds(30);
});
builder.Services.AddSingleton<ICitizenSessionStore, CitizenSessionStore>();
builder.Services.AddScoped<ICitizenAccountRepository, CitizenAccountRepository>();
builder.Services.AddScoped<ICitizenAuthService, CitizenAuthService>();
builder.Services.AddSingleton<IPasswordHasher<CitizenAccount>, PasswordHasher<CitizenAccount>>();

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

if (app.Environment.IsProduction())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseHttpsRedirection();
app.UseStaticFiles();
app.Use(async (context, next) =>
{
    if (context.Request.Path.StartsWithSegments("/api/mobile"))
    {
        var authorization = context.Request.Headers.Authorization.ToString();
        var token = authorization.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase)
            ? authorization[7..].Trim()
            : string.Empty;
        var session = context.RequestServices.GetRequiredService<ICitizenSessionStore>().Get(token);
        if (session is null)
        {
            context.Response.StatusCode = StatusCodes.Status401Unauthorized;
            await context.Response.WriteAsJsonAsync(new { message = "Please log in again." });
            return;
        }
        context.Items[nameof(CitizenSession)] = session;
    }
    await next();
});
app.UseAuthorization();
app.MapControllers();
app.MapGet("/health", () => Results.Ok(new { status = "healthy" }))
    .ExcludeFromDescription();

app.Run();
