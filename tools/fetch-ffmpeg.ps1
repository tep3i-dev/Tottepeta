#Requires -Version 7
<#
    tools/ffmpeg に Stage2 書き出し用の ffmpeg (LGPL shared build) を配置する。

    実装プラン §5-2 の決定に従い、BtbN/FFmpeg-Builds の lgpl-shared アセットを
    「日付付き autobuild タグ + SHA256」で固定して取得する。
    追従型の `latest` タグは内容が動くため使わない。

    バイナリはリポジトリに含めず、このスクリプトでビルド時に取得する（.gitignore 参照）。
#>
[CmdletBinding()]
param(
    # 既に配置済みでも再取得する
    [switch] $Force
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

# ---- 固定するバージョン（更新はこの3行を明示的に書き換える）------------------
$ReleaseTag   = 'autobuild-2026-09-03-13-17'
$AssetName    = 'ffmpeg-n8.1.2-50-g1a748fe2cd-win64-lgpl-shared-8.1.zip'
$AssetSha256  = '383F173D39CF610BA7D1D56BF22941F5E9470DD5EBFCF76A152E8A6F6235FE68'
# -----------------------------------------------------------------------------

# ffmpeg.exe の実行に必要なファイルのみを配置する（doc/ include/ lib/ ffplay.exe は捨てる）。
# 原仕様書 §3「不要なエンコーダを削ったビルドを使うこと」への対応として、
# 少なくとも配布物に不要なファイルは持ち込まない。
$RuntimeFiles = @(
    'ffmpeg.exe'
    'ffprobe.exe'
    'avcodec-62.dll'
    'avdevice-62.dll'
    'avfilter-11.dll'
    'avformat-62.dll'
    'avutil-60.dll'
    'swresample-6.dll'
    'swscale-9.dll'
)

$destRoot    = Join-Path $PSScriptRoot 'ffmpeg'
$stampPath   = Join-Path $destRoot 'VERSION.txt'
$expectedStamp = "$ReleaseTag/$AssetName"

if (-not $Force -and (Test-Path $stampPath) -and ((Get-Content $stampPath -Raw).Trim() -eq $expectedStamp)) {
    Write-Host "ffmpeg は既に配置済みです: $expectedStamp"
    exit 0
}

$workDir = Join-Path ([System.IO.Path]::GetTempPath()) ("tottepeta-ffmpeg-" + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $workDir | Out-Null

try {
    $zipPath = Join-Path $workDir $AssetName
    $url = "https://github.com/BtbN/FFmpeg-Builds/releases/download/$ReleaseTag/$AssetName"

    Write-Host "取得中: $url"
    Invoke-WebRequest -Uri $url -OutFile $zipPath

    $actual = (Get-FileHash -Path $zipPath -Algorithm SHA256).Hash
    if ($actual -ne $AssetSha256) {
        throw "SHA256 が一致しません。`n  expected: $AssetSha256`n  actual:   $actual"
    }
    Write-Host "SHA256 一致を確認"

    $extractDir = Join-Path $workDir 'extract'
    Expand-Archive -Path $zipPath -DestinationPath $extractDir
    $srcRoot = (Get-ChildItem -Path $extractDir -Directory | Select-Object -First 1).FullName

    $destBin = Join-Path $destRoot 'bin'
    $destLicense = Join-Path $destRoot 'LICENSE'
    foreach ($dir in @($destBin, $destLicense)) {
        if (Test-Path $dir) { Remove-Item $dir -Recurse -Force }
        New-Item -ItemType Directory -Path $dir | Out-Null
    }

    foreach ($file in $RuntimeFiles) {
        $src = Join-Path $srcRoot "bin/$file"
        if (-not (Test-Path $src)) {
            throw "アセット内に $file が見つかりません。固定バージョンの構成が変わった可能性があります。"
        }
        Copy-Item $src -Destination $destBin
    }

    # LGPL 表記の同梱（原仕様書 §3 の要件）
    Copy-Item (Join-Path $srcRoot 'LICENSE.txt') -Destination $destLicense
    $srcLicenseDir = Join-Path $srcRoot 'doc/licenses'
    if (Test-Path $srcLicenseDir) {
        Copy-Item "$srcLicenseDir/*" -Destination $destLicense -Recurse
    }

    Set-Content -Path $stampPath -Value $expectedStamp -NoNewline

    $bytes = (Get-ChildItem $destBin -File | Measure-Object -Property Length -Sum).Sum
    Write-Host ("配置完了: {0}  ({1:N1} MB)" -f $destBin, ($bytes / 1MB))
}
finally {
    Remove-Item $workDir -Recurse -Force -ErrorAction SilentlyContinue
}
