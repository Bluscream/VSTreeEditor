# sign.ps1 - Signs a VSIX package using OpenVsixSignTool
param (
    [Parameter(Mandatory=$true)]
    [string]$VsixPath
)

$ErrorActionPreference = "Stop"

if (-not (Test-Path $VsixPath)) {
    throw "VSIX file not found at: $VsixPath"
}

$pfxPath = "$PSScriptRoot\VSTreeEditor.pfx"
$signToolPath = "C:\Users\Bluscream\.dotnet\tools\OpenVsixSignTool.exe"
$signToolDll = "C:\Users\Bluscream\.dotnet\tools\.store\openvsixsigntool\0.3.2\openvsixsigntool\0.3.2\tools\netcoreapp2.1\any\OpenVsixSignTool.dll"

if (-not (Test-Path $pfxPath)) {
    Write-Warning "Signing certificate not found at $pfxPath. Run tools/setup-signing.ps1 first."
    exit 0
}

Write-Host "Signing VSIX: $VsixPath" -ForegroundColor Cyan

# Try dotnet DLL first (more compatible than the shim)
if (Test-Path $signToolDll) {
    Write-Host "  Trying via dotnet DLL..."
    dotnet $signToolDll sign --certificate "$pfxPath" --password VSTreeEditorPW --timestamp http://timestamp.digicert.com -f "$VsixPath"
}
# Fallback to direct exe
elseif (Test-Path $signToolPath) {
    Write-Host "  Trying via EXE..."
    & $signToolPath sign --certificate "$pfxPath" --password VSTreeEditorPW --timestamp http://timestamp.digicert.com -f "$VsixPath"
}
else {
    Write-Host "  Trying via Path..."
    & "OpenVsixSignTool" sign --certificate "$pfxPath" --password VSTreeEditorPW --timestamp http://timestamp.digicert.com -f "$VsixPath"
}

if ($LASTEXITCODE -eq 0) {
    Write-Host "VSIX Signed successfully." -ForegroundColor Green
}
else {
    throw "Signing failed with exit code $LASTEXITCODE. You might need .NET Core 2.1 Runtime."
}
