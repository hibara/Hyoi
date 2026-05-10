namespace Hyoi.Models
{
  /// <summary>
  /// アプリ全体の設定。シェルフ項目（ShelfItem 列）とは別に永続化される。
  /// </summary>
  public sealed class AppSettings
  {
    /// <summary>現在のドック辺。デフォルトは左端。</summary>
    public DockEdge DockEdge { get; set; } = DockEdge.Left;

    /// <summary>
    /// 辺上での位置オフセット (px)。
    /// Left/Right の場合：画面上端からウィンドウ上端までの Y 座標。
    /// Top の場合：画面左端からウィンドウ左端までの X 座標。
    /// 値 -1 は「未指定」を意味し、ロード時に中央へ補正される。
    /// </summary>
    public int EdgeOffset { get; set; } = -1;

    /// <summary>
    /// Windows ログイン時に Hyoi を自動起動するか。
    /// 実体は HKCU\...\Run のレジストリ値で、本フラグはユーザー希望値の保存先。
    /// 起動時に両者を Sync してずれを解消する。
    /// </summary>
    public bool RunAtLogin { get; set; } = false;

    /// <summary>
    /// 複数ファイルを 1 度にドロップしたとき、グループ項目（スタック）として
    /// 1 つにまとめるか。false にすると 1 ファイルずつ個別の項目として並ぶ。
    /// </summary>
    public bool GroupMultipleFiles { get; set; } = true;

    /// <summary>
    /// シェルフの外観テーマ。Default は OS 追従。Light/Dark は強制適用。
    /// 値は JsonStringEnumConverter で文字列として永続化される（人間可読のため）。
    /// </summary>
    public ThemeMode Theme { get; set; } = ThemeMode.Default;

    /// <summary>
    /// タスクトレイにアイコンを表示するか。
    /// true（既定）：トレイのみに表示・タスクバーには出さない（現状の挙動）。
    /// false：タスクバーに最小化表示・トレイは隠す。
    /// 「両方表示」「両方非表示」は禁止仕様（XOR）で、設定 UI も CheckBox 1 個に集約してある。
    /// </summary>
    public bool ShowTrayIcon { get; set; } = true;

    /// <summary>
    /// シェルフの表示タイミングモード。SnapOnDragStart（既定）はドラッグ開始でスライドイン、
    /// SnapOnProximity はカーソル接近時のみスライドイン、FollowCursor は Step 4(c) で実装予定。
    /// </summary>
    public BehaviorMode Behavior { get; set; } = BehaviorMode.SnapOnDragStart;

    /// <summary>
    /// UI 表示言語の選択。Auto（既定）は OS の InstalledUICulture に追従する。
    /// Japanese / English はユーザー強制指定で、Program.Main の ConfigureCulture が
    /// CurrentUICulture を override する。AppResources は静的初期化のため切替には再起動が必要。
    /// </summary>
    public LanguageMode Language { get; set; } = LanguageMode.Auto;
  }
}
