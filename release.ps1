# release.ps1 - KillerNotes release workflow
# Builds, signs (Certum via SimplySign, family convention), tags, and publishes a GitHub release.
# Compatible with Windows PowerShell 5.1 and PowerShell 7.
#
# Usage:
#   .\release.ps1              # full release for the version in the csproj
#   .\release.ps1 -DryRun      # everything except tag push and gh release
#   .\release.ps1 -DryRun -SkipSign    # local test build only - never release unsigned
#
# winget is NOT submitted from here. .github/workflows/winget-release.yml fires on
# "release: published" and runs komac itself, so doing it here too would double-submit.

[CmdletBinding()]
param(
    [switch]$DryRun,
    # SHA1 thumbprint of the code-signing cert (40 hex chars). Preferred over CertName.
    [string]$CertThumbprint = "",
    # Fallback: CN match in the Windows cert store, as in the other Killer release scripts.
    [string]$CertName = "Open Source Developer Stephen Riley",
    [switch]$SkipSign
)

$ErrorActionPreference = 'Stop'
Set-Location -Path $PSScriptRoot

function Fail([string]$Message) {
    Write-Host "ERROR: $Message" -ForegroundColor Red
    exit 1
}

function Step([string]$Message) {
    Write-Host ""
    Write-Host "==> $Message" -ForegroundColor Cyan
}

# Landing-page find/replace that REFUSES to silently do nothing. A plain -replace whose
# pattern no longer matches the markup leaves the text untouched, the "did anything change"
# check then reports the page as already current, and the release ships with a stale fact on
# the site. That is exactly how the exe size on technical.html drifted to 4.5 MB while
# index.html said 4.6. Every site edit goes through here so changed markup fails the release
# instead of quietly skipping.
function Edit-SiteFact {
    param(
        [Parameter(Mandatory)][AllowEmptyString()][string]$Text,
        [Parameter(Mandatory)][string]$Pattern,
        [Parameter(Mandatory)][AllowEmptyString()][string]$Replacement,
        [Parameter(Mandatory)][string]$What
    )
    if ($Text -notmatch $Pattern) {
        Fail "Landing page: could not find $What. The markup changed - update the pattern in release.ps1 (step 7b)."
    }
    return ($Text -replace $Pattern, $Replacement)
}

# Resolve the repo's default branch instead of hardcoding it, so the same script works across
# the Killer family. origin/HEAD is the best hint but it can go stale - it keeps naming a
# branch that was renamed away - so a candidate is only accepted if it still exists on the
# remote. Order: whatever origin/HEAD claims, then main, then master.
function Get-DefaultBranch {
    $remoteHeads = @(git ls-remote --heads origin 2>$null) |
        ForEach-Object { ($_ -split '\s+')[-1] -replace '^refs/heads/', '' }
    if (-not $remoteHeads) { return $null }

    $candidates = @()
    $originHead = git symbolic-ref --quiet refs/remotes/origin/HEAD 2>$null
    if ($originHead) { $candidates += (($originHead -replace '^refs/remotes/origin/', '').Trim()) }
    foreach ($c in @('main', 'master')) { if ($candidates -notcontains $c) { $candidates += $c } }

    foreach ($c in $candidates) {
        if ($c -and $remoteHeads -contains $c) { return $c }
    }
    return $null
}

# --- 1. Read version from the csproj (single source of truth) ---
Step "Reading version from KillerNotes.csproj"
$csproj = Get-Content -Path 'KillerNotes.csproj' -Raw
if ($csproj -notmatch '<Version>([0-9]+\.[0-9]+\.[0-9]+)</Version>') {
    Fail 'No <Version>x.y.z</Version> found in KillerNotes.csproj'
}
$Version = $Matches[1]
$Tag = "v$Version"
Write-Host "Version: $Version (tag $Tag)"

# --- 2. Preflight: clean tree, on the default branch, up to date, tag free ---
Step "Preflight checks"
$defaultBranch = Get-DefaultBranch
if (-not $defaultBranch) { Fail 'Could not determine the default branch from origin' }
Write-Host "Default branch: $defaultBranch"

$branch = (git rev-parse --abbrev-ref HEAD).Trim()
if ($branch -ne $defaultBranch) { Fail "On branch '$branch', expected $defaultBranch" }

