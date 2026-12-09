using EcommerceStore.Jobs;
using EcommerceStore.Models;
using EcommerceStore.Repositories.Interfaces;
using EcommerceStore.Services.Interfaces;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace EcommerceStore.Tests;

public class OrderJobsTests
{
    private const string Admin = "admin@shop.test";

    private static (OrderJobs Job, IEmailService Email) CreateJob(Order? order, string? supportEmail = Admin)
    {
        var orders = Substitute.For<IOrderRepository>();
        orders.GetByIdAsync(Arg.Any<int>()).Returns(order);

        var unitOfWork = Substitute.For<IUnitOfWork>();
        unitOfWork.Orders.Returns(orders);

        var email = Substitute.For<IEmailService>();
        var config = TestConfig.With(("Contact:SupportEmail", supportEmail));

        return (new OrderJobs(unitOfWork, email, config, NullLogger<OrderJobs>.Instance), email);
    }

    private static Order NewOrder(OrderStatus status) => new()
    {
        OrderId = 1,
        OrderNumber = "ORD-1001",
        Status = status,
        Email = "buyer@shop.test",
        PhoneNumber = "0100000000",
        TotalAmount = 150m,
        OrderDate = DateTime.UtcNow.AddHours(-25)
    };

    [Fact]
    public async Task A_pending_order_alerts_the_admin()
    {
        var (job, email) = CreateJob(NewOrder(OrderStatus.Pending));

        await job.FlagIfStillPendingAsync(1);

        await email.Received(1).SendAsync(
            Admin,
            Arg.Is<string>(subject => subject.Contains("ORD-1001")),
            Arg.Is<string>(body => body.Contains("ORD-1001") && body.Contains("buyer@shop.test")),
            Arg.Any<string?>(),
            Arg.Any<string?>(),
            Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData(OrderStatus.Processing)]
    [InlineData(OrderStatus.Shipped)]
    [InlineData(OrderStatus.Delivered)]
    [InlineData(OrderStatus.Cancelled)]
    public async Task An_order_that_moved_on_sends_nothing(OrderStatus status)
    {
        var (job, email) = CreateJob(NewOrder(status));

        await job.FlagIfStillPendingAsync(1);

        await email.DidNotReceiveWithAnyArgs().SendAsync(default!, default!, default!);
    }

    [Fact]
    public async Task A_missing_order_sends_nothing()
    {
        var (job, email) = CreateJob(order: null);

        await job.FlagIfStillPendingAsync(999);

        await email.DidNotReceiveWithAnyArgs().SendAsync(default!, default!, default!);
    }

    [Fact]
    public async Task Without_a_support_email_nothing_is_sent_and_nothing_throws()
    {
        var (job, email) = CreateJob(NewOrder(OrderStatus.Pending), supportEmail: null);

        await job.FlagIfStillPendingAsync(1);

        await email.DidNotReceiveWithAnyArgs().SendAsync(default!, default!, default!);
    }
}