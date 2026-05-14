# 既知の課題・落とし穴

このファイルは Hyoi プロジェクトの実装で繰り返し踏みがちな落とし穴と回避策をまとめる。
新たな落とし穴を発見したら追記すること。

設計判断の経緯・なぜそうなっているかの詳細は [docs/ARCHITECTURE.md](ARCHITECTURE.md) を参照。
ここは「触る前に確認すべき罠」だけを箇条書きで列挙する。

---

## `SecurityHardening.Apply()` の呼び出し順序

`Program.Main` で `SecurityHardening.Apply()` を **絶対に最初に呼ぶ**。
Avalonia の初期化が始まると DLL ロードが進むため、それより後では遅すぎる（DLL プリロード攻撃対策が無効化される）。

```csharp
public static void Main(string[] args)
{
  SecurityHardening.Apply();  // 必ず最初！
  BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
}
```

---

## HBITMAP → Avalonia Bitmap の変換でアルファが消える

`System.Drawing.Image.FromHbitmap` を使うとアルファチャンネルが消失する古典的な罠がある。
`Win32ShellIconService` では **`GetDIBits` を直叩き**してこれを回避している。
新規実装でも同様の対応を取ること。HICON 経由（フォールバック）は `Icon.FromHandle` → PNG 経由で済む。

---

## マウスフックコールバックから UI を直接触らない

`WH_MOUSE_LL` のコールバックは OS から呼ばれる（UI スレッドではない）。
UI を触る前に必ず `Dispatcher.UIThread.Post()` でマーシャリングすること。

```csharp
Dispatcher.UIThread.Post(() => DragStarted?.Invoke(this, EventArgs.Empty));
```

---

## P/Invoke ハンドルの解放漏れ

`DestroyIcon` / `DeleteObject` / `Marshal.ReleaseComObject` 等の解放は **必ず `try-finally`** で囲む。
例外パスでの解放漏れは GDI オブジェクト枯渇の温床。

---

## `ShelfDockService` の `_isInternalMove` フラグを忘れない

`Window.PositionChanged` はユーザー操作だけでなく、自分自身の `Position` 書き換え
（アニメフレーム・スナップ）でも発火する。内部書き換えは必ず `_isInternalMove = true` でガードし、
ハンドラ側でこれを見て無視すること。詳細は [docs/ARCHITECTURE.md](ARCHITECTURE.md)。

---

## グループ項目永続化フォーマットの互換性

`JsonShelfStorageService` は、旧フォーマット `{ "path": "..." }` と新フォーマット `{ "paths": [...] }` を
DTO 経由で透過的に読み込んで移行している。DTO や `ShelfItem` のシリアライズ周りを変更する際は、
**旧データ互換が壊れていないかを必ず確認する**（自宅 PC とシェアオフィス PC で `shelf.json` の
形式がズレると面倒）。

---

## `ShelfItem.Icon` は永続化対象外

`[JsonIgnore]` で persist しない（HBITMAP は serialize できない）。起動時に `IShellIconService` で
再取得する設計。新規プロパティ追加時に同じ罠を踏まないこと。

---

## Tunnel ルーティングが必要なホイール変換

`MainWindow` の `PointerWheelChangedEvent` 購読は **Tunnel** で行う必要がある。
ScrollViewer が class handler で消化するため Bubble だと我々のハンドラに届かない。
横向きシェルフでの縦→横ホイール変換を実装する際は要注意。

---

## トレイ常駐型は `Window.Closing` で Cancel するとシャットダウンを妨害する

タスクトレイ常駐の挙動を実現するために `Window.Closing` で `e.Cancel = true` する設計を
入れると、Windows のシャットダウン／ログオフ要求まで Cancel してしまい、OS から
「このアプリがシャットダウンを妨げています」と判定される。HungAppTimeout 経過後に
強制終了ダイアログが表示され、ユーザー体験が悪化する。

Avalonia 11 では `WindowClosingEventArgs.CloseReason` でシャットダウン由来かを判定できる。
`WindowCloseReason.OSShutdown` と `WindowCloseReason.ApplicationShutdown` のときだけは
Cancel せず素通しさせること。`App.OnMainWindowClosing` 参照。

```csharp
if (e.CloseReason is WindowCloseReason.OSShutdown
                  or WindowCloseReason.ApplicationShutdown)
{
  return; // 妨害しない
}
```

---

## URL ドロップ受信の制約（仮想ファイルは受け取れない）

ブラウザの URL バーをドラッグすると、ブラウザは複数フォーマットを同時に提供する：
- `CF_UNICODETEXT` (= Avalonia の `DataFormats.Text`)：URL 文字列そのもの
- `CFSTR_FILEDESCRIPTORW` + `CFSTR_FILECONTENTS`：仮想ファイル `.url` の中身（Yoink 本家が使う経路）
- `CFSTR_INETURLW`：Windows ネイティブの URL 形式

このうち **仮想ファイル経路は Avalonia 11 の `IDataObject` から直接読めない**（Win32 `IDataObject` 直叩きが必要）。
Hyoi は方針 A として `DataFormats.Text` の URL を `UrlShortcutCacheService` で `.url` ファイルに実体化する経路を採用している。

副作用として：
- `.url` ファイル名はブラウザのページタイトルではなく、ホスト名 + URL のハッシュ短縮になる（タイトル取得手段がないため）。
- 表示名は `UrlShortcutCacheService.BuildDisplayName` でホスト名を出している（ファイル名のままだと冗長なため）。
- 同一 URL は決定的に同じファイル名を生成するため、重複ドロップは ViewModel 側のパス比較で自然に弾かれる。

