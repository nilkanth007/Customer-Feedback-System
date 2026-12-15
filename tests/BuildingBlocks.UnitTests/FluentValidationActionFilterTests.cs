using BuildingBlocks.Common.Exceptions;
using BuildingBlocks.Common.Validation;
using FluentValidation;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace BuildingBlocks.UnitTests;

public class FluentValidationActionFilterTests
{
    public sealed record SampleRequest(string Name);

    private sealed class SampleValidator : AbstractValidator<SampleRequest>
    {
        public SampleValidator() => RuleFor(x => x.Name).NotEmpty();
    }

    private static ActionExecutingContext CreateContext(object argument)
    {
        var services = new ServiceCollection().AddSingleton<IValidator<SampleRequest>, SampleValidator>().BuildServiceProvider();
        var httpContext = new DefaultHttpContext { RequestServices = services };
        var actionContext = new ActionContext(httpContext, new RouteData(), new ActionDescriptor());
        return new ActionExecutingContext(actionContext, [], new Dictionary<string, object?> { ["request"] = argument, ["id"] = 5 }, controller: new object());
    }

    [Fact]
    public async Task Invalid_argument_throws_validation_exception()
    {
        var filter = new FluentValidationActionFilter();

        var exception = await Assert.ThrowsAsync<RequestValidationException>(() =>
            filter.OnActionExecutionAsync(CreateContext(new SampleRequest("")), () => throw new InvalidOperationException("should not run")));

        Assert.Contains("Name", exception.Errors.Keys);
    }

    [Fact]
    public async Task Valid_argument_executes_action()
    {
        var filter = new FluentValidationActionFilter();
        var executed = false;
        var context = CreateContext(new SampleRequest("ok"));

        await filter.OnActionExecutionAsync(context, () =>
        {
            executed = true;
            return Task.FromResult(new ActionExecutedContext(context, [], controller: new object()));
        });

        Assert.True(executed);
    }
}
