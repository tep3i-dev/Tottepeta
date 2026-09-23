# Tottepeta 実装プラン（Windows版 MVP）

## 0. 位置づけ

このドキュメントは `screenrec-spec.md`（原仕様書）を、実装に着手できる単位まで分解し直したものです。
**原則・MVPスコープ・受け入れ基準の内容そのものは変更していません。** 記述に矛盾が生じた場合は `screenrec-spec.md` を正とします。

このドキュメントの目的は以下の2点です。

1. 原則5「文章で判断が割れそうな箇所」を、着手前に確認すべき事項として明示する
2. マイルストーン（M1〜M5）を、実際にコミット単位で進められるタスクまで分解する

---

## 1. プロジェクト構成（提案）

原則「キャプチャ処理とエンコード処理はインターフェースで分離する」を成立させるため、
Windows依存コードとドメインロジックをプロジェクトレベルで分離する。

```
Tottepeta.sln
├── src/
│   ├── Tottepeta.App/          # WPF, エントリポイント, 画面(View/ViewModel)
│   ├── Tottepeta.Core/         # プラットフォーム非依存のドメインロジック
│   └── Tottepeta.Windows/      # WGC / Media Foundation / P/Invoke 実装
├── tests/
│   └── Tottepeta.Core.Tests/   # ビットレート逆算・トリム計算など純粋ロジックのテスト
├── tools/
│   └── ffmpeg/                 # 同梱ffmpeg (LGPL shared build) + LICENSE
└── docs/
```

- `Tottepeta.Core` は Windows API に依存しないインターフェースと計算ロジックのみを置く。
  macOS版着手時に移植対象となるのはこの層。
- `Tottepeta.Windows` が `Tottepeta.Core` のインターフェースを実装する。
- `Tottepeta.App` は `Tottepeta.Windows` の実装をDIで注入するだけで、UIロジックとキャプチャ実装を混在させない。

---

## 2. ドメインインターフェース設計

| インターフェース | 役割 | 実装場所 |
|---|---|---|
| `IScreenCapturer` | ウィンドウ/範囲/全画面のキャプチャ開始・停止・一時停止 | Tottepeta.Windows (WGC) |
| `IRecordingEncoder` | Stage1: 等倍・fps24でのリアルタイムH.264収録 | Tottepeta.Windows (Media Foundation SinkWriter) |
| `IExportTranscoder` | Stage2: トリム確定後のffmpeg本エンコード | Tottepeta.Windows (ffmpeg プロセス起動ラッパー) |
| `IBitrateCalculator` | プリセット→目標ビットレート逆算（純粋関数） | Tottepeta.Core |
| `ICursorOverlayRenderer` | カーソル位置・クリック状態をフレームに合成 | Tottepeta.Windows |
| `IClipboardFileWriter` | `CF_HDROP` でのファイルコピー | Tottepeta.Windows |
| `IHardwareEncoderProbe` | HWエンコーダ利用可否の判定とlibx264フォールバック | Tottepeta.Windows |

`Tottepeta.Core` に置くデータ契約（値オブジェクト）:

- `CaptureTarget`（Window / Region / Monitor の判別共用体相当）
- `RecordingSession`（一時ファイルパス、開始時刻、状態）
- `TrimRange`（開始/終了タイムスタンプ）
- `ExportPreset`（メール用 / 標準 / 高画質、上限バイト数）
- `ExportPlan`（`IBitrateCalculator` の出力：video_bitrate, fps, audio_bitrate, 見積もりサイズ）

---

## 3. パイプライン詳細化

```
[CaptureTarget選択]
   → IScreenCapturer.Start()
   → IRecordingEncoder が等倍/fps24/H.264で一時ファイルへ書き込み
        (%LOCALAPPDATA%\Temp\Tottepeta\<session-id>.mp4)
   → 停止
   → プレビュー画面でTrimRange決定
   → プリセット選択
        → IBitrateCalculator.Calculate(preset, duration, hasAudio) → ExportPlan
        → 300kbps未満ならfps 24→15で再計算（解像度は変更しない）
        → それでも収まらない場合は「録画が長すぎます」表示のみ、自動でどうにかしない
   → IExportTranscoder.Export(tempFile, TrimRange, ExportPlan)
        → ffmpeg起動、-pix_fmt yuv420p / -movflags +faststart 固定
   → 完了画面
        → IClipboardFileWriter.Copy(outputPath)
```

`IBitrateCalculator` は外部プロセス・I/Oを一切持たない純粋関数として実装し、
`Tottepeta.Core.Tests` でプリセット3種 × 動画長 × 音声ON/OFFの組み合わせを単体テストする。
ここが仕様の中で最もロジックが複雑な部分（§4逆算式・fps降格・下限割れ処理）であり、
UI結合前にテストで固めておく価値が高い。

---

## 4. マイルストーン別タスク分解

### M0：技術検証スパイク（コンソールアプリ、UI結合前）

原仕様書§10「P/Invoke や Media Foundation まわりは最小のコンソール実装で先に検証」に対応。
ここで詰まった場合はM1に進まず、代替案を提示して確認を取る。

