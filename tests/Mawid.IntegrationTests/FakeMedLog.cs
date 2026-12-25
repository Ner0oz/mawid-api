using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Json;

namespace Mawid.IntegrationTests;

/// <summary>Stands in for MedLog's server and remembers what it was sent.</summary>
public sealed class FakeMedLog : HttpMessageHandler
{
    public const string BaseUrl = "http://medlog.test";
    public const string SigningKey = "test-only-key-shared-with-medlog-0123456789";

    private static readonly string[] EveningOnly = ["18:00"];

    private readonly ConcurrentQueue<(string Request, string Token)> _requests = new();

    public IReadOnlyCollection<(string Request, string Token)> Requests => _requests;

    public bool IsDown { get; set; }

    /// <summary>Makes the next prescriptions come back with a warning unless the doctor accepts it.</summary>
    public bool Clashes { get; set; }

    public void Reset()
    {
        _requests.Clear();
        IsDown = false;
        Clashes = false;
    }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        if (IsDown)
        {
            throw new HttpRequestException("MedLog is down.");
        }

        if (request.RequestUri!.AbsolutePath == "/health")
        {
            return new HttpResponseMessage(HttpStatusCode.OK);
        }

        _requests.Enqueue(($"{request.Method} {request.RequestUri}", request.Headers.Authorization!.Parameter!));
        if (request.Method == HttpMethod.Get)
        {
            return Reply(HttpStatusCode.OK, new
            {
                name = "Sara Ali",
                hasDiabetes = true,
                hasHighBp = false,
                medications = new[] { new { name = "Warfarin", dosage = "5 mg", times = EveningOnly, startDate = "2027-01-01" } },
                bloodPressure = new[] { new { recordedAt = "2027-01-09T08:00:00Z", value1 = 130, value2 = 85, unit = "mmHg" } },
                bloodSugar = Array.Empty<object>(),
            });
        }

        var accepted = (await request.Content!.ReadAsStringAsync(cancellationToken)).Contains("\"acceptWarnings\":true", StringComparison.Ordinal);
        var saved = accepted || !Clashes;
        var warnings = Clashes ? new[] { new { with = "Warfarin", severity = "high", summary = "Bleeding" } } : [];
        return Reply(saved ? HttpStatusCode.Created : HttpStatusCode.Conflict, new { saved, warnings, notChecked = Array.Empty<string>(), doses = saved ? 10 : 0 });
    }

    private static HttpResponseMessage Reply(HttpStatusCode status, object body) => new(status) { Content = JsonContent.Create(body) };
}
