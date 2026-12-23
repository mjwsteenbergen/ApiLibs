using System.Text.Json;
using System.Text.Json.Serialization;

namespace ApiLibs.V4
{
    /// <summary>
    /// By default: general settings and no nulls when writing. Names are case-sensitive, numbers are strict
    /// and unknown keys are skipped, so models state their wire contract in attributes.
    /// </summary>
    public sealed class SystemJsonSerializer : ISerializer
    {
        // Shared, so that all services with the default options use one metadata cache.
        private static readonly JsonSerializerOptions DefaultOptions = new(JsonSerializerDefaults.General)
        {
            DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
        };

        private readonly JsonSerializerOptions options;

        public SystemJsonSerializer(JsonSerializerOptions options = null)
        {
            this.options = options ?? DefaultOptions;
            // Options without a resolver get the reflection one; without it MakeReadOnly throws.
            this.options.MakeReadOnly(populateMissingResolver: true);
        }

        public string ContentType => "application/json";

        public string Serialize(object value) => JsonSerializer.Serialize(value, options);

        public T Deserialize<T>(string text) => JsonSerializer.Deserialize<T>(text, options);
    }
}
