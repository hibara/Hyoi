using System;
using System.Collections.Generic;
using System.IO;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Avalonia.VisualTree;
using Hyoi.Models;
using Hyoi.ViewModels;

namespace Hyoi.Views
{
  public partial class MainWindow : Window
  {
    // ドラッグ開始判定用
    private const double DragThreshold = 4.0;
    private Point? _dragStartPoint;
    private ShelfItem? _dragSourceItem;
    private bool _isDragging;

    public MainWindow()
    {
      InitializeComponent();
#if DEBUG
      this.AttachDevTools();
#endif

      // ドラッグ＆ドロップ関連のイベント登録（受信側）
      AddHandler(DragDrop.DragEnterEvent, OnDragEnter);
      AddHandler(DragDrop.DragLeaveEvent, OnDragLeave);
      AddHandler(DragDrop.DropEvent, OnDrop);

      // 横向きシェルフ時の「縦ホイール → 横スクロール」変換。
      // ScrollViewer の class handler より先に走らせるため Tunnel で購読する。
      // Bubble だと ScrollViewer 側が先に消化してしまい上書きが効かない。
      AddHandler(PointerWheelChangedEvent, OnPreviewPointerWheel, RoutingStrategies.Tunnel);
    }

    /// <summary>
    /// 横向き（Top/Bottom スナップ）時のみ、縦ホイール delta を横方向 Offset に変換する。
    /// 縦向きのときは何もしない（既定の縦スクロールに任せる）。
    /// </summary>
    private void OnPreviewPointerWheel(object? sender, PointerWheelEventArgs e)
    {
      if (DataContext is not MainWindowViewModel vm)
        return;
      if (!vm.IsHorizontal)
        return;
      if (ItemsScroller is null)
        return;

      // 1 ノッチあたりのスクロール量。アイコン 1 個ぶん（Image48 + Margin 等）に近づけてある。
      const double stepPerNotch = 60.0;
      var dx = -e.Delta.Y * stepPerNotch;
      if (dx == 0)
        return;

      var maxX = Math.Max(0, ItemsScroller.Extent.Width - ItemsScroller.Viewport.Width);
      if (maxX <= 0)
        return;

      var newX = Math.Clamp(ItemsScroller.Offset.X + dx, 0, maxX);
      if (Math.Abs(newX - ItemsScroller.Offset.X) < 0.01)
        return;

      ItemsScroller.Offset = new Vector(newX, ItemsScroller.Offset.Y);
      e.Handled = true;
    }

    private void OnHeaderPointerPressed(object? sender, PointerPressedEventArgs e)
    {
      // DropZone 全体でウィンドウ移動を受けるが、以下は素通しさせる：
      //   ・ボタン（✕／removeBtn）→ クリックを通す
      //   ・shelfItem の Border → 各項目自身が OLE ドラッグの起点となるため
      //     （BeginMoveDrag するとファイル送出ができなくなる）
      // ScrollBar の Thumb 等は自前で PointerPressed を処理してバブリングを止めるため
      // 明示的なガードは不要。
      if (e.Source is not Control source)
        return;

      if (source.FindAncestorOfType<Button>(true) is not null)
        return;

      var nearestBorder = source.FindAncestorOfType<Border>(true);
      if (nearestBorder is not null && nearestBorder.Classes.Contains("shelfItem"))
        return;

      if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
      {
        BeginMoveDrag(e);
      }
    }
    
    private void OnCloseButtonClicked(object? sender, RoutedEventArgs e)
    {
      // ウィンドウを閉じる操作と同じく、非表示化される
      // （App.axaml.cs の Closing ハンドラで Cancel + Hide される）
      Close();
    }

    // ---- メニューフライアウトの各項目 ----
    // 同じ項目はトレイの NativeMenu 側にもあり（App.axaml.cs）、
    // 振る舞いが食い違わないよう注意して両側で同じ動作にする。

    private void OnMenuHideClicked(object? sender, RoutedEventArgs e)
    {
      // ✕ ボタンと同じ：ピン留め中でも強制で隠す（OnMainWindowClosing 経由）
      Close();
    }

    private async void OnMenuAboutClicked(object? sender, RoutedEventArgs e)
    {
      var dialog = new AboutWindow();
      await dialog.ShowDialog(this);
      ResetDragState();
    }

    private async void OnMenuPreferencesClicked(object? sender, RoutedEventArgs e)
    {
      var dialog = new SettingsWindow();
      await dialog.ShowDialog(this);
      ResetDragState();
    }

