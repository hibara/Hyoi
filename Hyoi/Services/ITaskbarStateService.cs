using Avalonia;
using Hyoi.Models;

namespace Hyoi.Services
{
  /// <summary>
  /// タスクバーの状態（自動非表示モードか・現在の矩形・辺）を取得する。
  /// Bottom スナップ時のシェルフ位置決定で参照する。
  /// </summary>
  public readonly struct TaskbarState
  {
    /// <summary>タスクバーが自動非表示モード（ABS_AUTOHIDE）か。</summary>
    public bool IsAutoHide { get; init; }

    /// <summary>タスクバーの現在矩形（自動非表示で隠れている時は画面外）。</summary>
    public PixelRect Rect { get; init; }

    /// <summary>タスクバーがどの辺にあるか。取得失敗時は null。</summary>
    public DockEdge? Edge { get; init; }

    /// <summary>自動非表示モードで現在隠れているか（Rect が WorkArea 外）。</summary>
    public bool IsHidden { get; init; }
  }

  /// <summary>
  /// タスクバーの状態を取得するサービス。SHAppBarMessage のラッパー。
  /// </summary>
  public interface ITaskbarStateService
  {
    TaskbarState GetState();
  }
}
