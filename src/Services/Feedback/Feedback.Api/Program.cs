using BuildingBlocks.Common.Hosting;
using Feedback.Application;
using Feedback.Infrastructure;

var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults("feedback-api");
builder.Services.AddFeedbackApplication();
builder.Services.AddFeedbackInfrastructure(builder.Configuration);

var app = builder.Build();

app.UseServiceDefaults();
await app.Services.InitializeFeedbackDatabaseAsync();
await app.RunAsync();
