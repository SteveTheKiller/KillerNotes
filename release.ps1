#Requires -Version 7
# release.ps1 - releases the KillerNotes version named in KillerNotes.csproj.
#
#   .\release.ps1                      # the release
#   .\release.ps1 -DryRun              # a rehearsal: everything up to step 9, signed
#   .\release.ps1 -DryRun -SkipSign    # the same without signing
#
# The steps, their messages, the signing and the publishing come from build\kit\ReleaseSteps.ps1, which is the same in
# every Killer app. This file holds what only KillerNotes needs. Everything has to be committed and on origin first, and
# nothing leaves this PC before step 10.
#
# No tests run here. test.ps1 does that, and step 2 reads the result it saved.
#
# WinGet and Chocolatey are left out on purpose. .github/workflows/winget-release.yml and chocolatey-release.yml start
# by themselves when the release is published, so submitting here too would do it twice.

[CmdletBinding()]
param(
    [switch]$DryRun,
    # SHA1 thumbprint of the code-signing certificate (40 hex characters). Without it the certificate is found by name.
    [string]$CertThumbprint = '',
    [string]$CertName = 'Open Source Developer Stephen Riley',
    [switch]$SkipSign
)

$ErrorActionPreference = 'Stop'
Set-Location -Path $PSScriptRoot
. (Join-Path $PSScriptRoot 'build\kit\ReleaseSteps.ps1')

# The pages step 8 rewrites, as Git spells them. A rerun accepts an unpushed docs commit that touches only these.
$factFiles = 'index.html', 'about.html', 'help.html', 'technical.html', 'kn-i18n.js' | ForEach-Object { "notes-landing/$_" }

function Format-Size([string]$Path) { '{0:N1} MB' -f ((Get-Item -LiteralPath $Path).Length / 1MB) }

# ---------------------------------------------------------------------------------------------------------------------
Step 1    # Reading the version and options
Assert-ReleaseOptions -DryRun:$DryRun -SkipSign:$SkipSign
$csproj = Get-Content -Path 'KillerNotes.csproj' -Raw
if ($csproj -notmatch '<Version>([0-9]+\.[0-9]+\.[0-9]+)</Version>') { Fail 'KillerNotes.csproj has no <Version>x.y.z</Version>.' }
$Version = $Matches[1]
$Tag = "v$Version"
if ($csproj -notmatch '<ReleaseDate>([0-9]{4}-[0-9]{2}-[0-9]{2})</ReleaseDate>') { Fail 'KillerNotes.csproj has no <ReleaseDate>yyyy-MM-dd</ReleaseDate>.' }
$projectDate = $Matches[1]
Write-Host "    KillerNotes $Tag"

# ---------------------------------------------------------------------------------------------------------------------
Step 2    # Quick checks
$repo = Assert-ReleaseRepository -Version $Version -FactFiles $factFiles
Assert-TestPass -Repository $PSScriptRoot -Helper (Join-Path $PSScriptRoot 'build\docs-only-tests.ps1') -HowToTest (
    "KillerNotes' tests run on a lab PC and never on this one. Run test.ps1 there in a Git clone of this commit, then copy " +
    "the clone's .git\killer-test-pass into .git here.")
if (-not $SkipSign) { Assert-SimplySign }

# The Linux packages read their version from their own project, so a mismatch would ship the wrong number.
$linuxCsproj = Get-Content -Path 'Linux\KillerNotes.Linux.csproj' -Raw
if ($linuxCsproj -notmatch '<Version>([0-9]+\.[0-9]+\.[0-9]+)</Version>') { Fail 'Linux\KillerNotes.Linux.csproj has no <Version>.' }
if ($Matches[1] -ne $Version) { Fail "Linux\KillerNotes.Linux.csproj says $($Matches[1]), but KillerNotes.csproj says $Version." }
if (-not (Get-Command wsl -ErrorAction SilentlyContinue)) { Fail 'WSL is needed to build the Linux packages.' }
$androidKey = if ($env:KILLER_ANDROID_KEY) { $env:KILLER_ANDROID_KEY } else { [Environment]::GetEnvironmentVariable('KILLER_ANDROID_KEY', 'User') }
if (-not $androidKey -or -not (Test-Path $androidKey)) { Fail 'KILLER_ANDROID_KEY has to name the Android signing key file.' }

