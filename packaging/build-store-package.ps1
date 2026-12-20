<#
.SYNOPSIS
    Microsoft Store 提出用パッケージ（.msixupload）を生成する。
    Store 提出分は未署名でアップロードし、署名は Store 側が行う。
    実機検証用の自己署名 MSIX は build-msix.ps1 を使う。
#>
param(
    [string]$Configuration = "Release",
    [string]$Platform = "x64"
)

$ErrorActionPreference = "Stop"
$RepoRoot = Resolve-Path (Join-Path $PSScriptRoot "..")
$DistDir = Join-Path $RepoRoot "dist-store"
New-Item -ItemType Directory -Force -Path $DistDir | Out-Null

Write-Host "=== 1. プレースホルダ画像の確認・生成 ==="
& (Join-Path $PSScriptRoot "ensure-assets.ps1")

Write-Host "=== 2. AstroFrame.Core 自己テスト ==="
dotnet run --project (Join-Path $RepoRoot "tests\AstroFrame.Core.Tests\AstroFrame.Core.Tests.csproj") -c $Configuration
if ($LASTEXITCODE -ne 0) { throw "コア自己テストが失敗しました" }

Write-Host "=== 3. Store 提出用パッケージのビルド ($Configuration / $Platform) ==="
$AppProj = Join-Path $RepoRoot "src\AstroFrame.App\AstroFrame.App.csproj"
dotnet restore $AppProj -r win-x64
if ($LASTEXITCODE -ne 0) { throw "restore に失敗しました" }

dotnet build $AppProj `
    -c $Configuration `
    -p:Platform=$Platform `
    -r win-x64 `
    --no-restore `
    -p:GenerateAppxPackageOnBuild=true `
    -p:AppxPackageSigningEnabled=false `
    -p:PackageCertificateKeyFile= `
    -p:UapAppxPackageBuildMode=StoreUpload `
    -p:AppxBundle=Always `
    -p:AppxBundlePlatforms=$Platform `
    -p:AppxPackageDir="$DistDir\AppPackages\"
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
Write-Host "Partner Center の提出画面へこのファイルをアップロードする（署名は Store 側で行われる）。"
