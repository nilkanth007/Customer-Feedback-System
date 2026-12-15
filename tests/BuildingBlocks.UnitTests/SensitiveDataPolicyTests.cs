using BuildingBlocks.Common.Logging;
using Serilog.Core;
using Serilog.Events;

namespace BuildingBlocks.UnitTests;

public class SensitiveDataPolicyTests
{
    private sealed record LoginAttempt(string Email, string Password, int Attempt);

    private sealed class Factory : ILogEventPropertyValueFactory
    {
        public LogEventPropertyValue CreatePropertyValue(object? value, bool destructureObjects = false) => new ScalarValue(value);
    }

    [Fact]
    public void Sensitive_properties_are_masked_when_destructured()
    {
        var policy = new SensitiveDataDestructuringPolicy();

        Assert.True(policy.TryDestructure(new LoginAttempt("a@b.com", "secret", 2), new Factory(), out var result));

        var structure = Assert.IsType<StructureValue>(result);
        Assert.Equal("***", ((ScalarValue)structure.Properties.Single(p => p.Name == "Password").Value).Value);
        Assert.Equal("***", ((ScalarValue)structure.Properties.Single(p => p.Name == "Email").Value).Value);
        Assert.Equal(2, ((ScalarValue)structure.Properties.Single(p => p.Name == "Attempt").Value).Value);
    }

    [Fact]
    public void Primitive_and_framework_values_are_not_handled()
    {
        var policy = new SensitiveDataDestructuringPolicy();

        Assert.False(policy.TryDestructure("text", new Factory(), out _));
        Assert.False(policy.TryDestructure(DateTime.UtcNow, new Factory(), out _));
        Assert.False(policy.TryDestructure(new List<int>(), new Factory(), out _));
    }
}
