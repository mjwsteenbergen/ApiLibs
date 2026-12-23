using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Serialization;
using ApiLibs.V4;
using Newtonsoft.Json;
using NUnit.Framework;
using NewtonsoftConverter = Newtonsoft.Json.JsonConverterAttribute;
using StjConverter = System.Text.Json.Serialization.JsonConverterAttribute;
using StjIgnore = System.Text.Json.Serialization.JsonIgnoreAttribute;

namespace ApiLibs.JsonChecks
{
    /// <summary>Proves that the check fails when it should. Without this, a passing port says nothing.</summary>
    public class JsonCheckTest
    {
        public enum OldKind { One, Two }

        [StjConverter(typeof(JsonStringEnumConverter))]
        public enum NewKind { One, Two }

        /// <summary>One member for each reason.</summary>
        public class Old
        {
            [JsonProperty("same")] public string? Same { get; set; }
            [JsonProperty("kind")] public OldKind Kind { get; set; }
            [JsonProperty("status")] public OldKind Status { get; set; }
            [JsonProperty("created")] public DateTime Created { get; set; }
            [JsonProperty("epoch")] public long Epoch { get; set; }
            [JsonProperty("day")] public DateTime Day { get; set; }
            [JsonProperty("cleared", NullValueHandling = NullValueHandling.Include)] public string? Cleared { get; set; }
            [JsonProperty("amount")] public int Amount { get; set; }
            [JsonProperty("extra")] public object? Extra { get; set; }
            [JsonProperty("children")] public List<OldChild>? Children { get; set; }
        }

        public class OldChild
        {
            [JsonProperty("id")] public int Id { get; set; }
            [JsonProperty("status")] public OldKind Status { get; set; }
        }

        public class New
        {
            [JsonPropertyName("same")] public string? Same { get; set; }
            [JsonPropertyName("kind")] public NewKind Kind { get; set; }
            [JsonPropertyName("status")] public string? Status { get; set; }
            [JsonPropertyName("created")] public DateTimeOffset Created { get; set; }
            [JsonPropertyName("epoch"), StjConverter(typeof(UnixSecondsConverter))] public DateTimeOffset Epoch { get; set; }
            [JsonPropertyName("day"), StjConverter(typeof(DateOnlyConverter))] public DateTime Day { get; set; }
            [JsonPropertyName("cleared")] public string? Cleared { get; set; }
            [JsonPropertyName("amount")] public int Amount { get; set; }
            [JsonPropertyName("extra")] public NewExtra? Extra { get; set; }
            [JsonPropertyName("children")] public List<NewChild>? Children { get; set; }
        }

        public class NewExtra
        {
            [JsonPropertyName("note")] public string? Note { get; set; }
        }

        public class NewChild
        {
            [JsonPropertyName("id")] public int Id { get; set; }
            [JsonPropertyName("status")] public string? Status { get; set; }
        }

        private const string Blob = """
            {"same":"x","kind":"Two","status":"Two","created":"2026-01-02T03:04:05+01:00","epoch":1700000000,"day":"2026-02-03","cleared":null,"amount":"5","extra":{"note":"n","unread":1},"children":[{"id":1,"status":"One"}]}
            """;

        private static readonly Dictionary<string, Reason> Right = new()
        {
            ["kind"] = Reason.StringEnum,
            ["status"] = Reason.ExtensibleSet,
            ["created"] = Reason.Instant,
            ["epoch"] = Reason.UnixConverter,
            ["day"] = Reason.DateOnly,
            ["cleared"] = Reason.NullOmitted,
            ["amount"] = Reason.StrictNumber,
            ["extra"] = Reason.TypedObject,
        };

        private static JsonCheck<Old, New> Check(Dictionary<string, Reason> reasons)
        {
            var check = new JsonCheck<Old, New>().Blob(Blob).Expect((OldChild c) => c.Status, Reason.ExtensibleSet);
            foreach (var (name, reason) in reasons)
            {
                check.Expect<Old>(name, reason);
            }
            return check;
        }

        private static string FailureOf<TOld, TNew>(JsonCheck<TOld, TNew> check) => Assert.Throws<JsonCheckException>(check.Run)!.Message;

