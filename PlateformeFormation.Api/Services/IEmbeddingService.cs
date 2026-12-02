namespace PlateformeFormation.Api.Services;

public interface IEmbeddingService
{
    // isQuery = true for a user question, false (default) for document chunks.
    Task<float[]> GetEmbeddingAsync(string text, CancellationToken ct = default, bool isQuery = false);
}