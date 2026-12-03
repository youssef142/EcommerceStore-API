using Hangfire.Dashboard;

namespace EcommerceStore.Infrastructure
{
    public sealed class OpenDashboardAuthorizationFilter : IDashboardAuthorizationFilter
    {
        public bool Authorize(DashboardContext context) => true;
    }
}