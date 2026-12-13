using System.Text.RegularExpressions;
using TeachingMaterials.Core.Model;

namespace TeachingMaterials.Core.Analysis;

/// <summary>Patterns that tell what kind of material a document is. Names and folders count more than the text.</summary>
internal static class TypeRules
{
    /// <summary>Patterns on the file name, folder names and title (lower case, no diacritics; Czech words too).</summary>
    public static readonly IReadOnlyList<(MaterialType Type, Regex Pattern)> Name =
    [
        (MaterialType.Test, R(@"tests?|quiz(?:zes)?|exams?|assessment|progress check|revision test|mock|pisemk[ayu]|pisemn[ae]|testy?|zkousk[ay]|prověrk[ay]|proverk[ay]|opakovani")),
        (MaterialType.Game, R(@"games?|bingo|board ?game|dominoes|domino|crosswords?|word ?search|wordsearch|puzzles?|memory|pexeso|hangman|taboo|charades|snakes and ladders|quizlet|kahoot|jeopardy|hry?|hra|krizovk[ay]|osmismerk[ay]|tajenk[ay]|escape room")),
        (MaterialType.Grammar, R(@"grammar|gramatik[ay]|tenses?|verbs?|casy")),
        (MaterialType.Vocabulary, R(@"vocabulary|vocab|word ?list|words|slovicka|slovni zasoba|lexis")),
        (MaterialType.Reading, R(@"reading|readings|comprehension|cteni|text")),
        (MaterialType.Listening, R(@"listening|poslech|audio|podcast")),
        (MaterialType.Writing, R(@"writing|essay|letter|email|psani|sloh")),
        (MaterialType.Speaking, R(@"speaking|conversation|discussion|role ?play|debate|mluveni|konverzace|speaking cards")),
        (MaterialType.Pronunciation, R(@"pronunciation|phonetics|phonics|vyslovnost")),
        (MaterialType.Worksheet, R(@"worksheets?|exercises?|activity|activities|handout|pracovni list|pl|cviceni|ukoly")),
        (MaterialType.LessonPlan, R(@"lesson plans?|teacher'?s notes|teachers notes|teacher'?s guide|priprava|plan hodiny|metodika")),
        (MaterialType.Flashcards, R(@"flash ?cards?|picture cards|kartick[ya]")),
        (MaterialType.Song, R(@"songs?|lyrics|chants?|pisnick[ay]|pisen|pisne|karaoke")),
        (MaterialType.ExamPrep, R(@"exam practice|exam preparation|practice test|sample paper|mock exam|maturita|ket|pet|fce|cae|cpe|ielts|toefl|cambridge")),
        (MaterialType.AnswerKey, R(@"answer ?keys?|answers|key|solutions?|klic|reseni|vysledky")),
    ];

    /// <summary>Patterns on the text; each needs several hits (see <see cref="TextThreshold"/>).</summary>
    public static readonly IReadOnlyList<(MaterialType Type, Regex Pattern)> Text =
    [
        (MaterialType.Test, R(@"name\s*:?\s*_{3,}|class\s*:?\s*_{3,}|total\s*:?\s*_*\s*/\s*\d+|score\s*:|points?\b|marks?\s*\)|/\s*\d+\s*(?:points?|marks?|pts|b\.?)|test|quiz|exam")),
        (MaterialType.Game, R(@"roll the dice|throw the dice|dice|board game|play in (?:pairs|groups|teams)|players?|the winner|wins? the game|take turns|bingo|crossword|word search|find someone who|cards face down|score a point|move your counter|counters?|spin the|guess the word|team [ab]")),
        (MaterialType.Grammar, R(@"grammar|tense|verb forms?|correct form of|use the (?:present|past|future)|auxiliary|infinitive|participle|singular|plural form|subject|object pronoun|rewrite the sentences|transform")),
        (MaterialType.Vocabulary, R(@"vocabulary|match the words|word bank|words? (?:in|from) the box|label the|glossary|definitions?|synonyms?|opposites?|antonyms?|collocations?")),
        (MaterialType.Reading, R(@"read the (?:text|article|story|passage|email|letter)|reading comprehension|according to the text|true or false|t/f|answer the questions|in the text")),
        (MaterialType.Listening, R(@"listen (?:and|to)|listening|audio|track \d+|you will hear|recording|tapescript|transcript")),
        (MaterialType.Writing, R(@"write (?:a|an|about|your|the) (?:\w+ )?(?:essay|letter|email|story|paragraph|review|article|report|postcard|description)|words? limit|write (?:\d+|between)|\d+\s*[-–]\s*\d+ words")),
        (MaterialType.Speaking, R(@"discuss|talk (?:about|to your partner)|in pairs|ask and answer|role[- ]play|speaking|tell your partner|work with a partner|conversation")),
        (MaterialType.Pronunciation, R(@"pronunciation|pronounce|stress|syllables?|rhymes?|intonation|/[ɪəʊæʃθðŋ]")),
        (MaterialType.Worksheet, R(@"fill in|complete the|circle the|underline|match (?:the|each)|choose the correct|put the words in|tick the|cross out|gaps?|write the|order the|unscramble")),
        (MaterialType.LessonPlan, R(@"lesson plan|aims?:|objectives?:|warm[- ]up|lead[- ]in|procedure|materials?:|timing|stage \d|follow[- ]up|homework:|teacher'?s notes|ss\b|students will be able")),
        (MaterialType.Flashcards, R(@"flashcards?|cut out|cut along")),
        (MaterialType.Song, R(@"chorus|verse \d|lyrics|sing along|singer|song")),
        (MaterialType.ExamPrep, R(@"part \d+|paper \d|exam practice|cambridge|maturita|ielts|toefl|candidates?")),
        (MaterialType.AnswerKey, R(@"answer key|answers:|key:|solutions?:")),
    ];

    public const int TextThreshold = 3;

    private static Regex R(string alternatives)
    {
        return new Regex($@"(?<![\p{{L}}\d])(?:{alternatives})(?![\p{{L}}\d])", RegexOptions.CultureInvariant | RegexOptions.Compiled);
    }
}
