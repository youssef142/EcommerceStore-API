using EcommerceStore.Repositories.Interfaces;
using Hangfire;

namespace EcommerceStore.Jobs
{
    public class CartCleanupJobs
    {
        private const int DefaultRetentionDays = 7;

        private readonly IUnitOfWork _unitOfWork;
        private readonly IConfiguration _config;
        private readonly ILogger<CartCleanupJobs> _logger;

        public CartCleanupJobs(IUnitOfWork unitOfWork, IConfiguration config, ILogger<CartCleanupJobs> logger)
        {
            _unitOfWork = unitOfWork;
            _config = config;
            _logger = logger;
        }

        [DisableConcurrentExecution(timeoutInSeconds: 600)]
        [AutomaticRetry(Attempts = 3)]
        public async Task DeleteAbandonedGuestCartsAsync()
        {
            var retentionDays = Math.Max(_config.GetValue<int?>("Jobs:GuestCartRetentionDays") ?? DefaultRetentionDays, 1);
            var cutoff = DateTime.UtcNow.AddDays(-retentionDays);

            var deleted = await _unitOfWork.Carts.DeleteGuestCartsInactiveSinceAsync(cutoff);

            _logger.LogInformation(
                "Guest cart cleanup: deleted {Count} cart(s) not touched since {Cutoff:u}", deleted, cutoff);
        }
    }
}