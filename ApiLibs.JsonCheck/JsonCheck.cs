using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Linq.Expressions;
using System.Text.Json;
using ApiLibs.V4;
using AutoFixture;
using Newtonsoft.Json;
using Newtonsoft.Json.Converters;
using Newtonsoft.Json.Linq;
using JsonException = System.Text.Json.JsonException;

namespace ApiLibs.JsonChecks
{
    public class JsonCheckException : Exception
    {
        public JsonCheckException(string message) : base(message) { }
    }

    /// <summary>
    /// Checks that a V4 type reads and writes JSON like the old type. Each blob is read by both and the objects are
    /// compared; then both write it back and the JSON is compared. Every difference needs a declared reason:
    /// <code>
    /// new JsonCheck&lt;ApiLibs.X.Event, ApiLibs.V4.X.Event&gt;()
    ///     .Expect(e => e.Created, Reason.Instant)
    ///     .Expect((ApiLibs.X.Attendee a) => a.Status, Reason.ExtensibleSet)
    ///     .Run();
    /// </code>
    /// The blobs are generated from the old type, plus the ones in <see cref="HandWrittenBlobs"/> and from
    /// <see cref="Blob"/>, each with nulls, missing keys, empty arrays and unknown keys.
    /// </summary>
    public sealed class JsonCheck<TOld, TNew>
    {
        private const int Seeds = 3;

        // Bodies are written like the old transport does.
        private static readonly JsonSerializerSettings OldWriteSettings = new() { NullValueHandling = NullValueHandling.Ignore };

        private readonly List<Declaration> declarations = new();
        private readonly List<(string name, string json)> blobs = HandWrittenBlobs.Of(typeof(TOld)).ToList();
        private readonly List<Action<Fixture>> customizations = new();
        private readonly Failures failures = new();
        private readonly ISerializer serializer;
        private bool generate = true;
        private Declaration? oldFailure;

        /// <param name="serializer">The serializer of the service. By default, the one services get by default.</param>
        public JsonCheck(ISerializer? serializer = null) => this.serializer = serializer ?? new SystemJsonSerializer();

        private sealed class Declaration
        {
            public required Type Owner { get; init; }
            public required string Name { get; init; }
            public required Reason Reason { get; init; }
            public bool Used { get; set; }

            public override string ToString() => $"{Owner.Name}.{Name}";
        }

        /// <summary>Declares why a member of <typeparamref name="TOld"/> differs.</summary>
        public JsonCheck<TOld, TNew> Expect(Expression<Func<TOld, object?>> member, Reason reason) => Expect<TOld>(member, reason);

        /// <summary>Declares why a member of a class inside <typeparamref name="TOld"/> differs: <c>Expect((Attendee a) => a.Status, ...)</c>.</summary>
        public JsonCheck<TOld, TNew> Expect<TOwner>(Expression<Func<TOwner, object?>> member, Reason reason)
        {
            var body = member.Body is UnaryExpression { NodeType: ExpressionType.Convert } convert ? convert.Operand : member.Body;
            if (body is not MemberExpression { Expression: ParameterExpression } access)
            {
                throw new ArgumentException($"{member} is not a member of {typeof(TOwner).Name}");
            }
            var name = Members.Old(typeof(TOwner)).FirstOrDefault(m => m.ClrName == access.Member.Name)?.Name
                ?? throw new ArgumentException($"{typeof(TOwner).Name}.{access.Member.Name} is not read or written");
            return Expect<TOwner>(name, reason);
        }

        /// <summary>Declares why a key differs that is private or missing in the old class.</summary>
        public JsonCheck<TOld, TNew> Expect<TOwner>(string wireName, Reason reason)
        {
            if (declarations.Any(d => d.Owner == typeof(TOwner) && d.Name == wireName && (d.Reason == reason || d.Reason.IsBugFix || reason.IsBugFix)))
            {
                throw new ArgumentException($"{typeof(TOwner).Name}.{wireName} is declared twice");
            }
            declarations.Add(new Declaration { Owner = typeof(TOwner), Name = wireName, Reason = reason });
            return this;
        }

        /// <summary>
        /// Accepts that the old library fails on some blobs where V4 does not, without saying on which member, as with
        /// a bug in one of its converters.
        /// </summary>
        public JsonCheck<TOld, TNew> ExpectOldFailure(string link)
        {
            oldFailure = new Declaration { Owner = typeof(TOld), Name = "(any)", Reason = Reason.BugFix(link) };
            return this;
        }

