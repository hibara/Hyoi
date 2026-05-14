# Hyoi ロードマップ

延期された機能、既知の制限、将来の拡張ポイントの記録。

**実装の検討（採用方針・優先度）はそれぞれのタイミングで行う**ため、ここでは「何があるか」だけ記録します。

---

## 実装済み

### Bottom 辺へのスナップ（タスクバー追随付き）

- **ステータス**：実装済み
- **何**：シェルフが画面下端にスナップ。タスクバー自動非表示モードのときは、タスクバーの出入りに合わせてシェルフも連動する
- **実装**：`Win32TaskbarStateService` で `SHAppBarMessage`（`ABM_GETSTATE` / `ABM_GETTASKBARPOS`）を呼び、Bottom スナップ中だけ 500ms ポーリングで状態変化を検出 → スライドアニメで追随。AppBar フル登録（`ABM_NEW`）はしない軽量実装

### Top/Bottom スナップ時の横長レイアウト

- **ステータス**：実装済み
- **何**：上端／下端にドックしたとき、シェルフを横長レイアウト（320×120、アイコンが横並び）にする
- **実装**：`ShelfDockService.ApplyOrientationFor` で辺に応じてウィンドウサイズを書き換え、`OrientationChanged` を発火。`MainWindowViewModel.IsHorizontal` が `StackPanel.Orientation` とスクロールバー方向に伝搬する

### カーソル位置にシェルフを表示（FollowCursor モード）

- **ステータス**：実装済み
- **何**：画面端ではなくマウスカーソル位置にシェルフを置く振る舞いモード。Yoink 本家の「フローティング」相当
- **実装**：`BehaviorMode.FollowCursor`。`App.OnGlobalDragStarted` で `_dockService.ShowAt(x, y)` を呼んでカーソル近傍に配置。`SuspendSnap=true` でドック側のスナップロジックを抑止する。設定変更時は `App.ApplyBehavior` が即時切替を担当

### 設定 UI（Windows 11 設定アプリ風）

- **ステータス**：実装済み
- **何**：左ナビ（全般 / 振る舞い / 外観）+ 右コンテンツの 2 カラム構成。振る舞いセクションでは 3 モード切替に連動して APNG プレビュー（639×381）が差し替わる
- **実装**：`Views/SettingsWindow.axaml`。APNG 再生は NuGet `AnimatedImage.Avalonia` 2.1.4。プレビューは 3 枚同時装着 + `IsVisible` 切替で再ロードコストを回避

### 外観テーマ切替（Auto / Light / Dark）

- **ステータス**：実装済み
- **何**：システム追従 / ライト / ダークの 3 択。即時反映（再起動不要）
- **実装**：`ThemeMode` enum + `App.ApplyTheme` で `Application.RequestedThemeVariant` を切替。`{DynamicResource ...}` 参照のブラシが ThemeDictionaries の Light/Dark 側に一斉に切り替わる

### 表示言語切替（Auto / 日本語 / English）

- **ステータス**：実装済み
- **何**：トレイメニューの Language サブメニューから選択。AppResources のフォールバックチェーンに依存するため反映には再起動が必要
- **実装**：`LanguageMode` enum + `Program.ConfigureCulture` で `CultureInfo.CurrentUICulture` を確定 → `AppResources` 静的初期化に流れる。切替時は確認ダイアログ → 自プロセス再起動

### 起動時自動実行（ログイン時起動）

- **ステータス**：実装済み
- **何**：「ログイン時に Hyoi を起動」スイッチ。設定 UI から ON/OFF
- **実装**：`WindowsStartupRegistrationService` が `HKCU\Software\Microsoft\Windows\CurrentVersion\Run` を読み書き。設定保存値と OS 実状態を `Sync` で揃える

### 二重起動防止 + 後発インスタンスから先客を表示

- **ステータス**：実装済み
- **何**：exe を再度起動したとき先客のシェルフがスライドインする。Yoink と同様の挙動
- **実装**：`Program.Main` で Named Mutex 取得 → 取得失敗時は Named Pipe で先客に `Show()` を依頼して終了。`SingleInstanceSignalService` 参照

### URL ドロップ受信（方針 A：`.url` 実体化）

