# 配布とライセンスの方針

2026-12-06 に決めたこと。

## ライセンス

- 本体は **MIT License**（`LICENSE`、著作権者 `tep3i-dev`）
- 理由：依存する部品（.NET / WPF、C#/WinRT、Vortice、SharpGen）がすべて MIT でそろう。FFmpeg（LGPL）は別の実行ファイルとして子プロセスで起動しており、本体のライセンスを縛らない
- **「Tottepeta」「録ってペタッ」の名前とロゴ（アイコン）は MIT の対象外**。README の「ライセンス」の節に書く。第三者が同じ名前・ロゴで Microsoft Store などへ出すのを防ぐため。LICENSE ファイルは GitHub がライセンスを判定できるよう、MIT の原文のままにする

## 窓口の役割分担

| 窓口 | 対象 | 値段 | 署名 |
|---|---|---|---|
| Microsoft Store | 一般の Windows ユーザー | 有料（2026-12-06 決定。値段は未決）。署名付きで警告が出ないことと自動更新にお金を払ってもらう | Store が署名 |
| BOOTH | 日本の人 | 「応援版」として 100 / 300 / 500 円の 3 種（2026-12-06 決定）。中身は GitHub 版と同じと明記する | なし |
| GitHub（Releases / Sponsors） | 世界・開発者。OSS として公開 | 無料。GitHub Sponsors で任意の寄付 | なし |

- Store で署名されたパッケージを Store の外（BOOTH など）で配ることはしない（想定されていない使い方で、規約に触れるおそれがある）
- Store のポリシーにある「他で無料のオープンソースで利益を得てはならない」は、作者本人ではなく無断で出品する第三者向けと Microsoft が説明している
- BOOTH・GitHub の版には SmartScreen の警告が出る。README（既存の NOTE）と BOOTH の説明で「詳細情報 → 実行」を案内し、警告なしで使いたい人には Store 版を案内する
- 売上・寄付はどちらも雑所得として扱う

## 見送ったこと

- Azure Artifact Signing（旧 Trusted Signing）：個人は米国とカナダのみ（2026 年時点）で使えない
- 市販のコード署名証明書：年に数万円かかり、SmartScreen の評判がつくまで時間もかかる
- Store 以外の版への署名は、必要になったら SignPath Foundation の OSS 向け無料署名を検討する（公開の CI でのビルドが条件。有料配布への使用可否は要確認）

## 次の手

1. [済] LICENSE、`.github/FUNDING.yml`（中身はコメントで仮置き）、README の「ライセンス」「応援する」の節
2. [ユーザー] GitHub Sponsors に申し込む → 通ったら `FUNDING.yml` の `github:` を有効にし、README のリンクを差し替える
3. [ユーザー] BOOTH に応援版を出す → URL を `FUNDING.yml` の `custom:` と README に入れる
4. Microsoft Store に出す段（別の段）
   - MSIX へのパッケージ化（有料で売るのに必要）
   - [済 2026-12-06] プライバシーポリシーのページ（`docs/privacy.md`、日本語と英語）
   - [済 2026-12-06] 掲載文の下書き（`docs/listings/`：GitHub Sponsors、BOOTH、Microsoft Store）
   - **前提**：プライバシーポリシーと Issues の URL は、リポジトリを公開（public）にしないと外から開けない。Store の申請と BOOTH の出品の前に公開する
   - H.264 のエンコーダーの確認 → 下の「特許の確認」を参照（2026-12-06 済み）
   - 審査での画面キャプチャの権限の説明、W-8BEN の登録
   - 出したら README の「ダウンロード」に Store 版を加える

## 特許の確認（2026-12-06）

有料で配る前に、配布物に含まれるコーデックの実装を確かめた。

**問題なし：H.264 のエンコーダー**
- 収録（Stage1）は Media Foundation の SinkWriter（`MfRecordingEncoder`）。GPU があれば GPU、無ければ Windows 標準のエンコーダー
- 書き出しは同梱した ffmpeg の `h264_nvenc` / `h264_qsv` / `h264_amf` / `h264_mf`。どれも GPU のメーカーか Windows のエンコーダーを呼ぶだけ
- libx264 は同梱しない（2026-12-05 の決定、implementation-plan §5.2-13）。`build/package.ps1` が libx264 や `--enable-gpl` / `--enable-nonfree` の混入を検出して止める

**残る点：同梱した ffmpeg が自前で持つ実装**（`build/ffmpeg/build.sh` の configure）
1. **H.264 のデコーダー**（`--enable-decoder=h264`）：収録した MP4 を書き出しで読むのに使う。ffmpeg 自身のソフトウェア実装で、H.264 の特許プール（Via LA の AVC）の対象になりうる
   - AVC のライセンスは年 10 万本まで無償の枠がある（数百円の規模なら費用は 0 だが、形式上はライセンスの締結が前提）
   - 避けるなら、デコードを Windows（Media Foundation の SourceReader）に任せて、生の映像を ffmpeg に渡す形に変える（大きな変更）
2. **AAC のエンコーダー**（`--enable-encoder=aac`）：ffmpeg 自身の実装。AAC の特許プールの対象になりうる
   - 避けるなら、ffmpeg の `aac_mf`（Windows の AAC エンコーダーを呼ぶ）に替える。下の検証のとおり、Windows 11 ではアプリの全設定（メール用のモノラル 64kbps を含む）がそのまま使える

**対応**：2 の AAC は 2026-12-06 に `aac_mf` へ切り替えた（`build.sh` から `aac` を外し、`FfmpegProbe` が全設定を試し書きして選ぶ）。同梱する ffmpeg は `ffmpeg-deps-8.1.3-r7`（`aac` なし、`aac_mf` あり。`build/ffmpeg/deps.json`）。次のアプリのリリース（v0.2.5 以降）から反映される。v0.2.4 までが参照している `ffmpeg-deps-8.1.3-r5` のリリースは、LGPL のソース提供のため消さない。1 のデコーダーは、Store を有料にすると決めたときに着手する。

