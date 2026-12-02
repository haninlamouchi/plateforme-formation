using System.Globalization;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using PlateformeFormation.Api.Data;
using PlateformeFormation.Api.Models;

namespace PlateformeFormation.Api.Services;

public record SimilarFormation(
    int Id, string Titre, string? Objectifs, decimal? DureeEstimee, string Statut,
    string Createur, DateTime DateCreation, double Similarite, List<string> Documents);

public interface IPlatformInsightService
{
    Task<List<SimilarFormation>> FindSimilarFormationsAsync(
        string text, int userId, bool isAdmin, int? excludeId = null, int max = 3, CancellationToken ct = default);

    Task<string> BuildPlatformContextAsync(string question, int userId, bool isAdmin, CancellationToken ct = default);
}

public class PlatformInsightService(ApplicationDbContext db) : IPlatformInsightService
{
    private const double SimilarityThreshold = 0.30;
    private const int MaxFormationsInContext = 12;

    private static readonly HashSet<string> StopWords = new(StringComparer.Ordinal)
    {
        "dans","pour","avec","sans","vers","chez","cette","cela","ainsi","leurs","leur","elle","elles","nous","vous",
        "sont","etre","avoir","faire","fait","permet","permettre","apprendre","maitriser","formation","formations",
        "participants","participant","base","bases","notions","bien","plus","moins","tout","tous","toutes","entre",
        "the","and","for","with","that","this","les","des","une","aux","sur","par","qui","que"
    };

    public async Task<List<SimilarFormation>> FindSimilarFormationsAsync(
        string text, int userId, bool isAdmin, int? excludeId = null, int max = 3, CancellationToken ct = default)
    {
        var target = Tokenize(text);
        if (target.Count == 0) return [];

        var query = db.Formations.AsNoTracking()
            .Include(f => f.Createur)
            .Include(f => f.FormationDocuments).ThenInclude(fd => fd.Document)
            .AsQueryable();
        if (!isAdmin) query = query.Where(f => f.CreePar == userId);
        if (excludeId.HasValue) query = query.Where(f => f.Id != excludeId.Value);

        var formations = await query.ToListAsync(ct);
        return formations
            .Select(f => (f, score: Similarity(target, Tokenize(f.Titre + " " + ReadableText(f.Objectifs)))))
            .Where(x => x.score >= SimilarityThreshold)
            .OrderByDescending(x => x.score)
            .Take(max)
            .Select(x => new SimilarFormation(
                x.f.Id, x.f.Titre, Truncate(ReadableText(x.f.Objectifs), 400), x.f.DureeEstimee,
                x.f.Statut.ToString(), x.f.Createur?.Nom ?? "", x.f.DateCreation, Math.Round(x.score, 2),
                x.f.FormationDocuments.Select(fd => fd.Document?.Titre ?? "").Where(t => t != "").Distinct().ToList()))
            .ToList();
    }

    public async Task<string> BuildPlatformContextAsync(
        string question, int userId, bool isAdmin, CancellationToken ct = default)
    {
        var docs = db.Documents.AsNoTracking().Include(d => d.Categorie).AsQueryable();
        var forms = db.Formations.AsNoTracking()
            .Include(f => f.Createur)
            .Include(f => f.FormationDocuments).ThenInclude(fd => fd.Document)
            .AsQueryable();
        if (!isAdmin)
        {
            docs = docs.Where(d => d.UploadedBy == userId);
            forms = forms.Where(f => f.CreePar == userId);
        }

        var documents = await docs.OrderByDescending(d => d.DateAjout).ToListAsync(ct);
        var formations = await forms.OrderByDescending(f => f.DateCreation).ToListAsync(ct);

        var sb = new StringBuilder();
        sb.AppendLine("== CHIFFRES CLES ==");
        sb.AppendLine($"Documents : {documents.Count} (indexés : {documents.Count(d => d.StatutTraitement == StatutTraitement.DISPONIBLE)})");
        sb.AppendLine($"Formations : {formations.Count} (validées : {formations.Count(f => f.Statut == StatutFormation.VALIDEE)}, brouillons : {formations.Count(f => f.Statut == StatutFormation.BROUILLON)})");

        var byCategory = documents.GroupBy(d => d.Categorie?.Nom ?? "Sans catégorie")
            .Select(g => $"{g.Key} ({g.Count()})");
        sb.AppendLine("Catégories : " + string.Join(", ", byCategory));

        var qTokens = Tokenize(question);
        var ranked = formations
            .OrderByDescending(f => Cosine(qTokens, Tokenize(f.Titre + " " + ReadableText(f.Objectifs))))
            .ThenByDescending(f => f.DateCreation)
            .Take(MaxFormationsInContext);

        sb.AppendLine().AppendLine("== HISTORIQUE DES FORMATIONS ==");
        foreach (var f in ranked)
        {
            sb.AppendLine($"- [#{f.Id}] \"{f.Titre}\" | statut : {f.Statut} | durée : {f.DureeEstimee?.ToString("0.#", CultureInfo.InvariantCulture) ?? "?"} h | " +
                          $"créée le {f.DateCreation:dd/MM/yyyy} par {f.Createur?.Nom ?? "?"}");
            var obj = Truncate(ReadableText(f.Objectifs), 300);
            if (!string.IsNullOrWhiteSpace(obj)) sb.AppendLine($"  Objectifs : {obj}");
            var modules = ModuleTitles(f.Modules);
            if (modules.Count > 0) sb.AppendLine($"  Modules : {string.Join(" ; ", modules.Take(8))}");
            var src = f.FormationDocuments.Select(fd => fd.Document?.Titre).Where(t => !string.IsNullOrEmpty(t)).Distinct().ToList();
            if (src.Count > 0) sb.AppendLine($"  Documents sources : {string.Join(", ", src)}");
        }
        if (formations.Count > MaxFormationsInContext)
            sb.AppendLine($"(… {formations.Count - MaxFormationsInContext} autres formations non détaillées)");

        sb.AppendLine().AppendLine("== DOCUMENTS (les plus récents) ==");
        foreach (var d in documents.Take(15))
            sb.AppendLine($"- \"{d.Titre}\" | catégorie : {d.Categorie?.Nom ?? "aucune"} | langue : {d.Langue ?? "?"} | " +
                          $"{d.NombrePages?.ToString() ?? "?"} pages | ajouté le {d.DateAjout:dd/MM/yyyy} | utilisé dans {d.FormationDocuments.Count} formation(s)");

        return sb.ToString();
    }

