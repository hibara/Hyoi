using System;

namespace Hyoi.Services
{
  /// <summary>
  /// ドラッグ操作の開始／終了を監視するサービス。
  /// 内部で透明判定窓を使って、OLE ドラッグ操作のみを精密に検知する。
  /// </summary>
  public interface IDragWatcherService : IDisposable
  {
    /// <summary>
    /// 真のドラッグ操作（ファイル等）が開始された時に発火。
    /// 引数はドラッグ確定時点のスクリーン座標 (X, Y)。
    /// FollowCursor モードで「カーソル位置にシェルフを出す」ために使う。
    /// </summary>
    event EventHandler<(int X, int Y)>? DragStarted;

    /// <summary>ドラッグ操作が終了した時に発火。</summary>
    event EventHandler? DragEnded;

    /// <summary>
    /// ドラッグ確定後、ドラッグ中にカーソルが動いたとき発火。
    /// 引数はスクリーン座標 (X, Y)。SnapOnProximity モード時の近接ゾーン判定で使用する。
    /// 既存の WH_MOUSE_LL フックに乗せているだけなので追加スレッド・タイマーは不要。
    /// </summary>
    event EventHandler<(int X, int Y)>? CursorMovedDuringDrag;

    /// <summary>監視を開始する。</summary>
    void Start();
  }
}
