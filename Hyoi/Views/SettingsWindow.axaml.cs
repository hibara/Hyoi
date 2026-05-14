using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Hyoi.Models;

namespace Hyoi.Views
{
  /// <summary>
  /// 設定ダイアログ。Windows 11 設定アプリ風の左ナビ + 右コンテンツ構成。
  /// 各コントロールは Loaded 時に App から現在値を読み込み、
  /// 変更時はその場で AppSettings に書き戻し＋永続化する（即時反映）。
  /// 依存サービスは Application.Current を App にキャストして取り出す
  /// （プロジェクト方針：DI コンテナを使わず手動 wiring）。
  /// </summary>
  public partial class SettingsWindow : Window
  {
    /// <summary>
    /// 初期値の流し込み中に IsCheckedChanged が発火しても保存処理を走らせないためのガード。
    /// </summary>
    private bool _suppressEvents;

    public SettingsWindow()
    {
      InitializeComponent();
      Loaded += OnLoaded;
    }

    private void OnLoaded(object? sender, RoutedEventArgs e)
    {
      var app = Application.Current as App;
      if (app is null)
        return;

      _suppressEvents = true;
      try
      {
        RunAtLoginCheck.IsChecked = app.Settings.RunAtLogin;
        ShowTrayIconCheck.IsChecked = app.Settings.ShowTrayIcon;
        GroupMultipleFilesCheck.IsChecked = app.Settings.GroupMultipleFiles;
        // ThemeMode enum の整数値（Default=0, Light=1, Dark=2）を SelectedIndex にそのまま使う。
        // 並びを変える場合は SettingsWindow.axaml の ComboBoxItem 順序も合わせて更新すること。
        ThemeCombo.SelectedIndex = (int)app.Settings.Theme;
        // BehaviorMode enum の整数値を SelectedIndex に直結。
        // 0=SnapOnDragStart, 1=SnapOnProximity, 2=FollowCursor。
        // 範囲外（永続化値が壊れている等）は安全側で 0 にフォールバック。
        var behaviorIdx = (int)app.Settings.Behavior;
        ShelfTimingCombo.SelectedIndex = (behaviorIdx >= 0 && behaviorIdx <= 2) ? behaviorIdx : 0;
        UpdateBehaviorPreview(ShelfTimingCombo.SelectedIndex);

        // 左ナビは「全般」既定。SectionChanged が走るが _suppressEvents で抑止される。
        SectionList.SelectedIndex = 0;
        UpdateSectionVisibility(0);
      }
      finally
      {
        _suppressEvents = false;
      }
    }

    /// <summary>
    /// 左ナビの選択に応じて右ペインの 3 パネルを切替。
    /// </summary>
    private void OnSectionChanged(object? sender, SelectionChangedEventArgs e)
    {
      var idx = SectionList.SelectedIndex;
      if (idx < 0)
        return;
      UpdateSectionVisibility(idx);
    }

    private void UpdateSectionVisibility(int idx)
    {
      // 0=全般, 1=振る舞い, 2=外観。順序は ListBoxItem の並びと一致。
      GeneralPanel.IsVisible = idx == 0;
      BehaviorPanel.IsVisible = idx == 1;
      AppearancePanel.IsVisible = idx == 2;
    }

    /// <summary>
    /// 振る舞いモードに対応するプレビュー APNG を選択。
    /// 3 枚の Image を IsVisible で切替する方針（XAML 側でロード済みなので切替コストは無い）。
    /// </summary>
    private void UpdateBehaviorPreview(int idx)
    {
      // 0=SnapOnDragStart → DragStart.apng
      // 1=SnapOnProximity → NearShelf.apng
      // 2=FollowCursor    → CursorPos.apng
      PreviewDragStart.IsVisible = idx == 0;
      PreviewNearShelf.IsVisible = idx == 1;
      PreviewCursorPos.IsVisible = idx == 2;
    }

    private void OnRunAtLoginChanged(object? sender, RoutedEventArgs e)
    {
      if (_suppressEvents)
        return;
      var app = Application.Current as App;
      if (app is null)
        return;

      var on = RunAtLoginCheck.IsChecked == true;
      app.Settings.RunAtLogin = on;
      app.StartupService.Sync(on);
      app.SettingsService.Save(app.Settings);
    }

    private void OnShowTrayIconChanged(object? sender, RoutedEventArgs e)
    {
      if (_suppressEvents)
        return;
      var app = Application.Current as App;
      if (app is null)
        return;

      var on = ShowTrayIconCheck.IsChecked == true;
      app.Settings.ShowTrayIcon = on;
      app.ApplyTrayMode(on);
      app.SettingsService.Save(app.Settings);
    }

    private void OnGroupMultipleFilesChanged(object? sender, RoutedEventArgs e)
    {
      if (_suppressEvents)
        return;
      var app = Application.Current as App;
      if (app is null)
        return;

      app.Settings.GroupMultipleFiles = GroupMultipleFilesCheck.IsChecked == true;
      app.SettingsService.Save(app.Settings);
    }

    private void OnShelfTimingChanged(object? sender, SelectionChangedEventArgs e)
    {
      // プレビュー切替は _suppressEvents 中でも反映させたい（初期表示時の Image 同期のため）。
      var idx = ShelfTimingCombo.SelectedIndex;
      if (idx < 0 || idx > 2)
        return;
      UpdateBehaviorPreview(idx);

      if (_suppressEvents)
        return;
      var app = Application.Current as App;
      if (app is null)
        return;

      var mode = (BehaviorMode)idx;
      app.Settings.Behavior = mode;
      app.ApplyBehavior(mode);
      app.SettingsService.Save(app.Settings);
    }

    private void OnThemeChanged(object? sender, SelectionChangedEventArgs e)
    {
      if (_suppressEvents)
        return;
      var app = Application.Current as App;
      if (app is null)
        return;

      // 範囲外（-1：未選択）に振れた場合は何もしない
      var idx = ThemeCombo.SelectedIndex;
      if (idx < 0 || idx > 2)
        return;

      var mode = (ThemeMode)idx;
      app.Settings.Theme = mode;
      app.ApplyTheme(mode);
      app.SettingsService.Save(app.Settings);
    }

    private void OnCloseClicked(object? sender, RoutedEventArgs e)
    {
      Close();
    }
  }
}