        /// <summary>Adds a hand-written blob.</summary>
        public JsonCheck<TOld, TNew> Blob(string json, string name = "hand-written")
        {
            blobs.Add((name, json));
            return this;
        }

        /// <summary>Changes how old objects are generated, for example with <c>f.Map&lt;Abstract, Concrete&gt;()</c>.</summary>
        public JsonCheck<TOld, TNew> Customize(Action<Fixture> customize)
        {
            customizations.Add(customize);
            return this;
        }

        /// <summary>Only for types that the generator cannot make sensibly. They need hand-written blobs.</summary>
        public JsonCheck<TOld, TNew> WithoutGeneratedBlobs()
        {
            generate = false;
            return this;
        }

        /// <exception cref="JsonCheckException">A difference has no declared reason, or a declared reason is wrong or not needed.</exception>
        public void Run()
        {
            if (!generate && blobs.Count == 0)
            {
                throw new JsonCheckException($"There is nothing to check {typeof(TOld).Name} with: add a hand-written blob");
            }

            foreach (var (name, json) in blobs)
            {
                CheckWithMutations(name, json);
            }
            for (int seed = 0; generate && seed < Seeds; seed++)
            {
                CheckGenerated(seed);
            }

            foreach (var unused in declarations.Append(oldFailure).Where(d => d is { Used: false }))
            {
                failures.Add("", $"{unused} is declared as {unused!.Reason}, but no blob shows such a difference{(unused.Reason == Reason.TypedObject ? ", or V4 keeps nothing of the value" : "")}");
            }
            failures.ThrowIfAny($"{typeof(TOld)} and {typeof(TNew)} differ");
        }

        private void CheckWithMutations(string name, string json)
        {
            if (Try(() => ReadOld(json)).error != null && Try(() => serializer.Deserialize<TNew>(json)).error is { } error)
            {
                failures.Add(name, $"neither library can read this blob, so it checks nothing: {error.Message}");
                return;
            }
            foreach (var (mutation, variant) in Mutations.Of(json))
            {
                Check($"{name}, {mutation}", variant);
            }
        }

        private void CheckGenerated(int seed)
        {
            var name = $"generated {seed}";
            var fixture = OldFixture.Create(SeededFixture.Seed + seed);
            customizations.ForEach(c => c(fixture));
            var (instance, generateError) = Try(() => SeededFixture.CreateInstance(fixture, typeof(TOld)));
            // Names, because APIs send names. Both libraries can read them for any enum.
            var (text, writeError) = Try(() => JsonConvert.SerializeObject(instance, new JsonSerializerSettings { NullValueHandling = NullValueHandling.Ignore, Converters = { new StringEnumConverter() } }));
            if (generateError != null || writeError != null || instance == null)
            {
                failures.Add(name, $"cannot generate a blob ({(generateError ?? writeError)?.Message.Split('\n')[0] ?? "no value"}): use Customize, or WithoutGeneratedBlobs and a hand-written blob");
                return;
            }

            var mapper = new ObjectMapper(serializer);
            var blob = JsonTrees.Parse(text!);
            Shape(mapper.Pairs(instance, typeof(TNew)), blob, fixture);
            var json = JsonTrees.Show(blob);

            if (Try(() => ReadOld(json)).error == null)
            {
                CheckWithMutations(name, json);
                return;
            }

            // A request body with abstract members can only be written. Build the V4 object without JSON.
            var (mapped, mapError) = Try(() => mapper.ToNew(instance, typeof(TNew), blob));
            if (mapError != null)
            {
                failures.Add(name, $"the old library cannot read what it writes, and it cannot be copied to V4 either: {mapError.Message}");
                return;
            }
            var run = new BlobRun(this, name, blob);
            run.CompareObjects(instance, mapped, JsonPath.Root, typeof(TOld), typeof(TNew));
            CompareWritten(run, instance, mapped);
        }