$dirty = git status --porcelain
if ($dirty) { Fail "Working tree is not clean. Commit or stash first:`n$($dirty -join "`n")" }

git fetch origin $defaultBranch --quiet
if ($LASTEXITCODE -ne 0) { Fail 'Could not fetch the default branch from origin.' }
$local = (git rev-parse HEAD).Trim()
$remote = (git rev-parse "origin/$defaultBranch").Trim()
if ($local -ne $remote) { Fail "Local $defaultBranch and origin/$defaultBranch differ. Push or pull first." }

$existing = git tag --list $Tag
if ($existing) { Fail "Tag $Tag already exists" }

$remoteTag = git ls-remote --tags origin $Tag
if ($remoteTag) { Fail "Tag $Tag already exists on origin" }

# CHANGELOG must have a dated section for this version
$changelog = Get-Content -Path 'CHANGELOG.md' -Raw
if ($changelog -match [regex]::Escape("## [$Version] - Unreleased")) {
    Fail "CHANGELOG.md section [$Version] is still marked Unreleased"
}
if ($changelog -notmatch [regex]::Escape("## [$Version]")) {
    Fail "CHANGELOG.md has no [$Version] section"
}

# The About card shows <ReleaseDate> beside the version so users can tell how old their
# build is. It is a hand-edited csproj field, so it silently goes stale unless something
# checks it - that something is here. It must equal the date on this version's CHANGELOG
# section, which is the date the release actually goes out.
if ($csproj -notmatch '<ReleaseDate>([0-9]{4}-[0-9]{2}-[0-9]{2})</ReleaseDate>') {
    Fail 'No <ReleaseDate>yyyy-MM-dd</ReleaseDate> found in KillerNotes.csproj'
}
$releaseDate = $Matches[1]
if ($changelog -notmatch ('## \[' + [regex]::Escape($Version) + '\] - ([0-9]{4}-[0-9]{2}-[0-9]{2})')) {
    Fail "CHANGELOG.md section [$Version] has no yyyy-MM-dd date"
}
$changelogDate = $Matches[1]
if ($releaseDate -ne $changelogDate) {
    Fail "csproj <ReleaseDate> is $releaseDate but CHANGELOG [$Version] is dated $changelogDate. Bump the csproj."
}
Write-Host "Release date: $releaseDate"

# Every release also ships the Linux packages and the Android app, so their inputs are checked here,
# before anything is built. The Linux packages read their version from their own csproj, so a mismatch
# would quietly ship the wrong number.
$linuxCsproj = Get-Content -Path 'Linux\KillerNotes.Linux.csproj' -Raw
if ($linuxCsproj -notmatch '<Version>([0-9]+\.[0-9]+\.[0-9]+)</Version>') { Fail 'No <Version> in Linux\KillerNotes.Linux.csproj' }
if ($Matches[1] -ne $Version) { Fail "Linux\KillerNotes.Linux.csproj says $($Matches[1]) but KillerNotes.csproj says $Version" }
if (-not (Get-Command wsl -ErrorAction SilentlyContinue)) { Fail 'WSL is needed to build the Linux packages.' }
# The package repository is published after the release is public, so its login and signing key are
# checked here, where -DryRun sees them, instead of failing after the tag.
try { & (Join-Path (Split-Path $PSScriptRoot -Parent) 'killertools-apt\Test-PublishReady.ps1') }
catch { Fail "packages.killertools.net could not be published: $($_.Exception.Message)" }

$androidKey = if ($env:KILLER_ANDROID_KEY) { $env:KILLER_ANDROID_KEY } else { [Environment]::GetEnvironmentVariable('KILLER_ANDROID_KEY', 'User') }
if (-not $androidKey -or -not (Test-Path $androidKey)) { Fail 'KILLER_ANDROID_KEY has to name the Android signing key file.' }

Write-Host 'Preflight OK'

# The Microsoft Store listing installs the versioned installer the Cloudflare Worker serves from
# the GitHub release. Check the Store credentials and that no submission is in progress now, so a
# problem stops the release before anything is built or published.
$storeScript = Join-Path $PSScriptRoot 'store\Submit-StoreRelease.ps1'
$storeArgs = @{ ProductId = 'XP8JR4WJK03BJP'; PackageUrl = "https://killernotes.net/store/$Version/KillerNotes.exe" }
& $storeScript @storeArgs -PreflightOnly

# --- 3. Vulnerable package scan (required at every release, see csproj) ---
Step "Scanning for vulnerable packages"
dotnet restore -p:NuGetAudit=true -p:NuGetAuditMode=all -warnaserror:NU1900 | Out-Null
if ($LASTEXITCODE -ne 0) { Fail 'Package restore or vulnerability source access failed.' }
$scan = dotnet list package --vulnerable --include-transitive --no-restore --format json --output-version 1 | Out-String
if ($LASTEXITCODE -ne 0) { Fail 'Vulnerability audit failed. A successful audit is required before releasing.' }
Write-Host $scan
try { $audit = $scan | ConvertFrom-Json -ErrorAction Stop }
catch { Fail 'Vulnerability audit did not return valid JSON.' }
if ($audit.version -ne 1 -or $null -eq $audit.projects -or @($audit.projects).Count -eq 0 -or
    $null -eq $audit.sources -or @($audit.sources).Count -eq 0) {
    Fail 'Vulnerability audit returned an incomplete report.'
}
# Diagnostics come back as `problems` (level, text), on the report and on a project.
foreach ($entry in @($audit.problems) + @($audit.projects | ForEach-Object { $_.problems })) {
    if ($null -ne $entry -and $entry.level -in @('error', 'warning')) { Fail 'Vulnerability audit could not verify all package sources.' }
}
foreach ($project in @($audit.projects)) {
    if ([string]::IsNullOrWhiteSpace($project.path)) { Fail 'Vulnerability audit returned an invalid project.' }
    foreach ($framework in @($project.frameworks)) {
        foreach ($package in @($framework.topLevelPackages) + @($framework.transitivePackages)) {
            if ($null -ne $package -and $null -ne $package.vulnerabilities -and @($package.vulnerabilities).Count -gt 0) {
                Fail 'Vulnerable packages found. Resolve before releasing.'
            }
        }
    }
}

# --- 3c. Translations ---
# Every localization must carry the complete English key set. Placeholders have to match too:
# a translation can load perfectly and still throw at runtime when string.Format is handed a
# value the translation dropped or renumbered. Ported from Killendar's release.ps1.
Step "Checking translations"
function Read-StringMap([string]$Path) {
    [xml]$document = Get-Content -Path $Path -Raw
    $map = @{}
    foreach ($node in $document.ResourceDictionary.ChildNodes) {
        if ($node.NodeType -ne [System.Xml.XmlNodeType]::Element) { continue }
        $key = $node.GetAttribute('Key', 'http://schemas.microsoft.com/winfx/2006/xaml')
        if ($key) { $map[$key] = [string]$node.InnerText }
    }
    return $map
}

$englishStrings = Read-StringMap (Join-Path $PSScriptRoot 'Strings\en-US.xaml')
if ($englishStrings.Count -eq 0) { Fail 'English translation file contains no resource keys' }
foreach ($localeFile in Get-ChildItem (Join-Path $PSScriptRoot 'Strings') -Filter '*.xaml') {
    if ($localeFile.Name -eq 'en-US.xaml') { continue }
    $localized = Read-StringMap $localeFile.FullName
    $missing = @($englishStrings.Keys | Where-Object { -not $localized.ContainsKey($_) })
    $extra = @($localized.Keys | Where-Object { -not $englishStrings.ContainsKey($_) })
    $empty = @($localized.Keys | Where-Object { [string]::IsNullOrWhiteSpace($localized[$_]) })
    $placeholderMismatch = @()
    foreach ($key in $englishStrings.Keys) {
        if (-not $localized.ContainsKey($key)) { continue }
        $englishPlaceholders = @([regex]::Matches($englishStrings[$key], '\{\d+(?::[^}]*)?\}') |
            ForEach-Object Value | Sort-Object)
        $localizedPlaceholders = @([regex]::Matches($localized[$key], '\{\d+(?::[^}]*)?\}') |
            ForEach-Object Value | Sort-Object)
        if ([string]::Join('|', $englishPlaceholders) -ne
            [string]::Join('|', $localizedPlaceholders)) {
            $placeholderMismatch += $key
        }
    }
    if ($missing.Count -or $extra.Count -or $empty.Count -or $placeholderMismatch.Count) {
        Fail "$($localeFile.Name) is incomplete: missing=$($missing.Count), extra=$($extra.Count), empty=$($empty.Count), placeholder mismatches=$($placeholderMismatch.Count)"
    }
}
Write-Host "Translations OK: $($englishStrings.Count) keys across $((Get-ChildItem (Join-Path $PSScriptRoot 'Strings') -Filter '*.xaml').Count) languages"

# --- 3d. Punctuation ---
# No en dashes or em dashes anywhere, including app and website translations.
# Rewrite sentences with words, commas, periods, colons, or parentheses.
# The clean-tree preflight guarantees every candidate file is tracked.
Step "Checking punctuation"
$dashMatches = @(git grep -n -I -P '[\x{2013}\x{2014}]' -- . 2>$null)
if ($dashMatches.Count) {
    # Keep diagnostics readable even when the terminal cannot display a translation.
    $dashLocations = $dashMatches | ForEach-Object { ($_ -split ':', 3)[0..1] -join ':' }
    Write-Host ($dashLocations -join "`n")
    Fail "En/em dashes found in $($dashMatches.Count) place(s). Rewrite the punctuation."
}
Write-Host 'Punctuation OK'

