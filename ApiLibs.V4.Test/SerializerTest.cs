using System;
using System.Text.Json;
using System.Text.Json.Serialization;
using NUnit.Framework;

namespace ApiLibs.V4.Test
{
    [Category("NoInternet")]
    public class SerializerTest
    {
        private class Model
        {
            [JsonPropertyName("count")]
            public int Count { get; set; }

            [JsonPropertyName("name")]
            public string Name { get; set; }

            [JsonPropertyName("cleared"), JsonIgnore(Condition = JsonIgnoreCondition.Never)]
            public string Cleared { get; set; }
        }

        private class Dates
        {
            [JsonPropertyName("s"), JsonConverter(typeof(UnixSecondsConverter))]
            public DateTimeOffset Seconds { get; set; }

            [JsonPropertyName("n"), JsonConverter(typeof(UnixSecondsConverter))]
            public DateTimeOffset? Nullable { get; set; }

            [JsonPropertyName("ms"), JsonConverter(typeof(UnixMillisecondsConverter))]
            public DateTimeOffset Milliseconds { get; set; }

            [JsonPropertyName("d"), JsonConverter(typeof(DateOnlyConverter))]
            public DateTime Date { get; set; }
        }

        private readonly SystemJsonSerializer serializer = new();

        [Test]
        public void NullsAreLeftOutUnlessTheMemberSaysOtherwise()
        {
            Assert.That(serializer.Serialize(new Model { Count = 1 }), Is.EqualTo("""{"count":1,"cleared":null}"""));
        }

        [Test]
        public void ReadingIsStrictAndSkipsUnknownKeys()
        {
            Assert.That(serializer.Deserialize<Model>("""{"Count":1,"unknown":[{}]}""").Count, Is.EqualTo(0));
            Assert.Throws<JsonException>(() => serializer.Deserialize<Model>("""{"count":"1"}"""));
        }

        [Test]
        public void OwnOptionsAreUsedAndLocked()
        {
            var options = new JsonSerializerOptions { NumberHandling = JsonNumberHandling.AllowReadingFromString };
            Assert.That(new SystemJsonSerializer(options).Deserialize<Model>("""{"count":"1"}""").Count, Is.EqualTo(1));
            Assert.That(options.IsReadOnly);
        }

        [TestCase("""{"s":1700000000,"n":null,"ms":1700000000123,"d":"2026-02-03"}""", """{"s":1700000000,"ms":1700000000123,"d":"2026-02-03"}""")]
        [TestCase("""{"s":1700000000.25,"n":-1.5,"ms":-1,"d":"0001-01-01"}""", """{"s":1700000000.25,"n":-1.5,"ms":-1,"d":"0001-01-01"}""")]
        [TestCase("""{"s":1700000000.0,"n":1.7e9,"ms":0,"d":"2026-02-03"}""", """{"s":1700000000,"n":1700000000,"ms":0,"d":"2026-02-03"}""")]
        public void DatesRoundTrip(string json, string written)
        {
            Assert.That(serializer.Serialize(serializer.Deserialize<Dates>(json)), Is.EqualTo(written));
        }

        [Test]
        public void DatesAreReadAsTheRightInstant()
        {
            var dates = serializer.Deserialize<Dates>("""{"s":1700000000.25,"ms":1700000000123,"d":"2026-02-03"}""");
            Assert.That(dates.Seconds, Is.EqualTo(new DateTimeOffset(2023, 11, 14, 22, 13, 20, 250, TimeSpan.Zero)));
            Assert.That(dates.Milliseconds, Is.EqualTo(new DateTimeOffset(2023, 11, 14, 22, 13, 20, 123, TimeSpan.Zero)));
            Assert.That(dates.Date, Is.EqualTo(new DateTime(2026, 2, 3)));
            Assert.That(dates.Date.Kind, Is.EqualTo(DateTimeKind.Unspecified));
        }

        [TestCase("""{"s":"1700000000"}""", "$.s")]
        [TestCase("""{"s":1e20}""", "$.s")]
        [TestCase("""{"s":1e28}""", "$.s")]
        [TestCase("""{"ms":1.5}""", "$.ms")]
        [TestCase("""{"ms":9000000000000000000}""", "$.ms")]
        [TestCase("""{"d":"2026-02-03T00:00:00"}""", "$.d")]
        [TestCase("""{"d":20260203}""", "$.d")]
        public void AnythingElseFailsWithItsPath(string json, string path)
        {
            Assert.That(Assert.Throws<JsonException>(() => serializer.Deserialize<Dates>(json)).Path, Is.EqualTo(path));
        }
    }
}
