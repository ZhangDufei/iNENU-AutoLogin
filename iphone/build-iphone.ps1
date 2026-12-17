$ErrorActionPreference = "Stop"

$iosRoot = Split-Path -Parent $MyInvocation.MyCommand.Path
$repoRoot = Split-Path -Parent $iosRoot
$releasesDir = Join-Path $repoRoot "releases"
$zipPath = Join-Path $releasesDir "iNENU校园网自动登录-iPhone脚本包.zip"
New-Item -ItemType Directory -Force -Path $releasesDir | Out-Null

# Ensure UTF-8 with BOM on 使用说明.txt for Notepad/iOS Files preview friendliness
$readmePath = Join-Path $iosRoot "使用说明.txt"
$readmeText = [System.IO.File]::ReadAllText($readmePath, [System.Text.Encoding]::UTF8)
[System.IO.File]::WriteAllText($readmePath, $readmeText, (New-Object System.Text.UTF8Encoding($true)))

if (Test-Path $zipPath) { Remove-Item -Force $zipPath }
Compress-Archive -Path (Join-Path $iosRoot "iNENU-AutoLogin.js"), $readmePath -DestinationPath $zipPath -CompressionLevel Optimal
Write-Host "iPhone package built: $zipPath"
