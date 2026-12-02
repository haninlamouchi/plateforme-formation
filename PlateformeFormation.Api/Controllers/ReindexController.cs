using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PlateformeFormation.Api.Data;
using PlateformeFormation.Api.Services;

namespace PlateformeFormation.Api.Controllers;

[ApiController]
[Route("api/admin/reindex")]
[Authorize(Roles = "ADMINISTRATEUR")]
public class ReindexController : ControllerBase
{
    private readonly ApplicationDbContext _db;
    private readonly IEmbeddingService _embedding;

    public ReindexController(ApplicationDbContext db, IEmbeddingService embedding)
    {
        _db = db; _embedding = embedding;
    }

    [HttpPost]
    public async Task<IActionResult> Run([FromQuery] int batch = 100, CancellationToken ct = default)
    {
        var all = await _db.DocumentSegments.AsNoTracking()
            .Select(s => new { s.Id, s.Embedding })
            .ToListAsync(ct);

        var pending = all.Where(s => NeedsReindex(s.Embedding)).Select(s => s.Id).ToList();
        var done = 0;

        foreach (var id in pending.Take(batch))
        {
            var seg = await _db.DocumentSegments.FirstAsync(s => s.Id == id, ct);
            var vector = await _embedding.GetEmbeddingAsync(seg.ContenuTexte, ct);
            seg.Embedding = JsonSerializer.Serialize(vector);
            await _db.SaveChangesAsync(ct);
            done++;
            await Task.Delay(700, ct); // stay under the free-tier rate limit
        }

        return Ok(new { reindexed = done, remaining = pending.Count - done });
    }

    private static bool NeedsReindex(string? embedding)
    {
        if (string.IsNullOrEmpty(embedding)) return true;
        try { return JsonSerializer.Deserialize<float[]>(embedding)!.Length != EmbeddingService.Dimensions; }
        catch { return true; }
    }
}