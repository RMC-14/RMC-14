// ReSharper disable CheckNamespace

using System.Text;
using System.Text.RegularExpressions;

namespace Content.Client.UserInterface.Systems.Chat;

public sealed partial class ChatUIController
{
    private static readonly Regex EntityLinkRegex = new(
        """\[textlink="(?<text>[^"]*)"(?<attributes>[^\]]* entity="[^\]]*?) /\]""",
        RegexOptions.Compiled);

    private static readonly Regex ColorAttributesRegex = new(
        @" (color|entitynamecolor)=""[^""]*""",
        RegexOptions.Compiled);

    private readonly Dictionary<string, Regex> _nameLinkHighlightRegexes = new();
    private int _nextNameLinkGroup;

    // speaker names sent as textlinks are split into 1 link per word so long names can wrap,
    // words containing a highlight are colored with the highlight color
    private string SplitNameLinks(string message)
    {
        return EntityLinkRegex.Replace(message, SplitNameLink);
    }

    private string SplitNameLink(Match link)
    {
        var text = link.Groups["text"].Value;
        var highlighted = _highlightsColor == null ? null : FindNameLinkHighlights(text);
        var split = text.Contains(' ');
        if (highlighted == null && !split)
            return link.Value;

        var attributes = link.Groups["attributes"].Value;
        if (split)
            attributes += $" fullname=\"{text}\" group=\"{_nextNameLinkGroup++}\"";

        var highlightAttributes = $"{ColorAttributesRegex.Replace(attributes, string.Empty)} color=\"{_highlightsColor}\"";

        var result = new StringBuilder();
        var start = 0;
        while (start <= text.Length)
        {
            var end = text.IndexOf(' ', start);
            if (end < 0)
                end = text.Length;

            if (end > start)
            {
                var wordAttributes = highlighted != null && Array.IndexOf(highlighted, true, start, end - start) >= 0
                    ? highlightAttributes
                    : attributes;

                result.Append($"[textlink=\"{text[start..end]}\"{wordAttributes} /]");
            }

            if (end < text.Length)
                result.Append(' ');

            start = end + 1;
        }

        return result.ToString();
    }

    private bool[]? FindNameLinkHighlights(string text)
    {
        var highlighted = new bool[text.Length];
        var found = false;

        foreach (var highlight in _highlights)
        {
            if (!_nameLinkHighlightRegexes.TryGetValue(highlight, out var regex))
            {
                regex = new Regex($"(?i)({highlight})(?-i)");
                _nameLinkHighlightRegexes[highlight] = regex;
            }

            foreach (Match match in regex.Matches(text))
            {
                if (match.Length == 0 || Array.IndexOf(highlighted, true, match.Index, match.Length) >= 0)
                    continue;

                Array.Fill(highlighted, true, match.Index, match.Length);
                found = true;
            }
        }

        return found ? highlighted : null;
    }
}
