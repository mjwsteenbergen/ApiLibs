using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;

namespace ApiLibs.JSONTest
{
    /// <summary>
    /// The generic retry for transient upstream errors, against a local listener, so the real
    /// RestSharp stack reads the status code and the Retry-After header. The waits are recorded
    /// instead of slept. Runs once for each copy of <c>Service</c>.
    /// </summary>
    [Category("NoInternet")]
    public abstract class TransientRetryTests
    {
        /// <summary>Sends one GET or POST to <paramref name="url"/>, recording every wait in <paramref name="waits"/>.</summary>
        protected abstract Task<string> Send(string url, bool post, List<TimeSpan> waits);

        /// <summary>The status code of the exception the service threw, or null if it is not a request exception.</summary>
        protected abstract HttpStatusCode? StatusOf(Exception e);

        [Test]
        public async Task RetryAfterIsHonoured()
        {
            using var server = new ScriptedServer((429, "7"), (200, null));
            var waits = new List<TimeSpan>();

            Assert.That(await Send(server.Url, post: false, waits), Is.EqualTo("ok"));
            Assert.That(waits, Is.EqualTo(new[] { TimeSpan.FromSeconds(7) }));
            Assert.That(server.Requests, Is.EqualTo(2));
        }

        [Test]
        public async Task WithoutRetryAfterItWaitsOneThenFourSeconds()
        {
            using var server = new ScriptedServer((503, null), (504, null), (200, null));
            var waits = new List<TimeSpan>();

            Assert.That(await Send(server.Url, post: false, waits), Is.EqualTo("ok"));
            Assert.That(waits, Is.EqualTo(new[] { TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(4) }));
            Assert.That(server.Requests, Is.EqualTo(3));
        }

        [Test]
        public void AfterTwoRetriesTheCallerGetsTheRealStatus()
        {
            using var server = new ScriptedServer((502, null), (502, null), (502, null), (200, null));
            var waits = new List<TimeSpan>();

            var e = Assert.CatchAsync(() => Send(server.Url, post: false, waits))!;
            Assert.That(StatusOf(e), Is.EqualTo(HttpStatusCode.BadGateway));
            Assert.That(server.Requests, Is.EqualTo(3));
        }

        [Test]
        public void RetryAfterOverTheCapThrowsWithoutWaiting()
        {
            using var server = new ScriptedServer((429, "120"), (200, null));
            var waits = new List<TimeSpan>();

            var e = Assert.CatchAsync(() => Send(server.Url, post: false, waits))!;
            Assert.That(StatusOf(e), Is.EqualTo((HttpStatusCode)429));
            Assert.That(waits, Is.Empty);
            Assert.That(server.Requests, Is.EqualTo(1));
        }

        [Test]
        public void PostIsNotRetriedOn503()
        {
            using var server = new ScriptedServer((503, null), (200, null));
            var waits = new List<TimeSpan>();

            var e = Assert.CatchAsync(() => Send(server.Url, post: true, waits))!;
            Assert.That(StatusOf(e), Is.EqualTo(HttpStatusCode.ServiceUnavailable));
            Assert.That(waits, Is.Empty);
            Assert.That(server.Requests, Is.EqualTo(1));
        }

        [Test]
        public async Task PostIsRetriedOn429()
        {
            using var server = new ScriptedServer((429, "2"), (200, null));
            var waits = new List<TimeSpan>();

            Assert.That(await Send(server.Url, post: true, waits), Is.EqualTo("ok"));
            Assert.That(waits, Is.EqualTo(new[] { TimeSpan.FromSeconds(2) }));
            Assert.That(server.Requests, Is.EqualTo(2));
        }

        [Test]
        public void NotFoundIsNotRetried()
        {
            using var server = new ScriptedServer((404, null), (200, null));
            var waits = new List<TimeSpan>();

            var e = Assert.CatchAsync(() => Send(server.Url, post: false, waits))!;
            Assert.That(StatusOf(e), Is.EqualTo(HttpStatusCode.NotFound));
            Assert.That(server.Requests, Is.EqualTo(1));
        }
    }

