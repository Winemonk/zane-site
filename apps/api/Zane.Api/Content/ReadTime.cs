using System.Text.RegularExpressions;

namespace Zane.Api.Content;

public static partial class ReadTime
{
    public static int FromMarkdown(string markdown)
    {
        var plain = MarkdownSyntax().Replace(markdown, string.Empty);
        var words = WordLike().Matches(plain).Count;
        var cjkChars = Cjk().Matches(plain).Count;
        var units = words + cjkChars;
        return Math.Max(1, (int)Math.Ceiling(units / 400d));
    }

    [GeneratedRegex("[#>*_`\\[\\]()!-]")]
    private static partial Regex MarkdownSyntax();

    [GeneratedRegex("[a-zA-Z0-9]+")]
    private static partial Regex WordLike();

    [GeneratedRegex("[\\u4e00-\\u9fff]")]
    private static partial Regex Cjk();
}
