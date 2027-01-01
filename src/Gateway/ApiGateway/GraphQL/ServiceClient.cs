using System.Net;
using System.Text.Json;
using System.Text.Json.Serialization;
using BuildingBlocks.Common.Http;
using HotChocolate;

namespace ApiGateway.GraphQL;

/// <summary>
/// Reads data for the GraphQL API from the services' REST endpoints. The caller's login token and correlation id
/// are passed on, so each service still applies its own role checks. Service addresses come from the same
/// <c>ReverseProxy:Clusters</c> settings the gateway uses for routing.
/// </summary>
public sealed class ServiceClient
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };

    private readonly HttpClient _http;
    private readonly IHttpContextAccessor _context;
    private readonly IConfiguration _configuration;

    public ServiceClient(HttpClient http, IHttpContextAccessor context, IConfiguration configuration)
    {
        _http = http;
        _context = context;
        _configuration = configuration;
    }

    public async Task<T> GetAsync<T>(string cluster, string pathAndQuery, CancellationToken cancellationToken)
    {
        var address = _configuration[$"ReverseProxy:Clusters:{cluster}:Destinations:d1:Address"];
        if (string.IsNullOrWhiteSpace(address))
        {
            throw Error($"The gateway has no address for the {cluster} service.", "SERVICE_UNAVAILABLE");
        }

        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri(new Uri(address), pathAndQuery));
        var incoming = _context.HttpContext?.Request.Headers;
        if (incoming is not null)
        {
            request.Headers.TryAddWithoutValidation("Authorization", incoming.Authorization.ToString());
            request.Headers.TryAddWithoutValidation(CorrelationIdMiddleware.HeaderName, incoming[CorrelationIdMiddleware.HeaderName].ToString());
        }

        HttpResponseMessage response;
        try
        {
            response = await _http.SendAsync(request, cancellationToken);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException && !cancellationToken.IsCancellationRequested)
        {
            throw Error($"The {cluster} service is not reachable.", "SERVICE_UNAVAILABLE");
        }

        using (response)
        {
            switch (response.StatusCode)
            {
                case HttpStatusCode.Unauthorized:
                    throw Error("A valid login token is required.", "AUTH_NOT_AUTHENTICATED");
                case HttpStatusCode.Forbidden:
                    throw Error("Your role may not read this data (a StoreManager or Admin login is needed).", "FORBIDDEN");
                case HttpStatusCode.BadRequest:
                    throw Error(await ProblemDetailAsync(response, cancellationToken) ?? "The request was not valid.", "BAD_REQUEST");
                case >= HttpStatusCode.BadRequest:
                    throw Error($"The {cluster} service answered {(int)response.StatusCode}.", "SERVICE_ERROR");
            }

            return (await response.Content.ReadFromJsonAsync<T>(Json, cancellationToken))!;
        }
    }

    internal static GraphQLException Error(string message, string code) =>
        new(ErrorBuilder.New().SetMessage(message).SetCode(code).Build());

    private static async Task<string?> ProblemDetailAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        try
        {
            using var document = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync(cancellationToken), cancellationToken: cancellationToken);
            return document.RootElement.TryGetProperty("detail", out var detail) ? detail.GetString() : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
