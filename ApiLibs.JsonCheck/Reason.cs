using System;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using Newtonsoft.Json.Linq;

namespace ApiLibs.JsonChecks
{
    /// <summary>
    /// Why a member may differ between the old library and V4. This list is closed, and the check verifies that a
    /// difference really is of the declared kind.
    /// </summary>
    public sealed class Reason
    {
        /// <summary>An enum is written by name where the old library wrote its number.</summary>
        public static readonly Reason StringEnum = new(nameof(StringEnum));

        /// <summary>An enum became a string, because the vendor can add values.</summary>
        public static readonly Reason ExtensibleSet = new(nameof(ExtensibleSet));

        /// <summary>A DateTime or string with an offset on the wire became a DateTimeOffset.</summary>
        public static readonly Reason Instant = new(nameof(Instant));

        /// <summary>A number of seconds, milliseconds or microseconds since 1970 became a DateTimeOffset.</summary>
        public static readonly Reason UnixConverter = new(nameof(UnixConverter));

        /// <summary>A date without a time is written as yyyy-MM-dd, where the old library added a time or used a string.</summary>
        public static readonly Reason DateOnly = new(nameof(DateOnly));

        /// <summary>A null that the old library wrote is left out.</summary>
        public static readonly Reason NullOmitted = new(nameof(NullOmitted));

        /// <summary>The old library converted between numbers and strings, or dropped a fraction of zero, and V4 does not.</summary>
        public static readonly Reason StrictNumber = new(nameof(StrictNumber));

        /// <summary>
        /// An object, dynamic or JToken member got a real type, or was deleted because nothing reads it. A real type
        /// must keep something of the value, and may not change what it keeps.
        /// </summary>
        public static readonly Reason TypedObject = new(nameof(TypedObject));

        /// <summary>A deliberate change of any kind, explained in a GitHub issue or pull request.</summary>
        public static Reason BugFix(string link)
        {
            if (!Regex.IsMatch(link ?? "", @"^https://github\.com/[\w.-]+/[\w.-]+/(issues|pull)/\d+([/#?].*)?$"))
            {
                throw new ArgumentException($"A bug fix must link a GitHub issue or pull request, not \"{link}\"");
            }
            return new Reason($"BugFix({link})") { IsBugFix = true };
        }

        private readonly string name;

        private Reason(string name) => this.name = name;

        internal bool IsBugFix { get; private init; }

        public override string ToString() => name;

        /// <summary>Whether two values that were read differently differ in this way.</summary>
        /// <param name="wire">What the JSON says, or null for a member that is not on the wire.</param>
        internal bool ExplainsRead(object? old, object? @new, JToken? wire)
        {
            if (JsonTrees.IsNull(wire) && IsOtherDefault(old, @new))
            {
                return true;
            }
            if (this == ExtensibleSet)
            {
                return old is Enum && @new is string text && text == JsonTrees.Text(wire) && SameName(old, text);
            }
            if (this == Instant)
            {
                return @new is DateTimeOffset instant
                    && (wire == null || ParseInstant(JsonTrees.Text(wire)) == instant)
                    && (old is DateTime { Kind: not DateTimeKind.Unspecified } date ? date.ToUniversalTime() == instant.UtcDateTime : old is string s && ParseInstant(s) == instant);
            }
            if (this == UnixConverter)
            {
                return @new is DateTimeOffset instant && JsonTrees.Number(wire) is { } number && IsEpoch(number, instant)
                    && (old switch
                    {
                        DateTime date => date.ToUniversalTime() == instant.UtcDateTime,
                        DateTimeOffset date => date == instant,
                        not null when Members.IsNumeric(old.GetType()) => JsonTrees.Number(JToken.FromObject(old)) == number,
                        _ => false,
                    });
            }
            if (this == DateOnly)
            {
                return @new is DateTime date && date.TimeOfDay == TimeSpan.Zero && ParseDate(JsonTrees.Text(wire)) == date
                    && (old is string s ? ParseDate(s) == date : old is DateTimeOffset o && o.Date == date);
            }
            return IsBugFix;
        }

        /// <summary>Whether the JSON that was written differs in this way. Null means that the key is missing.</summary>
        internal bool ExplainsWrite(JToken? oldJson, JToken? newJson, object? old, object? @new, JToken? wire)
        {
            if (JsonTrees.IsNull(wire) && IsOtherDefault(old, @new))
            {
                return true;
            }
            if (this == StringEnum)
            {
                return old is Enum && @new is Enum && IsNumberOf(oldJson, old) && JsonTrees.Text(newJson) == Members.EnumName(@new);
            }
            if (this == ExtensibleSet)
            {
                return old is Enum && @new is string text && JsonTrees.Text(newJson) == text
                    && (IsNumberOf(oldJson, old) || JsonTrees.Text(oldJson) == Members.EnumName(old));
            }
            if (this == Instant)
            {
                return @new is DateTimeOffset instant && ParseInstant(JsonTrees.Text(oldJson)) == instant && ParseInstant(JsonTrees.Text(newJson)) == instant;
            }
            if (this == DateOnly)
            {
                return @new is DateTime && ParseDate(JsonTrees.Text(newJson)) is { } date
                    && DateTime.TryParse(JsonTrees.Text(oldJson), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var written) && written == date;
            }
            if (this == NullOmitted)
            {
                return oldJson?.Type == JTokenType.Null && newJson == null;
            }
            if (this == StrictNumber)
            {
                return IsQuotedNumber(oldJson, newJson) || IsQuotedNumber(newJson, oldJson);
            }
            return IsBugFix;
        }

