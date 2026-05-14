# Hyoi アーキテクチャ詳細

このドキュメントは設計判断の経緯と理由を記録します。
[CLAUDE.md](../CLAUDE.md) は「**いま**何がどうなっているか」を扱いますが、こちらは「**なぜ**そうなっているか」「**過去**どうだったか」を扱います。

---

## 設計判断の記録

### インストーラーから起動中アプリを終了させる方式（AppMutex → CloseApplications）

#### 旧方式：`AppMutex`

`_installer/Hyoi.iss` で `AppMutex=Hyoi.SingleInstance,Global\Hyoi.SingleInstance` を指定し、
インストーラーが Hyoi 側の Named Mutex の存在を検知すると「先にアプリを終了してください（Retry / Cancel）」
ダイアログを出して **ユーザーに手動操作を強要** していた。

問題点：

- 操作が一段増える（タスクトレイ → 右クリック → 終了 → インストーラーへ戻る → Retry）
- 「終了」した記憶がない場面で再表示されるとユーザーが混乱する
- 標準的でない（Inno Setup の最近のテンプレは CloseApplications=yes を前提に組まれている）

#### 新方式：`CloseApplications=yes`（Restart Manager 経由）

InnoSetup 5.5.0 以降の標準仕組み。Restart Manager に問い合わせて「これからインストーラーが置き換える
ファイル（Hyoi.exe）をロックしているプロセス」を列挙し、ユーザーに「自動でこれらを閉じてよいか？」と
Yes/No で訊くダイアログを出す。Yes なら Restart Manager が `WM_QUERYENDSESSION` / `WM_ENDSESSION`
（`ENDSESSION_CLOSEAPP` フラグ付き）を送ってクローズさせる。

Hyoi 側で必要な協調動作：

- `App.OnMainWindowClosing` は `WindowCloseReason.ApplicationShutdown` の場合 `e.Cancel = true` を
  しないので、Restart Manager 経由のクローズはそのまま素通りしてプロセスが終わる。
- 設定値は `JsonAppSettingsService.Save` が「変更時即時」書き出しなので、強制クローズしても
  未保存ロスは発生しない（バッファされた状態が無い）。
- シェルフ項目も同様に変更時即時書き出し（`JsonShelfStorageService`）。

#### `RestartApplications=no` を付けた理由

`RestartApplications=yes`（既定）にすると、Setup が閉じたアプリをインストール完了後に
自動で再起動する。これは `[Run]` セクションの「インストール完了後に Hyoi を起動します」
チェックボックスと **二重起動**になりうる（チェックボックスを ON のまま進めると Hyoi が二つ起動する形）。
ユーザーの再起動意思はチェックボックスで明示してもらう方針なので、自動再起動は無効化する。

#### `CloseApplicationsFilter=*.exe` を付けた理由

既定は `*.exe,*.dll,*.chm`。Hyoi インストーラーは `Hyoi.exe` 1 個だけを置くため、`*.exe` に絞っても
検知範囲は十分。他プロセスの誤検知（仮想 DLL ロックで巻き込まれる等の事故）を避ける目的。

#### `Program.cs` の Mutex は撤去しない

