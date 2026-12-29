param(
    [string]$Configuration = 'Release',
    [string]$Runtime = 'win-x64',
    [string]$Version = '',
    [string]$IdentityName = '',
    [string]$Publisher = '',
    [string]$PublisherDisplayName = '',
    [string]$OutputDirectory = (Join-Path $PSScriptRoot '..\artifacts\store'),
    [string]$MakeAppxPath = '',
    [switch]$SkipPublish
)

$ErrorActionPreference = 'Stop'
$repoRoot = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$manifestSource = Join-Path $repoRoot 'store\AppxManifest.xml'
$assetsSource = Join-Path $repoRoot 'store\Assets'
$outputPath = [System.IO.Path]::GetFullPath($OutputDirectory)
$payloadPath = Join-Path $outputPath 'payload'
$uploadStagingPath = Join-Path $outputPath 'upload'

if (-not (Test-Path $manifestSource)) {
    throw "AppxManifest.xml が見つかりません: $manifestSource"
}
if (-not (Test-Path $assetsSource)) {
    throw "Store アセットが見つかりません: $assetsSource。先に scripts/generate-store-assets.ps1 を実行してください。"
}

if (Test-Path $payloadPath) {
    Remove-Item -Recurse -Force $payloadPath
}
if (Test-Path $uploadStagingPath) {
    Remove-Item -Recurse -Force $uploadStagingPath
}
New-Item -ItemType Directory -Path $payloadPath -Force | Out-Null
New-Item -ItemType Directory -Path $uploadStagingPath -Force | Out-Null

if (-not $SkipPublish) {
    $appProject = Join-Path $repoRoot 'src\Nightshift.App\Nightshift.App.csproj'
    Write-Host "Publishing tray app to $payloadPath ..."
    dotnet publish $appProject -c $Configuration -r $Runtime --self-contained true `
        -p:PublishSingleFile=false -p:DebugType=none -p:DebugSymbols=false `
        -o $payloadPath
    if ($LASTEXITCODE -ne 0) {
        throw "dotnet publish が失敗しました (exit code $LASTEXITCODE)"
    }
}

$exePath = Join-Path $payloadPath 'Nightshift.exe'
if (-not (Test-Path $exePath)) {
    throw "Nightshift.exe が payload にありません: $exePath"
}

Copy-Item -Path $assetsSource -Destination (Join-Path $payloadPath 'Assets') -Recurse -Force

[xml]$manifest = Get-Content -Path $manifestSource -Raw -Encoding UTF8
$ns = New-Object System.Xml.XmlNamespaceManager($manifest.NameTable)
$ns.AddNamespace('f', 'http://schemas.microsoft.com/appx/manifest/foundation/windows10')
$identity = $manifest.SelectSingleNode('/f:Package/f:Identity', $ns)
if ($null -eq $identity) {
    throw 'AppxManifest.xml に Identity 要素がありません。'
}
if ($IdentityName) { $identity.SetAttribute('Name', $IdentityName) }
if ($Publisher) { $identity.SetAttribute('Publisher', $Publisher) }
if ($Version) { $identity.SetAttribute('Version', $Version) }

$properties = $manifest.SelectSingleNode('/f:Package/f:Properties', $ns)
if ($null -eq $properties) {
    throw 'AppxManifest.xml に Properties 要素がありません。'
}
if ($PublisherDisplayName) {
    $publisherDisplayNameNode = $properties.SelectSingleNode('f:PublisherDisplayName', $ns)
    if ($null -eq $publisherDisplayNameNode) {
        throw 'AppxManifest.xml に PublisherDisplayName 要素がありません。'
    }
    $publisherDisplayNameNode.InnerText = $PublisherDisplayName
}

$manifestPath = Join-Path $payloadPath 'AppxManifest.xml'
$manifest.Save($manifestPath)

$packageVersion = $identity.GetAttribute('Version')
if ($packageVersion -notmatch '^\d+\.\d+\.\d+\.\d+$') {
    throw "パッケージバージョンが 4 桁形式ではありません: $packageVersion"
}

if (-not $MakeAppxPath) {
    $sdkRoot = 'C:\Program Files (x86)\Windows Kits\10\bin'
    if (Test-Path $sdkRoot) {
        $candidate = Get-ChildItem -Path $sdkRoot -Directory -ErrorAction SilentlyContinue |
            Sort-Object Name -Descending |
            ForEach-Object { Join-Path $_.FullName 'x64\makeappx.exe' } |
            Where-Object { Test-Path $_ } |
            Select-Object -First 1
        if ($candidate) { $MakeAppxPath = $candidate }
    }
}
if (-not $MakeAppxPath -or -not (Test-Path $MakeAppxPath)) {
    throw 'makeappx.exe が見つかりません。Windows 10 SDK をインストールするか -MakeAppxPath を指定してください。'
}

$msixName = "nightshift-$packageVersion-$Runtime.msix"
$msixPath = Join-Path $outputPath $msixName
Write-Host "Packing $msixPath ..."
& $MakeAppxPath pack /d $payloadPath /p $msixPath /o
if ($LASTEXITCODE -ne 0) {
    throw "makeappx pack が失敗しました (exit code $LASTEXITCODE)"
}

Copy-Item -Path $msixPath -Destination (Join-Path $uploadStagingPath $msixName) -Force
$uploadName = "nightshift-$packageVersion-$Runtime.msixupload"
$uploadPath = Join-Path $outputPath $uploadName
$zipPath = Join-Path $outputPath "nightshift-$packageVersion-$Runtime.zip"
if (Test-Path $zipPath) { Remove-Item -Force $zipPath }
Compress-Archive -Path (Join-Path $uploadStagingPath '*') -DestinationPath $zipPath -Force
Move-Item -Path $zipPath -Destination $uploadPath -Force

Write-Host ''
Write-Host 'Store package created:'
Write-Host "  MSIX:       $msixPath"
Write-Host "  MSIXUPLOAD: $uploadPath"
Write-Host "  Identity:   $($identity.GetAttribute('Name'))"
Write-Host "  Publisher:  $($identity.GetAttribute('Publisher'))"
Write-Host "  Version:    $packageVersion"
