using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Runtime.Versioning;
using System.Threading;
using Avalonia.Threading;

namespace Hyoi.Services
{
  /// <summary>
  /// Win32 ベースの精密ドラッグ検知サービス。
  ///
  /// 仕組み：
  /// 1. WH_MOUSE_LL フックで「左ボタン押下＋10px 以上移動」を検知 → ドラッグ候補
  /// 2. 透明な判定窓を画面全体に表示（フォーカス・入力は奪わない）
  /// 3. 判定窓に IDropTarget を登録：本物の OLE ドラッグなら DragEnter で確定
  /// 4. 200ms 経過しても DragEnter が来なければ「ドラッグでない」とみなして撤収
  /// </summary>
  [SupportedOSPlatform("windows")]
  public sealed class Win32DragWatcherService : IDragWatcherService
  {
    // ---- マウスフック関連 ----
    private const int WH_MOUSE_LL = 14;
    private const int WM_LBUTTONDOWN = 0x0201;
    private const int WM_LBUTTONUP = 0x0202;
    private const int WM_MOUSEMOVE = 0x0200;

    private const int DragDistanceThreshold = 10; // ピクセル
    private const int DetectionWindowLifetimeMs = 200;

    private IntPtr _hookId = IntPtr.Zero;
    private LowLevelMouseProc? _hookProc;
    private bool _isLeftButtonDown;
    private bool _isCandidate;
    private bool _isDragging;
    private int _pressX;
    private int _pressY;
    private bool _disposed;

    // ---- 判定窓関連 ----
    private const string DetectionWindowClassName = "HyoiDragDetectionWindow";
    private IntPtr _detectionHwnd = IntPtr.Zero;
    private WndProcDelegate? _wndProc;
    private ushort _classAtom;
    private DropTargetImpl? _dropTarget;
    private bool _isOleInitialized;
    private bool _isDropTargetRegistered;

    // 判定窓撤収用タイマー
    private Timer? _retractTimer;

    public event EventHandler<(int X, int Y)>? DragStarted;
    public event EventHandler? DragEnded;
    public event EventHandler<(int X, int Y)>? CursorMovedDuringDrag;

    public void Start()
    {
      if (_hookId != IntPtr.Zero)
        return;

      // OLE 初期化（UI スレッドは STA なので問題なし）
      var hr = OleInitialize(IntPtr.Zero);
      _isOleInitialized = (hr == 0 /* S_OK */ || hr == 1 /* S_FALSE: 既に初期化済み */);

      RegisterDetectionWindowClass();
      CreateDetectionWindow();

      // IDropTarget を判定窓に登録
      if (_detectionHwnd != IntPtr.Zero)
      {
        _dropTarget = new DropTargetImpl(this);
        var hrReg = RegisterDragDrop(_detectionHwnd, _dropTarget);
        _isDropTargetRegistered = (hrReg == 0);
      }

      _hookProc = HookCallback;
      using var process = Process.GetCurrentProcess();
      using var module = process.MainModule!;
      _hookId = SetWindowsHookEx(
          WH_MOUSE_LL,
          _hookProc,
          GetModuleHandle(module.ModuleName!),
          0);
    }

    /// <summary>
    /// IDropTarget から呼ばれる：DragEnter で「本物のドラッグ確定」と判定。
    /// 確定時点のカーソル座標を一緒に流す（FollowCursor モードがシェルフをこの座標に置くため）。
    /// </summary>
    internal void OnDragEnterConfirmed()
    {
      // GetCursorPos は呼び出し元スレッド由来でも問題なく動くが、UI スレッドへ Post する流れに
      // 揃えるため、Post 内で取得する。判定窓由来の DragEnter から数 ms 以内に来るので
      // ドラッグ確定時の座標としては十分な精度。
      Dispatcher.UIThread.Post(() =>
      {
        if (_isCandidate && !_isDragging)
        {
          _isDragging = true;
          GetCursorPos(out var pt);
          DragStarted?.Invoke(this, (pt.x, pt.y));
        }
        // 判定窓は速やかに撤収（用済み）
        HideDetectionWindow();
      });
    }

    // ---- マウスフックコールバック ----

