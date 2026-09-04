# Tottepeta 実装プラン（Windows版 MVP）

## 0. 位置づけ

このドキュメントは `screenrec-spec.md`（原仕様書）を、実装に着手できる単位まで分解し直したものです。
**原則・MVPスコープ・受け入れ基準の内容そのものは変更していません。** 記述に矛盾が生じた場合は `screenrec-spec.md` を正とします。

このドキュメントの目的は以下の2点です。

1. 原則5「文章で判断が割れそうな箇所」を洗い出し、調査に基づいて決定する（→ §5）
2. マイルストーン（M1〜M5）を、実際にコミット単位で進められるタスクまで分解する

**現在の状態：M0（技術検証スパイク）はコード検証を完了し、§5-5に挙げた原仕様書との齟齬4件は
2026-09-04に判断済み（→ §5-5、原仕様書へ反映済み）。残っているのは手作業の貼付/目視確認のみ。
`src/` 以下の本実装はまだ未着手だが、M1（キャプチャ基盤）は着手可能な状態。
Stage2の実装手段（Media Foundation単体か ffmpeg同梱か）だけが未確定で、M3の着手前に
`M0-4` スパイクで確定させる。**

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
│   ├── fetch-ffmpeg.ps1        # ffmpegの取得スクリプト (タグ+SHA256固定)
│   └── ffmpeg/                 # 同梱ffmpeg (LGPL shared build) + LICENSE。バイナリは非コミット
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
| `IExportTranscoder` | Stage2: トリム確定後の本エンコード＋サイズガード再エンコード | Tottepeta.Windows（実装手段はM0-4で確定：MF単体 or ffmpegプロセス起動ラッパー） |
| `IBitrateCalculator` | プリセット→目標ビットレート逆算（純粋関数） | Tottepeta.Core |
| `ICursorOverlayRenderer` | カーソル位置・クリック状態をフレームに合成 | Tottepeta.Windows |
| `IClipboardFileWriter` | `CF_HDROP` でのファイルコピー | Tottepeta.Windows |
| `IHardwareEncoderProbe` | HWエンコーダMFTの有無の記録（診断用）。**フォールバックは駆動しない** — MFがHW MFT→OS内蔵MFTを自動選択するため | Tottepeta.Windows |

`Tottepeta.Core` に置くデータ契約（値オブジェクト）:

- `CaptureTarget`（Window / Region / Monitor の判別共用体相当）
- `RecordingSession`（一時ファイルパス、開始時刻、状態）
- `TrimRange`（開始/終了タイムスタンプ）
- `ExportPreset`（メール用 / 標準 / 高画質、上限バイト数）
- `ExportPlan`（`IBitrateCalculator` の出力：video_bitrate, fps, audio_bitrate, 定品質値, 見積もりサイズ）
  **`ExportPlan` はエンコーダ非依存の値オブジェクトに保つ。** ffmpegの引数文字列やMFのICodecAPI GUIDを
  `Tottepeta.Core` に漏らさない。これがM0-4でどちらに転んでも実行系を差し替えられる条件。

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
        → H.264(yuv420p) + AAC / MP4、moov先頭(faststart相当)固定
        → 出力サイズを実測し、上限超過なら bitrate * (target/actual) で1回だけ再エンコード（サイズガード）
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

- [x] `IGraphicsCaptureItemInterop.CreateForMonitor`（§5-1で決定）で全画面をキャプチャし、
      フレームを取得できることを self-contained exe（MSIXなし）で確認済み
      → `spikes/M0.CaptureConsole`。1920x1080ではなく実機の3840x2160で取得したフレームを
      PPM画像として書き出し、ファイルサイズ・非定数のピクセル値で実データであることを確認した。
      `CreateForWindow`（単一ウィンドウ）は同じinterop機構・同じコードパスのため未使用側は未実施だが、
      M1で最初に組み込む際に実ウィンドウで確認する。
