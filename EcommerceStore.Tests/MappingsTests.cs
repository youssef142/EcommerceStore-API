using EcommerceStore.Dtos;
using EcommerceStore.Infrastructure;
using EcommerceStore.Models;

namespace EcommerceStore.Tests;

public class MappingsTests
{
    [Theory]
    [InlineData("/images/products/a.jpg", "https://api.test", "https://api.test/images/products/a.jpg")]
    [InlineData("images/products/a.jpg", "https://api.test", "https://api.test/images/products/a.jpg")]
    [InlineData("/images/products/a.jpg", "https://api.test/", "https://api.test/images/products/a.jpg")]
    [InlineData("https://cdn.test/a.jpg", "https://api.test", "https://cdn.test/a.jpg")]
    [InlineData("HTTP://cdn.test/a.jpg", "https://api.test", "HTTP://cdn.test/a.jpg")]
    public void ToPublicUrl_builds_the_expected_url(string stored, string baseUrl, string expected)
    {
        Assert.Equal(expected, stored.ToPublicUrl(baseUrl));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void ToPublicUrl_returns_null_when_there_is_no_image(string? stored)
    {
        Assert.Null(stored.ToPublicUrl("https://api.test"));
    }

    [Fact]
    public void A_missing_cart_maps_to_an_empty_cart()
    {
        Cart? cart = null;

        var dto = cart.ToDto("https://api.test");

        Assert.Empty(dto.Items);
        Assert.Equal(0, dto.TotalItems);
        Assert.Equal(0m, dto.TotalAmount);
    }

    [Fact]
    public void Cart_maps_items_totals_and_absolute_image_urls()
    {
        var cart = new Cart();
        cart.CartItems.Add(new CartItem
        {
            ProductId = 1,
            Quantity = 2,
            UnitPrice = 10m,
            AddedAt = DateTime.UtcNow.AddMinutes(-5),
            Product = new Product { Name = "Mug", StockQuantity = 7, ImageUrl = "/images/products/mug.jpg" }
        });
        cart.CartItems.Add(new CartItem
        {
            ProductId = 2,
            Quantity = 1,
            UnitPrice = 5m,
            AddedAt = DateTime.UtcNow,
            Product = new Product { Name = "Pen", StockQuantity = 3 }
        });

        var dto = cart.ToDto("https://api.test");

        Assert.Equal(2, dto.Items.Count);
        Assert.Equal(3, dto.TotalItems);
        Assert.Equal(25m, dto.TotalAmount);
        Assert.Equal("Mug", dto.Items[0].ProductName);   // oldest item first
        Assert.Equal("https://api.test/images/products/mug.jpg", dto.Items[0].ImageUrl);
        Assert.Equal(7, dto.Items[0].AvailableStock);
    }

    [Fact]
    public void PagedResult_map_keeps_the_paging_information()
    {
        var page = new PagedResult<int>
        {
            Items = new[] { 1, 2, 3 },
            Page = 2,
            PageSize = 3,
            TotalItems = 10,
            TotalPages = 4
        };

        var mapped = page.Map(n => n * 10);

        Assert.Equal(new[] { 10, 20, 30 }, mapped.Items);
        Assert.Equal(2, mapped.Page);
        Assert.Equal(3, mapped.PageSize);
        Assert.Equal(10, mapped.TotalItems);
        Assert.Equal(4, mapped.TotalPages);
        Assert.True(mapped.HasPreviousPage);
        Assert.True(mapped.HasNextPage);
    }

    [Fact]
    public void PagedResult_knows_the_first_and_last_page()
    {
        var first = new PagedResult<int> { Page = 1, TotalPages = 3 };
        var last = new PagedResult<int> { Page = 3, TotalPages = 3 };

        Assert.False(first.HasPreviousPage);
        Assert.True(first.HasNextPage);
        Assert.True(last.HasPreviousPage);
        Assert.False(last.HasNextPage);
    }

    [Fact]
    public void Product_cache_key_has_the_expected_format()
    {
        // The same key is written in one place and deleted in others: a changed format would silently break invalidation.
        Assert.Equal("product:5", CacheKeys.Product(5));
    }
}