    private IntPtr HookCallback(int nCode, IntPtr wParam, IntPtr lParam)
    {
      if (nCode < 0)
        return CallNextHookEx(_hookId, nCode, wParam, lParam);

      var msg = wParam.ToInt32();

      switch (msg)
      {
        case WM_LBUTTONDOWN:
        {
          var hookStruct = Marshal.PtrToStructure<MSLLHOOKSTRUCT>(lParam);
          _isLeftButtonDown = true;
          _isCandidate = false;
          _isDragging = false;
          _pressX = hookStruct.pt.x;
          _pressY = hookStruct.pt.y;
          break;
        }
        case WM_LBUTTONUP:
        {
          if (_isDragging)
          {
            Dispatcher.UIThread.Post(() => DragEnded?.Invoke(this, EventArgs.Empty));
          }
          _isLeftButtonDown = false;
          _isCandidate = false;
          _isDragging = false;
          Dispatcher.UIThread.Post(HideDetectionWindow);
          break;
        }
        case WM_MOUSEMOVE:
        {
          if (_isLeftButtonDown && !_isCandidate)
          {
            var hookStruct = Marshal.PtrToStructure<MSLLHOOKSTRUCT>(lParam);
            var dx = hookStruct.pt.x - _pressX;
            var dy = hookStruct.pt.y - _pressY;
            if (Math.Abs(dx) >= DragDistanceThreshold || Math.Abs(dy) >= DragDistanceThreshold)
            {
              _isCandidate = true;
              Dispatcher.UIThread.Post(ShowDetectionWindow);
            }
          }
          else if (_isDragging)
          {
            // ドラッグ確定中はスクリーン座標を購読側へ流す（近接ゾーン判定用）。
            // フックは OS 由来のスレッドで呼ばれるため UI スレッドへ Post する。
            // 100Hz 程度のレートで飛ぶが、購読側の処理は矩形包含チェック程度なので十分軽い。
            var hookStruct = Marshal.PtrToStructure<MSLLHOOKSTRUCT>(lParam);
            var px = hookStruct.pt.x;
            var py = hookStruct.pt.y;
            Dispatcher.UIThread.Post(() => CursorMovedDuringDrag?.Invoke(this, (px, py)));
          }
          break;
        }
      }

      return CallNextHookEx(_hookId, nCode, wParam, lParam);
    }

    // ---- 判定窓の表示／撤収 ----

    private void ShowDetectionWindow()
    {
      if (_detectionHwnd == IntPtr.Zero)
        return;

      var screenWidth = GetSystemMetrics(SM_CXSCREEN);
      var screenHeight = GetSystemMetrics(SM_CYSCREEN);

      SetWindowPos(
          _detectionHwnd,
          HWND_TOPMOST,
          0, 0,
          screenWidth, screenHeight,
          SWP_NOACTIVATE | SWP_SHOWWINDOW);

      // 200ms 経過しても DragEnter が来なければ撤収（ドラッグじゃなかった）
      _retractTimer?.Dispose();
      _retractTimer = new Timer(_ =>
      {
        Dispatcher.UIThread.Post(HideDetectionWindow);
      }, null, DetectionWindowLifetimeMs, Timeout.Infinite);
    }

    private void HideDetectionWindow()
    {
      if (_detectionHwnd == IntPtr.Zero)
        return;

      SetWindowPos(
          _detectionHwnd,
          IntPtr.Zero,
          0, 0, 0, 0,
          SWP_NOACTIVATE | SWP_NOMOVE | SWP_NOSIZE | SWP_HIDEWINDOW);
    }

    // ---- 判定窓の生成 ----

    private void RegisterDetectionWindowClass()
    {
      _wndProc = DetectionWndProc;

      var wndClass = new WNDCLASSEX
      {
        cbSize = (uint)Marshal.SizeOf<WNDCLASSEX>(),
        style = 0,
        lpfnWndProc = Marshal.GetFunctionPointerForDelegate(_wndProc),
        cbClsExtra = 0,
        cbWndExtra = 0,
        hInstance = GetModuleHandle(null!),
        hIcon = IntPtr.Zero,
        hCursor = IntPtr.Zero,
        hbrBackground = IntPtr.Zero,
        lpszMenuName = null,
        lpszClassName = DetectionWindowClassName,
        hIconSm = IntPtr.Zero,
      };

      _classAtom = RegisterClassEx(ref wndClass);
    }

    private void CreateDetectionWindow()
    {
      const uint styleEx = WS_EX_LAYERED | WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW | WS_EX_TOPMOST;
      const uint style = WS_POPUP;

      _detectionHwnd = CreateWindowEx(
          styleEx,
          DetectionWindowClassName,
          "HyoiDragDetection",
          style,
          0, 0, 0, 0,
          IntPtr.Zero,
          IntPtr.Zero,
          GetModuleHandle(null!),
          IntPtr.Zero);

      // 完全透明（α=1 にすると DragEnter は来るが目視はほぼ不可）
      SetLayeredWindowAttributes(_detectionHwnd, 0, 1, LWA_ALPHA);
    }