`Global\Hyoi.SingleInstance` Mutex は元々「AppMutex 連携」と「自身の二重起動防止」の二役だったが、
AppMutex 連携が無くなった後も後者の用途で残す。`Global\` プレフィックスは外部プロセスから観測可能に
する意図のもので、削っても二重起動防止としては機能する（Local だけで十分）。
ただし将来「別の管理ツールから Hyoi の起動状態を観測したい」要件が出る可能性を見越し、撤去せず保留。

---

### 設定画面の構造（Windows 11 設定アプリ風 + APNG プレビュー）

#### 採用したレイアウト

- ウィンドウサイズ：880×580（リサイズ不可）
- 左カラム 200px：`ListBox` でセクション選択（全般 / 振る舞い / 外観）
- 右カラム：選択されたセクションのみ `IsVisible=true` になる 3 枚の `StackPanel` を重ねた構造

#### なぜ TabControl / Carousel ではなく「3 枚の StackPanel + IsVisible 切替」か

`AnimatedImage.Avalonia` の `anim:ImageBehavior.AnimatedSource` はビジュアルツリーへの装着時にデコードを開始する。
TabControl の `ContentPresenter` はタブ未選択時に内容を破棄／再構築するため、
タブを切り替えるたびに APNG が先頭フレームから再ロード・再生され、視覚的にカクつく。
3 枚すべてを最初から構築・装着しておけば「初回 Loaded で 3 枚同時にデコード開始 → 以後は単に IsVisible を toggle するだけ」となり、
モード切替時に「もう動いている」プレビューがそのまま現れる。

APNG 1 枚あたり 60〜70 KB 程度なので、メモリ・CPU の同時保持コストは無視できる。

#### プレビュー APNG の取り扱い

- 物理パス：`images/{DragStart,NearShelf,CursorPos}.apng`（リポジトリ直下）
- `Hyoi.csproj` で `AvaloniaResource` の `Link` 機能を使って `Assets\<name>.apng` に別名付け
- XAML からは `avares://Hyoi/Assets/<name>.apng` で参照
- 実寸：639×381（変則アスペクト、ユーザー側モニタ実測ベース）
- モード対応：`SnapOnDragStart` → `DragStart.apng` / `SnapOnProximity` → `NearShelf.apng` / `FollowCursor` → `CursorPos.apng`

#### `OnShelfTimingChanged` の `_suppressEvents` 扱い

通常の設定値書き戻しは `_suppressEvents` 中は抑止するが、
プレビュー画像の `IsVisible` 切替は初期表示時の Image 同期（Loaded 直後にコンボの値と一致させる）にも必要なので、
`UpdateBehaviorPreview` の呼び出しだけは `_suppressEvents` チェック前に行う。

---

### ドラッグ検知の二段構え

#### 問題

ファイルドラッグだけを検知して、その間だけシェルフを表示したい。
当初は単純な閾値判定で済むと考えていた：

- 左ボタン押下
- 押下開始位置から N px 以上移動
- 押下開始から N ms 以上経過

これらをすべて満たしたら「ドラッグ」と判定。

#### 失敗

以下が**すべて**「ドラッグ」と判定されてしまった：

- ブラウザのタブ移動（Edge / Chrome のタブをドラッグして並び替え）
- スクロールバーのドラッグ（テキストエディタ・ブラウザ等）
- テキスト選択（マウスでドラッグして範囲選択）
- ウィンドウタイトルバーのドラッグ
- 単に左ボタンを押しながらマウスを大きく動かしただけ

距離・時間の閾値をいくら調整しても、人間のドラッグ意図を**位置情報だけから**区別することは原理的に不可能だった。

#### 採用案：透明判定窓 + IDropTarget

Windows のドラッグ＆ドロップは内部的に **OLE ドラッグ＆ドロップ**プロトコルで動いている。
ファイルドラッグなら必ず `CF_HDROP`（伝統的）または `CF_FILEDESCRIPTORW`（仮想ファイル）等のクリップボードフォーマットを持つ `IDataObject` が伴う。

そこで以下の二段構えにした：

1. **一段目（軽量）**：マウスフックで「左ボタン押下＋10px 移動」を検知し、「ドラッグ候補」とする
2. **二段目（精密）**：画面全体に透明な layered window を表示。OS は OLE ドラッグ中、カーソル位置のウィンドウに対して `IDropTarget::DragEnter` を呼ぶ。判定窓がそれを受け取って `IDataObject` の中身を `QueryGetData` で確認 → ファイル系フォーマットがあれば「OLE ドラッグ確定」

判定窓は α=1 の透明窓なので、ユーザーには見えず、操作も妨げない。
200ms 待っても `DragEnter` が来なければ「OLE ドラッグじゃなかった」として撤収。

