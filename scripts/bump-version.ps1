# Bumps LiTer version across VERSION, Android, Windows, Linux, Landing Page, and READMEs
param(
    [Parameter(Mandatory = $true)]
    [ValidatePattern("^\d+\.\d+\.\d+$")]
    [string]$NewVersion,
    [int]$AndroidVersionCode = 0
)

$ErrorActionPreference = "Stop"
$Root = (Resolve-Path (Join-Path $PSScriptRoot "..")).Path
$OldVersion = (Get-Content -Raw (Join-Path $Root "VERSION")).Trim()

if ($AndroidVersionCode -le 0) {
    $gradleFile = Join-Path $Root "android\app\build.gradle.kts"
    $gText = Get-Content -Raw $gradleFile
    if ($gText -match "versionCode\s*=\s*(\d+)") {
        $AndroidVersionCode = ([int]$Matches[1]) + 1
    } else {
        $AndroidVersionCode = 2
    }
}

Write-Host "[LiTer] Bumping version: $OldVersion -> $NewVersion (Android versionCode=$AndroidVersionCode)..." -ForegroundColor Cyan

# 1. VERSION
Set-Content -Path (Join-Path $Root "VERSION") -Value $NewVersion -NoNewline

# 2. Android Gradle
$gradlePath = Join-Path $Root "android\app\build.gradle.kts"
$gradle = Get-Content -Raw $gradlePath
$gradle = $gradle -replace 'versionCode\s*=\s*\d+', "versionCode = $AndroidVersionCode"
$gradle = $gradle -replace 'versionName\s*=\s*"[^"]+"', ('versionName = "' + $NewVersion + '"')
Set-Content -Path $gradlePath -Value $gradle -NoNewline

# 3. Windows C# sources
$literCs = Join-Path $Root "windows\src\LiTer.cs"
$cText = Get-Content -Raw $literCs
$cText = $cText -replace 'AssemblyVersion\("[^"]+"\)', ('AssemblyVersion("' + $NewVersion + '.0")')
$cText = $cText -replace 'AssemblyFileVersion\("[^"]+"\)', ('AssemblyFileVersion("' + $NewVersion + '.0")')
$cText = $cText -replace 'internal const string AppVersion = "[^"]+";', ('internal const string AppVersion = "' + $NewVersion + '";')
Set-Content -Path $literCs -Value $cText -NoNewline

$setupCs = Join-Path $Root "windows\setup-src\SetupWizard.cs"
$sText = Get-Content -Raw $setupCs
$sText = $sText -replace 'AssemblyVersion\("[^"]+"\)', ('AssemblyVersion("' + $NewVersion + '.0")')
$sText = $sText -replace 'AssemblyFileVersion\("[^"]+"\)', ('AssemblyFileVersion("' + $NewVersion + '.0")')
$sText = $sText -replace 'internal const string AppVersion = "[^"]+";', ('internal const string AppVersion = "' + $NewVersion + '";')
Set-Content -Path $setupCs -Value $sText -NoNewline

# 4. Linux fallback version
$pyPath = Join-Path $Root "linux\liter_homelab.py"
$pyText = Get-Content -Raw $pyPath
$pyText = $pyText -replace 'FALLBACK_VERSION = "[^"]+"', ('FALLBACK_VERSION = "' + $NewVersion + '"')
Set-Content -Path $pyPath -Value $pyText -NoNewline

# 5. Text replacements across README / landingpage
$relFiles = @(
    "README.md",
    "linux\README.md",
    "landingpage\index.html",
    "landingpage\app.js"
)
foreach ($rf in $relFiles) {
    $fp = Join-Path $Root $rf
    if (Test-Path $fp) {
        $txt = Get-Content -Raw $fp
        $txt = $txt.Replace($OldVersion, $NewVersion)
        Set-Content -Path $fp -Value $txt -NoNewline
    }
}

Write-Host "[LiTer] Version files updated to $NewVersion. Next rebuild .apk / .exe / .deb, deploy landingpage, and tag GitHub release v$NewVersion." -ForegroundColor Green
