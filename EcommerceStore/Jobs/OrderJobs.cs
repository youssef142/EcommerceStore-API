using System.Globalization;
using System.Net;
using EcommerceStore.Models;
using EcommerceStore.Repositories.Interfaces;
using EcommerceStore.Services.Interfaces;
using Hangfire;

namespace EcommerceStore.Jobs
{
    public class OrderJobs
    {
        private readonly IUnitOfWork _unitOfWork;
        private readonly IEmailService _email;
        private readonly IConfiguration _config;
        private readonly ILogger<OrderJobs> _logger;

        public OrderJobs(IUnitOfWork unitOfWork, IEmailService email, IConfiguration config, ILogger<OrderJobs> logger)
        {
            _unitOfWork = unitOfWork;
            _email = email;
            _config = config;
            _logger = logger;
        }

        // DELAYED job: scheduled when the order is created, runs once ~24 hours later.
        [AutomaticRetry(Attempts = 5, DelaysInSeconds = new[] { 30, 120, 600, 1800, 3600 })]
        public async Task FlagIfStillPendingAsync(int orderId)
        {
            var order = await _unitOfWork.Orders.GetByIdAsync(orderId);
            if (order is null || order.Status != OrderStatus.Pending)
            {
                return;
            }

            var ageHours = (DateTime.UtcNow - order.OrderDate).TotalHours;
            _logger.LogWarning("Order {OrderNumber} is still Pending {AgeHours:0.#} hours after it was placed",
                order.OrderNumber, ageHours);

            var supportEmail = _config["Contact:SupportEmail"];
            if (string.IsNullOrWhiteSpace(supportEmail))
            {
                _logger.LogError("Contact:SupportEmail is not configured - alert for order {OrderNumber} not emailed", order.OrderNumber);
                return; // retrying can't fix missing configuration
            }

            static string E(string? value) => WebUtility.HtmlEncode(value ?? string.Empty);

            var html =
                $"<p>Order <strong>{E(order.OrderNumber)}</strong> is still <strong>Pending</strong> " +
                $"{ageHours.ToString("0.#", CultureInfo.InvariantCulture)} hours after it was placed.</p>" +
                "<ul>" +
                $"<li>Customer email: {E(order.Email)}</li>" +
                $"<li>Phone: {E(order.PhoneNumber)}</li>" +
                $"<li>Total: {order.TotalAmount.ToString("N2", CultureInfo.InvariantCulture)}</li>" +
                $"<li>Placed (UTC): {order.OrderDate.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture)}</li>" +
                "</ul>" +
                "<p>Please process or cancel it in the admin panel.</p>";

            await _email.SendAsync(supportEmail, $"[Action needed] Order {order.OrderNumber} is still pending", html);
        }
    }
}