#### この設計の長所

- テキスト選択・スクロール・タブ移動などの「OLE ドラッグでない」操作を確実に弾ける
- カスタムドロップフォーマットを使うアプリのドラッグも認識できる（フォーマット名で判別）

#### この設計の短所

- 判定窓を毎ドラッグ候補ごとに表示・非表示する。レアケースで Z オーダーが乱れる可能性がゼロではない
- α=1 とはいえ完全な透明ではない。マウスのドラッグサムネイルが微かに変わる場合があるかもしれない（要観察）

---

### アイコン取得のフォールバックチェーン

#### 当初：SHGFI_LARGEICON

最も単純な API。`SHGetFileInfo(path, FILE_ATTRIBUTE_NORMAL, ..., SHGFI_ICON | SHGFI_LARGEICON | SHGFI_USEFILEATTRIBUTES)` で HICON が得られる。

問題：**仕様上 32×32 しか返さない**。これを 48×48 で表示するとぼやける。

#### 第二案：SHIL_JUMBO

`SHGetFileInfo` で `SHGFI_SYSICONINDEX` を渡してシステムイメージリストの index を取得し、
`SHGetImageList(SHIL_JUMBO, ...)` で 256×256 の `IImageList` を取得、`GetIcon` で HICON を取り出す。

これで 256×256 のアイコンが取れる。Avalonia 側は `BitmapInterpolationMode="HighQuality"` で 48×48 にダウンサンプル。鮮明。

しかし、画像ファイル（.jpg / .png 等）でデスクトップにサムネイル表示されているものでも、関連付けアプリのアイコンが出てしまう。
`SHGFI_USEFILEATTRIBUTES` を渡すと「拡張子だけで判断」するので、サムネイル取得経路に入らない。

#### 採用：IShellItemImageFactory を最優先

`IShellItemImageFactory::GetImage(SIIGBF_BIGGERSIZEOK | SIIGBF_RESIZETOFIT)` は Vista 以降の API で、

- 画像ファイル → サムネイル
- 通常ファイル → 高解像度アイコン
- フォルダ → フォルダアイコン

を統合的に返してくれる。これを最優先にし、失敗時のみ SHIL_JUMBO・SHGFI_LARGEICON にフォールバックする。

#### HBITMAP のアルファ問題

`IShellItemImageFactory::GetImage` が返すのは HICON ではなく **HBITMAP**（32bpp プレマルチプライ BGRA）。
`System.Drawing.Image.FromHbitmap` を使うと**アルファチャンネルが消失する**という古典的な罠がある（24bpp として読まれる）。

そこで `GetDIBits` で生のピクセルを直接読み出し、`WriteableBitmap` に `AlphaFormat.Premul` で書き込む。これでアルファが保持される。

```csharp
var bitmap = new WriteableBitmap(
    new PixelSize(width, height),
    new Vector(96, 96),
    PixelFormat.Bgra8888,
    AlphaFormat.Premul);
using var fb = bitmap.Lock();
Marshal.Copy(pixels, 0, fb.Address, pixels.Length);
```

---

### ScrollBar スタイリング

#### 問題

Avalonia 11 の Fluent テーマ ScrollBar は内部にこういう構造を持っている：

```
ScrollBar
├─ Border (Track 用背景)
└─ Track
   ├─ RepeatButton (PageUp)
   ├─ Thumb
   │  └─ Border (内部 visual、ホバー時に色が変わる)
   └─ RepeatButton (PageDown)
```

`Thumb.Background` を上書きしても、内部の `Border` がテーマ色を持っていて反映されない。
`/template/ Border` で広めにかけても、Track 用 Border に効くだけで Thumb 内部までは届かない。
結果、`:pointerover` のときだけ Fluent の擬似クラススタイルが効いて色が変わる、という不安定な状態に。

