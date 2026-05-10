namespace Hyoi.Services
{
  /// <summary>
  /// 「ログイン時に Hyoi を起動」設定の永続化を担うサービス。
  /// Windows では HKCU\Software\Microsoft\Windows\CurrentVersion\Run の
  /// レジストリ値で表現する（標準的な常駐起動の登録方法）。
  /// </summary>
  public interface IStartupRegistrationService
  {
    /// <summary>
    /// 現在 OS 側に登録されているか。
    /// AppSettings 側の希望値とずれていることもあるので、起動時に Sync で揃える。
    /// </summary>
    bool IsRegistered { get; }

    /// <summary>
    /// 希望値に揃える。true なら登録、false なら解除。
    /// 失敗（権限不足等）は致命的ではないので例外を投げず握りつぶす。
    /// </summary>
    void Sync(bool desired);
  }
}
