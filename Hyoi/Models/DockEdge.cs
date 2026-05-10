namespace Hyoi.Models
{
  /// <summary>
  /// シェルフがスナップ可能な画面の辺。
  /// Top / Bottom では横向きレイアウトになる（ShelfDockService が辺に応じてサイズと向きを切り替える）。
  /// Bottom はタスクバー自動非表示時に追随する（Win32TaskbarStateService 連携）。
  /// </summary>
  public enum DockEdge
  {
    Left,
    Right,
    Top,
    Bottom,
  }
}
