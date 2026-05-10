using System;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;
using Hyoi.Models;

namespace Hyoi.Services
{
  /// <summary>
  /// 画面の左／右／上／下端へのドック表示とスライドアニメーション実装。
  /// Top / Bottom にスナップしたときは横長レイアウト（320×120）に切り替え、
  /// Left / Right では縦長（110×270）に戻す。
  /// 既定で 3 アイテムが収まり、4 個目からスクロールバーが出るサイズ感（Yoink 準拠）。
  /// Bottom + タスクバー自動非表示時は、タスクバーの出入りに合わせてシェルフも追随する。
  /// </summary>
  [SupportedOSPlatform("windows")]
  public sealed class ShelfDockService : IShelfDockService
  {
    private const int AnimationDurationMs = 200;
    private const int FrameIntervalMs = 16;

    /// <summary>ユーザーが移動を止めてからスナップ判定が走るまでの待機 (ms)。</summary>
    private const int SnapDebounceMs = 300;

    /// <summary>タスクバー状態のポーリング間隔 (ms)。Bottom スナップ時のみ動作。</summary>
    private const int TaskbarPollIntervalMs = 500;

    /// <summary>
    /// 近接ゾーン（SnapOnProximity モード時に Show のトリガーになる領域）の拡張マージン (px)。
    /// シェルフ visible 矩形の上下左右をこの px ぶん拡張した範囲が近接ゾーンになる。
    /// 値は実機調整向けの単純定数。狭いと反応が遅く感じ、広すぎると意図しないシーンで出てくる。
    /// </summary>
    private const int ProximityMarginPx = 80;

    /// <summary>
    /// FollowCursor モード時、カーソルとシェルフの間に設ける余白 (px)。
    /// カーソルとシェルフが密着するとドラッグ中の視認性が下がるため、軽くオフセットを付ける。
    /// </summary>
    private const int CursorToShelfMarginPx = 24;

    /// <summary>
    /// 上端／下端から画面の何割の領域に入ったら Top/Bottom スナップとみなすか。
    /// 0.20 = 上下 20%。それ以外は左右で判定。
    /// </summary>
    private const double EdgeSnapZoneRatio = 0.20;

    /// <summary>縦長（Left/Right 用）のウィンドウサイズ。
    /// 高さ 270 ≒ ヘッダー14 + DropZone padding(上下 12) + アイテム 3 個分(約 80×3=240)。
    /// 4 個目からスクロールバーが出る Yoink デフォルト相当のサイズ感。</summary>
    private static readonly (int W, int H) VerticalSize = (110, 290);

    /// <summary>横長（Top/Bottom 用）のウィンドウサイズ。
    /// 高さ 120 = ヘッダー14 + DropZone padding(上下 12) + アイテム margin(上下 4) + padding(上下 8) + 画像 48 + ラベル ~34。
    /// 2 行ラベル（MaxLines=2, FontSize=10）が見切れず収まる最小ライン。
    /// 幅 320 = DropZone padding(左 6) + アイテム 3 個分(104×3=312)。4 個目からスクロールバーが出る。</summary>
    private static readonly (int W, int H) HorizontalSize = (320, 120);

    private readonly Window _window;
    private readonly ITaskbarStateService? _taskbarService;
    private readonly DispatcherTimer _animTimer;
    private readonly DispatcherTimer _snapDebounceTimer;
    private readonly DispatcherTimer _taskbarPollTimer;

    private DateTime _animationStartTime;
    private double _animStartX;
    private double _animStartY;
    private double _animTargetX;
    private double _animTargetY;
    private DockState _state = DockState.Hidden;

    private DockEdge _currentEdge = DockEdge.Left;
    private int _currentOffset = -1; // -1 = 未指定（中央配置）

    /// <summary>
    /// プログラムが Position / Size を書き換える瞬間に立てるフラグ。
    /// PositionChanged ハンドラがユーザー操作と誤認するのを防ぐ。
    /// </summary>
    private bool _isInternalMove;

    /// <summary>タスクバー追随ループ用：前回ポーリング時に「出ていた」か。null は未確定。</summary>
    private bool? _lastTaskbarShown;