# --- 4. Clean Release build ---
Step "Building Release"
if (Test-Path 'bin\Release') { Remove-Item 'bin\Release' -Recurse -Force }
dotnet build -c Release
if ($LASTEXITCODE -ne 0) { Fail 'Build failed' }

$outDir = 'bin\Release\net48'
$exe = Join-Path $outDir 'KillerNotes.exe'
if (-not (Test-Path $exe)) { Fail "Expected output not found: $exe" }

# Sanity check: built file version matches the csproj version
$fileVersion = (Get-Item $exe).VersionInfo.FileVersion
Write-Host "Built KillerNotes.exe FileVersion $fileVersion"
if ($fileVersion -notlike "$Version*") {
    Fail "Built FileVersion $fileVersion does not match csproj version $Version"
}

# --- 5. Single-exe check ---
# Costura embeds every managed dependency and SqlCipherBootstrap carries the native, so the
# exe alone is the release asset (the site links to releases/latest/download/KillerNotes.exe).
# NOTE: this is the PRE-signature size, used only for the Costura sanity check. The figure
# published on the landing page is recomputed after signing (step 7b), because Authenticode
# adds ~10KB and the site would otherwise advertise a size the downloaded file does not have.
Step "Verifying single-exe packaging"
$exeSize = (Get-Item $exe).Length
$unsignedMB = '{0:N1} MB' -f ($exeSize / 1MB)
if ($exeSize -lt 3MB) {
    Fail "KillerNotes.exe is only $unsignedMB - Costura does not appear to have embedded the dependencies. Check Fody/FodyWeavers.xml."
}
Write-Host "KillerNotes.exe is $unsignedMB (unsigned)"

