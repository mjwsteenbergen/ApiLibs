using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Net;
using System.Net.Http;
using System.Threading.Tasks;
using RestSharp;

namespace ApiLibs.V4
{
    /// <summary>A service that sends its requests with RestSharp. RestSharp only transports; it never serializes.</summary>
    public abstract class RestSharpService : Service
    {
        protected IRestClient Client { get; set; }

        protected RestSharpService(string hostUrl, ISerializer serializer = null) : this(new RestClient(hostUrl), serializer) { }

        protected RestSharpService(RestClientOptions options, ISerializer serializer = null) : this(new RestClient(options), serializer) { }

        protected RestSharpService(IRestClient client, ISerializer serializer = null) : base(serializer)
        {
            Client = client;
        }

        protected internal override async Task<RequestResponse> ExecuteRequest(Request aRequest)
        {
            RestRequest request = new(aRequest.EndPoint, Convert(aRequest.Method));

            if (aRequest.Timeout.HasValue)
            {
                request.Timeout = aRequest.Timeout.Value;
            }

            foreach (Param para in aRequest.Headers ?? new List<Param>())
            {
                if (para is OParam && para.Value == null)
                {
                    continue;
                }

                request.AddHeader(para.Name, para.Value);
            }

            foreach (Param para in aRequest.Parameters ?? new List<Param>())
            {
                if (para is OParam && para.Value == null)
                {
                    continue;
                }

                if (request.Method == Method.Get || request.Method == Method.Post)
                {
                    request.AddParameter(para.Name, para.Value);
                }
            else
                {
                    request.AddParameter(para.Name, para.Value, ParameterType.QueryString);
                }
            }


            if (aRequest.Content != null)
            {
                AddBody(request, ToRequestContent(aRequest.Content));
            }

            Debug.Assert(Client != null, "Client != null");
            RestResponse resp = await Client.ExecuteAsync(request);

            if (resp.ErrorException != null && resp.ErrorException is not HttpRequestException)
            {
                if (resp.ErrorException is TaskCanceledException)
                {
                    return new RequestResponse(HttpStatusCode.RequestTimeout, resp.StatusDescription, resp.ResponseUri?.ToString(), resp.ErrorMessage, resp.Content, resp, aRequest, this);
                }

                var rex = resp.ErrorException switch
                {
                    WebException webE when webE.Message == "No such host is known." => new NoInternetException(resp.ErrorException),
                    _ => resp.ErrorException,
                };
                throw rex;
            }

            return new RequestResponse(resp.StatusCode, resp.StatusDescription, resp.ResponseUri?.ToString(), resp.ErrorMessage, resp.Content, resp, aRequest, this);
        }

        private RequestContent ToRequestContent(object content) => content switch
        {
            RequestContent requestContent => requestContent,
            string text => new PlainTextContent(text),
            _ => new TextRequestContent(Serialize(content), Serializer.ContentType),
        };

        private static void AddBody(RestRequest request, RequestContent content)
        {
            switch (content)
            {
                case TextRequestContent rcontent:
                    request.AddParameter(rcontent.ContentType, rcontent.Content, ParameterType.RequestBody);
                    request.AddHeader("Content-Type", rcontent.ContentType);
                    break;
                case FileByteRequestContent fContent:
                    request.AddFile(fContent.Name, fContent.Bytes, fContent.ContentType);
                    break;
                case FileStreamRequestContent sContent:
                    request.AddFile(sContent.Name, () => sContent.Stream, sContent.Filename, sContent.ContentType);
                    break;
                default:
                    throw new NotSupportedException($"Request content of type {content.GetType()} is not supported");
            }
        }

        private Method Convert(Call m)
        {
            return m switch
            {
                Call.POST => Method.Post,
                Call.PATCH => Method.Patch,
                Call.DELETE => Method.Delete,
                Call.PUT => Method.Put,
                _ => Method.Get,
            };
        }
    }
}