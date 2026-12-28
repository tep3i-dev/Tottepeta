# Tottepeta 実装プラン（Windows版 MVP）

## 0. 位置づけ

このドキュメントは `screenrec-spec.md`（原仕様書）を、実装に着手できる単位まで分解し直したものです。
**原則・MVPスコープ・受け入れ基準の内容そのものは変更していません。** 記述に矛盾が生じた場合は `screenrec-spec.md` を正とします。

このドキュメントの目的は以下の2点です。

1. 原則5「文章で判断が割れそうな箇所」を、着手前に確認すべき事項として明示する
2. マイルストーン（M1〜M5）を、実際にコミット単位で進められるタスクまで分解する

---

## 1. プロジェクト構成

原則「キャプチャ処理とエンコード処理はインターフェースで分離する」を成立させるため、
Windows依存コードとドメインロジックをプロジェクトレベルで分離する。

```
Tottepeta.sln
├── src/
│   ├── Tottepeta.App/          # WPF, エントリポイント, 画面(View/ViewModel)
│   ├── Tottepeta.Core/         # プラットフォーム非依存のドメインロジック
│   └── Tottepeta.Windows/      # WGC / Media Foundation / P/Invoke 実装
├── tests/
│   └── Tottepeta.Core.Tests/   # 書き出しの計画・ffmpeg の引数など純粋ロジックのテスト
├── spikes/                     # 技術検証用のコンソール
├── build/                      # 配布物の作成（package.ps1、installer/、同梱する ffmpeg のビルド ffmpeg/）
├── tools/                      # 開発時の検証用の ffmpeg の取得（fetch-ffmpeg.ps1。配布物には使わない）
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
| `IExportAnalyzer` | 予想サイズを出すための録画の解析 | Tottepeta.Windows（`FfmpegExportTranscoder`） |
| `IExportPlanner` | プリセット→画質・ビットレート・予想サイズの計画（純粋関数） | Tottepeta.Core |
| `IAudioCapturer` | マイク・PC の音の録音 | Tottepeta.Windows |
| `ICursorStateSource` | カーソルの位置・形状・クリックの取得（合成用の描画は Core の `CursorOverlayRenderer`） | Tottepeta.Windows |
| `IClipboardFileWriter` | `CF_HDROP` でのファイルコピー | Tottepeta.Windows |
| `IHardwareEncoderProbe` | HWエンコーダ利用可否の判定 | Tottepeta.Windows |

`Tottepeta.Core` に置くデータ契約（値オブジェクト）:

- `CaptureTarget`（Window / Region / Monitor の判別共用体相当）
- `RecordingResult`（録画の結果）
- `TrimRange`（開始/終了タイムスタンプ）
- `ExportPreset`（メール用 / 標準 / 高画質、上限バイト数）
- `ExportPlan`（`IExportPlanner` の出力）

---

## 3. パイプライン詳細化

> 着手時の案。書き出しの方針は §5.2-11 で見直し、`IBitrateCalculator` は `IExportPlanner` に置き換えた。今の方針は §5.2-11 以降を参照。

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
- [x] ffmpeg (LGPL shared build) の入手元を確定し、`-pix_fmt yuv420p -movflags +faststart` でのCRFエンコードをコマンドラインで検証
      — コマンドの検証は済み（faststart で moov が先頭）。入手元は §5.2-1 / -12 で確定：自前でビルドした LGPL 版・GPL 版を `ffmpeg-deps-*` リリースから同梱し、版は `build/ffmpeg/deps.json` で固定
- [x] `CF_HDROP` でのクリップボードファイルコピーをコンソールから検証（Explorer / Teams / Outlook 貼付確認）
      — CF_HDROP 格納は確認済み。Explorer / Teams / Outlook への実貼り付けは §6 受け入れ基準の手動確認に移した（§5.3）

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
- [x] ホットキー `Ctrl+Shift+Alt+S` / `Ctrl+Shift+Alt+P`（当初の `Ctrl+Shift+S` / `P` から M6 で変更）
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
- [x] ポータブルzipビルド（単一exe + 隣接ffmpeg + ライセンス表記ファイル）
      — `build/package.ps1` と `release` ワークフローで LGPL 版同梱の zip・インストーラーを作る（§5.2-13。以前は 3 通り）。v0.1.0 の下書きのリリースに zip・インストーラーが揃っている（§5.2-12）
- [ ] 非機能要件の実測（起動2秒以内、CPU使用率、管理者権限不要の確認）
      — 起動 初回1.8s / 2回目以降0.5s、録画中 CPU 2.5%（3440×1440）、asInvoker・レジストリ不使用・通信なし。標準ユーザーでの確認は手動

### M6：堅牢化（2026-11 のコード点検で見つかった弱点、重い順）

- [x] 録画中のエラーで落ちない：フレーム書き込み（`RecordingPipeline`）とマイク書き込み（`MfMicrophoneCapturer`）の別スレッドの例外を受け止め、それまでの分を確定して録画を止める。開始時に空き容量を確かめる
- [x] アプリ全体の未処理例外ハンドラ（`App.xaml.cs`）。保存ボタンの処理（`PreviewWindow`）を try の内側に入れる
- [x] リリース版でもエラーをログファイルに残す。書き出し失敗時の ffmpeg のエラー出力を残し、画面にも要点を出す
- [ ] NVIDIA / Intel の GPU エンコーダの画質設定（`EncoderSettings`）を実機で確かめる（実機が要る）
      — 起動時の試し書きを書き出しと同じ引数で行うようにした。通らない設定のエンコーダは使わず、次の候補（Windows 標準）に回る。画質の対応（`GpuQpOffset`）の実測は実機待ち
- [x] 中間ファイルが溜まらないようにする（保存せずに閉じた録画の扱い）
      — 書き出した後・保存せずに閉じた後はその場で消す。消せなかったものと落ちたときの取り残しは終了時の 24 時間超の掃除（§5.2-5）に任せる
- [x] ホットキーの登録失敗を知らせる。録画対象のアプリと重なるキーの見直しは仕様の判断
      — 登録失敗は録画バーのボタンの説明とログで知らせる。キーは Ctrl+Shift+Alt+S / P に変更
- [x] 細かい点：push / PR で動く CI、対応 OS の下限、アプリ内の版数表示
      — CI は `.github/workflows/ci.yml`。下限は Windows 10 2004（19041）に上げ、それより前は起動時に知らせる。版はランチャーのタイトルに出す

#### M6-2：録画中にアプリごと落ちた件（2026-12-05 報告、ブランチ `fix/crash-recovery`）

報告：ffmpeg が圧縮しているコンソールのウィンドウを録画中に、アプリごと消えた。ログにも Windows のイベントログにも痕跡が無く、原因は特定できていない（.NET の未処理例外なら `tottepeta.log` に残るので、ネイティブ側の異常終了か、ログに書けない状況だったと見ている）。中間ファイルも残っていなかった。

決めたこと：
- [x] 原因を追えるようにする：録画の開始・停止・対象の喪失・書き出しの開始と結果をログに残す。起動中の印（`%LOCALAPPDATA%\Tottepeta\running.json`）を置き、正常終了で消す。次の起動で印が残っていれば異常終了としてログに書き、その時間帯の Windows のイベントログ（Application Error / .NET Runtime）の内容もログへ写す
- [x] 落ちにくくする：WGC のフレーム受け取り（別スレッド）の例外を受け止め、録画を止めてそれまでの分を残す（`IScreenCapturer.Failed`）
- [x] 録画データをなくさない：収録ファイルを断片化 MP4（fMP4）にし、途中で落ちても書けた分は読めるようにする。録画ごとに中間ファイルの隣へ記録（`<録画名>.json`：大きさ・拡大率・音声・経過時間）を置き、次の起動で残っていれば「前回の録画を復元」を出してプレビューを開く。WAV はヘッダを長さに合わせて直す。カーソルの軌跡は復元しない
- [x] ログを開けるようにする：ランチャーの右下に「ログを開く」（エクスプローラでログファイルを選んだ状態で開く）
- [x] 完了画面：「新しく録画」→「トップ画面に戻る」（青枠のボタン）、「閉じる」→「アプリ終了」

確かめたこと：fMP4 を 4 秒目で強制終了（`Environment.FailFast`）させても、書けた 4.00 秒分を ffmpeg が読めた。復元した録画はプレビュー（MediaElement）で再生でき、予想サイズの解析と書き出しも通った。`taskkill /F` で落としたあとの起動で、異常終了がログに残った。
残り：実際の録画（ウィンドウ・範囲・全画面、音声あり）を fMP4 で一通り録って書き出す確認は手動。落ちた原因そのものは未特定。次に起きたら、ログ（ランチャーの「ログを開く」）の異常終了の記録と、その前の「録画開始」の行を見る

#### M6-3：ランチャーの追加と手動での録画開始（2026-12-05 要望、ブランチ `feat/launcher-options`）

- [x] 完了画面の「トップ画面に戻る」→「ホームに戻る」
- [x] ランチャーに「常に手前に表示」（`UserSettings.LauncherTopmost`、既定 off）
- [x] ランチャーに「アプリについて」：版・使っている ffmpeg・Windows の版、ライセンス表示（配布物の `THIRD-PARTY-NOTICES.md`）とログを開くボタン
- [x] ランチャーに「自動で録画を開始する」（`UserSettings.AutoStartRecording`、既定 on＝これまでどおり）。off なら範囲を選んだあと録画バーが「待機中」になり、「録画開始」ボタンか `Ctrl+Shift+Alt+S` で始める（始めたあとは同じキーで停止）。待機中は「×」で取りやめられ、中間ファイルは消す
      — 実装：待機中もキャプチャ・エンコーダ・音声は開いておき、`RecordingPipeline.Start(..., startPaused: true)` で一時停止の状態から始める（開始の操作は `Resume`）。押してから映り始めるまでの遅れが無く、待機中も音量メーターでマイクを確かめられる
- 仕様§5.1 の「それ以外の UI 要素を置かない」は、この要望で緩める（2 行目に小さく置く）

確かめたこと：テスト用のウィンドウで、待機 → 「録画開始」→ 停止で、最初のコマが押した時刻になり待機の時間を含まないこと。待機中の「×」で中間ファイルが消えること（1 コマも無いと SinkWriter の確定が MF_E_SINK_NO_SAMPLES_PROCESSED で失敗するので、その場合は失敗にしない）。`Ctrl+Shift+Alt+S` で開始と停止。ランチャーと「アプリについて」の見た目。録画バーは録画から除外しているため画面写真では確かめられず、UI Automation で中身を確かめた

#### M6-4：ランチャーの整理（2026-12-05）

M6-3 で 2 行目にチェックボックスとリンクを足したらごちゃついたため、「毎回決めることだけを表に出し、ほかは要る場面で出す」に作り直す。
- [x] 表：大きなボタン 3 つと、下の段に「マイク」「PCの音」「カーソル」の丸いトグル（on で青）。マイクが無い PC ではマイクを出さない
- [x] 右下にピン（常に手前に表示）と ⚙。⚙ のメニュー：録画の開始（範囲を選んだらすぐ / 録画バーのボタンで）、ログを開く、アプリについて。メニューは窓の中に重ねて出し、外を押すか Esc で閉じる
- [x] 「ボタンで開始」のときだけ、3 つのボタンの下に「範囲を選んだあと、録画バーの『録画開始』で始まります」
- [x] 初めて録画したあとホームに戻ったとき 1 度だけ、⚙ の上に「録画を始めるタイミングは ⚙ から変えられます」（`UserSettings.StartTipShown`）
- [x] 録画バーの待機中は「録画開始」ボタンの中にキー（Ctrl+Shift+Alt+S）を書く
- [x] エラーは独自のダイアログ（見出し・本文・「ログを開く」・OK）にし、ログのパスを本文に書くのをやめる

確かめたこと：ランチャー・⚙ メニュー・手動開始の一行・ピン・1 度だけの案内・エラーのダイアログを実物で撮ってモックと見比べた。⚙ は UI Automation の切り替え（スクリーンリーダーが使う）でも開く（Click ではなく Checked/Unchecked で開閉する）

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

1. **libx264 は GPL であり、LGPL ビルドの ffmpeg には含まれない → (a) GPL ビルドを別プロセスで同梱に決定（2026-09-23）。**
   決め手は §5.2-11 の実測（同じ容量で libx264 が AMF より約 5dB、MF より約 10dB 高い PSNR）。その後 §5.2-12 で、同梱なし・LGPL 版・GPL 版の3通りの配布に拡張。当時の候補:
   - (a) GPL ビルドの ffmpeg を**別プロセスとして**同梱する。本体は子プロセスとして起動するだけなので本体のライセンスには波及しないと一般に解されるが、ffmpeg のソース入手手段の提示と GPL 表記の同梱が必要
   - (b) LGPL ビルド + `h264_mf`（Windows 標準の MF エンコーダ）。ライセンスは要件どおりになるが、CRF・2パスが使えず、低ビットレート時の文字の可読性（原則4）が落ちる見込み
   - (c) LGPL ビルド + OpenH264（BSD）。(b) と同じく画質面で不利
   同梱する ffmpeg は GPL ビルド（例：BtbN `gpl-shared`）。配布物に GPL 表記と ffmpeg のソース入手方法を入れる（`THIRD-PARTY-NOTICES.md`）。開発時は PATH 上の ffmpeg を使う。
2. **「10MB」は 10,000,000 バイト**として扱う（10MiB より厳しい側に倒す）。
3. **fps 降格の条件**：~~300kbps を「1フレームあたり 12.5kbit」と解釈~~ → §5.2-11 で「1画素・1フレームあたり 0.005 bit 未満なら 15fps、15fps で 0.0015 bit 未満なら収まらない」に変更（解像度に比例させる）。
4. **Stage1 のフォールバック**：SinkWriter はハードウェア MFT が無ければ Windows 標準のソフトウェア H.264 MFT を自動で使うため、Stage1 で libx264 は使わない。Stage2 は常に libx264（CPU）。
5. **中間ファイルの削除タイミング**：仕様§4 に従いアプリ**終了時**に 24 時間以上前のものを削除する（プランの「起動時」より仕様を優先）。
6. ~~**高画質の予想サイズ**は 0.04 bpp の概算、メール用・標準は「最大 ○MB」と表示~~ → §5.2-11 で、全プリセットとも録画の解析から見積もった「約 ○MB」に変更。
7. **【要判断】ReadyToRun**：仕様§3 は ReadyToRun の単一 exe だが、実測では単一 exe 化すると Windows SDK の投影 DLL まで R2R され、exe が 181MB → 243MB、初回起動が 1.8 秒 → 5.1 秒になり非機能要件（2秒以内）を満たさない。`build/package.ps1` は既定で R2R を使わず（.NET ランタイム自体は R2R 済み）、`-ReadyToRun` で切り替えられる。配布サイズをさらに下げるには、C#/WinRT で WGC 周りだけの投影を生成し SDK 投影（25MB）を外す案がある（Microsoft.Windows.CsWinRT の追加が必要）。
8. **マウスカーソルの有無の切り替え（仕様追加・2026-09-23 指示）**：ランチャー・範囲のドラッグ画面・モニタ選択とトリム画面に「マウスカーソルを含める」を置いた（ウィンドウ一覧からは指示により外した）。切り替わるのはカーソル本体と強調表示（円・リップル）の両方。
   - 録画後に変えられるよう、Stage1 ではカーソルを焼き込まず（WGC の `IsCursorCaptureEnabled = false`）、位置・表示・形状・クリックを `CursorTrack` に記録する
   - 書き出し時に「含める」なら、256×256 のカーソル用スプライトを標準入力から ffmpeg に渡し、`overlay` の位置を `sendcmd` でフレームごとに動かして合成する。再エンコードは増えないので文字の画質は変わらない
   - 録画前の選択は初期値で、トリム画面の値が最終。どちらで変えても次回に引き継ぐ（`settings.json` の `IncludeCursor`）。単一モニタの全画面は選択画面が出ないため、トリム画面でのみ選ぶ
   - 反転表示のカーソル（I ビーム等）は背景に応じた反転ができないため、濃い灰色で描く
   - Windows 10 1903〜1909 は `IsCursorCaptureEnabled` が無く、実カーソルが映像に残る（OFF にしても消えない）
9. **PC の音の録音と音量メーター（仕様追加・2026-09-23 指示）**：ランチャーに「PCの音も録音する」を置き、録画中オーバーレイの停止ボタンの横に入力ごとの音量バーを出す。
   - WASAPI ループバックで 48kHz / 16bit / ステレオに変換させて受け取る（`WasapiLoopbackCapturer`）。ウィンドウ録画ではそのプロセスツリーの音だけ（プロセス単位ループバック、Windows 10 20348 以降）。使えなければ PC 全体に切り替える
   - 範囲・全画面の録画も、プロセス単位のループバックで「Tottepeta 以外のすべての音」を録る（2026-12-28 変更）。既定の出力デバイスのループバックは音量・ミュートの後の音を返し、スピーカーをミュートした PC では無音になっていた（AMD High Definition Audio で実測）。変更後は、ミュート中の出力（Realtek、音量 0）に別プロセスで流したテスト音が録れることを確認。アプリの範囲録画から保存までを通した確認でも、既定の出力（AMD、音量 0・ミュート）で鳴らした音が保存した動画に入った。既定でない出力デバイスの音も入る。プロセス単位が使えない古い Windows では、今までどおり既定の出力デバイスから録る
   - UWP アプリなど、ウィンドウの持ち主と音を出すプロセスが別系統のアプリでは、ウィンドウ録画で音が入らないことがある
   - Stage1 の MP4 は映像のみ。音声は入力ごとに隣の WAV（`*.mic.wav` / `*.system.wav`、PCM 16bit 48kHz、マイクはモノラル・PC の音はステレオ）に録る。ループバックは無音の間データが来ず、マイクは起動に約 1 秒かかるため、遅れた分と末尾の途切れを無音で埋めて映像と同じ長さに揃える
   - トリム画面で入力ごとに「含める」を選べる（録画ごと。次回へは引き継がない）。プレビューは入力ごとの WAV を映像に合わせて鳴らし、含めない入力はミュート。120ms 以上ずれたら位置を合わせ直す
   - 書き出しは選んだ WAV だけを ffmpeg に渡す。2つなら `pan` で両方ステレオに揃えてから `amix`（`normalize=0` で和をそのまま使う。既定の平均化だと片方が無音の区間で音量が半分になる）。1つならそのまま。音声の有無で予想サイズも変わる
   - 実機確認：PC 全体・自プロセスのループバックでテスト音を検出、別プロセス指定では無音。マイク＋自プロセスで 4 秒録画 → 両方 / マイクのみ / PC のみ / なし の4通りで書き出し、音の位置とレベルが想定どおり（両方はステレオ、PC のみと同じ -8.5dB）
   - メーターは -60〜0dBFS を線形表示、-3dB 付近で橙色。一時停止中も振れる
   - トリム画面にも入力ごとの音量バーを出す。WAV を 10ms ごとのピークに先読みしておき（`AudioEnvelope`、1時間で約36万要素）、再生中は再生位置の直前 40ms のピークを表示する。含めない入力のバーは薄く表示するが振れはそのまま
10. **映像の矩形切り抜き（仕様追加・2026-09-23 指示）**：トリム画面の「映像を切り抜く」で、映像の上に枠を出す。四隅・四辺で大きさ、内側のドラッグで位置、外側のドラッグで描き直し。ドラッグしないクリックは再生・一時停止
   - 書き出しは ffmpeg の `crop` を `fps` の後に掛ける（カーソルは元の座標で重ねてから切り抜く）。位置・大きさは yuv420p に合わせて偶数に切り下げ、最小 32px、映像全体と同じなら切り抜かない（`VideoCrop.Normalize`）
   - 予想サイズは切り抜き後の大きさで計算する（切り抜きを変えると解析し直す）。プレビューは映像全体のまま、枠の外を暗くして示す
11. **書き出しの画質・容量の見直し（2026-09-23 指示・実測に基づく）**：旧方式（上限から逆算した2パスを常に使う）は、短い・静止の多い録画でも上限近くまでビットレートを使い、同じ見た目で容量だけ増えていた（60 秒の画面で 8.5MB）。
   合成した画面素材（12pt 本文のスライド、コードのスクロール、ウィンドウ内の動画、それらの混在 60 秒・5 分、4K・200% のスライド）で、VMAF / PSNR-Y と文字の拡大比較により決めた。
   - **画質基準を先に**：CRF で書き出し、上限を超える見込み・結果のときだけ上限から逆算した2パス。60 秒の混在素材で 8.54MB → 3.24MB（メール用）
   - **上限が効く場面は2パス**：5 分・10MB（映像 157kbps）で、2パスは PSNR 38.5dB・文字判読可。CRF に VBV 上限を掛ける1パスは 31dB で、スクロール中の文字が残像で読めなかったため不採用
   - **CRF**：メール用 26 / 標準 23 / 高画質 20。12pt 本文は CRF 26 まで原寸と区別できず、30 で色付き文字の周りに滲みが出始める
   - **x264 設定**：`-preset slower`（medium より約 12% 小さく PSNR +1.3dB。差の主因は参照フレーム数と動き探索）。画素数が 2560×1600 を超える場合は `slow`。`-tune stillimage` / `animation`、`aq-mode=3`、`deblock=-1` は同じ容量での改善が見られず不採用
   - **縦横サイズ**：メール用・標準は拡大率 125% 以上の画面を 100% 相当まで縮める（lanczos）。4K・200% → 1080p で文字の鮮明さは 100% 表示と同等、容量は 1.43MB → 0.66MB。100% の画面（例 3440×1440）は縮めない
   - **fps**：上限が効く2パスで 1画素あたり 0.005 bit/frame 未満なら 15fps。効果は小さく（スクロール中の文字がやや締まる程度）、最後の手段
   - **見積もり**：トリム画面を開くと veryfast・CRF 23 で録画全体を解析し、フレームごとの符号量を記録（`-stats_enc_post`、`ComplexityProfile`）。トリム範囲・プリセット・切り抜きの変更はここから計算する（CRF 1 段ごとに ×1.063、画素数の 0.57 乗）。解析は本番の約 1/2〜1/3 の時間（5 分の 1080p で 19 秒）。実測で予想と実際の差は -13%〜+37%（小さい静止スライドで外れやすい）
   - **上限の保証**：書き出し後に実際の容量を確かめ、超えていれば2パスで作り直す（見積もり前に保存した 5 分の録画で、画質基準 15MB → 2パス 9.46MB を確認）。2パスでも超えたら実測に合わせて1度だけ絞り直す
   - **エンコーダ**：同じ約 3.3MB で libx264 PSNR 48.9dB、AMD AMF 43.9dB、Windows 標準（h264_mf）39.2dB → libx264（§5.2-1）
     （当初 MF を 33.6dB と記録したのは測定の誤り。h264_mf は出力に色の記録を書かず、記録の無い映像を ffmpeg の psnr が BT.601 とみなして変換していた。§5.2-12）
   - **色**：Stage1 の SinkWriter は高さ 576 以下で BT.601、それ以外で BT.709 に変換し、しかも記録しなかった。変換式をファイルに記録し、書き出しでは `in_color_matrix` を明示して BT.709 に揃え、出力にも明記する（ffmpeg の scale はファイルの記録を読まず BT.601 とみなすため、明示しないと 1080p で赤が Y=63→58 にずれた）
   - **音声**：AAC、メール用 64/96kbps・標準 96/128kbps・高画質 96/160kbps（モノラル / ステレオ）。エンコーダは Windows の AAC（`aac_mf`）。ffmpeg 自身の `aac` は特許の都合で同梱版から外した（2026-12-06。`FfmpegProbe` が全設定を試し書きし、通らなければ `aac` があればそちらを使う。§5.2-14）

12. **ffmpeg の同梱を3通りに（2026-09-23 指示）**：GitHub Releases で「ffmpeg なし / LGPL 版同梱 / GPL 版同梱」×「ポータブル zip / インストーラー」を配る。アプリの exe は共通。
   - **機能の確認**（`FfmpegProbe`）：同梱 → 環境変数 `TOTTEPETA_FFMPEG` → PATH の順に探し、`-encoders` / `-filters` / `-h full` の出力で libx264・GPU / MF エンコーダ・必要なフィルタ・`-stats_enc_post`（6.1 以降）を確かめる。GPU のエンコーダは一覧に載っていても GPU が無ければ使えないため、生の映像 3 フレームの試し書きで確かめる。試し書きは書き出しと同じ引数（プリセット・画質指定・色の記録）で行い、ドライバや GPU の世代が受け付けない設定のエンコーダも外す（M6。手元では NVENC / QSV が一覧にあるが試し書きで除外された）。結果はパス・大きさ・更新日時（と確かめ方の版）をキーに `%LOCALAPPDATA%\Tottepeta\ffmpeg-probe.json` に保存（初回 0.9 秒、2回目 27ms）
   - **選び方**：libx264 のある ffmpeg を最優先（同梱が LGPL 版でも、ユーザーが GPL 版を入れていればそちらを使う）。無ければ NVENC → QSV → AMF → MF の順
   - **知らせ方**（`FfmpegNotice`）：書き出せないときは保存時に理由と対処（同梱版の案内、`winget install Gyan.FFmpeg`）を出して止める。libx264 が無い・予想サイズが出ない（古い ffmpeg）ときはトリム画面に控えめな帯を出し、書き出しは続けられる
   - **libx264 以外の書き出し**：画質は「CRF 相当の段階」で扱い、エンコーダごとに読み替える（`EncoderSettings`）。2パスが無いため、上限に収めるには見積もりから画質の段階を下げる（1パスのビットレート指定は内容次第で HW 約 2 倍、MF 6〜9 倍外れるため使わない）。書き出し後に超えていれば実測との比から段数を足して最大 3 回作り直す。段階 38 を超えるなら「長すぎます」
   - **較正**（画面素材 60 秒、PSNR-Y）：libx264 CRF 20 / 23 / 26 と同じ画質になるのは、AMF の QP 16 / 19 / 22（QP = CRF − 4、容量は約 2.5 倍、1 段 ×1.105）、MF の画質 100（届かず）/ 92 / 76（画質 = 92 − 5.3 ×（CRF − 23）、容量は約 3 倍、1 段 ×1.165）。NVENC / QSV は手元に無く未計測のため AMF と同じ対応を仮に使う
   - **色の記録**：h264_mf は出力に色の記録を書かないため、`h264_metadata` で BT.709 を書き込む（libx264 以外に付ける）
   - **実機確認**：AMF・MF とも 60 秒は画質基準のまま、5 分・メール用は段階 36〜38 に下げて 8.2〜8.3MB（上限 10MB）に収まった。予想サイズの解析は同じエンコーダで行う
   - **同梱する ffmpeg**：`build/ffmpeg/build.sh`（Ubuntu + mingw-w64 のクロスビルド、静的リンク）で、書き出しに使う機能だけを有効にする（`--disable-everything --disable-autodetect`、`--enable-nonfree` は使わない）。LGPL 版は MF / AMF / NVENC / QSV、GPL 版はさらに libx264。版は `build/ffmpeg/versions.env` で固定（ffmpeg 8.1.3、x264 stable、nv-codec-headers n12.1.14.0 = NVIDIA ドライバ 531 以降、AMF v1.5.2、libvpl v2.17.0）
   - **ワークフロー**：`ffmpeg-deps`（手動実行）で2通りをビルドし、Windows で機能を確かめてから、zip とソース一式（ffmpeg の tarball、部品の git アーカイブ、ビルドスクリプト）を `ffmpeg-deps-*` リリースに置く。`release`（`v*` タグ）はテスト → 1度だけ publish → 3通りを zip とインストーラー（Inno Setup、管理者権限なし）にして、同梱した ffmpeg のソースと SHA256SUMS を添えて下書きのリリースを作る。同梱する ffmpeg は `build/ffmpeg/deps.json` の SHA256 で照合する
   - **確認状況**（§5.2-13 で 1 通りに変更する前の記録）：ffmpeg のクロスビルドと両ワークフローは GitHub 上で成功した（`ffmpeg-deps` は 2026-09-23 に `ffmpeg-deps-8.1.3-r5` を作成、`release` は 2026-11-07 に v0.1.0 で成功）。v0.1.0 の下書きのリリースに、zip 3 通り・インストーラー 3 通り・同梱した ffmpeg のソース 2 通り・SHA256SUMS が揃っている。インストーラーを実際に入れての動作確認はまだ。コード署名はまだ無い（SmartScreen の警告が出る）
13. **配布を LGPL 版同梱の 1 通りに絞る（2026-12-05 決定。§5.2-12 の 3 通りを置き換える）**：配る物はポータブル zip とインストーラーの 2 つだけにする。種類が多く選びにくかったため。
   - **SHA256SUMS.txt もやめた**（2026-12-05）：GitHub がリリースの各ファイルに SHA256 を表示するため。同じリリースに置く照合値は改ざん対策としても弱い。改ざんへの備えはコード署名で行う（未対応）
   - **GPL 版をやめた理由**：自分たちで H.264 エンコーダ（x264）を配る形を避けたい（H.264 の特許処理はエンコーダを持つ Microsoft / GPU の各社に任せる）。画面録画の共有が目的で、libx264 ほどの画質は求めない。同じ画質に要る容量は約 2.5〜3 倍、容量の上限がある書き出しでは作り直し（最大 3 回）で時間が延びることがある（§5.2-12 の較正）
   - **ffmpeg なし版をやめた理由**：同梱版でも `TOTTEPETA_FFMPEG` で別の ffmpeg を指定できる
   - **選び方を変更**：環境変数 `TOTTEPETA_FFMPEG` → 同梱 → PATH の順に確かめ、最初に書き出せたものを使う。libx264 のある ffmpeg を優先する処理はやめた（PATH に入れた ffmpeg で動きが変わらないようにする）。PATH は同梱が無いとき（開発中）のためだけに残る。指定した ffmpeg に libx264 があれば、これまでどおり libx264 で書き出す
   - **知らせ方を変更**：「libx264 が無いので画質が下がる」の帯は出さない（同梱版では常に出てしまうため）。書き出せないときの案内は「入れ直すか `TOTTEPETA_FFMPEG` で指定」に変えた
   - **ソースの提供**：`ffmpeg-lgpl-sources.tar` はアプリのリリースに写さず、`build/ffmpeg/deps.json` が指す `ffmpeg-deps-*` リリースに置いたままにする。その URL をリリースノートと同梱の `ffmpeg\README.txt` の末尾に書く（`package.ps1 -FfmpegSourceUrl`）。**アプリのリリースが参照している `ffmpeg-deps-*` リリースは消さない**（LGPL のソース提供が切れる）
   - **ffmpeg-deps**：LGPL 版だけをビルドする。`build.sh gpl` は残すが使わない。既存の `ffmpeg-deps-8.1.3-r5` には GPL 版も入っているが、release は `ffmpeg-lgpl-*` だけを取り込む
14. **ffmpeg 自身の H.264 デコーダと AAC エンコーダを同梱しない（2026-12-06 決定）**：特許のあるコーデックの処理は、エンコードもデコードも Windows と GPU のメーカーの実装に任せる。v0.2.5 から反映（同梱は `ffmpeg-deps-8.1.3-r8`）
   - **AAC**：Windows の `aac_mf` を使う。アプリが使う全設定（モノラル 64 / 96kbps、ステレオ 96 / 128 / 160kbps）が Windows 11 で通ることを確認した。Windows 10 は未確認
   - **H.264 のデコード**：録画を Media Foundation の SourceReader で読み（`MfVideoReader`）、NV12 の rawvideo を名前付きパイプで ffmpeg に渡す（`RawVideoFeed`）。可変フレームレートは `ConstantFrameRateSchedule` で 24fps の一定間隔に並べ直す
   - **旧方式との比較**：カーソルなしの書き出しは映像がビット単位で一致し、速さもほぼ変わらない。カーソルありは一致しないが、旧方式で BT.601 に変換し直されていたカーソルの色が正しくなった
   - **落ちた録画**：終了処理されなかった断片化 MP4 も、書けた断片まで読める
15. **収録のキーフレーム間隔は 2 秒（2026-12-06 決定）**：AMD のエンコーダは先頭にしかキーフレームを置かず、後ろの方をトリムすると先頭からデコードしていたため（`RecordingKeyframes`）
   - 3440×1440・80 秒の録画で、末尾 5 秒の書き出しが約 9.2 秒 → 約 1.7 秒になった
   - エンコーダが設定を受け付けない・無視したときは、ログに残して録画を続ける。NVIDIA / Intel の GPU では未確認


### 5.3 `dev` ブランチの M0 記録との統合（2026-09-24）

`dev` では 2026-09-04 までに M0 の技術検証を別に進めていた（`spikes/M0.CaptureConsole` / `M0.ClipboardConsole` / `M0.DpiOverlay`、
`tools/fetch-ffmpeg.ps1`）。`main` の実装と合わせる際に、仕様書・プランは `main` の内容を正とし、`dev` の成果は次のように扱った。

| `dev` の決定（旧プラン §5-5） | 扱い | 理由 |
|---|---|---|
| (1) H.264 は HW MFT → OS 内蔵 MFT のみ。libx264 は使わない | **取り下げ**（§5.2-1 / -11 / -12） | 同じ容量で libx264 が AMF より約 5dB、MF より約 10dB 高い（§5.2-11 の実測）。ライセンスの懸念は、同梱なし / LGPL 版 / GPL 版の3通りの配布で選べるようにして解消した。LGPL 版の書き出しは (1) の考え方そのもの |
| (2) CRF は libx264 固有なので、各エンコーダの定品質モードに読み替える | **採用**（`EncoderSettings`） | 読み替えの値は §5.2-12 の較正で決め直した（AMF は QP = CRF − 4 など。旧表の「QP 20 = CRF 20」は画質が約 2dB 低い） |
| 2パスは NVENC 以外で使えないので廃止し、書き出し後のサイズガードで守る | **一部採用** | libx264 では2パスの方が上限の効く場面で明確にきれい（§5.2-11）。2パスの無いエンコーダではサイズガード（画質の段階を下げて作り直す）を使う |
| (3) 同梱 ffmpeg（137MB）は削れないので、MF 単体の実装か全部入り同梱かを M0-4 で決める。自前の最小ビルドは CI の維持費に見合わない | **取り下げ**（§5.2-12） | GPL / LGPL のソース提供を確実にするには、同梱する部品を ffmpeg と数個のヘッダ・ライブラリに絞るのが最も簡単。サイズも小さくなる。`build/ffmpeg/build.sh` と `ffmpeg-deps` ワークフローで維持する |
| (4) .NET 8（2026-11-10 にサポート終了）→ .NET 10 LTS | **採用**（統合の直後に `net10.0-windows10.0.22621.0` / `net10.0` へ移行済み） | リリース時に EOL のランタイムを配布しないため |

- `tools/fetch-ffmpeg.ps1` は、旧プランの判断どおり開発時の検証用（`ffprobe` による検証、`drawtext` による文字素材の生成）として残す。配布物の ffmpeg は `build/ffmpeg/` で作る
- M0 の3スパイクは、実装の根拠の記録として残す（`main` の `spikes/Tottepeta.Spike` とは独立）
- 旧プラン M0 の「残作業」（Explorer / Teams / Outlook への実貼り付け、混在 DPI でのドラッグ選択の目視）は §6 受け入れ基準の手動確認と同じもの

#### M0 で判明した実装上の注意点（`dev` の記録をそのまま引き継ぐ）

`main` の実装は、このうち `CreateFreeThreaded`（3）、`Preferred DropEffect`（14）、`MF_READWRITE_ENABLE_HARDWARE_TRANSFORMS`（(1) の注記）を満たしている。
15・16 の `h264_mf` の数値は §5.2-12 の較正と矛盾しない（1パスのビットレート指定が大きく外れる点も同じ結論）。

##### M0-1で判明した実装上の注意点（`spikes/M0.CaptureConsole` 実施結果）

`net8.0-windows10.0.19041.0` + `UseWinRT=true` の構成で実際にビルド・実行して初めて判明した、
ドキュメント調査だけでは分からなかった落とし穴。M1で同じ処理を`Tottepeta.Windows`に移植する際は
以下を踏襲すること。

1. **`UseWinRT=true` のプロジェクトでは、素の `[ComImport]` インターフェースへの managed キャストが
   `InvalidCastException` になる。** CsWinRTがプロセス全体のIUnknownマーシャリングに介入するため。
   → `IGraphicsCaptureItemInterop` や `IDirect3DDxgiInterfaceAccess` を扱う際は、
   managed キャストを一切使わず、`IntPtr` と vtable 経由の `delegate* unmanaged[Stdcall]` 関数ポインタ
   呼び出しのみで完結させる（`Marshal.QueryInterface` / `Marshal.Release` は問題なく使える）。
2. **`typeof(GraphicsCaptureItem).GUID` は `CreateForWindow`/`CreateForMonitor` の `riid` に使えない。**
   CsWinRTが合成した内部識別子（ハッシュベースのGUID）であり、ネイティブの既定インターフェース
   `IGraphicsCaptureItem` の実IIDとは別物で、渡すと `E_NOINTERFACE` になる。
   実IID `79C3F95B-31F7-4EC2-A464-632EF5D30760` を直接指定する必要がある。
3. **`Direct3D11CaptureFramePool.Create(...)` はコンソールアプリ（`DispatcherQueue`が無いスレッド）では
   `FrameArrived` が一切発火しない。** `CreateFreeThreaded(...)` を使うこと。
   WPFのUIスレッドには`DispatcherQueue`があるため、M1でWPFアプリに組み込む際は`Create`でも動作しうるが、
   バックグラウンドの録画処理スレッドから呼ぶ場合は引き続き`CreateFreeThreaded`が安全。
4. **`Windows.Graphics.Capture` 系のWinRT文字列アクティベーション（`RoGetActivationFactory`）に、
   .NET (CoreCLR) の `[MarshalAs(UnmanagedType.HString)]` 自動マーシャリングは使えない
   （`MarshalDirectiveException`）。** `WindowsCreateString`/`WindowsDeleteString` で手動生成・解放する。

##### M0-2で判明した実装上の注意点（`spikes/M0.CaptureConsole` Stage2 実施結果）

5. **`Vortice.MediaFoundation` (3.8.3) は `MFCreateMediaType` / `MFCreateSample` /
   `MFCreateMemoryBuffer` をラップしていない。** `mfplat.dll` への直接P/Invokeで補う必要がある
   （詳細はM0チェックリスト§4-2参照）。`SharpGen.Runtime.ComObject` 派生型は
   `new IMFMediaType(ptr)` のようにIntPtrから直接構築できる。
6. **`IMFActivate.FriendlyName` プロパティは、MFTのactivateオブジェクトでは常に空文字列になる。**
   このプロパティはキャプチャデバイス用のキー(`MF_DEVSOURCE_ATTRIBUTE_FRIENDLY_NAME`)を見ており、
   MFTの表示名キー(`MFT_FRIENDLY_NAME_Attribute`)とは別物のため。MFTの名前は
   `activate.GetString(TransformAttributeKeys.MftFriendlyNameAttribute)` で取得する。
7. **`device.ImmediateContext` を `using` で Dispose してはいけない。** これはデバイスが保持する
   単一の共有インスタンスであり、一度Disposeすると以降の`ImmediateContext`取得が
   ネイティブ参照ゼロの壊れたオブジェクトを返すようになる（`CopyResource`等の呼び出しで
   `NullReferenceException`→ネイティブクラッシュに至った）。参照を保持するだけにし、
   Disposeはしない。
8. **`SharpGen.Runtime.ComObject(IntPtr)` コンストラクタは、渡されたポインタの参照を
   そのまま引き取る(adopt)。** `QueryInterface`等で得たポインタを渡した後に重ねて
   `Marshal.Release`を呼ぶと二重解放になる。（CsWinRTの`MarshalInterface<T>.FromAbi`は
   逆に「借用」であり、呼び出し側が別途Releaseする必要がある。ライブラリによって規約が
   異なる点に注意）。
9. **`MediaTypeAttributeKeys.MajorType`/`Subtype`等は、`MediaAttributeKey<Guid>`ではなく
   すでに`Guid`型そのもの。** `.Guid`を続けて呼ぶ必要はなく、`IMFAttributes.Set(Guid, T)`に
   直接渡せる。

##### M0-3で判明した実装上の注意点（`spikes/M0.ClipboardConsole` / `spikes/M0.DpiOverlay` 実施結果）

10. **`DPI_AWARENESS` enum に PerMonitorV2 の値は存在しない。**
    `GetAwarenessFromDpiAwarenessContext` は PerMonitorV2 のコンテキストに対しても
    `DPI_AWARENESS_PER_MONITOR_AWARE`(=2) を返すため、これだけではV1とV2を区別できない。
    マニフェストが効いているかの判定には `AreDpiAwarenessContextsEqual` で
    `DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2`（既定コンテキスト値 `(HANDLE)-4`）と
    比較する必要がある。（V2が効いていないと誤認して原因調査に入りかけた）
11. **`UseWPF=true` にすると ImplicitUsings から `System.IO` と `System.Net.Http` が外れる。**
    `System.Windows.Shapes.Path` 等との衝突を避けるためで、`Path` / `File` が
    「存在しない」(CS0103) になる。WPF側のファイルでは `using System.IO;` を明示する。
12. **オーバーレイの配置に WPF の `Left`/`Top`/`Width`/`Height` を使ってはいけない。**
    これらはDIPであり、混在DPI環境ではどのモニタのDPIで解釈されるかが直感に反する。
    `SourceInitialized` 後に `SetWindowPos(hwnd, ..., rcMonitor, SWP_NOACTIVATE)` で
    物理ピクセルのまま置くと、`GetWindowRect` が `rcMonitor` と完全一致する（実測確認済み）。
13. **`SetClipboardData` に成功した `HGLOBAL` の所有権はクリップボードへ移る。**
    呼び出し側で `GlobalFree` してはならず、逆に失敗時は自分で解放する必要がある。
    所有権が移るためプロセス終了後もクリップボードの内容は残る（実測確認済み）。
14. **`CF_HDROP` だけでなく `Preferred DropEffect`(=`DROPEFFECT_COPY`) も一緒に載せる。**
    載せないと貼付先によって「移動」と解釈され、ユーザーが保存した録画ファイルが
    消える危険がある。`RegisterClipboardFormat("Preferred DropEffect")` で取得する。

##### M0-4で判明した実装上の注意点（同梱ffmpegでのエンコーダ実測）

15. **`h264_mf` は定品質（CRF相当）エンコードが使える。** 当初「不可」と記録していたが誤りだった。
    `-rate_control quality -quality <0-100>` が実際に効く（1080p24/10秒/`testsrc2` で
    `-quality 20` → 2.43Mbps、`-quality 90` → 14.8Mbps とスケールする）。
    しかも `-hw_encoding` の既定は `false` なので、**この数字はMicrosoftのソフトウェアH.264 MFTが出したもの**。
    つまり「HWエンコーダが無い機械」の挙動は実測できており、読めないわけではない。
    → MFから直接使う場合は `AVEncCommonRateControlMode = Quality` + `AVEncCommonQuality` が対応する。
16. **目標ビットレート指定はどのエンコーダでも当たらない。** `-b:v 440k` 指定での実測（1080p24/10秒/`testsrc2`）:
    `h264_nvenc -rc vbr`（`-maxrate 600k`付き）884kbps＝約2.0倍（`-bufsize`未指定のためmaxrateすら超過）、
    `h264_qsv` 895kbps＝約2.0倍、`h264_mf -rate_control cbr` 2.59Mbps＝約5.9倍、
    `u_vbr` 3.84Mbps＝約8.7倍。同条件で「静止1フレームを10秒」にすると nvenc 106kbps / mf(q20) 237kbps まで落ちる。
    → **コンテンツ依存で桁が動くため、§4の逆算式だけでは目標サイズを保証できない。**
    サイズガード再エンコード（原仕様書§4）が必須。スライド録画（3分/メール用10MB → 逆算347kbps）は
    静止側なので余裕で収まるが、スクロールや動画再生を撮られた場合に効く。
17. **`h264_mf` には `-scenario display_remoting` / `archive` という画面コンテンツ向けのヒントがある。**
    画面録画そのもののシナリオなので、原則4（文字が滲んだら失格）に効く可能性がある。M1で実測して採否を決める。
18. **同梱ffmpegの `lgpl-shared` ビルドには `drawtext` が入っている**（libfreetype有効）。
    受け入れ基準「12ptの本文テキストが判読できる」のテスト素材を機械的に生成できるので、
    ffmpegを配布同梱しない判断になっても開発ツールとしては残す価値がある。
19. **3スパイクは `net10.0` でビルド・実行を再確認済み**（§5-5(4)）。M0-1〜M0-3で踏んだWinRT相互運用の
    落とし穴（素の`[ComImport]`キャスト不可・実IID指定・`CreateFreeThreaded`・`WindowsCreateString`手動）は
    CsWinRTのバージョンが変わっても同じ対処のままで通った。WPF + PerMonitorV2 + 混在DPIの一致確認も再現した。

---

## 6. 受け入れ基準（原文のまま、進捗チェック用）

- [ ] 1080pのスライド資料を3分録画し、「メール用」で書き出すと10MB以下になる
      — 合成素材で 7.8MB を確認（§5.1）。実スライドでの確認は手動
- [ ] 上記の出力で、12ptの本文テキストが判読できる（滲み・ブロックノイズが出ていない）
      — 合成素材では判読可。実スライドでの確認は手動
- [ ] 出力MP4をPowerPointに挿入して再生できる
      — 手動確認待ち（コードからは判断できない）
- [ ] 出力MP4をTeamsとOutlookに貼付できる
      — 手動確認待ち（コードからは判断できない）
- [ ] 完了画面の「コピー」後、エクスプローラでCtrl+Vするとファイルが複製される
      — E2E で CF_HDROP 格納を確認。Explorer での貼り付けは手動
- [ ] 管理者権限のない標準ユーザーアカウントで、インストールなしに起動・録画・書き出しができる
      — asInvoker・レジストリ不使用・書き込みは %LOCALAPPDATA% と保存先だけ（M5 の非機能要件の実測）。標準ユーザーでの実行は手動確認待ち
- [x] 録画開始までの操作が3クリック以内
- [x] アプリ内に設定画面が存在しない

---

## 7. 非対象機能（再掲・実装しないことの確認用）

設定画面、GIF書き出し、中抜きカット・テロップ・ズーム、
クラウド共有・アカウント・ログイン、macOS対応（後続）、自動更新機能。

「あると便利」という理由でこれらに着手しない。着手が必要と判断した場合は先に確認を取る。
