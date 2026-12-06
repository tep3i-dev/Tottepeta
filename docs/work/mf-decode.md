# 作業メモ：書き出しの H.264 デコードを Media Foundation へ移す

- ブランチ：`feat/mf-decode`（dev の 761c363 から）。push・マージはしていない（メインが判断する）
- 背景：docs/distribution-plan.md「特許の確認」。Store を有料にするため、ffmpeg 自身の H.264 デコーダを配布物から外す
- 検証に使ったハーネス・録画は scratchpad の使い捨て（リポジトリには入れていない）。結果だけをここに残す

## やったこと

### 1. アプリ側（コミット 1：cef1ee9）
- `Tottepeta.Windows/Export/MfVideoReader.cs`：SourceReader で NV12 にデコード。余白（高さ 16 の倍数・ピッチ）を除いて録画の大きさちょうどの NV12 を書く。ピッチ＝幅なら面ごとにコピーせず書く
- `Tottepeta.Windows/Export/RawVideoFeed.cs`：名前付きパイプ（`\\.\pipe\tottepeta-<guid>`、CurrentUserOnly、1 インスタンス）を作り、ffmpeg が開いたら流す。シーク → 一定 fps に並べ直し → 範囲の終わりで読むのをやめる
- `Tottepeta.Windows/Export/MfMediaInfo.cs`：録画の長さ。MF_PD_DURATION が無い（落ちた録画）ときは圧縮サンプルを最後までたどる（デコードしない）。`FfmpegMediaInfo` と `Core/Export/FfmpegDuration`（とそのテスト）は削除。復元は ffmpeg が無くても長さを読める
- `Tottepeta.Core/Export/ConstantFrameRateSchedule.cs`：フレームの時刻 → 一定 fps のコマ割り（純粋ロジック、テストあり）
- `FfmpegArguments`：映像の入力を rawvideo（nv12・24fps・色の記録つき）のパイプに。映像の `-ss` は外し（シークは読み込み側）、音声の WAV の `-ss` は残す。フィルタの先頭で `format=yuv420p`。カーソルのスプライトは録画と同じ変換式で YUV に
- `FfmpegExportTranscoder`：各パス（2 パス・作り直しを含む）と予想サイズの解析のたびにパイプを作り直して流す。読み込みの失敗は ffmpeg の終了コードより先に確かめて失敗にする（途中でパイプを閉じると ffmpeg は正常終了してしまうため）
- `AppController`：復元の長さを `MfMediaInfo` で読む

### 2. ffmpeg のビルド（コミット 2）
- `build/ffmpeg/build.sh`：`--enable-demuxer=wav,rawvideo`、`--enable-decoder=pcm_s16le,rawvideo`、`--enable-parser=h264` を削除（mov demuxer・h264 デコーダ・h264 パーサを外す）
- `.github/workflows/ffmpeg-deps.yml` の動作確認：rawvideo / wav の demuxer、rawvideo / pcm_s16le のデコーダがあること、h264 デコーダと mov demuxer が無いことを確かめる（r7 に当てて、両方を検出して止まることを確認済み）

## 決めたこと（設計）

- **可変フレームレートの伝え方**：ffmpeg には時刻のない rawvideo を 24fps（収録と同じ `RecordingPipeline.Fps`）の一定間隔で渡し、複製・間引きは C# 側（`ConstantFrameRateSchedule`）で決める。出力の k 番目のコマ＝録画上の時刻 `start + k/24` に最も近いフレーム（その時刻から半コマ先までに始まる最後のフレーム）。ffmpeg の fps フィルタ（round=near）と同じ選び方で、カーソルのスプライト（`CursorLayer.SourceTime`）と時刻が揃う。コマ数は `CursorLayer.FrameCount` と同じ切り上げ。書き出しの fps（15 など）への変換は従来どおり ffmpeg の `fps` フィルタ
- **シーク**：`SetCurrentPosition(trim.Start)` → 直前のキーフレームから読み直し、開始より前のフレームは並べ直しで捨てる。保持するのは IMFSample 1 枚だけで、出力するときだけ画素を読む（捨てるフレームはコピーしない）
- **色**：rawvideo には色の記録が無いので、入力に録画ファイルと同じ記録（`-colorspace bt709|bt470bg -color_primaries bt709 -color_trc bt709 -color_range tv`）を付ける。NV12 は最初に `format=yuv420p` へ並べ替える（下の「確認できたこと」参照）
- **音声**：MP4 に音声は無い（入力ごとの WAV を ffmpeg が直接読む）。AAC のデコードは元から不要で、mov demuxer は映像のためだけだった。音声側の変更は無し
- **失敗の扱い**：MF で開けない・読めない録画は「録画の映像を読み込めませんでした。」（原因の行は自前の InvalidDataException の文か「Media Foundation のエラー（0x…）」）

## 確認できたこと（2026-12-06、Windows 11 26H2、AMD GPU、同梱 r7 = ffmpeg 8.1.3）

- **アプリの録画を読める**：RecordingPipeline + WGC + MfRecordingEncoder で録った実画面（3440×1440）と、同じ SinkWriter に合成映像（1920×1080 / 800×500、処理落ちのコマ飛びあり）を書いたもの。すべて SourceReader で読めた
  - 録画は MP4 の中で 24fps の等間隔（時間軸 1/24000）。処理落ちで index を飛ばしても、入ったフレームは等間隔に詰められていた（この PC のエンコーダ）。等間隔でない録画にも並べ直しで対応している
  - キーフレームは先頭の 1 つだけ（AMD のエンコーダ）。後ろの方でトリムすると先頭からデコードする（旧方式も同じ）