# libmp3lame.dll is inside the exe, and LGPL-2.1 wants its source offered wherever the exe is. People download the exe,
# not the repository, so the tarball goes on the release as a file of its own. libFLAC is BSD and needs none of this.
$lameSource = Get-ChildItem 'third_party\audio' -Filter 'lame-*.tar.gz' -ErrorAction SilentlyContinue | Select-Object -First 1
if (-not $lameSource -and (Test-Path 'third_party\audio\libmp3lame.dll')) {
    Fail 'libmp3lame.dll is in third_party\audio without its lame-*.tar.gz source, and the LGPL does not allow shipping it that way.'
}

# These two publish after the release is public, so their logins and keys are checked now.
$packageRepo = Join-Path (Split-Path $PSScriptRoot -Parent) 'killertools-apt'
try { & (Join-Path $packageRepo 'Test-PublishReady.ps1') }
catch { Fail "packages.killertools.net could not be published: $($_.Exception.Message)" }
$storeScript = Join-Path $PSScriptRoot 'store\Submit-StoreRelease.ps1'
$storeArgs = @{ ProductId = 'XP8JR4WJK03BJP'; PackageUrl = "https://killernotes.net/store/$Version/KillerNotes.exe" }
try { & $storeScript @storeArgs -PreflightOnly }
catch { Fail "The Microsoft Store is not ready for a submission: $($_.Exception.Message)" }

# ---------------------------------------------------------------------------------------------------------------------
Step 3    # Text and package checks
$releaseDate = Assert-ReleaseDate -Version $Version -ReleaseDate $projectDate
$notesFile = Join-Path $env:TEMP "KillerNotes-$Version-notes.md"
$lameOffer = @(if ($lameSource) {
    '', '---', '', ("KillerNotes embeds the LAME MP3 encoder (libmp3lame, LGPL-2.1) for exporting recordings. Its complete " +
        "corresponding source is attached to this release as ``$($lameSource.Name)``, and also lives in ``third_party/audio/`` " +
        "in the tagged source. Build instructions are in ``third_party/audio/README.md``.")
})
Save-ReleaseNotes -Version $Version -Path $notesFile -Extra $lameOffer
Assert-Translations 'Strings'
Assert-NoLongDashes

# KillerNotes.Tests\ReleaseAuditRegression.Tests.ps1 runs this function against made-up reports.
function Assert-NoVulnerablePackages {
    dotnet restore -p:NuGetAudit=true -p:NuGetAuditMode=all -warnaserror:NU1900 | Out-Null
    if ($LASTEXITCODE -ne 0) { Fail 'Package restore or vulnerability source access failed.' }
    $scan = dotnet list package --vulnerable --include-transitive --no-restore --format json --output-version 1 | Out-String
    if ($LASTEXITCODE -ne 0) { Fail 'Vulnerability audit failed. A successful audit is required before releasing.' }
    try { $audit = $scan | ConvertFrom-Json -ErrorAction Stop }
    catch { Fail 'Vulnerability audit did not return valid JSON.' }
    if ($audit.version -ne 1 -or $null -eq $audit.projects -or @($audit.projects).Count -eq 0 -or
        $null -eq $audit.sources -or @($audit.sources).Count -eq 0) {
        Fail 'Vulnerability audit returned an incomplete report.'
    }
    # Diagnostics come back as `problems` (level, text), on the report and on a project.
    foreach ($entry in @($audit.problems) + @($audit.projects | ForEach-Object { $_.problems })) {
        if ($null -ne $entry -and $entry.level -in 'error', 'warning') { Fail "Vulnerability audit could not verify all package sources: $($entry.text)" }
    }
    foreach ($project in @($audit.projects)) {
        if ([string]::IsNullOrWhiteSpace($project.path)) { Fail 'Vulnerability audit returned an invalid project.' }
        foreach ($framework in @($project.frameworks)) {
            foreach ($package in @($framework.topLevelPackages) + @($framework.transitivePackages)) {
                if ($null -ne $package -and $null -ne $package.vulnerabilities -and @($package.vulnerabilities).Count -gt 0) {
                    Fail "$($package.id) $($package.resolvedVersion) has a known vulnerability. Resolve it before releasing."
                }
            }
        }
    }
    Write-Host '    Packages: none has a known vulnerability'
}
Assert-NoVulnerablePackages

