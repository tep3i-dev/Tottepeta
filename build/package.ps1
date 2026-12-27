<#
.SYNOPSIS
  配布物（ポータブル zip と、任意でインストーラー）を作る。LGPL 版の ffmpeg を同梱する（1通りのみ）。
  書き出しは GPU / Windows 標準のエンコーダで行う（docs/implementation-plan.md §5.2-13）。

.PARAMETER FfmpegZip
  ffmpeg-deps ワークフローで作った ffmpeg-lgpl-win64.zip。

.PARAMETER FfmpegSourceUrl
  同梱した ffmpeg のソース一式（ffmpeg-lgpl-sources.tar）を置いた ffmpeg-deps リリースの URL。
  ffmpeg\README.txt に書き足す（LGPL のソース提供。アプリのリリースにはソースを置かない）。

.PARAMETER PublishDir
  dotnet publish 済みのフォルダ。省略時はここで publish する。

.PARAMETER Installer
  Inno Setup（iscc.exe）でインストーラーも作る。管理者権限なしでユーザーのフォルダに入れる。

.PARAMETER ReadyToRun
  アプリ側アセンブリも ReadyToRun にする。単一 exe では Windows SDK の投影 DLL まで R2R 化されて
  exe が 181MB → 243MB に膨らみ、初回起動が 1.9 秒 → 5.1 秒に悪化したため既定では使わない。

.EXAMPLE
  pwsh build/package.ps1 -Version 0.1.0 -FfmpegZip dist/ffmpeg-lgpl-win64.zip -FfmpegSourceUrl https://github.com/<owner>/Tottepeta/releases/tag/ffmpeg-deps-8.1.3-r7 -Installer
#>
param(
    [string]$Version = '0.1.0',
    [Parameter(Mandatory)] [string]$FfmpegZip,
    [Parameter(Mandatory)] [string]$FfmpegSourceUrl,
    [string]$PublishDir,
    [switch]$Installer,
    [switch]$ReadyToRun
)
$ErrorActionPreference = 'Stop'
$repo = Split-Path $PSScriptRoot -Parent
$out = Join-Path $repo 'artifacts'
$stage = Join-Path $out "stage\Tottepeta"
New-Item -ItemType Directory -Force $out | Out-Null

if (-not (Test-Path $FfmpegZip)) { throw "-FfmpegZip が見つかりません: $FfmpegZip" }
if ($FfmpegSourceUrl -notmatch '^https://') { throw "-FfmpegSourceUrl は https の URL にしてください: $FfmpegSourceUrl" }

if (-not $PublishDir) {
    # 単一 exe・自己完結。圧縮は起動時間（2秒以内）を優先して行わない（圧縮すると初回起動 7.5 秒）。
    $PublishDir = Join-Path $out 'publish'
    if (Test-Path $PublishDir) { Remove-Item $PublishDir -Recurse -Force }
    dotnet publish (Join-Path $repo 'src/Tottepeta.App') -c Release -r win-x64 --self-contained `
        -p:PublishSingleFile=true -p:PublishReadyToRun=$($ReadyToRun.IsPresent) -p:IncludeNativeLibrariesForSelfExtract=true `
        -p:DebugType=none -p:Version=$Version -o $PublishDir
    if ($LASTEXITCODE -ne 0) { throw 'dotnet publish failed' }
}

if (Test-Path (Split-Path $stage)) { Remove-Item (Split-Path $stage) -Recurse -Force }
New-Item -ItemType Directory -Force $stage | Out-Null
Copy-Item (Join-Path $PublishDir '*') $stage -Recurse
Copy-Item (Join-Path $repo 'THIRD-PARTY-NOTICES.md') $stage

# ffmpeg は exe に埋め込まず隣に置く（仕様§3）。zip には ffmpeg.exe・LICENSE.txt・README.txt（ソースの入手先）が入っている。
$ff = New-Item -ItemType Directory -Force (Join-Path $stage 'ffmpeg')
Expand-Archive $FfmpegZip -DestinationPath $ff -Force
$ffexe = Join-Path $ff 'ffmpeg.exe'
if (-not (Test-Path $ffexe)) { throw "ffmpeg.exe が zip にありません: $FfmpegZip" }
$encoders = & $ffexe -hide_banner -encoders | Out-String
if ($encoders -match '\slibx264\s') { throw '同梱する ffmpeg が LGPL 版ではありません（libx264 が入っています）' }
if ((& $ffexe -hide_banner -version | Out-String) -match '--enable-(gpl|nonfree)') { throw '同梱する ffmpeg が LGPL 版ではありません（configure に --enable-gpl / --enable-nonfree）' }
# README.txt の「同じ GitHub Release」はビルドした ffmpeg-deps リリースを指す。アプリのリリースから辿れるよう URL を書き足す。
$readme = Join-Path $ff 'README.txt'
[IO.File]::AppendAllText($readme, "`r`nソースコード一式（ffmpeg-lgpl-sources.tar）の入手先: $FfmpegSourceUrl`r`n", [Text.UTF8Encoding]::new($false))
$summary = "English summary: this FFmpeg is licensed under the LGPL v2.1 or later (LICENSE.txt). It is a separate executable that Tottepeta only runs as a child process.`r`nFull source code (ffmpeg-lgpl-sources.tar): $FfmpegSourceUrl`r`n`r`n"
[IO.File]::WriteAllText($readme, $summary + [IO.File]::ReadAllText($readme), [Text.UTF8Encoding]::new($false))

$zip = Join-Path $out "Tottepeta-$Version-portable.zip"
if (Test-Path $zip) { Remove-Item $zip }
Compress-Archive -Path $stage -DestinationPath $zip
"portable:  $zip ($([math]::Round((Get-Item $zip).Length / 1MB, 1)) MB)"

if ($Installer) {
    $iscc = (Get-Command iscc.exe -ErrorAction SilentlyContinue)?.Source
    if (-not $iscc) {
        # winget のユーザー単位インストールは %LOCALAPPDATA%\Programs に入る。
        $iscc = @("$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe", "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe", "$env:ProgramFiles\Inno Setup 6\ISCC.exe") |
            Where-Object { Test-Path $_ } | Select-Object -First 1
    }
    if (-not $iscc) { throw 'Inno Setup 6（ISCC.exe）が見つかりません' }
    $name = "Tottepeta-$Version-setup"
    & $iscc /Q "/DAppVersion=$Version" "/DStageDir=$stage" "/DOutputDir=$out" "/DOutputName=$name" (Join-Path $PSScriptRoot 'installer\Tottepeta.iss')
    if ($LASTEXITCODE -ne 0) { throw 'iscc failed' }
    "installer: $(Join-Path $out "$name.exe")"
}