加えて `AllowAutoHide` の挙動で「Track 領域がホバーで展開」して空き部分が明るく見える。

#### 採用：Template 完全独自化

ScrollBar の `Template` 自体を独自に書き直す。Track + Thumb + 透明な PageUp/PageDown の最小構成。

```xaml
<Style Selector="ScrollBar:vertical">
  <Setter Property="Template">
    <ControlTemplate>
      <Grid Background="Transparent">
        <Track Minimum="{TemplateBinding Minimum}"
               Maximum="{TemplateBinding Maximum}"
               Value="{TemplateBinding Value, Mode=TwoWay}"
               ViewportSize="{TemplateBinding ViewportSize}"
               Orientation="Vertical"
               IsDirectionReversed="True">
          <Track.DecreaseButton>
            <RepeatButton Classes="hyoiTrackBtn" Focusable="False"/>
          </Track.DecreaseButton>
          <Track.IncreaseButton>
            <RepeatButton Classes="hyoiTrackBtn" Focusable="False"/>
          </Track.IncreaseButton>
          <Thumb MinHeight="20" Background="#70FFFFFF">
            <Thumb.Template>
              <ControlTemplate>
                <Border Background="{TemplateBinding Background}"
                        Margin="2,0"
                        CornerRadius="2"/>
              </ControlTemplate>
            </Thumb.Template>
          </Thumb>
        </Track>
      </Grid>
    </ControlTemplate>
  </Setter>
</Style>
```

`hyoiTrackBtn` の RepeatButton は Template を Transparent な Border で上書き → クリック機能は残しつつ見た目は消える。

これで Fluent テーマの内部構造に依存しなくなり、色指定が確実に効く。

---

### `Hide(force)` の意味論

#### 問題

シェルフに項目があると `IsPinned = true` になり、`Hide()` の最初で `if (IsPinned) return;` になっていた。これにより：

- ドラッグ終了時の自動 Hide → ✓ 正しく無視される（項目あり時は出しっぱなしにしたい）
- ×ボタンクリック → ✗ 無視される（**ユーザーは閉じたいのに閉じられない**）
- トレイメニューの「非表示」 → ✗ 同上

#### 採用：force パラメータ

`Hide(bool force = false)` に変更：

| 呼び出し元 | force | ピン留め中の挙動 |
|---|---|---|
| `OnGlobalDragEnded`（自動） | false | 隠さない |
| `UpdatePinState`（自動） | false | （IsPinned 更新後なので影響なし） |
| `OnMainWindowClosing`（×ボタン） | true | 強制で隠す |
| `Toggle`（トレイ） | true（内部で） | 強制で隠す |

明示操作と自動操作を区別できるようになった。

---

### スナップ判定アルゴリズム（A3 ハイブリッド）

#### 候補

- **A1**：斜め十字で 4 領域に分割し、ドロップ位置の領域で決める。直感的だが境界が曖昧
- **A2**：4 辺それぞれへの距離を計算し最短の辺。シンプルで予測しやすい
- **A3**：左右優先＋上下は明示ジェスチャ（上端ゾーンに入ったときだけ Top）

#### 採用：A3

- ユーザーの直感に近い：「左右は半分」「上だけは明示的に持っていく」
- Top の発動条件が明示的なので、誤って上にスナップしないで済む（左右ドラッグ中に勢い余って上に行ってしまっても、画面上端 20% 圏内に入らなければ Top にならない）

```csharp
var topZoneEnd = workArea.Y + (int)(workArea.Height * TopSnapZoneRatio);
var horizontalMid = workArea.X + workArea.Width / 2;

if (centerY <= topZoneEnd)
  newEdge = DockEdge.Top;
else if (centerX >= horizontalMid)
  newEdge = DockEdge.Right;
else
  newEdge = DockEdge.Left;
```

`TopSnapZoneRatio = 0.20`（上から 20%）。狭すぎる場合は 0.25〜0.30 に調整可能。

---

