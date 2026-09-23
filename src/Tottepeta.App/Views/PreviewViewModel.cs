using System.ComponentModel;
using System.Runtime.CompilerServices;
using Tottepeta.App.Services;
using Tottepeta.Core.Export;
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

    internal void Update(ExportPlanResult result)
    {
        Result = result;
        Fits = result.Fits;
        SizeText = result.Plan is { } plan
            ? (Preset.MaxBytes is null ? "約 " : "最大 ") + FileSizeText.Format(plan.EstimatedBytes)
            : "収まりません";
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    private void Set<T>(ref T field, T value, [CallerMemberName] string? name = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return;
        field = value;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }
}

/// <summary>プレビュー/書き出し画面の状態。トリム範囲が変わるたびに各プリセットの予想サイズを逆算し直す。</summary>
public sealed class PreviewViewModel : INotifyPropertyChanged, IDisposable
{
    private readonly IBitrateCalculator _calculator;
    private readonly RecordingResult _recording;
    private readonly UserSettings _settings;
    private TrimRange _trim;
    private bool _includeMicrophone = true;
    private bool _includeSystemAudio = true;

    public PreviewViewModel(IBitrateCalculator calculator, RecordingResult recording, UserSettings settings)
    {
        _calculator = calculator;
        _recording = recording;
        _settings = settings;
        _settings.PropertyChanged += OnSettingsChanged;
        _trim = TrimRange.Full(recording.Duration);
        Presets =
        [
            new PresetOption(ExportPreset.Mail, "メールに添付"),
            new PresetOption(ExportPreset.Standard, "Teams・チャットで共有"),
            new PresetOption(ExportPreset.HighQuality, "画質を優先"),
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

    public string TrimText => $"{Format(_trim.Start)} – {Format(_trim.End)}（{Format(_trim.Duration)}）";

    public ExportPlan? SelectedPlan => Selected.Result?.Plan;

    private void Recalculate()
    {
        foreach (var p in Presets)
            p.Update(_calculator.Calculate(p.Preset, _trim.Duration, SelectedAudioPaths.Count > 0, _recording.VideoSize));
        Notify();
    }

    private void Notify()
    {
        foreach (var name in new[] { nameof(Selected), nameof(Message), nameof(CanSave), nameof(TrimText), nameof(SelectedPlan) })
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }

    public static string Format(TimeSpan t) =>
        t.TotalHours >= 1 ? t.ToString(@"h\:mm\:ss") : $"{(int)t.TotalMinutes}:{t.Seconds:00}.{t.Milliseconds / 100}";

    public event PropertyChangedEventHandler? PropertyChanged;
}
