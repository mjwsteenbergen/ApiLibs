using ApiLibs.MicrosoftGraph;
using Newtonsoft.Json;
using NUnit.Framework;

namespace ApiLibsTest.MicrosoftGraph
{
    [Category("NoInternet")]
    class ResponseStatusTest
    {
        [Test]
        public void ReadsAnEventTheUserDeclined()
        {
            var events = JsonConvert.DeserializeObject<Events>("""
                {"value":[{"id":"AAMkAGI2","subject":"Planning","responseStatus":{"response":"declined","time":"2026-11-21T10:00:00Z"},"attendees":[{"type":"required","status":{"response":"declined","time":"2026-11-21T10:00:00Z"},"emailAddress":{"name":"A","address":"a@example.com"}}]}]}
                """);

            Assert.That(events.Value[0].ResponseStatus.Response, Is.EqualTo(Response.Declined));
        }
    }
}
