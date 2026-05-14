using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.IO;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using CommunityToolkit.Mvvm.ComponentModel;
using Hyoi.Models;
using Hyoi.Services;

namespace Hyoi.ViewModels
{
  public partial class MainWindowViewModel : ViewModelBase
  {
    private readonly IShellIconService? _iconService;
    private readonly IShelfStorageService? _storageService;
    private readonly UrlShortcutCacheService? _urlCacheService;
    private bool _isLoading;

    /// <summary>シェルフに表示される項目のコレクション。</summary>
    public ObservableCollection<ShelfItem> Items { get; } = new();

    /// <summary>
    /// 現在のドック向きが横長（Top/Bottom）か。
    /// ItemsControl のレイアウト・スクロール方向を切り替えるために使う。
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ItemsOrientation))]
    [NotifyPropertyChangedFor(nameof(HorizontalScroll))]
    [NotifyPropertyChangedFor(nameof(VerticalScroll))]
    public partial bool IsHorizontal { get; set; }

    /// <summary>ItemsControl の StackPanel.Orientation。</summary>
    public Orientation ItemsOrientation => IsHorizontal ? Orientation.Horizontal : Orientation.Vertical;

    /// <summary>ScrollViewer.HorizontalScrollBarVisibility。</summary>
    public ScrollBarVisibility HorizontalScroll => IsHorizontal ? ScrollBarVisibility.Auto : ScrollBarVisibility.Disabled;

    /// <summary>ScrollViewer.VerticalScrollBarVisibility。</summary>
    public ScrollBarVisibility VerticalScroll => IsHorizontal ? ScrollBarVisibility.Disabled : ScrollBarVisibility.Auto;

    /// <summary>
    /// デザイナー用の引数なしコンストラクタ。
    /// 実行時は <see cref="MainWindowViewModel(IShellIconService, IShelfStorageService)"/> を使う。
    /// </summary>
    public MainWindowViewModel()
    {
    }

    public MainWindowViewModel(
      IShellIconService iconService,
      IShelfStorageService storageService,
      UrlShortcutCacheService urlCacheService)
    {
      _iconService = iconService;
      _storageService = storageService;
      _urlCacheService = urlCacheService;

      LoadFromStorage();

      // 項目変更時に自動保存（追加・削除・並び替えなど）
      Items.CollectionChanged += OnItemsChanged;
    }

    private void LoadFromStorage()
    {
      if (_storageService is null)
        return;

      _isLoading = true;
      try
      {
        var saved = _storageService.Load();
        foreach (var item in saved)
        {
          // アイコンは永続化されないので、ロード時に再取得
          item.Icon = _iconService?.GetIcon(item.Path);
          Items.Add(item);
        }
      }
      finally
      {
        _isLoading = false;
      }
    }

    private void OnItemsChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
      // ロード中の Add イベントでは保存しない（無駄な書き込みを避ける）
      if (_isLoading)
        return;

      // IsManagedTemp 項目（URL ショートカット等、Hyoi が実体化したファイル）が
      // シェルフから外れたタイミングで実体ファイルを掃除する。
      // 取り出しドラッグ後・× ボタン削除・並び替えに伴う一時的な Remove のいずれも
      // 通るが、並び替えは Move イベントなので OldItems は来ない（実害なし）。
      if (e.OldItems is not null)
      {
        foreach (var obj in e.OldItems)
        {
          if (obj is not ShelfItem item)
            continue;
          if (!item.IsManagedTemp)
            continue;
          foreach (var p in item.Paths)
          {
            try
            {
              if (File.Exists(p))
                File.Delete(p);
            }
            catch
            {
              // ロック中・権限不足などは諦める（次回起動時の手動掃除に委ねる）
            }
          }
        }
      }

      _storageService?.Save(Items);
    }

    /// <summary>
    /// 単一ファイルパスをシェルフに追加する。
    /// 既に同じパスの単一項目が登録されていればスキップする（重複追加防止）。
    /// グループ項目の中身とは突き合わせない（グループは独立した塊として扱う）。
    /// </summary>
    public void AddFile(string fullPath)
    {
      foreach (var existing in Items)
      {
        if (existing.IsGroup)
          continue;
        if (string.Equals(existing.Path, fullPath, StringComparison.OrdinalIgnoreCase))
          return;
      }

      var item = new ShelfItem
      {
        Paths = new List<string> { fullPath },
        DisplayName = Path.GetFileName(fullPath),
        Icon = _iconService?.GetIcon(fullPath),
      };

      Items.Add(item);
    }

    /// <summary>
    /// 複数ファイルをまとめて 1 つのグループ項目としてシェルフに追加する。
    /// 1 件しか実質残らない場合（重複除去後）は通常の単一項目として追加する。
    /// </summary>
    public void AddFiles(IList<string> paths)
    {
      if (paths.Count == 0)
        return;

      // 入力内の重複は除去（同じパスが二度入ったドロップを防ぐ）。
      var unique = new List<string>();
      var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
      foreach (var p in paths)
      {
        if (string.IsNullOrEmpty(p))
          continue;
        if (seen.Add(p))
          unique.Add(p);
      }

      if (unique.Count == 0)
        return;
      if (unique.Count == 1)
      {
        AddFile(unique[0]);
        return;
      }

      var item = new ShelfItem
      {
        Paths = unique,
        DisplayName = Path.GetFileName(unique[0]),
        Icon = _iconService?.GetIcon(unique[0]),
      };
      Items.Add(item);
    }

    /// <summary>
    /// 複数ファイルを「グループ化せず」1 ファイル 1 項目で並べる。
    /// 設定「複数のファイルをスタックにまとめる」が OFF のときのドロップ経路。
    /// 既存の単一項目との重複は AddFile 側で除去される。
    /// </summary>
    public void AddFilesIndividually(IList<string> paths)
    {
      foreach (var p in paths)
      {
        if (string.IsNullOrEmpty(p))
          continue;
        AddFile(p);
      }
    }

    /// <summary>
    /// ブラウザ URL バー等から URL がドロップされたときの追加経路。
    /// %LocalAppData%\Hyoi\UrlCache\ に `.url` を実体化し、そのパスを ShelfItem として登録する。
    /// 同一 URL は決定的に同じファイル名になるので、既存パスとの照合で重複追加が自然に弾かれる。
    /// IsManagedTemp=true を付けるため、シェルフから外れたら実体ファイルも掃除される。
    /// </summary>
    public void AddUrl(string url)
    {
      if (_urlCacheService is null)
        return;

      var path = _urlCacheService.CreateShortcut(url);
      if (string.IsNullOrEmpty(path))
        return;

      // 既存と同一パス（＝同一 URL）ならスキップ
      foreach (var existing in Items)
      {
        if (existing.IsGroup)
          continue;
        if (string.Equals(existing.Path, path, StringComparison.OrdinalIgnoreCase))
          return;
      }

      var item = new ShelfItem
      {
        Paths = new List<string> { path },
        DisplayName = UrlShortcutCacheService.BuildDisplayName(url),
        Icon = _iconService?.GetIcon(path),
        IsManagedTemp = true,
      };
      Items.Add(item);
    }
  }
}