# --- 6. Sign (Certum via SimplySign, same flow as the other Killer release scripts) ---
if ($SkipSign) {
    # A local test build only: everything past the dry run stop publishes.
    if (-not $DryRun) { Fail '-SkipSign needs -DryRun: an unsigned build must never be tagged or published' }
    Write-Host ""
    Write-Host 'SkipSign: KillerNotes.exe will be UNSIGNED - do not release this build' -ForegroundColor Red
} else {
    Step "Signing KillerNotes.exe"
    $ssProc = Get-Process -Name 'SimplySignDesktop' -ErrorAction SilentlyContinue
    if (-not $ssProc) {
        Write-Warning 'SimplySign Desktop does not appear to be running.'
        Write-Host 'Start it and wait for Connected, then press Enter to continue (Ctrl+C aborts).'
        $null = Read-Host
    }

    # PATH first (covers shells where ProgramFiles(x86) is not in the environment), then the SDK kit dir.
    $signtool = (Get-Command signtool -ErrorAction SilentlyContinue).Source
    if (-not $signtool) {
        $kitBase = "${env:ProgramFiles(x86)}\Windows Kits\10\bin"
        if (-not (Test-Path $kitBase)) { $kitBase = 'C:\Program Files (x86)\Windows Kits\10\bin' }
        if (Test-Path $kitBase) {
            $signtool = Get-ChildItem "$kitBase\*\x64\signtool.exe" -Recurse -ErrorAction SilentlyContinue |
                        Sort-Object FullName -Descending | Select-Object -First 1 -ExpandProperty FullName
        }
    }
    if (-not $signtool) { Fail 'signtool.exe not found. Install the Windows SDK.' }
    Write-Host "signtool: $signtool"

    $certArgs = if ($CertThumbprint) { @('/sha1', $CertThumbprint) } else { @('/n', $CertName) }

    # TSA endpoints - tried in order; first success wins.
    $tsaList = @(
        'http://timestamp.digicert.com',
        'http://timestamp.sectigo.com',
        'http://ts.ssl.com'
    )
    $signedOk = $false
    foreach ($tsa in $tsaList) {
        Write-Host "Trying TSA: $tsa"
        & $signtool sign /fd sha256 /tr $tsa /td sha256 @certArgs /d 'KillerNotes' /du 'https://killernotes.net' /v $exe
        if ($LASTEXITCODE -eq 0) { $signedOk = $true; break }
        Write-Warning "TSA $tsa failed (exit $LASTEXITCODE). Trying next..."
        Start-Sleep -Seconds 3
    }
    if (-not $signedOk) { Fail 'Signing failed on all TSA endpoints. Is SimplySign Desktop connected?' }

    # Post-sign gate: abort if the chain does not validate to a trusted root.
    & $signtool verify /pa /v $exe
    if ($LASTEXITCODE -ne 0) { Fail 'signtool verify FAILED - the signed exe does not pass trust validation. DO NOT RELEASE.' }
    Write-Host 'Signed, timestamped, and chain-verified' -ForegroundColor Green
}

# --- 7. Source bundle (GPL3 family convention, same as the other Killer apps) ---
# Preflight guarantees a clean tree in sync with origin, so tracked files == the tagged source.
Step "Bundling source"
$srcZip = Join-Path $outDir "KillerNotes-$Version-src.zip"
if (Test-Path $srcZip) { Remove-Item $srcZip -Force }
$staging = Join-Path $env:TEMP "KillerNotes-src-$Version"
if (Test-Path $staging) { Remove-Item $staging -Recurse -Force }
New-Item -ItemType Directory -Force -Path $staging | Out-Null
# The landing site is a separate deployable, not app source - and a release's own exe
# hash can never live correctly inside the source it is built from (it is circular).
# Exclude the site so the bundle is buildable-app-only and never carries stale site info.
$srcFiles = @(git ls-files) | Where-Object { $_ -notlike 'notes-landing/*' }
if ($srcFiles.Count -eq 0) { Fail 'git ls-files returned no tracked files' }
foreach ($f in $srcFiles) {
    # Tracked but deleted on disk (removed without git rm): skip, do not abort the bundle.
    if (-not (Test-Path $f)) { Write-Warning "Skipping tracked file missing on disk: $f"; continue }
    $dst = Join-Path $staging $f
    $parent = Split-Path $dst -Parent
    if (-not (Test-Path $parent)) { New-Item -ItemType Directory -Force -Path $parent | Out-Null }
    Copy-Item $f $dst -Force
}
Compress-Archive -Path (Join-Path $staging '*') -DestinationPath $srcZip -Force
Remove-Item $staging -Recurse -Force
$srcZipMB = '{0:N1} MB' -f ((Get-Item $srcZip).Length / 1MB)
Write-Host "Source bundle: $srcZip ($srcZipMB)"

# --- 7a2. LGPL source for the bundled LAME encoder ---
# libmp3lame.dll is embedded in the exe, and LGPL-2.1 obliges us to offer the matching source
# WHEREVER THE BINARY IS DISTRIBUTED. What people download is the exe, not the repo, so the
# tarball ships as its own release asset rather than only living in the source bundle - nobody
# should have to unpack the whole source zip to exercise that right.
# libFLAC is BSD-3-Clause and carries no such obligation.
Step "Staging LGPL source (LAME)"
$lameSrc = Get-ChildItem (Join-Path $PSScriptRoot 'third_party\audio') -Filter 'lame-*.tar.gz' -ErrorAction SilentlyContinue |
           Select-Object -First 1