- **落ちた録画（終了処理されなかった断片化 MP4）を読める**：最後の書きかけの断片だけ読めず、ffmpeg が読める範囲と同じ（例：19.667 秒）。MF_PD_DURATION は無い（MF_E_ATTRIBUTENOTFOUND）ので、長さはサンプルをたどって取る（ffprobe と一致）
- **デコーダ出力の並び**：最初のサンプルで CurrentMediaTypeChanged が来て、MF_MT_FRAME_SIZE が余白込み（1920×1088、800×512）になり、MinimumDisplayAperture に見える範囲が入る。ピッチは IMF2DBuffer2 で取る（3440 → 3456、800 → 832）。余白を除いた NV12 は ffmpeg のデコードとバイト単位で一致（3 種類の大きさとも）
- **シーク**：キーフレームが 1 秒ごとの MP4 で、10.3 秒・10.49 秒へのシークは 10.0 秒から読み直す（後ろへ飛ばない）。書き出しの先頭は最も近いコマ（10.3 秒 → 247 番、10.49 秒 → 252 番。合成映像に埋めたフレーム番号で確認）
- **旧方式（ffmpeg が MP4 を直接読む）との比較**（同じ r7・h264_amf・aac_mf）
  - カーソルなしは **映像がビット単位で一致**（PSNR inf）：トリムなし・切り抜き＋縮小・BT.601 の小さい録画・落ちた録画。音声も一致（MD5）
  - 最初は NV12 のまま BT.601 → BT.709 の scale に入れたため一致しなかった（PSNR 47）。`format=yuv420p` を先頭に入れて一致
  - トリムの開始が途中のとき、旧方式は開始より後のコマから始まり、先頭のコマを 2 回出すことがあった。新方式は最も近いコマから 1 回ずつ。コマ数は 1 つ多くなることがある（切り上げ。カーソルのスプライトの数と同じ）
  - **カーソルの色が旧方式で間違っていた**：旧方式は MP4 から読んだ映像の色空間が unknown 扱いになり、ffmpeg が BT.709 で作ったスプライトを BT.601 へ変換し直していた（1080p で赤が Y=80、正しくは 62）。新方式は正しい色になる。小さい録画（BT.601）ではスプライトを常に BT.709 で作ると後段で二重に変換されるので、録画と同じ変換式で作るようにした（赤が Y=62）。このためカーソルありの書き出しは旧方式と一致しない（PSNR 40〜47）が、新方式の方が正しい
- **速さ**：ほぼ変わらない（1080p 8.5 秒の書き出し 1.48 → 1.3〜1.8 秒、3440×1440 → 1720×720 で 1.93 → 1.9〜2.1 秒、予想サイズの解析 1.79 → 1.80 秒）。見積もりの「約 2 倍」より小さい
- 2 パス（libx264、完全版 ffmpeg 9.0）、作り直しのループ、中断（途中のファイルもパイプも残らない）、壊れた MP4（失敗として扱われる）も確認
- **build.sh**：ffmpeg 8.1.3 のソース（SHA256 一致）を WSL で configure し（Linux 向け、同じ部品の選び方）、新しい選び方で h264 デコーダ・パーサ・mov demuxer が消え、mp4 / mov muxer と h264_metadata bsf（cbs_h264）が残ることを確認。パーサは mov muxer が引き込む ac3 だけ
- 単体テスト 140 件が通る。Release ビルドの警告 0

## 未確認

- **新しい ffmpeg（build.sh 変更後）の実物**：mingw の無い環境なのでビルドしていない。ffmpeg-deps の CI 実行・動作確認・deps.json の更新はメインが行う。更新後に一度実機で書き出しを通すこと（新方式は r7 でも動くことは確認済み）
- **アプリの画面からの通し**：WPF の画面は操作していない。録画・書き出し・解析はハーネスから本物の部品（RecordingPipeline / WgcScreenCapturer / MfRecordingEncoder / FfmpegExportTranscoder / FfmpegProbe）を呼んで確かめた。プレビュー画面の予想サイズの解析と、復元のダイアログの長さは画面で一度確かめたい
- **Windows 10**：MF の H.264 デコーダは Windows 10 にもある（N エディションは Media Feature Pack が要るが、その場合は収録のエンコーダも無い）。実機では未確認
- **ハードウェアデコード**：使っていない（ソフトウェアのデコーダで十分速かった）

## 残り・次の手

1. [メイン] ffmpeg-deps を実行 → 新しいリリース（r8）を deps.json に写す → 実機で書き出しを確認
2. [メイン] docs/distribution-plan.md の「特許の確認」の 1 を「対応済み（次のリリースから）」に更新するか判断（このブランチでは「検証」の未確認の行と対応の段落だけ書き換えた）
3. [任意] 収録のキーフレーム間隔を決める（CODECAPI_AVEncMPVGOPSize など）。今は先頭の 1 つだけなので、長い録画の後ろの方をトリムすると先頭からデコードする（旧方式も同じだが、短くできる） → docs/work/recording-gop.md
4. [任意] 画面での通し（録画 → プレビュー → 予想サイズ → 書き出し、落ちた録画の復元）
