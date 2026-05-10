namespace Hyoi.Models
{
  /// <summary>
  /// シェルフ／ダイアログの外観テーマ。
  /// 値の整数順（Default=0, Light=1, Dark=2）は SettingsWindow の ComboBox.SelectedIndex と
  /// 一致させてあり、(int)cast で相互変換できる。並び順を変更する場合は ComboBox 側も合わせること。
  /// </summary>
  public enum ThemeMode
  {
    /// <summary>OS の設定に追従する（Avalonia の ThemeVariant.Default 相当）。</summary>
    Default = 0,
    /// <summary>ライトテーマを強制。</summary>
    Light = 1,
    /// <summary>ダークテーマを強制。</summary>
    Dark = 2,
  }
}
