<#
.SYNOPSIS
    PCReady catalog availability audit - checks all entries in app_catalog.json
    can be downloaded/installed.

.DESCRIPTION
    - 334 winget entries:  winget show --id <id> --exact (non-destructive, sequential
      - winget enforces a single-instance mutex, so parallel calls only stall)
    - 2 direct-URL entries: HTTP HEAD/Range probe of their downloadUrl
    Produces console summary + dist\catalog-check-<timestamp>-{available,not-available,all}.csv

.PARAMETER CatalogPath
    Path to app_catalog.json (default: src\AllInOne\app_catalog.json)

.PARAMETER OutDir
    Where to write CSVs (default: dist)

.PARAMETER TimeoutSec
    Seconds each winget call is allowed to run (default 90)

.PARAMETER SkipSourceUpdate
    Skip the initial 'winget source update' (default: run it once)

.EXAMPLE
    .\check-catalog.ps1
#>
param(
    [string]$CatalogPath = "src\AllInOne\app_catalog.json",
    [string]$OutDir = "dist",
    [int]$TimeoutSec = 90,
    [switch]$SkipSourceUpdate
)

$ErrorActionPreference = "Stop"
[Console]::OutputEncoding = [System.Text.Encoding]::UTF8

$root = $PSScriptRoot
if (-not $root) { $root = Split-Path -Parent $MyInvocation.MyCommand.Path }
$catalog = Join-Path $root $CatalogPath
$outDir = Join-Path $root $OutDir
if (-not (Test-Path -LiteralPath $catalog)) { throw "Catalog not found: $catalog" }
if (-not (Test-Path -LiteralPath $outDir)) { New-Item -ItemType Directory -Path $outDir -Force | Out-Null }

# ---- Preflight ----
Write-Host "=== PCReady catalog availability audit ===" -ForegroundColor Cyan
Write-Host "Catalog: $catalog"
$wg = Get-Command winget -ErrorAction SilentlyContinue
if (-not $wg) { throw "winget not found. Install the App Installer package and retry." }
Write-Host "winget: $(& winget --version 2>$null)"

if (-not $SkipSourceUpdate) {
    Write-Host "`n[0/2] Refreshing winget sources (one-time)..." -ForegroundColor Yellow
    & winget source update 2>&1 | Out-Null
    Write-Host "  done."
}

# ---- Parse catalog ----
$json = Get-Content -LiteralPath $catalog -Raw | ConvertFrom-Json
$apps = @()
foreach ($prop in $json.Categories.PSObject.Properties) {
    $cat = $prop.Name
    foreach ($entry in $prop.Value) {
        $apps += [pscustomobject]@{
            Id        = [string]$entry.id
            Name      = [string]$entry.name
            Category  = $cat
            Installer = if ($entry.installer) { [string]$entry.installer } else { "WinGet" }
            Url       = if ($entry.downloadUrl) { [string]$entry.downloadUrl } else { "" }
        }
    }
}
$total = $apps.Count
Write-Host "Apps to check: $total"

