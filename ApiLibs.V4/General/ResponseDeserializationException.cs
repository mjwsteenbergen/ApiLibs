using System;
using System.Net;
using System.Text.Json;

namespace ApiLibs.V4
{
    /// <summary>
    /// A response that cannot be read as the expected type. The body is only in <see cref="Body"/>, never in the
    /// message or <see cref="Exception.Data"/>, because those are sent to Sentry.
    /// </summary>
    public class ResponseDeserializationException : Exception
    {
        private const int MaxBodyLength = 2048;

        public ResponseDeserializationException(Type targetType, RequestResponse response, Exception inner)
            : this(targetType, response.Request?.Method, PathOf(response), response.StatusCode, (inner as JsonException)?.Path, response.Content, inner)
        {
        }

        private ResponseDeserializationException(Type targetType, Call? method, string path, HttpStatusCode statusCode, string jsonPath, string body, Exception inner)
            : base($"Could not read the response of {method} {path} ({(int)statusCode}) as {targetType}. JSON path: {jsonPath ?? "unknown"}", inner)
        {
            TargetType = targetType;
            Method = method;
            Path = path;
            StatusCode = statusCode;
            JsonPath = jsonPath;
            Body = body?.Length > MaxBodyLength ? body.Substring(0, MaxBodyLength) : body;

            Data[nameof(TargetType)] = targetType.ToString();
            Data[nameof(Method)] = method?.ToString();
            Data[nameof(Path)] = path;
            Data[nameof(StatusCode)] = (int)statusCode;
            Data[nameof(JsonPath)] = jsonPath;
        }

        public Type TargetType { get; }
        public Call? Method { get; }
        /// <summary>The path of the URL, without the query.</summary>
        public string Path { get; }
        public HttpStatusCode StatusCode { get; }
        /// <summary>Where in the JSON reading failed, if the serializer reports it.</summary>
        public string JsonPath { get; }
        /// <summary>The first 2048 characters of the response.</summary>
        public string Body { get; }

        private static string PathOf(RequestResponse response)
        {
            if (Uri.TryCreate(response.ResponseUri, UriKind.Absolute, out var uri))
            {
                return uri.AbsolutePath;
            }
            return response.Request?.EndPoint?.Split('?')[0];
        }
    }
}
