# 配布とライセンスの方針

2026-12-06 に決めたこと。

## ライセンス

- 本体は **MIT License**（`LICENSE`、著作権者 `tep3i-dev`）
- 理由：依存する部品（.NET / WPF、C#/WinRT、Vortice、SharpGen）がすべて MIT でそろう。FFmpeg（LGPL）は別の実行ファイルとして子プロセスで起動しており、本体のライセンスを縛らない
- **「Tottepeta」「録ってペタッ」の名前とロゴ（アイコン）は MIT の対象外**。README の「ライセンス」の節に書く。第三者が同じ名前・ロゴで Microsoft Store などへ出すのを防ぐため。LICENSE ファイルは GitHub がライセンスを判定できるよう、MIT の原文のままにする

## 窓口の役割分担

| 窓口 | 対象 | 値段 | 署名 |
|---|---|---|---|
| Microsoft Store | 一般の Windows ユーザー | 有料（数百円）。署名付きで警告が出ないことと自動更新にお金を払ってもらう | Store が署名 |
| BOOTH | 日本の人 | 「応援版」として数百円。中身は GitHub 版と同じと明記する | なし |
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
   - プライバシーポリシーのページ（録画データを外に送らないことを書く）
   - **H.264 のエンコーダーの確認**：GPU（NVENC / AMF / QSV）か Media Foundation なら特許の扱いはメーカー・OS 側でほぼ済んでいる。FFmpeg のソフトウェアのエンコーダーを使う経路があるなら、有料にする前に確かめる
   - 審査での画面キャプチャの権限の説明、W-8BEN の登録
   - 出したら README の「ダウンロード」に Store 版を加える
