using System;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace ApiLibs.V4
{
    /// <summary>Seconds since 1970, whole or fractional.</summary>
    public sealed class UnixSecondsConverter : JsonConverter<DateTimeOffset>
    {
        public override DateTimeOffset Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            if (reader.TokenType == JsonTokenType.Number && reader.TryGetDecimal(out var seconds))
            {
                return UnixTime.From(seconds, TimeSpan.TicksPerSecond);
            }
            throw new JsonException();
        }

        public override void Write(Utf8JsonWriter writer, DateTimeOffset value, JsonSerializerOptions options)
        {
            var ticks = UnixTime.ToTicks(value);
            if (ticks % TimeSpan.TicksPerSecond == 0)
            {
                writer.WriteNumberValue(ticks / TimeSpan.TicksPerSecond);
            }
            else
            {
                writer.WriteNumberValue((decimal)ticks / TimeSpan.TicksPerSecond);
            }
        }
    }

    /// <summary>Whole milliseconds since 1970.</summary>
    public sealed class UnixMillisecondsConverter : JsonConverter<DateTimeOffset>
    {
        public override DateTimeOffset Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            if (reader.TokenType == JsonTokenType.Number && reader.TryGetInt64(out var milliseconds))
            {
                return UnixTime.From(milliseconds, TimeSpan.TicksPerMillisecond);
            }
            throw new JsonException();
        }

        public override void Write(Utf8JsonWriter writer, DateTimeOffset value, JsonSerializerOptions options) => writer.WriteNumberValue(value.ToUnixTimeMilliseconds());
    }

    /// <summary>A date without a time, as yyyy-MM-dd.</summary>
    public sealed class DateOnlyConverter : JsonConverter<DateTime>
    {
        private const string Format = "yyyy-MM-dd";

        public override DateTime Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            if (reader.TokenType == JsonTokenType.String && DateTime.TryParseExact(reader.GetString(), Format, CultureInfo.InvariantCulture, DateTimeStyles.None, out var date))
            {
                return date;
            }
            throw new JsonException();
        }

        public override void Write(Utf8JsonWriter writer, DateTime value, JsonSerializerOptions options) => writer.WriteStringValue(value.ToString(Format, CultureInfo.InvariantCulture));
    }

    internal static class UnixTime
    {
        private static readonly DateTimeOffset Epoch = new(1970, 1, 1, 0, 0, 0, TimeSpan.Zero);

        public static long ToTicks(DateTimeOffset value) => (value - Epoch).Ticks;

        /// <summary>Throws a JsonException, which gets the JSON path, when the instant does not fit a DateTimeOffset.</summary>
        public static DateTimeOffset From(decimal value, long ticksPerUnit)
        {
            if (value < (decimal)ToTicks(DateTimeOffset.MinValue) / ticksPerUnit || value > (decimal)ToTicks(DateTimeOffset.MaxValue) / ticksPerUnit)
            {
                throw new JsonException();
            }
            return Epoch.AddTicks((long)Math.Round(value * ticksPerUnit));
        }
    }
}
