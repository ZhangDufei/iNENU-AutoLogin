$ErrorActionPreference = "Stop"

$winRoot = Split-Path -Parent $MyInvocation.MyCommand.Path
$repoRoot = Split-Path -Parent $winRoot
$srcDir = Join-Path $winRoot "src"
$assetsDir = Join-Path $winRoot "assets"
$distDir = Join-Path $winRoot "dist"
$releasesDir = Join-Path $repoRoot "releases"
$icoPath = Join-Path $assetsDir "app.ico"
$outExe = Join-Path $distDir "iNENU校园网自动登录.exe"
$readmePath = Join-Path $distDir "使用说明.txt"
$zipPath = Join-Path $releasesDir "iNENU校园网自动登录-Windows绿色版.zip"

New-Item -ItemType Directory -Force -Path $assetsDir, $releasesDir | Out-Null
if (Test-Path $distDir) { Remove-Item -Recurse -Force $distDir }
New-Item -ItemType Directory -Force -Path $distDir | Out-Null

# 1. Generate multi-size PNG-in-ICO icon (16, 32, 48 px)
Add-Type -AssemblyName System.Drawing
$sizes = @(16, 32, 48)
$pngBlobs = New-Object System.Collections.Generic.List[byte[]]

foreach ($sz in $sizes) {
    $bmp = New-Object System.Drawing.Bitmap($sz, $sz)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $g.Clear([System.Drawing.Color]::Transparent)

    $pad = [float]($sz * 0.06)
    $d = [float]($sz - 2 * $pad)
    $bgBrush = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(24, 118, 210))
    $g.FillEllipse($bgBrush, $pad, $pad, $d, $d)

    $penW = [float]([Math]::Max(1.6, $sz * 0.085))
    $pen = New-Object System.Drawing.Pen([System.Drawing.Color]::White, $penW)
    $pen.StartCap = [System.Drawing.Drawing2D.LineCap]::Round
    $pen.EndCap = [System.Drawing.Drawing2D.LineCap]::Round

    $g.DrawArc($pen, [float]($sz * 0.19), [float]($sz * 0.25), [float]($sz * 0.62), [float]($sz * 0.62), 225, 90)
    $g.DrawArc($pen, [float]($sz * 0.31), [float]($sz * 0.38), [float]($sz * 0.38), [float]($sz * 0.38), 225, 90)

    $dotD = [float]([Math]::Max(2.5, $sz * 0.14))
    $dotBrush = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::White)
    $g.FillEllipse($dotBrush, [float](($sz - $dotD) / 2.0), [float]($sz * 0.63), $dotD, $dotD)

    $ms = New-Object System.IO.MemoryStream
    $bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
    $pngBlobs.Add($ms.ToArray())

    $ms.Dispose(); $dotBrush.Dispose(); $pen.Dispose(); $bgBrush.Dispose(); $g.Dispose(); $bmp.Dispose()
}

$icoStream = [System.IO.File]::Create($icoPath)
$bw = New-Object System.IO.BinaryWriter($icoStream)
$bw.Write([uint16]0)
$bw.Write([uint16]1)
$bw.Write([uint16]$sizes.Count)

$offset = 6 + 16 * $sizes.Count
for ($i = 0; $i -lt $sizes.Count; $i++) {
    $sz = $sizes[$i]
    $blob = $pngBlobs[$i]
    $bw.Write([byte]$sz)
    $bw.Write([byte]$sz)
    $bw.Write([byte]0)
    $bw.Write([byte]0)
    $bw.Write([uint16]1)
    $bw.Write([uint16]32)
    $bw.Write([uint32]$blob.Length)
    $bw.Write([uint32]$offset)
    $offset += $blob.Length
}
for ($i = 0; $i -lt $sizes.Count; $i++) { $bw.Write($pngBlobs[$i]) }
$bw.Close()
$icoStream.Close()

# 2. Compile portable exe
$csc = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if (-not (Test-Path $csc)) { $csc = "C:\Windows\Microsoft.NET\Framework\v4.0.30319\csc.exe" }
if (-not (Test-Path $csc)) { throw "未找到 .NET Framework csc.exe" }

$sources = @(
    "AssemblyInfo.cs", "PortablePaths.cs", "ConfigStore.cs", "SrunCrypto.cs",
    "SrunClient.cs", "WlanHelper.cs", "SettingsForm.cs", "TrayApp.cs", "Program.cs"
) | ForEach-Object { Join-Path $srcDir $_ }

$argsList = @(
    "/nologo", "/target:winexe", "/optimize+", "/utf8output",
    "/win32icon:$icoPath", "/out:$outExe",
    "/reference:System.dll", "/reference:System.Core.dll", "/reference:System.Drawing.dll",
    "/reference:System.Security.dll", "/reference:System.Web.Extensions.dll", "/reference:System.Windows.Forms.dll"
) + $sources

& $csc @argsList
if ($LASTEXITCODE -ne 0) { throw "Compilation failed ($LASTEXITCODE)" }

Copy-Item (Join-Path $winRoot "使用说明.txt") $readmePath -Force

if (Test-Path $zipPath) { Remove-Item -Force $zipPath }
Compress-Archive -Path "$distDir\*" -DestinationPath $zipPath -CompressionLevel Optimal
Write-Host "Windows package built: $zipPath"
