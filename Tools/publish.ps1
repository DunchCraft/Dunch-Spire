<#
.SYNOPSIS
  Publishes a new version of Dunch Spire. Nwah Launcher offers it to players as an update.

.DESCRIPTION
  Runs the tests, builds the Windows game, zips it, pushes the project to GitHub and creates a
  release with the zip attached. Close the Unity editor first.

  Everything in the project folder that .gitignore does not exclude is committed and pushed.
  The repository is public.

.EXAMPLE
  .\Tools\publish.ps1 -Notes "Faster card animations."

.EXAMPLE
  .\Tools\publish.ps1 -Version 1.1.0 -Notes "New boss."

.EXAMPLE
  .\Tools\publish.ps1 -PackageOnly
  Tests, builds and zips without committing or publishing anything.
#>
param(
    [string]$Version,
    [string]$Notes = '',
    [switch]$SkipTests,
    [switch]$PackageOnly
)

$ErrorActionPreference = 'Stop'

# These two names are what the launcher's game list points at. Do not change them.
$Repo = 'DunchCraft/Dunch-Spire'
$AssetName = 'DunchSpire-Windows.zip'

$Root = Split-Path $PSScriptRoot -Parent
Set-Location $Root
$Settings = Join-Path $Root 'ProjectSettings\ProjectSettings.asset'
$BuildFolder = Join-Path $Root 'Builds\Windows'
$Zip = Join-Path $Root "Builds\$AssetName"
$Logs = Join-Path $Root 'Logs'
New-Item -ItemType Directory -Force $Logs | Out-Null

function Stop-OnFailure([string]$what) {
    if ($LASTEXITCODE -ne 0) { throw "$what failed (exit code $LASTEXITCODE)." }
}

