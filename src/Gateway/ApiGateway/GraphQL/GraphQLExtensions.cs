namespace ApiGateway.GraphQL;

public static class GraphQLExtensions
{
    public const string Path = "/api/graphql";

    /// <summary>Registers the read-only reporting GraphQL API (HotChocolate) and the client it reads the services with.</summary>
    public static IServiceCollection AddReportingGraphQL(this IServiceCollection services)
    {
        services.AddHttpContextAccessor();
        services.AddHttpClient<ServiceClient>(client => client.Timeout = TimeSpan.FromSeconds(15));
        services.AddGraphQLServer()
            .AddQueryType<Query>()
            .ModifyRequestOptions(options => options.IncludeExceptionDetails = false);
        return services;
    }
}
