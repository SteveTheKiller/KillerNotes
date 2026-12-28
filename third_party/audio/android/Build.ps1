# Builds the speech engine for the Android app into <Work>\out\<ABI>. README.md says what it needs.
param(
    [Parameter(Mandatory)] [string] $Ndk,
    [Parameter(Mandatory)] [string] $CMake,     # the folder with cmake.exe and ninja.exe
    [Parameter(Mandatory)] [string] $Work,
    [string[]] $Abi = @('arm64-v8a', 'x86_64')
)
$ErrorActionPreference = 'Stop'
$Ndk, $CMake = $Ndk, $CMake | ForEach-Object { (Resolve-Path $_).Path.Replace('\', '/') }
$source = Join-Path $Work 'whisper.cpp-1.9.5'
if (-not (Test-Path $source)) {
    New-Item -ItemType Directory -Force $source | Out-Null
    & "$env:SystemRoot\System32\tar.exe" -xf (Join-Path $PSScriptRoot '..\whisper.cpp-1.9.5.tar.gz') -C $source --strip-components 1
    if ($LASTEXITCODE) { throw 'The source could not be unpacked.' }
}

# The processors every phone of that kind has. Without the first, a 32-bit phone takes ten times as long.
$flags = @{ 'armeabi-v7a' = '-mfpu=neon-vfpv4'; 'x86_64' = '-msse4.2 -mpopcnt'; 'arm64-v8a' = '' }
$strip = Join-Path $Ndk 'toolchains/llvm/prebuilt/windows-x86_64/bin/llvm-strip.exe'
# whisper's error messages name their source file, and with it the folders of the computer that built it. "/_/" stands
# in for them. The folders can't have a space in their names.
$folders = @{ $Work = '/_'; $PSScriptRoot = '/_/speech'; $Ndk = '/_/ndk' }
$hide = ($folders.Keys | ForEach-Object { "-ffile-prefix-map=$((Resolve-Path $_).Path.TrimEnd('\').Replace('\', '/'))=$($folders[$_])" }) -join ' '
foreach ($one in $Abi) {
    $build = Join-Path $Work "build\$one"
    & "$CMake/cmake.exe" -S $PSScriptRoot -B $build -G Ninja "-DCMAKE_MAKE_PROGRAM=$CMake/ninja.exe" `
        "-DCMAKE_TOOLCHAIN_FILE=$Ndk/build/cmake/android.toolchain.cmake" "-DANDROID_ABI=$one" `
        '-DANDROID_PLATFORM=android-28' '-DANDROID_STL=c++_static' '-DCMAKE_BUILD_TYPE=Release' `
        "-DCMAKE_C_FLAGS=$($flags[$one]) $hide" "-DCMAKE_CXX_FLAGS=$($flags[$one]) $hide" `
        "-DWHISPER_SOURCE=$($source.Replace('\', '/'))"
    if ($LASTEXITCODE) { throw "$one could not be configured." }
    & "$CMake/cmake.exe" --build $build --target kn_speech
    if ($LASTEXITCODE) { throw "$one could not be built." }

    $out = New-Item -ItemType Directory -Force (Join-Path $Work "out\$one")
    Get-ChildItem $build -Recurse -Filter *.so | ForEach-Object {
        & $strip --strip-unneeded -o (Join-Path $out $_.Name) $_.FullName
        if ($LASTEXITCODE) { throw "$($_.Name) could not be stripped." }
    }
}
foreach ($library in Get-ChildItem (Join-Path $Work 'out') -Recurse -File) {
    $text = [Text.Encoding]::GetEncoding(28591).GetString([IO.File]::ReadAllBytes($library.FullName))
    foreach ($folder in $folders.Keys) {
        if ($text.IndexOf((Resolve-Path $folder).Path.TrimEnd('\').Replace('\', '/'), [StringComparison]::OrdinalIgnoreCase) -ge 0) {
            throw "$($library.Name) names the folder it was built in, $folder."
        }
    }
}
Get-ChildItem (Join-Path $Work 'out') -Recurse -File | ForEach-Object {
    '{0}  {1,9:N0}  {2}/{3}' -f (Get-FileHash $_.FullName -Algorithm SHA256).Hash.ToLowerInvariant(), $_.Length, $_.Directory.Name, $_.Name
}
