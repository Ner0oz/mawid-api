using Mawid.Domain;
using Shouldly;
using Xunit;

namespace Mawid.UnitTests;

public class AppointmentTests
{
    private static readonly DateTimeOffset Now = new(2027, 1, 10, 9, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Start = Now.AddDays(1);

    [Fact]
    public void Booking_holds_the_time_for_10_minutes()
    {
        var appointment = Book();

        appointment.Status.ShouldBe(AppointmentStatus.Held);
        appointment.HoldExpiresAtUtc.ShouldBe(Now.AddMinutes(10));
        appointment.EndsAtUtc.ShouldBe(Start.AddMinutes(30));
    }

    [Fact]
    public void Free_visit_is_confirmed_at_once()
    {
        var appointment = Book(fee: 0);

        appointment.Status.ShouldBe(AppointmentStatus.Confirmed);
        appointment.HoldExpiresAtUtc.ShouldBeNull();
    }

    [Fact]
    public void Hold_can_be_confirmed_until_it_expires()
    {
        Book().TryConfirm(Now.AddMinutes(10).AddTicks(-1)).ShouldBeTrue();
        Book().TryConfirm(Now.AddMinutes(10)).ShouldBeFalse();
    }

    [Fact]
    public void Patient_can_cancel_only_before_the_start()
    {
        Book().TryCancelByPatient(Start.AddTicks(-1)).ShouldBeTrue();
        Book().TryCancelByPatient(Start).ShouldBeFalse();
    }

    [Fact]
    public void Visit_goes_from_confirmed_to_checked_in_to_completed()
    {
        var appointment = Book(fee: 0);

        appointment.TryComplete().ShouldBeFalse();
        appointment.TryCheckIn().ShouldBeTrue();
        appointment.TryCancelByClinic().ShouldBeFalse();
        appointment.TryComplete().ShouldBeTrue();
        appointment.Status.ShouldBe(AppointmentStatus.Completed);
    }

    [Fact]
    public void No_show_is_possible_only_after_the_start()
    {
        Book(fee: 0).TryMarkNoShow(Start.AddTicks(-1)).ShouldBeFalse();
        Book(fee: 0).TryMarkNoShow(Start).ShouldBeTrue();
    }

    [Fact]
    public void Unpaid_hold_cannot_be_checked_in() => Book().TryCheckIn().ShouldBeFalse();

    private static Appointment Book(int fee = 20_000) => Appointment.Book(
        new Service { NameEn = "Visit", NameAr = "زيارة", DurationMinutes = 30, FeeHalalas = fee }, Guid.NewGuid(), Start, Now, null);
}
