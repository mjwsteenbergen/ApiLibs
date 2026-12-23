using System;
using System.Collections;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.Serialization;
using System.Text.Json.Serialization;
using Newtonsoft.Json.Linq;
using Newtonsoft.Json.Serialization;

namespace ApiLibs.JsonChecks
{
    /// <param name="Name">The name on the wire. A public member that is not on the wire is called &lt;its C# name&gt;.</param>
    internal sealed record Member(string Name, string ClrName, bool OnWire, Type Type, Func<object, object?> Get, PropertyInfo? Property);

    /// <summary>The members of old and V4 models, and how they belong together.</summary>
    internal static class Members
    {
        private static readonly DefaultContractResolver Resolver = new();
        private static readonly ConcurrentDictionary<Type, IReadOnlyList<Member>> OldCache = new(), NewCache = new();

        /// <summary>What Newtonsoft reads and writes, private members included, plus the public getters it ignores.</summary>
        public static IReadOnlyList<Member> Old(Type type) => OldCache.GetOrAdd(type, t =>
            Resolver.ResolveContract(t) is JsonObjectContract contract
                ? contract.Properties
                    .Where(p => p.Readable && !IsService(p.PropertyType!))
                    .Select(p => new Member(p.Ignored ? $"<{p.UnderlyingName}>" : p.PropertyName!, p.UnderlyingName!, !p.Ignored, p.PropertyType!, p.ValueProvider!.GetValue, null))
                    .ToList()
                : new List<Member>());

        public static IReadOnlyList<Member> New(Type type) => NewCache.GetOrAdd(type, t => t.GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Where(p => p.GetMethod?.IsPublic == true && p.GetIndexParameters().Length == 0 && !IsService(p.PropertyType))
            .GroupBy(p => p.Name)
            .Select(g => g.OrderByDescending(p => Depth(p.DeclaringType!)).First())
            .Select(p =>
            {
                var ignored = p.GetCustomAttribute<JsonIgnoreAttribute>()?.Condition == JsonIgnoreCondition.Always;
                var name = p.GetCustomAttribute<JsonPropertyNameAttribute>()?.Name ?? p.Name;
                return new Member(ignored ? $"<{p.Name}>" : name, p.Name, !ignored, p.PropertyType, p.GetValue, p);
            })
            .ToList());

        /// <summary>The V4 member with the same name on the wire, or else the same C# name.</summary>
        public static Member? Match(Member old, Type newType)
        {
            var members = New(newType);
            return members.FirstOrDefault(m => m.Name == old.Name) ?? members.FirstOrDefault(m => m.ClrName == old.ClrName);
        }

        /// <summary>The V4 class for an old object: the declared one, or for a derived class the one with the same name.</summary>
        public static Type? NewTypeFor(Type oldType, Type? newStatic)
        {
            if (newStatic == null || (oldType.Name == newStatic.Name && !newStatic.IsAbstract))
            {
                return newStatic;
            }
            var sameName = newStatic.Assembly.GetTypes().FirstOrDefault(t => t.Name == oldType.Name && t != oldType && !t.IsAbstract && newStatic.IsAssignableFrom(t));
            return sameName ?? (newStatic.IsAbstract ? null : newStatic);
        }

        /// <summary>The type of the values in a list or dictionary, or null when it is neither.</summary>
        public static Type? ElementType(Type? type)
        {
            if (type == null || type == typeof(string) || typeof(JToken).IsAssignableFrom(type))
            {
                return null;
            }
            if (type.IsArray)
            {
                return type.GetElementType();
            }
            var interfaces = type.GetInterfaces().Append(type).Where(i => i.IsGenericType).ToList();
            return interfaces.FirstOrDefault(i => i.GetGenericTypeDefinition() == typeof(IDictionary<,>))?.GetGenericArguments()[1]
                ?? interfaces.FirstOrDefault(i => i.GetGenericTypeDefinition() == typeof(IEnumerable<>))?.GetGenericArguments()[0];
        }

        /// <summary>The type of a value, without lists, dictionaries and nullables around it.</summary>
        public static Type? LeafType(Type? type)
        {
            while (ElementType(type) is { } element)
            {
                type = element;
            }
            return type == null ? null : Nullable.GetUnderlyingType(type) ?? type;
        }

        public static bool IsNumeric(Type? type) => type != null && !type.IsEnum && Type.GetTypeCode(type) is >= TypeCode.SByte and <= TypeCode.Decimal;

        /// <summary>Has no members of its own to compare.</summary>
        public static bool IsSimple(object value) => value is string or JToken or System.Text.Json.JsonElement
            || value.GetType() is { } t && (t.IsPrimitive || t.IsEnum || value is not IEnumerable && t.Namespace?.StartsWith("System") == true);

        /// <summary>The name of an enum value on the wire.</summary>
        public static string EnumName(object value)
        {
            var name = value.ToString()!;
            var field = value.GetType().GetField(name);
            return field?.GetCustomAttribute<JsonStringEnumMemberNameAttribute>()?.Name ?? field?.GetCustomAttribute<EnumMemberAttribute>()?.Value ?? name;
        }

        private static bool IsService(Type type) => type.Name == "Service" || type.BaseType != null && IsService(type.BaseType);

        private static int Depth(Type t) => t.BaseType == null ? 0 : Depth(t.BaseType) + 1;
    }
}
