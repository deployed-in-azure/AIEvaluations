using System.Text.Json.Serialization;
using Azure.AI.ContentSafety;
using Azure.AI.TextAnalytics;
using Azure.Core;
using Azure.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Azure.Functions.Worker;
using Microsoft.Azure.Functions.Worker.Builder;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.ApplicationInsights;

var builder = FunctionsApplication.CreateBuilder(args);

builder.ConfigureFunctionsWebApplication();

builder.Services.Configure<JsonOptions>(options =>
    options.JsonSerializerOptions.DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull);

builder.Services
    .AddApplicationInsightsTelemetryWorkerService()
    .ConfigureFunctionsApplicationInsights();

builder.Logging.AddFilter<ApplicationInsightsLoggerProvider>(null, LogLevel.Information);

var aiServicesEndpoint = new Uri(Environment.GetEnvironmentVariable("FOUNDRY_AI_SERVICES_ENDPOINT")!);

var credential = new DefaultAzureCredential();
builder.Services.AddSingleton<TokenCredential>(credential);
builder.Services.AddSingleton(new HttpClient { BaseAddress = aiServicesEndpoint });
builder.Services.AddSingleton(new TextAnalyticsClient(aiServicesEndpoint, credential));
builder.Services.AddSingleton(new ContentSafetyClient(aiServicesEndpoint, credential));

builder.Build().Run();
