using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace Hyoi.Services
{
  /// <summary>
  /// ブラウザ等から URL がドロップされたとき、Windows の `.url` ショートカットファイルを
  /// %LocalAppData%\Hyoi\UrlCache\ に書き出して、その実体パスを返す。
  /// 「Hyoi 自身が実体化したファイル」なので ShelfItem.IsManagedTemp=true を付けて
  /// シェルフから外れたタイミングで削除させる（クリーンアップは ViewModel 側）。
  /// </summary>
  /// <remarks>
  /// 仮想ファイル（CFSTR_FILEDESCRIPTOR + CFSTR_FILECONTENTS）の直接受信は Avalonia 11 の
  /// 標準 API では取得できないため、ここでは CF_UNICODETEXT（DataFormats.Text）で受け取った
  /// URL 文字列から `.url` を自前生成する経路を取る。同じ URL なら同じファイル名になるよう
  /// 決定的に命名する（重複ドロップを ViewModel 側のパス比較で弾けるようにするため）。
  /// </remarks>
  public sealed class UrlShortcutCacheService
  {
    private readonly string _cacheDir;

    public UrlShortcutCacheService()
    {
      var appData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
      _cacheDir = Path.Combine(appData, "Hyoi", "UrlCache");
      Directory.CreateDirectory(_cacheDir);
    }

    /// <summary>
    /// URL から `.url` ファイルを生成し、その絶対パスを返す。失敗時は null。
    /// 受け付けるスキームは http(s) / ftp(s) / mailto のみ（file:// などは弾く：
    /// それらは本来 DataFormats.Files で来るべきもの）。
    /// </summary>
    public string? CreateShortcut(string url)
    {
      if (string.IsNullOrWhiteSpace(url))
        return null;
      if (!Uri.TryCreate(url.Trim(), UriKind.Absolute, out var uri))
        return null;
      if (!IsAcceptedScheme(uri.Scheme))
        return null;

      var fileName = BuildFileName(uri);
      var path = Path.Combine(_cacheDir, fileName);

      // 既存ファイルでも上書き（同 URL なら本文も同じ）。
      // 形式は Explorer / 各種ランチャーが認識する最小限の InternetShortcut。
      var body = $"[InternetShortcut]{Environment.NewLine}URL={uri}{Environment.NewLine}";
      try
      {
        File.WriteAllText(path, body, Encoding.UTF8);
      }
      catch
      {
        // 書き込み不可（権限・ディスク満杯など）は諦める
        return null;
      }
      return path;
    }

    /// <summary>
    /// 与えられたテキストから最初に見つかる「許可スキームの絶対 URL」を返す。
    /// 1 行目だけが URL のケース（CF_UNICODETEXT 典型）と、
    /// text/x-moz-url（URL + 改行 + タイトル）の両方をカバーする。
    /// </summary>
    public static string? ExtractFirstUrl(string? text)
    {
      if (string.IsNullOrWhiteSpace(text))
        return null;
      using var reader = new StringReader(text);
      string? line;
      while ((line = reader.ReadLine()) is not null)
      {
        line = line.Trim();
        if (line.Length == 0)
          continue;
        // text/uri-list はコメント行 (#) を含むことがある
        if (line.StartsWith("#", StringComparison.Ordinal))
          continue;
        if (!Uri.TryCreate(line, UriKind.Absolute, out var uri))
          continue;
        if (!IsAcceptedScheme(uri.Scheme))
          continue;
        return line;
      }
      return null;
    }

    /// <summary>
    /// シェルフ表示用の人間可読な名前。ホスト名（mailto はローカルパート）にフォールバック。
    /// </summary>
    public static string BuildDisplayName(string url)
    {
      if (!Uri.TryCreate(url, UriKind.Absolute, out var uri))
        return url;
      if (uri.Scheme == Uri.UriSchemeMailto)
        return string.IsNullOrEmpty(uri.AbsolutePath) ? url : uri.AbsolutePath;
      return string.IsNullOrEmpty(uri.Host) ? url : uri.Host;
    }

    private static bool IsAcceptedScheme(string scheme)
    {
      return scheme == Uri.UriSchemeHttp
          || scheme == Uri.UriSchemeHttps
          || scheme == Uri.UriSchemeFtp
          || scheme == "ftps"
          || scheme == Uri.UriSchemeMailto;
    }

    /// <summary>
    /// URL から決定的にファイル名を生成する。ホスト名 + URL 全体の短縮ハッシュ。
    /// 同一 URL → 同一ファイル名（重複ドロップ抑止）。
    /// </summary>
    private static string BuildFileName(Uri uri)
    {
      var label = SanitizeForFileName(string.IsNullOrEmpty(uri.Host) ? uri.AbsolutePath : uri.Host);
      if (string.IsNullOrEmpty(label))
        label = "url";

      var hash = SHA1.HashData(Encoding.UTF8.GetBytes(uri.ToString()));
      var sb = new StringBuilder(12);
      for (var i = 0; i < 6; i++)
        sb.Append(hash[i].ToString("x2"));

      return $"{label}-{sb}.url";
    }

    private static string SanitizeForFileName(string s)
    {
      var invalid = Path.GetInvalidFileNameChars();
      var sb = new StringBuilder(s.Length);
      foreach (var c in s)
      {
        if (Array.IndexOf(invalid, c) >= 0)
          sb.Append('_');
        else
          sb.Append(c);
      }
      // 長すぎるホスト名はファイル名長制限（260）を圧迫するので切り詰める
      const int maxLen = 64;
      var result = sb.ToString();
      return result.Length > maxLen ? result.Substring(0, maxLen) : result;
    }
  }
}
