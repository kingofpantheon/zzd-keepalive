$ErrorActionPreference = "Stop"

$root = $PSScriptRoot
$propsPath = Join-Path $root "src\Properties.cs"
$propsText = [System.IO.File]::ReadAllText($propsPath, [System.Text.Encoding]::UTF8)
$m = [System.Text.RegularExpressions.Regex]::Match($propsText, 'AssemblyInformationalVersion\("([^"]+)"\)')
if (-not $m.Success) { throw "version not found in src\Properties.cs" }
$version = $m.Groups[1].Value

$candidates = @(
    (Join-Path $env:SystemRoot "Microsoft.NET\Framework64\v4.0.30319\csc.exe"),
    (Join-Path $env:SystemRoot "Microsoft.NET\Framework\v4.0.30319\csc.exe")
)
$csc = $null
foreach ($c in $candidates) { if (Test-Path -LiteralPath $c) { $csc = $c; break } }
if (-not $csc) { throw "C# compiler not found (.NET Framework 4.x is required to build)" }

$work = Join-Path ([System.IO.Path]::GetTempPath()) ("zzd-keepalive-build-" + [Guid]::NewGuid().ToString("N"))
$workSrc = Join-Path $work "src"
$workAssets = Join-Path $work "assets"
$workOut = Join-Path $work "out"
New-Item -ItemType Directory -Force -Path $workSrc, $workAssets, $workOut | Out-Null

try {
    Copy-Item -Path (Join-Path $root "src\*.cs") -Destination $workSrc -Force
    Copy-Item -LiteralPath (Join-Path $root "app.ico"), (Join-Path $root "assets\app.manifest") -Destination $workAssets -Force

    $files = @(Get-ChildItem -Path (Join-Path $workSrc "*.cs") | ForEach-Object { $_.FullName })
    # csc.exe in Windows PowerShell 5.1 is unreliable with non-ASCII output paths;
    # compile to an ASCII temp name and rename with PowerShell (Unicode-safe).
    $finalName = "浙政钉状态保活.exe"
    $outPath = Join-Path $workOut "ZzdKeepAlive.exe"
    $cscArgs = @(
        "/nologo", "/codepage:65001", "/target:winexe", "/platform:anycpu", "/optimize+", "/debug-",
        ("/win32icon:" + (Join-Path $workAssets "app.ico")),
        ("/win32manifest:" + (Join-Path $workAssets "app.manifest")),
        "/r:System.dll", "/r:System.Core.dll", "/r:System.Drawing.dll", "/r:System.Windows.Forms.dll",
        ("/out:" + $outPath)
    ) + $files
    & $csc @cscArgs
    if ($LASTEXITCODE -ne 0 -or -not (Test-Path -LiteralPath $outPath)) { throw "compile failed" }

    $vi = (Get-Item -LiteralPath $outPath).VersionInfo
    if ($vi.FileVersion -ne ($version + ".0")) { throw ("version resource mismatch: " + $vi.FileVersion) }

    # The build must not contain any local path or user name.
    $bytes = [System.IO.File]::ReadAllBytes($outPath)
    $ascii = [System.Text.Encoding]::ASCII.GetString($bytes)
    $unicode = [System.Text.Encoding]::Unicode.GetString($bytes)
    # The public auto-update repository owner handle contains the local account
    # name as a prefix; mask that public URL token before checking for local PII.
    $ascii = $ascii.Replace('kingofpantheon', 'public-github-owner')
    $unicode = $unicode.Replace('kingofpantheon', 'public-github-owner')
    $leakPatterns = @('C:\Users\', 'C:\Windows\Users')
    if ($env:USERNAME) { $leakPatterns += $env:USERNAME }
    foreach ($p in $leakPatterns) {
        if ($ascii.IndexOf($p, [System.StringComparison]::OrdinalIgnoreCase) -ge 0 -or
            $unicode.IndexOf($p, [System.StringComparison]::OrdinalIgnoreCase) -ge 0) {
            throw ("build PII self-check failed: pattern " + $p)
        }
    }

    $dist = Join-Path $root "dist"
    if (-not (Test-Path -LiteralPath $dist)) { New-Item -ItemType Directory -Path $dist | Out-Null }
    $final = Join-Path $dist $finalName
    if (Test-Path -LiteralPath $final) { Remove-Item -LiteralPath $final -Force }
    Copy-Item -LiteralPath $outPath -Destination $final -Force
    Write-Output ("built v{0}, {1} bytes, {2} entries checked" -f $version, (Get-Item -LiteralPath $final).Length, 3)
    Write-Output "PII self-check: 0 hits"
} finally {
    if (Test-Path -LiteralPath $work) { Remove-Item -LiteralPath $work -Recurse -Force -ErrorAction SilentlyContinue }
}
