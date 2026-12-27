using System.ComponentModel;
using System.Runtime.CompilerServices;
using Tottepeta.App.Services;
using Tottepeta.Core.Capture;
using Tottepeta.Core.Export;
using Tottepeta.Core.Localization;
using Tottepeta.Core.Recording;

namespace Tottepeta.App.Views;

/// <summary>プリセット1つ分の表示。ユーザーには宛先名と予想サイズだけを見せる（原則3）。</summary>
public sealed class PresetOption : INotifyPropertyChanged
{
    private string _sizeText = "";
    private bool _fits = true;
    private bool _isSelected;

    public PresetOption(ExportPreset preset, string description)
    {
        Preset = preset;
        Description = description;
    }

    public ExportPreset Preset { get; }
    public string Name => Preset.DisplayName;
    public string Description { get; }
    public ExportPlanResult? Result { get; private set; }

    public string SizeText { get => _sizeText; private set => Set(ref _sizeText, value); }
    public bool Fits { get => _fits; private set => Set(ref _fits, value); }
    public bool IsSelected { get => _isSelected; set => Set(ref _isSelected, value); }

    /// <param name="estimating">解析中なら true。解析できない ffmpeg なら false（予想サイズは出さない）。</param>
    internal void Update(ExportPlanResult result, bool estimating)
    {
        Result = result;
        Fits = result.Fits;
        // 予想サイズは解析の結果から出す。解析が終わるまでは「見積もり中」（保存はできる）。
        SizeText = result.Plan switch
        {
            null => Strings.Preset_DoesNotFit,
            { EstimatedBytes: { } bytes } => Strings.Format(Strings.Preset_EstimatedSize, FileSizeText.Format(bytes)),
            _ when estimating => Strings.Preset_Estimating,
            _ => Preset.MaxBytes is { } max ? Strings.Format(Strings.Preset_MaxSize, FileSizeText.Format(max)) : "—",
        };
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    private void Set<T>(ref T field, T value, [CallerMemberName] string? name = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return;
        field = value;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }
}

/// <summary>
/// プレビュー/書き出し画面の状態。予想サイズは録画の解析結果（<see cref="ComplexityProfile"/>）から、
/// トリム範囲・切り抜き・音声を変えるたびに計算し直す。
/// </summary>
public sealed class PreviewViewModel : INotifyPropertyChanged, IDisposable
{
    private readonly IExportPlanner _planner;
    private readonly RecordingResult _recording;
    private readonly UserSettings _settings;
    private TrimRange _trim;
    private bool _includeMicrophone = true;
    private bool _includeSystemAudio = true;
    private bool _cropEnabled;
    private PixelRect _cropRect;
    private ComplexityProfile? _profile;
    private VideoEncoder _encoder = VideoEncoder.X264;
    private bool _canEstimate = true;