- [ ] `Windows.Graphics.Capture` で全画面/単一ウィンドウをキャプチャし、フレームを取得できることを確認
      （self-contained exe から MSIX なしで WinRT API を呼べるか、が最大の懸念点）
- [ ] Media Foundation SinkWriter でH.264ハードウェアエンコード（NVENC/QSV/AMF）が可能な環境かを判定するコードを書く
- [ ] 上記2つを繋ぎ、キャプチャ→SinkWriter→MP4ファイル保存が最小構成で通ることを確認
- [ ] ffmpeg (LGPL shared build) の入手元を確定し、`-pix_fmt yuv420p -movflags +faststart` でのCRFエンコードをコマンドラインで検証
- [ ] `CF_HDROP` でのクリップボードファイルコピーをコンソールから検証（Explorer / Teams / Outlook 貼付確認）

### M1：キャプチャ基盤

- [ ] `IScreenCapturer` / `IRecordingEncoder` インターフェース定義（Tottepeta.Core）
- [ ] WGCベースの全画面キャプチャ実装（Tottepeta.Windows）
- [ ] SinkWriterラッパー実装（等倍・fps24固定・高ビットレート可変品質）
- [ ] 一時ファイル出力先の作成・24時間超過分の起動時クリーンアップ
- [ ] 最小UI（ボタン1つで録画開始→停止→MP4保存）で疎通確認

### M2：範囲選択とランチャーUI

- [ ] `CaptureTarget` 判別（Window / Region / Monitor）とWGC実装の拡張
- [ ] ランチャー画面：ウィンドウ/範囲/全画面の3ボタン＋マイクON/OFFトグルのみ
- [ ] ウィンドウ選択時のサムネイル一覧
- [ ] 範囲選択時の暗転オーバーレイ＋ドラッグ矩形選択＋ピクセルサイズ表示
- [ ] 複数モニタ時のモニタ選択（単一時は即開始）
- [ ] 録画中オーバーレイ：最前面・ドラッグ移動・経過時間・停止/一時停止・赤枠表示・自身が録画に映り込まないこと
- [ ] ホットキー `Ctrl+Shift+S` / `Ctrl+Shift+P`

### M3：書き出しパイプライン

- [ ] `IBitrateCalculator` 実装＋単体テスト（§3参照、UI結合前に完了させる）
- [ ] `IExportTranscoder`（ffmpegプロセス起動、進捗パース）実装
- [ ] プリセット3種のUI（各ボタンに予想ファイルサイズ表示、トリム変更時に再計算）
- [ ] 「収まらない場合」のエラーメッセージ表示

### M4：プレビューとトリム

- [ ] プレビュー画面（動画表示＋タイムライン、前後トリムハンドルのみ）
- [ ] 保存先ダイアログ→エンコード進捗表示
- [ ] 完了画面（ファイルサイズ・保存先表示、コピー/フォルダを開く/新しく録画）
- [ ] `IClipboardFileWriter` のUI結合

### M5：仕上げ

- [ ] マイク音声収録（既定デバイスのみ、デバイス選択UIなし）
- [ ] `GetCursorPos` + `GetAsyncKeyState` 60Hzポーリングによるカーソル/クリック合成描画
- [ ] `IHardwareEncoderProbe` によるlibx264自動フォールバック（`-preset veryfast`、UI表示なし）
- [ ] ポータブルzipビルド（単一exe + 隣接ffmpeg + ライセンス表記ファイル）
- [ ] 非機能要件の実測（起動2秒以内、CPU使用率、管理者権限不要の確認）

---

## 5. 着手前に確認したい事項（要確認）

原仕様書冒頭の「判断に迷う点は実装前に確認を求めること」に基づき、M0で結論が出るまでは
仮決めとして進め、確定した内容をこのセクションに追記していく想定。

1. **WGC + 自己完結exeの相性**：`Windows.Graphics.Capture` はWinRT APIのため、MSIXパッケージ化なしの
   self-contained exeから安定して呼び出せるかは要検証（CsWin32 / CsWinRT経由を想定）。ここが破綻する場合、
   代替キャプチャAPI（GDI BitBlt / DXGI Desktop Duplication）への切り替えを提案する必要がある。
2. **ffmpeg LGPL shared buildの入手元固定**：gyan.dev や BtbN のビルドなど、LGPLかつ不要エンコーダを
   削ったビルドをどこから取得し同梱するか。ライセンス表記ファイルの同梱方法も含めて確定させる。
3. **Media Foundation P/Invokeのラッパー選定**：SharpDXは開発終了のため、`Vortice.Windows` を使うか
   素のP/Invokeで書くかを最初に決める（M0での検証結果次第）。
4. **DPIスケーリング・マルチモニタ座標系**：範囲選択のドラッグ矩形とWGCのキャプチャ座標系が
   モニタ間で異なるDPIでもズレないか、M2着手前に確認する。

### 5.1 M0 検証結果（2026-09-23, Windows 11 26200 / AMD RX 7900 XTX / 3モニタ混在DPI）

