param(
    [string]$Configuration = "Release",
    [string]$Version = "1.10.0",
    [switch]$SkipPublish,
    [switch]$SkipInstaller
)

$ErrorActionPreference = "Stop"
$root = $PSScriptRoot
if (-not $root) { $root = Split-Path -Parent $MyInvocation.MyCommand.Path }
Set-Location -LiteralPath $root

Write-Host "=== PCReady Build v$Version ($Configuration) ===" -ForegroundColor Cyan
Write-Host "Root: $root"

# --- Step 1: Restore & Build ---
Write-Host "`n[1/5] Restore..." -ForegroundColor Yellow
dotnet restore "src/AllInOne/AllInOne.csproj"
if ($LASTEXITCODE -ne 0) { throw "dotnet restore failed" }

Write-Host "`n[2/5] Build ($Configuration)..." -ForegroundColor Yellow
dotnet build "src/AllInOne/AllInOne.csproj" -c $Configuration --nologo
if ($LASTEXITCODE -ne 0) { throw "dotnet build failed" }

if ($SkipPublish) {
    Write-Host "`nSkipping publish (--SkipPublish)" -ForegroundColor DarkGray
    exit 0
}

# --- Step 2: Clean dist ---
Write-Host "`n[3/5] Publish (self-contained + framework-dependent)..." -ForegroundColor Yellow
if (Test-Path "$root\dist") {
    # Keep dist folder but clean publish subfolders; preserve existing zips until overwritten
    Remove-Item -LiteralPath "$root\dist\publish-selfcontained" -Recurse -Force -ErrorAction SilentlyContinue
    Remove-Item -LiteralPath "$root\dist\publish-framework" -Recurse -Force -ErrorAction SilentlyContinue
}
New-Item -ItemType Directory -Path "$root\dist\publish-selfcontained" -Force | Out-Null
New-Item -ItemType Directory -Path "$root\dist\publish-framework" -Force | Out-Null

# Self-contained single-file (no runtime prerequisite)
Write-Host "  -> Self-contained win-x64 (single file, includes .NET runtime) ..." -ForegroundColor Gray
dotnet publish "src/AllInOne/AllInOne.csproj" -c $Configuration -p:PublishProfile=Portable-SelfContained --nologo
if ($LASTEXITCODE -ne 0) { throw "dotnet publish self-contained failed" }

# Framework-dependent (requires .NET 8 Desktop Runtime)
Write-Host "  -> Framework-dependent win-x64 (requires .NET 8 Desktop Runtime) ..." -ForegroundColor Gray
dotnet publish "src/AllInOne/AllInOne.csproj" -c $Configuration -p:PublishProfile=Portable-FrameworkDependent --nologo
if ($LASTEXITCODE -ne 0) { throw "dotnet publish framework-dependent failed" }

# Verify outputs
$selfExe = Join-Path $root "dist\publish-selfcontained\PCReady.exe"
$fwDll  = Join-Path $root "dist\publish-framework\PCReady.dll"
if (-not (Test-Path $selfExe)) { throw "Missing $selfExe" }
if (-not (Test-Path $fwDll))  { throw "Missing $fwDll" }
Write-Host ("  Self-contained: {0:N2} MB" -f ((Get-Item $selfExe).Length / 1MB)) -ForegroundColor Green
Write-Host ("  Framework dll : {0:N2} MB" -f ((Get-Item $fwDll).Length / 1MB)) -ForegroundColor Green
$fwCount = (Get-ChildItem -LiteralPath "$root\dist\publish-framework" -File).Count
Write-Host "  Framework file count: $fwCount" -ForegroundColor Green

# --- Step 3: Create portable zips for sharing ---
Write-Host "`n[4/5] Creating portable zips for sharing..." -ForegroundColor Yellow
$zipSelf = Join-Path $root "dist\PCReady-v$Version-win-x64-portable-selfcontained.zip"
$zipFw   = Join-Path $root "dist\PCReady-v$Version-win-x64-framework-dependent.zip"

# Ensure clean zips
Remove-Item -LiteralPath $zipSelf -Force -ErrorAction SilentlyContinue
Remove-Item -LiteralPath $zipFw -Force -ErrorAction SilentlyContinue

# Self-contained zip: single exe + optional docs
# Use .NET Compress-Archive but ensure we include readme if exists
$tmpSelfDir = Join-Path $env:TEMP "pcready-self-zip-$Version"
if (Test-Path $tmpSelfDir) { Remove-Item -LiteralPath $tmpSelfDir -Recurse -Force }
New-Item -ItemType Directory -Path $tmpSelfDir -Force | Out-Null
Copy-Item -LiteralPath $selfExe -Destination $tmpSelfDir -Force
if (Test-Path "$root\README.md") { Copy-Item -LiteralPath "$root\README.md" -Destination (Join-Path $tmpSelfDir "README.md") -Force }
# Add version file
"PCReady v$Version - Portable Self-Contained (no .NET runtime required)`nBuilt: $(Get-Date -Format 'yyyy-MM-dd HH:mm:ss')`nRun PCReady.exe to launch." | Set-Content -LiteralPath (Join-Path $tmpSelfDir "VERSION.txt") -Encoding UTF8
Compress-Archive -Path (Join-Path $tmpSelfDir "*") -DestinationPath $zipSelf -Force
Remove-Item -LiteralPath $tmpSelfDir -Recurse -Force
Write-Host ("  Created {0} ({1:N2} MB)" -f (Split-Path $zipSelf -Leaf), ((Get-Item $zipSelf).Length / 1MB)) -ForegroundColor Green

