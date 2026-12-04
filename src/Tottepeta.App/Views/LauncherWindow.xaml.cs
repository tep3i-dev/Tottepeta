using System.Windows;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using Tottepeta.App.Services;
using Tottepeta.Windows.Audio;

namespace Tottepeta.App.Views;

/// <summary>
/// ホーム。表には毎回決めることだけを置き、好みの設定・ログ・アプリについては ⚙ のメニューに入れる。
/// 既定と違う設定（録画バーのボタンで開始）のときだけ、その旨を一行出す。
/// </summary>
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
        TopmostToggle.IsChecked = settings.LauncherTopmost;
        Topmost = settings.LauncherTopmost;
        MicToggle.Checked += OnAudioChanged;
        MicToggle.Unchecked += OnAudioChanged;
        SystemAudioToggle.Checked += OnAudioChanged;
        SystemAudioToggle.Unchecked += OnAudioChanged;
        // 設定値に双方向で結ぶので、トリム画面で切り替えた結果もここに反映される（保存は AppServices が行う）。
        CursorToggle.SetBinding(ToggleButton.IsCheckedProperty,
            new Binding(nameof(UserSettings.IncludeCursor)) { Source = settings, Mode = BindingMode.TwoWay });
        ShowStartMode();
        _ready = true;
        IsVisibleChanged += (_, _) =>
        {
            if (IsVisible) RefreshMicrophone();
            else CloseOverlays();
        };
    }

    public event EventHandler? WindowRequested;
    public event EventHandler? RegionRequested;
    public event EventHandler? MonitorRequested;
    public event EventHandler? AboutRequested;

    private void OnWindow(object sender, RoutedEventArgs e) => WindowRequested?.Invoke(this, EventArgs.Empty);
    private void OnRegion(object sender, RoutedEventArgs e) => RegionRequested?.Invoke(this, EventArgs.Empty);
    private void OnMonitor(object sender, RoutedEventArgs e) => MonitorRequested?.Invoke(this, EventArgs.Empty);

    /// <summary>マイクが無い PC ではマイクのトグルを出さない（押しても録れないため）。挿し直しに備え、ホームを出すたびに確かめる。</summary>
    private void RefreshMicrophone() =>
        MicToggle.Visibility = MfMicrophoneCapturer.IsDeviceAvailable() ? Visibility.Visible : Visibility.Collapsed;

    private void OnAudioChanged(object sender, RoutedEventArgs e)
    {
        if (!_ready) return;
        _settings.MicrophoneEnabled = MicToggle.IsChecked == true;
        _settings.SystemAudioEnabled = SystemAudioToggle.IsChecked == true;
        _settings.Save();
    }

    private void OnTopmostChanged(object sender, RoutedEventArgs e)
    {
        if (!_ready) return;
        Topmost = _settings.LauncherTopmost = TopmostToggle.IsChecked == true;
        _settings.Save();
    }

    // ---- ⚙ のメニュー ----

    private void OnMenuToggle(object sender, RoutedEventArgs e)
    {
        bool open = MenuToggle.IsChecked == true;
        Menu.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
        if (open) DismissTip();
    }

    private void CloseMenu()
    {
        Menu.Visibility = Visibility.Collapsed;
        MenuToggle.IsChecked = false;
    }

    private void CloseOverlays()
    {
        CloseMenu();
        StartTip.Visibility = Visibility.Collapsed;
    }

    /// <summary>メニューの外を押したら閉じる（⚙ 自身はトグルの処理に任せる）。</summary>
    private void OnPreviewMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (Menu.Visibility != Visibility.Visible || e.OriginalSource is not DependencyObject hit) return;
        if (IsInside(hit, Menu) || IsInside(hit, MenuToggle)) return;
        CloseMenu();
    }

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Escape || Menu.Visibility != Visibility.Visible) return;
        CloseMenu();
        MenuToggle.Focus();
        e.Handled = true;
    }

    private static bool IsInside(DependencyObject node, DependencyObject container)
    {
        for (var d = node; d is not null; d = d is Visual or System.Windows.Media.Media3D.Visual3D ? VisualTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d))
            if (d == container) return true;
        return false;
    }

    private void OnAutoStartPicked(object sender, RoutedEventArgs e) => SetAutoStart(true);
    private void OnManualStartPicked(object sender, RoutedEventArgs e) => SetAutoStart(false);

    private void SetAutoStart(bool auto)
    {
        _settings.AutoStartRecording = auto;
        _settings.Save();
        ShowStartMode();
        CloseMenu();
    }

    private void ShowStartMode()
    {
        bool auto = _settings.AutoStartRecording;
        AutoStartMark.Visibility = auto ? Visibility.Visible : Visibility.Hidden;
        ManualStartMark.Visibility = auto ? Visibility.Hidden : Visibility.Visible;
        ManualStartHint.Visibility = auto ? Visibility.Collapsed : Visibility.Visible;
    }

    private void OnOpenLog(object sender, RoutedEventArgs e)
    {
        CloseMenu();
        LogFolder.Open();
    }

    private void OnAbout(object sender, RoutedEventArgs e)
    {
        CloseMenu();
        AboutRequested?.Invoke(this, EventArgs.Empty);
    }

    // ---- 1 度だけの案内 ----

    /// <summary>初めて録画したあとにホームへ戻ったとき、録画の始め方を ⚙ で変えられることを 1 度だけ知らせる。</summary>
    public void ShowStartTipOnce()
    {
        if (_settings.StartTipShown) return;
        _settings.StartTipShown = true;
        _settings.Save();
        StartTip.Visibility = Visibility.Visible;
    }

    private void OnCloseTip(object sender, RoutedEventArgs e) => DismissTip();

    private void DismissTip() => StartTip.Visibility = Visibility.Collapsed;
}
