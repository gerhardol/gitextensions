using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using GitExtUtils;
using GitExtUtils.GitUI.Theming;

namespace GitUI.Theming;

public interface IThemeLoader
{
    Theme LoadTheme(string themeFileName, ThemeId themeId, in IReadOnlyList<string> allowedClasses);
}

public partial class ThemeLoader : IThemeLoader
{
    private const string ClassSelector = ".";

    private readonly IThemeCssUrlResolver _urlResolver;
    private readonly IThemeFileReader _themeFileReader;

    [GeneratedRegex(@"^url\(\s*(?:""(?<url>[^""]+)""|'(?<url>[^']+)'|(?<url>[^\s)'""]+))\s*\)$|^""(?<url>[^""]+)""$|^'(?<url>[^']+)'$", RegexOptions.IgnoreCase | RegexOptions.ExplicitCapture)]
    private static partial Regex ImportTargetRegex { get; }

    [GeneratedRegex(@"^rgba?\(\s*(?<r>\d+%?)\s*,\s*(?<g>\d+%?)\s*,\s*(?<b>\d+%?)(?:\s*,\s*[\d.]+%?)?\s*\)$", RegexOptions.IgnoreCase | RegexOptions.ExplicitCapture)]
    private static partial Regex RgbColorRegex { get; }

    [GeneratedRegex(@"^hsla?\(\s*(?<h>[\d.]+)\s*,\s*(?<s>[\d.]+)%\s*,\s*(?<l>[\d.]+)%(?:\s*,\s*[\d.]+%?)?\s*\)$", RegexOptions.IgnoreCase | RegexOptions.ExplicitCapture)]
    private static partial Regex HslColorRegex { get; }

    public ThemeLoader(IThemeCssUrlResolver urlResolver, IThemeFileReader themeFileReader)
    {
        _urlResolver = urlResolver;
        _themeFileReader = themeFileReader;
    }

    public Theme LoadTheme(string themeFileName, ThemeId themeId, in IReadOnlyList<string> allowedClasses)
    {
        ThemeColors themeColors = new();
        LoadThemeColors(themeFileName, cssImportChain: [themeFileName], allowedClasses, themeColors);
        return new Theme(themeColors.AppColors, themeColors.SysColors, themeId);
    }

    private void LoadThemeColors(string themeFileName, string[] cssImportChain, in IReadOnlyList<string> allowedClasses, ThemeColors themeColors)
    {
        string content = _themeFileReader.ReadThemeFile(themeFileName);
        ParseStylesheet(content, themeFileName, cssImportChain, allowedClasses, themeColors);
    }

    private void ParseStylesheet(string content, string themeFileName, string[] cssImportChain, in IReadOnlyList<string> allowedClasses, ThemeColors themeColors)
    {
        string stripped = StripComments(content, themeFileName);
        int i = 0;
        int length = stripped.Length;

        List<string> imports = [];
        List<(string Selector, string Body)> rules = [];

        while (i < length)
        {
            SkipWhitespace(stripped, ref i);
            if (i >= length)
            {
                break;
            }

            if (stripped[i] == '@')
            {
                int semi = stripped.IndexOf(';', i);
                if (semi < 0)
                {
                    throw new ThemeException("Error parsing CSS: unterminated at-rule", themeFileName);
                }

                string directive = stripped[i..semi].Trim();
                i = semi + 1;

                if (directive.StartsWith("@import", StringComparison.OrdinalIgnoreCase))
                {
                    string target = directive["@import".Length..].Trim();
                    Match match = ImportTargetRegex.Match(target);
                    if (!match.Success)
                    {
                        throw new ThemeException($"Error parsing CSS: invalid @import directive '{directive}'", themeFileName);
                    }

                    imports.Add(match.Groups["url"].Value);
                }

                continue;
            }

            int openBrace = stripped.IndexOf('{', i);
            int closeBeforeOpen = stripped.IndexOf('}', i);
            if (openBrace < 0 || (closeBeforeOpen >= 0 && closeBeforeOpen < openBrace))
            {
                throw new ThemeException("Error parsing CSS: unexpected token or missing '{'", themeFileName);
            }

            string selector = stripped[i..openBrace].Trim();
            int closeBrace = stripped.IndexOf('}', openBrace + 1);
            if (closeBrace < 0)
            {
                throw new ThemeException($"Error parsing CSS: missing '}}' for rule '{selector}'", themeFileName);
            }

            string body = stripped[(openBrace + 1)..closeBrace];
            if (body.Contains('{'))
            {
                throw new ThemeException($"Error parsing CSS: unexpected '{{' inside rule '{selector}'", themeFileName);
            }

            rules.Add((selector, body));
            i = closeBrace + 1;
        }

        foreach (string href in imports)
        {
            ImportTheme(themeFileName, href, allowedClasses, cssImportChain, themeColors);
        }

        foreach ((string selector, string body) in rules)
        {
            ParseRule(themeFileName, selector, body, allowedClasses, themeColors);
        }

        return;

        static void SkipWhitespace(string text, ref int index)
        {
            while (index < text.Length && char.IsWhiteSpace(text[index]))
            {
                index++;
            }
        }

        static string StripComments(string text, string fileName)
        {
            int firstComment = text.IndexOf("/*", StringComparison.Ordinal);
            if (firstComment < 0)
            {
                return text;
            }

            StringBuilder sb = new(text.Length);
            int pos = 0;
            while (pos < text.Length)
            {
                int start = text.IndexOf("/*", pos, StringComparison.Ordinal);
                if (start < 0)
                {
                    sb.Append(text, pos, text.Length - pos);
                    break;
                }

                sb.Append(text, pos, start - pos);
                int end = text.IndexOf("*/", start + 2, StringComparison.Ordinal);
                if (end < 0)
                {
                    throw new ThemeException("Error parsing CSS: unterminated comment", fileName);
                }

                sb.Append(' ');
                pos = end + 2;
            }

            return sb.ToString();
        }
    }

