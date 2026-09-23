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

- [x] `Windows.Graphics.Capture` で全画面/単一ウィンドウをキャプチャし、フレームを取得できることを確認
      （self-contained exe から MSIX なしで WinRT API を呼べるか、が最大の懸念点）
- [x] Media Foundation SinkWriter でH.264ハードウェアエンコード（NVENC/QSV/AMF）が可能な環境かを判定するコードを書く
- [x] 上記2つを繋ぎ、キャプチャ→SinkWriter→MP4ファイル保存が最小構成で通ることを確認
- [ ] ffmpeg (LGPL shared build) の入手元を確定し、`-pix_fmt yuv420p -movflags +faststart` でのCRFエンコードをコマンドラインで検証
      — コマンドの検証は済み（faststart で moov が先頭）。入手元は §5.2-1 で要判断
- [ ] `CF_HDROP` でのクリップボードファイルコピーをコンソールから検証（Explorer / Teams / Outlook 貼付確認）
      — CF_HDROP 格納は確認済み。Explorer / Teams / Outlook への実貼り付けは手動確認待ち

### M1：キャプチャ基盤

- [x] `IScreenCapturer` / `IRecordingEncoder` インターフェース定義（Tottepeta.Core）
- [x] WGCベースの全画面キャプチャ実装（Tottepeta.Windows）
- [x] SinkWriterラッパー実装（等倍・fps24固定・高ビットレート可変品質）
- [x] 一時ファイル出力先の作成・24時間超過分の起動時クリーンアップ
      — 仕様§4 に従い**終了時**に実施（§5.2-5）
- [x] 最小UI（ボタン1つで録画開始→停止→MP4保存）で疎通確認
      — スパイクで確認後、本 UI で置き換え

### M2：範囲選択とランチャーUI

- [x] `CaptureTarget` 判別（Window / Region / Monitor）とWGC実装の拡張
- [x] ランチャー画面：ウィンドウ/範囲/全画面の3ボタン＋マイクON/OFFトグルのみ
- [x] ウィンドウ選択時のサムネイル一覧
      — 実装済み。実機での目視確認待ち
- [x] 範囲選択時の暗転オーバーレイ＋ドラッグ矩形選択＋ピクセルサイズ表示
      — 実装済み。混在 DPI 環境でのドラッグ操作は手動確認待ち
- [x] 複数モニタ時のモニタ選択（単一時は即開始）
- [x] 録画中オーバーレイ：最前面・ドラッグ移動・経過時間・停止/一時停止・赤枠表示・自身が録画に映り込まないこと
      — 停止・一時停止は UI Automation の E2E で確認済み
- [x] ホットキー `Ctrl+Shift+S` / `Ctrl+Shift+P`
      — RegisterHotKey で実装（フックではない）。実キー操作は手動確認待ち

### M3：書き出しパイプライン

- [x] `IBitrateCalculator` 実装＋単体テスト（§3参照、UI結合前に完了させる）
- [x] `IExportTranscoder`（ffmpegプロセス起動、進捗パース）実装
- [x] プリセット3種のUI（各ボタンに予想ファイルサイズ表示、トリム変更時に再計算）
- [x] 「収まらない場合」のエラーメッセージ表示

### M4：プレビューとトリム

- [x] プレビュー画面（動画表示＋タイムライン、前後トリムハンドルのみ）
- [x] 保存先ダイアログ→エンコード進捗表示
- [x] 完了画面（ファイルサイズ・保存先表示、コピー/フォルダを開く/新しく録画）
- [x] `IClipboardFileWriter` のUI結合

### M5：仕上げ

- [x] マイク音声収録（既定デバイスのみ、デバイス選択UIなし）
- [x] `GetCursorPos` + `GetAsyncKeyState` 60Hzポーリングによるカーソル/クリック合成描画
      — 描画は単体テスト済み。録画上の見た目は手動確認待ち
- [x] `IHardwareEncoderProbe` によるlibx264自動フォールバック（`-preset veryfast`、UI表示なし）
      — HW 判定は実装済み（AMDh264Encoder を検出）。Stage1 の代替は MF 標準ソフトウェアエンコーダ（§5.2-4）
- [ ] ポータブルzipビルド（単一exe + 隣接ffmpeg + ライセンス表記ファイル）
      — `build/package.ps1` は完成。同梱 ffmpeg が未確定（§5.2-1）
