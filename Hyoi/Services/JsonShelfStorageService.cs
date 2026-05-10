using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using Hyoi.Models;

namespace Hyoi.Services
{
  /// <summary>
  /// %LOCALAPPDATA%\Hyoi\shelf.json への JSON 永続化実装。
  /// </summary>
  public sealed class JsonShelfStorageService : IShelfStorageService
  {
    private readonly string _filePath;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
      WriteIndented = true,
      PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    public JsonShelfStorageService()
    {
      var appData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
      var dir = Path.Combine(appData, "Hyoi");
      Directory.CreateDirectory(dir);
      _filePath = Path.Combine(dir, "shelf.json");
    }

    public IReadOnlyList<ShelfItem> Load()
    {
      if (!File.Exists(_filePath))
        return Array.Empty<ShelfItem>();

      try
      {
        var json = File.ReadAllText(_filePath);
        // ShelfItem を直接デシリアライズせず、寛容な DTO を経由する。
        // 旧フォーマット（path: 単一） / 新フォーマット（paths: 配列）の両方を読めるようにするため。
        var dtos = JsonSerializer.Deserialize<List<ShelfItemDto>>(json, JsonOptions);
        if (dtos is null)
          return Array.Empty<ShelfItem>();

        var result = new List<ShelfItem>(dtos.Count);
        foreach (var dto in dtos)
        {
          List<string>? paths = null;
          if (dto.Paths is { Count: > 0 })
          {
            paths = new List<string>(dto.Paths);
          }
          else if (!string.IsNullOrEmpty(dto.Path))
          {
            // 旧フォーマット移行：単一 path → 1 要素のリスト
            paths = new List<string> { dto.Path };
          }
          if (paths is null)
            continue;

          var displayName = !string.IsNullOrEmpty(dto.DisplayName)
            ? dto.DisplayName
            : Path.GetFileName(paths[0]);

          result.Add(new ShelfItem
          {
            Paths = paths,
            DisplayName = displayName,
            IsManagedTemp = dto.IsManagedTemp,
            AddedAt = dto.AddedAt == default ? DateTime.Now : dto.AddedAt,
          });
        }
        return result;
      }
      catch (Exception)
      {
        // JSON 破損や I/O エラー時は空リストとして起動継続
        // （ユーザーが操作不能になるよりマシ）
        return Array.Empty<ShelfItem>();
      }
    }

    public void Save(IEnumerable<ShelfItem> items)
    {
      try
      {
        var json = JsonSerializer.Serialize(items, JsonOptions);
        File.WriteAllText(_filePath, json);
      }
      catch (Exception)
      {
        // 保存失敗は致命的ではないので握りつぶす
        // （次回保存時に再試行される）
      }
    }

    /// <summary>
    /// ロード時の互換 DTO。旧 (path, 単一) と新 (paths, 配列) の両方を読み取れる。
    /// 書き出し側は ShelfItem を直接 Serialize するので新フォーマットのみが出力される。
    /// </summary>
    private sealed class ShelfItemDto
    {
      public string? Path { get; set; }
      public List<string>? Paths { get; set; }
      public string? DisplayName { get; set; }
      public bool IsManagedTemp { get; set; }
      public DateTime AddedAt { get; set; }
    }
  }
}
