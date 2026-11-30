namespace EcommerceStore.Infrastructure
{
    public static class CacheKeys
    {
        public static string Product(int productId) => $"product:{productId}";

        public const string Categories = "categories";

        public const string ProductsTag = "products";   // HybridCache tag on every product entry
        public const string CatalogTag = "catalog";     // output-cache tag on every cached catalog response
        public const string CatalogPolicy = "catalog";  // output-cache policy name
    }
}
