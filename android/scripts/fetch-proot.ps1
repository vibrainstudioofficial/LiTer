# Downloads and installs official Termux PRoot 5.1.107.102 (aarch64) + libtalloc + libandroid-shmem
param(
    [switch]$Force
)

$ErrorActionPreference = "Stop"

$RootDir = Split-Path -Parent $PSScriptRoot
$TmpDir  = Join-Path $PSScriptRoot "tmp_debs"
$JniDir  = Join-Path $RootDir "app\src\main\jniLibs\arm64-v8a"

$ExpectedFiles = @(
    "libproot.so",
    "libtalloc.so",
    "libandroid-shmem.so",
    "libproot-loader.so",
    "libproot-loader32.so"
)

if (-not $Force -and ($ExpectedFiles | ForEach-Object { Test-Path (Join-Path $JniDir $_) }) -notcontains $false) {
    Write-Host "PRoot arm64-v8a binaries already present in $JniDir (use -Force to re-download)."
    exit 0
}

$Packages = @{
    "proot"            = "https://packages.termux.dev/apt/termux-main/pool/main/p/proot/proot_5.1.107.102_aarch64.deb"
    "libtalloc"        = "https://packages.termux.dev/apt/termux-main/pool/main/libt/libtalloc/libtalloc_2.5.0_aarch64.deb"
    "libandroid-shmem" = "https://packages.termux.dev/apt/termux-main/pool/main/liba/libandroid-shmem/libandroid-shmem_0.7_aarch64.deb"
}

function Patch-TallocSoname([string]$src, [string]$dst) {
    $bytes = [System.IO.File]::ReadAllBytes($src)
    $old   = [System.Text.Encoding]::ASCII.GetBytes("libtalloc.so.2`0")
    $new   = [System.Text.Encoding]::ASCII.GetBytes("libtalloc.so`0`0`0")
    $len   = $old.Length
    $limit = $bytes.Length - $len
    $idx   = 0
    $hits  = 0

    while ($idx -le $limit) {
        $pos = [System.Array]::IndexOf($bytes, $old[0], $idx)
        if ($pos -lt 0 -or $pos -gt $limit) { break }
        $match = $true
        for ($j = 1; $j -lt $len; $j++) {
            if ($bytes[$pos + $j] -ne $old[$j]) { $match = $false; break }
        }
        if ($match) {
            [System.Array]::Copy($new, 0, $bytes, $pos, $len)
            $hits++
            $idx = $pos + $len
        } else {
            $idx = $pos + 1
        }
    }

    [System.IO.File]::WriteAllBytes($dst, $bytes)
    Write-Host "Installed $(Split-Path -Leaf $dst) (SONAME patched: $hits)"
}

New-Item -ItemType Directory -Force -Path $TmpDir, $JniDir | Out-Null

try {
    foreach ($entry in $Packages.GetEnumerator()) {
        $debPath = Join-Path $TmpDir "$($entry.Key).deb"
        $outDir  = Join-Path $TmpDir $entry.Key
        New-Item -ItemType Directory -Force -Path $outDir | Out-Null

        Write-Host "Downloading $($entry.Key)..."
        curl.exe -fsSL --retry 3 --retry-delay 2 -o $debPath $entry.Value
        if ($LASTEXITCODE -ne 0) { throw "Failed to download $($entry.Key)" }

        tar.exe -xf $debPath -C $outDir
        $dataTar = Get-ChildItem $outDir -Filter "data.tar.*" | Select-Object -First 1
        if (-not $dataTar) { throw "data.tar.* not found inside $($entry.Key).deb" }
        tar.exe -xf $dataTar.FullName -C $outDir 2>$null
    }

    $prefix = "data\data\com.termux\files\usr"
    Patch-TallocSoname "$TmpDir\proot\$prefix\bin\proot"                  "$JniDir\libproot.so"
    Patch-TallocSoname "$TmpDir\libtalloc\$prefix\lib\libtalloc.so.2.5.0" "$JniDir\libtalloc.so"
    Copy-Item -Force "$TmpDir\libandroid-shmem\$prefix\lib\libandroid-shmem.so" "$JniDir\libandroid-shmem.so"
    Copy-Item -Force "$TmpDir\proot\$prefix\libexec\proot\loader"               "$JniDir\libproot-loader.so"
    Copy-Item -Force "$TmpDir\proot\$prefix\libexec\proot\loader32"             "$JniDir\libproot-loader32.so"

    Write-Host "Done! Termux PRoot 5.1.107.102 arm64-v8a binaries are ready in $JniDir"
}
finally {
    if (Test-Path $TmpDir) {
        Remove-Item -Recurse -Force $TmpDir
    }
}
