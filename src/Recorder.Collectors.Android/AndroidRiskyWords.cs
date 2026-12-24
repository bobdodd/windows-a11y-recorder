namespace Recorder.Collectors.Android;

/// <summary>
/// The words that mark a control whose tap may have consequences, such as a purchase, a message sent or data deleted
/// (H9, Decision 2). A word is caught by its form, not one spelling: a listed word with a regular ending (s, es, ed, d
/// or ing, with the doubled consonant or the dropped e those endings bring), in British spelling (our for or), or as
/// paid, sent or bought. A word that only holds a listed word inside it, such as "postcode", is not caught.
/// </summary>
public static class AndroidRiskyWords
{
    /// <summary>The listed word a label holds, in its listed form, or null when it holds none.</summary>
    public static string? Word(string label)
    {
        var words = string.Concat(label.Select(character => char.IsLetterOrDigit(character) ? character : ' '))
            .Split(' ', StringSplitOptions.RemoveEmptyEntries);
        foreach (var word in words)
        {
            if (Base(word.ToLowerInvariant()) is { } listed)
            {
                return listed;
            }
        }
        return null;
    }

    private static string? Base(string word)
    {
        foreach (var spelling in word.Contains("our", StringComparison.Ordinal) ? [word, word.Replace("our", "or", StringComparison.Ordinal)] :
            new[] { word })
        {
            if (Listed.Contains(spelling))
            {
                return spelling;
            }
            if (Irregular.TryGetValue(spelling, out var plain))
            {
                return plain;
            }
            foreach (var ending in Endings)
            {
                if (!spelling.EndsWith(ending, StringComparison.Ordinal) || spelling.Length - ending.Length < 3)
                {
                    continue;
                }
                var stem = spelling[..^ending.Length];
                if (Listed.Contains(stem))
                {
                    return stem;
                }
                if (ending is "ing" or "ed")
                {
                    if (Listed.Contains(stem + "e"))
                    {
                        return stem + "e";
                    }
                    if (stem.Length >= 2 && stem[^1] == stem[^2] && Listed.Contains(stem[..^1]))
                    {
                        return stem[..^1];
                    }
                }
            }
        }
        return null;
    }

    private static readonly string[] Endings = ["ing", "ed", "es", "s", "d"];

    private static readonly Dictionary<string, string> Irregular = new(StringComparer.Ordinal)
    {
        ["paid"] = "pay", ["sent"] = "send", ["bought"] = "buy"
    };

    private static readonly HashSet<string> Listed = new(StringComparer.Ordinal)
    {
        "delete", "erase", "destroy", "purchase", "buy", "pay", "send", "submit", "transfer", "factory", "uninstall",
        "publish", "checkout", "follow", "following", "unfollow", "subscribe", "subscribed", "unsubscribe", "like",
        "liked", "unlike", "share", "repost",
        "post", "favorite", "unfavorite", "block", "unblock", "report", "message", "call", "login", "logout", "approve",
        "accept", "invite", "donate", "upload", "grant", "allow", "confirm", "bookmark", "save", "remove"
    };
}
