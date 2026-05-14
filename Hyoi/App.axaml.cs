using System;
using System.Collections.Specialized;
using System.IO;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Styling;
using Avalonia.Threading;
using Hyoi.Models;
using Hyoi.Resources;
using Hyoi.Services;
using Hyoi.ViewModels;
using Hyoi.Views;

namespace Hyoi
{
  public partial class App : Application
  {
    private MainWindow? _mainWindow;
    private MainWindowViewModel? _mainViewModel;
    private IDragWatcherService? _dragWatcher;
    private IShelfDockService? _dockService;
    private IAppSettingsService? _settingsService;
    private ITaskbarStateService? _taskbarService;
    private IStartupRegistrationService? _startupService;
    private SingleInstanceSignalService? _singleInstanceSignalService;
    private AppSettings _settings = new();
    private bool _isExiting;

    /// <summary>
    /// 起動シーケンスでウィンドウが Activated イベントを誤発火することがあるため、
    /// 「タスクバークリック起因の Activated だけに反応したい」処理を抑止するためのフラグ。
    /// OnMainWindowOpened のあと 1 ディスパッチサイクル遅らせて立てる。
    /// </summary>
    private bool _isStartupComplete;

    // ---- 近接ゾーンモード（BehaviorMode.SnapOnProximity）用の状態 ----

    /// <summary>近接ゾーン由来で Show 済みか。Hide のデバウンス制御に使う。</summary>
    private bool _proximityShown;

    /// <summary>カーソルが近接ゾーンを抜けてから Hide するまでのデバウンスタイマー。</summary>
    private DispatcherTimer? _proximityHideTimer;

    /// <summary>近接ゾーンを抜けて Hide が走るまでの猶予 (ms)。境界をかすめるたびに消える挙動を抑止する。</summary>
    private const int ProximityHideDelayMs = 400;

    // 設定ダイアログから参照する用の公開プロパティ。
    // DI コンテナを使わない方針なので、ダイアログ側は (Application.Current as App) 経由で取得する。
    public AppSettings Settings => _settings;
    public IAppSettingsService SettingsService =>
      _settingsService ?? throw new System.InvalidOperationException("Settings service not initialized.");
    public IStartupRegistrationService StartupService =>
      _startupService ?? throw new System.InvalidOperationException("Startup service not initialized.");

    public override void Initialize()
    {
      AvaloniaXamlLoader.Load(this);
    }

