using System.Windows;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using Tottepeta.App.Services;

namespace Tottepeta.App.Views;

public partial class LauncherWindow : Window
{
    private readonly UserSettings _settings;
    private readonly bool _ready;

    public LauncherWindow(UserSettings settings)
    {
        _settings = settings;
        InitializeComponent();
        // 不具合の報告で版を伝えてもらえるよう、設定画面を持たない代わりにタイトルに出す。
        Title = $"Tottepeta {AppVersion.Display}";
        MicToggle.IsChecked = settings.MicrophoneEnabled;
        SystemAudioToggle.IsChecked = settings.SystemAudioEnabled;
        AutoStartToggle.IsChecked = settings.AutoStartRecording;
        TopmostToggle.IsChecked = settings.LauncherTopmost;
        Topmost = settings.LauncherTopmost;
        _ready = true;
        // 設定値に双方向で結ぶので、トリム画面で切り替えた結果もここに反映される（保存は AppServices が行う）。
        CursorToggle.SetBinding(ToggleButton.IsCheckedProperty,
            new Binding(nameof(UserSettings.IncludeCursor)) { Source = settings, Mode = BindingMode.TwoWay });
    }

    public event EventHandler? WindowRequested;
    public event EventHandler? RegionRequested;
    public event EventHandler? MonitorRequested;
    public event EventHandler? AboutRequested;

    private void OnWindow(object sender, RoutedEventArgs e) => WindowRequested?.Invoke(this, EventArgs.Empty);
    private void OnRegion(object sender, RoutedEventArgs e) => RegionRequested?.Invoke(this, EventArgs.Empty);
    private void OnMonitor(object sender, RoutedEventArgs e) => MonitorRequested?.Invoke(this, EventArgs.Empty);
    private void OnOpenLog(object sender, RoutedEventArgs e) => LogFolder.Open();
    private void OnAbout(object sender, RoutedEventArgs e) => AboutRequested?.Invoke(this, EventArgs.Empty);

    private void OnAutoStartChanged(object sender, RoutedEventArgs e)
    {
        if (!_ready) return;
        _settings.AutoStartRecording = AutoStartToggle.IsChecked == true;
        _settings.Save();
    }

    private void OnTopmostChanged(object sender, RoutedEventArgs e)
    {
        if (!_ready) return;
        Topmost = _settings.LauncherTopmost = TopmostToggle.IsChecked == true;
        _settings.Save();
    }

    private void OnAudioChanged(object sender, RoutedEventArgs e)
    {
        // 初期値を入れている途中は、まだ片方のチェックが反映されていないので保存しない。
        if (!_ready) return;
        _settings.MicrophoneEnabled = MicToggle.IsChecked == true;
        _settings.SystemAudioEnabled = SystemAudioToggle.IsChecked == true;
        _settings.Save();
    }
}