    private static HashSet<string> Tokenize(string text)
    {
        var norm = RemoveAccents(text).ToLowerInvariant();
        var sb = new StringBuilder();
        foreach (var c in norm) sb.Append(char.IsLetterOrDigit(c) ? c : ' ');
        return sb.ToString()
            .Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Where(w => w.Length >= 4 && !StopWords.Contains(w))
            .Select(w => w.Length > 6 ? w[..6] : w)
            .ToHashSet();
    }

    private static double Cosine(HashSet<string> a, HashSet<string> b)
    {
        if (a.Count == 0 || b.Count == 0) return 0;
        return a.Intersect(b).Count() / Math.Sqrt((double)a.Count * b.Count);
    }
        // The requested objective is short and an existing formation is long: plain cosine under-scores a real
    // match. Also count how much of the requested objective is already covered by the formation.
    private static double Similarity(HashSet<string> target, HashSet<string> formation)
    {
        var cosine = Cosine(target, formation);
        var common = target.Intersect(formation).Count();
        var coverage = target.Count == 0 ? 0 : (double)common / target.Count;
        return Math.Max(cosine, common >= 2 && coverage >= 0.5 ? coverage : 0);
    }

    private static string RemoveAccents(string s)
    {
        var sb = new StringBuilder();
        foreach (var c in s.Normalize(NormalizationForm.FormD))
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark) sb.Append(c);
        return sb.ToString();
    }

    private static string Truncate(string s, int max) => s.Length <= max ? s : s[..max] + "…";

    private static string ReadableText(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return "";
        try
        {
            using var doc = JsonDocument.Parse(json);
            var parts = new List<string>();
            Collect(doc.RootElement, parts);
            return string.Join(" ", parts);
        }
        catch (JsonException) { return json; }
    }

    private static void Collect(JsonElement el, List<string> parts)
    {
        switch (el.ValueKind)
        {
            case JsonValueKind.String: parts.Add(el.GetString() ?? ""); break;
            case JsonValueKind.Array: foreach (var i in el.EnumerateArray()) Collect(i, parts); break;
            case JsonValueKind.Object: foreach (var p in el.EnumerateObject()) Collect(p.Value, parts); break;
        }
    }

    private static List<string> ModuleTitles(string? json)
    {
        var titles = new List<string>();
        if (string.IsNullOrWhiteSpace(json)) return titles;
        try
        {
            using var doc = JsonDocument.Parse(json);
            if (doc.RootElement.ValueKind != JsonValueKind.Array) return titles;
            foreach (var m in doc.RootElement.EnumerateArray())
                if (m.ValueKind == JsonValueKind.Object)
                    foreach (var p in m.EnumerateObject())
                        if (p.Value.ValueKind == JsonValueKind.String &&
                            (p.Name.Equals("titre", StringComparison.OrdinalIgnoreCase) ||
                             p.Name.Equals("title", StringComparison.OrdinalIgnoreCase)))
                            titles.Add(p.Value.GetString() ?? "");
        }
        catch (JsonException) { }
        return titles.Where(t => t != "").ToList();
    }
}