    public override void OnFrameworkInitializationCompleted()
    {
      if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
      {
        var iconService = new Win32ShellIconService();
        var storageService = new JsonShelfStorageService();
        var urlCacheService = new UrlShortcutCacheService();
        // 設定は Program.Main で先読み済み（言語確定のため）。同インスタンスを再利用して
        // 二重 I/O を避ける。null フォールバックは設計上発生しないが念のため。
        _settingsService = Program.PreloadedSettingsService ?? new JsonAppSettingsService();
        _settings = Program.PreloadedSettings ?? _settingsService.Load();

        // テーマ：保存値を MainWindow 構築前に反映しておく。
        // ResourceDictionary.ThemeDictionaries が初回レンダリングから正しい色で解決される。
        ApplyTheme(_settings.Theme);

        // ログイン時起動：保存された希望値とレジストリ実状態を揃える。
        // ユーザーが手動でレジストリを編集したケースでも、保存された希望値が常に勝つ。
        _startupService = new WindowsStartupRegistrationService();
        _startupService.Sync(_settings.RunAtLogin);

        _mainViewModel = new MainWindowViewModel(iconService, storageService, urlCacheService);
        _mainWindow = new MainWindow
        {
          DataContext = _mainViewModel,
        };

        // トレイ／タスクバー XOR：ウィンドウ表示前に確定させておく。
        // ShowInTaskbar の動的書換は Win32 EXSTYLE 操作を伴うため、できるだけ最初に決めておく方が
        // タイミング起因の不具合（位置ジャンプ等）を引きにくい。
        ApplyTrayMode(_settings.ShowTrayIcon);

        // トレイメニューの Language サブメニューに現在の選択を反映
        // （NativeMenuItem.IsChecked の XAML 既定は false で、ラジオ印が消えた状態で起動するため）。
        RefreshTrayLanguageChecks();

        _mainWindow.Closing += OnMainWindowClosing;
        _mainWindow.Opened += OnMainWindowOpened;
        // タスクバーエントリ（ShowInTaskbar=true 時）のクリックで「表示」させるための購読。
        // Activated は他経路でも飛ぶが Show() は冪等（Visible 中は no-op）なので副作用は無い。
        _mainWindow.Activated += OnMainWindowActivated;

        desktop.ShutdownMode = ShutdownMode.OnExplicitShutdown;
        desktop.MainWindow = _mainWindow;

        // タスクバー状態サービス（Bottom スナップ + 自動非表示モード追随用）
        _taskbarService = new Win32TaskbarStateService();

        // ドックサービス：ウィンドウのスライド表示を担当
        _dockService = new ShelfDockService(_mainWindow, _taskbarService);

        // 辺切り替えに伴う向き変化を VM に反映（ItemsControl のレイアウトが切り替わる）
        _dockService.OrientationChanged += OnDockOrientationChanged;

        // 永続化された辺・オフセットを反映（位置の即時反映は OnMainWindowOpened で）
        // SetDockPosition の中で ApplyOrientationFor が走り、初期向きが VM へ伝搬する
        _dockService.SetDockPosition(_settings.DockEdge, _settings.EdgeOffset);

        // ユーザーがドラッグでスナップ位置を変えたら設定保存
        _dockService.DockPositionChanged += OnDockPositionChanged;

        // シェルフに項目がある時はピン留め（常時表示）
        UpdatePinState();
        _mainViewModel.Items.CollectionChanged += OnItemsCollectionChanged;

        // FollowCursor (floating) モードならスナップ系を抑止する。
        // 起動時の表示位置は通常通り（保存された DockEdge / EdgeOffset）に確定させ、
        // 次の OLE ドラッグで ShowAt がカーソル位置へ移動させる流れ。
        _dockService.SuspendSnap = (_settings.Behavior == BehaviorMode.FollowCursor);

        // Avalonia は ApplicationLifetime のフロー内で MainWindow を自動的に Show する。
        // Show される前に Window.Position を hidden / visible に確定させておかないと、
        // WindowStartupLocation="Manual" の既定座標（あるいは前回 OS が記憶した座標）に
        // ウィンドウが出て、空シェルフが起動直後に画面に表示されてしまう。
        // OnMainWindowOpened での SnapTo* は Show 後の保険として残してある（DPI 再計算・
        // マルチモニタ構成変化の補正用）。
        if (_dockService.IsPinned)
          _dockService.SnapToVisible();
        else
          _dockService.SnapToHidden();

        // ドラッグ監視：精密判定で OLE ドラッグのみ検知
        _dragWatcher = new Win32DragWatcherService();
        _dragWatcher.DragStarted += OnGlobalDragStarted;
        _dragWatcher.DragEnded += OnGlobalDragEnded;
        _dragWatcher.CursorMovedDuringDrag += OnGlobalCursorMovedDuringDrag;
        _dragWatcher.Start();

        // 二重起動シグナル受信サーバ：後発インスタンスからの接続を受けて Show() させる。
        // Program.Main 側で既に「先客 = 自分」と確定しているのでサーバを名乗ってよい。
        // パイプ作成は内部スレッドで非同期に始まるので、起動直後の極短いタイミングで
        // 別プロセスが立ち上がるとシグナルが落ちる可能性はあるが、その場合でも
        // 後発側は何もせず終了する（無害）。
        _singleInstanceSignalService = new SingleInstanceSignalService();
        _singleInstanceSignalService.StartServer(OnSecondInstanceActivateRequested);

        desktop.Exit += (_, _) =>
        {
          _dragWatcher?.Dispose();
          _singleInstanceSignalService?.Dispose();
        };
      }

      base.OnFrameworkInitializationCompleted();
    }