if ($lameSrc) {
    $lameAsset = Join-Path $outDir $lameSrc.Name
    Copy-Item $lameSrc.FullName $lameAsset -Force
    Write-Host "LGPL source asset: $($lameSrc.Name)"
} elseif (Test-Path (Join-Path $PSScriptRoot 'third_party\audio\libmp3lame.dll')) {
    # Shipping the binary without its source is the one state that is not allowed.
    Fail 'libmp3lame.dll is bundled but no lame-*.tar.gz is present in third_party\audio - LGPL requires the matching source to be offered alongside the binary.'
} else {
    Write-Host 'No LAME binary bundled - skipping LGPL source asset'
}

# --- 7b. Checksums (SHA256SUMS.txt) ---
# The in-app updater (Services/UpdateService.cs) downloads this asset next to the exe and
# verifies the download against it; WITHOUT it the "Update" button falls back to just opening
# the releases page. Line format is "<filename>  <sha256>" - the updater matches the line that
# starts with KillerNotes.exe and takes the LAST whitespace token as the hash.
# The Linux packages and the Android app are built and checked before any release fact is written,
# because the landing page and SHA256SUMS.txt list them. Their names carry no version so the site's
# links never go stale.
Step "Building the Linux packages"
try { & (Join-Path $PSScriptRoot 'build\package-linux.ps1') -Version $Version -OutputDir $outDir }
catch { Fail $_.Exception.Message }
$deb = Join-Path $outDir 'KillerNotes-linux-amd64.deb'
$rpm = Join-Path $outDir 'KillerNotes-linux-x86_64.rpm'
$tgz = Join-Path $outDir 'KillerNotes-linux-x86_64.tar.gz'
$appImage = Join-Path $outDir 'KillerNotes-x86_64.AppImage'
foreach ($f in $deb, $rpm, $tgz, $appImage) { if (-not (Test-Path $f)) { Fail "Linux package not produced: $f" } }
$debMB = '{0:N1} MB' -f ((Get-Item $deb).Length / 1MB)
$rpmMB = '{0:N1} MB' -f ((Get-Item $rpm).Length / 1MB)
$tgzMB = '{0:N1} MB' -f ((Get-Item $tgz).Length / 1MB)
$appImageMB = '{0:N1} MB' -f ((Get-Item $appImage).Length / 1MB)

Step "Building the Android app"
try { & (Join-Path $PSScriptRoot 'build\package-android.ps1') -Version $Version -OutputDir $outDir }
catch { Fail $_.Exception.Message }
$apk = Join-Path $outDir 'KillerNotes.apk'
if (-not (Test-Path $apk)) { Fail "Android app not produced: $apk" }
$apkMB = '{0:N1} MB' -f ((Get-Item $apk).Length / 1MB)

Step "Writing SHA256SUMS.txt"
# Size and hash both come from the exe in its FINAL, signed state - this is the file people
# actually download, so it is what the landing page must describe.
$exeMB = '{0:N1} MB' -f ((Get-Item $exe).Length / 1MB)
Write-Host "Signed KillerNotes.exe is $exeMB"
$sumsFile = Join-Path $outDir 'SHA256SUMS.txt'
$sumsAssets = @($exe, $deb, $rpm, $tgz, $appImage, $apk, $srcZip)
if ($lameAsset) { $sumsAssets += $lameAsset }
$sumsLines = foreach ($asset in $sumsAssets) {
    $hash = (Get-FileHash $asset -Algorithm SHA256).Hash.ToLower()
    '{0}  {1}' -f (Split-Path $asset -Leaf), $hash
}
# A Linux AppImage update takes only a signed list that names the release it is offered, so an older signed list can't
# take an app back a version (KillerUI Linux/Kit/LinuxUpdateRules.cs SignedReleaseIsNewer).
$sumsLines = @("Version  $Version") + @($sumsLines)
Set-Content -Path $sumsFile -Encoding ascii -Value ($sumsLines -join "`r`n")
Write-Host ($sumsLines -join "`n")

