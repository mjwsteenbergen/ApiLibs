using System;
using System.Globalization;

namespace ApiLibs.V4
{
    /// <summary>
    /// A query or form parameter, or a header. Numbers are written culture-independent, dates as ISO 8601 without quotes.
    /// Any other type has to be turned into a string by the caller.
    /// </summary>
    public class Param
    {
        public Param(string name, string value)
        {
            Name = name;
            Value = value;
        }

        public Param(string name, bool? value) : this(name, Format(value)) { }
        public Param(string name, int? value) : this(name, Format(value)) { }
        public Param(string name, long? value) : this(name, Format(value)) { }
        public Param(string name, double? value) : this(name, Format(value)) { }
        public Param(string name, decimal? value) : this(name, Format(value)) { }
        public Param(string name, DateTime? value) : this(name, Format(value)) { }
        public Param(string name, DateTimeOffset? value) : this(name, Format(value)) { }

        public string Name { get; }

        public string Value { get; set; }

        public override string ToString()
        {
            return "{" + Name + ":" + Value + "}";
        }

        private static string Format(bool? value) => value switch { true => "true", false => "false", null => null };
        private static string Format(int? value) => value?.ToString(CultureInfo.InvariantCulture);
        private static string Format(long? value) => value?.ToString(CultureInfo.InvariantCulture);
        private static string Format(double? value) => value?.ToString(CultureInfo.InvariantCulture);
        private static string Format(decimal? value) => value?.ToString(CultureInfo.InvariantCulture);
        private static string Format(DateTime? value) => value?.ToString("O", CultureInfo.InvariantCulture);
        private static string Format(DateTimeOffset? value) => value?.ToString("O", CultureInfo.InvariantCulture);
    }

    /// <summary>An optional parameter: it is left out of the request when the value is null.</summary>
    public class OParam : Param
    {
        public OParam(string name, string value) : base(name, value) { }
        public OParam(string name, bool? value) : base(name, value) { }
        public OParam(string name, int? value) : base(name, value) { }
        public OParam(string name, long? value) : base(name, value) { }
        public OParam(string name, double? value) : base(name, value) { }
        public OParam(string name, decimal? value) : base(name, value) { }
        public OParam(string name, DateTime? value) : base(name, value) { }
        public OParam(string name, DateTimeOffset? value) : base(name, value) { }
    }

    /// <summary>A parameter with a default for when the value is null.</summary>
    public class DParam : Param
    {
        public DParam(string name, string value, string @default) : base(name, value ?? @default) { }
        public DParam(string name, bool? value, bool? @default) : base(name, value ?? @default) { }
        public DParam(string name, int? value, int? @default) : base(name, value ?? @default) { }
        public DParam(string name, long? value, long? @default) : base(name, value ?? @default) { }
        public DParam(string name, double? value, double? @default) : base(name, value ?? @default) { }
        public DParam(string name, decimal? value, decimal? @default) : base(name, value ?? @default) { }
        public DParam(string name, DateTime? value, DateTime? @default) : base(name, value ?? @default) { }
        public DParam(string name, DateTimeOffset? value, DateTimeOffset? @default) : base(name, value ?? @default) { }
    }
}
