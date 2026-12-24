<#
.SYNOPSIS
    Microsoft Store 提出用パッケージ（.msixupload）を生成する。
    Store 提出分は未署名でアップロードし、署名は Store 側が行う。
    実機検証用の自己署名 MSIX は build-msix.ps1 を使う。
.PARAMETER Configuration
    ビルド構成（既定: Release）。
.PARAMETER Platform
    対象プラットフォーム。既定は "x64|ARM64" バンドル。
    単一プラットフォーム（"x64" または "ARM64"）も指定可能。
.PARAMETER SkipTests
    Core 自己テストをスキップする。
#>
param(
    [string]$Configuration = "Release",
    [string]$Platform = "x64|ARM64",
    [switch]$SkipTests
)

$ErrorActionPreference = "Stop"

$RawPlatforms = $Platform -split '[|,;]' | ForEach-Object { $_.Trim() } | Where-Object { -not [string]::IsNullOrEmpty($_) }
if ($RawPlatforms.Count -eq 0) {
    throw "プラットフォームが指定されていません。例: x64|ARM64, x64, ARM64"
}

$TargetPlatforms = New-Object System.Collections.Generic.List[string]
$TargetRids = New-Object System.Collections.Generic.List[string]
foreach ($item in $RawPlatforms) {
    $normalized = switch ($item.ToLowerInvariant()) {
        "x64"   { "x64" }
        "arm64" { "ARM64" }
        default { throw "未対応のプラットフォームです: $item（x64、ARM64、または x64|ARM64 を指定してください）" }
    }
    if (-not $TargetPlatforms.Contains($normalized)) {
        $TargetPlatforms.Add($normalized)
        $TargetRids.Add("win-" + $normalized.ToLowerInvariant())
    }
}

$BundlePlatforms = $TargetPlatforms -join "|"
$PrimaryPlatform = $TargetPlatforms[0]

$RepoRoot = Resolve-Path (Join-Path $PSScriptRoot "..")
$DistDir = Join-Path $RepoRoot "dist-store"
New-Item -ItemType Directory -Force -Path $DistDir | Out-Null

Write-Host "=== 1. プレースホルダ画像の確認・生成 ==="
& (Join-Path $PSScriptRoot "ensure-assets.ps1")

if (-not $SkipTests) {
    Write-Host "=== 2. AstroFrame.Core 自己テスト ==="
    dotnet run --project (Join-Path $RepoRoot "tests\AstroFrame.Core.Tests\AstroFrame.Core.Tests.csproj") -c $Configuration
    if ($LASTEXITCODE -ne 0) { throw "コア自己テストが失敗しました" }
}

Write-Host "=== 3. Store 提出用パッケージのビルド ($Configuration / $BundlePlatforms / $($TargetRids -join ', ')) ==="
$AppProj = Join-Path $RepoRoot "src\AstroFrame.App\AstroFrame.App.csproj"

if ($TargetPlatforms.Count -eq 1) {
    $SingleRid = $TargetRids[0]
    dotnet restore $AppProj -r $SingleRid
    if ($LASTEXITCODE -ne 0) { throw "restore に失敗しました ($SingleRid)" }

    $BuildArgs = @(
        "build", $AppProj,
        "-c", $Configuration,
        "-p:Platform=$PrimaryPlatform",
        "-r", $SingleRid,
        "--no-restore",
        "-p:GenerateAppxPackageOnBuild=true",
        "-p:AppxPackageSigningEnabled=false",
        "-p:AppxSymbolPackageEnabled=false",
        "-p:DebugType=none",
        "-p:PublishTrimmed=true",
        "-p:TrimMode=partial",
        "-p:SatelliteResourceLanguages=ja",
        "-p:PackageCertificateKeyFile=",
        "-p:UapAppxPackageBuildMode=StoreUpload",
        "-p:AppxBundle=Always",
        "-p:AppxBundlePlatforms=$BundlePlatforms",
        "-p:AppxPackageDir=$DistDir\AppPackages\"
    )
}
else {
    # 複数 RID（既定 x64|ARM64）バンドル時の注意:
    # - dotnet restore を -r win-x64 / -r win-arm64 と個別に 2 回実行すると obj/project.assets.json が
    #   後者で上書きされるため、-r を付けずに 1 回だけ実行し、.csproj の <RuntimeIdentifiers>
    #   （win-x64;win-arm64）に基づき両 RID 分の依存関係をまとめて復元する。
    # - dotnet build でもグローバルな -r を指定しない（指定すると AppxBundlePlatforms の子ビルドの
    #   RID が強制上書きされ ARM64 側が壊れるため）。
    # 注: この単一プロジェクト MSIX 複数アーキテクチャバンドル経路は .NET 11 SDK 環境で未検証。
    #     NETSDK1031 等が出る場合は msbuild 直接実行またはプラットフォーム別ビルド構成の見直しが必要。
    dotnet restore $AppProj
    if ($LASTEXITCODE -ne 0) { throw "restore に失敗しました ($($TargetRids -join ', '))" }

    $BuildArgs = @(
        "build", $AppProj,
        "-c", $Configuration,
        "-p:Platform=$PrimaryPlatform",
        "--no-restore",
        "-p:GenerateAppxPackageOnBuild=true",
        "-p:AppxPackageSigningEnabled=false",
        "-p:AppxSymbolPackageEnabled=false",
        "-p:DebugType=none",
        "-p:PublishTrimmed=true",
        "-p:TrimMode=partial",
        "-p:SatelliteResourceLanguages=ja",
        "-p:PackageCertificateKeyFile=",
        "-p:UapAppxPackageBuildMode=StoreUpload",
        "-p:AppxBundle=Always",
        "-p:AppxBundlePlatforms=$BundlePlatforms",
        "-p:AppxPackageDir=$DistDir\AppPackages\"
    )
}

& dotnet @BuildArgs
if ($LASTEXITCODE -ne 0) { throw "Store 提出用パッケージのビルドに失敗しました" }

$UploadFile = Get-ChildItem -Path $DistDir -Recurse -Filter "*.msixupload" | Sort-Object LastWriteTime -Descending | Select-Object -First 1
if (-not $UploadFile) {
    throw ".msixupload ファイルが見つかりません"
}
$OutFile = Join-Path $DistDir $UploadFile.Name
if ($UploadFile.FullName -ne $OutFile) {
    Copy-Item $UploadFile.FullName $OutFile -Force
}
Write-Host "Store 提出用パッケージを出力しました: $OutFile"
Write-Host "対象プラットフォーム: $BundlePlatforms"
Write-Host "Partner Center の提出画面へこのファイルをアップロードする（署名は Store 側で行われる）。"
