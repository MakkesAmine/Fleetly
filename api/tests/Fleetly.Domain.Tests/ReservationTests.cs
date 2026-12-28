using Fleetly.Domain.Booking;
using Fleetly.Domain.Money;

namespace Fleetly.Domain.Tests;

public sealed class ReservationTests
{
    private static readonly DateTimeOffset Now = new(2027, 1, 14, 10, 0, 0, TimeSpan.Zero);

    private static Reservation New() => Reservation.Create(
        Guid.NewGuid(), "R-1", Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Gearbox.Manual, ReservationSource.Storefront,
        Now.AddDays(1), Now.AddDays(4), new PriceQuote(3, [new(3, 100_000)], 300_000, 2_000, 6_000, 1900, 58_140, 1_000, 365_140),
        500_000, PaymentPlan.Half, PaymentWay.Transfer, 183_000, "fr", Guid.NewGuid(), "", Now.AddHours(20), null, Now);

    [Fact]
    public void The_normal_life_of_a_reservation()
    {
        var reservation = New();
        reservation.Confirm(Now);
        reservation.Start();
        reservation.Extend(reservation.EndsAt.AddDays(1), 1);
        reservation.Complete();

        Assert.Equal(ReservationStatus.Completed, reservation.Status);
        Assert.Equal(4, reservation.BilledDays);
    }

    [Fact]
    public void An_expired_reservation_cannot_be_confirmed_and_a_started_one_cannot_be_cancelled()
    {
        var expired = New();
        expired.Expire();
        var started = New();
        started.Confirm(Now);
        started.Start();

        Assert.Throws<BusinessRuleException>(() => expired.Confirm(Now));
        Assert.Throws<BusinessRuleException>(() => started.Cancel(Now, "too late"));
        Assert.Throws<BusinessRuleException>(() => started.Expire());
    }

    [Fact]
    public void A_declared_transfer_gives_time_to_the_bank_but_never_after_the_departure()
    {
        var latest = Now.AddDays(1);
        var close = New();
        close.DeclareTransfer("VIR 1", Now, latest);
        Assert.Equal(latest, close.ExpiresAt);

        var far = New();
        far.DeclareTransfer("VIR 1", Now, Now.AddDays(30));
        Assert.Equal(Now.AddHours(72), far.ExpiresAt);
        far.DeclareTransfer("VIR 2", Now.AddHours(70), Now.AddDays(30)); // corrects the reference, not the deadline
        Assert.Equal(("VIR 2", Now.AddHours(72), Now), (far.TransferReference, far.ExpiresAt, far.TransferDeclaredAt));

        far.Confirm(Now);
        Assert.Throws<BusinessRuleException>(() => far.DeclareTransfer("VIR 3", Now, latest));
    }

    [Fact]
    public void Only_an_expired_reservation_is_taken_back()
    {
        var reservation = New();
        Assert.Throws<BusinessRuleException>(reservation.TakeBack);
        reservation.Expire();
        reservation.TakeBack();
        reservation.Confirm(Now);
        Assert.Equal(ReservationStatus.Confirmed, reservation.Status);
    }

    [Fact]
    public void A_deposit_is_settled_once_with_a_reason_and_within_its_amount()
    {
        Deposit New() => new() { AmountMillimes = 500_000, HeldAt = Now };

        Assert.Throws<BusinessRuleException>(() => New().Settle(500_001, "x", Now));
        Assert.Throws<BusinessRuleException>(() => New().Settle(1, " ", Now));
        var deposit = New();
        deposit.Settle(80_000, "Scratch", Now);
        Assert.Equal(DepositStatus.PartlyKept, deposit.Status);
        Assert.Throws<BusinessRuleException>(() => deposit.Settle(0, null, Now));
    }
}
