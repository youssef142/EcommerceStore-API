using EcommerceStore.Dtos;
using EcommerceStore.Infrastructure;
using EcommerceStore.Services.Interfaces;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.OutputCaching;
using Microsoft.Extensions.Caching.Hybrid;

namespace EcommerceStore.Controllers
{
    [Route("api/categories")]
    public class CategoriesController : ApiControllerBase
    {
        private readonly ICategoryService _categories;
        private readonly HybridCache _cache;

        public CategoriesController(ICategoryService categories, HybridCache cache)
        {
            _categories = categories;
            _cache = cache;
        }

        // GET api/categories  (active only - used by the product filter)
        [HttpGet]
        [OutputCache(PolicyName = CacheKeys.CatalogPolicy)]
        public async Task<ActionResult<IReadOnlyList<CategoryDto>>> GetAll()
        {
            var result = await _cache.GetOrCreateAsync<List<CategoryDto>>(
                CacheKeys.Categories,
                async _ =>
                {
                    var categories = await _categories.GetAllAsync(includeInactive: false);
                    return categories.Select(c => c.ToDto()).ToList();
                },
                options: new HybridCacheEntryOptions
                {
                    Expiration = TimeSpan.FromMinutes(10),
                    LocalCacheExpiration = TimeSpan.FromMinutes(2)
                });

            return result;
        }
    }
}
