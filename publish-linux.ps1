$ErrorActionPreference = 'Stop'

$Root = Split-Path -Parent $MyInvocation.MyCommand.Path
$ServerProject = Join-Path $Root 'ADL.Server/ADL.Server.csproj'
$DesktopProjects = @(
    @{ Name = 'AdlpdsConfig'; Executable = 'AdlpdsConfig'; Target = 'Configurator' },
    @{ Name = 'AdlpDBConfigurator'; Executable = 'AdlpDBConfigurator'; Target = 'DBConfigurator' }
)
$LinuxServerDir = Join-Path $Root 'LinuxServer'
$OutputDir = if ($args.Count -gt 0) { [System.IO.Path]::GetFullPath($args[0]) } else { Join-Path $Root 'release/ADL-Linux-x64' }
$TempDir = Join-Path $Root '.build-temp/linux-server'
$ContentDir = Join-Path $OutputDir 'Projects/ADL.Server'
$SetupDir = Join-Path $OutputDir 'Setup'
$ZipPath = "$OutputDir.zip"
$LauncherPackageName = 'install-adl'

function Stop-Build([string]$Message) {
    Write-Host "ERROR: $Message" -ForegroundColor Red
    exit 1
}


function New-ReleaseZip {
    param([string]$SourceDirectory, [string]$DestinationZip)

    Add-Type -AssemblyName System.IO.Compression

    if (Test-Path -LiteralPath $DestinationZip) {
        Remove-Item -LiteralPath $DestinationZip -Force
    }

    $packageRoot = (Split-Path -Leaf $SourceDirectory) + '/'

    $zipStream = [System.IO.File]::Open(
        $DestinationZip,
        [System.IO.FileMode]::CreateNew,
        [System.IO.FileAccess]::ReadWrite,
        [System.IO.FileShare]::None
    )

    $archive = [System.IO.Compression.ZipArchive]::new(
        $zipStream,
        [System.IO.Compression.ZipArchiveMode]::Create,
        $true,
        [System.Text.Encoding]::UTF8
    )

    try {
        # Сохраняем пустые каталоги в ZIP.
        $directories = @(
            Get-ChildItem -LiteralPath $SourceDirectory -Directory -Recurse -Force |
            Sort-Object FullName
        )

        foreach ($directory in $directories) {
            $relativePath = $directory.FullName.Substring(
                $SourceDirectory.Length
            ).TrimStart([char[]]@('\', '/'))

            $entry = $archive.CreateEntry(
                $packageRoot + $relativePath.Replace('\', '/') + '/'
            )

            $entry.ExternalAttributes = [System.BitConverter]::ToInt32(
                [System.BitConverter]::GetBytes(
                    [uint32]([long]0x41ED * 65536)
                ), 0
            )
        }

        # Добавляем файлы.
        $files = @(
            Get-ChildItem -LiteralPath $SourceDirectory -File -Recurse -Force |
            Sort-Object FullName
        )

        foreach ($file in $files) {
            $relativePath = $file.FullName.Substring(
                $SourceDirectory.Length
            ).TrimStart([char[]]@('\', '/'))

            $entry = $archive.CreateEntry(
                $packageRoot + $relativePath.Replace('\', '/'),
                [System.IO.Compression.CompressionLevel]::Optimal
            )

            $isExecutable = (
                $relativePath -in @(
                    'ADL.Server',
                    'AdlpdsConfig',
                    'AdlpDBConfigurator',
                    $LauncherPackageName
                ) -or $relativePath -match '^Setup/.*\.sh$'
            )

            $unixMode = if ($isExecutable) { 0x81ED } else { 0x81A4 }

            $entry.ExternalAttributes = [System.BitConverter]::ToInt32(
                [System.BitConverter]::GetBytes(
                    [uint32]([long]$unixMode * 65536)
                ), 0
            )

            $inputStream = [System.IO.File]::OpenRead($file.FullName)
            $entryStream = $entry.Open()

            try {
                $inputStream.CopyTo($entryStream)
            }
            finally {
                $entryStream.Dispose()
                $inputStream.Dispose()
            }
        }
    }
    finally {
        $archive.Dispose()
        $zipStream.Dispose()
    }
}

if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) { Stop-Build '.NET SDK was not found.' }
if (-not (Test-Path -LiteralPath $ServerProject)) { Stop-Build "Project was not found: $ServerProject" }
if (-not (Test-Path -LiteralPath $LinuxServerDir)) { Stop-Build "LinuxServer directory was not found: $LinuxServerDir" }

$LauncherSource = Join-Path $LinuxServerDir 'Launcher/install-adl'
if (-not (Test-Path -LiteralPath $LauncherSource)) { Stop-Build "Native Linux installer launcher was not found: $LauncherSource" }
$LauncherBytes = [System.IO.File]::ReadAllBytes($LauncherSource)
if ($LauncherBytes.Length -lt 4 -or $LauncherBytes[0] -ne 0x7F -or $LauncherBytes[1] -ne 0x45 -or $LauncherBytes[2] -ne 0x4C -or $LauncherBytes[3] -ne 0x46) {
    Stop-Build "Installer launcher is not a Linux ELF executable: $LauncherSource"
}
$SdkVersion = (& dotnet --version).Trim()
if ($LASTEXITCODE -ne 0 -or $SdkVersion -notmatch '^(10|11)\.') { Stop-Build "Required .NET SDK 10 or 11. Detected: $SdkVersion" }

$RequiredLinuxFiles = @(
    $LauncherSource,
    (Join-Path $LinuxServerDir 'Launcher/install-adl.c'),
    (Join-Path $LinuxServerDir 'Scripts/install-adl-gui.sh'),
    (Join-Path $LinuxServerDir 'Scripts/install-adl-gui-root.sh'),
    (Join-Path $LinuxServerDir 'Scripts/install-adl-prerequisites.sh'),
    (Join-Path $LinuxServerDir 'Scripts/install-adl-server.sh'),
    (Join-Path $LinuxServerDir 'Scripts/run-adl-server.sh'),
    (Join-Path $LinuxServerDir 'Scripts/open-adl-server-terminal.sh'),
    (Join-Path $LinuxServerDir 'README.md'),
    (Join-Path $LinuxServerDir 'Documentation/INSTALLATION-GUIDE-RU.md')
)
foreach ($File in $RequiredLinuxFiles) { if (-not (Test-Path -LiteralPath $File)) { Stop-Build "Required Linux file was not found: $File" } }

Write-Host '[1/5] Cleaning previous publication...'
if (Test-Path -LiteralPath $OutputDir) { Remove-Item -LiteralPath $OutputDir -Recurse -Force }
if (Test-Path -LiteralPath $TempDir) { Remove-Item -LiteralPath $TempDir -Recurse -Force }
if (Test-Path -LiteralPath $ZipPath) { Remove-Item -LiteralPath $ZipPath -Force }
New-Item -ItemType Directory -Force -Path $ContentDir, $TempDir, $SetupDir | Out-Null

Write-Host '[2/5] Publishing ADL.Server...'
& dotnet publish $ServerProject --configuration Release --runtime linux-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:DebugType=None -p:DebugSymbols=false --output $TempDir
if ($LASTEXITCODE -ne 0) { Stop-Build 'dotnet publish failed for ADL.Server.' }
$PublishedApp = Join-Path $TempDir 'ADL.Server'
if (-not (Test-Path -LiteralPath $PublishedApp)) { Stop-Build 'Published ADL.Server executable was not found.' }
if (-not (Test-Path -LiteralPath (Join-Path $TempDir 'wwwroot'))) { Stop-Build 'Published wwwroot directory was not found.' }

Get-ChildItem -LiteralPath $TempDir -Force | ForEach-Object { Copy-Item -LiteralPath $_.FullName -Destination $ContentDir -Recurse -Force }
Copy-Item -LiteralPath $PublishedApp -Destination (Join-Path $OutputDir 'ADL.Server') -Force
Remove-Item (Join-Path $ContentDir 'ADL.Server') -Force -ErrorAction SilentlyContinue
$LocalDataDir = Join-Path $ContentDir 'data'
$LocalDatabaseSettings = Join-Path $ContentDir 'database-settings.json'
if (Test-Path -LiteralPath $LocalDataDir) { Remove-Item -LiteralPath $LocalDataDir -Recurse -Force }
if (Test-Path -LiteralPath $LocalDatabaseSettings) { Remove-Item -LiteralPath $LocalDatabaseSettings -Force }
if (-not (Test-Path -LiteralPath (Join-Path $ContentDir 'wwwroot/_content/MudBlazor/MudBlazor.min.css'))) { Stop-Build 'MudBlazor static resource was not found.' }
if (-not (Test-Path -LiteralPath (Join-Path $ContentDir 'appsettings.json'))) { Stop-Build 'Published appsettings.json was not found.' }

Write-Host '[3/5] Publishing desktop configurators...'
foreach ($App in $DesktopProjects) {
    $ProjectFile = Join-Path $Root "$($App.Name)/$($App.Name).csproj"
    $AppTempDir = Join-Path $TempDir $App.Name
    $AppOutputFile = Join-Path $OutputDir $App.Executable
    $LibrariesDir = Join-Path $OutputDir "Projects/$($App.Target)/Libraries"
    if (-not (Test-Path -LiteralPath $ProjectFile)) { Stop-Build "Desktop project was not found: $ProjectFile" }
    New-Item -ItemType Directory -Force -Path $AppTempDir, $LibrariesDir | Out-Null
    & dotnet publish $ProjectFile --configuration Release --runtime linux-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:DebugType=None -p:DebugSymbols=false --output $AppTempDir
    if ($LASTEXITCODE -ne 0) { Stop-Build "dotnet publish failed for $($App.Name)." }
    $AppExecutable = Join-Path $AppTempDir $App.Executable
    if (-not (Test-Path -LiteralPath $AppExecutable)) { Stop-Build "Published executable was not found: $AppExecutable" }
    Copy-Item -LiteralPath $AppExecutable -Destination $AppOutputFile -Force
    Get-ChildItem -LiteralPath $AppTempDir -Force | Where-Object { $_.Name -ne $App.Executable } | ForEach-Object {
        Copy-Item -LiteralPath $_.FullName -Destination $LibrariesDir -Recurse -Force
    }
    if ($App.Target -eq 'Configurator') {
        New-Item -ItemType Directory -Force -Path (Join-Path $OutputDir 'Projects/Configurator/LibFirmwareDevice/adlfw'), (Join-Path $OutputDir 'Projects/Configurator/LibFirmwareDevice/hex'), (Join-Path $OutputDir 'Projects/Configurator/Configurations') | Out-Null
    }
}

if (-not (Test-Path -LiteralPath (Join-Path $ContentDir 'wwwroot/_content/MudBlazor/MudBlazor.min.css'))) { Stop-Build 'MudBlazor CSS is missing.' }

Write-Host '[4/5] Copying installer and documentation...'
Copy-Item -LiteralPath $LauncherSource -Destination (Join-Path $OutputDir $LauncherPackageName) -Force
$SetupCopies = @(
    @{ Source = 'Scripts/install-adl-gui.sh'; Destination = 'install-adl-gui.sh' },
    @{ Source = 'Scripts/install-adl-gui-root.sh'; Destination = 'install-adl-gui-root.sh' },
    @{ Source = 'Scripts/install-adl-prerequisites.sh'; Destination = 'install-adl-prerequisites.sh' },
    @{ Source = 'Scripts/install-adl-server.sh'; Destination = 'install-adl-server.sh' },
    @{ Source = 'Scripts/run-adl-server.sh'; Destination = 'run-adl-server.sh' },
    @{ Source = 'Scripts/open-adl-server-terminal.sh'; Destination = 'open-adl-server-terminal.sh' }
)
foreach ($Item in $SetupCopies) {
    Copy-Item -LiteralPath (Join-Path $LinuxServerDir $Item.Source) -Destination (Join-Path $SetupDir $Item.Destination) -Force
}
Copy-Item -LiteralPath (Join-Path $LinuxServerDir 'README.md') -Destination (Join-Path $OutputDir 'README.md') -Force
Copy-Item -LiteralPath (Join-Path $LinuxServerDir 'Documentation/INSTALLATION-GUIDE-RU.md') -Destination (Join-Path $SetupDir 'INSTALLATION-GUIDE-RU.md') -Force

Write-Host '[5/5] Creating ZIP with Linux executable permissions...'
New-ReleaseZip -SourceDirectory $OutputDir -DestinationZip $ZipPath
Write-Host 'Publication completed.' -ForegroundColor Green
Write-Host "Package directory: $OutputDir"
Write-Host "ZIP archive: $ZipPath"
