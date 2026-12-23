using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Threading;
using System.Threading.Tasks;
using RestSharp;
using RestSharp.Serializers;

namespace ApiLibs.V4.Test
{
    /// <summary>Records requests and answers them without a network. Pass it to the IRestClient constructor of a service.</summary>
    public class FakeRestClient : IRestClient
    {
        private readonly Func<RestRequest, (HttpStatusCode status, string content)> respond;

        public FakeRestClient(string content, HttpStatusCode status = HttpStatusCode.OK) : this(_ => (status, content)) { }

        public FakeRestClient(Func<RestRequest, (HttpStatusCode status, string content)> respond) => this.respond = respond;

        public List<RestRequest> Requests { get; } = new();

        public Task<RestResponse> ExecuteAsync(RestRequest request, CancellationToken cancellationToken = default)
        {
            Requests.Add(request);
            var (status, content) = respond(request);
            return Task.FromResult(new RestResponse(request)
            {
                StatusCode = status,
                Content = content,
                ResponseStatus = ResponseStatus.Completed,
                ResponseUri = new Uri(new Uri("https://api.example.com/"), request.Resource),
            });
        }

        public ReadOnlyRestClientOptions Options => throw new NotSupportedException();
        public RestSerializers Serializers => throw new NotSupportedException();
        public DefaultParameters DefaultParameters => throw new NotSupportedException();
        public Task<Stream> DownloadStreamAsync(RestRequest request, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public void Dispose() { }
    }
}
