using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Reflection;
using System.Threading.Tasks;
using NUnit.Framework;

namespace ApiLibs.JSONTest.Spotify
{
    // Inside the namespace, so they win over the Newtonsoft ApiLibs types of the same names.
    using Request = ApiLibs.JSON.Request;
    using RequestResponse = ApiLibs.JSON.RequestResponse;
    using RestSharpImplementation = ApiLibs.JSON.RestSharpImplementation;
    using Service = ApiLibs.JSON.Service;
    using SpotifyService = ApiLibs.JSON.Spotify.SpotifyService;
    using UnAuthorizedException = ApiLibs.JSON.UnAuthorizedException;

    /// <summary>
    /// How SpotifyService gets a new access token. Spotify answers 400 to the placeholder
    /// Authorization header before the first refresh, and 401 once the access token has expired.
    /// </summary>
    [Category("NoInternet")]
    public class SpotifyServiceTest
    {
        /// <summary>Answers each request with the next queued status code, and records what was sent.</summary>
        private sealed class CannedImplementation : RestSharpImplementation
        {
            public readonly Queue<(HttpStatusCode Status, string Content)> Responses = new();
            public readonly List<(string EndPoint, string? Authorization)> Sent = new();

            public override Task<RequestResponse> ExecuteRequest(Service service, Request request)
            {
                Sent.Add((request.EndPoint, request.Headers.LastOrDefault(h => h.Name == "Authorization")?.Value));
                var (status, content) = Responses.Count > 0 ? Responses.Dequeue() : (HttpStatusCode.OK, "{}");
                return Task.FromResult(new RequestResponse(status, "Fake", request.EndPoint, null, content, null, request, service));
            }
        }

        private CannedImplementation api = null!;
        private CannedImplementation accounts = null!;
        private SpotifyService spotify = null!;

        [SetUp]
        public void SetUp()
        {
            api = new CannedImplementation();
            accounts = new CannedImplementation();
            spotify = new SpotifyService("refresh-token", "client-id", "client-secret");

            var implementation = typeof(Service).GetField("<Implementation>k__BackingField", BindingFlags.Instance | BindingFlags.NonPublic)!;
            foreach (var service in new Service[] { spotify, spotify.ProfileService })
            {
                implementation.SetValue(service, api);
            }
            var tokenService = (Service)typeof(SpotifyService).GetField("tokenService", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(spotify)!;
            implementation.SetValue(tokenService, accounts);
        }

        private void QueueToken(string accessToken) => accounts.Responses.Enqueue((HttpStatusCode.OK, $"{{\"access_token\": \"{accessToken}\"}}"));

        [Test]
        public async Task RefreshesAndRetriesWhenTheAccessTokenHasExpired()
        {
            api.Responses.Enqueue((HttpStatusCode.Unauthorized, ""));
            api.Responses.Enqueue((HttpStatusCode.OK, "{\"id\": \"me\"}"));
            QueueToken("fresh");

            var me = await spotify.ProfileService.GetMe();

            Assert.That(me.id, Is.EqualTo("me"));
            Assert.That(accounts.Sent, Has.Count.EqualTo(1));
            Assert.That(api.Sent.Select(s => s.EndPoint), Is.EqualTo(new[] { "me", "me" }));
            Assert.That(api.Sent.Last().Authorization, Is.EqualTo("Bearer fresh"));
        }

        [Test]
        public void PassesOnASecond401ForTheSameRequest()
        {
            api.Responses.Enqueue((HttpStatusCode.Unauthorized, ""));
            api.Responses.Enqueue((HttpStatusCode.Unauthorized, ""));
            QueueToken("fresh");
            QueueToken("fresher");

            Assert.ThrowsAsync<UnAuthorizedException>(() => spotify.ProfileService.GetMe());
            Assert.That(accounts.Sent, Has.Count.EqualTo(1));
            Assert.That(api.Sent, Has.Count.EqualTo(2));
        }

        [Test]
        public async Task RefreshesAgainForTheNextRequest()
        {
            api.Responses.Enqueue((HttpStatusCode.Unauthorized, ""));
            api.Responses.Enqueue((HttpStatusCode.OK, "{\"id\": \"me\"}"));
            api.Responses.Enqueue((HttpStatusCode.Unauthorized, ""));
            api.Responses.Enqueue((HttpStatusCode.OK, "{\"id\": \"me\"}"));
            QueueToken("fresh");
            QueueToken("fresher");

            await spotify.ProfileService.GetMe();
            await spotify.ProfileService.GetMe();

            Assert.That(accounts.Sent, Has.Count.EqualTo(2));
            Assert.That(api.Sent.Last().Authorization, Is.EqualTo("Bearer fresher"));
        }

        [Test]
        public async Task StillRefreshesOnTheFirst400()
        {
            api.Responses.Enqueue((HttpStatusCode.BadRequest, ""));
            api.Responses.Enqueue((HttpStatusCode.OK, "{\"id\": \"me\"}"));
            QueueToken("first");

            await spotify.ProfileService.GetMe();

            Assert.That(accounts.Sent, Has.Count.EqualTo(1));
            Assert.That(api.Sent.Last().Authorization, Is.EqualTo("Bearer first"));
        }
    }
}
