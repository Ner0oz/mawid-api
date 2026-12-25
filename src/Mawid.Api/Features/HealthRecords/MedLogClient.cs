using System.Net;
using System.Net.Http.Headers;
using Microsoft.Extensions.Options;

namespace Mawid.Api.Features.HealthRecords;

public sealed class MedLogClient
{
    private readonly HttpClient _http;

    public MedLogClient(HttpClient http, IOptions<MedLogOptions> options)
    {
        _http = http;
        _http.Timeout = TimeSpan.FromSeconds(10);
        if (options.Value.IsConfigured)
        {
            _http.BaseAddress = new Uri($"{options.Value.BaseUrl!.TrimEnd('/')}/api/v1/clinic/");
        }
    }

    public async Task<HealthRecordResponse> GetRecordAsync(string visitToken, CancellationToken cancellationToken)
    {
        using var response = await SendAsync(HttpMethod.Get, "record", null, visitToken, cancellationToken);
        response.EnsureSuccessStatusCode();
        return await ReadAsync<HealthRecordResponse>(response, cancellationToken);
    }

    public async Task<PrescribeResponse> PrescribeAsync(string visitToken, PrescribeRequest prescription, CancellationToken cancellationToken)
    {
        using var response = await SendAsync(HttpMethod.Post, "prescriptions", prescription, visitToken, cancellationToken);
        // 409 is a normal answer: not saved, with the warnings to show.
        if (response.StatusCode != HttpStatusCode.Conflict)
        {
            response.EnsureSuccessStatusCode();
        }

        return await ReadAsync<PrescribeResponse>(response, cancellationToken);
    }

    /// <summary>
    /// Whether MedLog answers. On a free host it sleeps when idle and takes about a minute to wake,
    /// and asking is also what wakes it.
    /// </summary>
    public async Task<bool> IsAwakeAsync(CancellationToken cancellationToken)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(5));
        try
        {
            using var response = await _http.GetAsync(new Uri("/health", UriKind.Relative), timeout.Token);
            return response.IsSuccessStatusCode;
        }
        catch (Exception e) when (e is HttpRequestException || (e is OperationCanceledException && !cancellationToken.IsCancellationRequested))
        {
            return false;
        }
    }

    private async Task<HttpResponseMessage> SendAsync(
        HttpMethod method, string path, object? body, string visitToken, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(method, new Uri(path, UriKind.Relative));
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", visitToken);
        request.Content = body is null ? null : JsonContent.Create(body);
        return await _http.SendAsync(request, cancellationToken);
    }

    private static async Task<T> ReadAsync<T>(HttpResponseMessage response, CancellationToken cancellationToken) =>
        await response.Content.ReadFromJsonAsync<T>(cancellationToken) ?? throw new HttpRequestException("MedLog sent an empty reply.");
}
