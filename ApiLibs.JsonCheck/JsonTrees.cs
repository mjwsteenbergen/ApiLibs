using System.Globalization;
using System.IO;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace ApiLibs.JsonChecks
{
    internal static class JsonTrees
    {
        /// <summary>Parses JSON text without turning date-like strings into dates.</summary>
        public static JToken Parse(string json)
        {
            using var reader = new JsonTextReader(new StringReader(json))
            {
                DateParseHandling = DateParseHandling.None,
                FloatParseHandling = FloatParseHandling.Decimal,
            };
            return JToken.ReadFrom(reader);
        }

        public static bool IsNumber(JToken? t) => t?.Type is JTokenType.Integer or JTokenType.Float;

        public static bool IsNull(JToken? t) => t == null || t.Type == JTokenType.Null;

        public static string? Text(JToken? t) => t?.Type == JTokenType.String ? (string?)t : null;

        public static decimal? Number(JToken? t) => IsNumber(t) && decimal.TryParse(Show(t), NumberStyles.Float, CultureInfo.InvariantCulture, out var d) ? d : null;

        /// <summary>Equal values, where numbers compare by value.</summary>
        public static bool SameValue(JToken x, JToken y) =>
            IsNumber(x) && IsNumber(y)
                ? Number(x) is { } a && Number(y) is { } b ? a == b : Show(x) == Show(y)
                : JToken.DeepEquals(x, y);

        public static string Show(JToken? t) => t == null ? "nothing" : t.ToString(Formatting.None);
    }
}
