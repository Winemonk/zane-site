using System.Net;
using System.Text;
using System.Text.RegularExpressions;

namespace Zane.Api.Content;

public sealed partial class MarkdownRenderer
{
    public string Render(string markdown)
    {
        var lines = markdown.Replace("\r\n", "\n").Split('\n');
        var html = new StringBuilder();
        var paragraph = new StringBuilder();
        var code = new StringBuilder();
        var inCode = false;
        var codeLanguage = string.Empty;

        foreach (var rawLine in lines)
        {
            var line = rawLine.TrimEnd();
            if (line.StartsWith("```", StringComparison.Ordinal))
            {
                if (inCode)
                {
                    FlushParagraph(html, paragraph);
                    var languageClass = string.IsNullOrWhiteSpace(codeLanguage)
                        ? string.Empty
                        : $" class=\"language-{Html(codeLanguage)}\"";
                    html.Append("<pre><code").Append(languageClass).Append('>')
                        .Append(Html(code.ToString().TrimEnd('\n')))
                        .AppendLine("</code></pre>");
                    code.Clear();
                    codeLanguage = string.Empty;
                    inCode = false;
                }
                else
                {
                    FlushParagraph(html, paragraph);
                    codeLanguage = SafeLanguage().Replace(line[3..].Trim(), string.Empty);
                    inCode = true;
                }

                continue;
            }

            if (inCode)
            {
                code.AppendLine(rawLine);
                continue;
            }

            if (string.IsNullOrWhiteSpace(line))
            {
                FlushParagraph(html, paragraph);
                continue;
            }

            if (line.StartsWith("# ", StringComparison.Ordinal))
            {
                FlushParagraph(html, paragraph);
                html.Append("<h1>").Append(Inline(line[2..])).AppendLine("</h1>");
                continue;
            }

            if (line.StartsWith("## ", StringComparison.Ordinal))
            {
                FlushParagraph(html, paragraph);
                html.Append("<h2>").Append(Inline(line[3..])).AppendLine("</h2>");
                continue;
            }

            if (paragraph.Length > 0)
            {
                paragraph.Append(' ');
            }

            paragraph.Append(Inline(line));
        }

        if (inCode)
        {
            html.Append("<pre><code>").Append(Html(code.ToString())).AppendLine("</code></pre>");
        }

        FlushParagraph(html, paragraph);
        return html.ToString();
    }

    private static void FlushParagraph(StringBuilder html, StringBuilder paragraph)
    {
        if (paragraph.Length == 0)
        {
            return;
        }

        html.Append("<p>").Append(paragraph).AppendLine("</p>");
        paragraph.Clear();
    }

    private static string Inline(string text)
    {
        var encoded = Html(text);
        encoded = Strong().Replace(encoded, "<strong>$1</strong>");
        encoded = Emphasis().Replace(encoded, "<em>$1</em>");
        encoded = Link().Replace(encoded, "<a href=\"$2\" rel=\"nofollow noopener noreferrer\">$1</a>");
        return encoded;
    }

    private static string Html(string text) => WebUtility.HtmlEncode(text);

    [GeneratedRegex("[^a-zA-Z0-9_-]")]
    private static partial Regex SafeLanguage();

    [GeneratedRegex("\\*\\*(.+?)\\*\\*")]
    private static partial Regex Strong();

    [GeneratedRegex("\\*(.+?)\\*")]
    private static partial Regex Emphasis();

    [GeneratedRegex("\\[(.+?)\\]\\((https?://[^\\s)]+)\\)")]
    private static partial Regex Link();
}