### 二重起動時の既存インスタンス活性化（IPC）

#### 問題

`Program.Main` で `Global\Hyoi.SingleInstance` Mutex により二重起動は防いでいたが、
後発インスタンスが**黙って終了**するだけだった。ユーザーが exe をもう一度起動した動機は
大抵「シェルフを画面に出したい」なのに無反応で終わるため「起動に失敗した？」と誤解される。
（InnoSetup の AppMutex 検査は別問題なので Global 名前空間の Mutex 自体は維持する。）

#### 採用：Named Pipe による単方向 IPC

`Hyoi/Services/SingleInstanceSignalService.cs` を新設。

- 先客：`App.OnFrameworkInitializationCompleted` で `StartServer(onActivateRequested)` を呼び、
  バックグラウンドタスクで `NamedPipeServerStream` (`\\.\pipe\Hyoi.SingleInstance.Activate`) を
  ループで作っては接続待ち。接続を 1 件受けたら 1 バイト読み捨て、`Dispatcher.UIThread.Post`
  でコールバックを UI スレッドへマーシャル → `_dockService.Show()` を叩く。
- 後発：`Program.Main` で `TryAcquireSingleInstanceMutex()` が false のとき、
  静的メソッド `SingleInstanceSignalService.TrySignalExistingInstance()` で
  クライアント接続 → `WriteByte(1)` → 即終了。タイムアウト 1000 ms。
- Dispose は `desktop.Exit` で `_dragWatcher` と並べて呼ぶ。`CancellationToken` で
  `WaitForConnectionAsync` を解いてループを抜けさせる。

#### なぜ単方向プロトコルか

「表示してくれ」以外のコマンドが当面想定されないため、プロトコルは「接続が来たら表示」だけ。
パイプの中身は読み捨てる（将来コマンドを増やすなら拡張可能だが現状不要）。

#### なぜ Local 名前空間か

`Global\Hyoi.SingleInstance` Mutex は InnoSetup（管理者昇格セッション）からの観測が必要なので
Global を使うが、シグナル送信は**同一ユーザーセッション内のみ**で十分（自分が自分に送るだけ）。
パイプ名にプレフィックスを付けないことで規定の Local 名前空間
（`\\.\pipe\Hyoi.SingleInstance.Activate`）になり、別ユーザーから到達しないため安全側。

#### 起動順序の注意

サーバ起動は `OnFrameworkInitializationCompleted` 内で `_dragWatcher.Start()` の後に行う。
仮に起動直後の極短いタイミングで別プロセスが立ち上がりサーバ未起動でも、後発側の
`Connect(1000ms)` は素直にタイムアウトして false を返し、後発は黙って終了する（無害）。

#### Show の方針

`OnMainWindowActivated` のような「IsPinned 時のみ反応」というガードはかけない：
ユーザーが exe を能動的に再起動した以上、項目が空でもシェルフを見せるのがユーザー期待に近い。

ただし `_dockService.Show()` だけだと **Window 自体が hidden / minimized 状態のとき
画面に出てこない**。`ShelfDockService.Show()` は Position 移動とアニメしか行わないため、
`Avalonia.Window.IsVisible == false` や `WindowState == Minimized` だと visible 位置に
動かしても画面に何も映らない。OnMainWindowClosing で Cancel しているので通常は
IsVisible=true のままだが、最小化など想定外の経路を考慮し、二重起動シグナル受信ハンドラ
`OnSecondInstanceActivateRequested` では：

1. `WindowState.Minimized` を `Normal` に戻す
2. `Window.Show()` を呼ぶ（IsVisible=true の保険）
3. `Window.Activate()` で前面化
4. その後 `_dockService.Show()` で visible 位置へスライドイン

の順に呼ぶ。各操作は idempotent なので副作用は無い。

---

### スナップ完了の検出方法

#### 候補

