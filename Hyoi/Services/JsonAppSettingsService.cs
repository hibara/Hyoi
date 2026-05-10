using System;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using Hyoi.Models;

namespace Hyoi.Services
{
  /// <summary>
  /// %LOCALAPPDATA%\Hyoi\settings.json への JSON 永続化実装。
  /// </summary>
  public sealed class JsonAppSettingsService : IAppSettingsService
  {
    private readonly string _filePath;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
      WriteIndented = true,
      PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
      Converters = { new JsonStringEnumConverter() }, // DockEdge を文字列で書き出す
    };

    public JsonAppSettingsService()
    {
      var appData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
      var dir = Path.Combine(appData, "Hyoi");
      Directory.CreateDirectory(dir);
      _filePath = Path.Combine(dir, "settings.json");
    }

    public AppSettings Load()
    {
      if (!File.Exists(_filePath))
        return new AppSettings();

      try
      {
        var json = File.ReadAllText(_filePath);
        var settings = JsonSerializer.Deserialize<AppSettings>(json, JsonOptions);
        return settings ?? new AppSettings();
      }
      catch (Exception)
      {
        // JSON 破損や I/O エラー時はデフォルト値で起動継続
        return new AppSettings();
      }
    }

    public void Save(AppSettings settings)
    {
      try
      {
        var json = JsonSerializer.Serialize(settings, JsonOptions);
        File.WriteAllText(_filePath, json);
      }
      catch (Exception)
      {
        // 保存失敗は致命的ではないので握りつぶす
      }
    }
  }
}
