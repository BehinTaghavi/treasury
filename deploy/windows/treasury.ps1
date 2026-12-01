# Runs the Treasury system on this Windows PC with Docker Desktop (test server for the product owner).
# Called by the double-click files next to it: "Start Treasury.cmd", "Stop Treasury.cmd", "Reset test data.cmd",
# "Export data.cmd", "Import data.cmd".
#   start  - builds and starts everything, then opens the browser (first time: 10-20 minutes)
#   stop   - stops everything; the test data is kept
#   reset  - deletes all test data (asks first; a copy is saved first)
#   export - saves all test data in one file (e.g. to send it to the reviewer, never through GitHub)
#   import - replaces the test data with the data of such a file (asks first; the data from before is saved first)
# Passwords are generated once and kept in %LOCALAPPDATA%\Treasury\treasury.env, outside the program folder,
# so a newer version can be unpacked anywhere and still finds the same data. The data itself stays in Docker across
# versions; the data folder %LOCALAPPDATA%\Treasury\data holds the automatic backup made at every start (the newest 10),
# exported files and files waiting to be imported (deploy/db-init.sh). Written for Windows PowerShell 5.1.
param([ValidateSet('start', 'stop', 'reset', 'export', 'import')][string]$Action = 'start')

$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath([IO.Path]::Combine($PSScriptRoot, '..', '..'))
$compose = [IO.Path]::Combine($root, 'deploy', 'docker-compose.yml')
$appData = $env:LOCALAPPDATA
if (-not $appData) { $appData = $HOME }   # only for testing on Linux/macOS
$dataDir = [IO.Path]::Combine($appData, 'Treasury')
$envFile = [IO.Path]::Combine($dataDir, 'treasury.env')
$dataFolder = [IO.Path]::Combine($dataDir, 'data')
$apiServices = @('cashflow-api', 'reference-api', 'accounts-api', 'requests-api')
$address = 'http://localhost:8080'

$onWindows = $env:OS -eq 'Windows_NT'
$curl = 'curl'
$nullDevice = '/dev/null'
if ($onWindows) { $curl = 'curl.exe'; $nullDevice = 'NUL' }   # 'curl' alone means Invoke-WebRequest in Windows PowerShell

function Say([string]$text) { Write-Host $text -ForegroundColor Cyan }

function Fail([string]$text) {
    Write-Host ''
    Write-Host $text -ForegroundColor Red
    exit 1
}

function Invoke-Compose([string[]]$arguments) {
    & docker compose -f $compose --env-file $envFile @arguments
    if ($LASTEXITCODE -ne 0) { Fail "Docker reported a problem (see the lines above). Take a screenshot of this window and send it to Claude." }
}

# On a slow or unreliable internet connection a download can break off in the middle of a build.
# Downloaded packages are kept (Docker build cache), so trying again only fetches what is missing.
function Invoke-Build {
    $attempts = 3
    for ($attempt = 1; $attempt -le $attempts; $attempt++) {
        & docker compose -f $compose --env-file $envFile build
        if ($LASTEXITCODE -eq 0) { return }
        if ($attempt -lt $attempts) {
            Write-Host ''
            Say "The build stopped, usually because a download broke off. Trying again (attempt $($attempt + 1) of $attempts); what was already downloaded is kept..."
        }
    }
    Fail "Docker could not build the system after $attempts attempts (see the lines above). Check the internet connection, then take a screenshot of this window and send it to Claude."
}

# A start or update that was interrupted (Docker Desktop restarted, the PC slept) can leave a half-replaced container behind,
# named like "45d15a55486e_treasury-remote-receipts-1", and Docker Desktop on Windows sometimes keeps a removed container's
# name ("treasury-remote-receipts-1") busy after 'docker compose down'. The next start then fails with
# "Conflict. The container name ... is already in use". Containers hold no data (the database is in the 'pgdata' volume),
# so every Treasury container can be removed by name and created again.
function Remove-LeftoverContainers([switch]$All) {
    $ErrorActionPreference = 'Continue'
    $pattern = '^[0-9a-f]{12}_treasury-'
    if ($All) { $pattern = '^([0-9a-f]{12}_)?treasury-' }
    $names = & docker ps -a --format '{{.Names}}' 2> $null | Where-Object { $_ -match $pattern }
    foreach ($name in $names) {
        Say "Removing an old container: $name"
        & docker rm -f $name *> $null
    }
}