# ---------------------------------------------------------------------------------------------------------------------
Step 4    # Building the Windows app
if (Test-Path 'bin\Release') { Remove-Item 'bin\Release' -Recurse -Force }
dotnet build -c Release
if ($LASTEXITCODE -ne 0) { Fail 'The build failed.' }
$outDir = Join-Path $PSScriptRoot 'bin\Release\net48'
$exe = Join-Path $outDir 'KillerNotes.exe'
if (-not (Test-Path $exe)) { Fail "The build made no $exe." }
$fileVersion = (Get-Item $exe).VersionInfo.FileVersion
if ($fileVersion -notlike "$Version*") { Fail "KillerNotes.exe says it is version $fileVersion, not $Version." }
# Costura puts every managed library inside the exe and SqlCipherBootstrap the native one, so the exe is the whole
# download. A small one means that did not happen.
if ((Get-Item $exe).Length -lt 3MB) { Fail "KillerNotes.exe is only $(Format-Size $exe), so its libraries are not inside it. Check FodyWeavers.xml." }
Write-Host "    KillerNotes.exe $fileVersion, $(Format-Size $exe) before signing"

# ---------------------------------------------------------------------------------------------------------------------
Step 5    # Signing and verifying
if ($SkipSign) { Write-Host '    -SkipSign: KillerNotes.exe is NOT signed. Do not release this build.' -ForegroundColor Red }
else { Invoke-CodeSign -Path $exe -Description 'KillerNotes' -Url 'https://killernotes.net' -CertThumbprint $CertThumbprint -CertName $CertName }

# ---------------------------------------------------------------------------------------------------------------------
Step 6    # Building the other packages
# Their names carry no version, so the links on the site never go stale.
Substep 'Linux'
try { & (Join-Path $PSScriptRoot 'build\package-linux.ps1') -Version $Version -OutputDir $outDir }
catch { Fail $_.Exception.Message }
Substep 'Android'
try { & (Join-Path $PSScriptRoot 'build\package-android.ps1') -Version $Version -OutputDir $outDir }
catch { Fail $_.Exception.Message }
$deb = Join-Path $outDir 'KillerNotes-linux-amd64.deb'
$rpm = Join-Path $outDir 'KillerNotes-linux-x86_64.rpm'
$tgz = Join-Path $outDir 'KillerNotes-linux-x86_64.tar.gz'
$appImage = Join-Path $outDir 'KillerNotes-x86_64.AppImage'
$apk = Join-Path $outDir 'KillerNotes.apk'
foreach ($file in $deb, $rpm, $tgz, $appImage, $apk) { if (-not (Test-Path $file)) { Fail "This package was not made: $file" } }

