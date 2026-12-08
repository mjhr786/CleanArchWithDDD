using Ordering.Domain.Abstractions;

namespace Ordering.Domain.UnitTests.Abstractions;

public class AggregateRootTests
{
    private sealed record SomethingHappened(DateTimeOffset OccurredAt) : IDomainEvent;

    private sealed class Sample(Guid id) : AggregateRoot<Guid>(id)
    {
        public void DoSomething() => Raise(new SomethingHappened(DateTimeOffset.UnixEpoch));

        public void RaiseNull() => Raise(null!);
    }

    [Fact]
    public void New_aggregate_has_no_domain_events()
    {
        new Sample(Guid.NewGuid()).DomainEvents.Should().BeEmpty();
    }

    [Fact]
    public void Raised_events_are_collected_in_order()
    {
        var sample = new Sample(Guid.NewGuid());

        sample.DoSomething();
        sample.DoSomething();

        sample.DomainEvents.Should().HaveCount(2).And.AllBeOfType<SomethingHappened>();
    }

    [Fact]
    public void ClearDomainEvents_removes_all_events()
    {
        var sample = new Sample(Guid.NewGuid());
        sample.DoSomething();

        sample.ClearDomainEvents();

        sample.DomainEvents.Should().BeEmpty();
    }

    [Fact]
    public void Raising_null_is_rejected()
    {
        var act = () => new Sample(Guid.NewGuid()).RaiseNull();

        act.Should().Throw<ArgumentNullException>();
    }

    [Fact]
    public void DomainEvents_view_cannot_be_used_to_edit_the_list()
    {
        var sample = new Sample(Guid.NewGuid());

        sample.DomainEvents.Should().NotBeAssignableTo<List<IDomainEvent>>();
    }
}
