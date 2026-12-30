# Builds the 7-Zip engine library into native/win-x64/.
# Needs Visual Studio or its Build Tools with C++, and 7-Zip on the PATH to unpack the source.
$ErrorActionPreference = 'Stop'

$url = 'https://github.com/ip7z/7zip/releases/download/26.06/7z2606-src.7z'
$sha256 = 'e0364d39e8208557d939472c9a12d02ed1c12f45ca402e3b408bcaa63b36dd93'

$root = Split-Path $PSScriptRoot
$cache = Join-Path $root '.cache'
$archive = Join-Path $cache '7z2606-src.7z'
New-Item -ItemType Directory -Force $cache | Out-Null
if (-not (Test-Path $archive)) {
    Invoke-WebRequest $url -OutFile "$archive.part"
    Move-Item "$archive.part" $archive
}
if ((Get-FileHash $archive -Algorithm SHA256).Hash -ne $sha256) { throw "Checksum mismatch for $archive" }

$src = Join-Path $cache '7z2606-src'
if (Test-Path $src) { Remove-Item $src -Recurse -Force }
7z x -bd "-o$src" $archive | Out-Null
if ($LASTEXITCODE) { throw 'Could not unpack the engine source' }

$vswhere = Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio\Installer\vswhere.exe'
$studio = & $vswhere -latest -products * -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath
if (-not $studio) { throw 'Visual Studio with the C++ tools was not found' }

Push-Location (Join-Path $src 'CPP\7zip\Bundles\Format7zF')
try {
    cmd /c "`"$studio\VC\Auxiliary\Build\vcvars64.bat`" && nmake /nologo PLATFORM=x64" > (Join-Path $cache 'build.log')
    if ($LASTEXITCODE) {
        Get-Content (Join-Path $cache 'build.log') -Tail 30
        throw 'The engine build failed'
    }
}
finally { Pop-Location }

$out = Join-Path $root 'native\win-x64'
$licenses = Join-Path $out 'licenses\7zip'
New-Item -ItemType Directory -Force $licenses | Out-Null
Copy-Item (Join-Path $src 'CPP\7zip\Bundles\Format7zF\x64\7z.dll') $out
Copy-Item (Join-Path $src 'DOC\License.txt'), (Join-Path $src 'DOC\copying.txt'), (Join-Path $src 'DOC\unRarLicense.txt') $licenses
Write-Output "built $out\7z.dll"
