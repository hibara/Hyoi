using System;
using Hyoi.Models;

namespace Hyoi.Services
{
  /// <summary>
  /// 辺確定（ユーザーがウィンドウをドラッグ後に最寄りの辺へスナップした）時の通知データ。
  /// </summary>
  public sealed class DockPositionChangedEventArgs : EventArgs
  {
    public DockEdge Edge { get; }

    /// <summary>辺上での位置オフセット (px)。</summary>
    public int Offset { get; }

    public DockPositionChangedEventArgs(DockEdge edge, int offset)
    {
      Edge = edge;
      Offset = offset;
    }
  }

  /// <summary>
  /// シェルフウィンドウのドック表示を担当するサービス。
  /// 画面の左／右／上／下の辺へのスナップ、スライドイン／アウトを管理する。
  /// </summary>
  public interface IShelfDockService
  {
    /// <summary>
    /// 「常時表示モード」フラグ。シェルフに項目がある時は true になり、
    /// 自動的な非表示（ドラッグ終了など）を抑止する。
    /// ユーザーの明示操作（Hide(force:true)）は影響を受けない。
    /// </summary>
    bool IsPinned { get; set; }

    /// <summary>
    /// 自動スナップ抑止フラグ。FollowCursor (floating) モード時に true にすると、
    /// ユーザーがウィンドウをドラッグして手放しても最寄り辺へのスナップが走らなくなる。
    /// 設定保存（DockPositionChanged）も発火しないので、floating 中の手動位置は永続化されない。
    /// </summary>
    bool SuspendSnap { get; set; }

    /// <summary>現在のドック辺。</summary>
    DockEdge CurrentEdge { get; }

    /// <summary>現在の辺上での位置オフセット (px)。</summary>
    int CurrentOffset { get; }

    /// <summary>
    /// ドック辺と位置オフセットを設定する（起動時の復元用）。
    /// 即時の位置反映は行わない。続けて SnapToVisible / SnapToHidden を呼ぶこと。
    /// </summary>
    void SetDockPosition(DockEdge edge, int offset);

    /// <summary>シェルフを表示する（スライドイン）。</summary>
    void Show();

    /// <summary>
    /// FollowCursor モード用：指定したスクリーン座標（カーソル位置を想定）の
    /// 真上または真下にシェルフをアニメなしで配置・表示する。
    /// カーソルが画面上半分なら真下、下半分なら真上に置くことで、画面端でも
    /// シェルフがはみ出にくいよう動的に切り替える。
    /// サイズは現在の DockEdge に応じた縦長／横長を引き継ぐ。
    /// </summary>
    void ShowAt(int screenX, int screenY);

    /// <summary>
    /// シェルフを隠す（スライドアウト）。
    /// </summary>
    /// <param name="force">true の場合、ピン留め中であっても強制的に隠す。</param>
    void Hide(bool force = false);

    /// <summary>シェルフを即座に隠し位置へ移動（アニメーションなし）。ピン留め中は無視される。</summary>
    void SnapToHidden();

    /// <summary>シェルフを即座に表示位置へ移動（アニメーションなし）。</summary>
    void SnapToVisible();

    /// <summary>表示／非表示を切り替える。ユーザーの明示操作として扱う。</summary>
    void Toggle();

    /// <summary>
    /// ユーザーによるウィンドウドラッグ移動の追跡（PositionChanged 監視）を開始する。
    /// 起動時に Avalonia 自身が Show 過程で発火させる PositionChanged を「ユーザードラッグ」と
    /// 誤認しないよう、初期位置確定（SnapToHidden / SnapToVisible）の後に明示的に呼ぶ。
    /// </summary>
    void StartTrackingUserMoves();

    /// <summary>
    /// 与えたスクリーン座標がシェルフの近接ゾーン（visible 矩形を一定 px 拡張した領域）内にあるか。
    /// SnapOnProximity モード中、ドラッグカーソルがこの領域に入ったらシェルフを Show する。
    /// 計算には現在の DockEdge と offset を使うため、ピン留め解除・サイズ変化の影響は自動的に追従する。
    /// </summary>
    bool IsPointInsideProximityZone(int screenX, int screenY);

    /// <summary>
    /// ユーザーがウィンドウをドラッグして位置を確定し、新しい辺へスナップした時に発火。
    /// 設定の永続化用。
    /// </summary>
    event EventHandler<DockPositionChangedEventArgs>? DockPositionChanged;

    /// <summary>
    /// 辺の切り替えに伴って向き（縦長 / 横長）が変わった時に発火。
    /// 引数の bool は isHorizontal（true なら Top/Bottom 用の横長レイアウト）。
    /// </summary>
    event EventHandler<bool>? OrientationChanged;
  }
}
