using System.Net;
using Mawid.Api.Features.Appointments;
using Mawid.Api.Features.Payments;
using Mawid.Domain;
using Mawid.Infrastructure.Jobs;
using Mawid.Infrastructure.Payments;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using Xunit;

namespace Mawid.IntegrationTests;

public sealed class PaymentTests(DatabaseFixture fixture) : IntegrationTest(fixture)
{
    private const int Fee = 20_000;

    private FakePaymentGateway Gateway => Fixture.Factory.Gateway;

    [Fact]
    public async Task Verified_payment_confirms_the_appointment()
    {
        var visit = await HoldAsync();
        visit.Payment.AmountHalalas.ShouldBe(Fee);
        visit.Payment.PublishableKey.ShouldBe("pk_test_fake");

        var appointment = await ReadAsync<AppointmentResponse>(await VerifyAsync(visit, Pay(visit)));

        appointment.Status.ShouldBe(AppointmentStatus.Confirmed);
        appointment.PaymentStatus.ShouldBe(PaymentStatus.Paid);
    }

    [Fact]
    public async Task Starting_twice_returns_the_same_payment_even_in_parallel()
    {
        var visit = await HoldAsync();

        var responses = await Task.WhenAll(Enumerable.Range(0, 5)
            .Select(_ => PostAsync($"/appointments/{visit.AppointmentId}/payments", null, visit.Patient)));

        foreach (var response in responses)
        {
            (await ReadAsync<StartPaymentResponse>(response)).PaymentId.ShouldBe(visit.Payment.PaymentId);
        }
    }

    [Fact]
    public async Task Webhook_confirms_alone_and_repeats_or_a_late_verify_change_nothing()
    {
        var visit = await HoldAsync();
        var paid = Pay(visit);

        (await SendWebhookAsync(paid)).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await GetAppointmentAsync(visit)).Status.ShouldBe(AppointmentStatus.Confirmed);