        /// <summary>
        /// Without a value on the wire both members keep their default, and that differs when the type changed: 0 and
        /// 0001-01-01, or the first enum value and null.
        /// </summary>
        private bool IsOtherDefault(object? old, object? @new)
        {
            if (old is not ValueType || !old.Equals(Activator.CreateInstance(old.GetType())))
            {
                return false;
            }
            return this == ExtensibleSet ? old is Enum && @new == null
                : this == Instant ? old is DateTime && (@new == null || @new.Equals(default(DateTimeOffset)))
                : this == UnixConverter && (old is DateTime or DateTimeOffset || Members.IsNumeric(old.GetType())) && (@new == null || @new.Equals(default(DateTimeOffset)));
        }

        /// <summary>Whether it is right that V4 refuses a value that the old library read as <paramref name="oldType"/>.</summary>
        internal bool ExplainsNewFailure(JToken wire, Type oldType)
        {
            if (this == StrictNumber)
            {
                return Members.IsNumeric(oldType)
                    ? decimal.TryParse(JsonTrees.Text(wire), NumberStyles.Float, CultureInfo.InvariantCulture, out _)
                        || wire.Type == JTokenType.Float && JsonTrees.Number(wire) % 1 == 0
                    : oldType == typeof(string) && JsonTrees.IsNumber(wire);
            }
            return IsBugFix;
        }

        /// <summary>Whether it is right that V4 reads a value that the old library refused as <paramref name="oldType"/>.</summary>
        /// <param name="newJson">What V4 writes for it.</param>
        internal bool ExplainsOldFailure(JToken wire, Type oldType, JToken? newJson)
        {
            if (this == ExtensibleSet)
            {
                return oldType.IsEnum && (JsonTrees.IsNull(wire) ? JsonTrees.IsNull(newJson) : JsonTrees.Text(wire) is { } text && text == JsonTrees.Text(newJson));
            }
            return IsBugFix;
        }

        /// <summary>Whether a member can differ in this way at all, given its types.</summary>
        /// <param name="newType">Null when V4 has no such member.</param>
        internal bool FitsTypes(Type oldType, Type? newType)
        {
            if (this == TypedObject)
            {
                return IsUntyped(oldType) && !IsUntyped(newType);
            }
            return this == Instant || this == UnixConverter ? Members.LeafType(newType) == typeof(DateTimeOffset)
                : this != DateOnly || Members.LeafType(newType) == typeof(DateTime);
        }

        /// <summary>Everything in the first is in the second too. Keys may be missing, because a type skips what it does not know.</summary>
        internal static bool IsPartOf(JToken? part, JToken? whole)
        {
            if (JsonTrees.IsNull(part))
            {
                return true;
            }
            return (part, whole) switch
            {
                (_, null) => false,
                (JObject a, JObject b) => a.Properties().All(p => IsPartOf(p.Value, b[p.Name])),
                (JArray a, JArray b) => a.Count == b.Count && a.Zip(b).All(p => IsPartOf(p.First, p.Second)),
                _ => JsonTrees.SameValue(part!, whole) || ParseInstant(JsonTrees.Text(part)) is { } instant && instant == ParseInstant(JsonTrees.Text(whole)),
            };
        }

        private static bool IsUntyped(Type? type) => Members.LeafType(type) is { } leaf && (leaf == typeof(object) || typeof(JToken).IsAssignableFrom(leaf));

        private static bool SameName(object old, string text) => string.Equals(Members.EnumName(old), text, StringComparison.OrdinalIgnoreCase);

        private static bool IsNumberOf(JToken? json, object value) => JsonTrees.Number(json) == Convert.ToDecimal(value, CultureInfo.InvariantCulture);

        private static bool IsQuotedNumber(JToken? quoted, JToken? number) =>
            JsonTrees.Number(number) is { } n && decimal.TryParse(JsonTrees.Text(quoted), NumberStyles.Float, CultureInfo.InvariantCulture, out var q) && n == q;

        /// <summary>Null when there is no offset, because then the text does not say which instant it is.</summary>
        internal static DateTimeOffset? ParseInstant(string? text) =>
            text != null && Regex.IsMatch(text, @"T.*(Z|[+-]\d\d:\d\d)$") && DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.None, out var instant) ? instant : null;

        internal static DateTime? ParseDate(string? text) =>
            DateTime.TryParseExact(text, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date) ? date : null;

        /// <summary>
        /// The number must give the instant in one of the units. An instant outside 1980 to 2100 means the wrong unit
        /// was picked, except for zero, which APIs send for "never".
        /// </summary>
        private static bool IsEpoch(decimal number, DateTimeOffset instant)
        {
            decimal ticks = (instant - DateTimeOffset.UnixEpoch).Ticks;
            return new[] { TimeSpan.TicksPerSecond, TimeSpan.TicksPerMillisecond, TimeSpan.TicksPerMicrosecond }.Any(unit => Math.Abs(number * unit - ticks) < 1)
                && (number == 0 || instant.Year is >= 1980 and < 2100);
        }
    }
}