    private void OnMainWindowOpened(object? sender, EventArgs e)
    {
      // 起動時の表示位置決定：項目があればピン留め（表示）、なければ隠す
      if (_dockService is null)
        return;

      if (_dockService.IsPinned)
        _dockService.SnapToVisible();
      else
        _dockService.SnapToHidden();

      // ここまでで「初期位置の確定」が済んだので、ユーザードラッグ追跡（PositionChanged 監視）を開始する。
      // 早すぎると Avalonia 自身の Show 過程の Position 確定を「ユーザードラッグ」と誤認して
      // 起動直後にスナップアニメが暴発する（＝空シェルフが visible 位置に出てしまう）。
      _dockService.StartTrackingUserMoves();

      // 起動完了マーカー：これ以降の Activated は「ユーザーがタスクバー等を操作した」と見なす。
      // Post で 1 サイクル遅延させて、Opened 直後の遅延 Activated（あれば）も拾わないようにする。
      Dispatcher.UIThread.Post(() => _isStartupComplete = true);
    }

    /// <summary>
    /// ウィンドウが前面化された（タスクバークリック・Alt+Tab 等）。
    /// このイベントは「ユーザーがタスクバーを押した」以外にも、設定ダイアログを閉じた直後の
    /// 再アクティブ化、トレイ右クリックメニュー表示時の一時フォーカス遷移、起動時の遅延フォーカス
    /// などからも発火する。これらに広く反応すると「空シェルフが勝手に出てくる」誤動作になる。
    /// そこで反応条件を「ピン留め中（＝項目あり）」に絞る：本来の目的である「✕ で消した人の
    /// タスクバー経由復活」は項目あり時のみ意味があり、空シェルフはドラッグで再表示されるので
    /// 復活手段は不要。
    /// </summary>
    private void OnMainWindowActivated(object? sender, EventArgs e)
    {
      if (!_isStartupComplete)
        return;
      if (_dockService is null || !_dockService.IsPinned)
        return;
      _dockService.Show();
    }

    private void OnDockPositionChanged(object? sender, DockPositionChangedEventArgs e)
    {
      // ユーザーがドラッグでスナップ位置を変えた → 設定を保存
      _settings.DockEdge = e.Edge;
      _settings.EdgeOffset = e.Offset;
      _settingsService?.Save(_settings);
    }

    private void OnDockOrientationChanged(object? sender, bool isHorizontal)
    {
      // 向き変化を VM へ。ItemsControl のレイアウト・スクロールバーが追従する
      if (_mainViewModel is not null)
        _mainViewModel.IsHorizontal = isHorizontal;
    }

    private void OnItemsCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
      UpdatePinState();
    }

    private void UpdatePinState()
    {
      if (_dockService is null || _mainViewModel is null)
        return;

      var hadItems = _dockService.IsPinned;
      var hasItems = _mainViewModel.Items.Count > 0;
      _dockService.IsPinned = hasItems;

      if (hadItems && !hasItems)
        _dockService.Hide();
      else if (!hadItems && hasItems)
        _dockService.Show();
    }

    private void OnGlobalDragStarted(object? sender, (int X, int Y) p)
    {
      // BehaviorMode に応じてドラッグ開始時の挙動を分岐。
      // - SnapOnDragStart：即 Show（既定）
      // - SnapOnProximity：隠したまま、CursorMovedDuringDrag 経由で近接判定
      // - FollowCursor：カーソル位置（の真上 or 真下）にシェルフを「ポン」と置いて表示
      if (_settings.Behavior == BehaviorMode.SnapOnProximity)
      {
        _proximityShown = false;
        _proximityHideTimer?.Stop();
        return;
      }

      if (_settings.Behavior == BehaviorMode.FollowCursor)
      {
        _dockService?.ShowAt(p.X, p.Y);
        return;
      }

      _dockService?.Show();
    }

