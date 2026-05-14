# TODO

このファイルは Hyoi プロジェクトの進行中タスクと直近の完了履歴を保持する。
**複数 PC 間で Dropbox 同期されるため、セッション終了前に必ず最新化すること。**

更新時は最終更新日と作業マシンを書き添えると、引き継ぎ時の状況把握が早い。

---

## 進行中

- [ ] （未着手）

## 次にやる

- [ ] （未定）

## 完了（直近 1 か月程度のみここに残す。古いものは [docs/ARCHITECTURE.md](ARCHITECTURE.md) の「過去の試行錯誤」へ集約）

- [x] 2026-05-14 `docs/ROADMAP.md` を整理。完了済みの項目（ダーク/ライト切替、設定 UI、起動時自動実行、二重起動防止、URL ドロップ、インストーラ整備、FollowCursor モード、Bottom スナップ、横長レイアウト）を「実装済み」セクションに集約し、ファイル冒頭に置く構成へ刷新。「クリーンアップ候補」セクションは対象（`IGlobalMouseService` 関連）が既に削除済みのため撤去。「将来の拡張アイデア（未整理）」からも実装済み項目を除去。
- [x] YYYY-MM-DD 例：CLAUDE.md を Dropbox 引き継ぎ運用向けに再構成
- [x] 2026-05-12 Windows シャットダウン妨害問題を修正（`App.OnMainWindowClosing` で `WindowCloseReason.OSShutdown` / `ApplicationShutdown` のときは Cancel しない）。`docs/ISSUES.md` にも落とし穴として追記。
- [x] 2026-05-13 ブラウザ URL バーからの URL ドロップ受信に対応（方針 A：URL 文字列 → `.url` 実体化）。新規 `UrlShortcutCacheService`（`%LocalAppData%\Hyoi\UrlCache\`）、`MainWindowViewModel.AddUrl`、`MainWindow.OnDragEnter/OnDrop` の Text 形式受け入れ、`MainWindowViewModel.OnItemsChanged` への `IsManagedTemp` クリーンアップ追加。送信側（Hyoi → Explorer）は `.url` も既存 `DataFormats.Files` 経路でそのまま落とせる。`docs/ISSUES.md` に注意点を追記。
- [x] 2026-05-14 InnoSetup インストーラーに旧 32bit 版（C:\Program Files (x86)\Hyoi）からの自動移行ロジックを追加。`[Code]` セクションの `InitializeSetup` で `HKLM32` 配下の `<AppId>_is1` を覗き、見つかれば確認ダイアログ → `taskkill /F /IM Hyoi.exe` → 旧アンインストーラーを `/VERYSILENT` 実行、の順で旧版を除去してから本体インストールへ進む。`UsePreviousAppDir=yes` がインストーラーのビットモード切替で機能しない問題への対策。`docs/ISSUES.md` にもメモを追加。
- [x] 2026-05-14 InnoSetup インストーラーを 64bit モード強制に変更。`ArchitecturesAllowed=x64compatible` と `ArchitecturesInstallIn64BitMode=x64compatible` を追加。これで `{autopf}` が `C:\Program Files` に展開されるようになる（旧来は 32bit インストーラーとして動作していたため `Program Files (x86)` に落ちていた）。Hyoi 本体は AnyCPU + WinExe で 64bit Windows 上では 64bit apphost で動くため、これが本来の配置先。既存ユーザーは `UsePreviousAppDir=yes` のため (x86) 配下を維持（混在運用で問題なし、強制移行は非推奨）。
- [x] 2026-05-14 InnoSetup インストーラーの「起動中のアプリを手動で終了」要求を撤去。`AppMutex` を外し、`CloseApplications=yes` + `RestartApplications=no` + `CloseApplicationsFilter=*.exe` に変更。Restart Manager 経由のクローズは `WindowCloseReason.ApplicationShutdown` として届き、`App.OnMainWindowClosing` が素直にプロセス終了させるので協調可能。設定は変更時即時保存のため強制クローズでも未保存ロスは無い。`Program.cs` の `SingleInstanceMutexName` 周りのコメントも AppMutex 撤去に合わせて更新。`docs/ARCHITECTURE.md` に経緯を追記。
- [x] 2026-05-14 ボタンのテキストを全アプリ共通で中央揃えに統一。`App.axaml` の `Application.Styles` に `Style Selector="Button"` で `HorizontalContentAlignment="Center"` を設定。Fluent テーマ既定が Left のため `MinWidth` 指定ボタン（閉じる・OK・キャンセル等）で左寄りに見えていた問題を解消。
- [x] 2026-05-14 設定画面を Windows 11 設定アプリ風のレイアウト（左ナビ + 右コンテンツ、880×580）へ刷新し、「振る舞い」セクションに 3 モード分のプレビュー APNG（639×381）を組み込み。NuGet `AnimatedImage.Avalonia` 2.1.4 を導入。素材は `images/{DragStart,NearShelf,CursorPos}.apng`、`Hyoi.csproj` で `AvaloniaResource` の `Link` 経由で `avares://Hyoi/Assets/*.apng` として参照。プレビュー 3 枚は XAML 側で全てロードし `IsVisible` で切替（タブ間の再ロード/再描画コストを避けるため）。`docs/ARCHITECTURE.md` の「設定画面の構造」節を追記。
- [x] 2026-05-13 二重起動時に既存プロセスのシェルフを `Show()` する機能を実装。新規 `SingleInstanceSignalService`（Named Pipe `Hyoi.SingleInstance.Activate`、ローカル名前空間）。後発側は `Program.Main` で Mutex 取得失敗を検知したら `TrySignalExistingInstance` で 1 バイト送って終了。先客は `App.OnFrameworkInitializationCompleted` でサーバループを起動し、受信時に UI スレッドで `_dockService.Show()`。`desktop.Exit` で Dispose。`IsPinned` の有無に関係なく Show する方針（ユーザーが exe を再起動した動機は「見たい」のため）。

---

## 運用メモ

- 「進行中」は **同時 1〜3 件まで** に抑える。多いと PC 切替時に何から手を付けたか分からなくなる。
- 「次にやる」は順序が意味を持つ。優先度順に並べる。
- 中断時は箇条書きの末尾に「現在ここまで」「次は〇〇から」を書いておくと再開が速い。