        (await SendWebhookAsync(paid)).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await ReadAsync<AppointmentResponse>(await VerifyAsync(visit, paid))).PaymentStatus.ShouldBe(PaymentStatus.Paid);
        Gateway.Refunds.ShouldBeEmpty();
    }

    [Fact]
    public async Task Webhooks_and_verify_calls_in_parallel_confirm_once()
    {
        var visit = await HoldAsync();
        var paid = Pay(visit);

        var responses = await Task.WhenAll(Enumerable.Range(0, 10).Select(i => i % 2 == 0 ? SendWebhookAsync(paid) : VerifyAsync(visit, paid)));

        responses.ShouldAllBe(r => r.StatusCode == HttpStatusCode.OK);
        (await GetAppointmentAsync(visit)).PaymentStatus.ShouldBe(PaymentStatus.Paid);
        Gateway.Refunds.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("wrong-secret-token")]
    [InlineData("")]
    [InlineData(null)]
    public async Task Webhook_without_the_secret_is_refused(string? secret)
    {
        var visit = await HoldAsync();

        await ShouldBeProblemAsync(await SendWebhookAsync(Pay(visit), secret), HttpStatusCode.Unauthorized);

        (await GetAppointmentAsync(visit)).Status.ShouldBe(AppointmentStatus.Held);
    }

    [Fact]
    public async Task Webhook_that_lies_about_the_status_confirms_nothing()
    {
        var visit = await HoldAsync();
        var unpaid = Gateway.Add(visit.Payment.PaymentId, Fee, GatewayStatus.Pending);

        await SendWebhookAsync(unpaid);

        (await GetAppointmentAsync(visit)).Status.ShouldBe(AppointmentStatus.Held);
    }

    [Theory]
    [InlineData(100, "SAR")]
    [InlineData(Fee, "USD")]
    public async Task Wrong_amount_or_currency_is_refunded_and_confirms_nothing(int amount, string currency)
    {
        var visit = await HoldAsync();
        var wrong = Gateway.Add(visit.Payment.PaymentId, amount, currency: currency);

        var appointment = await ReadAsync<AppointmentResponse>(await VerifyAsync(visit, wrong));

        appointment.Status.ShouldBe(AppointmentStatus.Held);
        appointment.PaymentStatus.ShouldBe(PaymentStatus.Pending);
        Gateway.Refunds.ShouldBe([wrong]);
        // The right amount still works afterwards.
        (await ReadAsync<AppointmentResponse>(await VerifyAsync(visit, Pay(visit)))).Status.ShouldBe(AppointmentStatus.Confirmed);
    }

    [Fact]
    public async Task Payment_after_the_hold_ran_out_is_refunded()
    {
        var visit = await HoldAsync();
        Clock.Advance(TimeSpan.FromMinutes(10));

        var appointment = await ReadAsync<AppointmentResponse>(await VerifyAsync(visit, Pay(visit)));

        appointment.Status.ShouldNotBe(AppointmentStatus.Confirmed);
        appointment.PaymentStatus.ShouldBe(PaymentStatus.Refunded);
        Gateway.Refunds.Count.ShouldBe(1);
    }

    [Fact]
    public async Task Second_payment_for_one_visit_is_refunded_and_the_first_one_kept()
    {
        var visit = await HoldAsync();
        await VerifyAsync(visit, Pay(visit));
        var second = Pay(visit);

        await SendWebhookAsync(second);
        await SendWebhookAsync(second);

        Gateway.Refunds.ShouldBe([second]);
        (await GetAppointmentAsync(visit)).PaymentStatus.ShouldBe(PaymentStatus.Paid);
    }

    [Fact]
    public async Task Failed_card_can_be_tried_again()
    {
        var visit = await HoldAsync();
        await SendWebhookAsync(Gateway.Add(visit.Payment.PaymentId, Fee, GatewayStatus.Failed));
        (await GetAppointmentAsync(visit)).PaymentStatus.ShouldBe(PaymentStatus.Failed);

        (await ReadAsync<AppointmentResponse>(await VerifyAsync(visit, Pay(visit)))).Status.ShouldBe(AppointmentStatus.Confirmed);
    }

    [Fact]
    public async Task Payment_made_for_another_visit_is_not_accepted()
    {
        var visit = await HoldAsync();

        await ShouldHaveFieldErrorsAsync(await VerifyAsync(visit, Gateway.Add(Guid.NewGuid(), Fee)), "MoyasarPaymentId");
        await ShouldHaveFieldErrorsAsync(await VerifyAsync(visit, Gateway.Add(null, Fee)), "MoyasarPaymentId");
        await ShouldHaveFieldErrorsAsync(await VerifyAsync(visit, Guid.NewGuid()), "MoyasarPaymentId");

        (await GetAppointmentAsync(visit)).Status.ShouldBe(AppointmentStatus.Held);
    }

    [Fact]
    public async Task Another_patient_cannot_start_or_verify_my_payment()
    {
        var visit = await HoldAsync();
        var stranger = visit with { Patient = await CreatePatientAsync("stranger@example.com") };

        await ShouldBeProblemAsync(await PostAsync($"/appointments/{visit.AppointmentId}/payments", null, stranger.Patient), HttpStatusCode.NotFound);
        await ShouldBeProblemAsync(await VerifyAsync(stranger, Pay(visit)), HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Paid_or_expired_appointment_cannot_be_paid_again()
    {
        var visit = await HoldAsync();
        await VerifyAsync(visit, Pay(visit));

        await ShouldBeProblemAsync(await PostAsync($"/appointments/{visit.AppointmentId}/payments", null, visit.Patient), HttpStatusCode.Conflict);
    }

    [Theory]
    [InlineData(25, false, true)]
    [InlineData(23, false, false)]
    [InlineData(23, true, true)]
    public async Task Cancelling_refunds_when_the_policy_allows(int hoursBefore, bool byClinic, bool refunded)
    {
        var visit = await HoldAsync();
        var paid = Pay(visit);
        await VerifyAsync(visit, paid);
        Clock.Advance(At(10, 0).AddHours(-hoursBefore) - Clock.GetUtcNow());
        var token = (await LoginAsync(byClinic ? "staff@example.com" : Sara.Email)).AccessToken;

        var cancelled = await ReadAsync<AppointmentResponse>(await PostAsync($"/appointments/{visit.AppointmentId}/cancel", null, token));

        cancelled.Status.ShouldBe(AppointmentStatus.Cancelled);
        cancelled.PaymentStatus.ShouldBe(refunded ? PaymentStatus.Refunded : PaymentStatus.Paid);
        Gateway.Refunds.ShouldBe(refunded ? [paid] : []);
    }

    [Fact]
    public async Task Refund_waits_while_the_gateway_is_down_and_the_job_finishes_it()
    {
        var visit = await HoldAsync();
        await VerifyAsync(visit, Pay(visit));
        Gateway.IsDown = true;

        var cancelled = await ReadAsync<AppointmentResponse>(await PostAsync($"/appointments/{visit.AppointmentId}/cancel", null, visit.Patient));
        cancelled.Status.ShouldBe(AppointmentStatus.Cancelled);
        cancelled.PaymentStatus.ShouldBe(PaymentStatus.RefundPending);

        Gateway.IsDown = false;
        await RunRefundJobAsync();
        await RunRefundJobAsync();

        (await GetAppointmentAsync(visit)).PaymentStatus.ShouldBe(PaymentStatus.Refunded);
        Gateway.Refunds.Count.ShouldBe(1);
    }

    private sealed record Visit(Guid AppointmentId, StartPaymentResponse Payment, string Patient);

    private async Task<Visit> HoldAsync()
    {
        var (doctorId, serviceId, _) = await CreateDoctorWithHoursAsync();
        var patient = await CreatePatientAsync();
        var appointment = await ReadAsync<AppointmentResponse>(await BookAsync(doctorId, serviceId, At(10, 0), patient));
        var payment = await ReadAsync<StartPaymentResponse>(await PostAsync($"/appointments/{appointment.Id}/payments", null, patient));
        return new Visit(appointment.Id, payment, patient);
    }

    private Guid Pay(Visit visit) => Gateway.Add(
        Guid.Parse(visit.Payment.Metadata[MoyasarGateway.PaymentIdMetadataKey]), visit.Payment.AmountHalalas);

    private Task<HttpResponseMessage> VerifyAsync(Visit visit, Guid moyasarPaymentId) =>
        PostAsync($"/payments/{visit.Payment.PaymentId}/verify", new VerifyPaymentRequest(moyasarPaymentId), visit.Patient);

    private Task<HttpResponseMessage> SendWebhookAsync(Guid moyasarPaymentId, string? secret = ApiFactory.WebhookSecret) =>
        PostAsync("/webhooks/moyasar", new { type = "payment_paid", secret_token = secret, live = false, data = new { id = moyasarPaymentId, status = "paid" } });

    private async Task<AppointmentResponse> GetAppointmentAsync(Visit visit) =>
        await ReadAsync<AppointmentResponse>(await GetAsync($"/appointments/{visit.AppointmentId}", visit.Patient));

    private async Task RunRefundJobAsync()
    {
        await using var scope = Fixture.Factory.Services.CreateAsyncScope();
        await RefundJob.RetryRefundsAsync(scope.ServiceProvider, Cancellation);
    }
}