- [x] `Vortice.MediaFoundation`（§5-3で決定）経由でSinkWriterを組み、H.264ハードウェアエンコード
      （NVENC/QSV/AMF）が可能な環境かを判定するコードを書く → 確認済み。
      `MFTEnumEx(TransformCategoryGuids.VideoEncoder, MFT_ENUM_FLAG_HARDWARE | SORTANDFILTER, ...)` で、
      検証機（RTX 3080 Laptop + Intel UHD）上に "NVIDIA H.264 Encoder MFT" と
      "Intel(R) Quick Sync Video H.264 Encoder MFT" が実際に列挙されることを確認した。
      **ただし `Vortice.MediaFoundation` (3.8.3) は `IMFSinkWriter` の取得自体はラップしているが、
      `MFCreateMediaType` / `MFCreateSample` / `MFCreateMemoryBuffer` という最も基本的な
      メディアタイプ/サンプル/バッファの生成3関数はラップしていない**
      （NuGetパッケージ内のMappings.xmlで確認。GitHubリポジトリのソースだけでは判断できず、
      生成コード一覧の精査で判明した）。この3関数のみ`mfplat.dll`への直接P/Invokeで補い、
      それ以外（SinkWriter取得・IMFMediaType/IMFAttributes操作・MFTEnumEx）は引き続き
      Vortice.MediaFoundationを使う方針とした（ユーザー確認済み）。
      → `spikes/M0.CaptureConsole/MfInterop.cs`
- [x] 上記2つを繋ぎ、キャプチャ→SinkWriter→MP4ファイル保存が最小構成で通ることを確認 →
      `spikes/M0.CaptureConsole/EncodePipeline.cs`。WGCで取得した1フレームを60回書き込み、
      3840x2160/30fps/2秒のMP4を生成。`ffprobe`で`h264, yuv420p, avg_frame_rate=30/1,
      duration=2.000000, nb_frames=60, probe_score=100`を確認し、正当なMP4であることを検証した。
- [x] BtbN/FFmpeg-Builds の `lgpl-shared`（§5-2で決定、バージョンタグ固定）を実際にダウンロードし、
      `-pix_fmt yuv420p -movflags +faststart` での定品質エンコードをコマンドラインで検証 → 実施。
      取得は `tools/fetch-ffmpeg.ps1`（リリースタグ + アセット名 + SHA256 を固定）で再現可能にした。
      `-movflags +faststart` は `ftyp` → `moov` → `mdat` の順になることをバイナリで確認、
      `-ss`/`-to` での再エンコードトリムが `duration=3.000000 / nb_frames=72 (24fps)` と
      きっかり一致すること、`h264 (yuv420p) + aac 96k / MP4` が生成されることを `ffprobe` で確認した。
      **ただし「CRF」という指定自体は libx264 固有であり、このビルドでは使えないことが判明した。
      代わりに各エンコーダの定品質モードを使う（§5-5(2)）。**
- [x] `CF_HDROP` でのクリップボードファイルコピーをコンソールから検証（Explorer / Teams / Outlook 貼付確認）
      → `spikes/M0.ClipboardConsole`。`DROPFILES`（`fWide=1`・パス列はダブルnull終端）+
      `Preferred DropEffect = DROPEFFECT_COPY` を `GlobalAlloc(GMEM_MOVEABLE)` で載せる実装で、
      同一プロセスからの `DragQueryFile` 読み戻し、および**プロセス終了後に別プロセスから**
      同じパスを読み出してファイルを複製できること（112,872バイトが一致）を確認した。
      WPF/WinForms の `Clipboard` クラスを使わず生のWin32のみで完結する。
      Explorer / Teams / Outlook への実貼付は手作業確認が必要（下記「M0の残作業」参照）。
