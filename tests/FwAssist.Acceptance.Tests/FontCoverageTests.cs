using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using SkiaSharp;

namespace FwAssist.Acceptance.Tests;

/// <summary>
/// A browser gives the app no system fonts: a character none of the fonts in
/// <c>FwAssist.Ui/Assets/Fonts</c> has is drawn as an empty box there, where Android would quietly
/// take it from a system font. The ✕ that closes a hydrant's card was one. JetBrains Mono is the
/// browser head's fallback for what Oswald and Barlow lack, so it has to have them all.
/// </summary>
public sealed partial class FontCoverageTests
{
    [Fact]
    public void Every_character_the_app_shows_is_in_a_font_the_app_brings_along()
    {
        var root = RepositoryRoot();
        using var fallback = SKTypeface.FromFile(Path.Join(root, "src", "FwAssist.Ui", "Assets", "Fonts", "JetBrainsMono-Regular.ttf"));
        Assert.NotNull(fallback);

        var missing = new SortedDictionary<string, string>(StringComparer.Ordinal);
        var sources = Directory.EnumerateFiles(Path.Join(root, "src"), "*.*", SearchOption.AllDirectories)
            .Where(f => f.EndsWith(".axaml", StringComparison.Ordinal) || f.EndsWith(".cs", StringComparison.Ordinal))
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                && !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal));
        foreach (var file in sources)
        {
            foreach (var line in File.ReadLines(file))
            {
                var trimmed = line.TrimStart();
                if (trimmed.StartsWith("//", StringComparison.Ordinal) || trimmed.StartsWith("<!--", StringComparison.Ordinal))
                {
                    continue;
                }

                // What a line holds in quotes or between two tags is what can reach the screen.
                foreach (var text in Shown().Matches(line).Select(m => m.Value))
                {
                    foreach (var rune in text.EnumerateRunes().Where(r => r.Value > 0x7E && !IsInvisible(r)))
                    {
                        if (fallback.GetGlyph(rune.Value) == 0)
                        {
                            missing.TryAdd($"U+{rune.Value:X4} {rune}", Path.GetFileName(file));
                        }
                    }
                }
            }
        }

        Assert.True(missing.Count == 0, "No font of the app has: " + string.Join(", ", missing.Select(m => $"{m.Key} ({m.Value})")));
    }

    // A soft hyphen or a joiner is never drawn, so no font needs it.
    private static bool IsInvisible(Rune rune) =>
        Rune.GetUnicodeCategory(rune) is UnicodeCategory.Format or UnicodeCategory.Control or UnicodeCategory.SpaceSeparator;

    [GeneratedRegex("\"[^\"]*\"|>[^<]+<")]
    private static partial Regex Shown();

    private static string RepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Join(directory.FullName, "FwAssist.sln")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName ?? throw new InvalidOperationException("FwAssist.sln is in no folder above the tests.");
    }
}