- **PointerReleased**：理想だが `BeginMoveDrag` 後は OS がキャプチャを取るためイベントが届かない場合がある
- **Win32 WM_EXITSIZEMOVE**：確実だがウィンドウサブクラス化が必要、interop コストあり
- **Window.PositionChanged のデバウンス**：純 managed、シンプル、ただし「移動中の長い停止」も終了と誤判定する可能性

#### 採用：デバウンス（300ms）

`PositionChanged` を 300ms デバウンス。

- 自分自身のアニメフレーム書き換えは `_isInternalMove` フラグで除外
- アニメ中の更新は `_animTimer.IsEnabled` で除外

300ms にしたのは「ドラッグ中の不意の手停止で誤発動しない」「終わったあとの待ちが体感に影響しない」のバランス。
将来 `WM_EXITSIZEMOVE` での厳密実装に差し替える余地はある（[ROADMAP.md](ROADMAP.md) 参照）。

---

## シーケンス図

### 起動シーケンス

```
Program.Main
  ↓
SecurityHardening.Apply()              # DLL 検索を System32 に限定
  ↓
BuildAvaloniaApp().StartWithClassicDesktopLifetime
  ↓
App.OnFrameworkInitializationCompleted
  ├─ new Win32ShellIconService()
  ├─ new JsonShelfStorageService()
  ├─ new JsonAppSettingsService()
  │   └─ Load() → AppSettings { DockEdge, EdgeOffset }
  ├─ new MainWindowViewModel(icon, storage)
  │   └─ LoadFromStorage()             # shelf.json から ShelfItem 列を読む
  │       └─ 各項目に Icon を再取得
  ├─ new MainWindow { DataContext = vm }
  ├─ new ShelfDockService(window)
  │   └─ SetDockPosition(loaded.Edge, loaded.Offset)
  ├─ UpdatePinState()                  # IsPinned = items.Count > 0
  ├─ new Win32DragWatcherService()
  │   └─ Start()                       # 透明判定窓を準備、マウスフック開始
  ↓
MainWindow.Opened
  ├─ if (IsPinned) SnapToVisible()
  └─ else SnapToHidden()               # 隠し位置へ即移動
```

### ドラッグ受信フロー（Explorer → シェルフ）

```
ユーザーが Explorer からファイルをドラッグ → シェルフへドロップ
  ↓
MainWindow.OnDragEnter                 # DragEffects = Copy
  └─ DropZone.Classes.Add("dragging")  # 枠を強調
  ↓
MainWindow.OnDrop
  ├─ files = e.Data.GetFiles()
  └─ foreach file:
      └─ vm.AddFile(file.LocalPath)
          ├─ 重複チェック
          ├─ icon = iconService.GetIcon(path)
          └─ Items.Add(new ShelfItem { ... })
              └─ ItemsCollectionChanged
                  ├─ storageService.Save(items) # JSON 永続化
                  └─ App.UpdatePinState()       # 必要なら Show()
```

### ドラッグ送信フロー（シェルフ → Explorer）

```
ユーザーがシェルフのアイテムを掴んで Explorer へドラッグ
  ↓
Border.PointerPressed → OnItemPointerPressed
  └─ _dragStartPoint, _dragSourceItem を記録
  ↓
Border.PointerMoved → OnItemPointerMoved
  ├─ Threshold (4px) を超えたら起動
  ├─ StorageProvider.TryGetFileFromPathAsync(path)
  ├─ DataObject.Set(DataFormats.Files, [storageFile])
  ├─ await DragDrop.DoDragDrop(...)
  └─ result != None → vm.Items.Remove(sourceItem)
```

### スナップ判定フロー