        [Test]
        public void PassesWhenEveryDifferenceIsDeclaredRight() => Check(Right).Run();

        private static IEnumerable<string> Names => Right.Keys;

        [TestCaseSource(nameof(Names))]
        public void FailsOnAnUndeclaredDifference(string name)
        {
            var reasons = Right.Where(r => r.Key != name).ToDictionary(r => r.Key, r => r.Value);
            var message = FailureOf(Check(reasons));
            Assert.That(message, Does.Contain($"Old.{name} has no declared reason"));
            Assert.That(message.Split('\n').Skip(1), Has.All.Contain($"Old.{name}"), "only this member fails");
        }

        private static IEnumerable<TestCaseData> WrongReasons() =>
            from member in Right
            from wrong in Right.Values
            where wrong != member.Value
            select new TestCaseData(member.Key, wrong).SetName($"FailsOnAWrongReason({member.Key}, {wrong})");

        [TestCaseSource(nameof(WrongReasons))]
        public void FailsOnAWrongReason(string name, Reason wrong)
        {
            var message = FailureOf(Check(new Dictionary<string, Reason>(Right) { [name] = wrong }));
            Assert.That(message, Does.Contain($"{name} is declared as {wrong}"));
            Assert.That(message.Split('\n').Skip(1), Has.All.Contain($"Old.{name}"), "only this member fails");
        }

        [Test]
        public void FailsOnAnUndeclaredDifferenceInANestedClass()
        {
            var check = new JsonCheck<Old, New>().Blob(Blob);
            Right.ToList().ForEach(r => check.Expect<Old>(r.Key, r.Value));
            Assert.That(FailureOf(check), Does.Contain("OldChild.status has no declared reason"));
        }

        [Test]
        public void FailsOnAReasonThatIsNotNeeded()
        {
            Assert.That(FailureOf(Check(new Dictionary<string, Reason>(Right) { ["same"] = Reason.NullOmitted })),
                Does.Contain("Old.same is declared as NullOmitted, but no blob shows such a difference"));
        }

        [Test]
        public void ABugFixExplainsAnythingInItsMemberButNeedsALink()
        {
            var fix = Reason.BugFix("https://github.com/mjwsteenbergen/ApiLibs/issues/130");
            Check(new Dictionary<string, Reason>(Right) { ["epoch"] = fix, ["status"] = fix }).Run();
            foreach (var link in new[] { null, "", "because", "https://github.com/mjwsteenbergen/ApiLibs", "https://example.com/issues/1" })
            {
                Assert.Throws<ArgumentException>(() => Reason.BugFix(link!), link);
            }
        }

        public class OldSimple
        {
            [JsonProperty("value")] public string? Value { get; set; }
            [JsonProperty("list")] public List<int> List { get; set; } = new() { 1 };
        }

        public class OtherCase
        {
            [JsonPropertyName("Value")] public string? Value { get; set; }
            [JsonPropertyName("list")] public List<int>? List { get; set; }
        }

        [Test]
        public void FailsOnANameThatDiffersOnlyInCase() =>
            Assert.That(FailureOf(new JsonCheck<OldSimple, OtherCase>()), Does.Contain("OldSimple.value has no declared reason"));

        public class WithoutMember
        {
            [JsonPropertyName("list")] public List<int> List { get; set; } = new() { 1 };
        }

        [Test]
        public void FailsOnAMissingMember() =>
            Assert.That(FailureOf(new JsonCheck<OldSimple, WithoutMember>()), Does.Contain("OldSimple.value has no declared reason: V4 has no such member"));

        public class ReplacedList
        {
            [JsonPropertyName("value")] public string? Value { get; set; }
            [JsonPropertyName("list")] public List<int> List { get; set; } = new() { 1 };
        }

        /// <summary>Newtonsoft adds to a list that the constructor filled, System.Text.Json replaces it.</summary>
        [Test]
        public void FailsOnAListThatIsFilledDifferently() =>
            Assert.That(FailureOf(new JsonCheck<OldSimple, ReplacedList>()), Does.Contain("OldSimple.list has no declared reason: read as"));

