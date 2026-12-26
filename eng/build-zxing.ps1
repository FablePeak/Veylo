<#
.SYNOPSIS
    Builds ZXing-C++ as a static library, which the Native AOT publish links into the program.
.DESCRIPTION
    Called by eng/ZXing.targets when the library is not there yet. The NuGet package ZXingCpp only has a DLL, which also
    needs the Visual C++ runtime. Only the reader for QR codes is built. Needs the Visual C++ build tools, as the
    publish itself does, and CMake, which comes with them.
#>
param(
    [Parameter(Mandatory)] [string] $Version,
    [Parameter(Mandatory)] [string] $Sha256,
    [Parameter(Mandatory)] [string] $Library
)

$ErrorActionPreference = 'Stop'
$cmake = (Get-Command cmake -ErrorAction Ignore).Source
if (-not $cmake) {
    $vswhere = Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio/Installer/vswhere.exe'
    if (Test-Path $vswhere) {
        $cmake = & $vswhere -latest -products * -find 'Common7\IDE\CommonExtensions\Microsoft\CMake\CMake\bin\cmake.exe' |
            Select-Object -First 1
    }
}
if (-not $cmake) { throw 'CMake was not found. Install "C++ CMake tools for Windows" in the Visual Studio Installer.' }

$Library = [IO.Path]::GetFullPath($Library, $PWD.Path)
$work = Join-Path (Split-Path $Library) "zx-$PID"
New-Item -ItemType Directory $work | Out-Null
try {
    $zip = Join-Path $work 'source.zip'
    $address = "https://github.com/zxing-cpp/zxing-cpp/releases/download/v$Version/zxing-cpp-$Version.zip"
    Invoke-WebRequest $address -OutFile $zip -MaximumRetryCount 3 -RetryIntervalSec 5
    $hash = (Get-FileHash $zip -Algorithm SHA256).Hash
    if ($hash -ne $Sha256) { throw "$address has the SHA-256 $hash, not $Sha256." }

    [IO.Compression.ZipFile]::ExtractToDirectory($zip, (Join-Path $work 's'))
    $source = (Get-ChildItem (Join-Path $work 's') -Recurse -Depth 1 -Filter CMakeLists.txt | Select-Object -First 1).DirectoryName
    $build = Join-Path $work 'b'
    $options = @(
        '-A', 'x64', '-DBUILD_SHARED_LIBS=OFF', '-DZXING_LINK_CPP_STATICALLY=ON', '-DZXING_DEPENDENCIES=LOCAL',
        '-DZXING_READERS=ON', '-DZXING_WRITERS=OFF', '-DZXING_C_API=ON', '-DZXING_EXAMPLES=OFF',
        '-DZXING_ENABLE_1D=OFF', '-DZXING_ENABLE_AZTEC=OFF', '-DZXING_ENABLE_DATAMATRIX=OFF',
        '-DZXING_ENABLE_MAXICODE=OFF', '-DZXING_ENABLE_PDF417=OFF', '-DZXING_ENABLE_QRCODE=ON')
    & $cmake -S $source -B $build @options
    if ($LASTEXITCODE -ne 0) { throw "CMake failed with exit code $LASTEXITCODE." }
    & $cmake --build $build --config MinSizeRel --parallel
    if ($LASTEXITCODE -ne 0) { throw "The build of ZXing-C++ failed with exit code $LASTEXITCODE." }

    $built = Get-ChildItem $build -Recurse -Filter ZXing.lib | Select-Object -First 1
    if (-not $built) { throw 'The build made no ZXing.lib.' }
    Move-Item $built.FullName $Library -Force
}
finally {
    Remove-Item $work -Recurse -Force -ErrorAction Ignore
}

Write-Host "Built $Library"
