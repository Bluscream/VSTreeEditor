# build.ps1 - Builds the VSIX extension

$ErrorActionPreference = "Stop"

$root = Get-Item "$PSScriptRoot\.."
$projectFile = "$($root.FullName)\VSTreeEditor\VSTreeEditor.csproj"
$msbuildPath = "P:\Program Files\Microsoft Visual Studio\18\Insiders\MSBuild\Current\Bin\MSBuild.exe"

if (-not (Test-Path $msbuildPath)) {
    Write-Host "Hardcoded MSBuild not found, searching..." -ForegroundColor Yellow
    $msbuildPath = & "${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer\vswhere.exe" -latest -requires Microsoft.Component.MSBuild -find MSBuild\**\Bin\MSBuild.exe | Select-Object -First 1
}

if (-not $msbuildPath) {
    throw "MSBuild.exe could not be located."
}

Write-Host "Building project: $projectFile" -ForegroundColor Cyan
Write-Host "Using MSBuild: $msbuildPath"

& $msbuildPath "$projectFile" /t:Rebuild /p:Configuration=Debug /p:DeployExtension=false

if ($LASTEXITCODE -eq 0) {
    Write-Host "Build Successful!" -ForegroundColor Green
}
else {
    Write-Error "Build Failed with exit code $LASTEXITCODE"
}
