$ErrorActionPreference = "Stop"

$macRoot = Split-Path -Parent $MyInvocation.MyCommand.Path
$repoRoot = Split-Path -Parent $macRoot
$releasesDir = Join-Path $repoRoot "releases"
$zipPath = Join-Path $releasesDir "iNENU校园网自动登录-Mac绿色版.zip"
New-Item -ItemType Directory -Force -Path $releasesDir | Out-Null

# Ensure LF line endings on all macOS shell/js files before zipping
$lfFiles = @(
    "core\srun_crypto.js",
    "core\autologin.sh",
    "点击配置并开启自动登录.command",
    "立即登录一次.command",
    "卸载并清除密码.command"
)
$utf8NoBom = New-Object System.Text.UTF8Encoding($false)
foreach ($rel in $lfFiles) {
    $full = Join-Path $macRoot $rel
    $text = [System.IO.File]::ReadAllText($full, $utf8NoBom) -replace "`r`n", "`n"
    [System.IO.File]::WriteAllText($full, $text, $utf8NoBom)
}

# Build ZIP with proper Unix 0755 (+x) attributes for .command and .sh entries
Add-Type -AssemblyName System.IO.Compression
Add-Type -AssemblyName System.IO.Compression.FileSystem
if (Test-Path $zipPath) { Remove-Item -Force $zipPath }

$zip = [System.IO.Compression.ZipFile]::Open($zipPath, [System.IO.Compression.ZipArchiveMode]::Create)
try {
    $entries = @(
        @{ Rel = "点击配置并开启自动登录.command"; Exec = $true },
        @{ Rel = "立即登录一次.command";          Exec = $true },
        @{ Rel = "卸载并清除密码.command";        Exec = $true },
        @{ Rel = "core\autologin.sh";            Exec = $true },
        @{ Rel = "core\srun_crypto.js";          Exec = $false },
        @{ Rel = "使用说明.txt";                  Exec = $false }
    )

    foreach ($item in $entries) {
        $srcFile = Join-Path $macRoot $item.Rel
        $zipEntryName = $item.Rel -replace "\\", "/"
        $entry = $zip.CreateEntry($zipEntryName, [System.IO.Compression.CompressionLevel]::Optimal)
        # Set standard Unix mode in high 16 bits of ExternalAttributes (0100755 = 33261, 0100644 = 33188)
        if ($item.Exec) {
            $entry.ExternalAttributes = (33261 -shl 16)
        } else {
            $entry.ExternalAttributes = (33188 -shl 16)
        }
        $bytes = [System.IO.File]::ReadAllBytes($srcFile)
        $es = $entry.Open()
        $es.Write($bytes, 0, $bytes.Length)
        $es.Close()
    }
} finally {
    $zip.Dispose()
}

# Set ZIP Central Directory "version made by" OS byte to 3 (UNIX) so macOS Archive Utility preserves +x permissions
$zipBytes = [System.IO.File]::ReadAllBytes($zipPath)
for ($i = 0; $i -lt $zipBytes.Length - 6; $i++) {
    if ($zipBytes[$i] -eq 0x50 -and $zipBytes[$i+1] -eq 0x4B -and $zipBytes[$i+2] -eq 0x01 -and $zipBytes[$i+3] -eq 0x02) {
        $zipBytes[$i+5] = 0x03
    }
}
[System.IO.File]::WriteAllBytes($zipPath, $zipBytes)

Write-Host "macOS package built: $zipPath"
