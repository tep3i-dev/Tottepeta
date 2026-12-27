using System.Globalization;
using System.Resources;
using System.Runtime.CompilerServices;

namespace Tottepeta.Core.Localization;

/// <summary>
/// 画面の文言。英語が基準（Strings.resx）で、日本語は Strings.ja.resx。参照のたびに今の表示言語（CurrentUICulture）で引く。
/// 文言を足すときは 2 つの resx とこのクラスの 3 か所に足す（揃っていなければテストが落ちる）。
/// </summary>
public static class Strings
{
    private static readonly ResourceManager Resources = new("Tottepeta.Core.Localization.Strings", typeof(Strings).Assembly);

    private static string Get([CallerMemberName] string key = "") => Resources.GetString(key, CultureInfo.CurrentUICulture) ?? key;

    /// <summary>差し込みのある文言を組み立てる。数や日付は、地域の設定ではなく表示言語に合わせる。</summary>
    public static string Format(string format, params object?[] args) => string.Format(CultureInfo.CurrentUICulture, format, args);

    // ---- 複数の画面 ----
    public static string Common_OpenLog => Get();
    public static string Common_Close => Get();
    public static string Common_Cancel => Get();
    public static string Common_PcAudio => Get();
    public static string Common_IncludeCursor => Get();

    // ---- 起動・画面遷移 ----
    public static string App_StartFailed => Get();
    public static string App_OldWindows => Get();
    public static string App_Unexpected => Get();
    public static string App_PickFailed => Get();
    public static string App_StartRecordingFailed => Get();
    public static string App_RecoveryDateFormat => Get();
    public static string App_RecoveryPartial => Get();
    public static string App_RecoveryQuestion => Get();
    public static string App_RecoveryTitle => Get();
    public static string App_RecoveryFailed => Get();
    public static string Recovery_OpenPreview => Get();
    public static string Recovery_Delete => Get();
    public static string Recovery_Later => Get();
    public static string App_LogFolderFailed => Get();

    // ---- ホーム ----
    public static string Launcher_Window => Get();
    public static string Launcher_WindowTip => Get();
    public static string Launcher_Region => Get();
    public static string Launcher_RegionTip => Get();
    public static string Launcher_FullScreen => Get();
    public static string Launcher_FullScreenTip => Get();
    public static string Launcher_ManualStartHint => Get();
    public static string Launcher_Mic => Get();
    public static string Launcher_MicTip => Get();
    public static string Launcher_PcAudioTip => Get();
    public static string Launcher_Cursor => Get();
    public static string Launcher_CursorTip => Get();
    public static string Launcher_Menu => Get();
    public static string Launcher_Topmost => Get();
    public static string Launcher_StartHeading => Get();
    public static string Launcher_AutoStartName => Get();
    public static string Launcher_AutoStart => Get();
    public static string Launcher_ManualStartName => Get();
    public static string Launcher_ManualStart => Get();
    public static string Launcher_LanguageHeading => Get();
    public static string Launcher_LanguageAuto => Get();
    public static string Launcher_LanguageJapanese => Get();
    public static string Launcher_LanguageEnglish => Get();
    public static string Launcher_OpenLogTip => Get();
    public static string Launcher_About => Get();
    public static string Launcher_StartTip => Get();

    // ---- 範囲・ディスプレイ・ウィンドウの選択 ----
    public static string Picker_WindowTitle => Get();
    public static string Picker_WindowPrompt => Get();
    public static string Picker_NoWindows => Get();
    public static string Picker_WindowClosed => Get();
    public static string Picker_DisplayTitle => Get();
    public static string Picker_DisplayName => Get();
    public static string Picker_RecordDisplay => Get();
    public static string Picker_RegionTitle => Get();
    public static string Picker_RegionHint => Get();
    public static string Picker_CursorTip => Get();

    // ---- 録画バー ----
    public static string Recording_Title => Get();
    public static string Recording_WaitingTitle => Get();
    public static string Recording_Waiting => Get();
    public static string Recording_Saving => Get();
    public static string Recording_Paused => Get();
    public static string Recording_Start => Get();
    public static string Recording_StartTip => Get();
    public static string Recording_Cancel => Get();
    public static string Recording_CancelTip => Get();
    public static string Recording_Pause => Get();
    public static string Recording_PauseResume => Get();
    public static string Recording_PauseTip => Get();
    public static string Recording_Stop => Get();
    public static string Recording_StopTip => Get();
    public static string Recording_MicLevel => Get();
    public static string Recording_PcAudioLevel => Get();
    public static string Recording_HotKeyUnavailable => Get();
    public static string Recording_NoContent => Get();
    public static string Recording_Faulted => Get();
    public static string Recording_FaultCanSave => Get();
    public static string Recording_SaveFailed => Get();
    public static string Recording_LowDiskToStart => Get();
    public static string Recording_LowDiskStopped => Get();
    public static string Recording_AreaTooSmall => Get();