    public PreviewViewModel(IExportPlanner planner, RecordingResult recording, UserSettings settings)
    {
        _planner = planner;
        _recording = recording;
        _settings = settings;
        _settings.PropertyChanged += OnSettingsChanged;
        _trim = TrimRange.Full(recording.Duration);
        _cropRect = new PixelRect(0, 0, recording.VideoSize.Width, recording.VideoSize.Height);
        Presets =
        [
            new PresetOption(ExportPreset.Mail, Strings.Preset_MailDescription),
            new PresetOption(ExportPreset.Standard, Strings.Preset_StandardDescription),
            new PresetOption(ExportPreset.HighQuality, Strings.Preset_HighQualityDescription),
        ];
        Presets[1].IsSelected = true;
        foreach (var p in Presets) p.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(PresetOption.IsSelected)) Notify(); };
        Recalculate();
    }

    public IReadOnlyList<PresetOption> Presets { get; }

    public TrimRange Trim
    {
        get => _trim;
        set
        {
            _trim = value;
            Recalculate();
        }
    }

    /// <summary>カーソルの軌跡がある録画か（無ければスイッチを出さない）。</summary>
    public bool CanIncludeCursor => _recording.Cursor is not null;

    /// <summary>書き出しにマウスカーソルを含めるか。録画前の選択画面で選んだ値が初期値で、ここでの変更も次回へ引き継ぐ。</summary>
    public bool IncludeCursor
    {
        get => CanIncludeCursor && _settings.IncludeCursor;
        set => _settings.IncludeCursor = value;
    }

    /// <summary>映像を矩形で切り抜くか。</summary>
    public bool CropEnabled
    {
        get => _cropEnabled;
        set
        {
            if (_cropEnabled == value) return;
            _cropEnabled = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(CropEnabled)));
            Recalculate();
        }
    }

    /// <summary>切り抜き枠（映像のピクセル座標、未補正）。</summary>
    public PixelRect CropRect
    {
        get => _cropRect;
        set
        {
            _cropRect = value;
            Recalculate();
        }
    }

    /// <summary>書き出しに使う切り抜き範囲。切り抜かない（または枠が映像全体）なら null。</summary>
    public PixelRect? Crop => _cropEnabled ? VideoCrop.Normalize(_cropRect, _recording.VideoSize) : null;

    /// <summary>プリセットごとの書き出しの大きさ（切り抜き・高 DPI の縮小後）。</summary>
    public PixelSize OutputSizeFor(ExportPreset preset) =>
        ExportGeometry.OutputSize(_recording.VideoSize, Crop, _recording.DisplayScale, preset);

    /// <summary>予想サイズの解析をする大きさ（メール用・標準と同じ）。高画質はここから換算する。</summary>
    public PixelSize AnalysisSize => OutputSizeFor(ExportPreset.Standard);

    /// <summary>
    /// 録画の解析結果。切り抜きが変わると解析し直しになるので、その間は null（予想サイズは「見積もり中」）。
    /// </summary>
    public ComplexityProfile? Profile
    {
        get => _profile;
        set
        {
            _profile = value;
            Recalculate();
        }
    }

    /// <summary>書き出しに使うエンコーダと、予想サイズを出せるか（見つかった ffmpeg で決まる）。</summary>
    public void SetFfmpeg(VideoEncoder encoder, bool canEstimate)
    {
        _encoder = encoder;
        _canEstimate = canEstimate;
        Recalculate();
    }

    public VideoEncoder Encoder => _encoder;

    /// <summary>書き出す音声のチャンネル数。マイクだけならモノラル、PC の音を含めばステレオ。</summary>
    public int AudioChannels => IncludeSystemAudio ? 2 : IncludeMicrophone ? 1 : 0;

    public bool HasMicrophone => _recording.Track(AudioSource.Microphone) is not null;
    public bool HasSystemAudio => _recording.Track(AudioSource.SystemAudio) is not null;

    /// <summary>録ったマイクの音を書き出しに含めるか。録画ごとの選択で、次回へは引き継がない。</summary>
    public bool IncludeMicrophone
    {
        get => HasMicrophone && _includeMicrophone;
        set => SetAudio(ref _includeMicrophone, value);
    }

    /// <summary>録った PC の音を書き出しに含めるか。</summary>
    public bool IncludeSystemAudio
    {
        get => HasSystemAudio && _includeSystemAudio;
        set => SetAudio(ref _includeSystemAudio, value);
    }

    /// <summary>書き出しに含める音声ファイル。</summary>
    public IReadOnlyList<string> SelectedAudioPaths =>
        _recording.AudioTracks
            .Where(t => t.Source == AudioSource.Microphone ? IncludeMicrophone : IncludeSystemAudio)
            .Select(t => t.Path)
            .ToList();

    private void SetAudio(ref bool field, bool value, [CallerMemberName] string? name = null)
    {
        if (field == value) return;
        field = value;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
        // 音声の有無で音声ビットレート分の容量が変わる。
        Recalculate();
    }

    private void OnSettingsChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(UserSettings.IncludeCursor))
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IncludeCursor)));
    }

    /// <summary>設定はアプリ全体で共有されるため、画面を閉じたら購読を外す。</summary>
    public void Dispose() => _settings.PropertyChanged -= OnSettingsChanged;

    public PresetOption Selected => Presets.FirstOrDefault(p => p.IsSelected) ?? Presets[1];

    /// <summary>選んだプリセットに収まらないときの案内。収まるなら null。</summary>
    public string? Message => Selected.Result?.ErrorMessage;

    public bool CanSave => Selected.Fits;

    public string TrimText => Strings.Format(Strings.Preview_TrimRange, Format(_trim.Start), Format(_trim.End), Format(_trim.Duration));

    public ExportPlan? SelectedPlan => Selected.Result?.Plan;

    /// <summary>選んだプリセットで書き出す映像の大きさ（切り抜き・縮小後）。</summary>
    public string SizeText => OutputSizeFor(Selected.Preset).ToString();

    private void Recalculate()
    {
        foreach (var p in Presets)
        {
            var size = OutputSizeFor(p.Preset);
            long? estimate = _profile?.EstimateVideoBytes(_trim, p.Preset.Crf, size, _encoder);
            p.Update(_planner.Plan(p.Preset, _trim.Duration, AudioChannels, size, estimate, _encoder), _canEstimate);
        }
        Notify();
    }

    private void Notify()
    {
        foreach (var name in new[] { nameof(Selected), nameof(Message), nameof(CanSave), nameof(TrimText), nameof(SelectedPlan), nameof(SizeText) })
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }

    public static string Format(TimeSpan t) =>
        t.TotalHours >= 1 ? t.ToString(@"h\:mm\:ss") : $"{(int)t.TotalMinutes}:{t.Seconds:00}.{t.Milliseconds / 100}";

    public event PropertyChangedEventHandler? PropertyChanged;
}
