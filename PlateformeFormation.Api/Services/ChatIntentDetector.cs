using System.Text.RegularExpressions;

namespace PlateformeFormation.Api.Services;

public enum ChatIntent
{
    Question,
    Resume,
    Competences,
    Plateforme
}

public static class ChatIntentDetector
{
    private static readonly string[] CompetenceKeywords =
        ["compétence", "competence", "savoir-faire", "savoir faire", "skill", "acquis pédagogique", "acquis pedagogique"];

    private static readonly string[] ResumeKeywords =
        ["résum", "resum", "synthèse", "synthese", "summar", "de quoi parle", "en bref"];

    // Wording that clearly targets the CONTENT of an imported document: such questions stay in document mode.
    private static readonly string[] DocumentMarkers =
        ["selon le", "selon ce", "dans le document", "dans ce document", "dans le pdf", "dans ce pdf",
         "dans le fichier", "dans ce fichier", "extrait", "page "];

    // Any question that talks about formations, the platform, categories or the user's own documents is a
    // business question about the platform: it is answered from the database (history of formations,
    // documents, categories), never in "general knowledge" mode.
    private static readonly Regex PlatformPattern = new(
        @"\b(formations?|plateforme|categories?|historique|brouillons?|mes documents|mes fichiers)\b" +
        @"|\b(combien|liste|lister|quels?|quelles?)\b.*\bdocuments?\b",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private static string Fold(string s) =>
        s.ToLowerInvariant().Replace('é', 'e').Replace('è', 'e').Replace('ê', 'e').Replace('à', 'a').Replace('â', 'a')
         .Replace('ù', 'u').Replace('ç', 'c').Replace('î', 'i').Replace('ô', 'o');

    public static ChatIntent Detect(string question)
    {
        var q = question.ToLowerInvariant();
        var folded = Fold(question);

        var talksAboutDocumentContent = DocumentMarkers.Any(folded.Contains);
        if (!talksAboutDocumentContent && PlatformPattern.IsMatch(folded))
            return ChatIntent.Plateforme;

        if (CompetenceKeywords.Any(q.Contains))
            return ChatIntent.Competences;

        if (ResumeKeywords.Any(q.Contains))
            return ChatIntent.Resume;

        return ChatIntent.Question;
    }
}