namespace TeachingMaterials.Core.Model;

/// <summary>English and Czech names of material types and file kinds (also searched, so "hra" finds games).</summary>
public static class Labels
{
    public static string Of(MaterialType type, bool czech)
    {
        return (type, czech) switch
        {
            (MaterialType.Test, false) => "Test / quiz",
            (MaterialType.Test, true) => "Test / písemka",
            (MaterialType.Game, false) => "Game",
            (MaterialType.Game, true) => "Hra",
            (MaterialType.Grammar, false) => "Grammar",
            (MaterialType.Grammar, true) => "Gramatika",
            (MaterialType.Vocabulary, false) => "Vocabulary",
            (MaterialType.Vocabulary, true) => "Slovní zásoba",
            (MaterialType.Reading, false) => "Reading",
            (MaterialType.Reading, true) => "Čtení",
            (MaterialType.Listening, false) => "Listening",
            (MaterialType.Listening, true) => "Poslech",
            (MaterialType.Writing, false) => "Writing",
            (MaterialType.Writing, true) => "Psaní",
            (MaterialType.Speaking, false) => "Speaking",
            (MaterialType.Speaking, true) => "Mluvení",
            (MaterialType.Pronunciation, false) => "Pronunciation",
            (MaterialType.Pronunciation, true) => "Výslovnost",
            (MaterialType.Worksheet, false) => "Worksheet",
            (MaterialType.Worksheet, true) => "Pracovní list",
            (MaterialType.LessonPlan, false) => "Lesson plan",
            (MaterialType.LessonPlan, true) => "Příprava na hodinu",
            (MaterialType.Flashcards, false) => "Flashcards",
            (MaterialType.Flashcards, true) => "Kartičky",
            (MaterialType.Song, false) => "Song",
            (MaterialType.Song, true) => "Písnička",
            (MaterialType.Presentation, false) => "Presentation",
            (MaterialType.Presentation, true) => "Prezentace",
            (MaterialType.ExamPrep, false) => "Exam practice",
            (MaterialType.ExamPrep, true) => "Příprava na zkoušku",
            (MaterialType.AnswerKey, false) => "Answer key",
            (MaterialType.AnswerKey, true) => "Klíč / řešení",
            _ => type.ToString(),
        };
    }

    /// <summary>The usual name of a level: "Intermediate" / "Středně pokročilý".</summary>
    public static string LevelName(CefrLevel level, bool czech)
    {
        return (level, czech) switch
        {
            (CefrLevel.A1, false) => "Beginner",
            (CefrLevel.A1, true) => "Začátečník",
            (CefrLevel.A2, false) => "Elementary",
            (CefrLevel.A2, true) => "Mírně pokročilý",
            (CefrLevel.B1, false) => "Intermediate",
            (CefrLevel.B1, true) => "Středně pokročilý",
            (CefrLevel.B2, false) => "Upper-intermediate",
            (CefrLevel.B2, true) => "Vyšší středně pokročilý",
            (CefrLevel.C1, false) => "Advanced",
            (CefrLevel.C1, true) => "Pokročilý",
            (CefrLevel.C2, false) => "Proficiency",
            _ => "Velmi pokročilý",
        };
    }

    public static string Of(FileKind kind, bool czech)
    {
        return (kind, czech) switch
        {
            (FileKind.Word, _) => "Word / ODT / RTF",
            (FileKind.Pdf, _) => "PDF",
            (FileKind.Presentation, false) => "PowerPoint / ODP",
            (FileKind.Presentation, true) => "PowerPoint / ODP",
            (FileKind.Spreadsheet, false) => "Spreadsheet",
            (FileKind.Spreadsheet, true) => "Tabulka",
            (FileKind.Text, false) => "Text",
            (FileKind.Text, true) => "Text",
            (FileKind.Web, _) => "HTML",
            (FileKind.GoogleDoc, false) => "Google Docs",
            (FileKind.GoogleDoc, true) => "Google Dokumenty",
            (FileKind.GoogleSlides, false) => "Google Slides",
            (FileKind.GoogleSlides, true) => "Google Prezentace",
            (FileKind.GoogleSheet, false) => "Google Sheets",
            (FileKind.GoogleSheet, true) => "Google Tabulky",
            (FileKind.Image, false) => "Image",
            (FileKind.Image, true) => "Obrázek",
            (FileKind.Audio, false) => "Audio",
            (FileKind.Audio, true) => "Zvuk",
            (FileKind.Video, _) => "Video",
            (_, false) => "Other",
            (_, true) => "Jiné",
        };
    }

    public static string Language(string code, bool czech)
    {
        return (code, czech) switch
        {
            ("en", false) => "English",
            ("en", true) => "Angličtina",
            ("cs", false) => "Czech",
            ("cs", true) => "Čeština",
            ("sk", false) => "Slovak",
            ("sk", true) => "Slovenština",
            ("de", false) => "German",
            ("de", true) => "Němčina",
            ("fr", false) => "French",
            ("fr", true) => "Francouzština",
            ("es", false) => "Spanish",
            ("es", true) => "Španělština",
            ("it", false) => "Italian",
            ("it", true) => "Italština",
            ("pl", false) => "Polish",
            ("pl", true) => "Polština",
            _ => code,
        };
    }
}
