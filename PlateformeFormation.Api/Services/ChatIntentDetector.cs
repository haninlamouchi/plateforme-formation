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

    private static readonly string[] PlatformKeywords =
    [
        "mes formations", "mes documents", "historique", "deja cree", "deja genere", "formation similaire",
        "formations similaires", "existe-t-il une formation", "existe t il une formation", "y a-t-il une formation",
        "existe deja une formation", "combien de formation", "combien de document", "quelles formations",
        "quels documents", "quelle formation", "quel document", "derniere formation", "formations validees",
        "brouillon", "categories", "statistiques", "sur la plateforme", "dans la plateforme",
        "liste des formations", "liste des documents"
    ];

    private static string Fold(string s) =>
        s.ToLowerInvariant().Replace('é', 'e').Replace('è', 'e').Replace('ê', 'e').Replace('à', 'a').Replace('â', 'a')
         .Replace('ù', 'u').Replace('ç', 'c').Replace('î', 'i').Replace('ô', 'o');

    public static ChatIntent Detect(string question)
    {
        var q = question.ToLowerInvariant();

        if (CompetenceKeywords.Any(q.Contains))
            return ChatIntent.Competences;

        if (ResumeKeywords.Any(q.Contains))
            return ChatIntent.Resume;

        var folded = Fold(question);
        if (PlatformKeywords.Any(folded.Contains))
            return ChatIntent.Plateforme;

        return ChatIntent.Question;
    }
}