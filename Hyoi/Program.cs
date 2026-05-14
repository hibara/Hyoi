using Avalonia;
using Hyoi.Models;
using Hyoi.Services;
using System;
using System.Globalization;
using System.Threading;

namespace Hyoi
{
  internal sealed class Program
  {
    /// <summary>
    /// プロセス全体で共有する AppSettings サービスとロード結果。
    /// Program.Main で「Avalonia 初期化前に」言語設定を読み取る必要があるため、
    /// 早い段階でロードしておき、App.OnFrameworkInitializationCompleted から
    /// 同じインスタンス／同じ値を再利用する（二重 I/O 回避と挙動の一貫性確保）。
    /// JsonAppSettingsService は Avalonia に依存しないため早期インスタンス化が安全。
    /// </summary>
    internal static IAppSettingsService? PreloadedSettingsService { get; private set; }
    internal static AppSettings? PreloadedSettings { get; private set; }

    /// <summary>
    /// 二重起動防止用 Mutex。プロセス生存期間中ずっと保持する必要があるので
    /// static フィールドに退避（GC で破棄されないように）。
    /// 用途は「同一ユーザーセッションで Hyoi.exe を二重起動させない」こと。
    /// 先客が既にいた場合、後発側は Named Pipe で先客に Show() を依頼して即終了する
    /// （SingleInstanceSignalService 経由）。
    /// 名前先頭の "Global\" は OS 全体スコープを意味する。SeCreateGlobalPrivilege が剥奪された
    /// 制限環境では Global 作成が失敗するため、その場合は Local 名前空間でフォールバックする。
    /// なお InnoSetup の AppMutex 連携は撤去済み（CloseApplications=yes へ移行）なので、
    /// 現状この Mutex を外部プロセスから観測する利用者はいない。それでも Global\ を残しているのは
    /// 将来の用途（外部ツールからの観測・別経路の起動制御）に備えるため。
    /// </summary>
    private const string SingleInstanceMutexName = @"Global\Hyoi.SingleInstance";
    private const string SingleInstanceMutexFallbackName = "Hyoi.SingleInstance";
    private static Mutex? _singleInstanceMutex;

    // Initialization code. Don't use any Avalonia, third-party APIs or any
    // SynchronizationContext-reliant code before AppMain is called: things aren't initialized
    // yet and stuff might break.
    [STAThread]
    public static void Main(string[] args)
    {
      // DLL プリロード攻撃対策。Avalonia の初期化より先に呼ぶ。
      SecurityHardening.Apply();

      // 二重起動防止：先客がいれば、その既存プロセスへ「表示してくれ」のシグナルを
      // 送ってから即座に終了する。ユーザーが再度実行ファイルを起動した動機は大抵
      // 「シェルフを画面に出したい」であり、無反応で終わると「起動に失敗した？」と
      // 誤解されるため、Named Pipe IPC で先客に Show() させる経路を用意している。
      // シグナル送信に失敗（先客が初期化途中でパイプ未起動など）しても黙って終了する：
      // ユーザーは少し待って再度起動すればよい。
      if (!TryAcquireSingleInstanceMutex())
      {
        SingleInstanceSignalService.TrySignalExistingInstance();
        return;
      }

      // 設定の先読み：AppResources の静的コンストラクタが触れる前に
      // CurrentUICulture を確定させる必要があるため、settings.json をここで読む。
      // I/O 失敗時は JsonAppSettingsService 内部で既定値（Language=Auto）にフォールバックする
      // ので致命的ではない。
      PreloadedSettingsService = new JsonAppSettingsService();
      PreloadedSettings = PreloadedSettingsService.Load();

      // ローカライズ：AppSettings.Language を尊重し、Auto なら OS 言語にフォールバック。
      // BuildAvaloniaApp().Start... の手前で確定させる必要がある（XAML 読込前に CurrentUICulture を
      // セットしておかないと、AppResources の静的初期化が間違ったカルチャで走る）。
      ConfigureCulture(PreloadedSettings.Language);

      try
      {
        BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
      }
      finally
      {
        // 通常はプロセス終了で OS が自動破棄するが、念のため明示解放。
        ReleaseSingleInstanceMutex();
      }
    }

    /// <summary>
    /// 二重起動防止 Mutex を取得する。先客がいれば false。
    /// AbandonedMutexException（前回プロセスが Release 前にクラッシュ）は
    /// 「自分が継承した」扱いとして true を返す。
    /// </summary>
    private static bool TryAcquireSingleInstanceMutex()
    {
      // まず Global\ で作成を試みる。これが通れば InnoSetup（管理者昇格）からも
      // 確実に観測できる。SeCreateGlobalPrivilege がない環境では UnauthorizedAccessException
      // になるので、その場合は Local 名前空間でフォールバック作成する。
      // initiallyOwned=false にしておき、WaitOne(0) で取得試行する流儀のほうが
      // AbandonedMutexException を素直にハンドルできる。
      try
      {
        _singleInstanceMutex = new Mutex(initiallyOwned: false, name: SingleInstanceMutexName, out _);
      }
      catch (UnauthorizedAccessException)
      {
        _singleInstanceMutex = new Mutex(initiallyOwned: false, name: SingleInstanceMutexFallbackName, out _);
      }

      try
      {
        return _singleInstanceMutex.WaitOne(0, exitContext: false);
      }
      catch (AbandonedMutexException)
      {
        // 前回プロセスが Release せずに死んだ。所有権はこちらに移っている。
        return true;
      }
    }

    /// <summary>
    /// 二重起動防止 Mutex を解放する。多重呼び出し・未取得状態でも安全。
    /// </summary>
    private static void ReleaseSingleInstanceMutex()
    {
      if (_singleInstanceMutex is null) return;
      try
      {
        _singleInstanceMutex.ReleaseMutex();
      }
      catch
      {
        // 取得していなかった／既に解放済み等は無視。
      }
      _singleInstanceMutex.Dispose();
      _singleInstanceMutex = null;
    }

    /// <summary>
    /// 表示言語を確定する。Japanese / English はユーザー強制指定、Auto は OS 追従。
    /// </summary>
    private static void ConfigureCulture(LanguageMode language)
    {
      CultureInfo target;
      switch (language)
      {
        case LanguageMode.Japanese:
          target = new CultureInfo("ja");
          break;
        case LanguageMode.English:
          // Invariant にフォールバックさせて既定 (英語) リソースを使う。
          target = CultureInfo.InvariantCulture;
          break;
        case LanguageMode.Auto:
        default:
          var os = CultureInfo.InstalledUICulture;
          target = os.TwoLetterISOLanguageName == "ja"
            ? new CultureInfo("ja")
            : CultureInfo.InvariantCulture;
          break;
      }

      // 現在のスレッドだけでなく、以後生成されるスレッドの既定値にも反映する。
      CultureInfo.DefaultThreadCurrentUICulture = target;
      CultureInfo.CurrentUICulture = target;
    }

    // Avalonia configuration, don't remove; also used by visual designer.
    public static AppBuilder BuildAvaloniaApp()
      => AppBuilder.Configure<App>()
          .UsePlatformDetect()
          .WithInterFont()
          .LogToTrace();
  }
}
