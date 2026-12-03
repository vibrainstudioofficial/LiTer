# Generates matching Android LiTer icon and compiles LiTer.exe, LiTer-Portable.exe, and LiTer-Setup.exe
$ErrorActionPreference = "Stop"

$WinDir      = $PSScriptRoot
$SrcFiles    = Get-ChildItem (Join-Path $WinDir "src") -Filter "*.cs" | ForEach-Object { $_.FullName }
$OutExe      = Join-Path $WinDir "LiTer.exe"
$PortableExe = Join-Path $WinDir "LiTer-Portable.exe"
$SetupExe    = Join-Path $WinDir "LiTer-Setup.exe"
$SetupSrc    = @(
    (Join-Path $WinDir "setup-src\SetupWizard.cs"),
    (Join-Path $WinDir "src\ModernUi.cs")
)
$IconPath    = Join-Path $WinDir "assets\liter.ico"
$IconGen     = Join-Path $WinDir "scripts\make-icon.ps1"
$Csc         = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe"

if (-not (Test-Path $Csc)) {
    throw "csc.exe not found at $Csc"
}

if (-not (Test-Path $IconPath)) {
    & powershell -ExecutionPolicy Bypass -File $IconGen
}

Write-Host "Compiling Dashboard ($($SrcFiles.Count) C# files) -> $OutExe (with matching Android icon)..."
& $Csc /nologo /optimize+ /platform:x64 /target:winexe /win32icon:$IconPath /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.IO.Compression.dll /r:System.IO.Compression.FileSystem.dll /out:$OutExe $SrcFiles
if ($LASTEXITCODE -ne 0) {
    throw "Dashboard compilation failed (exit code $LASTEXITCODE)"
}

Copy-Item -Force $OutExe $PortableExe

Write-Host "Compiling Setup Installer ($($SetupSrc.Count) C# files, embedding LiTer.exe) -> $SetupExe..."
& $Csc /nologo /optimize+ /platform:x64 /target:winexe /win32icon:$IconPath "/resource:$OutExe,LiTer.exe" /r:System.Windows.Forms.dll /r:System.Drawing.dll /out:$SetupExe $SetupSrc
if ($LASTEXITCODE -ne 0) {
    throw "Setup Installer compilation failed (exit code $LASTEXITCODE)"
}

$itemBase = Get-Item $OutExe
$itemPort = Get-Item $PortableExe
$itemSetup = Get-Item $SetupExe
Write-Host ("Done! Built {0} ({1:N1} KB)" -f $itemBase.FullName, ($itemBase.Length / 1KB)) -ForegroundColor Green
Write-Host ("Done! Built {0} ({1:N1} KB)" -f $itemPort.FullName, ($itemPort.Length / 1KB)) -ForegroundColor Green
Write-Host ("Done! Built {0} ({1:N1} KB)" -f $itemSetup.FullName, ($itemSetup.Length / 1KB)) -ForegroundColor Green