- [x] PerMonitorV2 + 物理ピクセル座標方針（§5-4で決定）で、マルチモニタ・異なるDPI環境でも
      選択範囲とキャプチャ結果がズレないことを最小UIで確認 → `spikes/M0.DpiOverlay`。
      検証機がちょうど**混在DPI環境**（DISPLAY1: 3840x2160 @192dpi/200%、
      DISPLAY5: 3840x2160 @168dpi/175%）だったため、狙いどおりの条件で確認できた。
      - `--info`: `app.manifest` により `PER_MONITOR_AWARE_V2` が有効であることを確認
      - `--overlay-check`: `SetWindowPos` で物理ピクセル指定したオーバーレイの `GetWindowRect` が
        両モニタで `MONITORINFO.rcMonitor` と完全一致（MATCH）。各ウィンドウの WPF `PixelsPerDip` も
        2.0 / 1.75 とモニタDPIに追従しており、「変換はUI描画の最終段だけ」の方針が成立する
      - `--auto`: WGCフレームサイズが両モニタで `rcMonitor` と一致（3840x2160）し、
        物理ピクセル指定した 800x450 の切り出しが正しい位置・正しいサイズで得られることを
        PNG（`auto-DISPLAY1-region.png` / `auto-DISPLAY5-region.png`）で確認した
      - 既定モード（暗転オーバーレイ＋ドラッグ選択）は目視確認用に用意済み

#### M0の残作業（手作業確認のみ）

コードによる検証は完了しており、以下は実アプリでの貼付確認だけが残っている。

- [ ] `spikes/M0.ClipboardConsole` 実行後、Explorer / Teams / Outlook に Ctrl+V で貼り付けられること
- [ ] `spikes/M0.DpiOverlay`（引数なし）でドラッグ選択し、`selected-region.png` が
      選択した見た目どおりであること（特に175%側と200%側の両方で）

なお3スパイクは `net10.0`（§5-5(4)の決定）へTFMを上げた状態でビルド・実行を再確認済み。

#### M0-1で判明した実装上の注意点（`spikes/M0.CaptureConsole` 実施結果）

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

#### M0-2で判明した実装上の注意点（`spikes/M0.CaptureConsole` Stage2 実施結果）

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

#### M0-3で判明した実装上の注意点（`spikes/M0.ClipboardConsole` / `spikes/M0.DpiOverlay` 実施結果）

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

#### M0-4で判明した実装上の注意点（同梱ffmpegでのエンコーダ実測）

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

#### M0-4：Stage2実装手段の確定（M3着手前に実施）

§5-5(3)の判断に必要な検証。**下の3点すべてが通れば Media Foundation 単体（ffmpeg同梱なし）、
どれか1つでも落ちたら ffmpeg 同梱（137MB受容）で確定する。**

- [ ] `IMFSourceReader` で自前のtemp MP4をデコードし、トリム開始位置へシークできること
      （`SetCurrentPosition` 後にフレームを捨ててトリム開始に合わせ、PTSを0から再採番。
      再エンコードするのでフレーム単位の正確さは自分で担保できる）
- [ ] `MF_MPEG4SINK_MOOV_BEFORE_MDAT` で `ftyp` → `moov` → `mdat` のバイト順になること
      （`-movflags +faststart` 相当。M0-1と同じくバイナリを直接見て確認する）
- [ ] AAC encoder MFT で 96kbps の音声トラックを同一MP4に多重化できること

あわせて測っておくもの（判断は左右しないが、M3の設計に効く）:

- [ ] 定品質モード（`AVEncCommonRateControlMode = Quality` + `AVEncCommonQuality`）が
      HW MFT / OS内蔵MFT の両方で効くか
- [ ] 目標ビットレート指定（`AVEncCommonMeanBitRate`）の実測誤差と、サイズガード再エンコードが1回で収束するか

### M1：キャプチャ基盤

