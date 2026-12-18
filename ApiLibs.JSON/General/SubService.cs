using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace ApiLibs.JSON.General
{
    public abstract class SubService<T> : Service where T : Service
    {
        private int? maxRetries;

        public T Service { get; }

        public override int? MaxRetries { get => maxRetries ?? base.MaxRetries; set => maxRetries = value; }

        /// <summary>The parent service retries transient errors, so this one does not do it a second time.</summary>
        internal override bool RetriesTransientErrors => false;

        protected SubService(T service) : base(service.Implementation)
        {
            Service = service;
        }

        protected SubService(T service, string endpoint) : this(service)
        {
            if (!string.IsNullOrEmpty(endpoint))
            {
                RequestMiddleware.Add((req) =>
                {
                    req.EndPoint = endpoint + "/" + req.EndPoint;
                    return Task.FromResult(req);
                });
            }
        }


        protected internal override Task<RequestResponse> HandleRequest(Request request, IEnumerable<Func<Request, Task<Request>>> requestMiddleware = null, IEnumerable<Func<RequestResponse, Task<RequestResponse>>> requestResponseMiddleware = null)
        {
            requestMiddleware ??= new List<Func<Request, Task<Request>>>();
            requestResponseMiddleware ??= new List<Func<RequestResponse, Task<RequestResponse>>>();
            return Service.HandleRequest(request, RequestMiddleware.Concat(requestMiddleware), RequestResponseMiddleware.Concat(requestResponseMiddleware));
        }
    }
}
