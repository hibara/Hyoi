using System.Collections.Generic;
using Hyoi.Models;

namespace Hyoi.Services
{
  /// <summary>
  /// シェルフ項目の永続化を担当するサービス。
  /// </summary>
  public interface IShelfStorageService
  {
    /// <summary>
    /// 保存済みのシェルフ項目をロードする。
    /// ファイルが存在しない場合や読み込みに失敗した場合は空のリストを返す。
    /// </summary>
    IReadOnlyList<ShelfItem> Load();

    /// <summary>
    /// 現在のシェルフ項目をすべて保存する。
    /// </summary>
    void Save(IEnumerable<ShelfItem> items);
  }
}