    private IntPtr DetectionWndProc(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam)
    {
      return DefWindowProc(hWnd, msg, wParam, lParam);
    }

    public void Dispose()
    {
      if (_disposed)
        return;

      _retractTimer?.Dispose();

      if (_hookId != IntPtr.Zero)
      {
        UnhookWindowsHookEx(_hookId);
        _hookId = IntPtr.Zero;
      }

      if (_isDropTargetRegistered && _detectionHwnd != IntPtr.Zero)
      {
        RevokeDragDrop(_detectionHwnd);
        _isDropTargetRegistered = false;
      }

      if (_detectionHwnd != IntPtr.Zero)
      {
        DestroyWindow(_detectionHwnd);
        _detectionHwnd = IntPtr.Zero;
      }

      if (_classAtom != 0)
      {
        UnregisterClass(DetectionWindowClassName, GetModuleHandle(null!));
        _classAtom = 0;
      }

      if (_isOleInitialized)
      {
        OleUninitialize();
        _isOleInitialized = false;
      }

      _hookProc = null;
      _wndProc = null;
      _dropTarget = null;
      _disposed = true;
    }

    // ============ IDropTarget 実装 ============

    /// <summary>
    /// 判定窓に登録する IDropTarget の実装。
    /// DragEnter で IDataObject の中身を調べ、所望のフォーマットがあれば
    /// 親サービスに「ドラッグ確定」を通知する。
    /// 実際にはドロップを受け付けないので常に DROPEFFECT_NONE を返す。
    /// </summary>
    [ComVisible(true)]
    [Guid("00000122-0000-0000-C000-000000000046")] // IID_IDropTarget
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IDropTarget
    {
      [PreserveSig]
      int DragEnter(IDataObject pDataObj, uint grfKeyState, POINTL pt, ref uint pdwEffect);
      [PreserveSig]
      int DragOver(uint grfKeyState, POINTL pt, ref uint pdwEffect);
      [PreserveSig]
      int DragLeave();
      [PreserveSig]
      int Drop(IDataObject pDataObj, uint grfKeyState, POINTL pt, ref uint pdwEffect);
    }

    private sealed class DropTargetImpl : IDropTarget
    {
      private readonly Win32DragWatcherService _parent;

      // 受け入れたいフォーマットの CF_ 値
      private const ushort CF_BITMAP = 2;
      private const ushort CF_DIB = 8;
      private const ushort CF_UNICODETEXT = 13;
      private const ushort CF_HDROP = 15;

      // 動的登録フォーマット名
      private static readonly ushort CF_FILEDESCRIPTORW = RegisterClipboardFormat("FileGroupDescriptorW");
      private static readonly ushort CF_HTML_FORMAT = RegisterClipboardFormat("HTML Format");

      public DropTargetImpl(Win32DragWatcherService parent)
      {
        _parent = parent;
      }

      public int DragEnter(IDataObject pDataObj, uint grfKeyState, POINTL pt, ref uint pdwEffect)
      {
        if (IsAcceptableData(pDataObj))
        {
          // 本物のドラッグ確定！親サービスに通知
          _parent.OnDragEnterConfirmed();
        }
        // ただしドロップは受け付けない（実ドロップは本体ウィンドウが担当）
        pdwEffect = DROPEFFECT_NONE;
        return 0; // S_OK
      }

      public int DragOver(uint grfKeyState, POINTL pt, ref uint pdwEffect)
      {
        pdwEffect = DROPEFFECT_NONE;
        return 0;
      }

      public int DragLeave()
      {
        return 0;
      }

      public int Drop(IDataObject pDataObj, uint grfKeyState, POINTL pt, ref uint pdwEffect)
      {
        // 判定窓は DROPEFFECT_NONE を返しているので、ここは通常呼ばれない
        pdwEffect = DROPEFFECT_NONE;
        return 0;
      }

