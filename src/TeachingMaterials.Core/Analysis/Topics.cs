using System.Text.RegularExpressions;

namespace TeachingMaterials.Core.Analysis;

public enum TopicCategory
{
    Grammar,
    Vocabulary,
    Occasion,
    Exam,
}

/// <summary>A topic a material can be about, with the patterns that find it.</summary>
/// <param name="Id">Stable id stored in catalogs.</param>
/// <param name="Category">Grammar point, vocabulary theme, occasion or exam.</param>
/// <param name="English">Label in English.</param>
/// <param name="Czech">Label in Czech.</param>
/// <param name="Pattern">Regex on lower-case text without diacritics.</param>
/// <param name="NamePattern">
/// True when the pattern is the topic's own name ("present perfect"): one match is enough. False for word sets
/// (food: "apple|bread|…"), which need several different words.
/// </param>
public sealed record Topic(string Id, TopicCategory Category, string English, string Czech, Regex Pattern, bool NamePattern)
{
    public string Label(bool czech)
    {
        return czech ? Czech : English;
    }
}

/// <summary>The built-in topics. Ids never change (they are stored in catalogs); labels may.</summary>
public static class Topics
{
    // id | category | English | Czech | name pattern (G) or word set (W) | alternatives
    private const string Table = """
        present-simple|Grammar|Present simple|Přítomný čas prostý|G|present simple|simple present|present tense simple
        present-continuous|Grammar|Present continuous|Přítomný čas průběhový|G|present continuous|present progressive
        past-simple|Grammar|Past simple|Minulý čas prostý|G|past simple|simple past|past tense|irregular verbs?|regular verbs?
        past-continuous|Grammar|Past continuous|Minulý čas průběhový|G|past continuous|past progressive
        present-perfect|Grammar|Present perfect|Předpřítomný čas|G|present perfect
        past-perfect|Grammar|Past perfect|Předminulý čas|G|past perfect
        future|Grammar|Future forms|Budoucí čas|G|future simple|future tense|going to future|will (?:vs\.?|or) going to|future continuous|future perfect|be going to
        conditionals|Grammar|Conditionals|Podmínkové věty|G|conditionals?|first conditional|second conditional|third conditional|zero conditional|if clauses?
        passive|Grammar|Passive voice|Trpný rod|G|passive voice|the passive|passives
        reported-speech|Grammar|Reported speech|Nepřímá řeč|G|reported speech|indirect speech
        modals|Grammar|Modal verbs|Modální slovesa|G|modal verbs?|modals of|can (?:and|or|vs\.?) could|must (?:and|or|vs\.?) have to|should (?:and|or) must
        articles|Grammar|Articles|Členy|G|articles? a/an|indefinite article|definite article|a, an,? (?:or|and) the|articles
        comparatives|Grammar|Comparatives & superlatives|Stupňování přídavných jmen|G|comparatives?|superlatives?|comparison of adjectives
        relative-clauses|Grammar|Relative clauses|Vztažné věty|G|relative clauses?|relative pronouns?|defining clauses?
        questions|Grammar|Questions|Otázky|G|question words|wh[- ]questions|question tags?|tag questions|yes/no questions|indirect questions
        pronouns|Grammar|Pronouns|Zájmena|G|personal pronouns|possessive pronouns|object pronouns|reflexive pronouns|possessive adjectives
        countable|Grammar|Countable & uncountable|Počitatelná a nepočitatelná|G|countable|uncountable|some (?:and|or) any|much (?:and|or) many|a lot of
        prepositions|Grammar|Prepositions|Předložky|G|prepositions? of (?:place|time|movement)|prepositions
        gerund-infinitive|Grammar|Gerund & infinitive|Gerundium a infinitiv|G|gerunds?|infinitives?|verb patterns
        there-is|Grammar|There is / there are|There is / there are|G|there is (?:/|and|or) there are|there is/are
        have-got|Grammar|Have got|Have got|G|have got|has got
        to-be|Grammar|Verb to be|Sloveso to be|G|verb to be|to be verb|am, is,? (?:and|or) are
        phrasal-verbs|Grammar|Phrasal verbs|Frázová slovesa|G|phrasal verbs?
        used-to|Grammar|Used to|Used to|G|used to|would for past habits
        word-order|Grammar|Word order|Slovosled|G|word order
        adverbs|Grammar|Adverbs|Příslovce|G|adverbs? of frequency|adverbs? of manner|adverbs
        plurals|Grammar|Plural nouns|Množné číslo|G|plural nouns|plurals|irregular plurals?
        imperatives|Grammar|Imperatives|Rozkazovací způsob|G|imperatives?
        wishes|Grammar|Wishes & regrets|Přání a lítost|G|i wish|if only|wishes
        animals|Vocabulary|Animals|Zvířata|W|animals?|dog|cat|horse|cow|pig|sheep|rabbit|lion|tiger|elephant|monkey|bird|fish|mouse|bear|giraffe|zebra|snake|frog|duck|chicken|wolf|fox|zoo|pets?|farm animals
        food|Vocabulary|Food & drink|Jídlo a pití|W|food|apples?|bread|cheese|milk|meat|vegetables?|fruits?|bananas?|carrots?|potato(?:es)?|rice|pasta|soup|sandwich|breakfast|lunch|dinner|restaurant|menu|recipe|cook|drinks?|juice|tea|coffee|eggs?|cake|chocolate|pizza
        family|Vocabulary|Family|Rodina|W|family|mother|father|mum|dad|sister|brother|grandma|grandmother|grandfather|grandpa|aunt|uncle|cousin|parents|daughter|son|wife|husband|baby|family tree
        body|Vocabulary|Body & health|Tělo a zdraví|W|parts of the body|body parts|shoulders?|knees?|toes|fingers?|elbows?|stomach|nose|ears|illness|sick|headache|toothache|stomachache|sore throat|a cold|hospital|medicine|healthy|health|dentist
        clothes|Vocabulary|Clothes & fashion|Oblečení a móda|W|clothes|clothing|shirt|t-shirt|trousers|jeans|dress|skirt|jacket|coat|shoes|boots|hat|scarf|socks|sweater|jumper|fashion|wear
        house|Vocabulary|House & home|Dům a domov|W|my house|my home|kitchen|bedroom|bathroom|living room|dining room|garden|furniture|sofa|armchair|wardrobe|fridge|cooker|cupboard|flat|apartment|rooms|garage|upstairs|downstairs
        school|Vocabulary|School & education|Škola a vzdělávání|W|school|education|education system|teachers?|pupils?|students?|classroom|lessons?|subjects?|timetable|homework|exams?|university|college|grades?|marks|maths|history|geography|science|uniform|headteacher|curriculum
        jobs|Vocabulary|Jobs & work|Povolání a práce|W|jobs?|occupations?|professions?|nurse|police ?officer|firefighter|engineer|farmer|waiter|waitress|shop assistant|hairdresser|mechanic|vet|pilot|salary|job interview|career|employer|employee|cv|resume|part-time job
        free-time|Vocabulary|Hobbies & free time|Koníčky a volný čas|W|hobbies|hobby|free time|leisure|free-time activities|hobbies and interests|dancing|painting|cinema|go to the cinema|listen to music|computer games|play the guitar|play the piano|computer games|video games|collecting|camping
        sport|Vocabulary|Sport|Sport|W|sports?|football|tennis|basketball|volleyball|hockey|skiing|athletics|olympics?|stadium|referee|swimming pool|cycling|gymnastics|badminton|rugby|baseball|ice skating|snowboarding
        weather|Vocabulary|Weather & seasons|Počasí a roční období|W|weather|sunny|rainy|raining|cloudy|windy|snowy|snowing|foggy|stormy|thunderstorm|temperature|forecast|seasons|degrees|lightning
        travel|Vocabulary|Travel & holidays|Cestování a prázdniny|W|travel|travelling|holidays?|vacation|trip|journey|airport|plane|flight|train|station|tickets?|hotel|passport|luggage|suitcase|tourists?|sightseeing|beach|abroad
        transport|Vocabulary|Transport|Doprava|W|transport|means of transport|bus|buses|bike|bicycle|plane|taxi|tram|underground|metro|traffic|motorbike|ferry|helicopter|by car|by bus|by train|by bike|on foot|bus stop|railway|driver
        town|Vocabulary|Town & directions|Město a orientace|W|in town|my town|directions|turn left|turn right|go straight on|go straight ahead|crossroads|traffic lights|post office|museum|library|town hall|chemist'?s|bakery|supermarket|corner of
        shopping|Vocabulary|Shopping & money|Nakupování a peníze|W|shopping|shop assistant|price|prices|money|pounds|dollars|euros|cash|credit card|customer|on sale|receipt|how much is|how much are|change|discount|shopping list|size
        daily-routine|Vocabulary|Daily routine|Denní režim|W|daily routine|routines?|get up|gets up|wake up|wakes up|have breakfast|has breakfast|go to bed|goes to bed|brush (?:my|your|his|her) teeth|get dressed|gets dressed
        time-dates|Vocabulary|Time, days & dates|Čas, dny a data|W|what time|o'clock|half past|quarter to|quarter past|days of the week|months of the year|monday|tuesday|wednesday|thursday|friday|saturday|sunday|january|february|april|june|july|august|september|october|november|december|calendar|dates
        numbers|Vocabulary|Numbers|Čísla|W|numbers|eleven|twelve|thirteen|fourteen|fifteen|sixteen|seventeen|eighteen|nineteen|twenty|thirty|forty|fifty|sixty|seventy|eighty|ninety|hundred|thousand|million|count to|first, second|ordinal numbers
        colours|Vocabulary|Colours|Barvy|W|colou?rs|red|blue|green|yellow|orange|purple|pink|brown|black|white|grey|gray
        feelings|Vocabulary|Feelings & personality|Pocity a povaha|W|feelings|emotions?|sad|angry|scared|afraid|bored|excited|nervous|worried|surprised|embarrassed|jealous|personality|character traits|shy|lazy|honest|generous|selfish|confident
        environment|Vocabulary|Environment & nature|Životní prostředí a příroda|W|environment|pollution|recycling|recycle|climate change|global warming|nature|planet|earth|plastic|rubbish|waste|energy|forest|ocean|endangered|protect
        technology|Vocabulary|Technology & media|Technologie a média|W|technology|computers?|internet|smartphones?|mobile phones?|social media|apps|online|websites?|gadgets?|digital|artificial intelligence|robots?|devices?|screen time
        countries|Vocabulary|Countries & cultures|Země a kultury|W|countries|nationalit(?:y|ies)|cultures|england|britain|united kingdom|usa|america|australia|canada|ireland|scotland|wales|london|new york|czech republic|traditions|customs|national
        people-description|Vocabulary|Describing people|Popis osob|W|describe (?:a person|people|your friend)|appearance|tall|short|slim|curly|straight hair|blonde|beard|glasses|good-looking|looks like
        crime|Vocabulary|Crime & law|Kriminalita a právo|W|crime|criminal|police|thief|robbery|steal|prison|judge|court|law|guilty|arrest|detective|murder
        christmas|Occasion|Christmas|Vánoce|W|christmas|xmas|santa|reindeer|snowman|carols?|advent|christmas tree|stockings?|elves|mistletoe
        halloween|Occasion|Halloween|Halloween|W|halloween|pumpkins?|witch(?:es)?|ghosts?|costumes?|trick or treat|skeletons?|spooky|vampires?|jack-o'-lantern
        easter|Occasion|Easter|Velikonoce|W|easter|easter eggs?|bunny|chick|egg hunt
        valentine|Occasion|Valentine's Day|Valentýn|W|valentine|valentine's day|valentines|cupid|roses
        thanksgiving|Occasion|Thanksgiving|Den díkůvzdání|W|thanksgiving|pilgrims|mayflower
        cambridge-yle|Exam|Cambridge Young Learners|Cambridge Young Learners|G|starters|movers|flyers|young learners|yle
        cambridge-ket|Exam|Cambridge A2 Key (KET)|Cambridge A2 Key (KET)|G|ket|a2 key|key english test|key for schools
        cambridge-pet|Exam|Cambridge B1 Preliminary (PET)|Cambridge B1 Preliminary (PET)|G|pet|b1 preliminary|preliminary english test|preliminary for schools
        cambridge-fce|Exam|Cambridge B2 First (FCE)|Cambridge B2 First (FCE)|G|fce|b2 first|first certificate|first for schools
        cambridge-cae|Exam|Cambridge C1 Advanced (CAE)|Cambridge C1 Advanced (CAE)|G|cae|c1 advanced|certificate in advanced english
        cambridge-cpe|Exam|Cambridge C2 Proficiency (CPE)|Cambridge C2 Proficiency (CPE)|G|cpe|c2 proficiency|certificate of proficiency
        maturita|Exam|Maturita (school-leaving exam)|Maturita|G|maturita|maturitni|statni maturita|didaktick[ya] test
        ielts-toefl|Exam|IELTS / TOEFL|IELTS / TOEFL|G|ielts|toefl
        """;

    private static readonly Lazy<IReadOnlyList<Topic>> AllTopics = new(Build);

    public static IReadOnlyList<Topic> All => AllTopics.Value;

    public static Topic? ById(string id)
    {
        return All.FirstOrDefault(t => t.Id == id);
    }

    private static List<Topic> Build()
    {
        var topics = new List<Topic>();
        foreach (var line in Table.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var parts = line.Split('|');
            var alternatives = string.Join('|', parts[5..]);
            var regex = new Regex($@"(?<![\p{{L}}\d])(?:{alternatives})(?![\p{{L}}\d])", RegexOptions.CultureInvariant | RegexOptions.Compiled);
            topics.Add(new Topic(parts[0], Enum.Parse<TopicCategory>(parts[1]), parts[2], parts[3], regex, parts[4] == "G"));
        }

        return topics;
    }
}
