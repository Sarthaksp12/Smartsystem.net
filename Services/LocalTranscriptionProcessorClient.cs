using System.Net.Http.Json;
using System.Text.Json;
using Smartsystem.DTOs;

namespace Smartsystem.Services;

public sealed class LocalTranscriptionProcessorClient : ITranscriptionProcessorClient
{
    private readonly HttpClient _httpClient;

    public LocalTranscriptionProcessorClient(HttpClient httpClient)
    {
        _httpClient = httpClient;
    }

    public async Task<TranscriptionProcessorResponse> ProcessAsync(
        TranscriptionProcessorRequest request,
        CancellationToken cancellationToken)
    {
        using var response = await _httpClient.PostAsJsonAsync(
            "v1/process",
            request,
            cancellationToken);

        if (!response.IsSuccessStatusCode)
        {
            throw new LocalProcessorException(
                $"The local AI processor returned HTTP {(int)response.StatusCode}.");
        }

        try
        {
            var result = await response.Content.ReadFromJsonAsync<TranscriptionProcessorResponse>(
                cancellationToken);
            return result
                ?? throw new LocalProcessorException(
                    "The local AI processor returned an empty result.");
        }
        catch (JsonException exception)
        {
            throw new LocalProcessorException(
                $"The local AI processor returned invalid JSON: {exception.Message}");
        }
    }
}
