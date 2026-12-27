using System.Globalization;

namespace Tottepeta.Core.Localization;

/// <summary>
/// 画面の表示言語。設定が無ければ Windows の表示言語に合わせる（日本語なら日本語、それ以外は英語）。
/// 変えるのは文言の言語（CurrentUICulture）だけで、数や日付の地域設定（CurrentCulture）には触れない。
/// </summary>
public static class UiLanguage
{
    public const string Japanese = "ja";
    public const string English = "en";

    /// <summary>最初に切り替える前の Windows の表示言語。「自動」に戻したときに使う。</summary>
    private static CultureInfo? s_windows;

    /// <param name="setting">設定の値（"ja" / "en"）。null と知らない値は自動。</param>
    public static string Resolve(string? setting, CultureInfo windowsUiCulture) => setting switch
    {
        Japanese or English => setting,
        _ => windowsUiCulture.TwoLetterISOLanguageName == Japanese ? Japanese : English,
    };

    /// <summary>これから引く文言の言語を切り替える。作り終えた画面の文言は変わらないので、呼んだ側で作り直す。</summary>
    public static void Apply(string? setting)
    {
        s_windows ??= CultureInfo.CurrentUICulture;
        var culture = CultureInfo.GetCultureInfo(Resolve(setting, s_windows));
        CultureInfo.CurrentUICulture = culture;
        CultureInfo.DefaultThreadCurrentUICulture = culture;
    }
}
