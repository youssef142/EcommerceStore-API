using EcommerceStore.Jobs;
using EcommerceStore.Models;
using EcommerceStore.Repositories.Interfaces;
using EcommerceStore.Services.Interfaces;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace EcommerceStore.Tests;

public class InventoryJobsTests
{
    private const string Admin = "admin@shop.test";

    private static (InventoryJobs Job, IEmailService Email) CreateJob(params Product[] products)
    {
        var repository = Substitute.For<IProductRepository>();
        repository.GetByIdAsync(Arg.Any<int>())
            .Returns(call => products.FirstOrDefault(p => p.ProductId == call.Arg<int>()));

        var unitOfWork = Substitute.For<IUnitOfWork>();
        unitOfWork.Products.Returns(repository);

        var email = Substitute.For<IEmailService>();
        var config = TestConfig.With(
            ("Inventory:LowStockThreshold", "5"),
            ("Contact:SupportEmail", Admin));

        return (new InventoryJobs(unitOfWork, email, config, NullLogger<InventoryJobs>.Instance), email);
    }

    private static Product NewProduct(int id, string name, int stock, bool active = true) => new()
    {
        ProductId = id,
        Name = name,
        StockQuantity = stock,
        IsActive = active
    };

    [Fact]
    public async Task Low_stock_alerts_the_admin_with_the_product_name_and_quantity()
    {
        var (job, email) = CreateJob(NewProduct(1, "Blue Mug", 3));

        await job.SendLowStockAlertAsync(new[] { 1 });

        await email.Received(1).SendAsync(
            Admin,
            Arg.Any<string>(),
            Arg.Is<string>(body => body.Contains("Blue Mug") && body.Contains("3 left")),
            Arg.Any<string?>(),
            Arg.Any<string?>(),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Out_of_stock_is_called_out_in_the_email()
    {
        var (job, email) = CreateJob(NewProduct(1, "Blue Mug", 0));

        await job.SendLowStockAlertAsync(new[] { 1 });

        await email.Received(1).SendAsync(
            Admin,
            Arg.Any<string>(),
            Arg.Is<string>(body => body.Contains("OUT OF STOCK")),
            Arg.Any<string?>(),
            Arg.Any<string?>(),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Stock_equal_to_the_threshold_still_counts_as_low()
    {
        var (job, email) = CreateJob(NewProduct(1, "Blue Mug", 5));

        await job.SendLowStockAlertAsync(new[] { 1 });

        await email.ReceivedWithAnyArgs(1).SendAsync(default!, default!, default!);
    }

    [Fact]
    public async Task Stock_replenished_above_the_threshold_sends_nothing()
    {
        // The job re-reads the CURRENT stock: it may have been restocked since the order was placed.
        var (job, email) = CreateJob(NewProduct(1, "Blue Mug", 6));

        await job.SendLowStockAlertAsync(new[] { 1 });

        await email.DidNotReceiveWithAnyArgs().SendAsync(default!, default!, default!);
    }

    [Fact]
    public async Task An_inactive_product_sends_nothing()
    {
        var (job, email) = CreateJob(NewProduct(1, "Blue Mug", 0, active: false));

        await job.SendLowStockAlertAsync(new[] { 1 });

        await email.DidNotReceiveWithAnyArgs().SendAsync(default!, default!, default!);
    }

    [Fact]
    public async Task An_unknown_product_sends_nothing()
    {
        var (job, email) = CreateJob(NewProduct(1, "Blue Mug", 0));

        await job.SendLowStockAlertAsync(new[] { 42 });

        await email.DidNotReceiveWithAnyArgs().SendAsync(default!, default!, default!);
    }

    [Fact]
    public async Task Only_the_low_products_are_listed()
    {
        var (job, email) = CreateJob(
            NewProduct(1, "Blue Mug", 3),
            NewProduct(2, "Red Pen", 50));

        await job.SendLowStockAlertAsync(new[] { 1, 2 });

        await email.Received(1).SendAsync(
            Admin,
            Arg.Any<string>(),
            Arg.Is<string>(body => body.Contains("Blue Mug") && !body.Contains("Red Pen")),
            Arg.Any<string?>(),
            Arg.Any<string?>(),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Product_names_are_html_encoded_in_the_email()
    {
        var (job, email) = CreateJob(NewProduct(1, "<b>Mug</b>", 2));

        await job.SendLowStockAlertAsync(new[] { 1 });

        await email.Received(1).SendAsync(
            Admin,
            Arg.Any<string>(),
            Arg.Is<string>(body => body.Contains("&lt;b&gt;Mug") && !body.Contains("<b>Mug")),
            Arg.Any<string?>(),
            Arg.Any<string?>(),
            Arg.Any<CancellationToken>());
    }
}