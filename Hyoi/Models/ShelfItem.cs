using System;
using System.Collections.Generic;
using System.Text.Json.Serialization;
using Avalonia.Media.Imaging;

namespace Hyoi.Models
{
  /// <summary>
  /// シェルフに保持される 1 項目。
  /// 単一ファイルの場合は <see cref="Paths"/> が 1 件、複数ファイルをまとめてドロップした
  /// 「グループ項目」の場合は 2 件以上が入る（先頭がプライマリ）。
  /// 元ファイルへの参照のみを保持し、実体はコピーしない。
  /// </summary>
  public sealed class ShelfItem
  {
    /// <summary>
    /// 元ファイルのフルパス群。常に 1 件以上。
    /// 先頭がプライマリ（アイコン取得・表示名・グループ全体の代表）。
    /// </summary>
    public required List<string> Paths { get; init; }

    /// <summary>UI 表示用の名前（プライマリファイル名）。</summary>
    public required string DisplayName { get; init; }

    /// <summary>
    /// テンポラリに実体化された項目かどうか。
    /// true の場合、シェルフから削除された時に実体ファイルも削除する。
    /// </summary>
    public bool IsManagedTemp { get; init; }

    /// <summary>シェルフに追加された日時。</summary>
    public DateTime AddedAt { get; init; } = DateTime.Now;

    /// <summary>
    /// シェル由来のアイコン。永続化対象外（起動時に再取得）。
    /// </summary>
    [JsonIgnore]
    public Bitmap? Icon { get; set; }

    /// <summary>プライマリパス（先頭）のショートカット。アイコン取得・既存パス比較などに使う。</summary>
    [JsonIgnore]
    public string Path => Paths[0];

    /// <summary>2 件以上のグループ項目か。UI でスタック表現を出すかの判定に使う。</summary>
    [JsonIgnore]
    public bool IsGroup => Paths.Count > 1;
  }
}
