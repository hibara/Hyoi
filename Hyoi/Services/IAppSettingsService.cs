using Hyoi.Models;

namespace Hyoi.Services
{
  /// <summary>
  /// アプリ全体設定（ドック位置など）の永続化を担当するサービス。
  /// </summary>
  public interface IAppSettingsService
  {
    /// <summary>
    /// 保存済みの設定をロードする。ファイル無し／読み込み失敗時はデフォルト値を返す。
    /// </summary>
    AppSettings Load();

    /// <summary>現在の設定を保存する。</summary>
    void Save(AppSettings settings);
  }
}
