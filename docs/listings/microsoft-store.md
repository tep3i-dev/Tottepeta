# Microsoft Store の掲載文（下書き）

Partner Center の「Store の掲載情報」に写して使う。値段は有料（2026-12-06 決定）。金額は未決（`docs/distribution-plan.md`）。

## 共通

- 製品名：Tottepeta（Partner Center で予約する。日本語の表示名も Tottepeta のまま）
- カテゴリ：写真とビデオ（Photo & video）。サブとして生産性（Productivity）も検討
- プライバシーポリシーの URL：https://github.com/tep3i-dev/Tottepeta/blob/main/docs/privacy.md
- Web サイト：https://github.com/tep3i-dev/Tottepeta
- サポートの連絡先：https://github.com/tep3i-dev/Tottepeta/issues
- スクリーンショット：`docs/images/` の launcher.png、recording.png、preview.png、completion.png、crop.png、cursor.gif（静止画にする）。Store は 1366×768 以上を求めるので、必要なら撮り直す

## 日本語

### 短い説明

画面を録画して、メールやチャットにそのまま貼れる軽い MP4 にするアプリ。3 つから選ぶだけで、ちょうどいい画質と容量に。

### 説明

Tottepeta（録ってペタッ）は、画面を録画して、メールやチャットにそのまま貼れる軽い MP4 ファイルにする Windows アプリです。

「ウィンドウ」「範囲」「全画面」から選ぶとすぐに録画が始まります。止めたら、前後のいらない部分をカットして、「メール用（10MB 以下）」「標準（25MB 以下）」「高画質」の 3 つから選ぶだけ。それぞれの予想サイズが表示されるので、画質や容量の設定に悩むことはありません。

保存した動画は「コピー」を押すとクリップボードに入り、Teams、Slack、メール、PowerPoint にそのまま貼り付けられます。

操作手順の共有、不具合の報告、ソフトの使い方の説明などに向いています。

・クリックした場所を強調して、どこを押したかが伝わる動画に（あとから入れるか外すかを選べます）
・マイクの声と PC の音を一緒に録音
・映したい範囲だけを切り抜き
・録画中のバーと枠は動画に写りません
・アプリが落ちても、次の起動で途中までの録画を復元
・インターネットに接続せず、録画を外部に送りません

本アプリはオープンソース（MIT License）です。

### 機能（箇条書きの欄）

- ウィンドウ・範囲・全画面を選んですぐに録画
- 「メール用」「標準」「高画質」の 3 つから選んで保存
- 保存した動画をコピーして、チャットやメールにそのまま貼り付け
- 前後のカットと、範囲の切り抜き
- クリックの強調表示
- マイクと PC の音の録音
- 異常終了した録画の復元
- 書き出しに GPU（NVIDIA / AMD / Intel）を使って高速

### 検索用のキーワード

画面録画、録画、スクリーンレコーダー、画面キャプチャ、MP4、動画 共有、操作説明

### 新機能（リリースノート）

最初の版は空でよい。以降は GitHub のリリースノートの要約を入れる。

## English

### Short description

Record your screen and get a small MP4 you can paste straight into email or chat. Just pick one of three presets for the right quality and size.

### Description

Tottepeta is a Windows app that records your screen and turns it into a small MP4 file you can paste straight into an email or chat.

Choose Window, Region, or Full screen and recording starts right away. When you stop, trim the unwanted start and end, then pick one of three presets: Email (10 MB or less), Standard (25 MB or less), or High quality. The expected file size is shown for each, so you never have to fiddle with quality or bitrate settings.

Press "Copy" and the saved video goes to the clipboard, ready to paste into Teams, Slack, email, or PowerPoint.

Great for sharing how-to steps, reporting bugs, and explaining how to use software.

• Highlight clicks so viewers can see what you pressed (you can turn it on or off after recording)
• Record your microphone and system audio together
• Crop the video to just the area you want to show
• The recording bar and frame never appear in the video
• If the app closes unexpectedly, restore the recording on the next start
• Works offline and never sends your recordings anywhere

Tottepeta is open source (MIT License).

### Product features

- Record a window, a region, or the full screen in one click
- Save with one of three presets: Email, Standard, or High quality
- Copy the saved video and paste it straight into chat or email
- Trim the start and end, and crop to an area
- Click highlighting
- Microphone and system audio recording
- Recovery of interrupted recordings
- Fast export using your GPU (NVIDIA / AMD / Intel)

### Search terms

screen recorder, screen recording, screen capture, record screen, MP4, video sharing, tutorial

## 審査で聞かれそうなこと（申請の「認定の注記」に書く）

- 画面の取り込みは Windows.Graphics.Capture を使い、ユーザーが選んだウィンドウ・範囲・画面だけを録画する。録画中は赤い枠とバーで録画中であることを示す
- マイクは、ユーザーがランチャーでオンにしたときだけ使う
- インターネットには接続しない
- 書き出しに同梱の ffmpeg（LGPL、別の実行ファイル）を子プロセスで起動する
