using System;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace Hyoi.Services
{
  /// <summary>
  /// プロセス起動直後に呼び出すセキュリティ初期化処理。
  /// DLL プリロード攻撃（DLL ハイジャック）対策など。
  /// </summary>
  [SupportedOSPlatform("windows")]
  internal static partial class SecurityHardening
  {
    /// <summary>
    /// LOAD_LIBRARY_SEARCH_SYSTEM32: DLL の検索を System32 に限定する。
    /// アプリと同じディレクトリや CWD からの DLL 読み込みを防ぐ。
    /// </summary>
    private const uint LOAD_LIBRARY_SEARCH_SYSTEM32 = 0x00000800;

    /// <summary>
    /// プロセスのデフォルト DLL 検索ディレクトリを安全な範囲に制限する。
    /// アプリの最初期（Avalonia 初期化前）に1回だけ呼ぶこと。
    /// </summary>
    public static void Apply()
    {
      try
      {
        SetDefaultDllDirectories(LOAD_LIBRARY_SEARCH_SYSTEM32);
      }
      catch (EntryPointNotFoundException)
      {
        // Windows 7 以前など API が無い環境では何もしない
        // （Hyoi の対象は Win10 以降なので実質発生しない）
      }
    }

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetDefaultDllDirectories(uint DirectoryFlags);
  }
}
