using System;
using System.Diagnostics;
using System.Runtime.Versioning;
using Microsoft.Win32;

namespace Hyoi.Services
{
  /// <summary>
  /// HKCU\Software\Microsoft\Windows\CurrentVersion\Run に値名 "Hyoi" を出し入れする実装。
  /// 値はカレントプロセスの実行ファイル絶対パス（スペース対策で引用符付き）。
  /// 管理者権限不要（HKCU なので）。
  /// </summary>
  [SupportedOSPlatform("windows")]
  public sealed class WindowsStartupRegistrationService : IStartupRegistrationService
  {
    private const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ValueName = "Hyoi";

    public bool IsRegistered
    {
      get
      {
        try
        {
          using var key = Registry.CurrentUser.OpenSubKey(RunKeyPath, writable: false);
          return key?.GetValue(ValueName) is not null;
        }
        catch
        {
          return false;
        }
      }
    }

    public void Sync(bool desired)
    {
      if (desired)
        Register();
      else
        Unregister();
    }

    private static void Register()
    {
      try
      {
        var exe = GetExecutablePath();
        if (string.IsNullOrEmpty(exe))
          return;

        using var key = Registry.CurrentUser.CreateSubKey(RunKeyPath, writable: true);
        if (key is null)
          return;

        // パスにスペースが含まれる可能性に備えて常に引用符で囲む。
        // 既存値と同じなら書き換えで実害はないので比較せず常に Set する。
        key.SetValue(ValueName, $"\"{exe}\"", RegistryValueKind.String);
      }
      catch
      {
        // 失敗は致命的ではないので握りつぶす（次回起動時に再試行される）
      }
    }

    private static void Unregister()
    {
      try
      {
        using var key = Registry.CurrentUser.OpenSubKey(RunKeyPath, writable: true);
        key?.DeleteValue(ValueName, throwOnMissingValue: false);
      }
      catch
      {
        // ignore
      }
    }

    /// <summary>
    /// 実行ファイル絶対パス取得。.NET 6+ の Environment.ProcessPath を優先し、
    /// 取れなかったときだけ Process.MainModule にフォールバックする
    /// （単一ファイル発行時の信頼性を考慮）。
    /// </summary>
    private static string? GetExecutablePath()
    {
      try
      {
        var path = Environment.ProcessPath;
        if (!string.IsNullOrEmpty(path))
          return path;
        return Process.GetCurrentProcess().MainModule?.FileName;
      }
      catch
      {
        return null;
      }
    }
  }
}
