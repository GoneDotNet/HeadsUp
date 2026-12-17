using System.Globalization;
using System.Text;

namespace GoneDotNet.HeadsUp.Services;


/// <summary>
/// Matches what the speech recognizer heard against the answer on screen. Recognizers do not spell
/// like the answer list does - "Ocean's 11" comes back as "oceans eleven", "Spider-Man" as
/// "spiderman", "Star Trek" as "star track" - so both sides are normalized the same way and
/// answers are matched with a small, length scaled edit tolerance
/// </summary>
public static class AnswerMatcher
{
    // dropped from both sides - the recognizer adds and loses these freely
    static readonly HashSet<string> FillerWords = ["the", "a", "an"];

    static readonly Dictionary<string, string> NumberWords = new()
    {
        ["zero"] = "0", ["one"] = "1", ["two"] = "2", ["three"] = "3", ["four"] = "4",
        ["five"] = "5", ["six"] = "6", ["seven"] = "7", ["eight"] = "8", ["nine"] = "9",
        ["ten"] = "10", ["eleven"] = "11", ["twelve"] = "12", ["thirteen"] = "13",
        ["fourteen"] = "14", ["fifteen"] = "15", ["sixteen"] = "16", ["seventeen"] = "17",
        ["eighteen"] = "18", ["nineteen"] = "19", ["twenty"] = "20", ["thirty"] = "30",
        ["forty"] = "40", ["fifty"] = "50", ["sixty"] = "60", ["seventy"] = "70",
        ["eighty"] = "80", ["ninety"] = "90", ["hundred"] = "100"
    };


    /// <summary>
    /// Lower case, accent free, punctuation free words with filler words dropped and number words
    /// turned into digits
    /// </summary>
    public static string[] ToWords(string? value)
    {
        if (String.IsNullOrWhiteSpace(value))
            return [];

        var builder = new StringBuilder(value.Length);
        var chars = value
            .Normalize(NormalizationForm.FormD)
            .Where(ch => CharUnicodeInfo.GetUnicodeCategory(ch) != UnicodeCategory.NonSpacingMark)
            // apostrophes join rather than split - "ocean's" must become "oceans", not "ocean s"
            .Where(ch => ch != '\'' && ch != '’');

        foreach (var ch in chars)
        {
            if (ch == '&')
                builder.Append(" and ");
            else
                builder.Append(Char.IsLetterOrDigit(ch) ? Char.ToLowerInvariant(ch) : ' ');
        }

        return builder
            .ToString()
            .Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Where(x => !FillerWords.Contains(x))
            .Select(x => NumberWords.GetValueOrDefault(x, x))
            .ToArray();
    }


    public static string[][] ToPhrases(IEnumerable<string?> values) => values
        .Select(ToWords)
        .Where(x => x.Length > 0)
        .DistinctBy(x => String.Join(' ', x))
        .ToArray();


    /// <summary>
    /// Finds the answer or a spoken control in the words heard. The answer wins over the controls -
    /// a category can easily hand out "Pass" as an answer
    /// </summary>
    public static AnswerType? Detect(
        ReadOnlySpan<string> heard,
        string[][] answerPhrases,
        string[][] successPhrases,
        string[][] passPhrases
    )
    {
        if (heard.IsEmpty)
            return null;

        if (ContainsAnyFuzzy(heard, answerPhrases) || ContainsAnyExact(heard, successPhrases))
            return AnswerType.Success;

        if (ContainsAnyExact(heard, passPhrases))
            return AnswerType.Pass;

        return null;
    }


    static bool ContainsAnyExact(ReadOnlySpan<string> heard, string[][] phrases)
    {
        foreach (var phrase in phrases)
        {
            if (ContainsExact(heard, phrase))
                return true;
        }
        return false;
    }


    static bool ContainsAnyFuzzy(ReadOnlySpan<string> heard, string[][] phrases)
    {
        foreach (var phrase in phrases)
        {
            if (ContainsExact(heard, phrase) || ContainsFuzzy(heard, phrase))
                return true;
        }
        return false;
    }


    /// <summary>
    /// Whole word, contiguous match - "compass" is not a "pass"
    /// </summary>
    public static bool ContainsExact(ReadOnlySpan<string> heard, string[] phrase)
    {
        if (phrase.Length == 0 || phrase.Length > heard.Length)
            return false;

        for (var i = 0; i <= heard.Length - phrase.Length; i++)
        {
            if (heard.Slice(i, phrase.Length).SequenceEqual(phrase))
                return true;
        }
        return false;
    }


    /// <summary>
    /// Compares the answer with its spaces taken out against every run of heard words of about the
    /// same length, also with the spaces taken out - so word splits ("spider man" / "spiderman")
    /// cost nothing and near misses ("star track") cost an edit or two
    /// </summary>
    public static bool ContainsFuzzy(ReadOnlySpan<string> heard, string[] phrase)
    {
        var target = String.Concat(phrase);
        var allowed = AllowedEdits(target.Length);
        var minWindow = Math.Max(1, phrase.Length - 1);
        var maxWindow = phrase.Length + 1;

        for (var size = minWindow; size <= maxWindow && size <= heard.Length; size++)
        {
            for (var i = 0; i <= heard.Length - size; i++)
            {
                var candidate = String.Concat(heard.Slice(i, size));
                if (Distance(candidate, target, allowed) <= allowed)
                    return true;
            }
        }
        return false;
    }


    /// <summary>
    /// Short answers have to be heard exactly - "cat" must not match "hat"
    /// </summary>
    public static int AllowedEdits(int length) => length switch
    {
        <= 4 => 0,
        <= 7 => 1,
        <= 12 => 2,
        _ => length / 5
    };


    /// <summary>
    /// Levenshtein distance, giving up (returning max + 1) once it is past max
    /// </summary>
    public static int Distance(string a, string b, int max)
    {
        if (Math.Abs(a.Length - b.Length) > max)
            return max + 1;

        var previous = new int[b.Length + 1];
        var current = new int[b.Length + 1];

        for (var j = 0; j <= b.Length; j++)
            previous[j] = j;

        for (var i = 1; i <= a.Length; i++)
        {
            current[0] = i;
            var rowMin = current[0];

            for (var j = 1; j <= b.Length; j++)
            {
                var cost = a[i - 1] == b[j - 1] ? 0 : 1;
                current[j] = Math.Min(Math.Min(current[j - 1] + 1, previous[j] + 1), previous[j - 1] + cost);
                rowMin = Math.Min(rowMin, current[j]);
            }

            if (rowMin > max)
                return max + 1;

            (previous, current) = (current, previous);
        }

        return previous[b.Length];
    }
}