# The id in "... is already in use by container "75bb0b38..."": removed by id when its name is no longer listed.
function Remove-ConflictingContainer([string]$output) {
    $ErrorActionPreference = 'Continue'
    foreach ($m in [regex]::Matches($output, 'in use by container \\?"?([0-9a-f]{12,64})')) {
        $id = $m.Groups[1].Value
        Say "Removing the container that holds a Treasury name: $($id.Substring(0, 12))"
        & docker rm -f $id *> $null
    }
}

function Start-Containers {
    # 'Continue' for the whole function: Windows PowerShell 5.1 stops the script when Docker's error output is redirected.
    $ErrorActionPreference = 'Continue'
    Remove-LeftoverContainers
    $attempts = 4
    for ($attempt = 1; $attempt -le $attempts; $attempt++) {
        $lines = New-Object System.Collections.Generic.List[string]
        & docker compose -f $compose --env-file $envFile up -d --remove-orphans 2>&1 | ForEach-Object { $text = "$_"; $lines.Add($text); Write-Host $text }
        $exit = $LASTEXITCODE
        $output = $lines -join "`n"
        if ($exit -eq 0) { return }
        if ($attempt -eq $attempts) { break }
        Write-Host ''
        Say "Starting stopped with a problem. Removing the old containers (your test data is kept) and trying again ($($attempt + 1) of $attempts)..."
        & docker compose -f $compose --env-file $envFile down --remove-orphans *> $null   # no -v: the data volume stays
        Remove-ConflictingContainer $output
        Remove-LeftoverContainers -All
        Start-Sleep -Seconds (5 * $attempt)   # gives Docker Desktop time to release the names
    }
    Fail "Docker reported a problem (see the lines above). Restart Docker Desktop (right-click its whale icon, Restart) and run Start Treasury again; if it happens again, take a screenshot of this window and send it to Claude."
}

# Windows PowerShell 5.1 turns a program's error output into a script-stopping error when it is redirected,
# so the checks below run with 'Continue'.
function Test-Docker {
    $ErrorActionPreference = 'Continue'
    & docker info *> $null
    return ($LASTEXITCODE -eq 0)
}

function Wait-ForDocker {
    if (-not (Get-Command docker -ErrorAction SilentlyContinue)) {
        Fail "Docker Desktop is not installed. Install it first (guide: docs\test-server-windows.md, step 2)."
    }
    if (Test-Docker) { return }

    $desktop = ''
    if ($onWindows) { $desktop = Join-Path $env:ProgramFiles 'Docker\Docker\Docker Desktop.exe' }
    if ($onWindows -and (Test-Path $desktop)) {
        Say 'Starting Docker Desktop...'
        Start-Process $desktop
    }
    Say 'Waiting for Docker to be ready (up to 3 minutes)...'
    for ($i = 0; $i -lt 90; $i++) {
        Start-Sleep -Seconds 2
        if (Test-Docker) { return }
    }
    Fail "Docker is not running. Open Docker Desktop, wait until it says 'Engine running', then try again."
}

function New-Password { return ([guid]::NewGuid().ToString('N') + [guid]::NewGuid().ToString('N').Substring(0, 8)) }

# Every setting the current version needs. A newer version may need more (e.g. a new service's password):
# missing ones are added to the existing file, existing ones are never changed (the database is locked with them).
function Get-RequiredSettings {
    return [ordered]@{
        'POSTGRES_PASSWORD'       = (New-Password)
        'CASHFLOW_DB_PASSWORD'    = (New-Password)
        'REFERENCE_DB_PASSWORD'   = (New-Password)
        'ACCOUNTS_DB_PASSWORD'    = (New-Password)
        'REQUESTS_DB_PASSWORD'    = (New-Password)
        'KEYCLOAK_ADMIN_PASSWORD' = (New-Password)
        'GATEWAY_PORT'            = '8080'
        'GATEWAY_ADDRESS'         = '127.0.0.1'
        # Backups, exports and imports (deploy/db-init.sh). Forward slashes: Docker reads them on every Windows version.
        'TREASURY_DATA_DIR'       = ($dataFolder -replace '\\', '/')
    }
}

