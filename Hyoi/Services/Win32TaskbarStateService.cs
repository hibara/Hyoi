using System;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Avalonia;
using Hyoi.Models;

namespace Hyoi.Services
{
  /// <summary>
  /// Windows のタスクバー状態を取得するサービス。
  /// SHAppBarMessage の ABM_GETSTATE / ABM_GETTASKBARPOS をラップする。
  /// </summary>
  /// <remarks>
  /// AppBar のフル登録（ABM_NEW）はせず、状態問い合わせだけ行う「軽量版」。
  /// ポーリング前提なので副作用がなく、他アプリへの影響もない。
  /// </remarks>
  [SupportedOSPlatform("windows")]
  public sealed partial class Win32TaskbarStateService : ITaskbarStateService
  {
    public TaskbarState GetState()
    {
      var data = new APPBARDATA
      {
        cbSize = (uint)Marshal.SizeOf<APPBARDATA>(),
      };

      // ABM_GETSTATE：戻り値の bit0 が ABS_AUTOHIDE
      var stateRaw = SHAppBarMessage(ABM_GETSTATE, ref data);
      var isAutoHide = (stateRaw.ToInt64() & ABS_AUTOHIDE) != 0;

      // ABM_GETTASKBARPOS：rc にタスクバー矩形、uEdge にどの辺かが入る
      var posData = new APPBARDATA
      {
        cbSize = (uint)Marshal.SizeOf<APPBARDATA>(),
      };
      var ok = SHAppBarMessage(ABM_GETTASKBARPOS, ref posData);

      DockEdge? edge = null;
      var rect = default(PixelRect);
      var isHidden = false;

      if (ok != IntPtr.Zero)
      {
        rect = new PixelRect(
          posData.rc.left,
          posData.rc.top,
          posData.rc.right - posData.rc.left,
          posData.rc.bottom - posData.rc.top);

        edge = posData.uEdge switch
        {
          ABE_LEFT => DockEdge.Left,
          ABE_TOP => DockEdge.Top,
          ABE_RIGHT => DockEdge.Right,
          ABE_BOTTOM => DockEdge.Bottom,
          _ => null,
        };

        // 自動非表示モードのとき、隠れていればタスクバーは画面外（数 px しか出ていない状態）に縮退する。
        // ABM_GETTASKBARPOS は「現在位置」を返すため、画面外判定で「今隠れているか」を推定する。
        if (isAutoHide)
        {
          isHidden = IsHiddenByPosition(rect, edge);
        }
      }

      return new TaskbarState
      {
        IsAutoHide = isAutoHide,
        Rect = rect,
        Edge = edge,
        IsHidden = isHidden,
      };
    }

    /// <summary>
    /// 自動非表示時、タスクバーは数 px だけ画面端に残るか、完全に隠れる。
    /// 「ほとんど画面外（短辺方向で 2px 以下）」を「隠れている」とみなす。
    /// </summary>
    private static bool IsHiddenByPosition(PixelRect rect, DockEdge? edge)
    {
      const int hiddenThreshold = 2;
      return edge switch
      {
        DockEdge.Bottom => rect.Height <= hiddenThreshold,
        DockEdge.Top => rect.Height <= hiddenThreshold,
        DockEdge.Left => rect.Width <= hiddenThreshold,
        DockEdge.Right => rect.Width <= hiddenThreshold,
        _ => false,
      };
    }

    // ---- P/Invoke ----

    private const uint ABM_GETSTATE = 0x00000004;
    private const uint ABM_GETTASKBARPOS = 0x00000005;

    private const long ABS_AUTOHIDE = 0x01;
    // private const long ABS_ALWAYSONTOP = 0x02; // Win7+ で常に 1。未使用

    private const uint ABE_LEFT = 0;
    private const uint ABE_TOP = 1;
    private const uint ABE_RIGHT = 2;
    private const uint ABE_BOTTOM = 3;

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT
    {
      public int left;
      public int top;
      public int right;
      public int bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct APPBARDATA
    {
      public uint cbSize;
      public IntPtr hWnd;
      public uint uCallbackMessage;
      public uint uEdge;
      public RECT rc;
      public IntPtr lParam;
    }

    [LibraryImport("shell32.dll", EntryPoint = "SHAppBarMessage")]
    private static partial IntPtr SHAppBarMessage(uint dwMessage, ref APPBARDATA pData);
  }
}