- **ステータス**：実装済み
- **何**：ブラウザ URL バーからの URL 文字列ドロップを `.url` ファイル化してシェルフに保持
- **実装**：`UrlShortcutCacheService`（`%LocalAppData%\Hyoi\UrlCache\`）。`ShelfItem.IsManagedTemp=true` 付きで管理され、シェルフから外れたら実体ファイルも削除。詳細は [ISSUES.md](ISSUES.md) の「URL ドロップ受信の制約」参照

### インストーラ整備

- **ステータス**：実装済み
- **何**：InnoSetup 製インストーラー。64bit モード強制、起動中アプリの自動クローズ（Restart Manager 連携）、旧 32bit 版からの自動移行に対応
- **実装**：`_installer/Hyoi.iss`。`[Code]` の `InitializeSetup` で `HKLM32` 配下の旧 Uninstall エントリを検知し、見つかれば旧アンインストーラーを silent 実行してから本体インストールへ進む

---

## 延期された機能

### サムネイル取得の非同期化

- **ステータス**：未着手
- **何**：`Win32ShellIconService.GetIcon` を同期的に呼んでいるため、起動時に大量項目があると体感遅延が発生する可能性がある
- **延期理由**：通常使用範囲では問題が表面化していない
- **メモ**：シェルフが数百項目になる場合は要対応

### 複数ファイル一括ドラッグ送信

- **ステータス**：未着手
- **何**：シェルフの複数項目を選択して一括で Explorer 等にドラッグ
- **延期理由**：UI（複数選択）と DragDrop の `IStorageItem[]` 構築の両方を整備する必要がある

### App Bar フル登録（`ABM_NEW`）

- **ステータス**：未着手
- **何**：`SHAppBarMessage(ABM_NEW / ABM_SETPOS)` でシェルフを Windows AppBar として登録し、最大化されたウィンドウからも領域を予約させる
- **延期理由**：軽量版（`ABM_GETSTATE` / `ABM_GETTASKBARPOS` ポーリング）で Bottom + 自動非表示連動は成立しているため。フル登録は状態機械（`ABN_FULLSCREENAPP` 等のコールバック処理）の実装コストが高い

### スナップ完了検出の厳密化

- **ステータス**：未着手
- **何**：現在は `Window.PositionChanged` の 300ms デバウンスでドラッグ終了を検出。Win32 `WM_EXITSIZEMOVE` をフックすればより厳密に
- **延期理由**：ウィンドウサブクラス化の実装コスト。デバウンスで実用上問題なし

### 仮想ファイル経路での URL 受信

- **ステータス**：未着手
- **何**：現状の URL ドロップは `DataFormats.Text` 経由でホスト名ベースの `.url` 名を付けている。Yoink 本家のように「ブラウザのページタイトルをファイル名にする」には `CFSTR_FILEDESCRIPTORW` / `CFSTR_FILECONTENTS`（仮想ファイル）受信が必要
- **延期理由**：Avalonia 11 の `IDataObject` 経由では仮想ファイルが読めず、Win32 `IDataObject` 直叩きを書く必要がある

---

## 既知の挙動・制限

### アニメ中の再ドラッグでジャンプ

- **何**：スナップアニメ（200ms）中にユーザーがヘッダーを掴むと、アニメと OS ドラッグが競合してウィンドウがジャンプ気味に動く
- **影響**：軽微。多くのユーザーは気づかない
- **回避策**：必要なら `OnHeaderPointerPressed` 時に `_animTimer.Stop()` を呼んで現在位置で打ち切る、など

### マルチモニタの境界またぎ

- **何**：ウィンドウが複数モニタの境界をまたいでいる瞬間、`Screens.ScreenFromWindow` が返すモニタが曖昧
- **影響**：境界またぎでドロップしたときのスナップ先モニタが意図と違う可能性
- **回避策**：`ScreenFromPoint(centerOfWindow)` への変更を検討

### OLE ドラッグ確定までの 200ms 待機

- **何**：`Win32DragWatcherService` は 200ms 以内に `IDropTarget::DragEnter` が来なければ「ドラッグじゃない」と判定して撤収する
- **影響**：ユーザーが超高速で（200ms 未満で）ドラッグして離した場合、検知に失敗する可能性
- **回避策**：実用上は人間の反射速度的にほぼ起きない

### アニメ中の Top ↔ 反対側スナップ時の経路

- **何**：左端から上端へスナップさせるとき、アニメは現在位置から目標位置への直線補間で動く。視覚的には L 字でなく斜めに動く
- **影響**：見た目が少し不自然な瞬間がある
- **回避策**：必要ならアニメを 2 段階（一旦中央 → 目的辺）にする

---

## 将来の拡張アイデア（未整理）

整理されていない、思いつきレベルのもの。

- ホットキーでのシェルフ表示・非表示
- シェルフ内アイテムの並び替え（ドラッグ＆ドロップ）
- アイテムのお気に入り機能（消えにくくする）
- 複数のシェルフを切り替える「タブ」機能
- アクセシビリティ対応（スクリーンリーダー対応・キーボード操作）
- シェルフ項目への名前付けタグ
- ファイルプレビュー（画像・テキスト）

---

## 関連ドキュメント

- **[../CLAUDE.md](../CLAUDE.md)** — プロジェクトのコンテキスト・規約・現状アーキテクチャ
- **[ARCHITECTURE.md](ARCHITECTURE.md)** — 設計判断の詳細・シーケンス図
