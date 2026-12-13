using System.Text;
using System.Text.RegularExpressions;

namespace Content.Client._RMC14.UserInterface.Systems.Chat;

public static class RMCChatHighlightLinks
{
    private static readonly Regex EntityLinkRegex = new(
        """\[textlink="(?<text>[^"]*)"(?<attributes>[^\]]* entity="[^\]]*?) /\]""",
        RegexOptions.Compiled);

    private static readonly Regex ColorAttributesRegex = new(
        @" (color|entitynamecolor)=""[^""]*""",
        RegexOptions.Compiled);

    private static readonly Dictionary<string, Regex> HighlightRegexes = new();

    // Speaker names sent as textlinks, highlighted parts are split into their own links
    public static string HighlightNameLinks(string message, List<string> highlights, string color)
    {
        return EntityLinkRegex.Replace(message, link => HighlightNameLink(link, highlights, color));
    }

    private static string HighlightNameLink(Match link, List<string> highlights, string color)
    {
        var text = link.Groups["text"].Value;
        var highlighted = new bool[text.Length];
        var found = false;

        foreach (var highlight in highlights)
        {
            if (!HighlightRegexes.TryGetValue(highlight, out var regex))
            {
                regex = new Regex($"(?i)({highlight})(?-i)");
                HighlightRegexes[highlight] = regex;
            }

            foreach (Match match in regex.Matches(text))
            {
                if (match.Length == 0 || IsHighlighted(highlighted, match.Index, match.Length))
                    continue;

                Array.Fill(highlighted, true, match.Index, match.Length);
                found = true;
            }
        }

        if (!found)
            return link.Value;

        var attributes = link.Groups["attributes"].Value;
        var highlightAttributes = $"{ColorAttributesRegex.Replace(attributes, string.Empty)} color=\"{color}\"";
        var nameAttributes = $"{attributes} fullname=\"{text}\"";

        var result = new StringBuilder();
        var start = 0;
        for (var i = 1; i <= text.Length; i++)
        {
            if (i < text.Length && highlighted[i] == highlighted[start])
                continue;

            var piece = text[start..i];
            var pieceAttributes = highlighted[start] ? highlightAttributes : nameAttributes;
            result.Append($"[textlink=\"{piece}\"{pieceAttributes} /]");
            start = i;
        }

        return result.ToString();
    }

    private static bool IsHighlighted(bool[] highlighted, int start, int length)
    {
        for (var i = start; i < start + length; i++)
        {
            if (highlighted[i])
                return true;
        }

        return false;
    }
}
