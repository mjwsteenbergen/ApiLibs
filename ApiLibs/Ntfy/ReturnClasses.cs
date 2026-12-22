using System.Collections.Generic;
using Newtonsoft.Json;

namespace ApiLibs.Ntfy
{
    /// <summary>A message for ntfy's JSON publish endpoint.</summary>
    public class NtfyMessage
    {
        [JsonProperty("topic")]
        public string Topic { get; set; } = "";

        [JsonProperty("title")]
        public string Title { get; set; }

        [JsonProperty("message")]
        public string Message { get; set; }

        /// <summary>1 to 5. Unset is 3, the default.</summary>
        [JsonProperty("priority")]
        public int? Priority { get; set; }

        /// <summary>At most three: ntfy refuses a message with more.</summary>
        [JsonProperty("actions")]
        public List<NtfyAction> Actions { get; set; }

        public const int UrgentPriority = 5;
    }

    public class NtfyAction
    {
        /// <summary>"http" makes the request in the background; "view" opens the URL.</summary>
        [JsonProperty("action")]
        public string Action { get; set; } = "";

        [JsonProperty("label")]
        public string Label { get; set; } = "";

        [JsonProperty("url")]
        public string Url { get; set; } = "";

        /// <summary>http only. ntfy's default is POST.</summary>
        [JsonProperty("method")]
        public string Method { get; set; }

        /// <summary>http only. An object of header names to values.</summary>
        [JsonProperty("headers")]
        public Dictionary<string, string> Headers { get; set; }

        [JsonProperty("body")]
        public string Body { get; set; }

        /// <summary>Dismisses the notification once the action has run. ntfy keeps it if the request fails.</summary>
        [JsonProperty("clear")]
        public bool Clear { get; set; }

        public const string Http = "http";
        public const string View = "view";
    }
}
