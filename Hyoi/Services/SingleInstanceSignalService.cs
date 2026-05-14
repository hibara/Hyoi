using System;
using System.IO.Pipes;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Threading;

namespace Hyoi.Services
{
  /// <summary>
  /// 二重起動時の「先客に表示要求を送る」用 IPC。Named Pipe による単方向通信。
  /// 先客側は <see cref="StartServer"/> でサーバループを回し、シグナル受信時に
  /// UI スレッドで <c>onActivateRequested</c> を呼ぶ。後発側は静的メソッド
  /// <see cref="TrySignalExistingInstance"/> で 1 バイト書き込むだけで終了する。
  ///
  /// Mutex 取得失敗で「先客がいる」と分かった直後にクライアントから接続するため、
  /// 通常はサーバが起動済み。万一サーバ未起動（先客が起動中の初期化途中など）でも
  /// 接続タイムアウトで素直に諦める設計（ユーザーは少し待って再度起動すればよい）。
  ///
  /// パイプ名にプレフィックスを付けないため、規定の Local 名前空間
  /// (<c>\\.\pipe\Hyoi.SingleInstance.Activate</c>) で同一ユーザーセッション内のみ
  /// 通信可能。アプリ自体が「ユーザー固有」運用なのでこれで十分。
  /// </summary>
  public sealed class SingleInstanceSignalService : IDisposable
  {
    /// <summary>名前付きパイプ名。Mutex 名と同様、アプリ固有の識別子を付ける。</summary>
    private const string PipeName = "Hyoi.SingleInstance.Activate";

    /// <summary>クライアント接続待ちのタイムアウト (ms)。これより長く待つほど価値はない。</summary>
    private const int ClientConnectTimeoutMs = 1000;

    private CancellationTokenSource? _cts;
    private Task? _serverLoop;
    private Action? _onActivate;

    /// <summary>
    /// サーバループを開始する。以後、後発インスタンスからの接続を受けると
    /// UI スレッド上で <paramref name="onActivateRequested"/> が呼ばれる。
    /// 多重呼び出しは無視する（StartServer は実質 1 回想定）。
    /// </summary>
    public void StartServer(Action onActivateRequested)
    {
      if (_serverLoop is not null)
        return;

      _onActivate = onActivateRequested;
      _cts = new CancellationTokenSource();
      _serverLoop = Task.Run(() => RunServerAsync(_cts.Token));
    }

    private async Task RunServerAsync(CancellationToken ct)
    {
      // ループ：接続を 1 件受けて処理 → 即座に次の待機へ。
      // 例外（パイプ破損・接続中の異常切断など）が出ても、ループは継続させる
      // ことで「以後ずっと二重起動シグナルを受け取れない」状態を避ける。
      while (!ct.IsCancellationRequested)
      {
        try
        {
          // PipeDirection.In：受信専用。送信側は WriteByte 1 個だけのプロトコル。
          // MaxNumberOfServerInstances=1：同時 1 接続。
          // PipeOptions.Asynchronous：WaitForConnectionAsync が真の非同期で待機できる。
          using var server = new NamedPipeServerStream(
            pipeName: PipeName,
            direction: PipeDirection.In,
            maxNumberOfServerInstances: 1,
            transmissionMode: PipeTransmissionMode.Byte,
            options: PipeOptions.Asynchronous);

          await server.WaitForConnectionAsync(ct).ConfigureAwait(false);

          // 後発側は 1 バイト書いて切断する。中身は無視（プロトコルは「接続が来たら表示」だけ）。
          // 読み捨ては安全のため少量バッファで実行。
          var buf = new byte[16];
          _ = await server.ReadAsync(buf, 0, buf.Length, ct).ConfigureAwait(false);

          // UI スレッドへマーシャリング。コールバックは _dockService.Show() を叩く想定で、
          // バックグラウンドスレッドから直接触ると Avalonia の Dispatcher 違反になる。
          var cb = _onActivate;
          if (cb is not null)
            Dispatcher.UIThread.Post(cb);
        }
        catch (OperationCanceledException)
        {
          // Dispose 経由のキャンセル。ループを抜ける。
          break;
        }
        catch
        {
          // 一時的な失敗（権限・パイプ破損等）は飲み込み、次のループで再試行する。
          // ビジーループ化を避けるため軽く待つ。
          try { await Task.Delay(200, ct).ConfigureAwait(false); }
          catch (OperationCanceledException) { break; }
        }
      }
    }

    public void Dispose()
    {
      try
      {
        _cts?.Cancel();
      }
      catch
      {
        // 既に dispose 済みなど
      }

      // ループ完了を待つ。サーバが WaitForConnectionAsync に張り付いている場合でも
      // CancellationToken で抜ける。タイムアウトは短めにして終了を阻害しない。
      try
      {
        _serverLoop?.Wait(TimeSpan.FromMilliseconds(500));
      }
      catch
      {
        // ループ側の例外は無視（既にログ相当の処置は不要）
      }

      _cts?.Dispose();
      _cts = null;
      _serverLoop = null;
      _onActivate = null;
    }

    /// <summary>
    /// 既存インスタンスへ「表示してくれ」のシグナルを送る。送信成功で true、
    /// 接続失敗・タイムアウトで false。後発インスタンスの <see cref="Program.Main"/>
    /// から呼ばれ、結果に関係なく即終了する流れ。
    /// </summary>
    public static bool TrySignalExistingInstance()
    {
      try
      {
        using var client = new NamedPipeClientStream(
          serverName: ".",
          pipeName: PipeName,
          direction: PipeDirection.Out);

        client.Connect(ClientConnectTimeoutMs);
        client.WriteByte(1);
        client.Flush();
        return true;
      }
      catch
      {
        // 先客が起動途中／パイプ作成前など。諦めて呼び出し元は終了する。
        return false;
      }
    }
  }
}
