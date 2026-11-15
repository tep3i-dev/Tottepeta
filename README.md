# Tottepeta

学校・会社の資料作成のための画面録画アプリ（Windows 版 MVP）。
録画そのものではなく「そのまま配れるファイルを作ること」が目的で、録画後に宛先（メール用 / 標準 / 高画質）を選ぶと、上限サイズに収まる MP4 を書き出します。

動作環境：Windows 10 バージョン 2004（ビルド 19041）以降。それより前の版では録画バーと録画範囲の赤枠が映像に映り込みます。

- 仕様：[docs/screenrec-spec.md](docs/screenrec-spec.md)
- 実装プランと検証結果・仕様上の判断：[docs/implementation-plan.md](docs/implementation-plan.md)（§5）

## 構成

| プロジェクト | 役割 |
|---|---|
| `src/Tottepeta.Core` | プラットフォーム非依存のドメインロジック（ビットレート逆算、ffmpeg 引数、収録パイプライン、カーソル合成）。macOS 版の移植対象 |
| `src/Tottepeta.Windows` | Windows.Graphics.Capture / Media Foundation / Win32 の実装 |
| `src/Tottepeta.App` | WPF の画面。Core のインターフェースに Windows 実装を注入するだけ |
| `tests/Tottepeta.Core.Tests` | Core の単体テスト |
| `spikes/Tottepeta.Spike` | M0 技術検証用コンソール（`probe` / `record-*` / `export` / `clipboard` / `mic-test`） |

## ビルドと実行

.NET 10 SDK が必要です（`global.json` で 10.0.4xx に固定）。

```powershell
dotnet test tests/Tottepeta.Core.Tests
dotnet run --project src/Tottepeta.App
```

書き出しには ffmpeg が必要です。exe の隣の `ffmpeg\ffmpeg.exe`（同梱版）、環境変数 `TOTTEPETA_FFMPEG`、PATH の順に探し、
機能（libx264 / GPU / Windows 標準のエンコーダ）を確かめてから書き出し方を決めます。libx264 のある ffmpeg を最優先します。

### 配布（GitHub Releases）

`v*` のタグを push すると `release` ワークフローが、ffmpeg の同梱3通り × ポータブル zip・インストーラーを下書きのリリースに置きます。

| 版 | 同梱する ffmpeg | 書き出し |
|---|---|---|
| `-gpl`（おすすめ） | GPL 版（libx264 入り） | 最も高画質（画質基準＋上限時は2パス） |
| `-lgpl` | LGPL 版 | GPU / Windows 標準のエンコーダ（同じ容量では画質が下がる） |
| （なし） | なし | ユーザーが入れた ffmpeg（例：`winget install Gyan.FFmpeg`） |

同梱する ffmpeg は、先に `ffmpeg-deps` ワークフロー（手動実行）で最小構成をビルドしてリリースに置き、そのタグと SHA256 を `build/ffmpeg/deps.json` に書きます。
版は `build/ffmpeg/versions.env` で固定しています。手元で作る場合:

```
pwsh build/package.ps1 -Version 0.1.0 -Variant gpl -FfmpegZip <ffmpeg-gpl-win64.zip> -Installer
```

## 依存ライブラリ

依存は最小にしています。追加したのは次のものだけです。

| パッケージ | 理由 |
|---|---|
| Vortice.Direct3D11 / Vortice.MediaFoundation (MIT) | WGC のフレームを読み戻す D3D11 と、Stage1 収録の SinkWriter を C# から使うため。SharpDX は開発終了。素の COM interop で書くと数千行になる |
| xUnit（テストのみ） | 単体テスト |

WinRT（Windows.Graphics.Capture）は `net10.0-windows10.0.22621.0` TFM に含まれる C#/WinRT の投影を使い、追加パッケージはありません。
