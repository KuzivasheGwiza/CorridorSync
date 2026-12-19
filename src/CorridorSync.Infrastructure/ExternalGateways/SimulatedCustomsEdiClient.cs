using System.Net.Http.Json;
using CorridorSync.Application.Abstractions;

namespace CorridorSync.Infrastructure.ExternalGateways;

public sealed class SimulatedCustomsEdiClient(HttpClient httpClient) : ICustomsEdiGateway
{
    public async Task<string> SubmitAsync(string payload, string idempotencyKey, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "api/v1/simulator/edi/SARS")
        {
            Content = JsonContent.Create(new { payload })
        };
        request.Headers.Add("Idempotency-Key", idempotencyKey);
        using var response = await httpClient.SendAsync(request, cancellationToken);
        response.EnsureSuccessStatusCode();
        var result = await response.Content.ReadFromJsonAsync<EdiResponse>(cancellationToken);
        return result?.Mrn ?? throw new InvalidOperationException("EDI response did not contain an MRN.");
    }
    private sealed record EdiResponse(string Mrn);
}
