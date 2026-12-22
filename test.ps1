# test.ps1 - the test steps that used to run inside release.ps1, and nothing else.
# Run it before release.ps1. Works in Windows PowerShell 5.1 and PowerShell 7.
#
#   .\test.ps1

Set-Location -Path $PSScriptRoot

function Fail([string]$Message) {
    Write-Host ""
    Write-Host "RED: $Message" -ForegroundColor Red
    exit 1
}

function Step([string]$Message) {
    Write-Host ""
    Write-Host "==> $Message" -ForegroundColor Cyan
}

# These files never need the tests again. Anything a test reads must stay out of this list.
$docs = '^(notes-landing|docs)/|^(README|CONTRIBUTING|TRANSLATING)\.md$'
. (Join-Path $PSScriptRoot 'build\docs-only-tests.ps1')
$pass = Start-TestPass $PSScriptRoot $docs
if ($pass.Kept) { exit 0 }

# The test csproj rather than the solution: the app project pulls the vendored SQLCipher and
# audio natives, and a release must not be blocked by an unrelated build of those.
Step "Running Release tests"
dotnet test (Join-Path $PSScriptRoot 'KillerNotes.Tests\KillerNotes.Tests.csproj') -c Release --nologo -v quiet
if ($LASTEXITCODE -ne 0) { Fail 'Release tests failed - fix them before releasing' }

# The CLI source is embedded into the single app exe, but its small console host is also a
# separate project. Restore its dependency graph too, then build and start the host.
Step "Building and starting the CLI host"
dotnet build (Join-Path $PSScriptRoot 'KillerNotes.Cli\KillerNotes.Cli.csproj') -c Release --nologo -v quiet
if ($LASTEXITCODE -ne 0) { Fail 'Release CLI build failed - fix it before releasing' }
$cliExe = Join-Path $PSScriptRoot 'KillerNotes.Cli\bin\Release\net48\KillerNotes.Cli.exe'
& $cliExe --help | Out-Null
if ($LASTEXITCODE -ne 0) { Fail 'Release CLI smoke test failed - fix it before releasing' }

Save-TestPass $pass
Write-Host ""
Write-Host "GREEN: release.ps1 is clear to run." -ForegroundColor Green
exit 0
