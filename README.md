# Tottepeta

学校・会社の資料作成のための画面録画アプリ（Windows 版 MVP）。
録画そのものではなく「そのまま配れるファイルを作ること」が目的で、録画後に宛先（メール用 / 標準 / 高画質）を選ぶと、上限サイズに収まる MP4 を書き出します。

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

.NET 8 SDK が必要です（`global.json` で 8.0.4xx に固定）。

```powershell
dotnet test tests/Tottepeta.Core.Tests
dotnet run --project src/Tottepeta.App
```

書き出しには ffmpeg が必要です。exe の隣の `ffmpeg\ffmpeg.exe` を最優先で使い、開発時は環境変数 `TOTTEPETA_FFMPEG` か PATH 上の ffmpeg を使います。

### ポータブル zip

```powershell
pwsh build/package.ps1 -FfmpegDir <同梱する ffmpeg のフォルダ> -Version 0.1.0
```

`artifacts/` に単一 exe（自己完結）+ `ffmpeg\` + `THIRD-PARTY-NOTICES.md` の zip ができます。
同梱する ffmpeg は libx264 を含む GPL ビルドです（別の実行ファイルとして同梱。プラン §5.2-1 を参照）。配布時は `ffmpeg\` に LICENSE とソースコードの入手方法を入れてください。

## 依存ライブラリ

依存は最小にしています。追加したのは次のものだけです。

| パッケージ | 理由 |
|---|---|
| Vortice.Direct3D11 / Vortice.MediaFoundation (MIT) | WGC のフレームを読み戻す D3D11 と、Stage1 収録の SinkWriter を C# から使うため。SharpDX は開発終了。素の COM interop で書くと数千行になる |
| xUnit（テストのみ） | 単体テスト |

WinRT（Windows.Graphics.Capture）は `net8.0-windows10.0.22621.0` TFM に含まれる C#/WinRT の投影を使い、追加パッケージはありません。