# ---------------------------------------------------------------------------------------------------------------------
Step 7    # Source zip and checksums
# The landing site is left out: it isn't app source, and the exe's own hash on it can't be right inside the source the
# exe is built from.
$srcZip = Join-Path $outDir "KillerNotes-$Version-src.zip"
Save-SourceZip -Name 'KillerNotes' -Version $Version -Commit $repo.Commit -Path $srcZip -Exclude 'notes-landing'
$downloads = @($exe, $deb, $rpm, $tgz, $appImage, $apk, $srcZip)
if ($lameSource) {
    Copy-Item $lameSource.FullName $outDir -Force
    $downloads += Join-Path $outDir $lameSource.Name
}
# The update button in the app (Services/UpdateService.cs) checks its download against the line that starts with
# KillerNotes.exe and takes the last word as the hash. The first line names the release, so an older signed list can't
# take an AppImage back a version (Linux/Kit/LinuxUpdateRules.cs, SignedReleaseIsNewer).
$sumsLines = @("Version  $Version") + @(foreach ($file in $downloads) {
    '{0}  {1}' -f (Split-Path $file -Leaf), (Get-FileHash $file -Algorithm SHA256).Hash.ToLower()
})
$sumsFile = Join-Path $outDir 'SHA256SUMS.txt'
Set-Content -Path $sumsFile -Encoding ascii -Value ($sumsLines -join "`r`n")
Write-Host "    $($sumsLines -join "`n    ")"
$assets = $downloads + @(Save-SumsSignature $sumsFile -SkipSign:$SkipSign)

# ---------------------------------------------------------------------------------------------------------------------
Step 8    # README and landing page facts
$pages = [ordered]@{}
foreach ($page in $factFiles) { $pages[$page] = [IO.File]::ReadAllText((Join-Path $PSScriptRoot $page)) }
$index, $technical, $i18n = 'notes-landing/index.html', 'notes-landing/technical.html', 'notes-landing/kn-i18n.js'
$exeSize = Format-Size $exe

# The version edit also moves the checksums dialog's own "KillerNotes vX" line, because it replaces every match.
$pages[$index] = Edit-SiteFact $pages[$index] 'KillerNotes v[0-9]+\.[0-9]+\.[0-9]+' "KillerNotes $Tag" 'the hero version in index.html'
$pages[$index] = Edit-SiteFact $pages[$index] '(<span class="k">released</span>&nbsp;<span class="v">)[0-9]{4}-[0-9]{2}-[0-9]{2}' "`${1}$releaseDate" 'the released date in index.html'

# The list between the two markers is written whole, so a download that comes or goes never leaves an old row behind.
function Get-SumRow([string]$Path, [string]$Label) {
    $hash = (Get-FileHash $Path -Algorithm SHA256).Hash.ToLower()
    '<div class="sum"><span class="sum-file">' + (Split-Path $Path -Leaf) + '</span><span class="sum-meta">' + $Label + ', ' + (Format-Size $Path) +
        '</span><span class="v hash">' + $hash.Substring(0, 32) + '<br>' + $hash.Substring(32, 32) + '</span></div>'
}
$sumRows = @(
    Get-SumRow $exe 'Windows 10/11 x64'
    Get-SumRow $deb 'Debian, Ubuntu x64'
    Get-SumRow $rpm 'Fedora, openSUSE Leap 16, Tumbleweed x64'
    Get-SumRow $tgz 'Any Linux x64'
    Get-SumRow $appImage 'Any Linux x64, no install'
    Get-SumRow $apk 'Android 10 or newer'
    Get-SumRow $srcZip 'Source code'
) -join "`n"
$pages[$index] = Edit-SiteFact $pages[$index] '(?s)(<!-- sums: release\.ps1 writes this list -->\r?\n).*?(\r?\n<!-- /sums -->)' ('${1}' + $sumRows.Replace('$', '$$') + '${2}') 'the checksums list in index.html'

$pages[$technical] = Edit-SiteFact $pages[$technical] '(<b>single signed exe</b> - about )[0-9.]+ MB' ('${1}' + $exeSize) 'the Distribution size in technical.html'
$pages[$technical] = Edit-SiteFact $pages[$technical] '(Single signed exe \(~)[0-9.]+ MB' ('${1}' + $exeSize) 'the Specs size in technical.html'

