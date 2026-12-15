using System.Text.Json;
using System.Text.Json.Serialization;

namespace BuildingBlocks.Common.Http;

/// <summary>
/// All timestamps in this system are stored in UTC. SQL Server returns them with
/// <see cref="DateTimeKind.Unspecified"/>, so this converter makes sure every <see cref="DateTime"/>
/// is written to JSON in ISO-8601 UTC form (with a trailing <c>Z</c>).
/// </summary>
public sealed class UtcDateTimeJsonConverter : JsonConverter<DateTime>
{
    public override DateTime Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        var value = reader.GetDateTime();
        return value.Kind switch
        {
            DateTimeKind.Local => value.ToUniversalTime(),
            DateTimeKind.Unspecified => DateTime.SpecifyKind(value, DateTimeKind.Utc),
            _ => value,
        };
    }

    public override void Write(Utf8JsonWriter writer, DateTime value, JsonSerializerOptions options)
    {
        var utc = value.Kind switch
        {
            DateTimeKind.Local => value.ToUniversalTime(),
            DateTimeKind.Unspecified => DateTime.SpecifyKind(value, DateTimeKind.Utc),
            _ => value,
        };
        writer.WriteStringValue(utc);
    }
}