    private void OnGlobalDragEnded(object? sender, EventArgs e)
    {
      // ドラッグ終了時：近接モードの状態をリセットしてから自動 Hide（ピン留めは尊重）。
      _proximityHideTimer?.Stop();
      _proximityShown = false;
      _dockService?.Hide();
    }

    /// <summary>
    /// ドラッグ中のカーソル座標通知。BehaviorMode が SnapOnProximity のときだけ反応する。
    /// 近接ゾーン内に入ったら Show（冪等）、抜けたら ProximityHideDelayMs 後に Hide。
    /// 境界往復によるちらつきを防ぐためにデバウンスタイマーを使う。
    /// </summary>
    private void OnGlobalCursorMovedDuringDrag(object? sender, (int X, int Y) p)
    {
      if (_settings.Behavior != BehaviorMode.SnapOnProximity)
        return;
      if (_dockService is null)
        return;

      var inside = _dockService.IsPointInsideProximityZone(p.X, p.Y);
      if (inside)
      {
        // ゾーン内：Hide 予約をキャンセルし、未表示なら Show
        _proximityHideTimer?.Stop();
        if (!_proximityShown)
        {
          _proximityShown = true;
          _dockService.Show();
        }
        return;
      }

      // ゾーン外：表示中ならデバウンス Hide を予約
      if (!_proximityShown)
        return;

      EnsureProximityHideTimer();
      _proximityHideTimer!.Stop();
      _proximityHideTimer.Start();
    }

    private void EnsureProximityHideTimer()
    {
      if (_proximityHideTimer is not null)
        return;

      _proximityHideTimer = new DispatcherTimer
      {
        Interval = TimeSpan.FromMilliseconds(ProximityHideDelayMs),
      };
      _proximityHideTimer.Tick += (_, _) =>
      {
        _proximityHideTimer!.Stop();
        if (!_proximityShown)
          return;
        _proximityShown = false;
        // 近接モード中の自動 Hide はピン留めを尊重（force なし）
        _dockService?.Hide();
      };
    }

    private void OnMainWindowClosing(object? sender, WindowClosingEventArgs e)
    {
      // OS シャットダウン／ログオフ／アプリ全体のシャットダウン要求は絶対に妨げない。
      // ここで e.Cancel = true にすると Windows から「このアプリがシャットダウンを
      // 妨げています」と判定され、HungAppTimeout 経過後に強制終了ダイアログが出る。
      // トレイ常駐の「× で閉じない」挙動は通常のユーザー操作 (WindowClose) のときだけ
      // 適用すれば十分。
      if (e.CloseReason is WindowCloseReason.OSShutdown
                        or WindowCloseReason.ApplicationShutdown)
      {
        return;
      }

      // 「×」ボタン／Alt+F4 はユーザーの明示操作 → ピン留め中でも強制的に隠す
      if (!_isExiting && _dockService is not null)
      {
        e.Cancel = true;
        _dockService.Hide(force: true);
      }
    }

    private void OnTrayIconClicked(object? sender, EventArgs e)
    {
      // トレイアイコン左クリックは「表示」専用。隠したいときは右クリックメニューの
      // 「Hyoi を非表示にする」または シェルフ右上の ✕ を使う。
      // トグル方式は「× で消したのに次のクリックで再度消える」など意図と逆に動く場面があるため
      // やめた経緯がある。
      _dockService?.Show();
    }

