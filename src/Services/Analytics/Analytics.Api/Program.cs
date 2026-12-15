using Analytics.Application;
using Analytics.Infrastructure;
using BuildingBlocks.Common.Hosting;

var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults("analytics-api");
builder.Services.AddAnalyticsApplication(builder.Configuration);
builder.Services.AddAnalyticsInfrastructure(builder.Configuration);

var app = builder.Build();

app.UseServiceDefaults();
await app.Services.InitializeAnalyticsDatabaseAsync();
await app.RunAsync();
