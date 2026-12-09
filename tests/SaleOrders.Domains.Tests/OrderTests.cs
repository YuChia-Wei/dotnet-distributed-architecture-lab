using ArchPrecept.Contracts.Domain;
using SaleOrders.Domains.DomainEvents;
using Shouldly;

namespace SaleOrders.Domains.Tests;

public class OrderTests
{
    private static readonly DateTimeOffset PlacedAt = new(2026, 2, 12, 9, 0, 0, TimeSpan.FromHours(8));
    private static readonly DateTimeOffset TransitionAt = PlacedAt.AddHours(1);
    private const string Reason = "operator confirmed the lifecycle change";

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Given_an_empty_order_when_read_then_identity_version_and_events_are_empty(bool replayEmptyHistory)
    {
        var order = replayEmptyHistory ? new Order([]) : new Order();

        order.Id.ShouldBe(Guid.Empty);
        order.Version.ShouldBe(0);
        order.DomainEvents.ShouldBeEmpty();
    }

    [Theory]
    [InlineData(OrderStatus.Cancelled)]
    [InlineData(OrderStatus.Shipped)]
    [InlineData(OrderStatus.Delivered)]
    public void Given_a_placed_order_when_state_changes_then_reason_is_recorded(OrderStatus targetStatus)
    {
        var order = CreateOrder();

        var changed = ChangeState(order, targetStatus, Reason);

        changed.ShouldBeTrue();
        order.Status.ShouldBe(targetStatus);
        var transitionEvent = order.DomainEvents.Last();
        GetReason(transitionEvent).ShouldBe(Reason);
        transitionEvent.OccurredOn.ShouldBe(TransitionAt.UtcDateTime);
        transitionEvent.OccurredOn.Kind.ShouldBe(DateTimeKind.Utc);
    }

    [Theory]
    [InlineData(OrderStatus.Cancelled)]
    [InlineData(OrderStatus.Shipped)]
    [InlineData(OrderStatus.Delivered)]
    public void Given_a_target_state_when_same_transition_repeats_then_it_is_a_no_op(OrderStatus targetStatus)
    {
        var order = CreateOrder();
        ChangeState(order, targetStatus, Reason);
        var eventCount = order.DomainEvents.Count;

        var changed = ChangeState(order, targetStatus, "duplicate request");

        changed.ShouldBeFalse();
        order.Status.ShouldBe(targetStatus);
        order.DomainEvents.Count.ShouldBe(eventCount);
    }

    [Theory]
    [InlineData(OrderStatus.Cancelled, null)]
    [InlineData(OrderStatus.Shipped, "")]
    [InlineData(OrderStatus.Delivered, "   ")]
    public void Given_a_missing_reason_when_state_change_is_requested_then_the_order_is_unchanged(
        OrderStatus targetStatus,
        string? reason)
    {
        var order = CreateOrder();
        var eventCount = order.DomainEvents.Count;

        Should.Throw<ArgumentException>(() => ChangeState(order, targetStatus, reason!));

        order.Status.ShouldBe(OrderStatus.Placed);
        order.DomainEvents.Count.ShouldBe(eventCount);
    }

    [Fact]
    public void Given_event_history_when_order_is_rehydrated_then_only_history_defines_state()
    {
        var orderId = Guid.CreateVersion7();
        var productId = Guid.CreateVersion7();
        var orderDate = DateTime.UtcNow;
        var events = new IDomainEvent[]
        {
            new OrderPlacedDomainEvent(orderId, orderDate, 100m, productId, "Product", 1, DateTime.UtcNow),
            new OrderCancelledDomainEvent(orderId, "customer request", DateTime.UtcNow),
            new OrderShippedDomainEvent(orderId, "manual override", DateTime.UtcNow)
        };

        var order = new Order(events);

        order.Id.ShouldBe(orderId);
        order.OrderDate.ShouldBe(orderDate);
        order.TotalAmount.ShouldBe(100m);
        order.ProductId.ShouldBe(productId);
        order.ProductName.ShouldBe("Product");
        order.Quantity.ShouldBe(1);
        order.Status.ShouldBe(OrderStatus.Shipped);
        order.Version.ShouldBe(events.Length);
        order.DomainEvents.ShouldBeEmpty();
    }