        /// <summary>Gives generated values the form that the API sends, where the old library writes it differently.</summary>
        private void Shape(IEnumerable<(JsonPath path, Type owner, Member old, Member? @new)> members, JToken blob, Fixture fixture)
        {
            foreach (var (path, owner, old, @new) in members.Where(m => m.old.OnWire).ToList())
            {
                foreach (var reason in declarations.Where(d => Matches(d, owner, old.Name)).Select(d => d.Reason).Where(r => r.FitsTypes(old.Type, @new?.Type)))
                {
                    if (path.In(blob) is not { } token)
                    {
                        continue;
                    }
                    if (reason == Reason.TypedObject)
                    {
                        if (@new != null)
                        {
                            var (sample, _) = Try(() => serializer.Serialize(SeededFixture.CreateInstance(fixture, @new.Type)!));
                            token.Replace(sample == null ? JValue.CreateNull() : JsonTrees.Parse(sample));
                        }
                        continue;
                    }
                    foreach (var leaf in Leaves(token).ToList())
                    {
                        var shaped = ShapeLeaf(reason, leaf, @new);
                        if (shaped != null)
                        {
                            leaf.Replace(shaped);
                        }
                    }
                }
            }
        }

        private static IEnumerable<JToken> Leaves(JToken token) => token is JContainer container ? container.Descendants().OfType<JValue>() : new[] { token };

