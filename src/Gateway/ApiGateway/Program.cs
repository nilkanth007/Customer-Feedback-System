using ApiGateway;
using ApiGateway.GraphQL;
using BuildingBlocks.Common.Configuration;
using BuildingBlocks.Common.ErrorHandling;
using BuildingBlocks.Common.Hosting;
using BuildingBlocks.Common.Http;
using BuildingBlocks.Common.Logging;
using BuildingBlocks.Common.Security;

var builder = WebApplication.CreateBuilder(args);

builder.Configuration.DecryptEncryptedValues();
builder.AddStructuredLogging("api-gateway");
builder.WebHost.ConfigureKestrel(kestrel =>
{
    kestrel.AddServerHeader = false;
    kestrel.Limits.MaxRequestBodySize = 1_048_576;
});

builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddTrustedProxyForwarding();
builder.Services.AddProblemDetails(options =>
    options.CustomizeProblemDetails = context => ProblemDetailsFactoryHelper.Enrich(context.ProblemDetails, context.HttpContext));
builder.Services.AddExceptionHandler<GlobalExceptionHandler>();
builder.Services.AddJwtAuthentication(builder.Configuration);
builder.Services.AddSpaCors(builder.Configuration);
builder.Services.AddGatewayRateLimiting(builder.Configuration);
builder.Services.AddDownstreamHealthChecks(builder.Configuration);
builder.Services.AddReverseProxy().LoadFromConfig(builder.Configuration.GetSection("ReverseProxy"));
builder.Services.AddReportingGraphQL();

var app = builder.Build();

app.UseForwardedHeaders();
app.UseMiddleware<CorrelationIdMiddleware>();
app.UseStructuredRequestLogging();
app.UseExceptionHandler();
if (!app.Environment.IsDevelopment())
{
    app.UseHsts();
}

app.UseMiddleware<SecurityHeadersMiddleware>();
app.UseCors(GatewayExtensions.SpaCorsPolicy);
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();

app.MapHealthEndpoints();
app.MapReverseProxy();

// Read-only GraphQL API for other systems; a login token is required (see GraphQL/Query.cs).
app.MapGraphQL(GraphQLExtensions.Path).RequireAuthorization();

await app.RunAsync();
