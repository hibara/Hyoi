using Avalonia.Controls;
using Avalonia.Interactivity;

namespace Hyoi.Views
{
  /// <summary>
  /// Yes/No 二択の確認ダイアログ。<see cref="ShowDialog{T}"/> で bool を返す前提。
  /// 呼び出し側はタイトル・本文・補足・確認ボタン文言を明示する。
  /// </summary>
  public partial class ConfirmWindow : Window
  {
    public ConfirmWindow()
    {
      InitializeComponent();
    }

    /// <summary>
    /// 表示用文言を流し込む。<paramref name="note"/> が空のときは補足行を非表示にする。
    /// </summary>
    public ConfirmWindow(string title, string message, string note, string confirmLabel) : this()
    {
      Title = title;
      MessageText.Text = message;
      NoteText.Text = note;
      NoteText.IsVisible = !string.IsNullOrEmpty(note);
      ConfirmBtn.Content = confirmLabel;
    }

    private void OnConfirmClicked(object? sender, RoutedEventArgs e)
    {
      Close(true);
    }

    private void OnCancelClicked(object? sender, RoutedEventArgs e)
    {
      Close(false);
    }
  }
}
