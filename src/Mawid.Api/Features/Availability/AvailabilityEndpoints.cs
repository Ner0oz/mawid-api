using Mawid.Domain;
using Microsoft.AspNetCore.Http.HttpResults;

namespace Mawid.Api.Features.Availability;

/// <param name="StartTimesUtc">Free start times in UTC, earliest first.</param>
public sealed record AvailabilityResponse(DateOnly Date, int DurationMinutes, IReadOnlyList<DateTimeOffset> StartTimesUtc);

public static class AvailabilityEndpoints
{
    public const int MaximumDaysAhead = 365;

    public static void MapAvailabilityEndpoints(this IEndpointRouteBuilder routes) =>
        routes.MapGet("/doctors/{id:guid}/availability", GetAsync)
            .WithTags("Availability")
            .ProducesProblem(StatusCodes.Status404NotFound)
            .WithSummary("Get free start times for a service on a date in Riyadh");

    private static async Task<Results<Ok<AvailabilityResponse>, NotFound, ValidationProblem>> GetAsync(
        Guid id, Guid serviceId, DateOnly date, AvailabilityService availability, TimeProvider clock, CancellationToken cancellationToken)
    {
        var today = RiyadhTime.DateOf(clock.GetUtcNow());
        if (date < today || date > today.AddDays(MaximumDaysAhead))
        {
            return TypedResults.ValidationProblem(new Dictionary<string, string[]>
            {
                ["Date"] = [$"Choose a date from today up to {MaximumDaysAhead} days ahead."],
            });
        }

        return await availability.FindServiceAsync(id, serviceId, cancellationToken) is { } service
            ? TypedResults.Ok(new AvailabilityResponse(
                date, service.DurationMinutes, await availability.GetStartTimesAsync(service, date, cancellationToken)))
            : TypedResults.NotFound();
    }
}
