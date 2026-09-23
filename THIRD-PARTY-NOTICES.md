# Third-party notices

Tottepeta の配布物には以下のソフトウェアが含まれます。

| コンポーネント | ライセンス | 入手元 |
|---|---|---|
| .NET Runtime / WPF | MIT | https://github.com/dotnet/runtime, https://github.com/dotnet/wpf |
| C#/WinRT (WinRT.Runtime, Microsoft.Windows.SDK.NET) | MIT | https://github.com/microsoft/CsWinRT |
| Vortice.Windows (Vortice.Direct3D11, Vortice.DXGI, Vortice.MediaFoundation, Vortice.DirectX, Vortice.Mathematics) | MIT | https://github.com/amerkoleci/Vortice.Windows |
| SharpGen.Runtime / SharpGen.Runtime.COM | MIT | https://github.com/SharpGenTools/SharpGenTools |
| FFmpeg（`ffmpeg\` フォルダ。同梱版のみ） | LGPL 版は LGPL v2.1 以降、GPL 版は GPL v3 以降（`ffmpeg\LICENSE.txt`） | https://ffmpeg.org/ |
| x264（GPL 版の FFmpeg に含まれる） | GPL v2 以降 | https://code.videolan.org/videolan/x264 |
| nv-codec-headers / AMF / libvpl（同梱版の FFmpeg に含まれる） | MIT | https://github.com/FFmpeg/nv-codec-headers, https://github.com/GPUOpen-LibrariesAndSDKs/AMF, https://github.com/intel/libvpl |

FFmpeg は Tottepeta 本体とは別の実行ファイルとして同梱し、子プロセスとして起動しています（本体は FFmpeg にリンクしていません）。
同梱した FFmpeg の版・configure の内容・部品は `ffmpeg\README.txt` に記載しています。
そのソースコード一式（FFmpeg、部品、ビルドスクリプト）は、同じ GitHub Release の `ffmpeg-gpl-sources.tar` / `ffmpeg-lgpl-sources.tar` から入手できます。
ffmpeg を同梱しない版では、ユーザーが入れた ffmpeg を使います（そのライセンスは入手元の表記に従います）。
