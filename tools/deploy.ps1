# deploy.ps1 - Bumps version, builds and installs the extension to Visual Studio

$ErrorActionPreference = "Stop"

$root = Get-Item "$PSScriptRoot\.."
$manifestPath = "$($root.FullName)\VSTreeEditor\source.extension.vsixmanifest"
$vsixPath = "$($root.FullName)\VSTreeEditor\bin\Debug\VSTreeEditor.vsix"
$installerPath = "P:\Program Files\Microsoft Visual Studio\18\Insiders\Common7\IDE\VSIXInstaller.exe"

# 1. Bump Version in manifest (helps VSIX installer recognize it as an update)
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
    Write-Host "Version bumped to $newVersion" -ForegroundColor Green
}

# 2. Build the latest version
Write-Host "Rebuilding extension..." -ForegroundColor Cyan
& "$PSScriptRoot\build.ps1"

if (-not (Test-Path $vsixPath)) {
    throw "VSIX file not found at $vsixPath. Build may have failed."
}

# 3. Sign the VSIX
& "$PSScriptRoot\sign.ps1" -VsixPath "$vsixPath"

# 4. Find Installer if hardcoded path fails
if (-not (Test-Path $installerPath)) {
    $vsInstance = & "${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer\vswhere.exe" -latest -property installationPath
    $installerPath = Join-Path $vsInstance "Common7\IDE\VSIXInstaller.exe"
}

# 5. Deploy
Write-Host "Launching VSIX Installer: $vsixPath" -ForegroundColor Green
Write-Host "Note: You must close Visual Studio for the installation to succeed." -ForegroundColor Yellow

Start-Process -FilePath $installerPath -ArgumentList "`"$vsixPath`""