将来 Yoink と同様に「ブラウザがつけたページタイトルをファイル名にする」必要が出たら、
Win32 `IDataObject` 直接アクセスでの仮想ファイル受信に切り替える検討が必要（`docs/ROADMAP.md` 候補）。

---

## `IsManagedTemp` 項目の実体ファイル削除タイミング

URL ドロップで生成された `.url` のように `ShelfItem.IsManagedTemp = true` の項目は、
シェルフから外れたときに `MainWindowViewModel.OnItemsChanged` の `OldItems` 走査で削除される。
ここに加えて `App.ClearShelfWithConfirmAsync` も独自に削除ループを持っており、
**二重に削除しようとする**が `File.Exists` ガードがあるので実害はない。

新規に「シェルフから項目を取り除く経路」を追加する場合：
- `Items.Remove(item)` で抜くなら自動的に `OnItemsChanged` が走るので追加対応不要。
- `Items.Clear()` で全消去するなら、Reset イベントには `OldItems` が来ないため、
  事前に `IsManagedTemp` ファイルの掃除を自前で行うこと（`ClearShelfWithConfirmAsync` の構造を真似る）。

---

## 二重起動シグナル動作確認時は「新旧バイナリ混在」に注意

`SingleInstanceSignalService` の動作確認をするときは、**先客・後発の両方が IPC コードを
含むビルドであること**を確認すること。デスクトップショートカットの起動先が
`C:\Program Files (x86)\Hyoi\Hyoi.exe`（旧インストール版）のままだと、それは IPC 機能を
持たない旧バージョンなので、Mutex 取得失敗時に黙って return するだけでシグナルを
送らない（＝先客はいつまでも Show されない）。

確認手順：

1. 開発ビルドの `bin\Debug\net10.0-windows\Hyoi.exe` を Explorer から直接ダブルクリックで起動（先客）
2. 同じ exe をもう一度ダブルクリック（後発）
3. 先客のシェルフがスライドインすれば OK

リリース後にショートカットからの動作確認をしたいなら、インストーラを作り直して
`Program Files` のバイナリを最新化してからにする。

---

## 二重起動シグナルでの「Show() が画面に反映されない」罠

`ShelfDockService.Show()` は `Window.Position` の移動とアニメだけを行う設計のため、
**Avalonia の `Window.IsVisible == false` や `WindowState == Minimized` 状態だと
位置を visible 座標に動かしても画面に何も映らない**。

二重起動シグナル受信時は単に `_dockService.Show()` を呼ぶだけでは不十分で、
先に `Window.Show()` / `Window.Activate()` / `WindowState = Normal` を呼んで
Window 自体を「通常状態・可視・前面」に戻してから dock の Show を行うこと。
詳細は `App.OnSecondInstanceActivateRequested` を参照。

同じ罠は、将来「ホットキーでシェルフ表示」「シェル外部から表示要求」などを
追加するときにも踏みやすい。`_dockService.Show()` を呼ぶ経路を増やすときは
Window 状態の事前リセットを忘れないこと。

---

## InnoSetup の `UsePreviousAppDir` はインストーラーのビットモード切替を跨がない

InnoSetup は前回のインストール場所を `HKLM\Software\Microsoft\Windows\CurrentVersion\Uninstall\<AppId>_is1`
から読むが、この「HKLM」はインストーラーが 32bit モードか 64bit モードかでハイブが切り替わる。

- 32bit インストーラー → `HKLM\Software\WOW6432Node\…\Uninstall\…_is1`
- 64bit インストーラー → `HKLM\Software\…\Uninstall\…_is1`

32bit から 64bit へ移行（`ArchitecturesInstallIn64BitMode` を後から追加）すると、
64bit 側は WOW6432Node を見に行かないため `UsePreviousAppDir=yes` が無効化されたかのように
`DefaultDirName` に新規インストールされ、**旧版と新版が並存** する事故になる。

加えて `CloseApplications=yes` はインストール先パス（新側）のファイルロックを見るので、
旧側で動いている Hyoi.exe を検知できず、終了プロンプトも出ない。

回避策：64bit 化したインストーラー側で `[Code]` の `InitializeSetup` から `HKLM32` を明示的に覗いて
旧版 Uninstall エントリを検知し、見つかれば旧アンインストーラーを `/VERYSILENT` で実行する。
`Hyoi.iss` の `[Code]` セクション参照。

---

## InnoSetup `[Code]` から AppId 由来のレジストリキーを参照するときのブレース個数

`_installer/Hyoi.iss` の AppId は `#define MyAppId "{{12DD78DD-...}"` のように **ダブルブレース** で定義してある。
これは `[Setup] AppId={#MyAppId}` で展開された後に [Setup] パーサが `{{ → {` のアンエスケープを掛けて
シングルブレースの値に確定する、という前提に依存している。

ところが Pascal Script の文字列リテラルにはこのアンエスケープが効かない（`[Setup]` / `ExpandConstant` の仕組みであって
Pascal とは独立）。`[Code]` 内で `'...Uninstall\{#MyAppId}_is1'` と書くと、プリプロセッサ展開後の文字列は
`'...Uninstall\{{12DD78DD-...}_is1'`（ダブルブレース）となり、実在キー `{12DD78DD-...}_is1` と一致しない。

実害：`RegQueryStringValue` が常に False を返し、旧版検知が動かず、移行ロジックが silent に skip される。

回避策：
- Pascal 側では GUID をハードコード（AppId は不変な前提でこちらが定数扱い）
- もしくは `ExpandConstant('...Uninstall\{#MyAppId}_is1')` で包む（ExpandConstant が `{{ → {` を処理してくれる）。
  ただし他の `{...}` 構成要素が混ざるとき副作用が出るので、ハードコード推奨。

---

## (今後発見した落とし穴をここに追記)
