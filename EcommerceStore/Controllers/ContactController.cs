using EcommerceStore.Dtos;
using EcommerceStore.Infrastructure;
using EcommerceStore.Jobs;
using Hangfire;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace EcommerceStore.Controllers
{
    [Route("api/contact")]
    public class ContactController : ApiControllerBase
    {
        private readonly IBackgroundJobClient _jobs;
        private readonly IConfiguration _config;
        private readonly ILogger<ContactController> _logger;

        public ContactController(IBackgroundJobClient jobs, IConfiguration config, ILogger<ContactController> logger)
        {
            _jobs = jobs;
            _config = config;
            _logger = logger;
        }

        [HttpPost]
        [EnableRateLimiting("contact")]
        public IActionResult Send(ContactRequest request)
        {
            // fail fast: a missing setting can't be fixed by retrying a background job
            if (string.IsNullOrWhiteSpace(_config["Contact:SupportEmail"]))
                throw new InvalidOperationException("Contact:SupportEmail is not configured.");

            _jobs.Enqueue<EmailJobs>(job =>
                job.SendContactMessageAsync(request.Name, request.Email, request.Subject, request.Message));

            _logger.LogInformation("Contact message from {Email} queued", request.Email);

            return Accepted(new { message = "Thank you for contacting us! We'll get back to you soon." });
        }
    }
}