    private void ImportTheme(string themeFileName, string href, in IReadOnlyList<string> allowedClasses, string[] cssImportChain, ThemeColors themeColors)
    {
        string importFilePath;
        try
        {
            importFilePath = _urlResolver.ResolveCssUrl(href);
        }
        catch (ThemeCssUrlResolverException ex)
        {
            throw new ThemeException($"Failed to resolve CSS import {href}: {ex.Message}", themeFileName, ex);
        }

        if (cssImportChain.Any(cssImport => StringComparer.OrdinalIgnoreCase.Equals(cssImport, importFilePath)))
        {
            string importChainText = string.Concat(
                cssImportChain
                    .Append(importFilePath)
                    .Select(_ => $"{Environment.NewLine}  -> {_}"));

            throw new ThemeException($"Cycling CSS import {href}{importChainText}", themeFileName);
        }

        LoadThemeColors(importFilePath, cssImportChain.AppendTo(importFilePath), allowedClasses, themeColors);
    }

    private static void ParseRule(string themeFileName, string selectorText, string body, in IReadOnlyList<string> allowedClasses, ThemeColors themeColors)
    {
        Color color = GetColor(themeFileName, selectorText, body);
        string[] classNames = GetClassNames(themeFileName, selectorText);

        string colorName = classNames[0];
        if (!classNames.Skip(1).All(allowedClasses.Contains))
        {
            return;
        }

        themeColors.SpecificityByColor.TryGetValue(colorName, out int previousSpecificity);
        int specificity = classNames.Length;
        if (specificity < previousSpecificity)
        {
            return;
        }

        themeColors.SpecificityByColor[colorName] = specificity;
        if (Enum.TryParse(colorName, out AppColor appColorName))
        {
            themeColors.AppColors[appColorName] = color;
            return;
        }

        if (Enum.TryParse(colorName, out KnownColor sysColorName))
        {
            themeColors.SysColors[sysColorName] = color;
            return;
        }

        // Migration, ignore color removed in 5.2.1 -> 6.0
        if (colorName == "Graph")
        {
            return;
        }

        throw new ThemeException($"Unknown color name \"{colorName}\"", themeFileName);
    }

    private static string[] GetClassNames(string themeFileName, string selectorText)
    {
        if (!selectorText.StartsWith(ClassSelector, StringComparison.Ordinal))
        {
            throw StyleRuleThemeException(selectorText, themeFileName);
        }

        string[] classNames = selectorText[ClassSelector.Length..].Split(ClassSelector, StringSplitOptions.RemoveEmptyEntries);
        if (classNames.Length == 0)
        {
            throw StyleRuleThemeException(selectorText, themeFileName);
        }

        return classNames;
    }

    private static Color GetColor(string themeFileName, string selectorText, string body)
    {
        string? cssColorValue = ExtractColorDeclaration(body);

        if (string.IsNullOrEmpty(cssColorValue) && selectorText.StartsWith($".{nameof(AppColor.GraphBranch1)[..^1]}", StringComparison.Ordinal))
        {
            return Color.Empty;
        }

        if (string.IsNullOrWhiteSpace(cssColorValue) || !TryParseCssColor(cssColorValue, out Color color))
        {
            throw StyleRuleThemeException(selectorText, themeFileName);
        }

        return color;

        static string? ExtractColorDeclaration(string declarations)
        {
            string? value = null;
            foreach (string declaration in declarations.Split(';'))
            {
                int colon = declaration.IndexOf(':');
                if (colon < 0)
                {
                    continue;
                }

                ReadOnlySpan<char> propertyName = declaration.AsSpan(0, colon).Trim();
                if (propertyName.Equals("color", StringComparison.OrdinalIgnoreCase))
                {
                    value = declaration[(colon + 1)..].Trim();
                }
            }

            return value;
        }
    }