    /// <summary>
    /// 直近に <see cref="ApplyOrientationFor"/> で適用した向き（true=横）。null は未適用。
    /// _window.Width/Height との突合せで早期 return すると、稀に「サイズはたまたま一致しているが
    /// VM の IsHorizontal は前の値のまま」という不整合が起きる（シェルフ縦・アイコン横の見た目）。
    /// 明示的にトラックして OrientationChanged の発火漏れをなくすための状態。
    /// </summary>
    private bool? _appliedHorizontal;

    public bool IsPinned { get; set; }
    public bool SuspendSnap { get; set; }
    public DockEdge CurrentEdge => _currentEdge;
    public int CurrentOffset => _currentOffset;

    public event EventHandler<DockPositionChangedEventArgs>? DockPositionChanged;
    public event EventHandler<bool>? OrientationChanged;

    private enum DockState
    {
      Hidden,
      SlidingIn,
      Visible,
      SlidingOut,
    }

    public ShelfDockService(Window window, ITaskbarStateService? taskbarService = null)
    {
      _window = window;
      _taskbarService = taskbarService;

      _animTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(FrameIntervalMs) };
      _animTimer.Tick += OnAnimTick;

      _snapDebounceTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(SnapDebounceMs) };
      _snapDebounceTimer.Tick += OnSnapDebounceTick;

