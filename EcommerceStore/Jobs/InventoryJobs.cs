using System.Net;
using System.Text;
using EcommerceStore.Repositories.Interfaces;
using EcommerceStore.Services.Interfaces;
using Hangfire;

namespace EcommerceStore.Jobs
{
    public class InventoryJobs
    {
        private const int DefaultLowStockThreshold = 5;

        private readonly IUnitOfWork _unitOfWork;
        private readonly IEmailService _email;
        private readonly IConfiguration _config;
        private readonly ILogger<InventoryJobs> _logger;

        public InventoryJobs(IUnitOfWork unitOfWork, IEmailService email, IConfiguration config, ILogger<InventoryJobs> logger)
        {
            _unitOfWork = unitOfWork;
            _email = email;
            _config = config;
            _logger = logger;
        }

        // FIRE-AND-FORGET job, queued by OrderService right after an order is committed.
        [AutomaticRetry(Attempts = 5, DelaysInSeconds = new[] { 30, 120, 600, 1800, 3600 })]
        public async Task SendLowStockAlertAsync(int[] productIds)
        {
            var threshold = _config.GetValue<int?>("Inventory:LowStockThreshold") ?? DefaultLowStockThreshold;

            var lowProducts = new List<(string Name, int Stock)>();
            foreach (var productId in productIds.Distinct())
            {
                var product = await _unitOfWork.Products.GetByIdAsync(productId);

                // Re-read the CURRENT stock: it may have been replenished since the order was placed.
                if (product is null || !product.IsActive || product.StockQuantity > threshold) continue;

                lowProducts.Add((product.Name, product.StockQuantity));
                _logger.LogWarning("Low stock: {ProductName} has {Stock} left (threshold {Threshold})",
                    product.Name, product.StockQuantity, threshold);
            }

            if (lowProducts.Count == 0) return;

            var supportEmail = _config["Contact:SupportEmail"];
            if (string.IsNullOrWhiteSpace(supportEmail))
            {
                _logger.LogError("Contact:SupportEmail is not configured - low-stock alert not emailed");
                return; 
            }

            var html = new StringBuilder("<p>These products need restocking:</p><ul>");
            foreach (var (name, stock) in lowProducts)
            {
                var status = stock == 0 ? "<strong>OUT OF STOCK</strong>" : $"{stock} left";
                html.Append($"<li><strong>{WebUtility.HtmlEncode(name)}</strong>: {status}</li>");
            }
            html.Append("</ul>");

            await _email.SendAsync(supportEmail, $"[Low stock] {lowProducts.Count} product(s) need restocking", html.ToString());
        }
    }
}