using Microsoft.AspNetCore.OutputCaching;
using Microsoft.Extensions.Primitives;

namespace EcommerceStore.Infrastructure
{
    // ONLY for endpoints whose response is identical for every caller.
    public sealed class PublicCatalogCachePolicy : IOutputCachePolicy
    {
        public ValueTask CacheRequestAsync(OutputCacheContext context, CancellationToken cancellation)
        {
            var method = context.HttpContext.Request.Method;
            var cacheable = HttpMethods.IsGet(method) || HttpMethods.IsHead(method);

            context.AllowCacheLookup = cacheable;
            context.AllowCacheStorage = cacheable;
            context.AllowLocking = true;
            return ValueTask.CompletedTask;
        }

        public ValueTask ServeFromCacheAsync(OutputCacheContext context, CancellationToken cancellation) =>
            ValueTask.CompletedTask;

        public ValueTask ServeResponseAsync(OutputCacheContext context, CancellationToken cancellation)
        {
            var response = context.HttpContext.Response;
            if (!StringValues.IsNullOrEmpty(response.Headers.SetCookie) ||
                response.StatusCode != StatusCodes.Status200OK)
            {
                context.AllowCacheStorage = false;   // never cache errors or cookies
            }
            return ValueTask.CompletedTask;
        }
    }
}
