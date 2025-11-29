# ArchiveOne Encoder Setup Script
# This script downloads and sets up FLAC and LAME encoders

param(
    [switch]$SkipFlac,
    [switch]$SkipLame,
    [switch]$Force
)

$ErrorActionPreference = "Stop"

# Configuration
$EncodersDir = "encoders"
$TempDir = Join-Path $env:TEMP "ArchiveOne_Encoders"

# FLAC Configuration
$FlacVersion = "1.4.3"
$FlacUrl = "https://ftp.osuosl.org/pub/xiph/releases/flac/flac-$FlacVersion-win.zip"
$FlacZip = Join-Path $TempDir "flac-$FlacVersion-win.zip"
$FlacExe = Join-Path $EncodersDir "flac.exe"

# LAME Configuration
# Note: LAME official site doesn't provide direct download links
# Users need to download manually from https://www.rarewares.org/
$LameExe = Join-Path $EncodersDir "lame.exe"

Write-Host "========================================" -ForegroundColor Cyan
Write-Host "ArchiveOne Encoder Setup" -ForegroundColor Cyan
Write-Host "========================================" -ForegroundColor Cyan
Write-Host ""

# Create directories
if (-not (Test-Path $EncodersDir)) {
    Write-Host "Creating encoders directory..." -ForegroundColor Yellow
    New-Item -ItemType Directory -Path $EncodersDir | Out-Null
}

if (-not (Test-Path $TempDir)) {
    New-Item -ItemType Directory -Path $TempDir | Out-Null
}

# ========================================
# FLAC Setup
# ========================================
if (-not $SkipFlac) {
    Write-Host "Setting up FLAC encoder..." -ForegroundColor Green
    
    if ((Test-Path $FlacExe) -and -not $Force) {
        Write-Host "  [SKIP] flac.exe already exists at: $FlacExe" -ForegroundColor Yellow
        Write-Host "         Use -Force to overwrite" -ForegroundColor Yellow
    }
    else {
        try {
            Write-Host "  Downloading FLAC $FlacVersion..." -ForegroundColor White
            Invoke-WebRequest -Uri $FlacUrl -OutFile $FlacZip -UseBasicParsing
            Write-Host "  [OK] Downloaded: $FlacZip" -ForegroundColor Green
            
            Write-Host "  Extracting..." -ForegroundColor White
            Expand-Archive -Path $FlacZip -DestinationPath $TempDir -Force
            
            # Find flac.exe in extracted files
            $FlacSource = Get-ChildItem -Path $TempDir -Filter "flac.exe" -Recurse | Select-Object -First 1
            
            if ($FlacSource) {
                Copy-Item $FlacSource.FullName -Destination $FlacExe -Force
                Write-Host "  [OK] FLAC installed: $FlacExe" -ForegroundColor Green
                
                # Verify
                $version = & $FlacExe --version 2>&1 | Select-Object -First 1
                Write-Host "  [OK] Version: $version" -ForegroundColor Green
            }
            else {
                Write-Host "  [ERROR] flac.exe not found in archive" -ForegroundColor Red
            }
        }
        catch {
            Write-Host "  [ERROR] Failed to download/install FLAC: $_" -ForegroundColor Red
        }
    }
    Write-Host ""
}

# ========================================
# LAME Setup
# ========================================
if (-not $SkipLame) {
    Write-Host "Setting up LAME encoder..." -ForegroundColor Green
    
    if (Test-Path $LameExe) {
        Write-Host "  [OK] lame.exe already exists at: $LameExe" -ForegroundColor Green
        
        # Verify
        try {
            $version = & $LameExe --version 2>&1 | Select-Object -First 1
            Write-Host "  [OK] Version: $version" -ForegroundColor Green
        }
        catch {
            Write-Host "  [WARNING] Could not verify LAME version" -ForegroundColor Yellow
        }
    }
    else {
        Write-Host "  [INFO] LAME encoder not found" -ForegroundColor Yellow
        Write-Host "" -ForegroundColor Yellow
        Write-Host "  LAME must be downloaded manually:" -ForegroundColor Yellow
        Write-Host "  1. Visit: https://www.rarewares.org/mp3-lame-bundle.php" -ForegroundColor White
        Write-Host "  2. Download: 'LAME 3.100 for Windows'" -ForegroundColor White
        Write-Host "  3. Extract and copy lame.exe to: $LameExe" -ForegroundColor White
        Write-Host "" -ForegroundColor Yellow
        Write-Host "  Alternative (if you have lame.exe):" -ForegroundColor Yellow
        Write-Host "    Copy-Item 'path\to\lame.exe' '$LameExe'" -ForegroundColor White
    }
    Write-Host ""
}

# ========================================
# Cleanup
# ========================================
Write-Host "Cleaning up temporary files..." -ForegroundColor Yellow
if (Test-Path $TempDir) {
    Remove-Item -Path $TempDir -Recurse -Force -ErrorAction SilentlyContinue
}

# ========================================
# Summary
# ========================================
Write-Host "========================================" -ForegroundColor Cyan
Write-Host "Setup Summary" -ForegroundColor Cyan
Write-Host "========================================" -ForegroundColor Cyan

$flacStatus = if (Test-Path $FlacExe) { "[OK]" } else { "[MISSING]" }
$lameStatus = if (Test-Path $LameExe) { "[OK]" } else { "[MISSING]" }

Write-Host "FLAC: $flacStatus $FlacExe" -ForegroundColor $(if (Test-Path $FlacExe) { "Green" } else { "Red" })
Write-Host "LAME: $lameStatus $LameExe" -ForegroundColor $(if (Test-Path $LameExe) { "Green" } else { "Red" })
Write-Host ""

if ((Test-Path $FlacExe) -and (Test-Path $LameExe)) {
    Write-Host "[SUCCESS] All encoders are ready!" -ForegroundColor Green
    Write-Host "You can now run ArchiveOne with FLAC and MP3 encoding support." -ForegroundColor Green
}
elseif (Test-Path $FlacExe) {
    Write-Host "[PARTIAL] FLAC is ready, but LAME is missing." -ForegroundColor Yellow
    Write-Host "MP3 encoding will not be available until LAME is installed." -ForegroundColor Yellow
}
elseif (Test-Path $LameExe) {
    Write-Host "[PARTIAL] LAME is ready, but FLAC is missing." -ForegroundColor Yellow
    Write-Host "FLAC encoding will not be available until FLAC is installed." -ForegroundColor Yellow
}
else {
    Write-Host "[WARNING] No encoders found." -ForegroundColor Red
    Write-Host "Please install encoders manually or run this script again." -ForegroundColor Red
}

Write-Host ""
Write-Host "For more information, see: encoders\README.md" -ForegroundColor Cyan
