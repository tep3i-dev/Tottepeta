using System.Windows;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using Tottepeta.App.Services;

namespace Tottepeta.App.Views;

public partial class LauncherWindow : Window
{
    private readonly UserSettings _settings;

    public LauncherWindow(UserSettings settings)
    {
        _settings = settings;
        InitializeComponent();
        MicToggle.IsChecked = settings.MicrophoneEnabled;
        // 設定値に双方向で結ぶので、トリム画面で切り替えた結果もここに反映される（保存は AppServices が行う）。
        CursorToggle.SetBinding(ToggleButton.IsCheckedProperty,
            new Binding(nameof(UserSettings.IncludeCursor)) { Source = settings, Mode = BindingMode.TwoWay });
    }

    public event EventHandler? WindowRequested;
    public event EventHandler? RegionRequested;
    public event EventHandler? MonitorRequested;

    private void OnWindow(object sender, RoutedEventArgs e) => WindowRequested?.Invoke(this, EventArgs.Empty);
    private void OnRegion(object sender, RoutedEventArgs e) => RegionRequested?.Invoke(this, EventArgs.Empty);
    private void OnMonitor(object sender, RoutedEventArgs e) => MonitorRequested?.Invoke(this, EventArgs.Empty);

    private void OnMicChanged(object sender, RoutedEventArgs e)
    {
        if (!IsInitialized) return;
        _settings.MicrophoneEnabled = MicToggle.IsChecked == true;
        _settings.Save();
    }
}
