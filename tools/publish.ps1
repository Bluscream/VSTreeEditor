# publish.ps1 - Bumps version, builds, and prepares the VSIX for distribution

$ErrorActionPreference = "Stop"

$root = Get-Item "$PSScriptRoot\.."
$manifestPath = "$($root.FullName)\VSTreeEditor\source.extension.vsixmanifest"
$outDir = "$($root.FullName)\publish"
$vsixSource = "$($root.FullName)\VSTreeEditor\bin\Debug\VSTreeEditor.vsix"

# 1. Bump Version in manifest
Write-Host "Bumping version in manifest..." -ForegroundColor Cyan
[xml]$manifest = Get-Content $manifestPath
$ns = New-Object System.Xml.XmlNamespaceManager($manifest.NameTable)
$ns.AddNamespace("v", "http://schemas.microsoft.com/developer/vsx-schema/2011")

$identity = $manifest.SelectSingleNode("//v:Identity", $ns)
if ($null -ne $identity) {
    $currentVersion = [version]$identity.Version
    $newVersion = New-Object version $currentVersion.Major, $currentVersion.Minor, ($currentVersion.Build + 1)
    $identity.Version = $newVersion.ToString()
    $manifest.Save($manifestPath)
    Write-Host "Version bumped from $currentVersion to $newVersion" -ForegroundColor Green
}
else {
    Write-Warning "Could not find Identity tag in manifest."
}

# 2. Run Build
Write-Host "Starting Build..." -ForegroundColor Cyan
& "$PSScriptRoot\build.ps1"

# 3. Prepare Publish Folder
if (-not (Test-Path $outDir)) {
    New-Item -Path $outDir -ItemType Directory | Out-Null
}

if (Test-Path $vsixSource) {
    $destFile = "$outDir\VSTreeEditor.vsix"
    Copy-Item -Path $vsixSource -Destination $destFile -Force
    Write-Host "Successfully published to: $destFile" -ForegroundColor Green

    # 4. Sign the VSIX
    & "$PSScriptRoot\sign.ps1" -VsixPath "$destFile"
}
else {
    Write-Error "VSIX file not found at $vsixSource"
}