`spikes/Tottepeta.Spike` で確認した結果。

| # | 項目 | 結果 |
|---|---|---|
| 1 | WGC + 自己完結 exe | **可**。MSIX なしで `IGraphicsCaptureItemInterop` から HWND/HMONITOR のキャプチャを作成できた。追加パッケージ不要（`net8.0-windows10.0.22621.0` TFM 同梱の CsWinRT 投影を使用）。3440×1440 全画面で CPU 2.5% |
| 2 | ffmpeg 入手元 | **未確定・要判断（下記 5.2）** |
| 3 | MF ラッパー | **Vortice.Direct3D11 / Vortice.MediaFoundation 3.8.3 に決定**（MIT、現役）。SinkWriter は RGB32 入力 → AMF (AMDh264Encoder) で H.264 High / yuv420p / 24fps の MP4 を出力。GDI スクリーンショットとの比較で上下・色順とも正しいことを確認（PSNR 34dB、反転時 15dB） |
| 4 | DPI・マルチモニタ座標 | PMv2 で `EnumDisplayMonitors` / WGC とも物理ピクセルで一致。負座標のサブモニタでの範囲録画も正常。範囲選択 UI 側の座標変換は M2 で確認する |

その他の検証:
- `CF_HDROP` コピー：`Clipboard.ContainsFileDropList()` で確認済み。エクスプローラ / Teams / Outlook への実貼り付けは手動確認が必要
- マイク：既定デバイスの起動に約 1.1 秒かかるため、遅れた分を無音で埋めて映像クロックに同期させる実装にした（音声 3.09s / 映像 3.08s）
- 受け入れ基準 1・2 の代替検証：合成した 1080p・3分・16px 本文のスライド素材を「メール用」で書き出し → **7.8MB、24fps 維持、SSIM 0.999999、本文判読可**。実際のスライド録画での確認は手動で行う

### 5.2 仕様上の判断（仮決めで実装済み。変更する場合は指示を）

1. **【要判断】libx264 は GPL であり、LGPL ビルドの ffmpeg には含まれない。**
   仕様の「LGPL ビルドを同梱」と「CRF・2パス（= libx264 前提）」「libx264 フォールバック」は両立しない。候補:
   - (a) GPL ビルドの ffmpeg を**別プロセスとして**同梱する。本体は子プロセスとして起動するだけなので本体のライセンスには波及しないと一般に解されるが、ffmpeg のソース入手手段の提示と GPL 表記の同梱が必要
   - (b) LGPL ビルド + `h264_mf`（Windows 標準の MF エンコーダ）。ライセンスは要件どおりになるが、CRF・2パスが使えず、低ビットレート時の文字の可読性（原則4）が落ちる見込み
   - (c) LGPL ビルド + OpenH264（BSD）。(b) と同じく画質面で不利
   現状のコードは **libx264 前提**（`FfmpegArguments.VideoCodec`）で、同梱物はまだ無い。開発時は PATH 上の ffmpeg を使う。
2. **「10MB」は 10,000,000 バイト**として扱う（10MiB より厳しい側に倒す）。
3. **fps 降格後の下限**：逆算式は fps に依存しないため、300kbps を「1フレームあたり 12.5kbit」と解釈し、15fps 時の下限を 187.5kbps とした。
4. **Stage1 のフォールバック**：SinkWriter はハードウェア MFT が無ければ Windows 標準のソフトウェア H.264 MFT を自動で使うため、Stage1 で libx264 は使わない。Stage2 は常に libx264（CPU）。
5. **中間ファイルの削除タイミング**：仕様§4 に従いアプリ**終了時**に 24 時間以上前のものを削除する（プランの「起動時」より仕様を優先）。
6. **高画質の予想サイズ**はサイズ上限が無いため、0.04 bpp の概算値で表示する。短い録画では、メール用・標準の実サイズが予想（≒上限）を大きく下回ることがある。

---

## 6. 受け入れ基準（原文のまま、進捗チェック用）

- [ ] 1080pのスライド資料を3分録画し、「メール用」で書き出すと10MB以下になる
- [ ] 上記の出力で、12ptの本文テキストが判読できる（滲み・ブロックノイズが出ていない）
- [ ] 出力MP4をPowerPointに挿入して再生できる
- [ ] 出力MP4をTeamsとOutlookに貼付できる
- [ ] 完了画面の「コピー」後、エクスプローラでCtrl+Vするとファイルが複製される
- [ ] 管理者権限のない標準ユーザーアカウントで、インストールなしに起動・録画・書き出しができる
- [ ] 録画開始までの操作が3クリック以内
- [ ] アプリ内に設定画面が存在しない

---

## 7. 非対象機能（再掲・実装しないことの確認用）

設定画面、システム音声（ループバック）録音、GIF書き出し、中抜きカット・テロップ・ズーム、
クラウド共有・アカウント・ログイン、macOS対応（後続）、自動更新機能。

「あると便利」という理由でこれらに着手しない。着手が必要と判断した場合は先に確認を取る。
