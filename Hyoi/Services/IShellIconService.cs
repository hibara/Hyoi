using Avalonia.Media.Imaging;

namespace Hyoi.Services
{
  /// <summary>
  /// シェル（OS）からファイル/フォルダのアイコンを取得するサービス。
  /// プラットフォームごとに実装を差し替えられるようインターフェース化。
  /// </summary>
  public interface IShellIconService
  {
    /// <summary>
    /// 指定されたパスのファイル/フォルダに対応するアイコンを取得する。
    /// 取得できない場合は null を返す。
    /// </summary>
    Bitmap? GetIcon(string path);
  }
}