        public class OldGetter
        {
            [JsonProperty("due")] public string? Due { get; set; }
            [Newtonsoft.Json.JsonIgnore] public int Length => Due?.Length ?? 0;
        }

        public class OtherGetter
        {
            [JsonPropertyName("due")] public string? Due { get; set; }
            [StjIgnore] public int Length => Due?.Length + 1 ?? 0;
        }

        [Test]
        public void FailsOnAGetterThatGivesSomethingElse() =>
            Assert.That(FailureOf(new JsonCheck<OldGetter, OtherGetter>()), Does.Contain("OldGetter.<Length> has no declared reason"));

        public class OldEpoch
        {
            [JsonProperty("at")] public long At { get; set; }
        }

        public class WrongUnit
        {
            [JsonPropertyName("at"), StjConverter(typeof(UnixMillisecondsConverter))] public DateTimeOffset At { get; set; }
        }

        /// <summary>The generator cannot know the unit, so this takes a real value.</summary>
        [Test]
        public void FailsOnTheWrongUnitForAnEpoch() =>
            Assert.That(FailureOf(new JsonCheck<OldEpoch, WrongUnit>().Blob("""{"at":1700000000}""").Expect(e => e.At, Reason.UnixConverter)), Does.Contain("OldEpoch.at is declared as UnixConverter, which this is not"));

        public class OldText
        {
            [JsonProperty("at")] public string? At { get; set; }
        }

        public class NewInstant
        {
            [JsonPropertyName("at")] public DateTimeOffset? At { get; set; }
        }

        [Test]
        public void AnInstantNeedsAnOffsetOnTheWire()
        {
            new JsonCheck<OldText, NewInstant>().Blob("""{"at":"2026-01-02T03:04:05Z"}""").Expect(e => e.At, Reason.Instant).Run();
            Assert.That(FailureOf(new JsonCheck<OldText, NewInstant>().Blob("""{"at":"2026-01-02T03:04:05"}""").Expect(e => e.At, Reason.Instant)),
                Does.Contain("OldText.at is declared as Instant, which this is not"));
        }

        public class OldNumbers
        {
            [JsonProperty("a")] public int A { get; set; }
            [JsonProperty("b")] public string? B { get; set; }
        }

        public class NewNumbers
        {
            [JsonPropertyName("a")] public int A { get; set; }
            [JsonPropertyName("B")] public string? B { get; set; }
        }

        [Test]
        public void AFailureOnOneMemberDoesNotHideTheNextDifference()
        {
            var check = new JsonCheck<OldNumbers, NewNumbers>().WithoutGeneratedBlobs().Blob("""{"a":"1","b":"text"}""").Expect(e => e.A, Reason.StrictNumber);
            var message = FailureOf(check);
            Assert.That(message, Does.Contain("OldNumbers.b has no declared reason").And.Not.Contain("OldNumbers.a"));
        }

        public abstract class OldPart { }

        public class TextPart : OldPart
        {
            [JsonProperty("text")] public string? Text { get; set; }
            [JsonProperty("kind")] public OldKind Kind { get; set; }
        }

        public class OldBody
        {
            [JsonProperty("parts")] public List<OldPart>? Parts { get; set; }
        }

        public static class Bodies
        {
            [JsonDerivedType(typeof(TextPart))]
            public abstract class Part { }

            public class TextPart : Part
            {
                [JsonPropertyName("text")] public string? Text { get; set; }
                [JsonPropertyName("kind")] public NewKind Kind { get; set; }
            }

            public class Body
            {
                [JsonPropertyName("parts")] public List<Part>? Parts { get; set; }
            }
        }

        /// <summary>Neither library can read a list of an abstract class, so reading it proves nothing.</summary>
        [Test]
        public void ARequestBodyWithAbstractMembersIsCheckedByWritingIt()
        {
            JsonCheck<OldBody, Bodies.Body> Body() => new JsonCheck<OldBody, Bodies.Body>().Customize(f => f.Map<OldPart, TextPart>());
            Body().Expect((TextPart p) => p.Kind, Reason.StringEnum).Run();
            Assert.That(FailureOf(Body()), Does.Contain("TextPart.kind has no declared reason: written as"));
        }

