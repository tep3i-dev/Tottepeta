<#
.SYNOPSIS
  配布物（ポータブル zip と、任意でインストーラー）を作る。ffmpeg の同梱は3通り。

    -Variant none  ffmpeg を同梱しない。ユーザーが入れた ffmpeg（PATH 等）を使う
    -Variant lgpl  LGPL 版の ffmpeg を同梱（GPU / Windows 標準のエンコーダで書き出す）
    -Variant gpl   GPL 版の ffmpeg を同梱（libx264 で書き出す。最も高画質）

  アプリは同梱・PATH のどれでも、機能を確かめてから書き出し方を決める（docs/implementation-plan.md §5.2-12）。

.PARAMETER FfmpegZip
  ffmpeg-deps ワークフローで作った ffmpeg-<variant>-win64.zip（lgpl / gpl のとき必須）。

.PARAMETER PublishDir
  dotnet publish 済みのフォルダ。省略時はここで publish する（3通りを作るときは1度だけ publish して渡す）。

.PARAMETER Installer
  Inno Setup（iscc.exe）でインストーラーも作る。管理者権限なしでユーザーのフォルダに入れる。

.PARAMETER ReadyToRun
  アプリ側アセンブリも ReadyToRun にする。単一 exe では Windows SDK の投影 DLL まで R2R 化されて
  exe が 181MB → 243MB に膨らみ、初回起動が 1.9 秒 → 5.1 秒に悪化したため既定では使わない。

.EXAMPLE
  pwsh build/package.ps1 -Version 0.1.0 -Variant gpl -FfmpegZip dist/ffmpeg-gpl-win64.zip -Installer
#>
param(
    [string]$Version = '0.1.0',
    [ValidateSet('none', 'lgpl', 'gpl')] [string]$Variant = 'none',
    [string]$FfmpegZip,
    [string]$PublishDir,
    [switch]$Installer,
    [switch]$ReadyToRun
)
$ErrorActionPreference = 'Stop'
$repo = Split-Path $PSScriptRoot -Parent
$out = Join-Path $repo 'artifacts'
$suffix = if ($Variant -eq 'none') { '' } else { "-$Variant" }
$stage = Join-Path $out "stage$suffix\Tottepeta"
New-Item -ItemType Directory -Force $out | Out-Null

if ($Variant -ne 'none' -and -not ($FfmpegZip -and (Test-Path $FfmpegZip))) { throw "-FfmpegZip が必要です（$Variant）" }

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
if ($Variant -ne 'none') {
    $ff = New-Item -ItemType Directory -Force (Join-Path $stage 'ffmpeg')
    Expand-Archive $FfmpegZip -DestinationPath $ff -Force
    if (-not (Test-Path (Join-Path $ff 'ffmpeg.exe'))) { throw "ffmpeg.exe が zip にありません: $FfmpegZip" }
    $encoders = & (Join-Path $ff 'ffmpeg.exe') -hide_banner -encoders | Out-String
    if (($Variant -eq 'gpl') -ne ($encoders -match '\slibx264\s')) { throw "同梱する ffmpeg が $Variant 版ではありません" }
}

$zip = Join-Path $out "Tottepeta-$Version-portable$suffix.zip"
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
    $name = "Tottepeta-$Version-setup$suffix"
    & $iscc /Q "/DAppVersion=$Version" "/DStageDir=$stage" "/DOutputDir=$out" "/DOutputName=$name" (Join-Path $PSScriptRoot 'installer\Tottepeta.iss')
    if ($LASTEXITCODE -ne 0) { throw 'iscc failed' }
    "installer: $(Join-Path $out "$name.exe")"
}
