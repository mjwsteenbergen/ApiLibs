using System;
using System.Linq;
using Newtonsoft.Json.Linq;

namespace ApiLibs.JsonChecks
{
    /// <summary>A place in a JSON document. The text is the same as System.Text.Json's paths, such as $.items[0].id.</summary>
    internal sealed class JsonPath
    {
        public static readonly JsonPath Root = new(null, null, "$");

        private JsonPath(JsonPath? parent, string? name, string text)
        {
            Parent = parent;
            Name = name;
            Text = text;
        }

        public JsonPath? Parent { get; }

        /// <summary>The key in the parent object, or null for an array item.</summary>
        public string? Name { get; }

        public string Text { get; }

        public int Depth => Parent == null ? 0 : Parent.Depth + 1;

        public JsonPath Member(string name) => new(this, name, name.IndexOfAny(" .'/\"[]()\t\n\r\f\b\\\u0085\u2028\u2029".ToCharArray()) >= 0 ? $"{Text}['{name}']" : $"{Text}.{name}");

        public JsonPath Item(int index) => new(this, null, $"{Text}[{index}]");

        public static JsonPath Of(JToken token) => token.Parent switch
        {
            null => Root,
            JProperty property => Of(property.Parent!).Member(property.Name),
            JArray array => Of(array).Item(array.IndexOf(token)),
            _ => throw new ArgumentException($"No path for {token.Type}"),
        };

        public static JToken? Find(JToken root, string path) => Values(root).FirstOrDefault(t => Of(t).Text == path);

        /// <summary>The token at this place, or null.</summary>
        public JToken? In(JToken root)
        {
            if (Parent == null)
            {
                return root;
            }
            return Parent.In(root) switch
            {
                JObject o when Name != null => o[Name],
                JArray a when Name == null => a.ElementAtOrDefault(int.Parse(Text[(Text.LastIndexOf('[') + 1)..^1])),
                _ => null,
            };
        }

        private static System.Collections.Generic.IEnumerable<JToken> Values(JToken root) =>
            root is JContainer container ? container.DescendantsAndSelf().Where(t => t is not JProperty) : new[] { root };

        public override string ToString() => Text;
    }
}