      /// <summary>
      /// IDataObject に Hyoi が受け入れたいフォーマットが含まれているかチェック。
      /// </summary>
      private static bool IsAcceptableData(IDataObject pDataObj)
      {
        if (pDataObj is null)
          return false;

        ushort[] acceptable =
        {
          CF_HDROP,
          CF_DIB,
          CF_BITMAP,
          CF_UNICODETEXT,
          CF_FILEDESCRIPTORW,
          CF_HTML_FORMAT,
        };

        foreach (var cf in acceptable)
        {
          if (cf == 0)
            continue;

          var fmt = new FORMATETC
          {
            cfFormat = (short)cf,
            ptd = IntPtr.Zero,
            dwAspect = DVASPECT.DVASPECT_CONTENT,
            lindex = -1,
            tymed = TYMED.TYMED_HGLOBAL | TYMED.TYMED_ISTREAM | TYMED.TYMED_GDI,
          };

          try
          {
            var hr = pDataObj.QueryGetData(ref fmt);
            if (hr == 0)
              return true;
          }
          catch
          {
            // QueryGetData が例外を投げる実装もあるので握りつぶす
          }
        }

        return false;
      }
    }

    // ============ P/Invoke 定義 ============

    private delegate IntPtr LowLevelMouseProc(int nCode, IntPtr wParam, IntPtr lParam);
    private delegate IntPtr WndProcDelegate(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);

    [StructLayout(LayoutKind.Sequential)]
    private struct POINT
    {
      public int x;
      public int y;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct POINTL
    {
      public int x;
      public int y;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MSLLHOOKSTRUCT
    {
      public POINT pt;
      public uint mouseData;
      public uint flags;
      public uint time;
      public IntPtr dwExtraInfo;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct WNDCLASSEX
    {
      public uint cbSize;
      public uint style;
      public IntPtr lpfnWndProc;
      public int cbClsExtra;
      public int cbWndExtra;
      public IntPtr hInstance;
      public IntPtr hIcon;
      public IntPtr hCursor;
      public IntPtr hbrBackground;
      [MarshalAs(UnmanagedType.LPWStr)] public string? lpszMenuName;
      [MarshalAs(UnmanagedType.LPWStr)] public string lpszClassName;
      public IntPtr hIconSm;
    }

    private const uint WS_POPUP = 0x80000000;
    private const uint WS_EX_LAYERED = 0x00080000;
    private const uint WS_EX_NOACTIVATE = 0x08000000;
    private const uint WS_EX_TOOLWINDOW = 0x00000080;
    private const uint WS_EX_TOPMOST = 0x00000008;

    private const uint LWA_ALPHA = 0x00000002;

    private static readonly IntPtr HWND_TOPMOST = new IntPtr(-1);
    private const uint SWP_NOACTIVATE = 0x0010;
    private const uint SWP_NOMOVE = 0x0002;
    private const uint SWP_NOSIZE = 0x0001;
    private const uint SWP_SHOWWINDOW = 0x0040;
    private const uint SWP_HIDEWINDOW = 0x0080;

    private const int SM_CXSCREEN = 0;
    private const int SM_CYSCREEN = 1;

    private const uint DROPEFFECT_NONE = 0;

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr SetWindowsHookEx(int idHook, LowLevelMouseProc lpfn, IntPtr hMod, uint dwThreadId);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool UnhookWindowsHookEx(IntPtr hhk);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr CallNextHookEx(IntPtr hhk, int nCode, IntPtr wParam, IntPtr lParam);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr GetModuleHandle(string? lpModuleName);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern ushort RegisterClassEx(ref WNDCLASSEX lpwcx);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool UnregisterClass(string lpClassName, IntPtr hInstance);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr CreateWindowEx(
        uint dwExStyle,
        string lpClassName,
        string lpWindowName,
        uint dwStyle,
        int x, int y, int nWidth, int nHeight,
        IntPtr hWndParent,
        IntPtr hMenu,
        IntPtr hInstance,
        IntPtr lpParam);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DestroyWindow(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern IntPtr DefWindowProc(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetLayeredWindowAttributes(IntPtr hwnd, uint crKey, byte bAlpha, uint dwFlags);

    [DllImport("user32.dll")]
    private static extern int GetSystemMetrics(int nIndex);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern ushort RegisterClipboardFormat(string lpszFormat);

    [DllImport("ole32.dll")]
    private static extern int OleInitialize(IntPtr pvReserved);

    [DllImport("ole32.dll")]
    private static extern void OleUninitialize();

    [DllImport("ole32.dll")]
    private static extern int RegisterDragDrop(IntPtr hwnd, [MarshalAs(UnmanagedType.Interface)] IDropTarget pDropTarget);

    [DllImport("ole32.dll")]
    private static extern int RevokeDragDrop(IntPtr hwnd);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetCursorPos(out POINT lpPoint);
  }
}