    // ---- 保存（プレビュー・書き出し） ----
    public static string Preview_Title => Get();
    public static string Preview_OutputSizeTip => Get();
    public static string Preview_Crop => Get();
    public static string Preview_CropTip => Get();
    public static string Preview_TrimHint => Get();
    public static string Preview_TrimStart => Get();
    public static string Preview_TrimEnd => Get();
    public static string Preview_TrimRange => Get();
    public static string Preview_MicAudio => Get();
    public static string Preview_IncludeMic => Get();
    public static string Preview_IncludeMicTip => Get();
    public static string Preview_MicLevelTip => Get();
    public static string Preview_IncludePcAudio => Get();
    public static string Preview_IncludePcAudioTip => Get();
    public static string Preview_PcAudioLevelTip => Get();
    public static string Preview_IncludeCursorTip => Get();
    public static string Preview_Save => Get();
    public static string Preview_Discard => Get();
    public static string Preview_Exporting => Get();
    public static string Preview_ExportingAs => Get();
    public static string Preview_Refitting => Get();
    public static string Preview_SaveDialogTitle => Get();
    public static string Preview_SaveFilter => Get();
    public static string Preview_DefaultFileName => Get();
    public static string Preview_FfmpegMissing => Get();
    public static string Preview_ExportFailed => Get();
    public static string Preview_FfmpegError => Get();
    public static string Preview_DiscardQuestion => Get();

    // ---- 書き出しのプリセット ----
    public static string Preset_Mail => Get();
    public static string Preset_Standard => Get();
    public static string Preset_HighQuality => Get();
    public static string Preset_MailDescription => Get();
    public static string Preset_StandardDescription => Get();
    public static string Preset_HighQualityDescription => Get();
    public static string Preset_DoesNotFit => Get();
    public static string Preset_EstimatedSize => Get();
    public static string Preset_Estimating => Get();
    public static string Preset_MaxSize => Get();

    // ---- 書き出し・クリップボードの失敗 ----
    public static string Export_TooLong => Get();
    public static string Export_StartFailed => Get();
    public static string Export_Failed => Get();
    public static string Export_ReadFailed => Get();
    public static string Export_MediaFoundationError => Get();
    public static string Export_UnsupportedSize => Get();
    public static string Export_CannotRead => Get();
    public static string Export_SizeChanged => Get();
    public static string Export_UnknownLayout => Get();
    public static string Export_SizeMismatch => Get();
    public static string Export_NoFrames => Get();
    public static string Ffmpeg_StartFailed => Get();
    public static string Ffmpeg_NoResponse => Get();
    public static string Clipboard_FileNotFound => Get();
    public static string Clipboard_EmptyFailed => Get();
    public static string Clipboard_SetFailed => Get();
    public static string Clipboard_Busy => Get();

    // ---- ffmpeg が足りないときの知らせ ----
    public static string Ffmpeg_InstallHint => Get();
    public static string Ffmpeg_NotFound => Get();
    public static string Ffmpeg_CannotExport => Get();
    public static string Ffmpeg_NoH264Encoder => Get();
    public static string Ffmpeg_NoAacEncoder => Get();
    public static string Ffmpeg_MissingFilters => Get();
    public static string Ffmpeg_TooOld => Get();

    // ---- 保存の完了 ----
    public static string Completion_Title => Get();
    public static string Completion_Heading => Get();
    public static string Completion_Copy => Get();
    public static string Completion_CopyTip => Get();
    public static string Completion_Copied => Get();
    public static string Completion_CopyFailed => Get();
    public static string Completion_OpenFolder => Get();
    public static string Completion_Exit => Get();
    public static string Completion_ExitTip => Get();
    public static string Completion_Home => Get();
    public static string Completion_HomeTip => Get();

    // ---- アプリについて・エラー ----
    public static string About_Title => Get();
    public static string About_Description => Get();
    public static string About_Version => Get();
    public static string About_Checking => Get();
    public static string About_Export => Get();
    public static string About_Licenses => Get();
    public static string About_LicensesTip => Get();
    public static string About_LicensesFailed => Get();
    public static string About_FfmpegNotFound => Get();
    public static string About_FfmpegVersion => Get();
    public static string About_FfmpegBundled => Get();
    public static string About_FfmpegInstalled => Get();
    public static string About_CannotExport => Get();
    public static string About_CheckFailed => Get();
    public static string About_EncoderAmf => Get();
    public static string About_EncoderNvenc => Get();
    public static string About_EncoderQsv => Get();
    public static string About_EncoderMediaFoundation => Get();
    public static string About_EncoderX264 => Get();
    public static string Error_LogTip => Get();
}
