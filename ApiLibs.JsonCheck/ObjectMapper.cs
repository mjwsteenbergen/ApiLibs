using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using ApiLibs.V4;
using Newtonsoft.Json.Linq;

namespace ApiLibs.JsonChecks
{
    /// <summary>Walks an old object together with the V4 types, and can copy it to V4 objects without reading it from JSON.</summary>
    internal sealed class ObjectMapper
    {
        private readonly ISerializer serializer;

        public ObjectMapper(ISerializer serializer) => this.serializer = serializer;

        /// <summary>Every member in the object, with its place, the class it is in and the V4 member it belongs to.</summary>
        public IEnumerable<(JsonPath path, Type owner, Member old, Member? @new)> Pairs(object? old, Type? newType) => Pairs(old, newType, JsonPath.Root);

        private static IEnumerable<(JsonPath, Type, Member, Member?)> Pairs(object? old, Type? newType, JsonPath path)
        {
            if (old == null || Members.IsSimple(old) || path.Depth > 60)
            {
                yield break;
            }

            if (old is IEnumerable)
            {
                foreach (var (item, place) in Items(old, path))
                {
                    foreach (var pair in Pairs(item, Members.ElementType(newType), place))
                    {
                        yield return pair;
                    }
                }
                yield break;
            }

            var runtimeType = Members.NewTypeFor(old.GetType(), newType);
            foreach (var member in Members.Old(old.GetType()))
            {
                var newMember = runtimeType == null ? null : Members.Match(member, runtimeType);
                yield return (path.Member(member.Name), old.GetType(), member, newMember);

                object? value;
                try
                {
                    value = member.OnWire ? member.Get(old) : null;
                }
                catch (Exception)
                {
                    continue;
                }
                foreach (var pair in Pairs(value, newMember?.Type, path.Member(member.Name)))
                {
                    yield return pair;
                }
            }
        }

        private static IEnumerable<(object? item, JsonPath path)> Items(object container, JsonPath path) => container is IDictionary dictionary
            ? dictionary.Keys.Cast<object>().Select(k => (dictionary[k], path.Member(Convert.ToString(k, CultureInfo.InvariantCulture)!)))
            : ((IEnumerable)container).Cast<object?>().Select((item, i) => (item, path.Item(i)));

        /// <param name="blob">The old object as JSON, for values whose type is different in V4.</param>
        public object? ToNew(object? old, Type newType, JToken blob) => ToNew(old, newType, blob, JsonPath.Root);

        private object? ToNew(object? old, Type newType, JToken blob, JsonPath path)
        {
            if (old == null)
            {
                return null;
            }

            if (Members.IsSimple(old))
            {
                if (newType.IsInstanceOfType(old))
                {
                    return old;
                }
                throw new InvalidOperationException($"{path} has no key of its own to convert it with");
            }

            if (old is IDictionary && Members.ElementType(newType) is { } valueType)
            {
                var copy = (IDictionary)Activator.CreateInstance(typeof(Dictionary<,>).MakeGenericType(typeof(string), valueType))!;
                foreach (var (item, place) in Items(old, path))
                {
                    copy[place.Name!] = ToNew(item, valueType, blob, place);
                }
                return copy;
            }

            if (old is IEnumerable && Members.ElementType(newType) is { } elementType)
            {
                var items = Items(old, path).Select(i => ToNew(i.item, elementType, blob, i.path)).ToList();
                var array = Array.CreateInstance(elementType, items.Count);
                ((ICollection)items).CopyTo(array, 0);
                return newType.IsArray ? array : Activator.CreateInstance(typeof(List<>).MakeGenericType(elementType), array);
            }

            var runtimeType = Members.NewTypeFor(old.GetType(), newType) ?? throw new InvalidOperationException($"V4 has no {old.GetType().Name} for {path}");
            var target = Activator.CreateInstance(runtimeType, nonPublic: true)!;
            foreach (var member in Members.Old(old.GetType()).Where(m => m.OnWire))
            {
                if (Members.Match(member, runtimeType) is not { OnWire: true, Property.CanWrite: true } newMember || member.Get(old) is not { } value)
                {
                    continue;
                }

                var place = path.Member(member.Name);
                var leaf = Members.LeafType(member.Type);
                var convert = leaf != Members.LeafType(newMember.Type) && (leaf!.Namespace?.StartsWith("System") == true || leaf.IsEnum || typeof(JToken).IsAssignableFrom(leaf));
                newMember.Property.SetValue(target, convert
                    ? ReadMember(runtimeType, newMember, place.In(blob))
                    : ToNew(value, newMember.Type, blob, place));
            }
            return target;
        }

        /// <summary>Reads one member the way its class does, with the converters on it.</summary>
        private object? ReadMember(Type owner, Member member, JToken? token)
        {
            var json = JsonTrees.Show(new JObject { [member.Name] = token?.DeepClone() });
            var holder = typeof(ISerializer).GetMethod(nameof(ISerializer.Deserialize))!.MakeGenericMethod(owner).Invoke(serializer, new object[] { json });
            return member.Get(holder!);
        }
    }
}