# Framework-dependent zip: entire publish-framework folder
Compress-Archive -Path "$root\dist\publish-framework\*" -DestinationPath $zipFw -Force
Write-Host ("  Created {0} ({1:N2} MB)" -f (Split-Path $zipFw -Leaf), ((Get-Item $zipFw).Length / 1MB)) -ForegroundColor Green

# SHA256 checksums
Write-Host "`n  Generating SHA256 checksums..." -ForegroundColor Gray
$hashSelf = (Get-FileHash -LiteralPath $zipSelf -Algorithm SHA256).Hash.ToLowerInvariant()
$hashFw   = (Get-FileHash -LiteralPath $zipFw -Algorithm SHA256).Hash.ToLowerInvariant()
$hashExe  = (Get-FileHash -LiteralPath $selfExe -Algorithm SHA256).Hash.ToLowerInvariant()
$shaFile = Join-Path $root "dist\SHA256SUMS.txt"
@(
    "$hashSelf  PCReady-v$Version-win-x64-portable-selfcontained.zip"
    "$hashFw  PCReady-v$Version-win-x64-framework-dependent.zip"
    "$hashExe  publish-selfcontained/PCReady.exe"
) | Set-Content -LiteralPath $shaFile -Encoding UTF8
Get-Content -LiteralPath $shaFile | ForEach-Object { Write-Host "    $_" -ForegroundColor DarkGray }

# --- Step 4: Installer (Inno Setup if available) ---
Write-Host "`n[5/5] Installer..." -ForegroundColor Yellow
if ($SkipInstaller) {
    Write-Host "  Skipping installer (--SkipInstaller)" -ForegroundColor DarkGray
} else {
    $iscc = $null
    $candidates = @(
        "C:\Program Files (x86)\Inno Setup 6\ISCC.exe",
        "C:\Program Files\Inno Setup 6\ISCC.exe",
        "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe",
        "$env:ProgramFiles\Inno Setup 6\ISCC.exe",
        "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe"
    )
    foreach ($c in $candidates) { if (Test-Path $c) { $iscc = $c; break } }
    if (-not $iscc) {
        $cmd = Get-Command iscc -ErrorAction SilentlyContinue
        if ($cmd) { $iscc = $cmd.Source }
    }
    if ($iscc -and (Test-Path "installer\PCReady.iss")) {
        Write-Host "  Found Inno Setup: $iscc" -ForegroundColor Gray
        Write-Host "  Compiling installer/PCReady.iss ..." -ForegroundColor Gray
        & $iscc "installer\PCReady.iss"
        if ($LASTEXITCODE -ne 0) { Write-Warning "Inno Setup compilation failed (exit $LASTEXITCODE)" }
        else {
            $installer = Get-ChildItem -LiteralPath "$root\dist" -Filter "PCReady-Setup-*.exe" | Sort-Object LastWriteTime -Descending | Select-Object -First 1
            if ($installer) {
                Write-Host ("  Installer: {0} ({1:N2} MB)" -f $installer.Name, ($installer.Length / 1MB)) -ForegroundColor Green
                $hInst = (Get-FileHash -LiteralPath $installer.FullName -Algorithm SHA256).Hash.ToLowerInvariant()
                Add-Content -LiteralPath $shaFile -Value "$hInst  $($installer.Name)"
                Write-Host "    $hInst  $($installer.Name)" -ForegroundColor DarkGray
            }
        }
    } else {
        if (-not $iscc) {
            Write-Host "  Inno Setup (ISCC.exe) not found - skipping installer compilation." -ForegroundColor DarkYellow
            Write-Host "  Install from https://jrsoftware.org/isdl.php then re-run: .\build.ps1" -ForegroundColor DarkGray
            Write-Host "  Portable zips are ready for sharing in dist/." -ForegroundColor DarkGray
        } elseif (-not (Test-Path "installer\PCReady.iss")) {
            Write-Warning "installer/PCReady.iss not found"
        }
    }
}

Write-Host "`n=== Build complete ===" -ForegroundColor Cyan
Write-Host "Artifacts in dist/:" -ForegroundColor Gray
Get-ChildItem -LiteralPath "$root\dist" -File | ForEach-Object {
    $mb = "{0:N2} MB" -f ($_.Length / 1MB)
    Write-Host ("  {0,-55} {1,10}" -f $_.Name, $mb) -ForegroundColor White
}
Write-Host "`nShare: send dist\PCReady-v$Version-win-x64-portable-selfcontained.zip (no runtime needed)" -ForegroundColor Green
Write-Host "Install: run dist\PCReady-Setup-v$Version-win-x64.exe (if built) for Program Files install" -ForegroundColor Green