function Invoke-Unity([string[]]$arguments, [string]$log) {
    $all = @('-batchmode', '-projectPath', "`"$Root`"", '-logFile', "`"$log`"") + $arguments
    $process = Start-Process -FilePath $Unity -ArgumentList $all -PassThru
    $null = $process.Handle    # without this Windows PowerShell loses the exit code
    $process.WaitForExit()
    return $process.ExitCode
}

function Invoke-Tests([string]$platform, [string[]]$extra) {
    Write-Host "Running $platform tests..."
    $results = Join-Path $Logs "publish-$platform.xml"
    if (Test-Path $results) { Remove-Item $results }
    $log = Join-Path $Logs "publish-$platform.log"
    $null = Invoke-Unity (@('-runTests', '-testPlatform', $platform, '-testResults', "`"$results`"") + $extra) $log
    if (-not (Test-Path $results)) { throw "The $platform tests did not run. See $log" }
    $run = ([xml](Get-Content -Raw -Encoding UTF8 $results)).'test-run'
    if ([int]$run.failed -ne 0 -or [int]$run.passed -eq 0) {
        throw "$platform tests: $($run.passed) passed, $($run.failed) failed. See $results"
    }
    Write-Host "  $($run.passed) passed"
}

# ---------------------------------------------------------------- checks

$editorVersion = ((Get-Content ProjectSettings\ProjectVersion.txt) -match '^m_EditorVersion:')[0].Split(' ')[1]
$Unity = "C:\Program Files\Unity\Hub\Editor\$editorVersion\Editor\Unity.exe"
if (-not (Test-Path $Unity)) { throw "Unity $editorVersion was not found at $Unity" }

$lock = Join-Path $Root 'Temp\UnityLockfile'
if (Test-Path $lock) {
    try { [IO.File]::Open($lock, 'Open', 'ReadWrite', 'None').Close() }
    catch { throw 'This project is open in the Unity editor. Close it and run this again.' }
}

$released = @()
if (-not $PackageOnly) {
    if ((git rev-parse --abbrev-ref HEAD) -ne 'main') { throw 'Switch to the main branch first.' }
    git fetch --quiet origin main; Stop-OnFailure 'git fetch'
    git merge-base --is-ancestor origin/main HEAD
    if ($LASTEXITCODE -ne 0) { throw 'GitHub has commits this folder does not have. Run "git pull" first.' }
    $list = gh release list --repo $Repo --limit 100 --json tagName; Stop-OnFailure 'Reading the releases (is "gh auth login" done?)'
    $released = @(($list | Out-String | ConvertFrom-Json) | ForEach-Object { $_.tagName } |
        Where-Object { $_ -match '^v\d+\.\d+\.\d+$' } | ForEach-Object { [version]$_.Substring(1) })
}

# ---------------------------------------------------------------- version

$text = [IO.File]::ReadAllText($Settings)
if ($text -notmatch '(?m)^  bundleVersion: (\d+\.\d+\.\d+)') { throw "No x.y.z bundleVersion in $Settings" }
$current = [version]$Matches[1]
$latest = $released | Sort-Object -Descending | Select-Object -First 1

if ($Version) {
    if ($Version -notmatch '^\d+\.\d+\.\d+$') { throw 'Give the version as three numbers, such as 1.2.0.' }
    $next = [version]$Version
} else {
    $next = $current
    if ($latest -and $next -le $latest) { $next = [version]::new($latest.Major, $latest.Minor, $latest.Build + 1) }
}
if ($latest -and $next -le $latest) { throw "Version $next is not newer than the last release, $latest." }

$text = [regex]::Replace($text, '(?m)^(  bundleVersion: )[^\r\n]*', "`${1}$next")
[IO.File]::WriteAllText($Settings, $text, (New-Object Text.UTF8Encoding $false))
Write-Host "Dunch Spire $next"

# ---------------------------------------------------------------- test, build, zip

if (-not $SkipTests) {
    Invoke-Tests 'EditMode' @()
    Invoke-Tests 'PlayMode' @('-testFilter', 'Spire')
}

Write-Host 'Building the Windows game...'
if (Test-Path $BuildFolder) { Remove-Item -Recurse -Force $BuildFolder }
$buildLog = Join-Path $Logs 'publish-build.log'

# Unity writes the organisation id (an account name) into the game, which does not need it:
# online play goes by the project id. Blank it while building, then put it back.
$utf8 = New-Object Text.UTF8Encoding $false
$idLine = '(?m)^(  organizationId:)[^\r\n]*'
$organisation = if ([IO.File]::ReadAllText($Settings) -match '(?m)^  organizationId: *([^\r\n]*)') { $Matches[1].Trim() } else { '' }
try {
    [IO.File]::WriteAllText($Settings, [regex]::Replace([IO.File]::ReadAllText($Settings), $idLine, '$1 '), $utf8)
    $code = Invoke-Unity @('-executeMethod', 'Spire.EditorTools.SpireBuild.Windows') $buildLog
} finally {
    [IO.File]::WriteAllText($Settings, [regex]::Replace([IO.File]::ReadAllText($Settings), $idLine, "`${1} $organisation"), $utf8)
}
if ($code -ne 0 -or -not (Test-Path (Join-Path $BuildFolder 'DunchSpire.exe'))) { throw "The build failed. See $buildLog" }
if ($organisation) {
    $built = [Text.Encoding]::ASCII.GetString([IO.File]::ReadAllBytes((Join-Path $BuildFolder 'DunchSpire_Data\globalgamemanagers')))
    if ($built.Contains($organisation)) { throw 'The build still contains the Unity organisation id. Nothing was published.' }
}

Write-Host 'Zipping...'
Add-Type -AssemblyName System.IO.Compression, System.IO.Compression.FileSystem
if (Test-Path $Zip) { Remove-Item $Zip }
$archive = [IO.Compression.ZipFile]::Open($Zip, 'Create')
try {
    foreach ($file in Get-ChildItem $BuildFolder -Recurse -File) {
        # forward slashes: the zip must unpack the same way everywhere
        $name = $file.FullName.Substring($BuildFolder.Length + 1).Replace('\', '/')
        if ($name -match '(_BackUpThisFolder_ButDontShipItWithYourGame|_BurstDebugInformation_DoNotShip)/') { continue }
        $null = [IO.Compression.ZipFileExtensions]::CreateEntryFromFile($archive, $file.FullName, $name, 'Optimal')
    }
} finally { $archive.Dispose() }

$size = (Get-Item $Zip).Length
Write-Host ('  {0:N0} MB, {1}' -f ($size / 1MB), $Zip)
if ($size -ge 2GB) { throw 'The zip is over 2 GB, the largest file a GitHub release takes. The game has to get smaller.' }

if ($PackageOnly) { Write-Host 'Packaged only. Nothing was published.'; return }

# ---------------------------------------------------------------- publish

Write-Host 'Pushing the project...'
# The Unity organisation id is an account name. .gitattributes runs this filter so it stays out of the public copy.
git config filter.private-org.clean 'sed ''s/^\(  organizationId:\).*/\1 /'''; Stop-OnFailure 'git config'
git add --all; Stop-OnFailure 'git add'
git diff --cached --quiet
if ($LASTEXITCODE -ne 0) { git commit --quiet -m "Dunch Spire $next"; Stop-OnFailure 'git commit' }
git push --quiet origin main; Stop-OnFailure 'git push'

Write-Host 'Uploading the release (this takes a while)...'
$notesFile = Join-Path $Logs 'publish-notes.md'
if (-not $Notes) { $Notes = "Dunch Spire $next" }
[IO.File]::WriteAllText($notesFile, $Notes, (New-Object Text.UTF8Encoding $false))
# The launcher reads the newest release, so it only goes public once the zip is on it.
gh release create "v$next" $Zip --repo $Repo --target (git rev-parse HEAD) --title "Dunch Spire $next" --notes-file $notesFile --latest
Stop-OnFailure 'Creating the release'

Write-Host "Published $next. Players get it when they press Sync in Nwah Launcher."