    private static bool TryParseCssColor(string value, out Color color)
    {
        if (value.StartsWith('#'))
        {
            return TryParseHexColor(value, out color);
        }

        if (value.StartsWith("rgb", StringComparison.OrdinalIgnoreCase))
        {
            return TryParseRgbColor(value, out color);
        }

        if (value.StartsWith("hsl", StringComparison.OrdinalIgnoreCase))
        {
            return TryParseHslColor(value, out color);
        }

        try
        {
            Color parsed = ColorTranslator.FromHtml(value);
            if (!parsed.IsEmpty)
            {
                color = Color.FromArgb(parsed.R, parsed.G, parsed.B);
                return true;
            }
        }
        catch
        {
        }

        color = Color.Empty;
        return false;

        static bool TryParseHexColor(string hex, out Color parsed)
        {
            ReadOnlySpan<char> digits = hex.AsSpan(1);
            if (digits.Length is 3 or 4)
            {
                if (int.TryParse(digits[0..1], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out int r)
                    && int.TryParse(digits[1..2], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out int g)
                    && int.TryParse(digits[2..3], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out int b))
                {
                    parsed = Color.FromArgb(r * 17, g * 17, b * 17);
                    return true;
                }
            }
            else if (digits.Length is 6 or 8)
            {
                if (int.TryParse(digits[0..2], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out int r)
                    && int.TryParse(digits[2..4], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out int g)
                    && int.TryParse(digits[4..6], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out int b))
                {
                    parsed = Color.FromArgb(r, g, b);
                    return true;
                }
            }

            parsed = Color.Empty;
            return false;
        }

        static bool TryParseHslColor(string hsl, out Color parsed)
        {
            Match match = HslColorRegex.Match(hsl);
            if (!match.Success
                || !double.TryParse(match.Groups["h"].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out double h)
                || !double.TryParse(match.Groups["s"].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out double s)
                || !double.TryParse(match.Groups["l"].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out double l))
            {
                parsed = Color.Empty;
                return false;
            }

            h = ((h % 360) + 360) % 360;
            s = Math.Clamp(s / 100.0, 0.0, 1.0);
            l = Math.Clamp(l / 100.0, 0.0, 1.0);

            double c = (1.0 - Math.Abs((2.0 * l) - 1.0)) * s;
            double x = c * (1.0 - Math.Abs(((h / 60.0) % 2.0) - 1.0));
            double m = l - (c / 2.0);

            (double r1, double g1, double b1) = h switch
            {
                < 60 => (c, x, 0.0),
                < 120 => (x, c, 0.0),
                < 180 => (0.0, c, x),
                < 240 => (0.0, x, c),
                < 300 => (x, 0.0, c),
                _ => (c, 0.0, x),
            };

            parsed = Color.FromArgb(
                (int)Math.Round((r1 + m) * 255.0),
                (int)Math.Round((g1 + m) * 255.0),
                (int)Math.Round((b1 + m) * 255.0));
            return true;
        }

        static bool TryParseRgbColor(string rgb, out Color parsed)
        {
            Match match = RgbColorRegex.Match(rgb);
            if (!match.Success
                || !TryParseChannel(match.Groups["r"].Value, out int r)
                || !TryParseChannel(match.Groups["g"].Value, out int g)
                || !TryParseChannel(match.Groups["b"].Value, out int b))
            {
                parsed = Color.Empty;
                return false;
            }

            parsed = Color.FromArgb(r, g, b);
            return true;

            static bool TryParseChannel(string token, out int channel)
            {
                if (token.EndsWith('%'))
                {
                    if (int.TryParse(token[..^1], NumberStyles.Integer, CultureInfo.InvariantCulture, out int pct))
                    {
                        channel = Math.Clamp((int)Math.Round(pct * 2.55), 0, 255);
                        return true;
                    }

                    channel = 0;
                    return false;
                }

                if (int.TryParse(token, NumberStyles.Integer, CultureInfo.InvariantCulture, out int val))
                {
                    channel = Math.Clamp(val, 0, 255);
                    return true;
                }

                channel = 0;
                return false;
            }
        }
    }

    private static ThemeException StyleRuleThemeException(string selectorText, string themePath)
        => new($"Invalid CSS rule '{selectorText}'", themePath);

    private sealed class ThemeColors
    {
        public readonly Dictionary<AppColor, Color> AppColors = [];
        public readonly Dictionary<KnownColor, Color> SysColors = [];
        public readonly Dictionary<string, int> SpecificityByColor = [];
    }
}
