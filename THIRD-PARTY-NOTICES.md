# Third-party notices

Tottepeta の配布物には以下のソフトウェアが含まれます。

| コンポーネント | ライセンス | 入手元 |
|---|---|---|
| .NET Runtime / WPF | MIT | https://github.com/dotnet/runtime, https://github.com/dotnet/wpf |
| C#/WinRT (WinRT.Runtime, Microsoft.Windows.SDK.NET) | MIT | https://github.com/microsoft/CsWinRT |
| Vortice.Windows (Vortice.Direct3D11, Vortice.DXGI, Vortice.MediaFoundation, Vortice.DirectX, Vortice.Mathematics) | MIT | https://github.com/amerkoleci/Vortice.Windows |
| SharpGen.Runtime / SharpGen.Runtime.COM | MIT | https://github.com/SharpGenTools/SharpGenTools |
| FFmpeg（`ffmpeg\` フォルダ、libx264 を含む GPL ビルド） | GPL v3 以降（`ffmpeg\LICENSE` を参照） | https://ffmpeg.org/ |
| x264（FFmpeg に含まれる） | GPL v2 以降 | https://code.videolan.org/videolan/x264 |

FFmpeg は Tottepeta 本体とは別の実行ファイルとして同梱し、子プロセスとして起動しています（本体は FFmpeg にリンクしていません）。
同梱した FFmpeg のビルド元・バージョンと、そのソースコードの入手方法は `ffmpeg\` フォルダ内の表記（README / LICENSE）に記載します。
GPL に従い、同梱した版のソースコードを求めに応じて提供します。