    /// <summary>
    /// 二重起動された後発インスタンスからシグナルを受け取ったときの処理。
    /// SingleInstanceSignalService の内部で Dispatcher.UIThread.Post 済みのため
    /// ここは UI スレッド上で呼ばれる前提。IsPinned に関わらず表示する
    /// （ユーザーが exe を再起動した動機は「見たい」のため）。
    ///
    /// 単に _dockService.Show() を呼ぶだけだと、以下のケースで画面に出てこない：
    /// - Window.WindowState が Minimized に落ちている（タスクバーから最小化された等）
    /// - 何らかの経路で Window.IsVisible=false になっている
    /// ShelfDockService.Show() は Position 移動 + アニメだけを行うため、
    /// Window 自体が hidden/minimized だと Position を visible 位置にしても画面に映らない。
    /// そこで先に Window を「通常状態・可視・前面」に戻してから dock の Show を行う。
    /// 各操作は idempotent なので副作用は無い。
    /// </summary>
    private void OnSecondInstanceActivateRequested()
    {
      if (_mainWindow is not null)
      {
        if (_mainWindow.WindowState == WindowState.Minimized)
          _mainWindow.WindowState = WindowState.Normal;
        _mainWindow.Show();
        _mainWindow.Activate();
      }

      _dockService?.Show();
    }

    // ---- トレイ右クリックメニューの各項目 ----
    // MainWindow 上のメニューフライアウトと同じ内容。動作も完全に揃える。

    private void OnTrayHideClicked(object? sender, EventArgs e)
    {
      // ピン留め中でも強制で隠す（明示操作なので force=true）
      _dockService?.Hide(force: true);
    }

    private async void OnTrayAboutClicked(object? sender, EventArgs e)
    {
      await ShowDialogCenteredAsync(new Views.AboutWindow());
    }

    private async void OnTrayPreferencesClicked(object? sender, EventArgs e)
    {
      await ShowDialogCenteredAsync(new Views.SettingsWindow());
    }

    private async void OnTrayClearShelfClicked(object? sender, EventArgs e)
    {
      await ClearShelfWithConfirmAsync();
    }

    private void OnTrayExitClicked(object? sender, EventArgs e)
    {
      RequestExit();
    }

    /// <summary>
    /// シェルフを空にする。確認ダイアログでユーザーの同意を取り、
    /// IsManagedTemp=true の項目はディスク上の実体ファイルも削除する。
    /// シェルフメニュー／トレイメニューの「シェルフを空にする」両方から呼ばれる。
    /// </summary>
    public async System.Threading.Tasks.Task ClearShelfWithConfirmAsync()
    {
      if (_mainViewModel is null || _mainWindow is null)
        return;

      // 既に空ならダイアログを出さずに無視（誤操作の救済）
      if (_mainViewModel.Items.Count == 0)
        return;

      var dialog = new ConfirmWindow(
        title: AppResources.MenuClearShelf,
        message: AppResources.ConfirmClearShelfMessage,
        note: AppResources.ConfirmClearShelfNote,
        confirmLabel: AppResources.ButtonEmpty);

      var ok = await dialog.ShowDialog<bool>(_mainWindow);
      if (!ok)
        return;

      // 実体ファイルの削除（テンポラリ扱いのものだけ）。
      // 削除に失敗しても他の項目の処理は続行する（部分的に消えるよりは全消去を優先）。
      foreach (var item in _mainViewModel.Items)
      {
        if (!item.IsManagedTemp)
          continue;
        foreach (var path in item.Paths)
        {
          try
          {
            if (File.Exists(path))
              File.Delete(path);
          }
          catch
          {
            // ignore — ロック中・権限不足などは諦める
          }
        }
      }

      // シェルフ上の項目をクリア。CollectionChanged → 永続化／ピン留め解除 → Hide が連鎖する。
      _mainViewModel.Items.Clear();
    }

    /// <summary>
    /// アプリ終了を要求する。トレイ「終了」とシェルフメニュー「終了」の両方から呼ばれる。
    /// _isExiting を立ててから Shutdown することで、OnMainWindowClosing が
    /// Cancel + Hide(force) ではなく純粋に閉じる動作に切り替わる。
    /// </summary>
    public void RequestExit()
    {
      _isExiting = true;
      if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        desktop.Shutdown();
    }

