using System.Globalization;
using System.Net;
using System.Text;
using EcommerceStore.Models;
using EcommerceStore.Repositories.Interfaces;
using EcommerceStore.Services.Interfaces;
using Hangfire;

namespace EcommerceStore.Jobs
{
    public class EmailJobs
    {
        private readonly IUnitOfWork _unitOfWork;
        private readonly IEmailService _email;
        private readonly IConfiguration _config;
        private readonly ILogger<EmailJobs> _logger;

        public EmailJobs(IUnitOfWork unitOfWork, IEmailService email, IConfiguration config, ILogger<EmailJobs> logger)
        {
            _unitOfWork = unitOfWork;
            _email = email;
            _config = config;
            _logger = logger;
        }

        // If this method throws, Hangfire retries it: 5 times, waiting 30 s, 2 min, 10 min, 30 min, 1 h.
        [AutomaticRetry(Attempts = 5, DelaysInSeconds = new[] { 30, 120, 600, 1800, 3600 })]
        public async Task SendOrderConfirmationAsync(int orderId)
        {
            var order = await _unitOfWork.Orders.GetOrderWithDetailsAsync(orderId);
            if (order is null)
            {
                // Returning normally = the job SUCCEEDED. Retrying can't make a missing order appear.
                _logger.LogWarning("Order {OrderId} not found - confirmation email skipped", orderId);
                return;
            }

            await _email.SendAsync(order.Email, $"Order confirmation {order.OrderNumber}", BuildOrderConfirmationHtml(order));
            _logger.LogInformation("Order confirmation sent for order {OrderNumber}", order.OrderNumber);
        }

        [AutomaticRetry(Attempts = 5, DelaysInSeconds = new[] { 30, 120, 600, 1800, 3600 })]
        public async Task SendContactMessageAsync(string name, string email, string subject, string message)
        {
            var supportEmail = _config["Contact:SupportEmail"];
            if (string.IsNullOrWhiteSpace(supportEmail))
            {
                _logger.LogError("Contact:SupportEmail is not configured - message from {Email} dropped", email);
                return; // retrying can't fix missing configuration
            }

            var mailSubject = "[Contact] " + subject.ReplaceLineEndings(" ");
            var body =
                $"<p><strong>From:</strong> {WebUtility.HtmlEncode(name)} &lt;{WebUtility.HtmlEncode(email)}&gt;</p>" +
                $"<p>{WebUtility.HtmlEncode(message).ReplaceLineEndings("<br>")}</p>";

            await _email.SendAsync(supportEmail, mailSubject, body, email, name);
            _logger.LogInformation("Contact message from {Email} delivered to support", email);
        }

        private static string BuildOrderConfirmationHtml(Order order)
        {
            static string E(string? value) => WebUtility.HtmlEncode(value ?? string.Empty);
            static string Money(decimal value) => value.ToString("N2", CultureInfo.InvariantCulture);

            var sb = new StringBuilder();
            sb.Append("<h2>Thank you for your order!</h2>");
            sb.Append($"<p>Order number: <strong>{E(order.OrderNumber)}</strong></p>");
            sb.Append("<table cellpadding=\"6\" cellspacing=\"0\" border=\"1\" style=\"border-collapse:collapse\">");
            sb.Append("<tr><th align=\"left\">Product</th><th>Qty</th><th>Unit price</th><th>Total</th></tr>");

            foreach (var item in order.OrderItems)
            {
                sb.Append("<tr>")
                  .Append($"<td>{E(item.ProductName)}</td>")
                  .Append($"<td align=\"center\">{item.Quantity}</td>")
                  .Append($"<td align=\"right\">{Money(item.UnitPrice)}</td>")
                  .Append($"<td align=\"right\">{Money(item.TotalPrice)}</td>")
                  .Append("</tr>");
            }

            sb.Append($"<tr><td colspan=\"3\" align=\"right\"><strong>Total</strong></td><td align=\"right\"><strong>{Money(order.TotalAmount)}</strong></td></tr>");
            sb.Append("</table>");
            sb.Append($"<p><strong>Shipping to:</strong><br>{E(order.ShippingAddress)}<br>{E(order.ShippingCity)} {E(order.ShippingPostalCode)}<br>{E(order.ShippingCountry)}</p>");
            return sb.ToString();
        }
    }
}