using System.Runtime.InteropServices;
using ClamshellWatcher.Core;
using ClamshellWatcher.Diagnostics;
using ClamshellWatcher.Resources;
using ClamshellWatcher.SettingsApp.Pages;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media.Animation;
using Microsoft.UI.Xaml.Navigation;
using Windows.Graphics;
using WinRT.Interop;

namespace ClamshellWatcher.SettingsApp;

/// <summary>
/// 設定ウィンドウ。トレイアイコンを持たない常駐の代わりに、状態の表示と操作をまとめて受け持つ。
///
/// ページの切り替えは ModernFlyouts の設定画面と同じ作り（NavigationView ＋ Frame）。
/// 設定と状態は <see cref="SettingsModel"/> にまとめ、各ページに渡す。
/// </summary>
public sealed partial class SettingsWindow : Window
{
    /// <summary>ウィンドウの大きさ（DIP）。分類を開いたままページが読める幅にする。</summary>
    private const int WidthDip = 1000;
    private const int HeightDip = 760;

    /// <summary>status.json の変化を受けてから表示を更新するまでの間。続けて書かれるので間引く。</summary>
    private static readonly TimeSpan RefreshDelay = TimeSpan.FromMilliseconds(300);

    private readonly SettingsModel _model;
    private readonly DispatcherQueueTimer _refreshTimer;
    private readonly FileSystemWatcher? _statusWatcher;

    /// <summary>「起動する」のあと、少し待ってから表示を更新するタイマー。参照を持たないと回収される。</summary>
    private DispatcherQueueTimer? _startedTimer;

    /// <summary>
    /// InfoBar は閉じても（IsOpen = false）高さ 0 の要素として残り、StackPanel の Spacing が余計に入る。
    /// 閉じているときは場所を取らないよう、IsOpen に合わせて Visibility を切り替える（× で閉じたときも含む）。
    /// </summary>
    private static void CollapseWhenClosed(InfoBar bar)
    {
        bar.Visibility = bar.IsOpen ? Visibility.Visible : Visibility.Collapsed;
        bar.RegisterPropertyChangedCallback(InfoBar.IsOpenProperty, (sender, _) =>
        {
            var infoBar = (InfoBar)sender;
            infoBar.Visibility = infoBar.IsOpen ? Visibility.Visible : Visibility.Collapsed;
        });
    }

    /// <summary>ページの切り替えに合わせて分類の選択を動かしている間。</summary>
    private bool _syncingSelection;

    public SettingsWindow()
    {
        InitializeComponent();

        // x:Bind は Window では有効になるまで評価されない。先に評価して、分類の名前を見出しに使えるようにする。
        Bindings.Update();

        CollapseWhenClosed(NotRunningBar);
        CollapseWhenClosed(ErrorBar);

        // アラビア語・ヘブライ語・ペルシア語では、画面全体を右から左に並べる（分類は右、スイッチは左）。
        if (Localization.IsRightToLeft) Root.FlowDirection = FlowDirection.RightToLeft;

        Title = Strings.Window_Title;
        ExtendsContentIntoTitleBar = true;
        SetTitleBar(AppTitleBar);

        // 最小化・閉じるボタンを 48 の高いタイトルバーに合わせる。
        AppWindow.TitleBar.PreferredHeightOption = TitleBarHeightOption.Tall;

        // タスクバーと Alt+Tab のアイコン。exe に埋め込んだものとは別に、ウィンドウにも渡す。
        var icon = Path.Combine(AppContext.BaseDirectory, "Assets", "AppIcon.ico");
        if (File.Exists(icon)) AppWindow.SetIcon(icon);

        var scale = GetDpiForWindow(WindowNative.GetWindowHandle(this)) / 96.0;
        AppWindow.Resize(new SizeInt32((int)(WidthDip * scale), (int)(HeightDip * scale)));

        if (AppWindow.Presenter is OverlappedPresenter presenter)
        {
            presenter.PreferredMinimumWidth = 520;
            presenter.PreferredMinimumHeight = 480;
        }

        _refreshTimer = DispatcherQueue.CreateTimer();
        _refreshTimer.Interval = RefreshDelay;
        _refreshTimer.IsRepeating = false;
        _refreshTimer.Tick += (_, _) => _model!.Refresh();

        _model = new SettingsModel(ScheduleRefresh) { Navigate = NavigateTo };
        _model.Changed += (_, _) => UpdateNotices();
        _model.Error += (_, message) =>
        {
            ErrorBar.Message = message;
            ErrorBar.IsOpen = true;
        };

        _statusWatcher = WatchStatusFile();

        // 前に出てきたとき（ほかのアプリから戻ってきたとき）にも最新にする。
        Activated += (_, e) =>
        {
            if (e.WindowActivationState != WindowActivationState.Deactivated) ScheduleRefresh();
        };

        Closed += (_, _) => _statusWatcher?.Dispose();

        // 常駐が止まっていたら、ついでに起動する。
        if (!AppCommands.IsRunning()) _model.StartResident();

        _model.Refresh();
        NavigateTo("general");
    }

#if DEBUG
    /// <summary>動作確認用。タグ（general / lid / numlock / about）のページを開く。</summary>
    internal void ShowPage(string tag) => NavigateTo(tag);
#endif