        private static JToken? ShapeLeaf(Reason reason, JToken leaf, Member? @new)
        {
            var text = JsonTrees.Text(leaf);
            if (reason == Reason.Instant && text != null && Reason.ParseInstant(text) == null)
            {
                return DateTime.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var date) ? date.ToString("yyyy-MM-dd'T'HH:mm:ss.FFFFFFF'Z'", CultureInfo.InvariantCulture) : "2024-05-06T07:08:09Z";
            }
            if (reason == Reason.DateOnly && text != null && Reason.ParseDate(text) == null)
            {
                return DateTime.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var date) ? date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) : "2024-05-06";
            }
            if (reason == Reason.UnixConverter && JsonTrees.Number(leaf) is { } number)
            {
                var converter = @new?.Property?.GetCustomAttributes(typeof(System.Text.Json.Serialization.JsonConverterAttribute), true)
                    .Cast<System.Text.Json.Serialization.JsonConverterAttribute>().FirstOrDefault()?.ConverterType?.Name ?? "";
                var unit = converter.Contains("Milli") ? 1_000L : converter.Contains("Micro") ? 1_000_000L : 1L;
                return (1_600_000_000L + (long)(number % 100_000_000)) * unit;
            }
            if (reason == Reason.StrictNumber && JsonTrees.IsNumber(leaf))
            {
                return JsonTrees.Show(leaf);
            }
            return null;
        }

        private void Check(string name, string json)
        {
            var blob = JsonTrees.Parse(json);
            while (true)
            {
                var text = JsonTrees.Show(blob);
                var (old, oldError) = Try(() => ReadOld(text));
                var (@new, newError) = Try(() => serializer.Deserialize<TNew>(text));
                if (oldError != null && newError != null)
                {
                    return;
                }

                if (oldError == null && newError == null)
                {
                    var run = new BlobRun(this, name, blob);
                    run.CompareObjects(old, @new, JsonPath.Root, typeof(TOld), typeof(TNew));
                    CompareWritten(run, old, @new);
                    return;
                }

                // Take out the member that one of the two refuses, so that it does not hide the rest of the blob.
                if (!CheckFailure(name, blob, @new, oldError, newError))
                {
                    return;
                }
            }
        }

        /// <summary>Whether the member that made one library fail is declared, and is now removed from the blob.</summary>
        private bool CheckFailure(string name, JToken blob, TNew? @new, Exception? oldError, Exception? newError)
        {
            var problem = newError != null ? $"V4 cannot read this: {newError.Message}" : $"only V4 can read this, the old library says: {oldError!.Message}";
            var token = newError != null
                ? newError is JsonException { Path: { } newPath } ? JsonPath.Find(blob, newPath) : null
                : oldError switch
                {
                    JsonSerializationException { Path: { Length: > 0 } p } => blob.SelectToken(p),
                    JsonReaderException { Path: { Length: > 0 } p } => blob.SelectToken(p),
                    _ => null,
                };
            var property = token?.AncestorsAndSelf().OfType<JProperty>().FirstOrDefault();
            if (property == null)
            {
                if (oldError != null && oldFailure != null)
                {
                    oldFailure.Used = true;
                    return false;
                }
                failures.Add(name, problem);
                return false;
            }

            var path = JsonPath.Of(property.Value);
            var wire = token!;
            var newJson = oldError == null ? null : Try(() => JsonPath.Of(token!).In(JsonTrees.Parse(serializer.Serialize(@new!)))).value;
            property.Remove();

            var run = new BlobRun(this, name, blob);
            run.FindOwners(Try(() => ReadOld(JsonTrees.Show(blob))).value);
            return run.Verify(path, problem, (reason, member) =>
            {
                var type = Members.LeafType(member.Type)!;
                return newError != null ? reason.ExplainsNewFailure(wire, type) : reason.ExplainsOldFailure(wire, type, newJson);
            });
        }

        private void CompareWritten(BlobRun run, object? old, object? @new)
        {
            var (oldText, oldError) = Try(() => JsonConvert.SerializeObject(old, OldWriteSettings));
            var (newText, newError) = Try(() => serializer.Serialize(@new!));
            if (newError != null && oldError == null)
            {
                run.Fail($"V4 cannot write this: {newError.Message}");
            }
            else if (oldError != null && newError == null)
            {
                if (oldFailure == null)
                {
                    run.Fail($"only V4 can write this, the old library says: {oldError.Message}");
                }
                else
                {
                    oldFailure.Used = true;
                }
            }
            else if (oldError == null)
            {
                run.CompareJson(JsonTrees.Parse(oldText!), JsonTrees.Parse(newText!), JsonPath.Root);
            }
        }

        private static TOld? ReadOld(string json) => JsonConvert.DeserializeObject<TOld>(json);

        private static bool Matches(Declaration declaration, Type owner, string name) => declaration.Name == name && declaration.Owner.IsAssignableFrom(owner);

        private static (T? value, Exception? error) Try<T>(Func<T> function)
        {
            try
            {
                return (function(), null);
            }
            catch (Exception e)
            {
                return (default, e);
            }
        }

        /// <summary>The comparison of one blob.</summary>
        private sealed class BlobRun
        {
            private readonly JsonCheck<TOld, TNew> check;
            private readonly string name;
            private readonly JToken blob;
            private readonly Dictionary<string, Type> owners = new();
            private readonly Dictionary<string, (object? old, object? @new)> values = new();

            public BlobRun(JsonCheck<TOld, TNew> check, string name, JToken blob)
            {
                this.check = check;
                this.name = name;
                this.blob = blob;
            }

            public void Fail(string problem) => check.failures.Add(name, problem);

            /// <summary>Remembers which class is at which place, for when there is no V4 object to compare with.</summary>
            public void FindOwners(object? old)
            {
                foreach (var (path, owner, _, _) in new ObjectMapper(check.serializer).Pairs(old, typeof(TNew)))
                {
                    owners[path.Parent!.Text] = owner;
                }
                if (old != null && !Members.IsSimple(old) && old is not IEnumerable)
                {
                    owners[JsonPath.Root.Text] = old.GetType();
                }
            }

            /// <summary>Checks a difference against the declaration of the member it is in. Returns whether it is explained.</summary>
            public bool Verify(JsonPath path, string problem, Func<Reason, Member, bool> explains)
            {
                var innermost = true;
                string? first = null;
                for (var place = path; place.Parent != null; place = place.Parent)
                {
                    if (place.Name == null || !owners.TryGetValue(place.Parent.Text, out var owner))
                    {
                        continue;
                    }

                    var member = Members.Old(owner).FirstOrDefault(m => m.Name == place.Name) ?? new Member(place.Name, place.Name, true, typeof(void), _ => null, null);
                    var declared = check.declarations.Where(d => Matches(d, owner, place.Name)).ToList();
                    // An outer member only explains what is inside it when it is a bug fix.
                    if (declared.FirstOrDefault(d => innermost ? explains(d.Reason, member) : d.Reason.IsBugFix) is { } explanation)
                    {
                        explanation.Used = true;
                        return true;
                    }
                    if (innermost)
                    {
                        first = declared.Count == 0
                            ? $"{owner.Name}.{place.Name} has no declared reason"
                            : $"{owner.Name}.{place.Name} is declared as {string.Join(" and ", declared.Select(d => d.Reason))}, which this is not";
                    }
                    innermost = false;
                }
                Fail($"{first ?? "not in a member"}: {problem} (at {path})");
                return false;
            }

            public void CompareObjects(object? old, object? @new, JsonPath path, Type? oldType, Type? newType)
            {
                values[path.Text] = (old, @new);
                if (old == null && @new == null || path.Depth > 60)
                {
                    return;
                }

                if (old == null || @new == null || !SameValueOrBothContainers(old, @new, path, out var goOn))
                {
                    Verify(path, $"read as {Show(old)} by the old library and as {Show(@new)} by V4", (reason, _) => reason.ExplainsRead(old, @new, path.In(blob)));
                    return;
                }
                if (!goOn)
                {
                    return;
                }

                if (old is IDictionary oldDictionary)
                {
                    var oldKeys = Keys(oldDictionary);
                    var newKeys = Keys((IDictionary)@new);
                    foreach (var key in oldKeys.Keys.Union(newKeys.Keys))
                    {
                        CompareObjects(oldKeys.GetValueOrDefault(key), newKeys.GetValueOrDefault(key), path.Member(key), Members.ElementType(oldType), Members.ElementType(newType));
                    }
                    if (oldKeys.Count != newKeys.Count)
                    {
                        Verify(path, $"read as {oldKeys.Count} entries by the old library and as {newKeys.Count} by V4", (reason, _) => reason.IsBugFix);
                    }
                    return;
                }

                if (old is IEnumerable oldItems)
                {
                    var oldList = oldItems.Cast<object?>().ToList();
                    var newList = ((IEnumerable)@new).Cast<object?>().ToList();
                    if (oldList.Count != newList.Count)
                    {
                        Verify(path, $"read as {oldList.Count} items by the old library and as {newList.Count} by V4", (reason, _) => reason.IsBugFix);
                        return;
                    }
                    for (int i = 0; i < oldList.Count; i++)
                    {
                        CompareObjects(oldList[i], newList[i], path.Item(i), Members.ElementType(oldType), Members.ElementType(newType));
                    }
                    return;
                }

                if (old.GetType() != oldType && old.GetType().Name != @new.GetType().Name)
                {
                    Verify(path, $"read as {old.GetType().Name} by the old library and as {@new.GetType().Name} by V4", (reason, _) => reason.IsBugFix);
                    return;
                }

                owners[path.Text] = old.GetType();
                foreach (var member in Members.Old(old.GetType()))
                {
                    CompareMember(old, @new, member, path.Member(member.Name));
                }
            }

            private void CompareMember(object old, object @new, Member member, JsonPath path)
            {
                var newMember = Members.Match(member, @new.GetType());
                var (oldValue, oldError) = Try(() => member.Get(old));
                if (TypedObject(path) is { } typed)
                {
                    if (!Reason.TypedObject.FitsTypes(member.Type, newMember?.Type))
                    {
                        Fail($"{typed} is declared as TypedObject, but goes from {member.Type.Name} to {newMember?.Type.Name ?? "nothing"}");
                    }
                    else if (oldValue != null && newMember == null)
                    {
                        typed.Used = true;
                    }
                    return;
                }
                if (newMember == null)
                {
                    // A null cannot be missed. Another blob shows it if the member matters.
                    if (oldValue != null || oldError != null)
                    {
                        Verify(path, $"V4 has no such member, the old library reads {Show(oldValue)}", (reason, _) => reason.IsBugFix);
                    }
                    return;
                }

                var (newValue, newError) = Try(() => newMember.Get(@new));
                if (oldError != null || newError != null)
                {
                    if (oldError == null || newError == null)
                    {
                        Verify(path, $"the {(oldError == null ? "V4" : "old")} getter throws: {(oldError ?? newError)!.Message}", (reason, _) => reason.IsBugFix);
                    }
                    return;
                }
                CompareObjects(oldValue, newValue, path, member.Type, newMember.Type);
            }

            private Declaration? TypedObject(JsonPath path) =>
                path.Parent != null && path.Name != null && owners.TryGetValue(path.Parent.Text, out var owner)
                    ? check.declarations.FirstOrDefault(d => d.Reason == Reason.TypedObject && Matches(d, owner, path.Name))
                    : null;

            /// <param name="containers">Both are objects or both are lists, so their contents have to be compared.</param>
            private bool SameValueOrBothContainers(object old, object @new, JsonPath path, out bool containers)
            {
                containers = false;
                if (@new is JsonElement element)
                {
                    return path.In(blob) is { } wire && JsonTrees.SameValue(wire, JsonTrees.Parse(element.GetRawText()));
                }
                if (Members.IsNumeric(old.GetType()) && Members.IsNumeric(@new.GetType()))
                {
                    return JsonTrees.SameValue(JToken.FromObject(old), JToken.FromObject(@new));
                }
                if (old is Enum && @new is Enum)
                {
                    // The number counts too: stored files hold enums as numbers.
                    return string.Equals(Members.EnumName(old), Members.EnumName(@new), StringComparison.OrdinalIgnoreCase)
                        && Convert.ToDecimal(old, CultureInfo.InvariantCulture) == Convert.ToDecimal(@new, CultureInfo.InvariantCulture);
                }
                if (Members.IsSimple(old) || Members.IsSimple(@new))
                {
                    return old.GetType() == @new.GetType() && old switch
                    {
                        DateTime date => date == (DateTime)@new && date.Kind == ((DateTime)@new).Kind,
                        DateTimeOffset date => date.EqualsExact((DateTimeOffset)@new),
                        Uri uri => uri.OriginalString == ((Uri)@new).OriginalString,
                        _ => old.Equals(@new),
                    };
                }
                containers = old is IDictionary == @new is IDictionary && old is IEnumerable == @new is IEnumerable;
                return containers;
            }

            private static Dictionary<string, object?> Keys(IDictionary dictionary) =>
                dictionary.Keys.Cast<object>().ToDictionary(k => k is Enum ? Members.EnumName(k) : Convert.ToString(k, CultureInfo.InvariantCulture)!, k => dictionary[k]);

            public void CompareJson(JToken? old, JToken? @new, JsonPath path)
            {
                if (TypedObject(path) is { } typed)
                {
                    typed.Used |= !JsonTrees.IsNull(@new) && @new is not JContainer { Count: 0 };
                    if (!Reason.IsPartOf(@new, path.In(blob)))
                    {
                        Verify(path, $"V4 writes {JsonTrees.Show(@new)} for {JsonTrees.Show(path.In(blob))}", (reason, _) => reason.IsBugFix);
                    }
                    return;
                }

                if (old is JObject oldObject && @new is JObject newObject)
                {
                    foreach (var key in oldObject.Properties().Concat(newObject.Properties()).Select(p => p.Name).Distinct())
                    {
                        CompareJson(oldObject[key], newObject[key], path.Member(key));
                    }
                }
                else if (old is JArray oldArray && @new is JArray newArray && oldArray.Count == newArray.Count)
                {
                    for (int i = 0; i < oldArray.Count; i++)
                    {
                        CompareJson(oldArray[i], newArray[i], path.Item(i));
                    }
                }
                else if (old == null || @new == null || !JsonTrees.SameValue(old, @new))
                {
                    var (oldValue, newValue) = values.GetValueOrDefault(path.Text);
                    Verify(path, $"written as {JsonTrees.Show(old)} by the old library and as {JsonTrees.Show(@new)} by V4", (reason, _) => reason.ExplainsWrite(old, @new, oldValue, newValue, path.In(blob)));
                }
            }

            private static string Show(object? value) => value switch
            {
                null => "null",
                string s => $"\"{s}\"",
                DateTime d => $"{d:O} ({d.Kind})",
                DateTimeOffset d => $"{d:O}",
                JToken t => JsonTrees.Show(t),
                IFormattable f => $"{f.ToString(null, CultureInfo.InvariantCulture)} ({value.GetType().Name})",
                _ => value.ToString() ?? "",
            };
        }
    }

    /// <summary>One line per kind of failure, with the first blob that shows it.</summary>
    internal sealed class Failures
    {
        private readonly Dictionary<string, (string message, int count)> found = new();

        public void Add(string blob, string problem)
        {
            problem = problem.ReplaceLineEndings(" ");
            var kind = problem.Split(": ")[0];
            found[kind] = found.TryGetValue(kind, out var known) ? (known.message, known.count + 1) : (blob == "" ? problem : $"{problem} [{blob}]", 1);
        }

        public void ThrowIfAny(string title)
        {
            if (found.Count > 0)
            {
                throw new JsonCheckException(title + ":\n" + string.Join("\n", found.Values.Select(f => $"- {f.message}{(f.count > 1 ? $" and {f.count - 1} more" : "")}")));
            }
        }
    }
}
