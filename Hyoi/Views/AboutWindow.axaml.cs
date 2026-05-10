using System;
using System.Diagnostics;
using System.Reflection;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;

namespace Hyoi.Views
{
  /// <summary>
  /// バージョン情報ダイアログ。
  /// 表示する情報（製品名・バージョン・コピーライト）は、ハードコードを避けて
  /// すべて実行アセンブリの属性から動的に取得する。csproj 側の
  /// &lt;Product /&gt; / &lt;FileVersion /&gt; / &lt;Copyright /&gt; を更新するだけで
  /// このダイアログの表示も追従する設計。
  /// </summary>
  public partial class AboutWindow : Window
  {
    /// <summary>製品 URL。クリック時にブラウザで開く。</summary>
    private const string ProductUrl = "https://hibara.jp/software/hyoi/";

    public AboutWindow()
    {
      InitializeComponent();

      var asm = Assembly.GetExecutingAssembly();

      // 製品名（<Product />）
      var product = asm.GetCustomAttribute<AssemblyProductAttribute>()?.Product
                    ?? asm.GetName().Name
                    ?? "Hyoi";
      ProductLabel.Text = product;

      // ファイルバージョン（<FileVersion />）。フォールバックで AssemblyVersion を使う。
      var fileVer = asm.GetCustomAttribute<AssemblyFileVersionAttribute>()?.Version
                    ?? asm.GetName().Version?.ToString()
                    ?? "0.0.0.0";
      VersionLabel.Text = $"ver.{fileVer}";

      // コピーライト（<Copyright />）
      var copyright = asm.GetCustomAttribute<AssemblyCopyrightAttribute>()?.Copyright
                      ?? string.Empty;
      CopyrightLabel.Text = copyright;

      // URL ラベル
      UrlLabel.Text = ProductUrl;
    }

    /// <summary>URL クリック時。OS の既定ブラウザで開く。</summary>
    private void OnUrlPressed(object? sender, PointerPressedEventArgs e)
    {
      try
      {
        // UseShellExecute = true で URL をブラウザに渡す。
        // .NET Core 以降は明示しないと URL を Process.Start に渡せない。
        Process.Start(new ProcessStartInfo
        {
          FileName = ProductUrl,
          UseShellExecute = true
        });
      }
      catch (Exception)
      {
        // ブラウザ起動失敗は致命的でないため握り潰す（ユーザーの操作不能を避ける）。
      }
    }

    private void OnOkClicked(object? sender, RoutedEventArgs e)
    {
      Close();
    }
  }
}