    /// <summary>2 回目の起動で呼ばれる。開いているウィンドウを前に出す。</summary>
    internal void BringToFront()
    {
        if (AppWindow.Presenter is OverlappedPresenter { State: OverlappedPresenterState.Minimized } presenter)
        {
            presenter.Restore();
        }

        AppWindow.Show();
        Activate();
    }

    // ------------------------------------------------------------------
    // 更新
    // ------------------------------------------------------------------

    private FileSystemWatcher? WatchStatusFile()
    {
        try
        {
            DataDirectory.Ensure();

            var watcher = new FileSystemWatcher(DataDirectory.Path, StatusSnapshot.FileName)
            {
                NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.FileName | NotifyFilters.CreationTime,
            };

            // 常駐は一時ファイルから置き換えて書くので、Renamed でも届く。
            watcher.Changed += (_, _) => DispatcherQueue.TryEnqueue(ScheduleRefresh);
            watcher.Created += (_, _) => DispatcherQueue.TryEnqueue(ScheduleRefresh);
            watcher.Renamed += (_, _) => DispatcherQueue.TryEnqueue(ScheduleRefresh);
            watcher.EnableRaisingEvents = true;
            return watcher;
        }
        catch (Exception ex)
        {
            Logger.Warn($"status.json を見張れませんでした: {ex.Message}");
            return null;
        }
    }

    private void ScheduleRefresh()
    {
        _refreshTimer.Stop();
        _refreshTimer.Start();
    }

    private void UpdateNotices()
    {
        NotRunningBar.IsOpen = !_model.Running;
    }

    private void StartResident_Click(object sender, RoutedEventArgs e)
    {
        _model.StartResident();

        // 起動して status.json を書くまで少しかかる。書かれたら見張りで更新されるが、念のため。
        if (_startedTimer is null)
        {
            _startedTimer = DispatcherQueue.CreateTimer();
            _startedTimer.Interval = TimeSpan.FromSeconds(2);
            _startedTimer.IsRepeating = false;
            _startedTimer.Tick += (_, _) => _model.Refresh();
        }

        _startedTimer.Stop();
        _startedTimer.Start();
    }

    // ------------------------------------------------------------------
    // ページの切り替え（ModernFlyouts と同じ作り）
    // ------------------------------------------------------------------

    private static Type PageFor(string? tag) => tag switch
    {
        "lid" => typeof(LidPage),
        "numlock" => typeof(NumLockPage),
        "about" => typeof(AboutPage),
        _ => typeof(GeneralPage),
    };

    private IEnumerable<NavigationViewItem> AllItems =>
        NavView.MenuItems.Concat(NavView.FooterMenuItems).OfType<NavigationViewItem>();

    private void NavigateTo(string tag)
    {
        var page = PageFor(tag);
        if (ContentFrame.CurrentSourcePageType == page) return;

        ContentFrame.Navigate(page, _model, new EntranceNavigationTransitionInfo());
    }

    private void NavView_SelectionChanged(NavigationView sender, NavigationViewSelectionChangedEventArgs args)
    {
        if (_syncingSelection || args.SelectedItem is not NavigationViewItem item) return;
        NavigateTo(item.Tag as string ?? "general");
    }

    /// <summary>どの経路で移っても、見出しと分類の選択をページに合わせる。</summary>
    private void ContentFrame_Navigated(object sender, NavigationEventArgs e)
    {
        // 戻る操作は無いので、履歴は持たない。
        ContentFrame.BackStack.Clear();

        var item = AllItems.FirstOrDefault(i => PageFor(i.Tag as string) == e.SourcePageType);
        if (item is null) return;

        HeaderText.Text = item.Content?.ToString();

        _syncingSelection = true;
        NavView.SelectedItem = item;
        _syncingSelection = false;
    }

    private void AppTitleBar_PaneToggleRequested(TitleBar sender, object args)
    {
        NavView.IsPaneOpen = !NavView.IsPaneOpen;
    }

    [DllImport("user32.dll")]
    private static extern uint GetDpiForWindow(nint hwnd);
}
