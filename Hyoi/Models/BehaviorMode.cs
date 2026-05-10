namespace Hyoi.Models
{
  /// <summary>
  /// シェルフがいつ・どう出てくるかの挙動モード。
  /// 整数値は SettingsWindow の ComboBox.SelectedIndex と一致させてあり、(int)cast で相互変換できる。
  /// 並び順を変更する場合は ComboBox 側も合わせること。
  /// </summary>
  public enum BehaviorMode
  {
    /// <summary>ドラッグ開始でシェルフがスライドイン（既定の従来動作）。</summary>
    SnapOnDragStart = 0,
    /// <summary>ドラッグ中、カーソルが近接ゾーンに入ったときだけスライドイン。</summary>
    SnapOnProximity = 1,
    /// <summary>カーソル位置にシェルフが追随（Step 4(c) 用、本ステップ未実装）。</summary>
    FollowCursor = 2,
  }
}