    [Fact]
    public void Given_an_unknown_event_when_replaying_order_history_then_reconstruction_fails()
    {
        var history = new IDomainEvent[] { new UnknownOrderEvent() };

        Should.Throw<InvalidOperationException>(() => new Order(history))
            .Message.ShouldContain(nameof(UnknownOrderEvent));
    }

    private sealed record UnknownOrderEvent : IDomainEvent
    {
        public Guid EventId { get; } = Guid.NewGuid();
        public DateTime OccurredOn { get; } = DateTime.UtcNow;
    }

    [Fact]
    public void Given_pending_events_when_commit_is_confirmed_then_version_advances_and_events_clear()
    {
        var order = CreateOrder();

        order.MarkChangesAsCommitted(1);

        order.Version.ShouldBe(1);
        order.DomainEvents.ShouldBeEmpty();
    }

    [Fact]
    public void Given_a_replayed_order_when_commit_is_retried_then_the_original_pending_batch_is_confirmed()
    {
        var id = Guid.NewGuid();
        var now = DateTime.UtcNow;
        var order = new Order([new OrderPlacedDomainEvent(id, now, 100m, Guid.NewGuid(), "Product", 1, now)]);
        order.Ship("shipped", TransitionAt);
        order.Deliver("delivered", TransitionAt.AddHours(1));
        var pending = order.DomainEvents.ToArray();

        Should.Throw<InvalidOperationException>(() => order.MarkChangesAsCommitted(2));

        order.Version.ShouldBe(1);
        order.Status.ShouldBe(OrderStatus.Delivered);
        pending.Length.ShouldBe(2);
        pending[0].ShouldBeOfType<OrderShippedDomainEvent>().Reason.ShouldBe("shipped");
        pending[1].ShouldBeOfType<OrderDeliveredDomainEvent>().Reason.ShouldBe("delivered");
        order.DomainEvents.First().ShouldBeSameAs(pending[0]);
        order.DomainEvents.Last().ShouldBeSameAs(pending[1]);

        order.MarkChangesAsCommitted(3);

        order.Version.ShouldBe(3);
        order.DomainEvents.ShouldBeEmpty();
    }

    [Fact]
    public void Given_no_pending_events_when_same_commit_is_confirmed_again_then_state_is_unchanged()
    {
        var order = CreateOrder();
        order.MarkChangesAsCommitted(1);

        order.MarkChangesAsCommitted(1);

        order.Version.ShouldBe(1);
        order.DomainEvents.ShouldBeEmpty();
    }

    [Fact]
    public void Given_pending_events_when_commit_version_is_inconsistent_then_state_is_preserved()
    {
        var order = CreateOrder();

        Should.Throw<InvalidOperationException>(() => order.MarkChangesAsCommitted(2));

        order.Version.ShouldBe(0);
        order.DomainEvents.Count.ShouldBe(1);
    }

    private static Order CreateOrder()
        => new(PlacedAt.UtcDateTime, 100m, Guid.CreateVersion7(), "Product", 1, PlacedAt);

    private static bool ChangeState(Order order, OrderStatus targetStatus, string reason)
        => targetStatus switch
        {
            OrderStatus.Cancelled => order.Cancel(reason, TransitionAt),
            OrderStatus.Shipped => order.Ship(reason, TransitionAt),
            OrderStatus.Delivered => order.Deliver(reason, TransitionAt),
            _ => throw new ArgumentOutOfRangeException(nameof(targetStatus), targetStatus, null)
        };

    private static string GetReason(IDomainEvent @event)
        => @event switch
        {
            OrderCancelledDomainEvent cancelled => cancelled.Reason,
            OrderShippedDomainEvent shipped => shipped.Reason,
            OrderDeliveredDomainEvent delivered => delivered.Reason,
            _ => throw new InvalidOperationException($"Unexpected event type {@event.GetType().Name}.")
        };
}