function Initialize-Settings {
    $isNew = -not (Test-Path $envFile)
    if ($isNew) {
        New-Item -ItemType Directory -Force -Path $dataDir | Out-Null
        Set-Content -Path $envFile -Value '# Treasury test server settings. Keep this file: the test database is locked with these passwords.' -Encoding ASCII
        Say "Settings created: $envFile"
    }

    $existing = @{}
    foreach ($line in (Get-Content -Path $envFile)) {
        if ($line -match '^\s*([A-Za-z_][A-Za-z0-9_]*)=') { $existing[$Matches[1]] = $true }
    }
    $settings = Get-RequiredSettings
    $added = @()
    foreach ($name in $settings.Keys) {
        if (-not $existing.ContainsKey($name)) {
            Add-Content -Path $envFile -Value "$name=$($settings[$name])" -Encoding ASCII
            $added += $name
        }
    }
    if ($added.Count -gt 0 -and -not $isNew) { Say ('Settings added for this version: ' + ($added -join ', ')) }
}

function Get-Status([string]$url) {
    $ErrorActionPreference = 'Continue'
    $code = & $curl -s -o $nullDevice -w '%{http_code}' --max-time 5 $url 2> $null
    if (-not $code) { return '000' }
    return [string]$code
}

# A ZIP that was only partly extracted (stopped by antivirus or an error) gives an obscure Docker message; say it plainly.
function Test-Download {
    $missing = @('src', 'db', 'frontend', 'deploy') | Where-Object { -not (Test-Path ([IO.Path]::Combine($root, $_))) }
    if ($missing) {
        Fail ("The download was not completely extracted: the folder(s) " + ($missing -join ', ') + " are missing in $root. " +
            "Delete this folder, extract the ZIP again (guide: docs\test-server-windows.md, step 3) and check that 'src' is there.")
    }
}

function Start-Treasury {
    Test-Download
    Wait-ForDocker
    Initialize-Settings
    $stamp = [IO.Path]::Combine($root, 'frontend', 'shell', 'public', 'version.txt')
    if (Test-Path $stamp) {
        $version = (Get-Content -Path $stamp -TotalCount 1).Trim()
        if ($version -and -not $version.StartsWith('$Format')) { Say "Version in this folder: $version (shown at the top of the screen)" }
    }
    Say "Folder: $root"
    $importDir = [IO.Path]::Combine($dataFolder, 'import')
    New-Item -ItemType Directory -Force -Path $importDir | Out-Null
    $importing = @(Get-ChildItem -Path $importDir -Filter '*.dump' -File -ErrorAction SilentlyContinue).Count -gt 0
    Say 'Building and starting the Treasury system. The first time this downloads about 2 GB and takes 10-20 minutes...'
    Invoke-Build
    if ($importing) {
        # The programs wait for the database step (db-init) only when they start, so they are stopped while it imports.
        Say 'A data file is waiting to be imported: it is imported now (your data from before is saved first)...'
        Stop-Apis
    }
    Start-Containers
    Show-DatabaseStep

    Say 'Waiting for the system to answer...'
    $ready = $false
    for ($i = 0; $i -lt 90; $i++) {
        # 404 for an unknown cheque means the program and its database are up.
        if ((Get-Status "$address/api/cashflow/instruments/00000000-0000-0000-0000-000000000000") -eq '404' -and (Get-Status "$address/") -eq '200') {
            $ready = $true
            break
        }
        Start-Sleep -Seconds 2
    }
    if (-not $ready) {
        Invoke-Compose @('ps', '-a')
        Fail "The system did not start in 3 minutes. Take a screenshot of this window and send it to Claude."
    }

    Write-Host ''
    Write-Host "Treasury is running at $address" -ForegroundColor Green
    Write-Host 'Opening the browser. You can close this window; the system keeps running until you use "Stop Treasury".'
    if ($onWindows) { Start-Process "$address/receipts/" }
}

function Stop-Apis {
    $ErrorActionPreference = 'Continue'
    & docker compose -f $compose --env-file $envFile stop @apiServices *> $null
}

# What the database step (deploy/db-init.sh) did at this start: import, or a file it set aside.
function Show-DatabaseStep {
    $ErrorActionPreference = 'Continue'
    $log = & docker compose -f $compose --env-file $envFile logs --no-log-prefix --tail 30 db-init 2> $null
    foreach ($line in $log) {
        if ("$line" -match '^db-init: (importing|.* imported|.* set aside|the data from before|.* could not)') { Say "$line" }
    }
}

function Test-Running {
    $ErrorActionPreference = 'Continue'
    $services = & docker compose -f $compose --env-file $envFile ps --status running --services 2> $null
    return (@($services) -contains 'postgres')
}