**判断（2026-12-06 決定）**：Store は**有料**にする。これにより 1 の H.264 のデコーダーを Media Foundation の SourceReader に替える作業に着手する（下の「検証」と「変更の規模の見積もり」を参照）。Store の値段そのものは未決。

**実装（2026-12-06、feat/mf-decode）**：書き出しの映像は SourceReader でデコードし、rawvideo（NV12）を名前付きパイプで ffmpeg に渡す形にした。`build.sh` から `decoder=h264`、`parser=h264`、`demuxer=mov` を外した（音声は入力ごとの WAV なので mov demuxer は不要）。同梱する ffmpeg は `ffmpeg-deps-8.1.3-r8`（ffmpeg-deps の実行 47628309003。h264 のデコーダー・パーサー、mov demuxer、aac がないことを確かめた）。これで 1 と 2 はどちらも対応済みで、次のアプリのリリースから反映される。r7 のリリースも LGPL のソース提供のため消さない。アプリの画面からの通し（録画 → プレビューの予想サイズ → 書き出し（トリムあり）、落ちた録画の復元）は 2026-12-06 に Windows 11・AMD の PC でユーザーが確認した。未確認：Windows 10。経過と確認の結果は docs/work/mf-decode.md。

## 検証（2026-12-06、Windows 11 26H2、手元の AMD GPU の PC）

試作は scratchpad に置いた使い捨て（リポジトリには入れていない）。結果だけを残す。

**aac_mf**
- 同梱の LGPL 版 ffmpeg（n8.1.3）に `aac_mf` は**すでに入っている**（`--enable-mediafoundation` で有効になる）。ビルドの変更は `--enable-encoder=aac` を外すだけでよい
- アプリが使う全設定が通った：モノラル 64 / 96kbps、ステレオ 96 / 128 / 160kbps（いずれも AAC-LC、44.1kHz / 48kHz）
- 中間の値は切り上がる（80kbps → 96kbps）。ステレオ 48 / 64kbps は HE-AAC になる（アプリでは使わない）
- **未確認**：Windows 10 の AAC エンコーダーが同じ値を受け付けるか（文書上は 96kbps 以上だけの可能性がある）。受け付けない環境に備え、`FfmpegProbe` の試し書きで確かめて、だめなら 96kbps に上げる、などの逃げ道が要る
- **未確認**：ffmpeg の `aac` との聞き比べ（音質）

**Media Foundation の SourceReader でデコードして rawvideo で ffmpeg に渡す形**
- 素材：`h264_mf` で作った 60 秒・30fps の MP4（1920×1080 / 1440×900 / 800×500）
- **画素は ffmpeg 自身のデコードと完全に一致**（Y / U / V とも PSNR inf）。NV12 で受ければ、今の `in_color_matrix` / `in_range=tv` の扱いをそのまま使える
- 注意：デコーダーの出力は高さが 16 の倍数に揃えられ、余白の行が付く（1080 → 1088、900 → 912、500 → 512）。`MF_MT_FRAME_SIZE` は余白なしの値を返すので、バッファの大きさ（本実装では IMF2DBuffer のピッチ）から読み、ffmpeg 側で crop する
- 速さ（60 秒の 1080p）：

  | 処理 | ffmpeg が直接読む | SourceReader → パイプ |
  |---|---|---|
  | デコードだけ | 1.2 秒 | 4.5 秒 |
  | 720p へ縮小して h264_mf で書き出し | 3.2 秒 | 6.9 秒 |
  | 同じく h264_amf | 3.1 秒 | 5.7 秒 |

  書き出し全体で約 2 倍。5 分の録画なら 15 秒 → 30 秒前後の見込み。フレームのコピーを減らす、パイプのバッファを大きくする、などで縮む余地はある
- MF のハードウェアデコードの指定（`MF_READWRITE_ENABLE_HARDWARE_TRANSFORMS`）は効果がほぼなかった（D3D のデバイスを渡していないため、ソフトウェアのデコーダーのまま）
- 2026-12-06 に確認（feat/mf-decode、詳細は docs/work/mf-decode.md）：アプリが実際に録った録画、クラッシュで終了処理されなかった MP4（書けた断片まで）とも SourceReader で読める。トリム開始位置へのシーク（直前のキーフレームから読み進めて捨てる）で、開始時刻に最も近いコマから書き出せる。旧方式と比べ、カーソルなしの書き出しは映像がビット単位で一致し、速さもほぼ変わらない

**変更の規模の見積もり**（調査の結果）
- ffmpeg が MP4 を読むのは `FfmpegArguments.cs` の `Pass()` と `BuildAnalysis()` だけ。映像の入力は常に 1 本
- 新しく要るもの：SourceReader でデコードするクラス、ffmpeg へフレームを流すクラス（stdin はカーソル用に使用中なので、映像は名前付きパイプ）
- 変えるもの：`FfmpegArguments`（入力を rawvideo に、トリムのシークを SourceReader 側へ）、`FfmpegExportTranscoder`（書き出し・2 パス・作り直し・予想サイズの解析のたびに流す）、`FfmpegMediaInfo`（録画の長さを MF で取る）、`FfmpegProbe` / `FfmpegCapabilities`（aac → aac_mf）、`build.sh`（`decoder=h264`、`parser=h264`、`demuxer=mov`、`encoder=aac` を外す）、引数のテストの多く
- 規模は中くらい。複数ファイルにまたがり、タイムスタンプとシークの扱いに設計の判断が要る