    private void OnMenuExitClicked(object? sender, RoutedEventArgs e)
    {
      // App 側の終了処理に委譲。トレイ「終了」と同じ経路を通す。
      if (Application.Current is App app)
        app.RequestExit();
    }

    private async void OnMenuClearShelfClicked(object? sender, RoutedEventArgs e)
    {
      // 実処理は App 側に集約（トレイメニューと完全に同じフローを通す）。
      if (Application.Current is App app)
        await app.ClearShelfWithConfirmAsync();
      ResetDragState();
    }

    private void OnRemoveItemClicked(object? sender, RoutedEventArgs e)
    {
      // 親 Border の DataContext からどの項目かを特定
      if (sender is not Button button)
        return;
      if (button.DataContext is not ShelfItem item)
        return;
      if (DataContext is not MainWindowViewModel vm)
        return;

      vm.Items.Remove(item);

      // ボタンクリックがドラッグ開始扱いにならないよう状態をリセット
      ResetDragState();
      e.Handled = true;
    }

    // ---- 受信（Explorer → シェルフ） ----

    private void OnDragEnter(object? sender, DragEventArgs e)
    {
      // ファイルドロップ（Explorer 等）に加え、ブラウザ URL バーからのドラッグ
      // （CF_UNICODETEXT / DataFormats.Text）も受け付ける。
      // テキストが URL かどうかは確定できないので、ここではエフェクトだけ Copy にしておき、
      // 実際に URL として解釈可能かは OnDrop 時に判定する（URL でなければ単に無視）。
      if (e.Data.Contains(DataFormats.Files) || e.Data.Contains(DataFormats.Text))
      {
        e.DragEffects = DragDropEffects.Copy;
        DropZone.Classes.Add("dragging");
      }
      else
      {
        e.DragEffects = DragDropEffects.None;
      }
    }

    private void OnDragLeave(object? sender, DragEventArgs e)
    {
      DropZone.Classes.Remove("dragging");
    }

    private void OnDrop(object? sender, DragEventArgs e)
    {
      DropZone.Classes.Remove("dragging");

      if (DataContext is not MainWindowViewModel vm)
        return;

      // ファイルが含まれていればファイル経路を優先（ブラウザによっては .url 仮想ファイルと
      // CF_UNICODETEXT を同時提供することもあるが、Avalonia は前者を読めないので
      // 結果的にここを通るのは Explorer 由来の実ファイル）。
      // ファイルが無く、テキストが URL であれば URL 経路にフォールバック。
      if (!e.Data.Contains(DataFormats.Files))
      {
        if (e.Data.Contains(DataFormats.Text))
        {
          var text = e.Data.GetText();
          var url = Hyoi.Services.UrlShortcutCacheService.ExtractFirstUrl(text);
          if (!string.IsNullOrEmpty(url))
            vm.AddUrl(url);
        }
        return;
      }

      var files = e.Data.GetFiles();
      if (files is null)
        return;

      // 1 度のドロップで複数ファイルが来たときは「グループ項目」として 1 つにまとめる。
      // 単一ならそのまま AddFile。
      var paths = new List<string>();
      foreach (var file in files)
      {
        var path = file.Path.LocalPath;
        if (!string.IsNullOrEmpty(path))
          paths.Add(path);
      }

      if (paths.Count == 0)
        return;
      if (paths.Count == 1)
      {
        vm.AddFile(paths[0]);
        return;
      }

      // 複数ドロップ：設定 GroupMultipleFiles で挙動切替。
      // 既定は ON（スタックにまとめる）。OFF なら個別項目として並べる。
      var groupEnabled = (Application.Current as App)?.Settings.GroupMultipleFiles ?? true;
      if (groupEnabled)
        vm.AddFiles(paths);
      else
        vm.AddFilesIndividually(paths);
    }

    // ---- 送信（シェルフ → Explorer） ----

    private void OnItemPointerPressed(object? sender, PointerPressedEventArgs e)
    {
      if (sender is not Border border)
        return;
      if (border.DataContext is not ShelfItem item)
        return;
      if (!e.GetCurrentPoint(border).Properties.IsLeftButtonPressed)
        return;

      _dragStartPoint = e.GetPosition(this);
      _dragSourceItem = item;
      _isDragging = false;
    }

