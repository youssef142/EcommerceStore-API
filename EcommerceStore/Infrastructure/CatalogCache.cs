using Microsoft.AspNetCore.OutputCaching;
using Microsoft.Extensions.Caching.Hybrid;

namespace EcommerceStore.Infrastructure
{
    /// <summary>Clears BOTH cache layers (data first, then the HTTP layer) after a write.</summary>
    public sealed class CatalogCache
    {
        private readonly HybridCache _hybrid;
        private readonly IOutputCacheStore _outputCache;
        private readonly ILogger<CatalogCache> _logger;

        public CatalogCache(HybridCache hybrid, IOutputCacheStore outputCache, ILogger<CatalogCache> logger)
        {
            _hybrid = hybrid;
            _outputCache = outputCache;
            _logger = logger;
        }

        public Task ProductChangedAsync(int productId) => ProductsChangedAsync(new[] { productId });

        public async Task ProductsChangedAsync(IEnumerable<int> productIds)
        {
            try
            {
                foreach (var id in productIds.Distinct())
                    await _hybrid.RemoveAsync(CacheKeys.Product(id));                  // 1. data layer

                await _outputCache.EvictByTagAsync(CacheKeys.CatalogTag, default);     // 2. HTTP layer
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Could not clear the product cache; entries expire on their own");
            }
        }

        public async Task CategoriesChangedAsync()
        {
            try
            {
                await _hybrid.RemoveAsync(CacheKeys.Categories);
                await _hybrid.RemoveByTagAsync(CacheKeys.ProductsTag); // product entries embed the category name
                await _outputCache.EvictByTagAsync(CacheKeys.CatalogTag, default);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Could not clear the category cache; entries expire on their own");
            }
        }
    }
}
