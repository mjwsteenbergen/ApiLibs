using System.Text.Json;
using System.Text.Json.Serialization;

namespace ApiLibs.JSON
{
    /// <summary>The System.Text.Json settings for services that no longer use the Newtonsoft compatibility layer.</summary>
    public static class ApiLibsJson
    {
        /// <summary>
        /// <see cref="JsonSerializerDefaults.Web"/> (camelCase names, case-insensitive reading, numbers read from strings)
        /// that leaves null values out of request bodies and parameters.
        /// </summary>
        public static JsonSerializerOptions Default { get; } = Create();

        private static JsonSerializerOptions Create()
        {
            var options = new JsonSerializerOptions(JsonSerializerDefaults.Web)
            {
                DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
            };
            options.MakeReadOnly(populateMissingResolver: true);
            return options;
        }
    }
}