```
ユーザーがヘッダーを掴んでウィンドウを動かす
  ↓
Window.PointerPressed → OnHeaderPointerPressed
  ├─ ボタン祖先がいたら return
  └─ BeginMoveDrag(e)                  # OS が以後を担当
  ↓
ユーザーがマウス移動 → OS が SetWindowPos
  ↓
Window.PositionChanged
  ├─ _isInternalMove → return
  ├─ _animTimer.IsEnabled → return
  └─ _snapDebounceTimer.Restart()
  ↓ （300ms 後）
DispatcherTimer.Tick → OnSnapDebounceTick
  └─ DetectAndSnapToNearestEdge()
      ├─ center.Y が上ゾーンか？ → Top
      ├─ それ以外で center.X が右半分か？ → Right
      ├─ それ以外 → Left
      ├─ 新 offset = 現在の Y or X
      ├─ ComputePositions() で目標座標
      ├─ StartAnimation(target, SlidingIn)
      └─ DockPositionChanged 発火
          └─ App.OnDockPositionChanged
              └─ settingsService.Save(settings)  # 永続化
```

### 表示・非表示フロー

```
[ドラッグ開始時]
Win32DragWatcherService.DragStarted
  ↓
App.OnGlobalDragStarted
  └─ dockService.Show()
      └─ StartAnimation(visibleX, SlidingIn)
          └─ DispatcherTimer.Tick × N → window.Position 更新

[ドラッグ終了時]
Win32DragWatcherService.DragEnded
  ↓
App.OnGlobalDragEnded
  └─ dockService.Hide()                # force=false
      ├─ if (IsPinned) return          # 項目あれば隠さない
      └─ StartAnimation(hiddenX, SlidingOut)

[× ボタン / トレイ「非表示」]
MainWindow.OnCloseButtonClicked → window.Close()
  ↓
App.OnMainWindowClosing
  ├─ e.Cancel = true                   # 実際には閉じない
  └─ dockService.Hide(force: true)     # 強制で隠す
```

---

## トレードオフと判断記録

### なぜ DI コンテナを使わないのか

依存数が少なく（5 サービス程度）、`App.axaml.cs` の手動 wiring で見通しが効く。
DI コンテナを入れると初学者向けの可読性が下がる、ライフサイクル管理の複雑さが増えるなどのデメリットが上回ると判断。
将来サービス数が増えたら再検討の余地あり。

### なぜ MVVM Toolkit を使うのか

`ObservableObject` による `INotifyPropertyChanged` 実装の省力化が目的。
`[ObservableProperty]` 等の source generator は限定的に利用（必要に応じて）。

### なぜ `_isExiting` フラグでシャットダウンを区別するのか

`OnMainWindowClosing` で `e.Cancel = true` するのが既定動作（隠す）。
ただしトレイメニュー「終了」では本当に閉じたい。そのために `_isExiting = true` をセットしてから `desktop.Shutdown()` を呼ぶ → `OnMainWindowClosing` が再度呼ばれるが、フラグを見て Cancel しない。

### なぜ Top のみで Bottom を実装しないのか

タスクバーの自動非表示モードと併用したときの挙動が複雑。
正攻法は `SHAppBarMessage` で AppBar 登録だが、状態機械の実装コストが高い。
Top だけなら WorkArea が安定しているので素直に実装できる。
詳細は [ROADMAP.md — Bottom 辺へのスナップ](ROADMAP.md#bottom-辺へのスナップ)。

---

## 既知の制限事項

詳細は [ROADMAP.md](ROADMAP.md) を参照。ここでは主要なものだけ。

- **アニメ中の再ドラッグ**：スナップアニメ（200ms）中にユーザーがヘッダーを掴むと、アニメと OS ドラッグが競合してジャンプする。実害は小さく、現状放置
- **マルチモニタ境界**：ウィンドウが複数モニタにまたがった瞬間の `ScreenFromWindow` 結果が曖昧。優勢なほうのモニタを返すと信じている（Avalonia 11.x 仕様確認要）
- **OLE ドラッグ確定までの 200ms 待機**：理論上、ユーザーがドラッグを 200ms 以内に解放すると検知し損ねる。実用上はほぼ問題なし
- **Bottom 辺未対応**：v1+。タスクバー連携の仕様が複雑なため
