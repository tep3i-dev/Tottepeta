using System.Collections;
using System.Globalization;
using System.Reflection;
using System.Resources;
using System.Text.RegularExpressions;
using Tottepeta.Core.Localization;

namespace Tottepeta.Core.Tests.Localization;

public class LocalizationTests
{
    private static readonly Dictionary<string, string> English = Load(CultureInfo.InvariantCulture);
    private static readonly Dictionary<string, string> Japanese = Load(CultureInfo.GetCultureInfo("ja"));

    /// <summary>その言語の resx に書いてある分だけを読む（基準の言語で補わない）。</summary>
    private static Dictionary<string, string> Load(CultureInfo culture)
    {
        var resources = new ResourceManager("Tottepeta.Core.Localization.Strings", typeof(Strings).Assembly);
        var set = resources.GetResourceSet(culture, createIfNotExists: true, tryParents: false);
        Assert.NotNull(set);
        return set.Cast<DictionaryEntry>().ToDictionary(e => (string)e.Key, e => (string)e.Value!);
    }

    [Fact]
    public void BothLanguages_HaveSameKeys() =>
        Assert.Equal(English.Keys.Order(), Japanese.Keys.Order());

    [Fact]
    public void Properties_MatchResourceKeys()
    {
        var properties = typeof(Strings).GetProperties(BindingFlags.Public | BindingFlags.Static).Select(p => p.Name);

        Assert.Equal(English.Keys.Order(), properties.Order());
    }

    [Fact]
    public void NoValueIsEmpty()
    {
        Assert.Empty(English.Where(p => string.IsNullOrWhiteSpace(p.Value)).Select(p => p.Key));
        Assert.Empty(Japanese.Where(p => string.IsNullOrWhiteSpace(p.Value)).Select(p => p.Key));
    }

    [Fact]
    public void Placeholders_Match()
    {
        static string Placeholders(string value) =>
            string.Join(" ", Regex.Matches(value, @"\{\d+(:[^{}]*)?\}").Select(m => m.Value).Distinct().Order());

        foreach (var (key, english) in English)
            Assert.Equal($"{key}: {Placeholders(english)}", $"{key}: {Placeholders(Japanese[key])}");
    }

    [Theory]
    [InlineData(null, "ja-JP", "ja")]
    [InlineData(null, "en-US", "en")]
    [InlineData(null, "zh-CN", "en")]
    [InlineData("ja", "en-US", "ja")]
    [InlineData("en", "ja-JP", "en")]
    [InlineData("fr", "ja-JP", "ja")]
    [InlineData("", "de-DE", "en")]
    public void Language_ComesFromSettingThenWindows(string? setting, string windows, string expected) =>
        Assert.Equal(expected, UiLanguage.Resolve(setting, CultureInfo.GetCultureInfo(windows)));

    [Theory]
    [InlineData("録画を開始できませんでした。", "録画を開始できませんでした", "")]
    [InlineData("失敗しました。保存先を確かめてください。", "失敗しました", "保存先を確かめてください。")]
    [InlineData("起動できませんでした。\nログを添えてください。", "起動できませんでした", "ログを添えてください。")]
    [InlineData("Couldn't start recording.", "Couldn't start recording", "")]
    [InlineData("Export failed. Check the destination.", "Export failed", "Check the destination.")]
    [InlineData("Couldn't open the folder.\nC:\\a. b\\log.txt", "Couldn't open the folder", "C:\\a. b\\log.txt")]
    [InlineData("This ffmpeg is too old (6.1 or later is needed). Sizes are unknown.", "This ffmpeg is too old (6.1 or later is needed)", "Sizes are unknown.")]
    [InlineData("Can't export with (C:\\J. Smith\\ffmpeg.exe): no encoder. Reinstall.", "Can't export with (C:\\J. Smith\\ffmpeg.exe): no encoder", "Reinstall.")]
    [InlineData("Version 0.2.4 can't read clip.mp4 here", "Version 0.2.4 can't read clip.mp4 here", "")]
    public void Message_SplitsIntoHeadingAndBody(string message, string heading, string body) =>
        Assert.Equal((heading, body), MessageText.SplitHeading(message));
}
