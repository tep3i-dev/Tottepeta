# プライバシーポリシー / Privacy Policy

**日本語** | [English](#english)

最終更新：2026-12-27

Tottepeta（以下「本アプリ」）は、画面の録画を MP4 ファイルで保存する Windows アプリです。本アプリが扱う情報と、その扱い方を説明します。

## 要点

- **本アプリはインターネットに接続しません。** 録画・音声・設定・ログを、作者や第三者のサーバーに送ることはありません
- アカウント登録、利用状況の収集（テレメトリ）、広告、解析ツールはありません
- 録画したものは、あなたが保存先に選んだ場所と、下に書く PC 内の作業用フォルダにだけ置かれます

## 本アプリが PC 内に保存するもの

| 種類 | 内容 | 場所 |
|---|---|---|
| 録画の中間ファイル | 録画中の映像と、マイク・PC の音の WAV | `%LOCALAPPDATA%\Temp\Tottepeta` |
| 書き出した動画 | あなたが保存を選んだ MP4 | あなたが選んだフォルダ |
| 設定 | マイク・PC の音・カーソルのオンとオフ、録画の始め方、ランチャーを手前に出すか、表示言語、最後に保存したフォルダ | `%LOCALAPPDATA%\Tottepeta\settings.json` |
| ログ | 起動・録画・書き出しの記録とエラーの内容（Windows のバージョン、録画の方法と大きさ、ファイルの場所など） | `%LOCALAPPDATA%\Tottepeta\logs` |
| その他 | 書き出しに使える機能の調べた結果、異常終了を見つけるための印 | `%LOCALAPPDATA%\Tottepeta` |

- 中間ファイルは、保存または破棄したときに削除します。アプリが異常終了したときは、次の起動で録画を復元できるよう残し、24 時間を過ぎたものは削除します
- ログには、録画したウィンドウの題名や画面の内容は書きません
- Microsoft Store 版では、これらは Windows がアプリ専用に用意する場所に保存され、アンインストールすると削除されます。GitHub 版・BOOTH 版では、アンインストールやフォルダの削除のあとも `%LOCALAPPDATA%\Tottepeta` が残るので、不要なら手で削除してください

## マイクと PC の音

マイクと PC の音は、ランチャーでオンにしたときだけ録音します。録音したものは上の中間ファイルとして PC 内に置かれ、保存するときにあなたが選んだ場合だけ動画に入ります。Windows の設定（プライバシーとセキュリティ → マイク）で、本アプリのマイクの使用を止めることもできます。

## クリップボード

保存完了の画面で「コピー」を押すと、保存した動画ファイルをクリップボードにコピーします。それ以外のときにクリップボードを読み書きすることはありません。

## 第三者に渡る情報

本アプリから第三者に情報を渡すことはありません。ただし、次のものは本アプリの外の仕組みです。

- Microsoft Store 版の購入・ダウンロード・更新・クラッシュの報告は、Microsoft が扱います（[Microsoft のプライバシーに関する声明](https://privacy.microsoft.com/ja-jp/privacystatement)）
- 不具合の報告にログを添えるかどうかは、あなたが決めます。添える前に中身を確かめてください

## 変更

このポリシーを変えるときは、このページを更新し、上の「最終更新」の日付を改めます。

## 問い合わせ

GitHub の [Issues](https://github.com/tep3i-dev/Tottepeta/issues) からお問い合わせください。

---

<a id="english"></a>

# Privacy Policy

[日本語](#プライバシーポリシー--privacy-policy) | **English**

Last updated: December 27, 2026

Tottepeta ("the app") is a Windows app that records your screen and saves it as an MP4 file. This page explains what information the app handles and how.

## Summary

- **The app does not connect to the internet.** It never sends recordings, audio, settings, or logs to the developer or to any third party
- There is no account, no usage tracking (telemetry), no advertising, and no analytics
- Recordings are stored only in the folder you choose to save to and in the working folders on your PC listed below

## What the app stores on your PC

| Type | Contents | Location |
|---|---|---|
| Temporary recording files | Video being recorded, and WAV files for the microphone and system audio | `%LOCALAPPDATA%\Temp\Tottepeta` |
| Exported videos | MP4 files you chose to save | The folder you choose |
| Settings | Microphone / system audio / cursor on or off, how recording starts, whether the launcher stays on top, display language, the last folder you saved to | `%LOCALAPPDATA%\Tottepeta\settings.json` |
| Logs | Records of start-up, recording, and export, and error details (Windows version, capture mode and size, file locations, etc.) | `%LOCALAPPDATA%\Tottepeta\logs` |
| Other | Results of checking which export features are available, and markers used to detect an unexpected exit | `%LOCALAPPDATA%\Tottepeta` |

- Temporary recording files are deleted when you save or discard a recording. If the app exits unexpectedly, they are kept so the recording can be restored on the next start, and files older than 24 hours are deleted
- Logs never include the titles of recorded windows or what was on the screen
- In the Microsoft Store version, these files are kept in a location Windows sets aside for the app and are removed when you uninstall it. In the GitHub and BOOTH versions, `%LOCALAPPDATA%\Tottepeta` remains after uninstalling or deleting the app folder; delete it manually if you no longer need it

## Microphone and system audio

The app records the microphone and system audio only when you turn them on in the launcher. The audio is stored on your PC as temporary files and is included in the video only if you choose so when saving. You can also block the app from using the microphone in Windows Settings (Privacy & security → Microphone).

## Clipboard

When you press "Copy" on the completion screen, the app copies the saved video file to the clipboard. It does not read or write the clipboard at any other time.

## Information shared with third parties

The app does not share any information with third parties. The following are handled outside the app:

- Purchases, downloads, updates, and crash reports for the Microsoft Store version are handled by Microsoft ([Microsoft Privacy Statement](https://privacy.microsoft.com/privacystatement))
- Whether to attach a log to a bug report is up to you. Please check its contents before attaching it

## Changes

If this policy changes, this page will be updated along with the "Last updated" date above.

## Contact

Please contact us through [GitHub Issues](https://github.com/tep3i-dev/Tottepeta/issues).
