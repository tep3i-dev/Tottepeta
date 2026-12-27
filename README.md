<div align="center">

**日本語** | [English](README.en.md)

<img src="docs/images/icon.png" alt="" width="128">

# Tottepeta

<sub><i>Snap it, stick it.</i></sub>

### 録って、そのままコピー＆ペースト

画面の録画を、**メールやチャットにそのまま貼れる軽い MP4** で保存できる Windows アプリです。<br>
保存形式を 3 つから選ぶだけで、画質と容量のバランスをアプリが調整します。

![Windows 10 / 11](https://img.shields.io/badge/Windows-10%20%2F%2011-0078D4?logo=windows&logoColor=white)
![管理者権限は不要](https://img.shields.io/badge/管理者権限-不要-22C55E)
![ffmpeg 同梱](https://img.shields.io/badge/ffmpeg-同梱-6366F1)

<img src="docs/images/demo.gif" alt="Blender の画面を範囲を選んで録画し、保存画面で行き先を選んで保存するまでの流れ" width="800">

<sub>例：3D ソフトの操作を録って、そのまま手順として共有する</sub>

</div>

---

## ❋ できること

- **すぐに録画開始**：「ウィンドウ」「範囲」「全画面」から選ぶだけ
- **録画レシピは3パターン**：「メール用」（10MB 以下）、「標準」（25MB 以下）、「高画質」
- **すぐに共有**：保存したファイルを「コピー」した状態にできる。Teamsやパワポにそのまま貼り付け
- **映像の前後をカット**：いらない最初と最後を削って、映したい部分だけを残せる
- **カーソルとクリック（ON/OFF）**：クリックした場所を強調して、操作の説明が伝わりやすい動画に
- **マイクと PC の音（ON/OFF）**：説明の声も、アプリの音も一緒に録れる
- **インストール不要のポータブル版あり**：管理者権限もいらない
- **日本語と英語に対応**：Windows の表示言語が日本語なら日本語、それ以外は英語で表示。⚙ の「言語 / Language」で切り替えられる（英語では、保存するファイル名の先頭が「録画」ではなく「Recording」になる）

## ❋ 使い方

### 1. 録る

録画方法を選びます。範囲はドラッグで指定します。

<img src="docs/images/launcher.png" alt="ランチャー。ウィンドウ・範囲・全画面の大きなボタンと、マイク・PC の音・カーソルの切り替え" width="640">

録画中は小さなバーと赤い枠が出ます。**このバーと枠は録画には写りません。** 一時停止と停止はバーかホットキー（`Ctrl+Shift+Alt+P` / `Ctrl+Shift+Alt+S`）で操作します。

<img src="docs/images/recording.png" alt="録画中の画面。録画範囲を赤い枠が囲み、上に経過時間と一時停止・停止のバーが出ている" width="720">

### 2. 切って、選ぶ

前後をカットして、録画レシピを選びます。それぞれの予想サイズが表示されます。

<img src="docs/images/preview.png" alt="保存画面。動画のプレビュー、前後カットのタイムライン、メール用・標準・高画質のボタンと予想サイズ" width="720">

### 3. 送る

「コピー」を押して、メールやチャットに貼り付けるだけです。

<img src="docs/images/completion.png" alt="保存完了の画面。ファイル名と大きさ、コピー・フォルダを開くのボタン" width="560">

上の流れで実際に保存された動画です（「標準」・1.5 MB）。

https://github.com/user-attachments/assets/73db9b63-cce6-45c8-ae64-ff4b44d6a55f

## ✎ 細かい調整

### マイクと PC の音を録る

ランチャーの下の段の「マイク」「PCの音」を押して青くすると、録画と一緒に音も録ります。マイクは Windows の既定のマイクを使います。PC の音は、ウィンドウの録画ではそのアプリの音だけ、範囲と全画面では PC 全体の音です。両方をオンにすると、1 つの音声にまとめて保存します。マイクが無い PC では、「マイク」のボタンは出ません。

<img src="docs/images/launcher-toggles.png" alt="ランチャー。下の段の「マイク」「PCの音」「カーソル」がすべてオンで青くなっている" width="640">

録画中は、録画バーの停止ボタンの横に、入力ごとの音量バーが出ます。保存画面では、入力ごとに動画へ入れるかを選べます。横の音量バーで、再生している位置に音が入っているかを確かめられます。

<img src="docs/images/audio-options.png" alt="保存画面の下の部分。「マイクの音声」「PCの音」「マウスカーソルを含める」のチェックと、音量バーが並んでいる" width="720">

### カーソルとクリックを見せる

「カーソル」をオンにすると、動画の中のカーソルの周りに半透明の円が付き、クリックしたところで円が広がり、どこを押したのかが分かります。カーソルは録画に焼き込まず、保存するときに重ねます。このため、録画後でも保存画面の「マウスカーソルを含める」で、入れるか外すかを変更できます。

<img src="docs/images/cursor.gif" alt="上で保存した動画の一部。カーソルの周りに黄色い円が付き、立方体をクリックした瞬間に赤い輪が広がる" width="600">

### ランチャーを常に手前に出す

ランチャーの右下のピンを押して青くすると、ランチャーがほかのウィンドウの後ろに隠れず、いつも手前に表示されます。録りたいアプリを操作しながらでも、すぐに録画を始められます。もう一度押すと元に戻ります。

<img src="docs/images/pin.png" alt="ランチャーの右下のピンがオンで青くなり、「常に手前に表示」のヒントが出ている" width="640">

### 録画を始めるタイミングを自分で決める

はじめは、範囲を選んだらすぐに録画が始まります。準備してから録り始めたいときは、ランチャーの ⚙ の「録画の開始」で「録画バーのボタンで開始（or Ctrl+Shift+Alt+S）」を選びます。

<img src="docs/images/menu.png" alt="ランチャーの ⚙ メニュー。「録画の開始」で「範囲を選んだらすぐ」と「録画バーのボタンで（Ctrl+Shift+Alt+S）」を選べる" width="640">

すると、範囲を選んだあと録画バーが「待機中」になります。「録画開始」か `Ctrl+Shift+Alt+S` で録り始め、止めるときも同じキーです。「×」を押すと、録画をキャンセルし保存しません。

<img src="docs/images/standby.png" alt="待機中の録画バー。範囲の上に「待機中」「録画開始 Ctrl+Shift+Alt+S」と「×」のボタンが出ている" width="720">

### 映像の長さをトリミング

保存画面のタイムラインで左右のハンドルをドラッグすると、最初と最後のいらない部分を削れます。残す範囲と長さがタイムラインの右下に出て、予想サイズも残した長さで出し直されます。削れるのは前後だけで、途中を抜くことはできません。

<img src="docs/images/trim.png" alt="前後のトリム。タイムラインの左右のハンドルを内側に寄せ、0:05.7 から 0:26.2 までの 20.4 秒を残している。予想サイズは残した長さで表示されている" width="720">

### 映したい範囲だけ切り抜く

映像の一部だけを送りたいときは、「映像を切り抜く」にチェックを入れます。映像の上に枠が出るので、四隅や辺をドラッグして大きさを、枠の内側をドラッグして位置を決めます。枠の外でドラッグすると、枠を描き直せます。枠の外は暗く表示され、予想サイズも切り抜いたあとの大きさで出し直されます。

<img src="docs/images/crop.png" alt="映像を切り抜く。プレビューの上の白い枠で 3D ビューの部分だけを囲み、枠の外が暗くなっている。予想サイズは切り抜いたあとの大きさで表示されている" width="720">

## ▷ こんな場面にも

デスクトップや色んなアプリの操作の様子を録画できます。

<table>
<tr>
<td align="center" width="33%"><img src="docs/images/demo-sheet.gif" alt="表計算アプリで、売上を入力して合計を出し、グラフを作るまでの操作" width="100%"><br><sub><b>表計算の操作手順</b><br>集計とグラフの作り方</sub></td>
<td align="center" width="33%"><img src="docs/images/demo-paint.gif" alt="ペイントで、太陽・家・丘を描いていく操作" width="100%"><br><sub><b>絵描きの操作過程</b><br>パレットや機能の使い方</sub></td>
<td align="center" width="33%"><img src="docs/images/demo-solitaire.gif" alt="ソリティアで、カードを動かして組札に置いていく操作" width="100%"><br><sub><b>ゲームの操作画面</b><br>チュートリアル用</sub></td>
</tr>
</table>

## ⇩ ダウンロード

[Releases](../../releases/latest) から、どちらか 1 つをダウンロードしてください。

| | ファイル | こんな人に |
|---|---|---|
| **ポータブル版** | `Tottepeta-<版>-portable.zip` | 展開して `Tottepeta.exe` を起動するだけ。USB メモリにも入れられます |
| **インストーラー版** | `Tottepeta-<版>-setup.exe` | スタートメニューから起動したい人に。管理者権限はいりません |

どちらにも書き出し用の ffmpeg が入っているので、ほかに準備するものはありません。
ポータブル版は、展開したフォルダごと使ってください（`Tottepeta.exe` だけを別の場所に移すと、ffmpeg が見つからなくなり動かなくなります）。

> [!NOTE]
> コード署名はまだないため、初めて起動するときに Windows の SmartScreen が警告を出すことがあります。「詳細情報」→「実行」で起動できます。

### 動作環境

- Windows 10 バージョン 2004（ビルド 19041）以降、または Windows 11
- 書き出しには、PC の GPU（NVIDIA / AMD / Intel）か、Windows 標準のエンコーダを使います

## ➢ あるかもしれない質問

<details>
<summary>録画バーや赤い枠が動画に写りませんか？</summary>

写りません。Windows の機能で録画の対象から外しています（Windows 10 バージョン 2004 以降）。
</details>

<details>
<summary>どの GPU を使っているか知りたい</summary>

⚙ →「アプリについて」の「書き出し」の行に、「この PC の AMD GPU（AMF）」のように表示されます。
</details>

<details>
<summary>録画中にアプリが落ちたら？</summary>

次に起動したとき、途中までの録画を復元できます。原因は ⚙ →「ログを開く」のログで追えます。
</details>

<details>
<summary>自分で用意した ffmpeg を使いたい</summary>

環境変数 `TOTTEPETA_FFMPEG` に ffmpeg.exe のパスを指定すると、同梱のものより優先して使います。
</details>

## ❯ 開発者向け

<details>
<summary>ビルドと実行、構成、リリース手順</summary>

### ビルドと実行

.NET 10 SDK が必要です（`global.json` で 10.0.4xx に固定）。

```powershell
dotnet test tests/Tottepeta.Core.Tests
dotnet run --project src/Tottepeta.App
```

書き出しには ffmpeg が必要です。環境変数 `TOTTEPETA_FFMPEG`、exe の隣の `ffmpeg\ffmpeg.exe`（同梱）、PATH の順に探し、
最初に書き出せたものを使います（エンコーダは GPU / Windows 標準。指定した ffmpeg に libx264 があればそれを使う）。開発中は PATH の ffmpeg が使われます。

### 構成

| プロジェクト | 役割 |
|---|---|
| `src/Tottepeta.Core` | プラットフォームに依存しないロジック（ビットレートの逆算、ffmpeg の引数、収録パイプライン、カーソル合成）。macOS 版への移植対象 |
| `src/Tottepeta.Windows` | Windows.Graphics.Capture / Media Foundation / Win32 の実装 |
| `src/Tottepeta.App` | WPF の画面。Core のインターフェースに Windows の実装を渡すだけ |
| `tests/Tottepeta.Core.Tests` | Core の単体テスト |
| `spikes/Tottepeta.Spike` | 技術検証用のコンソール（`probe` / `record-*` / `export` / `clipboard` / `mic-test`） |

仕様は [docs/screenrec-spec.md](docs/screenrec-spec.md)、実装プランと検証結果・判断の記録は [docs/implementation-plan.md](docs/implementation-plan.md)（§5）にあります。

### 配布（GitHub Releases）

`v*` のタグを push すると、`release` ワークフローが LGPL 版の ffmpeg を同梱したポータブル zip とインストーラーを作り、下書きのリリースに置きます。
ffmpeg のソース一式は `ffmpeg-deps-*` リリースに置いたままにし、リリースノートと `ffmpeg\README.txt` から URL で案内します（参照している `ffmpeg-deps-*` リリースは消さないこと）。

同梱する ffmpeg は、先に `ffmpeg-deps` ワークフロー（手動実行）で最小構成をビルドしてリリースに置き、そのタグと SHA256 を `build/ffmpeg/deps.json` に書きます。
版は `build/ffmpeg/versions.env` で固定しています。手元で作る場合は次のとおりです。

```
pwsh build/package.ps1 -Version 0.1.0 -FfmpegZip <ffmpeg-lgpl-win64.zip> -FfmpegSourceUrl <ffmpeg-deps リリースの URL> -Installer
```

### 依存ライブラリ

依存は最小限にしています。

| パッケージ | 理由 |
|---|---|
| Vortice.Direct3D11 / Vortice.MediaFoundation（MIT） | WGC のフレームを読み戻す D3D11 と、収録用の SinkWriter を C# から使うため |
| xUnit（テストのみ） | 単体テスト |

WinRT（Windows.Graphics.Capture）は `net10.0-windows10.0.22621.0` TFM に含まれる C#/WinRT の投影を使い、追加のパッケージはありません。
</details>

## ♡ 応援する

Tottepeta は無料で使えるオープンソースのアプリです。気に入ったら、次の方法で応援してもらえるとうれしいです。

- **BOOTH**：応援版（中身はここで配っているものと同じです）… 準備中
- **GitHub Sponsors**：… 準備中

## § ライセンス

Tottepeta は [MIT License](LICENSE) で公開しています。
ただし「Tottepeta」「録ってペタッ」の名前とロゴ（アイコン）は MIT License の対象外です。改変版や派生版を配るときは、別の名前とアイコンにしてください。

同梱しているソフトウェア（ffmpeg〔LGPL v2.1 以降〕ほか）のライセンスは [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md) にまとめています。
