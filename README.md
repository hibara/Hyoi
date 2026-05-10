<div align="right">

[**日本語**](README.md) ｜ [English](README.en.md)

</div>

<div align="center">

<img src="images/main-icon_64x64.png" alt="Hyoi" width="96" height="96" />

# Hyoi

**ドラッグ中のファイルをひょいと退避できる、Windows 用ファイルシェルフ**

[![.NET 10](https://img.shields.io/badge/.NET-10-512BD4?logo=dotnet&logoColor=white)](https://dotnet.microsoft.com/)
[![Avalonia 11](https://img.shields.io/badge/Avalonia-11.3-5C2D91)](https://avaloniaui.net/)
[![Windows 10/11](https://img.shields.io/badge/Windows-10%20%7C%2011-0078D6?logo=windows&logoColor=white)](#動作環境)
[![License: MIT](https://img.shields.io/badge/License-MIT-green.svg)](LICENSE)

</div>

---

## Hyoi とは？

**Hyoi（ひょい）** は、macOS の有名なユーティリティ [Yoink](https://eternalstorms.at/yoink/mac/) に着想を得た、Windows 向けのファイル・シェルフアプリです。「yoink」自体も「ひょいと取る」といったスラングから来ているそうなので、そこから名前を付けました。

Windows版でも同様のアプリケーションはありますが、Yoinkに似たルック＆フィールのものが見つからなかったので、自分で作ることにしました。

狭いモニターで、ファイルやフォルダーをエクスプローラーから別の場所へ移動したいとき、移動元と移動先のウィンドウを並べて開いてからドラッグという、わずらわしさを解消します。Hyoi は画面端に常駐するシェルフを「ドラッグ中だけ」表示し、いったんファイルをそこに**ひょい**と退避させてから、好きなタイミングで好きな場所へ落とし直せるようにします。

ドラッグの **中継地点** として振る舞うことで、ウィンドウを並べる手間も、エクスプローラーをタブで往復する手間も減らせます。

> Hyoi が保持するのは元ファイルへの**参照のみ**です。シェルフに置いてもファイルはコピーされません。

---

## スクリーンショット

<div align="center">

<img src="images/screen-shot.jpg" alt="左端にスナップしたシェルフ" width="420" />

</div>

---

## 主な特徴

- **画面の四辺に自動スナップ** ― 左／右／上／下端のいずれにもドック可能。シェルフをドラッグして放せば最寄りの辺へスナップします
- **ドラッグ中だけ自動表示** ― 普段は画面外に隠れていて、OLE ドラッグ（ファイルドラッグ）を検知した瞬間にスライドイン
- **誤検知に強い二段判定** ― 単純な距離・時間しきい値ではなく、透明な判定窓 + `IDropTarget` で「本物の」ファイルドラッグだけを拾います。テキスト選択やスクロールバー操作には反応しません
- **複数ファイルのスタック化** ― 一度に複数ファイルをドロップすると 1 つのグループ項目として束ねて保持。送出時もまとめて 1 アクションで Move／Copy できます
- **元ファイルへの参照のみ** ― 実体をコピーしないので、シェルフに置いても容量を圧迫しません
- **位置の永続化** ― ドック辺・オフセット・シェルフ内の項目はすべて `%LOCALAPPDATA%\Hyoi\` に保存され、再起動後も同じ場所に戻ります
- **タスクバー追随**（下辺ドック時）― タスクバー自動非表示モードでも、タスクバーの出入りに合わせてシェルフが連動
- **3 つの表示タイミング**から選べる
  - **ドラッグ開始時にスナップ表示**（既定）
  - **近接ゾーンに入ったときだけ表示** ― シェルフ周辺にカーソルが近づいたときだけ顔を出す控えめモード
  - **カーソル位置に表示**（フローティング）― ドラッグ開始地点のすぐ脇にシェルフが「ポン」と現れる Yoink 風モード
- **外観モード** ― 自動／ライト／ダークを切替可能（即時反映）
- **トレイ ⇔ タスクバー XOR 表示** ― お好みでどちらか一方に
- **ログイン時起動**（任意）
- **インストール時のスマートスクリーンの抑止** ― インストーラー版は Microsoft SmartScreen に引っかからないよう、EVコードサイニングで署名して配布予定

---

## 動作環境

- Windows 10 / 11（x64）
- .NET 10 ランタイム同梱の単一実行ファイル（インストーラーからでもZIP版からでも利用可能）

---

## インストール

インストーラーなどは [Releases](../../releases) から。

または、公式サイトからインストーラーか、ZIP形式をダウンロードしてお使いください。

公式サイト  
[https://hibara.jp/software/hyoi/](https://hibara.jp/software/hyoi/)

---

## 使い方

1. Hyoi を起動すると、画面左端にシェルフが隠れた状態で常駐します
2. エクスプローラーから何かをドラッグし始めると、シェルフが自動でスライドイン
3. ドラッグ中のファイルをシェルフへドロップ ― 元ファイルへの参照だけが保持されます
4. 別のフォルダーやアプリを開いてから、シェルフ上の項目をつまんで目的地へドロップ
5. シェルフ自体をドラッグして任意の辺に移動可能（左右は縦長 110×270、上下は横長 320×120 に自動切替）
6. シェルフ右上の **✕** で隠す／トレイアイコンから再表示

### 設定ダイアログ

トレイメニュー → 「環境設定…」または、シェルフのメニューから開きます。

| セクション | 設定項目 |
|---|---|
| 全般 | ログイン時起動 ／ トレイ表示と XOR タスクバー表示 |
| 振る舞い | 表示タイミング（3 種） ／ 複数ファイルをスタック化 |
| 外観 | テーマ（自動／ライト／ダーク） |

すべての設定は **即時反映**（OK／キャンセル不要）です。

---

## ソースからビルド

### 前提

- [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0)
- Windows 10 / 11
- 任意の IDE（推奨：[JetBrains Rider](https://www.jetbrains.com/rider/) ／ Visual Studio 2022 以降でも可）

### 手順

```bash
git clone https://github.com/<your-name>/Hyoi.git
cd Hyoi/Hyoi
dotnet build
dotnet run
```

または `Hyoi.slnx`（slnx 形式）を Rider で開いて F5。

---

## アーキテクチャ概要

```
Views (MainWindow)
   ↓
ViewModels (MainWindowViewModel)
   ↓
Services (IShellIconService / IDragWatcherService /
          IShelfDockService / IShelfStorageService /
          IAppSettingsService / ITaskbarStateService ...)
   ↓
Models (ShelfItem / DockEdge / AppSettings)
```

依存方向は **Views → ViewModels → Services → Models** の一方向。Win32 P/Invoke はすべて Services 層に閉じ込めています。DI コンテナは使わず、`App.axaml.cs` で手動 wiring。

設計判断の詳細・トレードオフ記録は [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md) を、延期した機能・将来の拡張ポイントは [docs/ROADMAP.md](docs/ROADMAP.md) を参照してください。

### 技術スタック

- **.NET 10** ／ **C# 14**
- **Avalonia 11.3** ― クロスプラットフォーム UI フレームワーク（本アプリは Windows 専用機能を多用するため Windows 限定）
- **CommunityToolkit.Mvvm** ― `ObservableObject` / `RelayCommand`
- **Win32 API**（P/Invoke）― シェルアイコン取得（`IShellItemImageFactory` / `SHGetImageList`）、OLE ドラッグ検知（`WH_MOUSE_LL` + `IDropTarget`）、タスクバー状態取得（`SHAppBarMessage`）

---

## プロジェクト構造

```
Hyoi/
├── Hyoi/                  # アプリ本体（csproj はこの中）
│   ├── Assets/            # 埋め込みリソース
│   ├── Models/            # ShelfItem / DockEdge / AppSettings ほか
│   ├── Services/          # Win32 連携・永続化・ドック制御
│   ├── ViewModels/
│   ├── Views/             # MainWindow / SettingsWindow / AboutWindow / ConfirmWindow
│   ├── Resources/         # AppResources.resx (.ja.resx)
│   └── Hyoi.csproj
├── docs/
│   ├── ARCHITECTURE.md
│   └── ROADMAP.md
├── images/                # アイコン素材
├── CLAUDE.md              # 開発ガイドライン
├── LICENSE
└── README.md              # ← このファイル
```

---

## ロードマップ

主な検討中項目（[docs/ROADMAP.md](docs/ROADMAP.md) も参照）：

- インストーラー（MSIX または Inno Setup）
- ヘルプ用 GIF アニメーション（`Avalonia.GIF` 採用）
- テキスト・URL・画像データのドロップ受付（現状はファイル／フォルダーのみ）
- 多言語対応の拡充（現状は日本語／英語）

---

## ライセンス

[MIT License](LICENSE)

Copyright © 2026 HiBARA Software, LLC

---

## クレジット

- 着想元：[Yoink for macOS](https://eternalstorms.at/yoink/mac/) by Matthias Gansrigler
- 作者：[M.Hibara](<mailto:m@hibara.jp>) / [HiBARA Software, LLC](https://hibara.jp/)
- 製品ページ：<https://hibara.jp/software/hyoi/>