      _taskbarPollTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(TaskbarPollIntervalMs) };
      _taskbarPollTimer.Tick += OnTaskbarPollTick;

      // PositionChanged の購読はコンストラクタでは行わない。
      // 起動時に Avalonia が MainWindow を自動 Show するとき、OS が Position を確定する過程で
      // 1〜数回 PositionChanged が発火する。これを「ユーザードラッグ」と誤認すると、
      // _snapDebounceTimer 経由で DetectAndSnapToNearestEdge() が走り、
      // 起動直後に最寄りの辺へアニメスナップしてしまう（＝空シェルフが visible 位置に出現する）。
      // App 側が初期位置を確定（SnapToHidden / SnapToVisible）してから StartTrackingUserMoves() を
      // 呼ぶ流れに変更した。
    }

    public void StartTrackingUserMoves()
    {
      _window.PositionChanged += OnWindowPositionChanged;
    }

    public void SetDockPosition(DockEdge edge, int offset)
    {
      _currentEdge = edge;
      _currentOffset = offset;

      // 復元時に向きをそろえておく（後続の SnapTo* がこのサイズで位置計算する）
      ApplyOrientationFor(edge);
      UpdateTaskbarPolling();
    }

    // ---- 向き／サイズ ----

    private static bool IsHorizontalEdge(DockEdge edge)
      => edge == DockEdge.Top || edge == DockEdge.Bottom;

    /// <summary>
    /// 辺に応じた目標サイズを返す。`_window.Width/Height` は Avalonia の
    /// レイアウトパスを介してから視覚反映されるため、計算系は常にこちらの定数を使う。
    /// </summary>
    private static (int W, int H) GetTargetSize(DockEdge edge)
      => IsHorizontalEdge(edge) ? HorizontalSize : VerticalSize;

    /// <summary>
    /// 辺に応じてウィンドウの幅／高さを切り替え、必要なら OrientationChanged を発火する。
    /// 早期 return は _appliedHorizontal による明示トラッキングで判定する
    /// （_window.Width/Height ベースだと、Avalonia 内部の値読み出しタイミング次第で
    /// 「サイズは合っているが VM は古い」という不整合を起こすことがある）。
    /// </summary>
    private void ApplyOrientationFor(DockEdge edge)
    {
      var horizontal = IsHorizontalEdge(edge);
      var (targetW, targetH) = horizontal ? HorizontalSize : VerticalSize;
      var orientationChanged = _appliedHorizontal != horizontal;

      // アニメ中の Width/Height 書き換えは位置補間と競合するため、安全側で停止
      if (orientationChanged && _animTimer.IsEnabled)
        _animTimer.Stop();

      // 寸法は常に target に合わせる（万一外部要因でズレていても自己修復するため）。
      // OrientationChanged の発火だけを「向きが本当に変わったとき」に絞る。
      if ((int)_window.Width != targetW || (int)_window.Height != targetH)
      {
        _isInternalMove = true;
        try
        {
          _window.Width = targetW;
          _window.Height = targetH;
          // Avalonia ではプロパティ設定だけだと OS への反映が次のレイアウトパスまで遅延する。
          // ここで強制的にレイアウトを走らせて、続く位置計算・アニメと食い違わないようにする。
          _window.UpdateLayout();
        }
        finally
        {
          _isInternalMove = false;
        }
      }

      if (!orientationChanged)
        return;

      _appliedHorizontal = horizontal;
      OrientationChanged?.Invoke(this, horizontal);
    }

    // ---- 位置計算 ----

    /// <summary>
    /// 現在の辺と offset から、表示位置と隠し位置の座標を計算する。
    /// </summary>
    private (PixelPoint visible, PixelPoint hidden) ComputePositions()
    {
      var screen = _window.Screens.ScreenFromWindow(_window) ?? _window.Screens.Primary;
      if (screen is null)
        return (new PixelPoint(0, 0), new PixelPoint(-(int)_window.Width, 0));

      var workArea = screen.WorkingArea;
      var bounds = screen.Bounds;
      // ウィンドウの実サイズはレイアウトパス遅延で古い値が返ることがあるので、
      // _currentEdge から決まる目標サイズを基準にして位置を計算する。
      var (w, h) = GetTargetSize(_currentEdge);
      var off = ResolveEffectiveOffset(_currentOffset, _currentEdge, workArea, w, h);

      switch (_currentEdge)
      {
        case DockEdge.Left:
          return (
            new PixelPoint(workArea.X, off),
            new PixelPoint(workArea.X - w, off));

        case DockEdge.Right:
          return (
            new PixelPoint(workArea.X + workArea.Width - w, off),
            new PixelPoint(workArea.X + workArea.Width, off));

        case DockEdge.Top:
          return (
            new PixelPoint(off, workArea.Y),
            new PixelPoint(off, workArea.Y - h));

        case DockEdge.Bottom:
          return (
            new PixelPoint(off, ResolveBottomVisibleY(workArea, bounds, h)),
            new PixelPoint(off, bounds.Y + bounds.Height));

        default:
          return (new PixelPoint(workArea.X, off), new PixelPoint(workArea.X - w, off));
      }
    }

    /// <summary>
    /// Bottom スナップ時の visible Y を、タスクバー状態を考慮して決める。
    /// 通常モードなら WorkArea ベース（タスクバーの上）。
    /// 自動非表示モードでタスクバーが出ていれば、その上端 - シェルフ高。
    /// 自動非表示モードでタスクバーが隠れていれば、画面外（hidden と同じ位置）に追いやって
    /// シェルフも一緒に隠す。
    /// </summary>
    private int ResolveBottomVisibleY(PixelRect workArea, PixelRect bounds, int h)
    {
      if (_taskbarService is null)
        return workArea.Y + workArea.Height - h;

      var ts = _taskbarService.GetState();
      if (!ts.IsAutoHide || ts.Edge != DockEdge.Bottom)
        return workArea.Y + workArea.Height - h;

      if (ts.IsHidden)
        return bounds.Y + bounds.Height; // 画面外（hidden と同位置）

      return ts.Rect.Y - h;
    }

    /// <summary>
    /// offset が範囲外または未指定 (-1) なら、辺の中央に補正して返す。
    /// </summary>
    private static int ResolveEffectiveOffset(int offset, DockEdge edge, PixelRect workArea, int winW, int winH)
    {
      switch (edge)
      {
        case DockEdge.Left:
        case DockEdge.Right:
          if (offset < 0)
            return workArea.Y + (workArea.Height - winH) / 2;
          return Math.Clamp(offset, workArea.Y, workArea.Y + workArea.Height - winH);

        case DockEdge.Top:
        case DockEdge.Bottom:
          if (offset < 0)
            return workArea.X + (workArea.Width - winW) / 2;
          return Math.Clamp(offset, workArea.X, workArea.X + workArea.Width - winW);

        default:
          return 0;
      }
    }

    // ---- 表示／非表示 ----

    public void SnapToHidden()
    {
      if (IsPinned)
        return;

      _animTimer.Stop();
      var (_, hidden) = ComputePositions();
      SetWindowPositionInternal(hidden);
      _state = DockState.Hidden;
    }

    public void SnapToVisible()
    {
      _animTimer.Stop();
      var (visible, _) = ComputePositions();
      SetWindowPositionInternal(visible);
      _state = DockState.Visible;
    }

    public void Show()
    {
      if (_state == DockState.Visible || _state == DockState.SlidingIn)
        return;

      var (visible, _) = ComputePositions();
      StartAnimation(visible, DockState.SlidingIn);
    }

    public void ShowAt(int screenX, int screenY)
    {
      // floating モード：アニメ無しで「ポン」と置く。スナップ系の状態は触らない
      // （SuspendSnap で保護されている前提）。
      _animTimer.Stop();

      var (w, h) = GetTargetSize(_currentEdge);
      var screen = _window.Screens.ScreenFromPoint(new PixelPoint(screenX, screenY))
                   ?? _window.Screens.Primary;
      if (screen is null)
      {
        _state = DockState.Visible;
        return;
      }

      var workArea = screen.WorkingArea;

      // X 中心：カーソルの真下／真上に来るよう左右中心を合わせる
      var x = screenX - w / 2;

      // Y：カーソル位置が画面上半分なら下、下半分なら上にシェルフを置く。
      // 画面端付近でシェルフがはみ出さないようにするための動的切り替え。
      var halfY = workArea.Y + workArea.Height / 2;
      var y = (screenY < halfY)
        ? screenY + CursorToShelfMarginPx
        : screenY - CursorToShelfMarginPx - h;

      // 作業領域内にクランプ（タスクバーや画面外への食い込みを最小化）
      x = Math.Clamp(x, workArea.X, Math.Max(workArea.X, workArea.X + workArea.Width - w));
      y = Math.Clamp(y, workArea.Y, Math.Max(workArea.Y, workArea.Y + workArea.Height - h));

      SetWindowPositionInternal(new PixelPoint(x, y));
      _state = DockState.Visible;
    }

    public void Hide(bool force = false)
    {
      if (IsPinned && !force)
        return;
      if (_state == DockState.Hidden || _state == DockState.SlidingOut)
        return;

      var (_, hidden) = ComputePositions();
      StartAnimation(hidden, DockState.SlidingOut);
    }

    public void Toggle()
    {
      if (_state == DockState.Visible || _state == DockState.SlidingIn)
        Hide(force: true);
      else
        Show();
    }

    public bool IsPointInsideProximityZone(int screenX, int screenY)
    {
      // 隠れている／表示中に関わらず、辺と offset から決まる「visible 時の矩形」を基準にする。
      // ComputePositions は visible/hidden ともに返すが、ここでは visible 矩形の方を使う。
      var screen = _window.Screens.ScreenFromWindow(_window) ?? _window.Screens.Primary;
      if (screen is null)
        return false;

      var workArea = screen.WorkingArea;
      var (w, h) = GetTargetSize(_currentEdge);
      var off = ResolveEffectiveOffset(_currentOffset, _currentEdge, workArea, w, h);

      PixelRect visibleRect = _currentEdge switch
      {
        DockEdge.Left => new PixelRect(workArea.X, off, w, h),
        DockEdge.Right => new PixelRect(workArea.X + workArea.Width - w, off, w, h),
        DockEdge.Top => new PixelRect(off, workArea.Y, w, h),
        DockEdge.Bottom => new PixelRect(off, workArea.Y + workArea.Height - h, w, h),
        _ => new PixelRect(workArea.X, off, w, h),
      };

      // ProximityMarginPx 分膨張させた近接ゾーン
      var expanded = new PixelRect(
        visibleRect.X - ProximityMarginPx,
        visibleRect.Y - ProximityMarginPx,
        visibleRect.Width + ProximityMarginPx * 2,
        visibleRect.Height + ProximityMarginPx * 2);

      return expanded.Contains(new PixelPoint(screenX, screenY));
    }

    // ---- アニメーション ----

    private void StartAnimation(PixelPoint target, DockState newState)
    {
      _animationStartTime = DateTime.UtcNow;
      _animStartX = _window.Position.X;
      _animStartY = _window.Position.Y;
      _animTargetX = target.X;
      _animTargetY = target.Y;
      _state = newState;
      _animTimer.Start();
    }

    private void OnAnimTick(object? sender, EventArgs e)
    {
      var elapsed = (DateTime.UtcNow - _animationStartTime).TotalMilliseconds;
      var progress = Math.Clamp(elapsed / AnimationDurationMs, 0.0, 1.0);
      var eased = 1.0 - Math.Pow(1.0 - progress, 3.0);

      var x = (int)(_animStartX + (_animTargetX - _animStartX) * eased);
      var y = (int)(_animStartY + (_animTargetY - _animStartY) * eased);
      SetWindowPositionInternal(new PixelPoint(x, y));

      if (progress >= 1.0)
      {
        _animTimer.Stop();
        _state = (_state == DockState.SlidingIn) ? DockState.Visible : DockState.Hidden;
      }
    }

    /// <summary>
    /// プログラム的に位置を変更する。PositionChanged ハンドラで「ユーザー操作」と
    /// 誤検出されないようにフラグを立てる。
    /// </summary>
    private void SetWindowPositionInternal(PixelPoint p)
    {
      _isInternalMove = true;
      try
      {
        _window.Position = p;
      }
      finally
      {
        _isInternalMove = false;
      }
    }

    // ---- ユーザードラッグ検出とスナップ ----

    private void OnWindowPositionChanged(object? sender, PixelPointEventArgs e)
    {
      // 内部移動（SetWindowPositionInternal / ApplyOrientationFor 由来）は無視
      if (_isInternalMove)
        return;
      // アニメーション中のフレーム更新も無視
      if (_animTimer.IsEnabled)
        return;
      // FollowCursor (floating) モード中はスナップしないので、デバウンスも回す必要がない
      if (SuspendSnap)
        return;
      // 最小化／最大化中の位置変化は無視。
      // 万一 ShowInTaskbar 等の経路で WindowState が Normal 以外に遷移すると
      // Win32 が Position を (-32000, -32000) に飛ばすため、ここで Detect すると
      // centerY が極端な負値になり、無条件で Top と判定されてしまう
      // （結果：一瞬横向きへ化け、稀に Top スナップとして残る）。
      if (_window.WindowState != WindowState.Normal)
        return;

      // ユーザーがドラッグして位置を変えている → デバウンス開始
      _snapDebounceTimer.Stop();
      _snapDebounceTimer.Start();
    }

    private void OnSnapDebounceTick(object? sender, EventArgs e)
    {
      _snapDebounceTimer.Stop();
      // 自分のアニメ・サイズ変更が走っている最中なら、それは「ユーザードラッグ」ではないので無視
      if (_animTimer.IsEnabled)
        return;

      // ユーザーが OS ドラッグ（BeginMoveDrag）の途中で手を止めると、PositionChanged が
      // 止まって debounce が満了する。その瞬間に Detect を走らせると、
      // サイズ書き換え・スナップアニメと OS ドラッグループが競合し、
      // 最終的に「向きとアイコン配列が食い違う」「位置がジャンプする」等の不具合になる。
      // 左ボタンが解放されるまで判定を後ろへずらして、ドラッグ確定後に走らせる。
      if (IsLeftMouseDown())
      {
        _snapDebounceTimer.Start();
        return;
      }

      DetectAndSnapToNearestEdge();
    }

    /// <summary>左マウスボタンが現在押下中か（OS ドラッグ判定用）。</summary>
    private static bool IsLeftMouseDown()
    {
      // GetAsyncKeyState の最上位ビットが立っていれば「現在押されている」。
      // 0x8000 のチェックでよい。short の範囲で扱うために unchecked 比較にする。
      return (GetAsyncKeyState(VK_LBUTTON) & 0x8000) != 0;
    }

    private const int VK_LBUTTON = 0x01;

    [DllImport("user32.dll")]
    private static extern short GetAsyncKeyState(int vKey);

    /// <summary>
    /// 現在のウィンドウ中心位置から最寄りの辺を判定し、その辺へアニメーションでスナップする。
    /// 辺確定後にウィンドウ向きを切り替えてから ComputePositions を呼ぶ。
    /// 完了後に DockPositionChanged を発火して永続化を促す。
    /// </summary>
    private void DetectAndSnapToNearestEdge()
    {
      var screen = _window.Screens.ScreenFromWindow(_window) ?? _window.Screens.Primary;
      if (screen is null)
        return;

      var workArea = screen.WorkingArea;
      // 切り替え前の実寸（= 現在の _currentEdge の目標サイズ）でユーザーの中心点を得る
      var (w, h) = GetTargetSize(_currentEdge);
      var pos = _window.Position;
      var centerX = pos.X + w / 2;
      var centerY = pos.Y + h / 2;

      // === 辺判定 ===
      // 1) 上端 20% に center.Y が入っていれば Top
      // 2) 下端 20% に center.Y が入っていれば Bottom
      // 3) それ以外は画面中央線で左右
      var topZoneEnd = workArea.Y + (int)(workArea.Height * EdgeSnapZoneRatio);
      var bottomZoneStart = workArea.Y + workArea.Height - (int)(workArea.Height * EdgeSnapZoneRatio);
      var horizontalMid = workArea.X + workArea.Width / 2;

      DockEdge newEdge;
      if (centerY <= topZoneEnd)
        newEdge = DockEdge.Top;
      else if (centerY >= bottomZoneStart)
        newEdge = DockEdge.Bottom;
      else if (centerX >= horizontalMid)
        newEdge = DockEdge.Right;
      else
        newEdge = DockEdge.Left;

      // 向き切り替えはサイズ計算より先（ApplyOrientationFor 内で _window.Width/Height が変わる）
      _currentEdge = newEdge;
      ApplyOrientationFor(newEdge);

      // 切り替え後の目標サイズで、ユーザーの中心点を保つように offset を決める。
      // _window.Width/Height ではなく定数を使うことでレイアウト反映遅延を回避。
      var (newW, newH) = GetTargetSize(newEdge);
      int newOffset = newEdge switch
      {
        DockEdge.Left or DockEdge.Right => centerY - newH / 2,
        DockEdge.Top or DockEdge.Bottom => centerX - newW / 2,
        _ => -1,
      };
      _currentOffset = newOffset;

      // 該当辺へアニメーションでスナップ
      var (visible, _) = ComputePositions();
      StartAnimation(visible, DockState.SlidingIn);

      // 自分のサイズ書き換えで再起動した可能性のあるデバウンスを破棄
      // （レイアウトパス起因の PositionChanged が _isInternalMove 外で飛ぶことがある）
      _snapDebounceTimer.Stop();

      // タスクバー追随ポーリングは Bottom 中だけ動かす
      UpdateTaskbarPolling();

      // 永続化を促すイベント発火
      DockPositionChanged?.Invoke(this, new DockPositionChangedEventArgs(newEdge, _currentOffset));
    }

    // ---- タスクバー追随（Bottom + 自動非表示） ----

    /// <summary>
    /// 現在の辺・タスクバーサービス有無に応じてポーリングタイマーの起動／停止を判断する。
    /// Bottom 以外では即停止、_lastTaskbarShown もリセット。
    /// </summary>
    private void UpdateTaskbarPolling()
    {
      if (_currentEdge == DockEdge.Bottom && _taskbarService is not null)
      {
        if (!_taskbarPollTimer.IsEnabled)
          _taskbarPollTimer.Start();
      }
      else
      {
        if (_taskbarPollTimer.IsEnabled)
          _taskbarPollTimer.Stop();
        _lastTaskbarShown = null;
      }
    }

    private void OnTaskbarPollTick(object? sender, EventArgs e)
    {
      if (_currentEdge != DockEdge.Bottom || _taskbarService is null)
      {
        _taskbarPollTimer.Stop();
        return;
      }

      var ts = _taskbarService.GetState();

      // 自動非表示でない、または下端でない場合は追随しない（visible 位置は ComputePositions 側で
      // workArea ベースに自然と切り替わる）
      if (!ts.IsAutoHide || ts.Edge != DockEdge.Bottom)
      {
        _lastTaskbarShown = null;
        return;
      }

      var shown = !ts.IsHidden;
      if (_lastTaskbarShown == shown)
        return;
      _lastTaskbarShown = shown;

      // 状態変化：visible / hidden 両方を再計算してアニメーションで追随する。
      // ピン留め中でもこのパスは動くため、Hide(force) ではなく内部の StartAnimation を直接叩く。
      if (_animTimer.IsEnabled)
        _animTimer.Stop();

      var (visible, hidden) = ComputePositions();
      if (shown)
      {
        StartAnimation(visible, DockState.SlidingIn);
      }
      else
      {
        StartAnimation(hidden, DockState.SlidingOut);
      }
    }
  }
}
