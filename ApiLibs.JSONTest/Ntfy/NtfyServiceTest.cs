using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Threading.Tasks;
using ApiLibs.JSON.Ntfy;
using NUnit.Framework;

namespace ApiLibs.JSONTest.Ntfy
{
    /// <summary>Publishes to a local listener and checks what reached it.</summary>
    public class NtfyServiceTest
    {
        private record Received(string Path, string? Authorization, string Body);

        private static Task<Received> PublishTo(string pathPrefix, string baseUrlSuffix, string? accessToken) =>
            PublishTo(pathPrefix, baseUrlSuffix, accessToken, new NtfyMessage { Title = "Title", Message = "Hello" });

        private static async Task<Received> PublishTo(string pathPrefix, string baseUrlSuffix, string? accessToken, NtfyMessage message)
        {
            int port;
            using (var probe = new TcpListener(IPAddress.Loopback, 0))
            {
                probe.Start();
                port = ((IPEndPoint)probe.LocalEndpoint).Port;
                probe.Stop();
            }

            using var listener = new HttpListener();
            listener.Prefixes.Add($"http://localhost:{port}/");
            listener.Start();

            var ntfy = new NtfyService($"http://localhost:{port}{pathPrefix}{baseUrlSuffix}", "atlas", accessToken);
            var publish = ntfy.Publish(message);

            var context = await listener.GetContextAsync();
            using var reader = new StreamReader(context.Request.InputStream);
            var received = new Received(context.Request.Url!.AbsolutePath, context.Request.Headers["Authorization"], await reader.ReadToEndAsync());
            context.Response.StatusCode = 200;
            context.Response.Close();
            await publish;
            return received;
        }

        [Test]
        public async Task PostsToTheServerRoot()
        {
            var received = await PublishTo("", "/", "tk_token");
            Assert.That(received.Path, Is.EqualTo("/"));
            Assert.That(received.Authorization, Is.EqualTo("Bearer tk_token"));
            StringAssert.Contains("\"topic\":\"atlas\"", received.Body);
            StringAssert.Contains("\"message\":\"Hello\"", received.Body);
            StringAssert.DoesNotContain("priority", received.Body);
        }

        /// <summary>
        /// Ntfy uses plain System.Text.Json; the body must hold the same JSON the Newtonsoft compatibility layer sent.
        /// The text differs on purpose: System.Text.Json escapes quotes, HTML characters and non-ASCII as \uXXXX.
        /// </summary>
        [Test]
        public async Task SendsTheSameBodyAsTheCompatibilityLayer()
        {
            var message = new NtfyMessage
            {
                Title = "Zeus \"crashed\" <again> & é",
                Message = "Line 1\nLine 2",
                Priority = NtfyMessage.UrgentPriority,
                Actions = new List<NtfyAction>
                {
                    new() { Action = NtfyAction.Http, Label = "Retry", Url = "https://example.com/run?a=1&b=2", Method = "POST", Headers = new Dictionary<string, string> { ["Authorization"] = "Bearer x" }, Body = "{\"x\":1}", Clear = true },
                    new() { Action = NtfyAction.View, Label = "Open", Url = "https://example.com/" },
                },
            };

            var received = await PublishTo("", "/", null, message);

            var compat = Martijn.Extensions.JSON.Compat.NewtonsoftCompat.Serialize(message, ignoreNullValues: true);
            Assert.That(System.Text.Json.Nodes.JsonNode.DeepEquals(System.Text.Json.Nodes.JsonNode.Parse(received.Body), System.Text.Json.Nodes.JsonNode.Parse(compat)), Is.True,
                $"plain:  {received.Body}\ncompat: {compat}");
        }

        [TestCase("/")]
        [TestCase("")]
        public async Task KeepsThePathOfTheServer(string trailingSlash)
        {
            var received = await PublishTo("/ntfy", trailingSlash, "tk_token");
            Assert.That(received.Path, Is.EqualTo("/ntfy/").Or.EqualTo("/ntfy"));
        }

        [TestCase(null)]
        [TestCase("")]
        [TestCase("  ")]
        public async Task SendsNoAuthorizationWithoutAToken(string? accessToken)
        {
            var received = await PublishTo("", "/", accessToken);
            Assert.That(received.Authorization, Is.Null);
        }
    }
}