- [ ] `Tottepeta.sln` と3プロジェクトの作成（TFMは `net10.0-windows10.0.19041.0`。§5-5(4)）
- [ ] `IScreenCapturer` / `IRecordingEncoder` インターフェース定義（Tottepeta.Core）
- [ ] WGCベースの全画面キャプチャ実装（Tottepeta.Windows）
- [ ] SinkWriterラッパー実装（等倍・fps24固定・高ビットレート可変品質）
      `MF_READWRITE_ENABLE_HARDWARE_TRANSFORMS=1` を立てる（HW MFT優先、無ければOS内蔵MFTへMFが自動フォールバック）
- [ ] `-scenario display_remoting` 相当のヒント（MFでは `AVEncVideoContentType` / `eAVEncVideoContentType_FixedCameraAngle` 等）が
      画面コンテンツの文字可読性に効くかを実測して採否を決める（原則4）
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
- [ ] **M0-4 の結果で Stage2 の実装手段を確定させる（§5-5(3)）**
- [ ] `IExportTranscoder` 実装（MF単体 or ffmpegプロセス起動＋進捗パース）
- [ ] サイズガード再エンコード（出力サイズ実測 → 超過時のみ1回再試行、UIは進捗のみ）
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
- [ ] HWエンコーダ非対応機での動作確認（MFがOS内蔵ソフトウェアMFTを自動選択すること、UI表示が出ないこと）
      ※ libx264フォールバックの実装は不要になった（§5-5(1)）
- [ ] ポータブルzipビルド（単一exe + 隣接ffmpeg + ライセンス表記ファイル）
- [ ] 非機能要件の実測（起動2秒以内、CPU使用率、管理者権限不要の確認）

---

## 5. 着手前に確認したい事項（結論）

原仕様書冒頭の「判断に迷う点は実装前に確認を求めること」に基づき調査した結果、以下の通り決定した。
**ただし机上調査による決定であり、実コードでの動作確認はM0で必ず行う。** M0で破綻した場合は
ここに立ち戻り、代替案を提示してから先へ進む。

