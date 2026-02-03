# setup-signing.ps1 - Generates a self-signed certificate for extension signing

$ErrorActionPreference = "Stop"

$root = Get-Item "$PSScriptRoot\.."
$certPath = "$($root.FullName)\tools\VSTreeEditor.pfx"
$password = "VSTreeEditorPW" # Simple dev password

if (Test-Path $certPath) {
    Write-Host "Certificate already exists at $certPath" -ForegroundColor Yellow
    exit
}

Write-Host "Generating self-signed certificate..." -ForegroundColor Cyan

$cert = New-SelfSignedCertificate -Type CodeSigning -Subject "CN=VSTreeEditor-Dev" -KeyAlgorithm RSA -KeyLength 2048 -NotAfter (Get-Date).AddYears(5) -CertStoreLocation "Cert:\CurrentUser\My"

$securePassword = ConvertTo-SecureString -String $password -Force -AsPlainText

Export-PfxCertificate -Cert $cert -FilePath $certPath -Password $securePassword

Write-Host "Successfully generated certificate at: $certPath" -ForegroundColor Green
Write-Host "Password is: $password" -ForegroundColor Green

# Optional: To trust the certificate on your machine:
# Write-Host "Importing to Trusted Root..." -ForegroundColor Cyan
# Import-PfxCertificate -FilePath $certPath -CertStoreLocation "Cert:\LocalMachine\Root" -Password $securePassword