    /// <summary>
    /// BehaviorMode の切替を即時反映する。SettingsWindow の ComboBox 変更時に呼ばれる。
    /// - FollowCursor へ：SuspendSnap=true。表示中ならそのまま（次回 OLE ドラッグで ShowAt が動かす）
    /// - FollowCursor から戻る（snap 系へ）：SuspendSnap=false。保存された DockEdge / EdgeOffset へ復帰し、
    ///   ピン留め状態に応じて visible / hidden 位置へスナップさせる。
    /// </summary>
    public void ApplyBehavior(BehaviorMode mode)
    {
      if (_dockService is null)
        return;

      _dockService.SuspendSnap = (mode == BehaviorMode.FollowCursor);

      if (mode == BehaviorMode.FollowCursor)
      {
        // floating への切替は、現在の表示状態を維持。次回ドラッグ開始時に ShowAt で位置確定する。
        return;
      }

      // snap 系へ復帰：保存された辺・オフセットを再適用してドック位置へ戻す。
      _dockService.SetDockPosition(_settings.DockEdge, _settings.EdgeOffset);
      if (_dockService.IsPinned)
        _dockService.SnapToVisible();
      else
        _dockService.SnapToHidden();
    }

    /// <summary>
    /// 外観テーマを即時反映する。Avalonia の RequestedThemeVariant を切り替えると、
    /// {DynamicResource ...} で参照しているブラシが ThemeDictionaries の Light/Dark 側に
    /// 一斉に切り替わるため、再起動なしで全ウィンドウへ波及する。
    /// 起動時 (OnFrameworkInitializationCompleted) と SettingsWindow の ComboBox 変更時に呼ばれる。
    /// </summary>
    public void ApplyTheme(ThemeMode mode)
    {
      RequestedThemeVariant = mode switch
      {
        ThemeMode.Light => ThemeVariant.Light,
        ThemeMode.Dark => ThemeVariant.Dark,
        _ => ThemeVariant.Default,
      };
    }

    /// <summary>
    /// トレイ／タスクバー XOR を即時反映する。
    /// true:  TrayIcon.IsVisible=true / Window.ShowInTaskbar=false（既定）
    /// false: TrayIcon.IsVisible=false / Window.ShowInTaskbar=true
    /// 「両方表示」「両方非表示」は仕様上禁止。設定 UI 側でも単一 CheckBox に集約済み。
    ///
    /// なお ShowInTaskbar の書換は Win32 EXSTYLE 切替を伴い、過去にトレイトグル経路で
    /// 横レイアウト化け・上方向ドリフト・稀な上端スナップを起こした実績がある。
    /// 保護は ShelfDockService.OnWindowPositionChanged の WindowState != Normal ガードで
    /// 効いているため、ここでは追加の抑止フラグは設けない（必要になったら再検討）。
    /// </summary>
    public void ApplyTrayMode(bool showTrayIcon)
    {
      // TrayIcon は App.axaml に宣言され、Application 添付プロパティから取得する。
      // 0 番目を Hyoi のトレイアイコンとして扱う（複数定義はしていない）。
      var icons = TrayIcon.GetIcons(this);
      if (icons is not null && icons.Count > 0)
        icons[0].IsVisible = showTrayIcon;

      if (_mainWindow is not null)
        _mainWindow.ShowInTaskbar = !showTrayIcon;
    }

    /// <summary>
    /// トレイから About / Settings ダイアログを開くときの共通処理。
    /// MainWindow が存在すれば Owner にしてモーダル表示する（ShowDialog の要件）。
    /// 位置は各ウィンドウ側で WindowStartupLocation=CenterScreen に設定済みなので、
    /// MainWindow が画面外に隠れていてもダイアログは画面中央に出る。
    /// </summary>
    private async System.Threading.Tasks.Task ShowDialogCenteredAsync(Window dialog)
    {
      if (_mainWindow is null)
      {
        dialog.Show();
        return;
      }
      await dialog.ShowDialog(_mainWindow);
    }

