using Inventory.Domain.Reservations;
using Inventory.Domain.Reservations.Events;
using Inventory.Domain.Stock;
using Inventory.Domain.Stock.Events;

namespace Inventory.Domain.UnitTests;

/// <summary>
/// Inventory's invariants, one test per rule. The numbering (INV-INV-nn) is the one used in the docs
/// (docs/07-integration/bounded-context-integration.md) and in the XML comments of the model.
/// </summary>
public class StockModelTests
{
    private static readonly DateTimeOffset Now = new(2026, 3, 1, 10, 0, 0, TimeSpan.Zero);

    private static Sku S(string value) => Sku.Create(value).Value;

    private static Quantity Q(int value) => Quantity.Create(value).Value;

    private static StockItem Item(string sku, int onHand) => StockItem.Create(S(sku), onHand).Value;

    private static Dictionary<Sku, StockItem> Items(params StockItem[] items) => items.ToDictionary(item => item.Id);

    // ---- value objects --------------------------------------------------------------------------------------------

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(int.MinValue)]
    public void INV_INV_02_a_quantity_must_be_greater_than_zero(int value)
    {
        Quantity.Create(value).Error.Should().Be(StockErrors.InvalidQuantity);
    }

    [Fact]
    public void A_positive_quantity_is_accepted_and_compared_by_value()
    {
        Q(3).Should().Be(Q(3));
        Q(3).Should().NotBe(Q(4));
    }

    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    [InlineData("AB")]
    [InlineData("-ABC")]
    [InlineData("HAS SPACE")]
    public void A_malformed_sku_is_rejected(string value)
    {
        Sku.Create(value).Error.Should().Be(StockErrors.InvalidSku);
    }

    [Fact]
    public void A_sku_is_normalised_so_case_and_padding_do_not_create_two_identities()
    {
        S(" mug-white ").Should().Be(S("MUG-WHITE"));
        S("mug-white").Value.Should().Be("MUG-WHITE");
    }

    // ---- StockItem: INV-INV-01, 03, 04 -----------------------------------------------------------------------------

    [Fact]
    public void INV_INV_04_a_stock_item_cannot_start_with_negative_stock()
    {
        StockItem.Create(S("MUG-WHITE"), -1).Error.Should().Be(StockErrors.NegativeOnHand);
    }

    [Fact]
    public void A_new_stock_item_has_everything_available()
    {
        var item = Item("MUG-WHITE", 5);

        (item.OnHand, item.Reserved, item.Available).Should().Be((5, 0, 5));
    }

    [Fact]
    public void INV_INV_01_reserving_more_than_available_is_refused_and_changes_nothing()
    {
        var item = Item("MUG-WHITE", 5);
        item.Reserve(Q(3)).IsSuccess.Should().BeTrue();

        var result = item.Reserve(Q(3));

        result.Error.Should().Be(StockErrors.InsufficientStock);
        (item.Reserved, item.Available).Should().Be((3, 2));
    }

    [Fact]
    public void Reserving_exactly_what_is_available_is_allowed_and_leaves_zero_available()
    {
        var item = Item("MUG-WHITE", 2);

        item.Reserve(Q(2)).IsSuccess.Should().BeTrue();

        item.Available.Should().Be(0);
    }

    [Fact]
    public void INV_INV_03_releasing_more_than_is_reserved_is_refused_and_changes_nothing()
    {
        var item = Item("MUG-WHITE", 5);
        item.Reserve(Q(2));

        var result = item.Release(Q(3));

        result.Error.Should().Be(StockErrors.ReleaseExceedsReserved);
        item.Reserved.Should().Be(2);
    }

    [Fact]
    public void Releasing_gives_the_units_back_to_available()
    {
        var item = Item("MUG-WHITE", 5);
        item.Reserve(Q(4));

        item.Release(Q(3)).IsSuccess.Should().BeTrue();

        (item.Reserved, item.Available).Should().Be((1, 4));
    }

    [Fact]
    public void INV_INV_04_available_never_goes_negative_whatever_the_sequence_of_operations()
    {
        var item = Item("MUG-WHITE", 3);
        var random = new Random(12345);

        for (var i = 0; i < 500; i++)
        {
            var quantity = Q(random.Next(1, 5));
            _ = random.Next(3) switch
            {
                0 => item.Reserve(quantity),
                1 => item.Release(quantity),
                _ => item.Replenish(quantity, Now),
            };

            item.Available.Should().BeGreaterThanOrEqualTo(0);
            item.Reserved.Should().BeGreaterThanOrEqualTo(0);
        }
    }

    [Fact]
    public void Replenishing_adds_to_stock_and_raises_StockReplenished()
    {
        var item = Item("MUG-WHITE", 1);

        item.Replenish(Q(4), Now).IsSuccess.Should().BeTrue();

        item.OnHand.Should().Be(5);
        var raised = item.DomainEvents.Should().ContainSingle().Subject.Should().BeOfType<StockReplenished>().Subject;
        (raised.Sku, raised.Added, raised.NewOnHand, raised.OccurredAt).Should().Be((S("MUG-WHITE"), Q(4), 5, Now));
    }

    [Fact]
    public void Stock_items_are_equal_when_their_sku_is_equal()
    {
        Item("MUG-WHITE", 1).Should().Be(Item("MUG-WHITE", 99));
        Item("MUG-WHITE", 1).Should().NotBe(Item("MUG-BLACK", 1));
    }

    // ---- reservation: INV-INV-05..07 -------------------------------------------------------------------------------

    [Fact]
    public void Reserving_several_lines_changes_every_stock_item_and_raises_StockReserved()
    {
        var mug = Item("MUG-WHITE", 5);
        var shirt = Item("TSHIRT-BLUE-M", 10);
        var id = new ReservationId(Guid.NewGuid());

        var reservation = StockReservationService.Reserve(id, [(S("MUG-WHITE"), Q(2)), (S("TSHIRT-BLUE-M"), Q(3))], Items(mug, shirt), Now);

        reservation.Status.Should().Be(ReservationStatus.Reserved);
        reservation.Id.Should().Be(id);
        reservation.Lines.Select(line => (line.Sku.Value, line.Quantity.Value)).Should().BeEquivalentTo([("MUG-WHITE", 2), ("TSHIRT-BLUE-M", 3)]);
        (mug.Reserved, shirt.Reserved).Should().Be((2, 3));
        reservation.DomainEvents.Should().ContainSingle().Which.Should().BeOfType<StockReserved>()
            .Which.Lines.Should().HaveCount(2);
    }

    [Fact]
    public void INV_INV_05_when_the_second_line_does_not_fit_the_first_line_is_not_reserved_either()
    {
        var shirt = Item("TSHIRT-BLUE-M", 10);
        var mug = Item("MUG-WHITE", 1);

        var reservation = StockReservationService.Reserve(
            new ReservationId(Guid.NewGuid()),
            [(S("TSHIRT-BLUE-M"), Q(2)), (S("MUG-WHITE"), Q(5))],
            Items(shirt, mug),
            Now);

        reservation.Status.Should().Be(ReservationStatus.Failed);
        reservation.Failure.Should().Be(ReservationFailure.InsufficientStock);
        reservation.FailedSku.Should().Be(S("MUG-WHITE"));
        reservation.Lines.Should().BeEmpty();
        (shirt.Reserved, mug.Reserved).Should().Be((0, 0), "all or nothing: not even in memory is there a half-reserved state");
        reservation.DomainEvents.Should().ContainSingle().Which.Should().BeOfType<StockReservationFailed>()
            .Which.Reason.Should().Be(ReservationFailure.InsufficientStock);
    }

    [Fact]
    public void A_sku_inventory_does_not_stock_fails_the_whole_reservation()
    {
        var shirt = Item("TSHIRT-BLUE-M", 10);

        var reservation = StockReservationService.Reserve(
            new ReservationId(Guid.NewGuid()),
            [(S("TSHIRT-BLUE-M"), Q(1)), (S("GHOST-ITEM"), Q(1))],
            Items(shirt),
            Now);

        reservation.Failure.Should().Be(ReservationFailure.UnknownSku);
        reservation.FailedSku.Should().Be(S("GHOST-ITEM"));
        shirt.Reserved.Should().Be(0);
    }

    [Fact]
    public void The_same_sku_on_two_lines_is_reserved_as_one_summed_line()
    {
        var mug = Item("MUG-WHITE", 3);

        var reservation = StockReservationService.Reserve(new ReservationId(Guid.NewGuid()), [(S("MUG-WHITE"), Q(2)), (S("MUG-WHITE"), Q(1))], Items(mug), Now);

        reservation.Status.Should().Be(ReservationStatus.Reserved);
        reservation.Lines.Should().ContainSingle().Which.Quantity.Should().Be(Q(3));
        mug.Available.Should().Be(0);
    }

    [Fact]
    public void The_same_sku_on_two_lines_is_checked_against_the_SUM_not_line_by_line()
    {
        var mug = Item("MUG-WHITE", 2);

        var reservation = StockReservationService.Reserve(new ReservationId(Guid.NewGuid()), [(S("MUG-WHITE"), Q(2)), (S("MUG-WHITE"), Q(1))], Items(mug), Now);

        reservation.Status.Should().Be(ReservationStatus.Failed);
        mug.Reserved.Should().Be(0);
    }

    [Fact]
    public void A_reservation_without_lines_is_a_programming_error()
    {
        var act = () => StockReservationService.Reserve(new ReservationId(Guid.NewGuid()), [], Items(), Now);

        act.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void INV_INV_06_releasing_a_held_reservation_gives_every_line_back_and_raises_StockReleased()
    {
        var mug = Item("MUG-WHITE", 5);
        var shirt = Item("TSHIRT-BLUE-M", 10);
        var items = Items(mug, shirt);
        var reservation = StockReservationService.Reserve(new ReservationId(Guid.NewGuid()), [(S("MUG-WHITE"), Q(2)), (S("TSHIRT-BLUE-M"), Q(3))], items, Now);
        reservation.ClearDomainEvents();

        var released = StockReservationService.Release(reservation, items, Now);

        released.Should().BeTrue();
        reservation.Status.Should().Be(ReservationStatus.Released);
        (mug.Reserved, shirt.Reserved).Should().Be((0, 0));
        reservation.DomainEvents.Should().ContainSingle().Which.Should().BeOfType<StockReleased>();
    }

    [Fact]
    public void INV_INV_06_releasing_twice_is_a_no_op_the_second_time()
    {
        var mug = Item("MUG-WHITE", 5);
        var items = Items(mug);
        var reservation = StockReservationService.Reserve(new ReservationId(Guid.NewGuid()), [(S("MUG-WHITE"), Q(2))], items, Now);
        StockReservationService.Release(reservation, items, Now);
        reservation.ClearDomainEvents();

        var again = StockReservationService.Release(reservation, items, Now);

        again.Should().BeFalse();
        mug.Reserved.Should().Be(0, "no double release, so no negative reserved count");
        reservation.DomainEvents.Should().BeEmpty();
    }

    [Fact]
    public void Releasing_a_failed_reservation_does_nothing_because_it_holds_nothing()
    {
        var mug = Item("MUG-WHITE", 1);
        var items = Items(mug);
        var failed = StockReservationService.Reserve(new ReservationId(Guid.NewGuid()), [(S("MUG-WHITE"), Q(9))], items, Now);

        StockReservationService.Release(failed, items, Now).Should().BeFalse();

        failed.Status.Should().Be(ReservationStatus.Failed);
    }

    [Fact]
    public void Releasing_when_the_stock_item_is_gone_is_a_bug_and_throws()
    {
        var items = Items(Item("MUG-WHITE", 5));
        var reservation = StockReservationService.Reserve(new ReservationId(Guid.NewGuid()), [(S("MUG-WHITE"), Q(2))], items, Now);

        var act = () => StockReservationService.Release(reservation, Items(), Now);

        act.Should().Throw<InvalidOperationException>();
    }
}