# Sign SHA256SUMS.txt with the package key, the one that signs packages.killertools.net. A Linux AppImage update takes
# only a binary detached signature with SHA-512 (KillerUI Linux/Kit/ReleaseSignature.cs), so there is no --armor and the
# digest is named. The passphrase is the generic Credential Manager entry KillerTools.PackageSigningPassphrase and reaches
# WSL's gpg on stdin, never on a command line or in the environment. The helpers are copied from KillerPDF's release.ps1.
$packageKey = '4E56189FB92F45E209477D2434EB09426BAF83A0'
function ConvertTo-WslPath([string]$Path) {
    $full = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Path)
    '/mnt/' + $full.Substring(0, 1).ToLowerInvariant() + $full.Substring(2).Replace('\', '/')
}
# A good signature from any key in WSL's keyring is not enough: gpg's VALIDSIG line ends with the signing key's primary
# fingerprint, and that has to be the package key's.
function Assert-PackageSignature([string]$Signature, [string]$Data, [string]$Key, [string]$Failure) {
    $ErrorActionPreference = 'Continue'    # Windows PowerShell 5.1 would stop on gpg's normal stderr text
    $status = & wsl.exe --exec gpg --batch --status-fd 1 --verify (ConvertTo-WslPath $Signature) (ConvertTo-WslPath $Data) 2> $null
    $verified = $LASTEXITCODE -eq 0
    $signer = @($status | Where-Object { $_ -match '^\[GNUPG:\] VALIDSIG ' } | ForEach-Object { ($_ -split ' ')[-1] })
    if (-not $verified -or $signer.Count -ne 1 -or $signer[0] -ne $Key) { throw $Failure }
}
if (-not ('KillerTools.PackageSecret' -as [type])) {
    Add-Type -Namespace KillerTools -Name PackageSecret -MemberDefinition @'
[System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential, CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
private struct CREDENTIAL
{
    public int Flags; public int Type; public System.IntPtr TargetName; public System.IntPtr Comment;
    public long LastWritten; public int CredentialBlobSize; public System.IntPtr CredentialBlob;
    public int Persist; public int AttributeCount; public System.IntPtr Attributes;
    public System.IntPtr TargetAlias; public System.IntPtr UserName;
}
[System.Runtime.InteropServices.DllImport("advapi32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode, SetLastError = true)]
private static extern bool CredReadW(string target, int type, int flags, out System.IntPtr credential);
[System.Runtime.InteropServices.DllImport("advapi32.dll")]
private static extern void CredFree(System.IntPtr credential);
public static string Read(string target)
{
    System.IntPtr handle;
    if (!CredReadW(target, 1, 0, out handle)) return null;
    try
    {
        var credential = (CREDENTIAL)System.Runtime.InteropServices.Marshal.PtrToStructure(handle, typeof(CREDENTIAL));
        var bytes = new byte[credential.CredentialBlobSize];
        System.Runtime.InteropServices.Marshal.Copy(credential.CredentialBlob, bytes, 0, bytes.Length);
        return System.Text.Encoding.Unicode.GetString(bytes);
    }
    finally { CredFree(handle); }
}
'@
}
$sigFile = "$sumsFile.sig"
if ($SkipSign) {
    Remove-Item -LiteralPath $sigFile -ErrorAction SilentlyContinue
    Write-Host "-SkipSign: SHA256SUMS.txt is not signed with the package key." -ForegroundColor Yellow
} else {
    $passphrase = [KillerTools.PackageSecret]::Read('KillerTools.PackageSigningPassphrase')
    if (-not $passphrase) { throw 'The package key''s passphrase is not in Credential Manager as KillerTools.PackageSigningPassphrase.' }
    Remove-Item -LiteralPath $sigFile -ErrorAction SilentlyContinue
    try {
        $passphrase | & wsl.exe --exec gpg --batch --yes --pinentry-mode loopback --passphrase-fd 0 --digest-algo SHA512 `
            --local-user $packageKey --detach-sign --output (ConvertTo-WslPath $sigFile) (ConvertTo-WslPath $sumsFile)
    } finally { $passphrase = $null }
    if ($LASTEXITCODE -ne 0 -or -not (Test-Path $sigFile)) { throw 'Signing SHA256SUMS.txt with the package key failed.' }
    Assert-PackageSignature $sigFile $sumsFile $packageKey 'The new SHA256SUMS.txt.sig is not the package key''s signature.'
    Write-Host "SHA256SUMS.txt signed with the package key: $sigFile" -ForegroundColor Green
}
# A -SkipSign build has no signature, so it must not be named in the upload.
$sumsFiles = @(@($sumsFile, $sigFile) | Where-Object { Test-Path -LiteralPath $_ })

# --- 7b. Landing page release info (notes-landing) ---
# The hero block (version, released date), the checksums dialog and the verEgg footer on
# every page carry release facts the script already knows, so they are rewritten
# here and committed BEFORE the tag - the tag always matches the live site data.
# ReadAllText/WriteAllText keep the files BOM-less UTF-8 (PS 5.1 Set-Content -Encoding UTF8 adds a BOM).
Step "Updating notes-landing release info"
if ($DryRun) {
    Write-Host "DryRun: would update notes-landing to v$Version and commit"
} else {
    $exeHash    = (Get-FileHash $exe -Algorithm SHA256).Hash.ToLower()
    # $releaseDate is the csproj date preflight proved equal to the changelog, so the site matches
    # the About card and the changelog even when the release runs on a later day.
    $siteDir    = Join-Path (Get-Location).Path 'notes-landing'
    $indexPath  = Join-Path $siteDir 'index.html'
    $indexRaw   = [System.IO.File]::ReadAllText($indexPath)
    $indexNew   = Edit-SiteFact $indexRaw 'KillerNotes v[0-9]+\.[0-9]+\.[0-9]+' "KillerNotes v$Version" 'the hero version'
    $indexNew   = Edit-SiteFact $indexNew '(<span class="k">released</span>&nbsp;<span class="v">)[0-9]{4}-[0-9]{2}-[0-9]{2}' ('${1}' + $releaseDate) 'the hero released date'
    # The checksums dialog lists every download. The block between its two markers is rewritten
    # whole, so a file added or dropped here never leaves a stale row behind. The hero version edit
    # above also moves the dialog's "KillerNotes vX" line, since it replaces every match.
    $sumRow = {
        param([string]$Path, [string]$Label, [string]$Size)
        $h = (Get-FileHash $Path -Algorithm SHA256).Hash.ToLower()
        '<div class="sum"><span class="sum-file">' + (Split-Path $Path -Leaf) + '</span><span class="sum-meta">' + $Label + ', ' + $Size +
            '</span><span class="v hash">' + $h.Substring(0, 32) + '<br>' + $h.Substring(32, 32) + '</span></div>'
    }
    $sumRows = @(
        (& $sumRow $exe 'Windows 10/11 x64' $exeMB),
        (& $sumRow $deb 'Debian, Ubuntu x64' $debMB),
        (& $sumRow $rpm 'Fedora, openSUSE Leap 16, Tumbleweed x64' $rpmMB),
        (& $sumRow $tgz 'Any Linux x64' $tgzMB),
        (& $sumRow $appImage 'Any Linux x64, no install' $appImageMB),
        (& $sumRow $apk 'Android 10 or newer' $apkMB),
        (& $sumRow $srcZip 'Source code' $srcZipMB)
    ) -join "`n"
    $indexNew   = Edit-SiteFact $indexNew '(?s)(<!-- sums: release\.ps1 writes this list -->\r?\n).*?(\r?\n<!-- /sums -->)' ('${1}' + $sumRows.Replace('$', '$$') + '${2}') 'the checksums list'
    if ($indexNew -ne $indexRaw) { [System.IO.File]::WriteAllText($indexPath, $indexNew) }

    # technical.html states the exe size twice in prose (the Distribution paragraph and the
    # Specs table). Those are the only release facts outside index.html's hero block, and
    # they drifted from it before this ran here - index said 4.6 MB while both of these
    # still said 4.5.
    $techPath = Join-Path $siteDir 'technical.html'
    $techRaw  = [System.IO.File]::ReadAllText($techPath)
    $techNew  = Edit-SiteFact $techRaw '(<b>single signed exe</b> - about )[0-9.]+ MB' ('${1}' + $exeMB) 'the Distribution paragraph size'
    $techNew  = Edit-SiteFact $techNew '(Single signed exe \(~)[0-9.]+ MB'            ('${1}' + $exeMB) 'the Specs table size'
    if ($techNew -ne $techRaw) { [System.IO.File]::WriteAllText($techPath, $techNew) }

    # kn-i18n.js repeats both of those size statements in every translation. Only the English
    # HTML used to be rewritten here, so all eighteen translations still said 8.2 to 9.0 MB
    # while English said 9.4. Every translated definition is updated, each locale keeps its
    # own decimal separator, and a line the pattern cannot read stops the release.
    $i18nPath  = Join-Path $siteDir 'kn-i18n.js'
    $i18nRaw   = [System.IO.File]::ReadAllText($i18nPath)
    $sizeParts = ($exeMB -replace ' MB$', '') -split '[.,]'
    $sizeRegex = '(?m)^(\s*"(?:t_dist_p1|t_spec_r19v)":\s*"[^\r\n]*?)[0-9]+([.,])[0-9]+(\s*(?:MB|\u041C\u0411))'
    $sizeLines = [regex]::Matches($i18nRaw, '(?m)^\s*"(?:t_dist_p1|t_spec_r19v)":').Count
    $sizeHits  = [regex]::Matches($i18nRaw, $sizeRegex).Count
    if ($sizeLines -eq 0 -or $sizeHits -ne $sizeLines) {
        Fail "Landing page: kn-i18n.js has $sizeLines translated exe size lines but only $sizeHits matched. Update the pattern in release.ps1 (step 7b)."
    }
    $i18nNew = [regex]::Replace($i18nRaw, $sizeRegex, [System.Text.RegularExpressions.MatchEvaluator]{
        param($m) $m.Groups[1].Value + $sizeParts[0] + $m.Groups[2].Value + $sizeParts[1] + $m.Groups[3].Value
    })
    if ($i18nNew -ne $i18nRaw) { [System.IO.File]::WriteAllText($i18nPath, $i18nNew) }

    foreach ($page in 'index.html', 'about.html', 'help.html', 'technical.html') {
        $p   = Join-Path $siteDir $page
        $raw = [System.IO.File]::ReadAllText($p)
        $new = Edit-SiteFact $raw '(id="verEgg"[^>]*>)v[0-9]+\.[0-9]+\.[0-9]+' ('${1}' + "v$Version") "the verEgg footer version in $page"
        if ($new -ne $raw) { [System.IO.File]::WriteAllText($p, $new) }
    }
    $siteDirty = git status --porcelain notes-landing
    if ($siteDirty) {
        $siteCommitFiles = @('index.html', 'about.html', 'help.html', 'technical.html', 'kn-i18n.js') |
            ForEach-Object { Join-Path $siteDir $_ }
        git add -- @siteCommitFiles
        if ($LASTEXITCODE -ne 0) { Fail 'Could not stage the landing page release info' }
        git commit --only @siteCommitFiles -m "v${Version} - docs: update landing release info" --quiet
        if ($LASTEXITCODE -ne 0) { Fail 'Could not commit the landing page release info' }
        git push origin $defaultBranch --quiet
        if ($LASTEXITCODE -ne 0) { Fail 'Landing page commit failed to push' }
        Write-Host "notes-landing updated to v$Version and pushed"
    } else {
        Write-Host 'notes-landing already current'
    }
}

# --- 8. Release notes from CHANGELOG section ---
Step "Extracting release notes from CHANGELOG.md"
$lines = Get-Content -Path 'CHANGELOG.md' -Encoding UTF8
$notes = New-Object System.Collections.Generic.List[string]
$inSection = $false
foreach ($line in $lines) {
    if ($line -match "^## \[$([regex]::Escape($Version))\]") { $inSection = $true; continue }
    if ($inSection -and $line -match '^## \[') { break }
    if ($inSection) { $notes.Add($line) }
}
if ($notes.Count -eq 0) { Fail "Could not extract [$Version] notes from CHANGELOG.md" }
$notesFile = Join-Path $env:TEMP "KillerNotes-$Version-notes.md"
# Written license offer, alongside the tarball asset itself. LGPL-2.1 wants the source OFFERED,
# not merely present, so the notes have to say it is there and what it is for.
if ($lameSrc) {
    $notes.Add('')
    $notes.Add('---')
    $notes.Add('')
    $notes.Add("KillerNotes embeds the LAME MP3 encoder (libmp3lame, LGPL-2.1) for exporting recordings. Its complete corresponding source is attached to this release as ``$($lameSrc.Name)``, and also lives in ``third_party/audio/`` in the tagged source. Build instructions are in ``third_party/audio/README.md``.")
}
$notes -join "`r`n" | Set-Content -Path $notesFile -Encoding UTF8
Write-Host "Notes written to $notesFile ($($notes.Count) lines)"

if ($DryRun) {
    Step "DryRun: stopping before tag and release"
    Write-Host "Would create tag $Tag, push it, and publish release with KillerNotes.exe ($exeMB), the Linux .deb ($debMB), .rpm ($rpmMB), .tar.gz ($tgzMB) and AppImage ($appImageMB), KillerNotes.apk ($apkMB), $(Split-Path $srcZip -Leaf) ($srcZipMB), and $(($sumsFiles | Split-Path -Leaf) -join ' and ')"
    exit 0
}

# --- 9. Tag and push ---
Step "Tagging $Tag"
git tag -a $Tag -m "KillerNotes $Tag"
if ($LASTEXITCODE -ne 0) { Fail 'Tag creation failed. Nothing was pushed or published.' }
git push origin $Tag
if ($LASTEXITCODE -ne 0) { Fail 'Tag push failed' }

# --- 10. GitHub release ---
Step "Creating GitHub release"
$releaseAssets = @($exe, $deb, $rpm, $tgz, $appImage, $apk, $srcZip) + $sumsFiles
if ($lameAsset) { $releaseAssets += $lameAsset }   # LGPL source for the bundled LAME encoder
gh release create $Tag @releaseAssets --title "KillerNotes $Tag" --notes-file $notesFile --verify-tag
if ($LASTEXITCODE -ne 0) { Fail 'gh release create failed' }

Step "Publishing the Linux packages to packages.killertools.net"
# The shared Killer Tools package repository. The release is already public, so a failure here is
# reported with the retry command instead of failing the release.
$packageRepo = Join-Path (Split-Path $PSScriptRoot -Parent) 'killertools-apt\Publish-Release.ps1'
try { & $packageRepo -Repo KillerNotes -Tag $Tag -Deb $deb -Rpm $rpm }
catch {
    Write-Host "WARNING: packages.killertools.net was not updated: $($_.Exception.Message)" -ForegroundColor Yellow
    Write-Host "Retry only this step with: & '$packageRepo' -Repo KillerNotes -Tag $Tag -Deb '$deb' -Rpm '$rpm'" -ForegroundColor Yellow
}

Step "Refreshing thekiller.net software page"
gh workflow run deploy.yml --repo SteveTheKiller/thekiller-site
if ($LASTEXITCODE -ne 0) {
    Write-Warning 'The release is published, but thekiller.net refresh could not be started. Run: gh workflow run deploy.yml --repo SteveTheKiller/thekiller-site'
}

# Publishing this release is also what fires .github/workflows/winget-release.yml, which
# submits to winget-pkgs via komac. Do NOT add a komac call here - it would double-submit.
# That workflow uses `komac update`, which only works once the package already exists in
# winget-pkgs; the very first submission has to be `komac new` by hand (see the workflow).
#
# This script used to submit here, and it failed silently: komac's exit code only produced a
# Write-Warning, so seven releases (1.1.0 through 1.1.6) never reached winget and it sat on
# 1.0.1 unnoticed. As a workflow the failure is a red X on the Actions tab instead, and it can
# be retried with workflow_dispatch without cutting a new release.

Step "Submitting $Tag to the Microsoft Store"
# The GitHub release is already published, so a Store failure is reported with the exact retry
# command rather than failing the release.
try { & $storeScript @storeArgs }
catch {
    Write-Host "WARNING: The Microsoft Store submission did not finish: $($_.Exception.Message)" -ForegroundColor Yellow
    Write-Host "Retry only the Store step with:" -ForegroundColor Yellow
    Write-Host "  & '$storeScript' -ProductId $($storeArgs.ProductId) -PackageUrl $($storeArgs.PackageUrl)" -ForegroundColor Yellow
}

Step "Done"
Write-Host "Release $Tag published:"
gh release view $Tag --json url --jq '.url'
Write-Host "  winget: submitted by .github/workflows/winget-release.yml (needs the WINGET_TOKEN secret)" -ForegroundColor Yellow
