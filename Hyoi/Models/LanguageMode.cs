namespace Hyoi.Models
{
  /// <summary>
  /// UI 表示言語の選択値。
  /// Auto（既定）は OS の InstalledUICulture に追従、Japanese / English はユーザー強制指定。
  /// AppResources は静的初期化（CurrentUICulture を一度だけ参照して文字列を確定）するため、
  /// 切替えはアプリ再起動時に反映される。
  /// 識別は名前ベース（Enum.TryParse で "Auto"/"Japanese"/"English" → enum）で行うので、
  /// 整数値はメニュー側と直接連動していない（並び替えに対する耐性確保）。
  /// </summary>
  public enum LanguageMode
  {
    /// <summary>OS の言語設定に追従する。</summary>
    Auto = 0,
    /// <summary>日本語を強制適用。</summary>
    Japanese = 1,
    /// <summary>英語（Invariant カルチャ ＝ 既定リソース）を強制適用。</summary>
    English = 2,
  }
}