# ---- winget show (single call) ----
function Invoke-WinGetShow([string]$pkgId, [int]$timeoutSec) {
    $tmpDir = Join-Path $env:TEMP "pcready-catalog-check"
    if (-not (Test-Path $tmpDir)) { New-Item -ItemType Directory -Path $tmpDir -Force | Out-Null }
    $outFile = Join-Path $tmpDir ("out-" + $pkgId.GetHashCode() + ".txt")
    $errFile = Join-Path $tmpDir ("err-" + $pkgId.GetHashCode() + ".txt")
    Remove-Item -LiteralPath $outFile, $errFile -Force -ErrorAction SilentlyContinue
    $wgArgs = @("show", "--id", "`"$pkgId`"", "--exact", "--accept-source-agreements", "--disable-interactivity")
    $p = $null
    try {
        $p = Start-Process -FilePath "winget" -ArgumentList $wgArgs -NoNewWindow -RedirectStandardOutput $outFile -RedirectStandardError $errFile -PassThru
    } catch {
        return @{ Code = -1; Out = ""; Err = $_.Exception.Message; TimedOut = $false }
    }
    if ($null -eq $p) { return @{ Code = -1; Out = ""; Err = "failed to start winget"; TimedOut = $false } }
    if (-not $p.WaitForExit(($timeoutSec * 1000))) {
        try { $p.Kill() } catch {}
        Start-Sleep -Milliseconds 300
        return @{ Code = -3; Out = (Get-Content $outFile -Raw -ErrorAction SilentlyContinue); Err = "TIMEOUT after $timeoutSec s"; TimedOut = $true }
    }
    $out = if (Test-Path $outFile) { Get-Content $outFile -Raw } else { "" }
    $err = if (Test-Path $errFile) { Get-Content $errFile -Raw } else { "" }
    Remove-Item -LiteralPath $outFile, $errFile -Force -ErrorAction SilentlyContinue
    # PS 5.1 Start-Process leaves ExitCode empty under stream redirection; exit status is
    # inferred from waited above (True = exited normally).
    return @{ Code = 0; Out = $out; Err = $err; TimedOut = $false }
}

# ---- Interpret winget show output (content-based, exit code is unreliable under redirect) ----
function Test-WinGetResult([hashtable]$res) {
    # returns @{ Ok=$bool; Version=$string; State="Available|NotAvailable|CheckFailed"; Note=$string }
    if ($res.TimedOut) { return @{ Ok = $false; Version = ""; State = "CheckFailed"; Note = "winget show timed out" } }
    $text = "$($res.Out)`n$($res.Err)"
    if ($text -match 'No package found matching input criteria') { return @{ Ok = $false; Version = ""; State = "NotAvailable"; Note = "no such package in winget/msstore sources" } }
    if ($text -match 'Multiple packages found matching')    { return @{ Ok = $true;  Version = ""; State = "Available"; Note = "ambiguous id, but package exists" } }
    if ($text -match 'Found\s+.*\]') {
        $ver = ""
        foreach ($line in ($text -split "`r?`n")) {
            if ($line -match '^\s*Version:\s*(.+)$' -and -not $ver) { $ver = $matches[1].Trim() }
        }
        return @{ Ok = $true; Version = $ver; State = "Available"; Note = "" }
    }
    if ($text -match '^\s*Name:\s' -or ($text.Length -gt 60 -and $text -notmatch 'Arguments are available|usage:')) {
        return @{ Ok = $true; Version = ""; State = "Available"; Note = "found (non-standard output format)" }
    }
    return @{ Ok = $false; Version = ""; State = "CheckFailed"; Note = "winget output not recognized" }
}

# ---- HTTP probe (direct-URL entries only) ----
function Test-DirectUrl([string]$url) {
    $verdict = @{ Ok = $false; Status = ""; Note = "" }
    foreach ($method in @("HEAD", "GET")) {
        $localVerdict = @{ Ok = $false; Status = ""; Note = "" }
        $req = $null; $resp = $null
        try {
            $req = [System.Net.HttpWebRequest]::Create($url)
            $req.Method = $method
            $req.AllowAutoRedirect = $true
            $req.Timeout = 40000
            $req.ReadWriteTimeout = 40000
            if ($method -eq "GET") { $req.AddRange(0, 0) }
            $resp = $req.GetResponse()
            $len = $resp.ContentLength
            $ct = [string]$resp.ContentType
            $localVerdict.Status = [string][int]$resp.StatusCode
            $localVerdict.Note = "ContentLength=$len ContentType=$ct"
            if ($resp.StatusCode -ge 200 -and $resp.StatusCode -lt 400 -and $len -gt 0) { $localVerdict.Ok = $true }
        } catch {
            $webEx = $_.Exception
            if ($webEx.Response) {
                $localVerdict.Status = [string][int]$webEx.Response.StatusCode
                $localVerdict.Note = "HTTP $([int]$webEx.Response.StatusCode)"
            } else {
                $localVerdict.Note = $_.Exception.Message
            }
        } finally {
            if ($resp) { $resp.Close() }
        }
        if ($localVerdict.Ok) { return $localVerdict }
        if (-not $verdict.Note) { $verdict = $localVerdict }
    }
    return $verdict
}

# ---- Check all apps (sequential - winget is single-instance mutex) ----
Write-Host "`n[1/2] Checking $total apps (sequential, timeout=${TimeoutSec}s)...`n" -ForegroundColor Yellow
$results = @()
$i = 0
foreach ($app in $apps) {
    $i++
    $stamp = "$([DateTime]::Now.ToString('HH:mm:ss')) [$i/$total]"
    $status = ""; $note = ""; $version = ""; $raw = ""
    if ($app.Installer -eq "WinGet") {
        $res1 = Invoke-WinGetShow $app.Id $TimeoutSec
        $v1 = Test-WinGetResult $res1
        if ($v1.State -eq "Available") {
            $status = "Available"; $note = $v1.Note; $version = $v1.Version
            if ($app.Id -notmatch '^[A-Za-z0-9][A-Za-z0-9._\-]*$' -or $app.Id -notmatch '\.') {
                $note = "VALIDATOR-WARNING: fails app WinGetInstaller.IsValidPackageId regex"
            }
        }
        elseif ($v1.State -eq "NotAvailable") {
            $status = "NotAvailable"; $note = $v1.Note
        }
        else {
            # uncertain -> single retry
            $res2 = Invoke-WinGetShow $app.Id $TimeoutSec
            $v2 = Test-WinGetResult $res2
            if ($v2.State -eq "Available") { $status = "Available"; $note = $v2.Note; $version = $v2.Version }
            elseif ($v2.State -eq "NotAvailable") { $status = "NotAvailable"; $note = $v2.Note }
            else { $status = "CheckFailed"; $note = $res2.Err }
        }
    }
    else {
        $v = Test-DirectUrl $app.Url
        if ($v.Ok) { $status = "Available"; $note = "URL OK - $($v.Note)" }
        else { $status = "NotAvailable"; $note = "URL unreachable - $($v.Note)" }
    }
    $results += [pscustomobject]@{ Id = $app.Id; Name = $app.Name; Category = $app.Category; Installer = $app.Installer; Status = $status; Note = $note; Version = $version; Raw = $raw }
    if (($i % 25) -eq 0) { Write-Host "$stamp  processed 25 | total done: $i" -ForegroundColor DarkGray }
}

Write-Host ""

# ---- Output ----
Write-Host "[2/2] Summary" -ForegroundColor Yellow
foreach ($g in ($results | Group-Object Status | Sort-Object Name)) { Write-Host ("  {0,-16} {1}" -f $g.Name, $g.Count) }
Write-Host ("  {0,-16} {1}" -f "TOTAL", $results.Count)

$ts = Get-Date -Format 'yyyyMMdd-HHmmss'
$allPath = Join-Path $outDir "catalog-check-$ts-all.csv"
$okPath  = Join-Path $outDir "catalog-check-$ts-available.csv"
$badPath = Join-Path $outDir "catalog-check-$ts-not-available.csv"

$results | Export-Csv -LiteralPath $allPath -NoTypeInformation -Encoding UTF8
$results | Where-Object { $_.Status -eq "Available" } | Export-Csv -LiteralPath $okPath  -NoTypeInformation -Encoding UTF8
$results | Where-Object { $_.Status -ne "Available" } | Export-Csv -LiteralPath $badPath -NoTypeInformation -Encoding UTF8

Write-Host "`nReports:" -ForegroundColor Green
Write-Host "  ALL:           $allPath"
Write-Host "  AVAILABLE:     $okPath"
Write-Host "  NOT AVAILABLE: $badPath"

Write-Host "`nNotAvailable / CheckFailed details:" -ForegroundColor DarkYellow
foreach ($row in ($results | Where-Object { $_.Status -ne "Available" })) {
    Write-Host ("  [{0}] {1} ({2}) - {3}" -f $row.Status, $row.Id, $row.Name, $row.Note) -ForegroundColor Gray
}

Write-Host "`n=== Audit complete ===" -ForegroundColor Cyan