# Writes all test data to one file (pg_dump custom format) in the given folder and returns its full path.
function Save-Data([string]$folder, [string]$prefix) {
    New-Item -ItemType Directory -Force -Path $folder | Out-Null
    $name = $prefix + (Get-Date -Format 'yyyy-MM-dd-HHmm') + '.dump'
    # Docker's own messages go to the screen (Out-Host), not into the path this function returns.
    Invoke-Compose @('exec', '-T', 'postgres', 'pg_dump', '-U', 'postgres', '-Fc', '-f', "/tmp/$name", 'treasury') | Out-Host
    # Copied with a name relative to the folder: a Windows path ("C:\...") could be read as a container name.
    Push-Location $folder
    try { Invoke-Compose @('cp', "postgres:/tmp/$name", "./$name") | Out-Host } finally { Pop-Location }
    Invoke-Compose @('exec', '-T', 'postgres', 'rm', '-f', "/tmp/$name") | Out-Host
    $file = [IO.Path]::Combine($folder, $name)
    if (-not (Test-Path $file)) { Fail "The data file was not written to $folder. Take a screenshot of this window and send it to Claude." }
    return $file
}

function Export-Treasury {
    Wait-ForDocker
    Initialize-Settings
    if (-not (Test-Running)) { Fail 'The Treasury system is not running. Double-click "Start Treasury" first, then "Export data" again.' }
    Say 'Saving all test data in one file...'
    $file = Save-Data ([IO.Path]::Combine($dataFolder, 'export')) 'treasury-'
    Write-Host ''
    Write-Host "Saved: $file" -ForegroundColor Green
    Write-Host 'Send this file to the reviewer privately (e-mail, messenger or USB stick), NEVER through GitHub.'
    Write-Host 'On his PC it is imported with "Import data" (Windows) or as described in docs\reviewer-run-guide.fa.md, section 8.'
    if ($onWindows) { Start-Process explorer.exe "/select,`"$file`"" }
}

function Import-Treasury {
    Wait-ForDocker
    Initialize-Settings
    $source = ''
    if ($onWindows) {
        Add-Type -AssemblyName System.Windows.Forms
        $dialog = New-Object System.Windows.Forms.OpenFileDialog
        $dialog.Title = 'Choose the Treasury data file to import'
        $dialog.Filter = 'Treasury data file (*.dump)|*.dump'
        if ($dialog.ShowDialog() -ne [System.Windows.Forms.DialogResult]::OK) { Write-Host 'Nothing was imported.'; return }
        $source = $dialog.FileName
    } else {
        $source = Read-Host 'Path of the Treasury data file (*.dump)'
    }
    if (-not (Test-Path $source)) { Fail "File not found: $source" }
    Write-Host "This replaces ALL test data in this Treasury system with the data in $([IO.Path]::GetFileName($source))." -ForegroundColor Yellow
    Write-Host 'The data from before is saved first in the backups folder.' -ForegroundColor Yellow
    $answer = Read-Host 'Type YES to import'
    if ($answer -cne 'YES') { Write-Host 'Nothing was imported.'; return }
    $importDir = [IO.Path]::Combine($dataFolder, 'import')
    New-Item -ItemType Directory -Force -Path $importDir | Out-Null
    Copy-Item -Path $source -Destination ([IO.Path]::Combine($importDir, [IO.Path]::GetFileName($source))) -Force
    Start-Treasury
}

function Stop-Treasury {
    Wait-ForDocker
    Initialize-Settings
    Say 'Stopping the Treasury system (your test data is kept)...'
    Invoke-Compose @('stop')
    Write-Host 'Stopped.' -ForegroundColor Green
}

function Reset-Treasury {
    Wait-ForDocker
    Initialize-Settings
    Write-Host 'This deletes ALL test data in the Treasury test system (cheques, cheque books, history).' -ForegroundColor Yellow
    $answer = Read-Host 'Type YES to delete everything'
    if ($answer -cne 'YES') {
        Write-Host 'Nothing was deleted.'
        return
    }
    if (Test-Running) {
        # A last copy, kept apart from the automatic backups (those keep only the newest 10): it can be imported again.
        $copy = Save-Data ([IO.Path]::Combine($dataFolder, 'backups')) 'before-reset-'
        Say "A copy of the data was saved first: $copy"
    }
    Invoke-Compose @('down', '-v')
    Write-Host 'All test data deleted. Use "Start Treasury" to start again with an empty system.' -ForegroundColor Green
}

switch ($Action) {
    'start' { Start-Treasury }
    'stop' { Stop-Treasury }
    'reset' { Reset-Treasury }
    'export' { Export-Treasury }
    'import' { Import-Treasury }
}
