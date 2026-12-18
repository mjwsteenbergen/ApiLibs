using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Runtime.CompilerServices;
using RestSharp;

namespace ApiLibs.JSON
{
    /// <summary>
    /// The rules for retrying an upstream that is failing for a moment rather than for good: 429,
    /// 502, 503, 504 and a connection reset. <see cref="Service"/> applies them to every request.
    /// </summary>
    internal static class TransientRetry
    {
        /// <summary>How long to wait before each retry when the upstream does not say. Its length is the number of retries.</summary>
        internal static readonly TimeSpan[] Delays = { TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(4) };

        /// <summary>
        /// The longest Retry-After worth waiting for. A host that asks for longer gets the error
        /// instead: the Azure Function times out after 10 minutes and runs its actions one by one.
        /// </summary>
        internal static readonly TimeSpan MaxWait = TimeSpan.FromSeconds(30);

        private static readonly ConditionalWeakTable<Request, StrongBox<int>> attempts = new();

        /// <summary>The number of transient retries this request already had.</summary>
        internal static int Attempts(Request request) => attempts.GetOrCreateValue(request).Value;

        internal static void CountAttempt(Request request) => attempts.GetOrCreateValue(request).Value++;

        /// <summary>
        /// Whether the response is worth another try. A POST or PATCH is only retried on 429: after a
        /// 5xx or a reset it may already have taken effect, and a retry would do it twice.
        /// </summary>
        internal static bool ShouldRetry(RequestResponse response)
        {
            var request = response.Request;
            if (request == null || IsExpected(request, response.StatusCode))
            {
                return false;
            }

            int status = (int)response.StatusCode;
            if (status == 429)
            {
                return true;
            }

            bool transient = status is 502 or 503 or 504 || IsConnectionReset(response);
            return transient && request.Method is not (Call.POST or Call.PATCH);
        }

        private static bool IsExpected(Request request, HttpStatusCode status) =>
            request.ExpectedStatusCode.Match(i => new[] { i }, i => i).Contains(status);

        /// <summary>
        /// <see cref="RestSharpImplementation"/> returns a failed connection as a response without
        /// a status code, with the <see cref="System.Net.Http.HttpRequestException"/> in it.
        /// </summary>
        internal static bool IsConnectionReset(RequestResponse response)
        {
            if (response.StatusCode != 0 || response.Resp is not RestResponse rest)
            {
                return false;
            }

            for (var e = rest.ErrorException; e != null; e = e.InnerException)
            {
                if (e is SocketException socket && socket.SocketErrorCode is SocketError.ConnectionReset or SocketError.ConnectionAborted)
                {
                    return true;
                }

                if (e.Message != null && e.Message.IndexOf("connection reset", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>The wait the upstream asked for in its Retry-After header, or null if it did not ask.</summary>
        internal static TimeSpan? RetryAfter(RequestResponse response)
        {
            if (response.Resp is not RestResponse rest || rest.Headers == null)
            {
                return null;
            }

            string value = rest.Headers
                .FirstOrDefault(h => string.Equals(h.Name, "Retry-After", StringComparison.OrdinalIgnoreCase))
                ?.Value?.ToString()?.Trim();
            return ParseRetryAfter(value, DateTimeOffset.UtcNow);
        }

        /// <summary>Retry-After is either a number of seconds or an HTTP date.</summary>
        internal static TimeSpan? ParseRetryAfter(string value, DateTimeOffset now)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                return null;
            }

            if (double.TryParse(value, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out double seconds))
            {
                return TimeSpan.FromSeconds(seconds);
            }

            if (DateTimeOffset.TryParseExact(value, "r", CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var date))
            {
                var wait = date - now;
                return wait < TimeSpan.Zero ? TimeSpan.Zero : wait;
            }

            return null;
        }
    }
}
