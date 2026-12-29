using System.Text.Json.Serialization;
using FluentValidation;
using Mawid.Api.Common;
using Mawid.Api.Features.Appointments;
using Mawid.Api.Features.Auth;
using Mawid.Api.Features.Availability;
using Mawid.Api.Features.Clinics;
using Mawid.Api.Features.Demo;
using Mawid.Api.Features.Doctors;
using Mawid.Api.Features.HealthRecords;
using Mawid.Api.Features.Payments;
using Mawid.Infrastructure;
using Scalar.AspNetCore;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddOpenApi(options =>
{
    options.AddDocumentTransformer((document, _, _) =>
    {
        document.Info.Title = "Mawid API";
        document.Info.Description = "Clinic appointments: find a doctor, hold a time, pay the fee and share a health record for the visit.";
        return Task.CompletedTask;
    });
    options.AddDocumentTransformer<BearerSecurityTransformer>();
    options.AddOperationTransformer<BearerSecurityTransformer>();
});
builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<ConcurrencyExceptionHandler>();
// Development would otherwise throw on malformed JSON and answer 500 instead of 400.
builder.Services.Configure<RouteHandlerOptions>(options => options.ThrowOnBadRequest = false);
builder.Services.ConfigureHttpJsonOptions(options =>
    options.SerializerOptions.Converters.Add(new JsonStringEnumConverter(namingPolicy: null, allowIntegerValues: false)));
builder.Services.AddValidatorsFromAssemblyContaining<Program>(ServiceLifetime.Singleton);
builder.Services.AddInfrastructure();
builder.Services.AddAuth();
builder.Services.AddHealthRecords();
builder.Services.AddScoped<AvailabilityService>();
builder.Services.AddScoped<BookingService>();

var app = builder.Build();

app.UseClientIpFromProxy();
// These two turn exceptions and empty error responses into ProblemDetails, so they come first.
app.UseExceptionHandler();
app.UseStatusCodePages();
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();

app.MapStaticAssets();
// The website from web/, when it has been built. The Dockerfile puts it in wwwroot.
app.MapFallbackToFile("/", "index.html").ExcludeFromDescription();
app.MapOpenApi();
app.MapScalarApiReference();
app.MapHealthChecks("/health");
// Shows which commit is live. Render sets the variable.
app.MapGet("/version", (IConfiguration configuration) => new { Commit = configuration["RENDER_GIT_COMMIT"] ?? "local" })
    .ExcludeFromDescription();

var api = app.MapGroup("/api/v1");
api.MapAuthEndpoints();
api.MapClinicEndpoints();
api.MapDoctorEndpoints();
api.MapAvailabilityEndpoints();
api.MapAppointmentEndpoints();
api.MapPaymentEndpoints();
api.MapHealthRecordEndpoints();
api.MapDemoEndpoints();

await app.PrepareDatabaseAsync();
await app.RunAsync();
