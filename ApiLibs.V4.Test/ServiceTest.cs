using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;
using ApiLibs.V4.General;
using NUnit.Framework;
using RestSharp;

namespace ApiLibs.V4.Test
{
    [Category("NoInternet")]
    public class ServiceTest
    {
        private class TestService : RestSharpService
        {
            public TestService(IRestClient client, ISerializer serializer = null) : base(client, serializer) { }
            public TestService(RestClientOptions options) : base(options) { }

            public Task<T> Get<T>(string endPoint, List<Param> parameters = null) => MakeRequest<T>(endPoint, parameters: parameters);
            public Task Post(object content) => MakeRequest("items", Call.POST, content: content);
        }

        private class TestSubService : SubService<TestService>
        {
            public TestSubService(TestService service) : base(service, "sub") { }

            public Task<T> Get<T>(string endPoint) => MakeRequest<T>(endPoint);
            public ISerializer UsedSerializer => Serializer;
        }

        private class Item : ObjectSearcher<TestService>
        {
            [JsonPropertyName("id")]
            public int Id { get; set; }

            [JsonPropertyName("name")]
            public string Name { get; set; }

            [JsonPropertyName("children")]
            public List<Item> Children { get; set; }
        }

        private class UpperCaseSerializer : ISerializer
        {
            public string ContentType => "application/upper";
            public string Serialize(object value) => value.ToString().ToUpperInvariant();
            public T Deserialize<T>(string text) => (T)Activator.CreateInstance(typeof(T));
        }

        private class RecordingHandler : HttpMessageHandler
        {
            public string Body;
            public string ContentType;

            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                Body = await request.Content.ReadAsStringAsync(cancellationToken);
                ContentType = request.Content.Headers.ContentType.ToString();
                return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(""), RequestMessage = request };
            }
        }

        [Test]
        public async Task ReadsAResponseAndGivesEveryObjectItsService()
        {
            var service = new TestService(new FakeRestClient("""{"id":1,"children":[{"id":2}]}"""));
            var item = await service.Get<Item>("items/1");
            Assert.That(item.Id, Is.EqualTo(1));
            Assert.That(item.Service, Is.SameAs(service));
            Assert.That(item.Children.Single().Service, Is.SameAs(service));
        }

        [Test]
        public async Task AStringResponseIsReturnedAsItIs()
        {
            Assert.That(await new TestService(new FakeRestClient("<html>")).Get<string>("page"), Is.EqualTo("<html>"));
        }

        [Test]
        public async Task ASubServiceUsesTheTransportAndSerializerOfItsParent()
        {
            var client = new FakeRestClient("{}");
            var parent = new TestService(client, new UpperCaseSerializer());
            var sub = new TestSubService(parent);
            await sub.Get<Item>("items");
            Assert.That(client.Requests.Single().Resource, Is.EqualTo("sub/items"));
            Assert.That(sub.UsedSerializer, Is.InstanceOf<UpperCaseSerializer>());
        }

        [Test]
        public async Task OptionalParametersAreLeftOutWhenNull()
        {
            var client = new FakeRestClient("{}");
            await new TestService(client).Get<Item>("items", new List<Param> { new OParam("a", (int?)null), new OParam("b", 2) });
            Assert.That(client.Requests.Single().Parameters.Select(p => $"{p.Name}={p.Value}"), Is.EqualTo(new[] { "b=2" }));
        }

        /// <summary>What goes over the wire, through RestSharp itself.</summary>
        private static IEnumerable<TestCaseData> Bodies()
        {
            yield return new TestCaseData(new Item { Id = 1 }, """{"id":1}""", "application/json").SetName("An object is serialized without nulls");
            yield return new TestCaseData("hello", "hello", "text/plain").SetName("A string is plain text");
            yield return new TestCaseData(new HtmlContent("<p>"), "<p>", "text/html").SetName("Request content keeps its own type");
            yield return new TestCaseData(new TextRequestContent("""{"a":1}""", "application/json"), """{"a":1}""", "application/json").SetName("Ready-made JSON is not serialized again");
        }

        [TestCaseSource(nameof(Bodies))]
        public async Task SendsBody(object content, string body, string contentType)
        {
            var handler = new RecordingHandler();
            var service = new TestService(new RestClientOptions("https://api.example.com") { ConfigureMessageHandler = _ => handler });
            await service.Post(content);
            Assert.That(handler.Body, Is.EqualTo(body));
            Assert.That(handler.ContentType.Split(';')[0], Is.EqualTo(contentType));
        }

        [Test]
        public async Task ABodyUsesTheContentTypeOfTheSerializer()
        {
            var client = new FakeRestClient("");
            await new TestService(client, new UpperCaseSerializer()).Post(new Uri("https://a.b"));
            var body = client.Requests.Single().Parameters.OfType<BodyParameter>().Single();
            Assert.That(body.Value, Is.EqualTo("HTTPS://A.B/"));
            Assert.That(body.ContentType.ToString(), Is.EqualTo("application/upper"));
        }

        [Test]
        public void AnUnreadableResponseIsDescribedWithoutItsBody()
        {
            var json = """{"id":"secret"}""" + new string(' ', 5000);
            var service = new TestService(new FakeRestClient(json));
            var e = Assert.ThrowsAsync<ResponseDeserializationException>(() => service.Get<Item>("items/1?token=hidden"));

            Assert.That(e.TargetType, Is.EqualTo(typeof(Item)));
            Assert.That(e.Method, Is.EqualTo(Call.GET));
            Assert.That(e.Path, Is.EqualTo("/items/1"));
            Assert.That(e.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(e.JsonPath, Is.EqualTo("$.id"));
            Assert.That(e.Body, Is.EqualTo(json.Substring(0, 2048)));
            Assert.That(e.InnerException, Is.InstanceOf<System.Text.Json.JsonException>());

            var sent = e + string.Join(" ", e.Data.Values.Cast<object>());
            Assert.That(sent, Does.Contain("/items/1").And.Contain("$.id").And.Contain("200"));
            Assert.That(sent, Does.Not.Contain("secret").And.Not.Contain("hidden"));
            Assert.That(e.Data.Keys, Is.EquivalentTo(new[] { "TargetType", "Method", "Path", "StatusCode", "JsonPath" }));
        }

        [Test]
        public void AnUnexpectedStatusIsStillARequestException()
        {
            var service = new TestService(new FakeRestClient("not json", HttpStatusCode.NotFound));
            Assert.ThrowsAsync<PageNotFoundException>(() => service.Get<Item>("items/1"));
        }
    }
}