        [Test]
        public void FailsOnABlobThatNeitherLibraryCanRead() =>
            Assert.That(FailureOf(new JsonCheck<OldBody, Bodies.Body>().WithoutGeneratedBlobs().Blob("""{"parts":[{"text":"a"}]}""")), Does.Contain("neither library can read this blob"));

        [Test]
        public void FailsWithoutAnyBlob() => Assert.Throws<JsonCheckException>(new JsonCheck<Old, New>().WithoutGeneratedBlobs().Run);

        public class ThrowingConverter : Newtonsoft.Json.JsonConverter<string>
        {
            public override string ReadJson(JsonReader reader, Type objectType, string? existingValue, bool hasExistingValue, Newtonsoft.Json.JsonSerializer serializer) =>
                (string?)reader.Value is "bad" ? throw new FormatException("a bug") : (string)reader.Value!;

            public override void WriteJson(JsonWriter writer, string? value, Newtonsoft.Json.JsonSerializer serializer) => writer.WriteValue(value);
        }

        public class OldBuggy
        {
            [JsonProperty("at"), NewtonsoftConverter(typeof(ThrowingConverter))] public string? At { get; set; }
        }

        public class NewText
        {
            [JsonPropertyName("at")] public string? At { get; set; }
        }

        [Test]
        public void AnOldFailureWithoutAPlaceNeedsItsOwnLink()
        {
            JsonCheck<OldBuggy, NewText> Buggy() => new JsonCheck<OldBuggy, NewText>().Blob("""{"at":"bad"}""");
            Assert.That(FailureOf(Buggy()), Does.Contain("only V4 can read this"));
            Buggy().ExpectOldFailure("https://github.com/mjwsteenbergen/ApiLibs/issues/130").Run();
        }

        [Test]
        public void DeclaringAMemberThatDoesNotExistIsAnError()
        {
            Assert.Throws<ArgumentException>(() => new JsonCheck<Old, New>().Expect(o => o.Same!.Length, Reason.StringEnum));
            Assert.Throws<ArgumentException>(() => new JsonCheck<Old, New>().Expect(o => o.Kind, Reason.StringEnum).Expect(o => o.Kind, Reason.StringEnum));
        }

        public class EmptyExtra { }

        public class NewWithEmptyExtra : New
        {
            [JsonPropertyName("extra")] public new EmptyExtra? Extra { get; set; }
        }

        [Test]
        public void ATypeThatKeepsNothingIsNotATypedObject()
        {
            var check = new JsonCheck<Old, NewWithEmptyExtra>().Blob(Blob).Expect((OldChild c) => c.Status, Reason.ExtensibleSet);
            Right.ToList().ForEach(r => check.Expect<Old>(r.Key, r.Value));
            Assert.That(FailureOf(check), Does.Contain("Old.extra is declared as TypedObject, but no blob shows such a difference, or V4 keeps nothing"));
        }

        /// <summary>Bugs of the old library: it fails on the whole blob. A port that reads these uses ExpectOldFailure.</summary>
        private static readonly string[] OldLibraryFailsOn =
        {
            "date property with a time (Newtonsoft's DateTimeConverter throws)", "relation values as an array", "unknown property type", "unknown block type",
        };

        private static IEnumerable<TestCaseData> HandWritten() =>
            HandWrittenBlobs.All.Select(b => new TestCaseData(b.type, b.name, b.json).SetName($"HandWrittenBlobStillFitsTheOldLibrary({b.type.Name}, {b.name})"));

        [TestCaseSource(nameof(HandWritten))]
        public void HandWrittenBlobStillFitsTheOldLibrary(Type type, string name, string json)
        {
            if (OldLibraryFailsOn.Contains(name))
            {
                Assert.That(() => JsonConvert.DeserializeObject(json, type), Throws.Exception);
            }
            else
            {
                Assert.That(JsonConvert.DeserializeObject(json, type), Is.Not.Null);
            }
        }
    }
}
