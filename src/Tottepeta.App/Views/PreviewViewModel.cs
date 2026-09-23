using System.ComponentModel;
using System.Runtime.CompilerServices;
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
public sealed class PreviewViewModel : INotifyPropertyChanged
{
    private readonly IBitrateCalculator _calculator;
    private readonly RecordingResult _recording;
    private TrimRange _trim;

    public PreviewViewModel(IBitrateCalculator calculator, RecordingResult recording)
    {
        _calculator = calculator;
        _recording = recording;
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

    public PresetOption Selected => Presets.FirstOrDefault(p => p.IsSelected) ?? Presets[1];

    /// <summary>選んだプリセットに収まらないときの案内。収まるなら null。</summary>
    public string? Message => Selected.Result?.ErrorMessage;

    public bool CanSave => Selected.Fits;

    public string TrimText => $"{Format(_trim.Start)} – {Format(_trim.End)}（{Format(_trim.Duration)}）";

    public ExportPlan? SelectedPlan => Selected.Result?.Plan;

    private void Recalculate()
    {
        foreach (var p in Presets)
            p.Update(_calculator.Calculate(p.Preset, _trim.Duration, _recording.HasAudio, _recording.VideoSize));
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