    // ---- Language（再起動前提の言語切替） ----
    // メニュー（シェルフフライアウト／トレイ NativeMenu）から呼ばれる。
    // どちらの経路でも同じ確認ダイアログ → 自プロセス再起動の流れに集約する。

    /// <summary>
    /// トレイの Language サブメニュー 3 項目共通 Click ハンドラ。
    /// CommandParameter の文字列 ("Auto"/"Japanese"/"English") を LanguageMode に変換して委譲する。
    /// </summary>
    private async void OnTrayLanguageClicked(object? sender, EventArgs e)
    {
      if (sender is not NativeMenuItem item)
        return;
      if (item.CommandParameter is not string tag)
        return;
      if (!Enum.TryParse<LanguageMode>(tag, out var mode))
        return;
      await OnLanguageSelectedAsync(mode);
    }

    /// <summary>
    /// 言語選択時の共通フロー。設定保存 → メニュー印更新 → 再起動確認 → 再起動。
    /// 同じ言語が選ばれた場合は no-op（早期 return）。
    /// AppResources の文字列は静的初期化のため即時反映は不可で、再起動が前提。
    /// </summary>
    public async System.Threading.Tasks.Task OnLanguageSelectedAsync(LanguageMode mode)
    {
      if (_settings.Language == mode)
        return;

      _settings.Language = mode;
      _settingsService?.Save(_settings);

      // チェック印を新しい選択に揃える。シェルフ側は SubmenuOpened で随時更新するため、
      // ここではトレイのみ更新する。
      RefreshTrayLanguageChecks();

      if (_mainWindow is null)
        return;

      // 再起動確認ダイアログ。Title は両言語共通リテラル "Language" を流用（メニューと一貫）。
      var dialog = new ConfirmWindow(
        title: "Language",
        message: AppResources.ConfirmLanguageRestartMessage,
        note: AppResources.ConfirmLanguageRestartNote,
        confirmLabel: AppResources.ButtonRestart);

      var ok = await dialog.ShowDialog<bool>(_mainWindow);
      if (!ok)
        return;

      RestartApplication();
    }

    /// <summary>
    /// トレイ NativeMenu の Language サブメニューのチェック印を _settings.Language に揃える。
    /// 起動時 (XAML 既定は全 false) と言語切替直後の両方から呼ぶ。
    /// 親側は CommandParameter="LanguageRoot" で識別、子側は "Auto"/"Japanese"/"English"。
    /// </summary>
    private void RefreshTrayLanguageChecks()
    {
      var icons = TrayIcon.GetIcons(this);
      if (icons is null || icons.Count == 0)
        return;
      var menu = icons[0].Menu;
      if (menu is null)
        return;

      foreach (var top in menu.Items)
      {
        if (top is not NativeMenuItem nmi || nmi.Menu is null)
          continue;
        if (nmi.CommandParameter is not string rootTag || rootTag != "LanguageRoot")
          continue;

        foreach (var sub in nmi.Menu.Items)
        {
          if (sub is not NativeMenuItem subItem)
            continue;
          if (subItem.CommandParameter is not string tag)
            continue;
          if (Enum.TryParse<LanguageMode>(tag, out var subMode))
            subItem.IsChecked = (subMode == _settings.Language);
        }
      }
    }

    /// <summary>
    /// 自プロセスを起動し直してから現プロセスを終了する。
    /// 言語切替の反映には AppResources の再ロードが必要で、それにはプロセスごと再起動するのが最も確実。
    /// 起動失敗（権限・I/O）は握りつぶし、いずれにせよ Shutdown は走らせる
    /// （ユーザーが手動で再起動できるため）。
    /// </summary>
    private void RestartApplication()
    {
      var exePath = Environment.ProcessPath;
      if (!string.IsNullOrEmpty(exePath))
      {
        try
        {
          System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
          {
            FileName = exePath,
            UseShellExecute = true,
          });
        }
        catch
        {
          // 起動失敗は無視（手動再起動で復旧可能）
        }
      }

      RequestExit();
    }
  }
}