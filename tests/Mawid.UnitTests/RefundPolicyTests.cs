using Mawid.Domain;
using Shouldly;
using Xunit;

namespace Mawid.UnitTests;

public class RefundPolicyTests
{
    private static readonly DateTimeOffset Start = new(2027, 1, 17, 7, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData(24 * 60 + 1, true)]
    [InlineData(24 * 60, false)]
    [InlineData(23 * 60 + 59, false)]
    public void Patient_gets_a_refund_only_with_more_than_24_hours_notice(int minutesBefore, bool refundable) =>
        RefundPolicy.IsRefundable(Start, Start.AddMinutes(-minutesBefore), cancelledByClinic: false).ShouldBe(refundable);

    [Fact]
    public void Patient_always_gets_a_refund_when_the_clinic_cancels() =>
        RefundPolicy.IsRefundable(Start, Start.AddMinutes(-1), cancelledByClinic: true).ShouldBeTrue();
}
