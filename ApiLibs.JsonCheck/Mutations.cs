using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Newtonsoft.Json.Linq;

namespace ApiLibs.JsonChecks
{
    /// <summary>
    /// Mechanical variants of a valid JSON document: every property set to null, every property removed, every array
    /// emptied, and an unknown property added to every object. For the items of a list, a property is only changed in
    /// the first item that has it: the others are the same member, and large documents would take minutes.
    /// </summary>
    public static class Mutations
    {
        public static IEnumerable<(string name, string json)> Of(string json)
        {
            var root = JsonTrees.Parse(json);
            yield return ("base", json);

            var properties = FirstOfEachPlace(root, t => t is JProperty);
            foreach (var i in properties)
            {
                yield return Change(root, i, "null", t => ((JProperty)t).Value = JValue.CreateNull());
            }
            foreach (var i in properties)
            {
                yield return Change(root, i, "remove", t => t.Remove());
            }
            foreach (var i in FirstOfEachPlace(root, t => t is JArray { Count: > 0 }))
            {
                yield return Change(root, i, "empty", t => ((JArray)t).RemoveAll());
            }

            var withUnknown = root.DeepClone();
            foreach (var obj in AllTokens(withUnknown).OfType<JObject>().ToList())
            {
                obj["zz_unknown_property"] = new JObject { ["nested"] = new JArray(1, "two", JValue.CreateNull(), new JObject()) };
            }
            yield return ("unknown properties", JsonTrees.Show(withUnknown));
        }

        /// <summary>Positions in document order, so any key works.</summary>
        private static List<int> FirstOfEachPlace(JToken root, Func<JToken, bool> filter) => AllTokens(root)
            .Select((token, index) => (token, index))
            .Where(t => filter(t.token))
            .GroupBy(t => Regex.Replace(t.token.Path, @"\[\d+\]", "[]"))
            .Select(g => g.First().index)
            .ToList();

        private static (string, string) Change(JToken root, int index, string name, Action<JToken> change)
        {
            var copy = root.DeepClone();
            var token = AllTokens(copy).ElementAt(index);
            var path = token.Path;
            change(token);
            return ($"{name} {path}", JsonTrees.Show(copy));
        }

        private static IEnumerable<JToken> AllTokens(JToken root)
            => root is JContainer container ? container.DescendantsAndSelf() : new[] { root };
    }
}
