$ErrorActionPreference = 'Stop'

$Root = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
$LibraryProject = Join-Path $Root 'AdlpLib/AdlpLib.csproj'
$ServerProject = Join-Path $Root 'ADL.Server/ADL.Server.csproj'
$MigrationsDir = Join-Path $Root 'AdlpLib/Persistence/Migrations'
$Timestamp = Get-Date -Format 'yyyyMMdd-HHmmss'
$BackupDir = Join-Path $Root ".migration-archive/mysql-before-reset-$Timestamp"

function Stop-Reset([string]$Message) {
    Write-Host "ERROR: $Message" -ForegroundColor Red
    exit 1
}

if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) {
    Stop-Reset '.NET SDK was not found.'
}
if (-not (Test-Path $LibraryProject)) {
    Stop-Reset "AdlpLib project was not found: $LibraryProject"
}
if (-not (Test-Path $ServerProject)) {
    Stop-Reset "ADL.Server project was not found: $ServerProject"
}

# Verify that the design-time model is configured for MySQL.
$PreviousProvider = $env:ADLP_DB_PROVIDER
$PreviousConnection = $env:ADLP_CONNECTION_STRING
$env:ADLP_DB_PROVIDER = 'MySQL'
$env:ADLP_CONNECTION_STRING = 'Server=127.0.0.1;Port=3306;Database=ADLSystem;User ID=ef_design_time;Password=NotUsed_12345;GuidFormat=None;'

try {
    $EfInfo = (& dotnet ef --version 2>&1 | Out-String).Trim()
    if ($LASTEXITCODE -ne 0) {
        Stop-Reset 'dotnet-ef is not installed. Run: dotnet tool install --global dotnet-ef --version 10.0.16'
    }
    if ($EfInfo -notmatch '10\.0\.16') {
        Stop-Reset "EF CLI 10.0.16 is required. Detected: $EfInfo"
    }
    Write-Host $EfInfo

    # The previous migrations are moved outside the project, not deleted.
    New-Item -ItemType Directory -Force -Path $BackupDir | Out-Null
    New-Item -ItemType Directory -Force -Path $MigrationsDir | Out-Null

    $OldMigrationFiles = @(Get-ChildItem -LiteralPath $MigrationsDir -Filter '*.cs' -File)
    foreach ($File in $OldMigrationFiles) {
        Move-Item -LiteralPath $File.FullName -Destination $BackupDir
    }

    Write-Host '[1/3] Previous migration files backed up:' -ForegroundColor Cyan
    Write-Host $BackupDir

    Write-Host '[2/3] Scaffolding a clean MySQL InitialCreate migration...' -ForegroundColor Cyan
    & dotnet ef migrations add InitialCreate `
        --project $LibraryProject `
        --startup-project $ServerProject `
        --context AdlpDbContext `
        --output-dir Persistence/Migrations

    if ($LASTEXITCODE -ne 0) {
        throw 'dotnet ef migrations add failed.'
    }

    Write-Host '[3/3] Building ADL.Server...' -ForegroundColor Cyan
    & dotnet build $ServerProject --configuration Release
    if ($LASTEXITCODE -ne 0) {
        throw 'ADL.Server build failed after creating the migration.'
    }

    Write-Host ''
    Write-Host 'MySQL InitialCreate migration was generated and the server build succeeded.' -ForegroundColor Green
    Write-Host "Old migrations remain backed up at: $BackupDir"
    Write-Host 'The design-time connection string was a placeholder. No MySQL connection was opened by this script.'
}
catch {
    Write-Host "ERROR: $($_.Exception.Message)" -ForegroundColor Red
    Write-Host 'Restoring the previous migration files...' -ForegroundColor Yellow

    if (Test-Path $MigrationsDir) {
        Get-ChildItem -LiteralPath $MigrationsDir -Filter '*.cs' -File | Remove-Item -Force
    }
    if (Test-Path $BackupDir) {
        Get-ChildItem -LiteralPath $BackupDir -Filter '*.cs' -File | ForEach-Object {
            Move-Item -LiteralPath $_.FullName -Destination $MigrationsDir -Force
        }
    }

    throw
}
finally {
    if ($null -eq $PreviousProvider) {
        Remove-Item Env:ADLP_DB_PROVIDER -ErrorAction SilentlyContinue
    }
    else {
        $env:ADLP_DB_PROVIDER = $PreviousProvider
    }

    if ($null -eq $PreviousConnection) {
        Remove-Item Env:ADLP_CONNECTION_STRING -ErrorAction SilentlyContinue
    }
    else {
        $env:ADLP_CONNECTION_STRING = $PreviousConnection
    }
}
