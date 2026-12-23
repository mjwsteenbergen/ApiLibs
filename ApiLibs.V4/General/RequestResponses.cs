using System;
using System.Net;
using System.Threading.Tasks;

namespace ApiLibs.V4
{
    public class RequestResponse
    {
        internal readonly Service Service;

        protected RequestResponse(HttpStatusCode code)
        {
            StatusCode = code;
        }

        public RequestResponse(HttpStatusCode statusCode, string statusDescription, string responseUri, string errorMessage, string content, object resp, Request request, Service service)
        {
            StatusCode = statusCode;
            StatusDescription = statusDescription;
            ResponseUri = responseUri;
            ErrorMessage = errorMessage;
            Content = content;
            Resp = resp;
            Request = request;
            Service = service;
        }

        public RequestResponse(RequestResponse resp) : this(resp.StatusCode, resp.StatusDescription, resp.ResponseUri, resp.ErrorMessage, resp.Content, resp.Resp, resp.Request, resp.Service) {}

        public string Message => $"Got {(int)StatusCode}:{StatusDescription} while trying to access \"{ResponseUri}\". {ErrorMessage} \n";

        public HttpStatusCode StatusCode { get; }
        public string StatusDescription { get; }
        public string ResponseUri { get; }
        public string ErrorMessage { get; }
        public string Content { get; }
        public object Resp { get; }
        public Request Request { get; }

        /// <exception cref="ResponseDeserializationException">The body cannot be read as <typeparamref name="T"/>.</exception>
        public virtual T Deserialize<T>()
        {
            try
            {
                return Service.Deserialize<T>(Content);
            }
            catch (Exception e)
            {
                throw new ResponseDeserializationException(typeof(T), this, e);
            }
        }

        public async Task<RequestResponse> Retry()
        {
            Request.Retried++;
            return await Request.RequestHandler(await Service.HandleRequest(Request));
        }

        public Exception ToException()
        {
            return RequestException.ConvertToException(this);
        }
    }
}

namespace System.Runtime.CompilerServices
{
    internal class IsExternalInit { }
}