# Every translation repeats those two sizes with its own decimal separator. A line the pattern can't read stops the run.
$sizeParts = ($exeSize -replace ' MB$', '') -split '[.,]'
$sizePattern = '(?m)^(\s*"(?:t_dist_p1|t_spec_r19v)":\s*"[^\r\n]*?)[0-9]+([.,])[0-9]+(\s*(?:MB|\u041C\u0411))'
$sizeLines = [regex]::Matches($pages[$i18n], '(?m)^\s*"(?:t_dist_p1|t_spec_r19v)":').Count
$sizeHits = [regex]::Matches($pages[$i18n], $sizePattern).Count
if (-not $sizeLines -or $sizeHits -ne $sizeLines) {
    Fail "kn-i18n.js has $sizeLines translated exe sizes, but only $sizeHits could be read. Update the pattern in release.ps1."
}
$pages[$i18n] = [regex]::Replace($pages[$i18n], $sizePattern, [Text.RegularExpressions.MatchEvaluator]{
    param($m) $m.Groups[1].Value + $sizeParts[0] + $m.Groups[2].Value + $sizeParts[1] + $m.Groups[3].Value
})

foreach ($page in $factFiles -like '*.html') {
    $pages[$page] = Edit-SiteFact $pages[$page] '(id="verEgg"[^>]*>)v[0-9]+\.[0-9]+\.[0-9]+' ('${1}' + $Tag) "the footer version in $page"
}
$commit = Save-ReleaseFacts -Version $Version -Commit $repo.Commit -Pages $pages -DryRun:$DryRun

# ---------------------------------------------------------------------------------------------------------------------
Step 9    # Last stop before publishing
Stop-Rehearsal -Name 'KillerNotes' -Version $Version -Assets $assets -DryRun:$DryRun

# ---------------------------------------------------------------------------------------------------------------------
Step 10    # Pushing the commits and the tag
Publish-Commits -Name 'KillerNotes' -Version $Version -Branch $repo.Branch -Commit $commit

# ---------------------------------------------------------------------------------------------------------------------
Step 11    # Creating the GitHub release
New-GitHubRelease -Name 'KillerNotes' -Version $Version -NotesFile $notesFile -Assets $assets

# ---------------------------------------------------------------------------------------------------------------------
Step 12    # Adding the Linux packages to packages.killertools.net
$publishPackages = Join-Path $packageRepo 'Publish-Release.ps1'
Invoke-AfterRelease -What 'packages.killertools.net' -Retry "& '$publishPackages' -Repo KillerNotes -Tag $Tag -Deb '$deb' -Rpm '$rpm'" -Action {
    & $publishPackages -Repo KillerNotes -Tag $Tag -Deb $deb -Rpm $rpm
}

# ---------------------------------------------------------------------------------------------------------------------
Step 13    # Refreshing thekiller.net
Update-TheKillerSite

# ---------------------------------------------------------------------------------------------------------------------
Step 14    # Submitting to the Microsoft Store
# The Store downloads the installer from killernotes.net/store, which serves it from the GitHub release.
Invoke-AfterRelease -What 'The Microsoft Store submission' -Retry "& '$storeScript' -ProductId $($storeArgs.ProductId) -PackageUrl $($storeArgs.PackageUrl)" -Action {
    & $storeScript @storeArgs
}

# ---------------------------------------------------------------------------------------------------------------------
Step 15    # What is live, and what is left
Show-ReleaseResult -Name 'KillerNotes' -Version $Version -Url "https://github.com/SteveTheKiller/KillerNotes/releases/tag/$Tag" `
    -Live 'WinGet and Chocolatey started by themselves on GitHub. A failure shows on the Actions tab.' `
    -ByHand "Upload the landing page to Cloudflare Pages:  $PSScriptRoot\notes-landing"