    private async void OnItemPointerMoved(object? sender, PointerEventArgs e)
    {
      if (_isDragging || _dragStartPoint is null || _dragSourceItem is null)
        return;
      if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        return;

      var current = e.GetPosition(this);
      var delta = current - _dragStartPoint.Value;
      if (Math.Abs(delta.X) < DragThreshold && Math.Abs(delta.Y) < DragThreshold)
        return;

      _isDragging = true;

      var sourceItem = _dragSourceItem;

      // グループ項目なら全パスを IStorageItem 配列にまとめて送出する。
      // 既に消えているファイルは黙ってスキップ（残りのファイルだけで送る）。
      var storageItems = new List<IStorageItem>();
      foreach (var path in sourceItem.Paths)
      {
        if (!File.Exists(path) && !Directory.Exists(path))
          continue;

        var storageFile = await StorageProvider.TryGetFileFromPathAsync(path);
        if (storageFile is not null)
        {
          storageItems.Add(storageFile);
          continue;
        }

        var storageFolder = await StorageProvider.TryGetFolderFromPathAsync(path);
        if (storageFolder is not null)
          storageItems.Add(storageFolder);
      }

      if (storageItems.Count == 0)
      {
        ResetDragState();
        return;
      }

      var dataObject = new DataObject();
      dataObject.Set(DataFormats.Files, storageItems.ToArray());

      var result = await DragDrop.DoDragDrop(
          e,
          dataObject,
          DragDropEffects.Copy | DragDropEffects.Move | DragDropEffects.Link);

      // ドラッグが正常完了したら（Esc キャンセル以外なら）シェルフから削除する。
      // 同一フォルダへのドロップは Move 扱いだが Explorer 側で「同じ場所」と判定される
      // ケースがあり、その場合も含めて「とにかく取り出された」とみなして削除する。
      // Yoink 本家もこの挙動。グループ項目の場合は項目（複数ファイル分まとめて）を削除する。
      if (result != DragDropEffects.None && DataContext is MainWindowViewModel vm)
      {
        vm.Items.Remove(sourceItem);
      }

      ResetDragState();
    }

    private void OnItemPointerReleased(object? sender, PointerReleasedEventArgs e)
    {
      ResetDragState();
    }

    private void ResetDragState()
    {
      _dragStartPoint = null;
      _dragSourceItem = null;
      _isDragging = false;
    }

    // ---- Language サブメニュー ----
    // ヘッダー "Language" は日英共通リテラル。3 項目（Auto / 日本語 / English）は
    // Tag に LanguageMode の名前 ("Auto"/"Japanese"/"English") を持たせて識別する。

    /// <summary>
    /// Language サブメニューが開かれるたびに、現在の AppSettings.Language に合わせて
    /// 各項目の IsChecked を確定させる。XAML 既定は全 false のため毎回ここで設定する。
    /// </summary>
    private void OnShelfLanguageMenuOpened(object? sender, RoutedEventArgs e)
    {
      if (sender is not MenuItem parent)
        return;
      var current = (Application.Current as App)?.Settings.Language ?? LanguageMode.Auto;
      foreach (var child in parent.Items)
      {
        if (child is not MenuItem mi)
          continue;
        if (mi.Tag is not string tag)
          continue;
        if (Enum.TryParse<LanguageMode>(tag, out var mode))
          mi.IsChecked = (mode == current);
      }
    }

    /// <summary>
    /// Language の 3 項目共通の Click ハンドラ。Tag の文字列を LanguageMode に変換し、
    /// App 側の共通フローへ委譲する（再起動確認ダイアログ → 再起動）。
    /// ToggleType=Radio がフライアウト内の兄弟を自動制御してくれない場合があるため、
    /// 委譲前に IsChecked を兄弟含めて自前で確定させて視覚を揃える。
    /// </summary>
    private async void OnMenuLanguageClicked(object? sender, RoutedEventArgs e)
    {
      if (sender is not MenuItem item)
        return;
      if (item.Tag is not string tag)
        return;
      if (!Enum.TryParse<LanguageMode>(tag, out var mode))
        return;

      // ToggleType=Radio の自動 IsChecked 反転を打ち消し、兄弟も含めて自前で確定。
      if (item.Parent is MenuItem parent)
      {
        foreach (var sib in parent.Items)
        {
          if (sib is not MenuItem siblingItem)
            continue;
          if (siblingItem.Tag is not string sibTag)
            continue;
          if (Enum.TryParse<LanguageMode>(sibTag, out var sibMode))
            siblingItem.IsChecked = (sibMode == mode);
        }
      }

      if (Application.Current is App app)
        await app.OnLanguageSelectedAsync(mode);
    }
  }
}