using System.Text.Json;
using Martijn.Extensions.JSON.Compat;

namespace ApiLibs.JSON
{
    public class Param
    {
        public Param(string name, string value)
        {
            Name = name;
            Value = value;
        }

        public Param(string name, object value)
        {
            Name = name;
            if (value == null)
            {
                Value = null;
                return;
            }
            this.value = value;
            Value = NewtonsoftCompat.Serialize(value, ignoreNullValues: true);
        }

        private readonly object value;

        /// <summary>The value as the service sends it: <see cref="Value"/>, or the object written with the service's options.</summary>
        internal string ValueFor(JsonSerializerOptions options)
        {
            return options == null || value == null ? Value : JsonSerializer.Serialize(value, value.GetType(), options);
        }

        public string Name { get; }

        public string Value { get; set; }

        public override string ToString()
        {
            return "{" + Name + ":" + Value + "}";
        }

    }

    /// <summary>
    /// 
    /// </summary>
    public class OParam : Param {
        public OParam(string name, string value) : base(name, value)
        {
        }

        public OParam(string name, object value) : base(name, value)
        {
        }
    }

    public class DParam : Param
    {

        public DParam(string name, string value, string @default) : base(name, value ?? @default) { }

        public DParam(string name, object value, object @default) : base(name, value ?? @default) { }

    }
}