- [ ] 非機能要件の実測（起動2秒以内、CPU使用率、管理者権限不要の確認）
      — 起動 初回1.8s / 2回目以降0.5s、録画中 CPU 2.5%（3440×1440）、asInvoker・レジストリ不使用・通信なし。標準ユーザーでの確認は手動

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
6. **高画質の予想サイズ**はサイズ上限が無いため、0.04 bpp の概算値で表示する。短い録画では、メール用・標準の実サイズが予想（≒上限）を大きく下回ることがあるため、この2つは「最大 ○MB」と表示する。
7. **【要判断】ReadyToRun**：仕様§3 は ReadyToRun の単一 exe だが、実測では単一 exe 化すると Windows SDK の投影 DLL まで R2R され、exe が 181MB → 243MB、初回起動が 1.8 秒 → 5.1 秒になり非機能要件（2秒以内）を満たさない。`build/package.ps1` は既定で R2R を使わず（.NET ランタイム自体は R2R 済み）、`-ReadyToRun` で切り替えられる。配布サイズをさらに下げるには、C#/WinRT で WGC 周りだけの投影を生成し SDK 投影（25MB）を外す案がある（Microsoft.Windows.CsWinRT の追加が必要）。
8. **マウスカーソルの有無の切り替え（仕様追加・2026-09-23 指示）**：ランチャー・範囲のドラッグ画面・モニタ選択とトリム画面に「マウスカーソルを含める」を置いた（ウィンドウ一覧からは指示により外した）。切り替わるのはカーソル本体と強調表示（円・リップル）の両方。
   - 録画後に変えられるよう、Stage1 ではカーソルを焼き込まず（WGC の `IsCursorCaptureEnabled = false`）、位置・表示・形状・クリックを `CursorTrack` に記録する
   - 書き出し時に「含める」なら、256×256 のカーソル用スプライトを標準入力から ffmpeg に渡し、`overlay` の位置を `sendcmd` でフレームごとに動かして合成する。再エンコードは増えないので文字の画質は変わらない
   - 録画前の選択は初期値で、トリム画面の値が最終。どちらで変えても次回に引き継ぐ（`settings.json` の `IncludeCursor`）。単一モニタの全画面は選択画面が出ないため、トリム画面でのみ選ぶ
   - 反転表示のカーソル（I ビーム等）は背景に応じた反転ができないため、濃い灰色で描く
   - Windows 10 1903〜1909 は `IsCursorCaptureEnabled` が無く、実カーソルが映像に残る（OFF にしても消えない）
9. **PC の音の録音と音量メーター（仕様追加・2026-09-23 指示）**：ランチャーに「PCの音も録音する」を置き、録画中オーバーレイの停止ボタンの横に入力ごとの音量バーを出す。
   - WASAPI ループバックで 48kHz / 16bit / ステレオに変換させて受け取る（`WasapiLoopbackCapturer`）。ウィンドウ録画ではそのプロセスツリーの音だけ（プロセス単位ループバック、Windows 10 20348 以降）。使えなければ PC 全体に切り替える
   - UWP アプリなど、ウィンドウの持ち主と音を出すプロセスが別系統のアプリでは、ウィンドウ録画で音が入らないことがある
   - Stage1 の MP4 は映像のみ。音声は入力ごとに隣の WAV（`*.mic.wav` / `*.system.wav`、PCM 16bit 48kHz、マイクはモノラル・PC の音はステレオ）に録る。ループバックは無音の間データが来ず、マイクは起動に約 1 秒かかるため、遅れた分と末尾の途切れを無音で埋めて映像と同じ長さに揃える
   - トリム画面で入力ごとに「含める」を選べる（録画ごと。次回へは引き継がない）。プレビューは入力ごとの WAV を映像に合わせて鳴らし、含めない入力はミュート。120ms 以上ずれたら位置を合わせ直す
   - 書き出しは選んだ WAV だけを ffmpeg に渡す。2つなら `pan` で両方ステレオに揃えてから `amix`（`normalize=0` で和をそのまま使う。既定の平均化だと片方が無音の区間で音量が半分になる）。1つならそのまま。音声の有無で予想サイズも変わる
   - 実機確認：PC 全体・自プロセスのループバックでテスト音を検出、別プロセス指定では無音。マイク＋自プロセスで 4 秒録画 → 両方 / マイクのみ / PC のみ / なし の4通りで書き出し、音の位置とレベルが想定どおり（両方はステレオ、PC のみと同じ -8.5dB）
   - メーターは -60〜0dBFS を線形表示、-3dB 付近で橙色。一時停止中も振れる

---

## 6. 受け入れ基準（原文のまま、進捗チェック用）

- [ ] 1080pのスライド資料を3分録画し、「メール用」で書き出すと10MB以下になる
      — 合成素材で 7.8MB を確認（§5.1）。実スライドでの確認は手動
- [ ] 上記の出力で、12ptの本文テキストが判読できる（滲み・ブロックノイズが出ていない）
      — 合成素材では判読可。実スライドでの確認は手動
- [ ] 出力MP4をPowerPointに挿入して再生できる
- [ ] 出力MP4をTeamsとOutlookに貼付できる
- [ ] 完了画面の「コピー」後、エクスプローラでCtrl+Vするとファイルが複製される
      — E2E で CF_HDROP 格納を確認。Explorer での貼り付けは手動
- [ ] 管理者権限のない標準ユーザーアカウントで、インストールなしに起動・録画・書き出しができる
- [x] 録画開始までの操作が3クリック以内
- [x] アプリ内に設定画面が存在しない

---

## 7. 非対象機能（再掲・実装しないことの確認用）

設定画面、GIF書き出し、中抜きカット・テロップ・ズーム、
クラウド共有・アカウント・ログイン、macOS対応（後続）、自動更新機能。

「あると便利」という理由でこれらに着手しない。着手が必要と判断した場合は先に確認を取る。
