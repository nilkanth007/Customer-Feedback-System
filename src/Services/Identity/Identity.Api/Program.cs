using BuildingBlocks.Common.Hosting;
using Identity.Application;
using Identity.Infrastructure;

var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults("identity-api");
builder.Services.AddAuthRateLimiting(builder.Configuration.GetValue("RateLimiting:AuthPermitsPerMinute", 10));
builder.Services.AddIdentityApplication(builder.Configuration);
builder.Services.AddIdentityInfrastructure(builder.Configuration);

var app = builder.Build();

app.UseServiceDefaults(pipeline => pipeline.UseRateLimiter());
await app.Services.InitializeIdentityDatabaseAsync();
await app.RunAsync();