    [Category("NoInternet")]
    public class JsonTransientRetryTests : TransientRetryTests
    {
        private sealed class Client : ApiLibs.JSON.RestSharpService
        {
            public Client(string url, List<TimeSpan> waits) : base(url)
            {
                RetryDelay = wait =>
                {
                    waits.Add(wait);
                    return Task.CompletedTask;
                };
            }

            public Task<string> Send(bool post) => MakeRequest<string>("thing", post ? ApiLibs.JSON.Call.POST : ApiLibs.JSON.Call.GET);
        }

        protected override Task<string> Send(string url, bool post, List<TimeSpan> waits) => new Client(url, waits).Send(post);

        protected override HttpStatusCode? StatusOf(Exception e) => (e as ApiLibs.JSON.RequestException)?.Response.StatusCode;

        [Test]
        public void RetryAfterCanBeADate()
        {
            var now = new DateTimeOffset(2015, 10, 21, 7, 27, 30, TimeSpan.Zero);
            Assert.That(ApiLibs.JSON.TransientRetry.ParseRetryAfter("Wed, 21 Oct 2015 07:28:00 GMT", now), Is.EqualTo(TimeSpan.FromSeconds(30)));
            Assert.That(ApiLibs.JSON.TransientRetry.ParseRetryAfter("Wed, 21 Oct 2015 07:00:00 GMT", now), Is.EqualTo(TimeSpan.Zero));
            Assert.That(ApiLibs.JSON.TransientRetry.ParseRetryAfter("soon", now), Is.Null);
        }
    }

    [Category("NoInternet")]
    public class NewtonsoftTransientRetryTests : TransientRetryTests
    {
        private sealed class Client : ApiLibs.RestSharpService
        {
            public Client(string url, List<TimeSpan> waits) : base(url)
            {
                RetryDelay = wait =>
                {
                    waits.Add(wait);
                    return Task.CompletedTask;
                };
            }

            public Task<string> Send(bool post) => MakeRequest<string>("thing", post ? ApiLibs.Call.POST : ApiLibs.Call.GET);
        }

        protected override Task<string> Send(string url, bool post, List<TimeSpan> waits) => new Client(url, waits).Send(post);

        protected override HttpStatusCode? StatusOf(Exception e) => (e as ApiLibs.RequestException)?.Response.StatusCode;
    }

    /// <summary>Answers each request with the next status code and Retry-After from its script, then with 418.</summary>
    internal sealed class ScriptedServer : IDisposable
    {
        private readonly HttpListener listener = new();
        private readonly Queue<(int Status, string? RetryAfter)> script;
        private int requests;

        public string Url { get; }
        public int Requests => Volatile.Read(ref requests);

        public ScriptedServer(params (int Status, string? RetryAfter)[] responses)
        {
            script = new Queue<(int, string?)>(responses);

            int port;
            using (var probe = new TcpListener(IPAddress.Loopback, 0))
            {
                probe.Start();
                port = ((IPEndPoint)probe.LocalEndpoint).Port;
                probe.Stop();
            }

            Url = $"http://localhost:{port}/";
            listener.Prefixes.Add(Url);
            listener.Start();
            _ = Serve();
        }

        private async Task Serve()
        {
            while (true)
            {
                HttpListenerContext context;
                try
                {
                    context = await listener.GetContextAsync();
                }
                catch (Exception)
                {
                    return;
                }

                Interlocked.Increment(ref requests);
                var (status, retryAfter) = script.Count > 0 ? script.Dequeue() : (418, null);
                context.Response.StatusCode = status;
                if (retryAfter != null)
                {
                    context.Response.AddHeader("Retry-After", retryAfter);
                }

                var body = Encoding.UTF8.GetBytes("ok");
                context.Response.ContentType = "text/plain";
                context.Response.ContentLength64 = body.Length;
                await context.Response.OutputStream.WriteAsync(body, 0, body.Length);
                context.Response.Close();
            }
        }

        public void Dispose()
        {
            listener.Stop();
            listener.Close();
        }
    }
}
