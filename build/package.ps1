<#
.SYNOPSIS
  ポータブル zip（単一 exe + 隣接 ffmpeg + ライセンス表記）を作る。

.PARAMETER FfmpegDir
  同梱する ffmpeg のフォルダ（ffmpeg.exe と、shared ビルドならその DLL、LICENSE を含む）。
  配布物のライセンスに関わるため、既定値は持たない（docs/implementation-plan.md §5.2 を参照）。

.PARAMETER ReadyToRun
  アプリ側アセンブリも ReadyToRun にする。単一 exe では Windows SDK の投影 DLL まで R2R 化されて
  exe が 181MB → 243MB に膨らみ、初回起動が 1.9 秒 → 5.1 秒に悪化したため既定では使わない
  （.NET ランタイム自体は R2R 済みで配布されている）。docs/implementation-plan.md §5.2 を参照。

.EXAMPLE
  pwsh build/package.ps1 -FfmpegDir C:\deps\ffmpeg-lgpl-shared\bin -Version 0.1.0
#>
param(
    [Parameter(Mandatory)] [string]$FfmpegDir,
    [string]$Version = '0.1.0',
    [switch]$ReadyToRun
)
$ErrorActionPreference = 'Stop'
$repo = Split-Path $PSScriptRoot -Parent
$out = Join-Path $repo 'artifacts'
$stage = Join-Path $out "Tottepeta-$Version-win-x64"

if (-not (Test-Path (Join-Path $FfmpegDir 'ffmpeg.exe'))) { throw "ffmpeg.exe が見つかりません: $FfmpegDir" }
if (Test-Path $stage) { Remove-Item $stage -Recurse -Force }

# 単一 exe・自己完結。圧縮は起動時間（2秒以内）を優先して行わない（圧縮すると初回起動 7.5 秒）。
dotnet publish (Join-Path $repo 'src/Tottepeta.App') -c Release -r win-x64 --self-contained `
    -p:PublishSingleFile=true -p:PublishReadyToRun=$($ReadyToRun.IsPresent) -p:IncludeNativeLibrariesForSelfExtract=true `
    -p:DebugType=none -p:Version=$Version -o $stage
if ($LASTEXITCODE -ne 0) { throw 'dotnet publish failed' }

# ffmpeg は exe に埋め込まず隣に置く（仕様§3）。ffprobe / ffplay は使わないので入れない。
$ff = New-Item -ItemType Directory -Force (Join-Path $stage 'ffmpeg')
Copy-Item (Join-Path $FfmpegDir 'ffmpeg.exe') $ff
Get-ChildItem $FfmpegDir -Filter *.dll | Copy-Item -Destination $ff
Get-ChildItem (Split-Path $FfmpegDir -Parent), $FfmpegDir -File -ErrorAction SilentlyContinue |
    Where-Object Name -match '^(LICENSE|COPYING|README)' | Copy-Item -Destination $ff

Copy-Item (Join-Path $repo 'THIRD-PARTY-NOTICES.md') $stage

$zip = "$stage.zip"
if (Test-Path $zip) { Remove-Item $zip }
Compress-Archive -Path (Join-Path $stage '*') -DestinationPath $zip
"packaged: $zip ($([math]::Round((Get-Item $zip).Length / 1MB, 1)) MB)"