1. **WGC + 自己完結exeの相性 → 決定：MSIXなしで実装可能。`IGraphicsCaptureItemInterop` 経由で使う**
   - `Windows.Graphics.Capture` には2つの入口がある：
     (a) `GraphicsCaptureItem.TryCreateFromDisplayId` 等の新しいプログラム的取得APIは
     `graphicsCaptureProgrammatic` 制限付き機能の宣言とパッケージID（MSIX/スパースパッケージ）を要求する。
     (b) `IGraphicsCaptureItemInterop.CreateForWindow` / `CreateForMonitor`（相互運用インターフェース）は
     **パッケージIDを要求せず、無印Win32/WPFアプリから直接呼び出せる。**
   - Microsoftのエンジニア（robmikh）による公式サンプル
     [Win32CaptureSample](https://github.com/robmikh/Win32CaptureSample)（C++/Win32）および
     [WPFCaptureSample](https://github.com/robmikh/WPFCaptureSample)（**C#/WPF、まさに本プロジェクトと同じ構成**）が
     この (b) の手法で self-contained/無印アプリからのキャプチャを実証している。
     `Robmikh.WindowsRuntimeHelpers` の `CaptureHelper.cs` を実装の参考にする。
   - **結論：(a) は使わない。(b) の interop 経由のみを使う。** CsWinRTの投影型を通して
     `IGraphicsCaptureItemInterop` を呼ぶ実装で進める。
   - 参考：[Grant package identity by packaging with external location manually](https://learn.microsoft.com/en-us/windows/apps/desktop/modernize/grant-identity-to-nonpackaged-apps)（(a)系APIの制約の裏付け）

2. **ffmpeg LGPL shared buildの入手元 → 決定：BtbN/FFmpeg-Builds の `lgpl-shared` 版をバージョンタグ固定で使う**
   - [BtbN/FFmpeg-Builds](https://github.com/BtbN/FFmpeg-Builds/releases) は GitHub Actions による自動ビルドで、
     `ffmpeg-nX.Y-latest-win64-lgpl-shared-X.Y.zip` のように **LGPLビルドが最初から明示的に分離**されており、
     取得・CI組み込みが機械的に行いやすい。
   - **`latest` タグ（`ffmpeg-master-latest-win64-lgpl-shared.zip`）は追従型で内容が動くため使わない。**
     `n7.1` 等の**バージョン番号付きタグの `lgpl-shared` アセットに固定**し、更新は明示的にタグを上げる形で行う。
   - 同梱ライセンス表記：zip内に含まれる `LICENSE.txt` / 各コンポーネントのライセンスファイルをそのまま
     `tools/ffmpeg/LICENSE/` 配下にコピーして同梱する。
   - gyan.devビルドも同種のLGPL shared版を提供しているが、更新が手動運用でありCI向きではないため今回は不採用。
     （将来BtbN側が入手不能になった場合の代替候補として記録のみ残す）

3. **Media Foundation P/Invokeのラッパー選定 → 決定：`Vortice.MediaFoundation`（Vortice.Windows）を使う**
   - `Vortice.MediaFoundation`（NuGet, MIT License, 現行安定版 3.8.3）は **`net8.0` を正式サポート**しており、
     `IMFSinkWriter` 等のMedia Foundation COMインターフェースを薄くラップしている。SharpDXの後継として
     現在も活発にメンテナンスされている（amerkoleci/Vortice.Windows）。
   - 素のP/Invokeで書き下ろすよりCOM相互運用の定型コードが減り、依存追加の理由として妥当と判断。
   - WGCフレーム（DXGIテクスチャ）をゼロコピーでMFエンコーダ入力に渡すため、合わせて `Vortice.DirectX` /
     `Vortice.Direct3D11` も依存に加える（DXGI/D3D11相互運用がVortice側にも必要なため）。

4. **DPIスケーリング・マルチモニタ座標系 → 決定：WPFのDIP座標は使わず、物理ピクセル座標で統一する**
   - WGCの `CreateForMonitor(HMONITOR)` / `CreateForWindow(HWND)` は物理ピクセル空間で動作する。
     一方WPFの `MouseEventArgs` 等は各ウィンドウのDPIに応じたDIP（デバイス非依存ピクセル）を返すため、
     モニタごとにDPIが異なる環境（原則の対象）ではそのまま混在させると範囲選択とキャプチャ結果がズレる。
   - **結論：**
     - アプリマニフェストで `dpiAwareness` を `PerMonitorV2` に設定する（.NET / WPFは標準サポート）。
     - 範囲選択の暗転オーバーレイは、モニタ毎の `MONITORINFO.rcMonitor`（物理ピクセル）を基準に
       モニタごとに1枚ずつオーバーレイウィンドウを生成する（全モニタをまたぐ単一ウィンドウにしない）。
     - ドラッグ選択の座標取得はWPFのルーテッドイベントではなく `GetCursorPos`（物理ピクセル）を基準にし、
       画面表示（矩形の見た目）だけをそのウィンドウのDPIスケールで変換して描画する。
     - 最終的にWGCへ渡す選択範囲は常に物理ピクセル座標で確定させ、DIP⇔物理変換はUI描画の最終段だけで行う。
   - 参考：[Per-Monitor DPI Support (WPF-Samples)](https://github.com/microsoft/WPF-Samples/blob/main/PerMonitorDPI/readme.md)

### 依存ライブラリの確定（上記決定の反映）

| パッケージ | バージョン目安 | ライセンス | 用途 |
|---|---|---|---|
| CsWinRT（Windows SDK標準投影） | .NET 10同梱 | MIT | WGCのWinRT API呼び出し |
| Vortice.MediaFoundation | 3.8.3系 | MIT | Media Foundation SinkWriter |
| Vortice.DirectX / Vortice.Direct3D11 | 3.8.3系（Vortice.MediaFoundationと揃える） | MIT | DXGIテクスチャ相互運用 |
| ffmpeg (BtbN lgpl-shared, タグ固定) | `n8.1.2` (取得済み) | LGPL 2.1+ | **配布同梱は未確定（M0-4）。確定まで開発時の検証ツールとして使う**（`ffprobe`で受け入れ基準の機械検証、`drawtext`で12pt文字テスト素材の生成） |

いずれも§10「ライブラリを追加する際は理由を添えて事前に提案する」の理由に該当するため、
M0着手時に実際に `dotnet add package` する前にこの表を最終確認とする。

### 5-5. M0の実測にもとづく原仕様書の修正（2026-09-04 決定済み）

原仕様書§10「§3の技術選定が実際に動かない場合は、勝手に代替せず、問題点と代替案を提示すること」に従って
提示した4件について判断を得た。原仕様書 `screenrec-spec.md` へ反映済み。

#### (1) H.264エンコーダ → 決定：**「HWエンコーダMFT → OS内蔵ソフトウェアH.264 MFT」の2段のみ。libx264 も libopenh264 も使わない**

固定した `ffmpeg n8.1.2 lgpl-shared` の configuration は `--disable-libx264 --disable-libx265` であり、
libx264（GPL）はそもそもLGPLビルドに含められない。原仕様書§7の「libx264 (`-preset veryfast`) へ自動フォールバック」は
§3「GPLビルドを混入させないこと」と両立しないため、フォールバック方針そのものを差し替えた。

**採用理由（これが決定的）：アプリはStage1の収録でも既にMFのH.264エンコードへ全面依存している。**
`h264_mf`（OS内蔵MFT）が動かない機械では録画そのものが成立しないので、Stage2にだけ
libx264 / libopenh264 を積んでも守れる環境が1つも増えない。

副次的な理由:

- 原仕様書§7の「HWエンコーダ非対応機では自動フォールバックし、UIには何も表示しない」は、SinkWriterに
  `MF_READWRITE_ENABLE_HARDWARE_TRANSFORMS=1` を立てるだけで**MF自身がHW MFT→ソフトウェアMFTを自動選択する**ため、
  実装コードゼロで満たせる。`IHardwareEncoderProbe` はフォールバックを駆動しない（診断用に残すだけ）。
- libopenh264 の「BSD-2だから安全」は成立しない。Ciscoの特許ロイヤリティ免除はCisco自身の配布バイナリにしか及ばず、
  第三者（BtbN）がビルドしたものには適用されない。`h264_mf` ならWindowsのライセンスでカバーされ、論点自体が消える。
- H.264エンコード経路がGPUベンダのSDKとWindows本体だけに閉じ、配布物にコピーレフトの制約が入らない。

**残るリスク（記録）：** 低ビットレートでの文字の可読性は libx264 veryfast が明確に最良で、そこを捨てた判断になる。
受け入れ基準「1080p・3分・メール用10MBで12pt本文が判読できる」を実測で落とした場合はここへ戻る。
ただし静止スライドは実測で目標を大幅に下回る（M0-4注意点16）ため、通る見込みは高いと見ている。

なお M0検証時点の `spikes/M0.CaptureConsole` は `MF_READWRITE_ENABLE_HARDWARE_TRANSFORMS` を立てていないため、
あの3840x2160のMP4はOS内蔵ソフトウェアMFTが出力したものである。M1で本実装する際にフラグを立てる。

#### (2) 「高画質＝CRF 20 の1パス」 → 決定：**定品質モードに読み替える。全経路で定品質が使える**

CRFは libx264 固有の概念なので使わない。当初「`h264_mf` は定品質不可」と記録していたが、実測の結果**誤り**だった
（M0-4注意点15）。使う可能性のある全経路に定品質モードがある:

| 経路 | 定品質指定 |
|---|---|
| MFから直接（HW MFT / OS内蔵MFT 共通） | `AVEncCommonRateControlMode = eAVEncCommonRateControlMode_Quality` + `AVEncCommonQuality` |
| `h264_nvenc` | `-rc vbr -cq 20 -b:v 0`（実測OK） |
| `h264_qsv` | `-global_quality 20` |
| `h264_amf` | `-rc cqp -qp_i 20 -qp_p 20` |
| `h264_mf` | `-rate_control quality -quality <0-100>`（実測OK） |

**逆算式そのもの（メール用/標準）は影響を受けない。** ただし2パスVBRは `h264_nvenc` 以外で使えないため廃止し、
サイズガード再エンコードへ差し替えた（M0-4注意点16、原仕様書§4）。

#### (3) 同梱ffmpegの実サイズ 137.4MB → 決定：**`M0-4` の結果で確定する（M3着手前）**

`ffplay.exe` / `doc` / `include` / `lib` を捨てても137.4MB（`avcodec-62.dll` 70.9MB / `avfilter-11.dll` 30.0MB /
`avformat-62.dll` 22.1MB / `swscale-9.dll` 12.7MB / その他）。BtbNビルドは全部入りでこれ以上削れず、
原仕様書§3「不要なエンコーダを削ったビルドを使うこと」を満たせない。

**(1)を決めた結果、ffmpeg同梱の根拠はかなり薄くなった。** ffmpegが実際に担っているのは
「正確なトリム・AAC・faststart・進捗」だけで、2パスは `h264_nvenc` 以外で使えず、サイズ保証も結局
アプリ側のサイズガードが必要になった。一方 MF単体にすればStage1と同じ機構でHWエンコードが自動的に乗り、
エンコーダごとの引数マトリクス（`-cq` / `-global_quality` / `-qp_i`）も消え、同梱0MB・外部プロセス0・
同梱ライセンス表記0になる。

未検証なのは MF側の3点（SourceReaderシーク / `MF_MPEG4SINK_MOOV_BEFORE_MDAT` / AAC encoder MFT）だけなので、
**半日規模の `M0-4` スパイクで検証してから確定する**（§4 M0-4 参照）。3点とも通ればMF単体、
どれか落ちたら ffmpeg 同梱で137MB受容（当初案(a)）。自前最小ビルド（当初案(b)）は、CI維持コストの割に
上振れが小さいため採らない。

どちらに転んでも `tools/fetch-ffmpeg.ps1` と `tools/ffmpeg/` は**開発時の検証ツールとして残す**
（`ffprobe`で受け入れ基準を機械検証、`drawtext`で12pt文字のテスト素材を生成）。
配布同梱と開発利用を切り分ける。

#### (4) .NET 8 → 決定：**`net10.0-windows10.0.19041.0` に上げる（検証済み）**

**.NET 8 のサポートは 2026-11-10 に終了する**（あと約2ヶ月）。今からMVPを net8.0 で作ると、
リリース時点でEOLのランタイムを配布することになる。.NET 10 はLTSで2028-11まで。
検証機のSDKが 9.0.308 / 10.0.400 のみという問題も同時に解消する。

CsWinRTのバージョンが変わるためM0の相互運用検証をやり直す必要があったが、**実施して全て通った**:

- 3スパイク（`M0.CaptureConsole` / `M0.ClipboardConsole` / `M0.DpiOverlay`）のTFMを `net10.0` に変更してビルド成功
- `M0.CaptureConsole`: MFTEnumEx（NVIDIA / Intel QSV の列挙）、`CreateForMonitor` での3840x2160キャプチャ、
  SinkWriterでのMP4生成（2,091,937バイト）がすべて再現
- `M0.DpiOverlay`: `PER_MONITOR_AWARE_V2` 判定、混在DPI（192dpi/200% と 168dpi/175%）での
  `GetWindowRect` == `rcMonitor` 一致（両モニタMATCH）、`PixelsPerDip` 2.0 / 1.75 が再現
- `M0.ClipboardConsole`: `CF_HDROP` + `Preferred DropEffect` の設定と読み戻しが再現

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
