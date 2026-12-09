using Microsoft.Extensions.Configuration;

namespace EcommerceStore.Tests;

internal static class TestConfig
{
    /// <summary>Builds an in-memory IConfiguration, e.g. TestConfig.With(("Inventory:LowStockThreshold", "5")).</summary>
    public static IConfiguration With(params (string Key, string? Value)[] values) =>
        new ConfigurationBuilder()
            .AddInMemoryCollection(values.Select(v => new KeyValuePair<string, string?>(v.Key, v.Value)))
            .Build();
}