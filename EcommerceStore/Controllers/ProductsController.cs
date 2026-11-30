using EcommerceStore.Dtos;
using EcommerceStore.Infrastructure;
using EcommerceStore.Services.Interfaces;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.OutputCaching;
using Microsoft.Extensions.Caching.Hybrid;

namespace EcommerceStore.Controllers
{
    [Route("api/products")]
    public class ProductsController : ApiControllerBase
    {
        private readonly IProductService _products;
        private readonly HybridCache _cache;

        public ProductsController(IProductService products, HybridCache cache)
        {
            _products = products;
            _cache = cache;
        }

        // Output cache only: lists have too many filter combinations to cache by hand.
        // GET api/products?categoryId=&sortBy=&pageNumber=&pageSize=&searchTerm=&minPrice=&maxPrice=
        [HttpGet]
        [OutputCache(PolicyName = CacheKeys.CatalogPolicy)]
        public async Task<ActionResult<PagedResult<ProductDto>>> GetProducts([FromQuery] ProductFilter filter)
        {
            filter.IncludeInactive = false; // the public endpoint never exposes inactive products

            var page = await _products.GetPagedProductsAsync(filter);
            var baseUrl = BaseUrl;
            return page.Map(p => p.ToDto(baseUrl));
        }

        // Output cache (HTTP layer) + HybridCache (data layer).
        // GET api/products/5
        [HttpGet("{id:int}")]
        [OutputCache(PolicyName = CacheKeys.CatalogPolicy)]
        public async Task<ActionResult<ProductDto>> GetById(int id)
        {
            var baseUrl = BaseUrl;
            var key = CacheKeys.Product(id);

            var dto = await _cache.GetOrCreateAsync<ProductDto?>(
                key,
                async _ =>
                {
                    var product = await _products.GetProductByIdAsync(id);   // database, only on a miss
                    if (product is null || !product.IsActive) return null;
                    return product.ToDto(baseUrl);
                },
                tags: new[] { CacheKeys.ProductsTag });

            if (dto is null)
            {
                await _cache.RemoveAsync(key);   // never keep "not found" cached
                return NotFound();
            }

            return dto;
        }
    }
}
