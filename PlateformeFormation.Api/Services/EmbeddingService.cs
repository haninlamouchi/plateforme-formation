using System.Text;
using System.Text.Json;

namespace PlateformeFormation.Api.Services;

public class EmbeddingService : IEmbeddingService
{
    public const int Dimensions = 768;

    private const string Model = "gemini-embedding-001";
    private const int MaxRetries = 4;

    private readonly HttpClient _http;
    private readonly string _apiKey;

    public EmbeddingService(IHttpClientFactory factory, IConfiguration config)
    {
        _http = factory.CreateClient();
        _http.Timeout = TimeSpan.FromSeconds(30);
        _apiKey = config["Gemini:ApiKey"]
            ?? throw new InvalidOperationException("Gemini:ApiKey not configured.");
    }

    public async Task<float[]> GetEmbeddingAsync(string text, CancellationToken ct = default, bool isQuery = false)
    {
        var body = JsonSerializer.Serialize(new
        {
            model = $"models/{Model}",
            content = new { parts = new[] { new { text } } },
            taskType = isQuery ? "RETRIEVAL_QUERY" : "RETRIEVAL_DOCUMENT",
            outputDimensionality = Dimensions
        });

        for (var attempt = 0; ; attempt++)
        {
            using var request = new HttpRequestMessage(HttpMethod.Post,
                $"https://generativelanguage.googleapis.com/v1beta/models/{Model}:embedContent");
            request.Headers.Add("x-goog-api-key", _apiKey);
            request.Content = new StringContent(body, Encoding.UTF8, "application/json");

            var response = await _http.SendAsync(request, ct);
            var json = await response.Content.ReadAsStringAsync(ct);

            // Rate limited (free tier): wait and retry instead of failing.
            if ((int)response.StatusCode == 429 && attempt < MaxRetries)
            {
                await Task.Delay(TimeSpan.FromSeconds(3 * (attempt + 1)), ct);
                continue;
            }

            if (!response.IsSuccessStatusCode)
                throw new InvalidOperationException(
                    $"Gemini embedding request failed ({(int)response.StatusCode}): {json}");

            using var doc = JsonDocument.Parse(json);
            var vector = doc.RootElement.GetProperty("embedding").GetProperty("values")
                .EnumerateArray().Select(e => e.GetSingle()).ToArray();
            return Normalize(vector);
        }
    }

    // Reduced-dimension vectors are not unit length, so normalize them.
    private static float[] Normalize(float[] v)
    {
        var norm = MathF.Sqrt(v.Sum(x => x * x));
        return norm == 0 ? v : v.Select(x => x / norm).ToArray();
    }
}