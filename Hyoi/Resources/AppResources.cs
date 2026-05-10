using System.Globalization;
using System.Resources;

namespace Hyoi.Resources
{
  /// <summary>
  /// アプリ内の表示文字列を提供する静的アクセサ。
  /// 既定 (英語) は <c>AppResources.resx</c>、日本語は <c>AppResources.ja.resx</c>。
  /// 文字列の解決は <see cref="ResourceManager"/> に任せ、
  /// <see cref="CultureInfo.CurrentUICulture"/> からフォールバックチェーンが走る。
  ///
  /// XAML からは <c>{x:Static res:AppResources.MenuHide}</c> のように参照する。
  /// 文字列は静的コンストラクタで一度だけ取得して読み取り専用プロパティへ詰める設計。
  /// 言語の切替えはアプリ再起動時のみ反映される（実用上 OS 言語に追従するだけで十分なため）。
  /// 起動シーケンスの注意：CurrentUICulture を設定してからこのクラスに最初に触れること
  /// （= Program.Main で Culture を確定させたあと XAML が読み込まれる流れにする）。
  /// </summary>
  public static class AppResources
  {
    private static readonly ResourceManager _rm =
      new("Hyoi.Resources.AppResources", typeof(AppResources).Assembly);

    static AppResources()
    {
      var ci = CultureInfo.CurrentUICulture;

      MenuHide = Get(nameof(MenuHide), ci);
      MenuAbout = Get(nameof(MenuAbout), ci);
      MenuPreferences = Get(nameof(MenuPreferences), ci);
      MenuExit = Get(nameof(MenuExit), ci);

      TooltipHideShelf = Get(nameof(TooltipHideShelf), ci);
      TooltipRemoveItem = Get(nameof(TooltipRemoveItem), ci);
      TooltipMenu = Get(nameof(TooltipMenu), ci);

      PlaceholderDropHere = Get(nameof(PlaceholderDropHere), ci);

      AboutTitle = Get(nameof(AboutTitle), ci);
      AboutTagline = Get(nameof(AboutTagline), ci);
      AboutVersionPrefix = Get(nameof(AboutVersionPrefix), ci);
      ButtonOk = Get(nameof(ButtonOk), ci);

      SettingsTitle = Get(nameof(SettingsTitle), ci);
      SettingsHeading = Get(nameof(SettingsHeading), ci);
      SettingsPlaceholder = Get(nameof(SettingsPlaceholder), ci);
      ButtonClose = Get(nameof(ButtonClose), ci);

      SettingsSectionGeneral = Get(nameof(SettingsSectionGeneral), ci);
      SettingsRunAtLogin = Get(nameof(SettingsRunAtLogin), ci);
      SettingsShowTrayIcon = Get(nameof(SettingsShowTrayIcon), ci);
      SettingsShowTrayIconNote = Get(nameof(SettingsShowTrayIconNote), ci);

      SettingsSectionBehavior = Get(nameof(SettingsSectionBehavior), ci);
      SettingsGroupMultipleFiles = Get(nameof(SettingsGroupMultipleFiles), ci);
      SettingsShelfTiming = Get(nameof(SettingsShelfTiming), ci);
      ShelfTimingOnDragStart = Get(nameof(ShelfTimingOnDragStart), ci);
      ShelfTimingOnProximity = Get(nameof(ShelfTimingOnProximity), ci);
      ShelfTimingFollowCursor = Get(nameof(ShelfTimingFollowCursor), ci);

      MenuClearShelf = Get(nameof(MenuClearShelf), ci);
      ConfirmClearShelfMessage = Get(nameof(ConfirmClearShelfMessage), ci);
      ConfirmClearShelfNote = Get(nameof(ConfirmClearShelfNote), ci);
      ButtonCancel = Get(nameof(ButtonCancel), ci);
      ButtonEmpty = Get(nameof(ButtonEmpty), ci);

      SettingsSectionAppearance = Get(nameof(SettingsSectionAppearance), ci);
      SettingsTheme = Get(nameof(SettingsTheme), ci);
      ThemeAuto = Get(nameof(ThemeAuto), ci);
      ThemeLight = Get(nameof(ThemeLight), ci);
      ThemeDark = Get(nameof(ThemeDark), ci);

      LanguageAuto = Get(nameof(LanguageAuto), ci);
      ConfirmLanguageRestartMessage = Get(nameof(ConfirmLanguageRestartMessage), ci);
      ConfirmLanguageRestartNote = Get(nameof(ConfirmLanguageRestartNote), ci);
      ButtonRestart = Get(nameof(ButtonRestart), ci);
    }

    /// <summary>欠落時はキー名そのものを返す（早期に気付けるようにする）。</summary>
    private static string Get(string key, CultureInfo ci)
      => _rm.GetString(key, ci) ?? key;

    public static string MenuHide { get; }
    public static string MenuAbout { get; }
    public static string MenuPreferences { get; }
    public static string MenuExit { get; }

    public static string TooltipHideShelf { get; }
    public static string TooltipRemoveItem { get; }
    public static string TooltipMenu { get; }

    public static string PlaceholderDropHere { get; }

    public static string AboutTitle { get; }
    public static string AboutTagline { get; }
    public static string AboutVersionPrefix { get; }
    public static string ButtonOk { get; }

    public static string SettingsTitle { get; }
    public static string SettingsHeading { get; }
    public static string SettingsPlaceholder { get; }
    public static string ButtonClose { get; }

    public static string SettingsSectionGeneral { get; }
    public static string SettingsRunAtLogin { get; }
    public static string SettingsShowTrayIcon { get; }
    public static string SettingsShowTrayIconNote { get; }

    public static string SettingsSectionBehavior { get; }
    public static string SettingsGroupMultipleFiles { get; }
    public static string SettingsShelfTiming { get; }
    public static string ShelfTimingOnDragStart { get; }
    public static string ShelfTimingOnProximity { get; }
    public static string ShelfTimingFollowCursor { get; }

    public static string MenuClearShelf { get; }
    public static string ConfirmClearShelfMessage { get; }
    public static string ConfirmClearShelfNote { get; }
    public static string ButtonCancel { get; }
    public static string ButtonEmpty { get; }

    public static string SettingsSectionAppearance { get; }
    public static string SettingsTheme { get; }
    public static string ThemeAuto { get; }
    public static string ThemeLight { get; }
    public static string ThemeDark { get; }

    public static string LanguageAuto { get; }
    public static string ConfirmLanguageRestartMessage { get; }
    public static string ConfirmLanguageRestartNote { get; }
    public static string ButtonRestart { get; }
  }
}
