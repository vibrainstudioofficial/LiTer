# Generates matching Android LiTer icon and compiles standalone Dashboard LiTer.exe
$ErrorActionPreference = "Stop"

$WinDir   = $PSScriptRoot
$SrcFiles = Get-ChildItem (Join-Path $WinDir "src") -Filter "*.cs" | ForEach-Object { $_.FullName }
$OutExe   = Join-Path $WinDir "LiTer.exe"
$IconPath = Join-Path $WinDir "assets\liter.ico"
$IconGen  = Join-Path $WinDir "scripts\make-icon.ps1"
$Csc      = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe"

if (-not (Test-Path $Csc)) {
    throw "csc.exe not found at $Csc"
}

if (-not (Test-Path $IconPath)) {
    & powershell -ExecutionPolicy Bypass -File $IconGen
}

Write-Host "Compiling Dashboard ($($SrcFiles.Count) C# files) -> $OutExe (with matching Android icon)..."
& $Csc /nologo /optimize+ /platform:x64 /target:winexe /win32icon:$IconPath /r:System.Windows.Forms.dll /r:System.Drawing.dll /out:$OutExe $SrcFiles
if ($LASTEXITCODE -ne 0) {
    throw "Compilation failed (exit code $LASTEXITCODE)"
}

$item = Get-Item $OutExe
Write-Host ("Done! Built {0} ({1:N1} KB)" -f $item.FullName, ($item.Length / 1KB)) -ForegroundColor Green
