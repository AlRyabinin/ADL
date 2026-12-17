$ErrorActionPreference = 'Stop'

# This script intentionally uses an ASCII launcher filename in the package.
# That avoids filename/codepage conversion issues in Windows PowerShell 5.1
# and in ZIP archives created on Windows.

$Root = Split-Path -Parent $MyInvocation.MyCommand.Path
$ServerProject = Join-Path -Path $Root -ChildPath 'ADL.Server/ADL.Server.csproj'
$DesktopProjects = @(
    @{ Name = 'AdlpdsConfig'; Executable = 'AdlpdsConfig'; Target = 'Configurator' },
    @{ Name = 'AdlpDBConfigurator'; Executable = 'AdlpDBConfigurator'; Target = 'DBConfigurator' }
)
$LinuxServerDir = Join-Path -Path $Root -ChildPath 'LinuxServer'
$OutputDir = if ($args.Count -gt 0) {
    [System.IO.Path]::GetFullPath($args[0])
} else {
    Join-Path -Path $Root -ChildPath 'release/ADL-Linux-x64'
}
$TempDir = Join-Path -Path $Root -ChildPath '.build-temp/linux-server'
$ContentDir = Join-Path -Path $OutputDir -ChildPath 'Projects/ADL.Server'
$SetupDir = Join-Path -Path $OutputDir -ChildPath 'Setup'
$ZipPath = "$OutputDir.zip"
$LauncherPackageName = 'install-adl'

function Stop-Build([string]$Message) {
    Write-Host "ERROR: $Message" -ForegroundColor Red
    exit 1
}

function New-ReleaseZip {
    param(
        [Parameter(Mandatory = $true)][string]$SourceDirectory,
        [Parameter(Mandatory = $true)][string]$DestinationZip
    )

    Add-Type -AssemblyName System.IO.Compression

    if (Test-Path -LiteralPath $DestinationZip) {
        Remove-Item -LiteralPath $DestinationZip -Force
    }

    $packageRoot = (Split-Path -Leaf $SourceDirectory).TrimEnd('/') + '/'
    $zipStream = $null
    $archive = $null

    try {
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

        $files = @(Get-ChildItem -LiteralPath $SourceDirectory -File -Recurse -Force | Sort-Object FullName)
        foreach ($file in $files) {
            $relativePath = $file.FullName.Substring($SourceDirectory.Length).TrimStart([char[]]@('\', '/'))
            $entryName = $packageRoot + $relativePath.Replace('\', '/')
            $entry = $archive.CreateEntry($entryName, [System.IO.Compression.CompressionLevel]::Optimal)

            $isExecutable = (
                $relativePath -eq 'ADL.Server' -or
                $relativePath -eq $LauncherPackageName -or
                $relativePath -in @('ADL.Server', 'AdlpdsConfig', 'AdlpDBConfigurator')
            # Unix regular-file type (0100000) plus 0755 or 0644.
            $unixMode = if ($isExecutable) { 0x81ED } else { 0x81A4 }
            $modeAsUInt32 = [uint32]([long]$unixMode * 65536)
            $entry.ExternalAttributes = [System.BitConverter]::ToInt32(
                [System.BitConverter]::GetBytes($modeAsUInt32),
                0
            )

            $inputStream = $null
            $entryStream = $null
            try {
                $inputStream = [System.IO.File]::OpenRead($file.FullName)
                $entryStream = $entry.Open()
                $inputStream.CopyTo($entryStream)
            }
            finally {
                if ($entryStream) { $entryStream.Dispose() }
                if ($inputStream) { $inputStream.Dispose() }
            }
        }
    }
    finally {
        if ($archive) { $archive.Dispose() }
        if ($zipStream) { $zipStream.Dispose() }
    }
}

if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) {
    Stop-Build '.NET SDK was not found.'
}
if (-not (Test-Path -LiteralPath $ServerProject)) {
    Stop-Build "Project was not found: $ServerProject"
}
if (-not (Test-Path -LiteralPath $LinuxServerDir)) {
    Stop-Build "LinuxServer directory was not found: $LinuxServerDir"
}

# The first-run launcher is a native Linux ELF executable, not a .desktop file.
# GNOME Files opens loose .desktop files as text instead of executing them.
$LauncherSource = Join-Path -Path $LinuxServerDir -ChildPath 'Launcher/install-adl'
if (-not (Test-Path -LiteralPath $LauncherSource)) {
    Stop-Build "Native Linux installer launcher was not found: $LauncherSource"
}
$LauncherBytes = [System.IO.File]::ReadAllBytes($LauncherSource)
if ($LauncherBytes.Length -lt 4 -or $LauncherBytes[0] -ne 0x7F -or
    $LauncherBytes[1] -ne 0x45 -or $LauncherBytes[2] -ne 0x4C -or $LauncherBytes[3] -ne 0x46) {
    Stop-Build "Installer launcher is not a Linux ELF executable: $LauncherSource"
}

$SdkVersion = (& dotnet --version).Trim()
if ($LASTEXITCODE -ne 0 -or $SdkVersion -notmatch '^(10|11)\.') {
    Stop-Build "Required .NET SDK 10 or 11. Detected: $SdkVersion"
}

$RequiredLinuxFiles = @(
    $LauncherSource,
    (Join-Path -Path $LinuxServerDir -ChildPath 'Launcher/install-adl.c'),
    (Join-Path -Path $LinuxServerDir -ChildPath 'Scripts/install-adl-gui.sh'),
    (Join-Path -Path $LinuxServerDir -ChildPath 'Scripts/install-adl-gui-root.sh'),
    (Join-Path -Path $LinuxServerDir -ChildPath 'Scripts/install-adl-prerequisites.sh'),
    (Join-Path -Path $LinuxServerDir -ChildPath 'Scripts/install-adl-server.sh'),
    (Join-Path -Path $LinuxServerDir -ChildPath 'Scripts/run-adl-server.sh'),
    (Join-Path -Path $LinuxServerDir -ChildPath 'Scripts/run-adl-server-session.sh'),
    (Join-Path -Path $LinuxServerDir -ChildPath 'Scripts/open-adl-server-terminal.sh'),
    (Join-Path -Path $LinuxServerDir -ChildPath 'README.md'),
    (Join-Path -Path $LinuxServerDir -ChildPath 'Documentation/INSTALLATION-GUIDE-RU.md')
)
foreach ($File in $RequiredLinuxFiles) {
    if (-not (Test-Path -LiteralPath $File)) {
        Stop-Build "Required Linux file was not found: $File"
    }
}

Write-Host '[1/5] Cleaning previous publication...'
if (Test-Path -LiteralPath $OutputDir) { Remove-Item -LiteralPath $OutputDir -Recurse -Force }
if (Test-Path -LiteralPath $TempDir) { Remove-Item -LiteralPath $TempDir -Recurse -Force }
if (Test-Path -LiteralPath $ZipPath) { Remove-Item -LiteralPath $ZipPath -Force }
New-Item -ItemType Directory -Force -Path $ContentDir, $TempDir, $SetupDir | Out-Null

Write-Host '[2/5] Publishing ADL.Server for linux-x64...'
& dotnet publish $ServerProject `
    --configuration Release `
    --runtime linux-x64 `
    --self-contained true `
    -p:PublishSingleFile=true `
    -p:IncludeNativeLibrariesForSelfExtract=true `
    -p:DebugType=None `
    -p:DebugSymbols=false `
    --output $TempDir
if ($LASTEXITCODE -ne 0) { Stop-Build 'dotnet publish failed.' }

$PublishedApp = Join-Path -Path $TempDir -ChildPath 'ADL.Server'
$PublishedWebRoot = Join-Path -Path $TempDir -ChildPath 'wwwroot'
if (-not (Test-Path -LiteralPath $PublishedApp)) { Stop-Build 'Published ADL.Server executable was not found.' }
if (-not (Test-Path -LiteralPath $PublishedWebRoot)) { Stop-Build 'Published wwwroot directory was not found.' }

Write-Host '[3/5] Preparing application files...'
Get-ChildItem -LiteralPath $TempDir -Force | ForEach-Object {
    Copy-Item -LiteralPath $_.FullName -Destination $ContentDir -Recurse -Force
}
Copy-Item -LiteralPath $PublishedApp -Destination (Join-Path -Path $OutputDir -ChildPath 'ADL.Server') -Force
Remove-Item (Join-Path -Path $ContentDir -ChildPath 'ADL.Server') -Force -ErrorAction SilentlyContinue

# Never ship local database credentials or development data.
$LocalDataDir = Join-Path -Path $ContentDir -ChildPath 'data'
$LocalDatabaseSettings = Join-Path -Path $ContentDir -ChildPath 'database-settings.json'
if (Test-Path -LiteralPath $LocalDataDir) { Remove-Item -LiteralPath $LocalDataDir -Recurse -Force }
if (Test-Path -LiteralPath $LocalDatabaseSettings) { Remove-Item -LiteralPath $LocalDatabaseSettings -Force }

$MudBlazorCss = Join-Path -Path $ContentDir -ChildPath 'wwwroot/_content/MudBlazor/MudBlazor.min.css'
if (-not (Test-Path -LiteralPath $MudBlazorCss)) { Stop-Build "MudBlazor static resource was not found: $MudBlazorCss" }
if (-not (Test-Path -LiteralPath (Join-Path -Path $ContentDir -ChildPath 'appsettings.json'))) {
    Stop-Build 'Published appsettings.json was not found.'
}

Write-Host 'Publishing Avalonia desktop applications for linux-x64...'
foreach ($App in $DesktopProjects) {
    $ProjectName = $App.Name
    $ProjectFile = Join-Path -Path $Root -ChildPath "$ProjectName/$ProjectName.csproj"
    $AppTempDir = Join-Path -Path $TempDir -ChildPath $ProjectName
    $AppOutputDir = Join-Path -Path $OutputDir -ChildPath $App.Executable
    $LibrariesDir = Join-Path -Path $OutputDir -ChildPath "Projects/$($App.Target)/Libraries"

    if (-not (Test-Path -LiteralPath $ProjectFile)) {
        Stop-Build "Desktop project was not found: $ProjectFile"
    }

    New-Item -ItemType Directory -Force -Path $AppTempDir, $LibrariesDir | Out-Null
    Write-Host "Publishing $ProjectName..."
    & dotnet publish $ProjectFile `
        --configuration Release `
        --runtime linux-x64 `
        --self-contained true `
        -p:PublishSingleFile=true `
        -p:IncludeNativeLibrariesForSelfExtract=true `
        -p:DebugType=None `
        -p:DebugSymbols=false `
        --output $AppTempDir
    if ($LASTEXITCODE -ne 0) { Stop-Build "dotnet publish failed for $ProjectName." }

    $AppExecutable = Join-Path -Path $AppTempDir -ChildPath $App.Executable
    if (-not (Test-Path -LiteralPath $AppExecutable)) {
        Stop-Build "Published executable was not found: $AppExecutable"
    }

    Copy-Item -LiteralPath $AppExecutable -Destination $AppOutputDir -Force
    Get-ChildItem -LiteralPath $AppTempDir -Force |
        Where-Object { $_.Name -ne $App.Executable } |
        ForEach-Object { Copy-Item -LiteralPath $_.FullName -Destination $LibrariesDir -Recurse -Force }

    if ($App.Target -eq 'Configurator') {
        New-Item -ItemType Directory -Force -Path (Join-Path $OutputDir 'Projects/Configurator/LibFirmwareDevice/adlfw'), (Join-Path $OutputDir 'Projects/Configurator/LibFirmwareDevice/hex'), (Join-Path $OutputDir 'Projects/Configurator/Configurations') | Out-Null
    }
}

Write-Host '[4/5] Copying GUI installer, runtime files and Markdown documentation...'
$SetupCopies = @(
    @{ Source = 'Scripts/install-adl-gui.sh'; Destination = 'install-adl-gui.sh' },
    @{ Source = 'Scripts/install-adl-gui-root.sh'; Destination = 'install-adl-gui-root.sh' },
    @{ Source = 'Scripts/install-adl-prerequisites.sh'; Destination = 'install-adl-prerequisites.sh' },
    @{ Source = 'Scripts/install-adl-server.sh'; Destination = 'install-adl-server.sh' },
    @{ Source = 'Scripts/run-adl-server.sh'; Destination = 'run-adl-server.sh' },
    @{ Source = 'Scripts/run-adl-server-session.sh'; Destination = 'run-adl-server-session.sh' },
    @{ Source = 'Scripts/open-adl-server-terminal.sh'; Destination = 'open-adl-server-terminal.sh' }
)
foreach ($Item in $SetupCopies) {
    Copy-Item -LiteralPath (Join-Path -Path $LinuxServerDir -ChildPath $Item.Source) `
        -Destination (Join-Path -Path $SetupDir -ChildPath $Item.Destination) -Force
}

Copy-Item -LiteralPath (Join-Path -Path $LinuxServerDir -ChildPath 'README.md') `
    -Destination (Join-Path -Path $OutputDir -ChildPath 'README.md') -Force
Copy-Item -LiteralPath (Join-Path -Path $LinuxServerDir -ChildPath 'Documentation/INSTALLATION-GUIDE-RU.md') `
    -Destination (Join-Path -Path $SetupDir -ChildPath 'INSTALLATION-GUIDE-RU.md') -Force

Write-Host '[5/5] Creating ZIP with Linux executable permissions...'
New-ReleaseZip -SourceDirectory $OutputDir -DestinationZip $ZipPath

Write-Host 'Publication completed successfully.' -ForegroundColor Green
Write-Host "Package directory: $OutputDir"
Write-Host "ZIP archive: $ZipPath"
Write-Host "Launcher inside package: $LauncherPackageName"
Write-Host 'Executable permissions are stored in the ZIP for ADL.Server, both configurators, install-adl and Setup/*.sh.'
 -or
                $relativePath -match '^Setup/.*\.sh
            )
            # Unix regular-file type (0100000) plus 0755 or 0644.
            $unixMode = if ($isExecutable) { 0x81ED } else { 0x81A4 }
            $modeAsUInt32 = [uint32]([long]$unixMode * 65536)
            $entry.ExternalAttributes = [System.BitConverter]::ToInt32(
                [System.BitConverter]::GetBytes($modeAsUInt32),
                0
            )

            $inputStream = $null
            $entryStream = $null
            try {
                $inputStream = [System.IO.File]::OpenRead($file.FullName)
                $entryStream = $entry.Open()
                $inputStream.CopyTo($entryStream)
            }
            finally {
                if ($entryStream) { $entryStream.Dispose() }
                if ($inputStream) { $inputStream.Dispose() }
            }
        }
    }
    finally {
        if ($archive) { $archive.Dispose() }
        if ($zipStream) { $zipStream.Dispose() }
    }
}

if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) {
    Stop-Build '.NET SDK was not found.'
}
if (-not (Test-Path -LiteralPath $ServerProject)) {
    Stop-Build "Project was not found: $ServerProject"
}
if (-not (Test-Path -LiteralPath $LinuxServerDir)) {
    Stop-Build "LinuxServer directory was not found: $LinuxServerDir"
}

# The first-run launcher is a native Linux ELF executable, not a .desktop file.
# GNOME Files opens loose .desktop files as text instead of executing them.
$LauncherSource = Join-Path -Path $LinuxServerDir -ChildPath 'Launcher/install-adl'
if (-not (Test-Path -LiteralPath $LauncherSource)) {
    Stop-Build "Native Linux installer launcher was not found: $LauncherSource"
}
$LauncherBytes = [System.IO.File]::ReadAllBytes($LauncherSource)
if ($LauncherBytes.Length -lt 4 -or $LauncherBytes[0] -ne 0x7F -or
    $LauncherBytes[1] -ne 0x45 -or $LauncherBytes[2] -ne 0x4C -or $LauncherBytes[3] -ne 0x46) {
    Stop-Build "Installer launcher is not a Linux ELF executable: $LauncherSource"
}

$SdkVersion = (& dotnet --version).Trim()
if ($LASTEXITCODE -ne 0 -or $SdkVersion -notmatch '^(10|11)\.') {
    Stop-Build "Required .NET SDK 10 or 11. Detected: $SdkVersion"
}

$RequiredLinuxFiles = @(
    $LauncherSource,
    (Join-Path -Path $LinuxServerDir -ChildPath 'Launcher/install-adl.c'),
    (Join-Path -Path $LinuxServerDir -ChildPath 'Scripts/install-adl-gui.sh'),
    (Join-Path -Path $LinuxServerDir -ChildPath 'Scripts/install-adl-gui-root.sh'),
    (Join-Path -Path $LinuxServerDir -ChildPath 'Scripts/install-adl-prerequisites.sh'),
    (Join-Path -Path $LinuxServerDir -ChildPath 'Scripts/install-adl-server.sh'),
    (Join-Path -Path $LinuxServerDir -ChildPath 'Scripts/run-adl-server.sh'),
    (Join-Path -Path $LinuxServerDir -ChildPath 'Scripts/run-adl-server-session.sh'),
    (Join-Path -Path $LinuxServerDir -ChildPath 'Scripts/open-adl-server-terminal.sh'),
    (Join-Path -Path $LinuxServerDir -ChildPath 'README.md'),
    (Join-Path -Path $LinuxServerDir -ChildPath 'Documentation/INSTALLATION-GUIDE-RU.md')
)
foreach ($File in $RequiredLinuxFiles) {
    if (-not (Test-Path -LiteralPath $File)) {
        Stop-Build "Required Linux file was not found: $File"
    }
}

Write-Host '[1/5] Cleaning previous publication...'
if (Test-Path -LiteralPath $OutputDir) { Remove-Item -LiteralPath $OutputDir -Recurse -Force }
if (Test-Path -LiteralPath $TempDir) { Remove-Item -LiteralPath $TempDir -Recurse -Force }
if (Test-Path -LiteralPath $ZipPath) { Remove-Item -LiteralPath $ZipPath -Force }
New-Item -ItemType Directory -Force -Path $ContentDir, $TempDir, $SetupDir | Out-Null

Write-Host '[2/5] Publishing ADL.Server for linux-x64...'
& dotnet publish $ServerProject `
    --configuration Release `
    --runtime linux-x64 `
    --self-contained true `
    -p:PublishSingleFile=true `
    -p:IncludeNativeLibrariesForSelfExtract=true `
    -p:DebugType=None `
    -p:DebugSymbols=false `
    --output $TempDir
if ($LASTEXITCODE -ne 0) { Stop-Build 'dotnet publish failed.' }

$PublishedApp = Join-Path -Path $TempDir -ChildPath 'ADL.Server'
$PublishedWebRoot = Join-Path -Path $TempDir -ChildPath 'wwwroot'
if (-not (Test-Path -LiteralPath $PublishedApp)) { Stop-Build 'Published ADL.Server executable was not found.' }
if (-not (Test-Path -LiteralPath $PublishedWebRoot)) { Stop-Build 'Published wwwroot directory was not found.' }

Write-Host '[3/5] Preparing application files...'
Get-ChildItem -LiteralPath $TempDir -Force | ForEach-Object {
    Copy-Item -LiteralPath $_.FullName -Destination $ContentDir -Recurse -Force
}
Copy-Item -LiteralPath $PublishedApp -Destination (Join-Path -Path $OutputDir -ChildPath 'ADL.Server') -Force
Remove-Item (Join-Path -Path $ContentDir -ChildPath 'ADL.Server') -Force -ErrorAction SilentlyContinue

# Never ship local database credentials or development data.
$LocalDataDir = Join-Path -Path $ContentDir -ChildPath 'data'
$LocalDatabaseSettings = Join-Path -Path $ContentDir -ChildPath 'database-settings.json'
if (Test-Path -LiteralPath $LocalDataDir) { Remove-Item -LiteralPath $LocalDataDir -Recurse -Force }
if (Test-Path -LiteralPath $LocalDatabaseSettings) { Remove-Item -LiteralPath $LocalDatabaseSettings -Force }

$MudBlazorCss = Join-Path -Path $ContentDir -ChildPath 'wwwroot/_content/MudBlazor/MudBlazor.min.css'
if (-not (Test-Path -LiteralPath $MudBlazorCss)) { Stop-Build "MudBlazor static resource was not found: $MudBlazorCss" }
if (-not (Test-Path -LiteralPath (Join-Path -Path $ContentDir -ChildPath 'appsettings.json'))) {
    Stop-Build 'Published appsettings.json was not found.'
}

Write-Host '[4/5] Copying GUI installer, runtime files and Markdown documentation...'
$SetupCopies = @(
    @{ Source = 'Scripts/install-adl-gui.sh'; Destination = 'install-adl-gui.sh' },
    @{ Source = 'Scripts/install-adl-gui-root.sh'; Destination = 'install-adl-gui-root.sh' },
    @{ Source = 'Scripts/install-adl-prerequisites.sh'; Destination = 'install-adl-prerequisites.sh' },
    @{ Source = 'Scripts/install-adl-server.sh'; Destination = 'install-adl-server.sh' },
    @{ Source = 'Scripts/run-adl-server.sh'; Destination = 'run-adl-server.sh' },
    @{ Source = 'Scripts/run-adl-server-session.sh'; Destination = 'run-adl-server-session.sh' },
    @{ Source = 'Scripts/open-adl-server-terminal.sh'; Destination = 'open-adl-server-terminal.sh' }
)
foreach ($Item in $SetupCopies) {
    Copy-Item -LiteralPath (Join-Path -Path $LinuxServerDir -ChildPath $Item.Source) `
        -Destination (Join-Path -Path $SetupDir -ChildPath $Item.Destination) -Force
}

Copy-Item -LiteralPath (Join-Path -Path $LinuxServerDir -ChildPath 'README.md') `
    -Destination (Join-Path -Path $OutputDir -ChildPath 'README.md') -Force
Copy-Item -LiteralPath (Join-Path -Path $LinuxServerDir -ChildPath 'Documentation/INSTALLATION-GUIDE-RU.md') `
    -Destination (Join-Path -Path $SetupDir -ChildPath 'INSTALLATION-GUIDE-RU.md') -Force

Write-Host '[5/5] Creating ZIP with Linux executable permissions...'
New-ReleaseZip -SourceDirectory $OutputDir -DestinationZip $ZipPath

Write-Host 'Publication completed successfully.' -ForegroundColor Green
Write-Host "Package directory: $OutputDir"
Write-Host "ZIP archive: $ZipPath"
Write-Host "Launcher inside package: $LauncherPackageName"
Write-Host 'Executable permissions are stored in the ZIP for ADL.Server, install-adl and Setup/*.sh.'

            )
            # Unix regular-file type (0100000) plus 0755 or 0644.
            $unixMode = if ($isExecutable) { 0x81ED } else { 0x81A4 }
            $modeAsUInt32 = [uint32]([long]$unixMode * 65536)
            $entry.ExternalAttributes = [System.BitConverter]::ToInt32(
                [System.BitConverter]::GetBytes($modeAsUInt32),
                0
            )

            $inputStream = $null
            $entryStream = $null
            try {
                $inputStream = [System.IO.File]::OpenRead($file.FullName)
                $entryStream = $entry.Open()
                $inputStream.CopyTo($entryStream)
            }
            finally {
                if ($entryStream) { $entryStream.Dispose() }
                if ($inputStream) { $inputStream.Dispose() }
            }
        }
    }
    finally {
        if ($archive) { $archive.Dispose() }
        if ($zipStream) { $zipStream.Dispose() }
    }
}

if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) {
    Stop-Build '.NET SDK was not found.'
}
if (-not (Test-Path -LiteralPath $ServerProject)) {
    Stop-Build "Project was not found: $ServerProject"
}
if (-not (Test-Path -LiteralPath $LinuxServerDir)) {
    Stop-Build "LinuxServer directory was not found: $LinuxServerDir"
}

# The first-run launcher is a native Linux ELF executable, not a .desktop file.
# GNOME Files opens loose .desktop files as text instead of executing them.
$LauncherSource = Join-Path -Path $LinuxServerDir -ChildPath 'Launcher/install-adl'
if (-not (Test-Path -LiteralPath $LauncherSource)) {
    Stop-Build "Native Linux installer launcher was not found: $LauncherSource"
}
$LauncherBytes = [System.IO.File]::ReadAllBytes($LauncherSource)
if ($LauncherBytes.Length -lt 4 -or $LauncherBytes[0] -ne 0x7F -or
    $LauncherBytes[1] -ne 0x45 -or $LauncherBytes[2] -ne 0x4C -or $LauncherBytes[3] -ne 0x46) {
    Stop-Build "Installer launcher is not a Linux ELF executable: $LauncherSource"
}

$SdkVersion = (& dotnet --version).Trim()
if ($LASTEXITCODE -ne 0 -or $SdkVersion -notmatch '^(10|11)\.') {
    Stop-Build "Required .NET SDK 10 or 11. Detected: $SdkVersion"
}

$RequiredLinuxFiles = @(
    $LauncherSource,
    (Join-Path -Path $LinuxServerDir -ChildPath 'Launcher/install-adl.c'),
    (Join-Path -Path $LinuxServerDir -ChildPath 'Scripts/install-adl-gui.sh'),
    (Join-Path -Path $LinuxServerDir -ChildPath 'Scripts/install-adl-gui-root.sh'),
    (Join-Path -Path $LinuxServerDir -ChildPath 'Scripts/install-adl-prerequisites.sh'),
    (Join-Path -Path $LinuxServerDir -ChildPath 'Scripts/install-adl-server.sh'),
    (Join-Path -Path $LinuxServerDir -ChildPath 'Scripts/run-adl-server.sh'),
    (Join-Path -Path $LinuxServerDir -ChildPath 'Scripts/run-adl-server-session.sh'),
    (Join-Path -Path $LinuxServerDir -ChildPath 'Scripts/open-adl-server-terminal.sh'),
    (Join-Path -Path $LinuxServerDir -ChildPath 'README.md'),
    (Join-Path -Path $LinuxServerDir -ChildPath 'Documentation/INSTALLATION-GUIDE-RU.md')
)
foreach ($File in $RequiredLinuxFiles) {
    if (-not (Test-Path -LiteralPath $File)) {
        Stop-Build "Required Linux file was not found: $File"
    }
}

Write-Host '[1/5] Cleaning previous publication...'
if (Test-Path -LiteralPath $OutputDir) { Remove-Item -LiteralPath $OutputDir -Recurse -Force }
if (Test-Path -LiteralPath $TempDir) { Remove-Item -LiteralPath $TempDir -Recurse -Force }
if (Test-Path -LiteralPath $ZipPath) { Remove-Item -LiteralPath $ZipPath -Force }
New-Item -ItemType Directory -Force -Path $ContentDir, $TempDir, $SetupDir | Out-Null

Write-Host '[2/5] Publishing ADL.Server for linux-x64...'
& dotnet publish $ServerProject `
    --configuration Release `
    --runtime linux-x64 `
    --self-contained true `
    -p:PublishSingleFile=true `
    -p:IncludeNativeLibrariesForSelfExtract=true `
    -p:DebugType=None `
    -p:DebugSymbols=false `
    --output $TempDir
if ($LASTEXITCODE -ne 0) { Stop-Build 'dotnet publish failed.' }

$PublishedApp = Join-Path -Path $TempDir -ChildPath 'ADL.Server'
$PublishedWebRoot = Join-Path -Path $TempDir -ChildPath 'wwwroot'
if (-not (Test-Path -LiteralPath $PublishedApp)) { Stop-Build 'Published ADL.Server executable was not found.' }
if (-not (Test-Path -LiteralPath $PublishedWebRoot)) { Stop-Build 'Published wwwroot directory was not found.' }

Write-Host '[3/5] Preparing application files...'
Get-ChildItem -LiteralPath $TempDir -Force | ForEach-Object {
    Copy-Item -LiteralPath $_.FullName -Destination $ContentDir -Recurse -Force
}
Copy-Item -LiteralPath $PublishedApp -Destination (Join-Path -Path $OutputDir -ChildPath 'ADL.Server') -Force
Remove-Item (Join-Path -Path $ContentDir -ChildPath 'ADL.Server') -Force -ErrorAction SilentlyContinue

# Never ship local database credentials or development data.
$LocalDataDir = Join-Path -Path $ContentDir -ChildPath 'data'
$LocalDatabaseSettings = Join-Path -Path $ContentDir -ChildPath 'database-settings.json'
if (Test-Path -LiteralPath $LocalDataDir) { Remove-Item -LiteralPath $LocalDataDir -Recurse -Force }
if (Test-Path -LiteralPath $LocalDatabaseSettings) { Remove-Item -LiteralPath $LocalDatabaseSettings -Force }

$MudBlazorCss = Join-Path -Path $ContentDir -ChildPath 'wwwroot/_content/MudBlazor/MudBlazor.min.css'
if (-not (Test-Path -LiteralPath $MudBlazorCss)) { Stop-Build "MudBlazor static resource was not found: $MudBlazorCss" }
if (-not (Test-Path -LiteralPath (Join-Path -Path $ContentDir -ChildPath 'appsettings.json'))) {
    Stop-Build 'Published appsettings.json was not found.'
}

Write-Host '[4/5] Copying GUI installer, runtime files and Markdown documentation...'
$SetupCopies = @(
    @{ Source = 'Scripts/install-adl-gui.sh'; Destination = 'install-adl-gui.sh' },
    @{ Source = 'Scripts/install-adl-gui-root.sh'; Destination = 'install-adl-gui-root.sh' },
    @{ Source = 'Scripts/install-adl-prerequisites.sh'; Destination = 'install-adl-prerequisites.sh' },
    @{ Source = 'Scripts/install-adl-server.sh'; Destination = 'install-adl-server.sh' },
    @{ Source = 'Scripts/run-adl-server.sh'; Destination = 'run-adl-server.sh' },
    @{ Source = 'Scripts/run-adl-server-session.sh'; Destination = 'run-adl-server-session.sh' },
    @{ Source = 'Scripts/open-adl-server-terminal.sh'; Destination = 'open-adl-server-terminal.sh' }
)
foreach ($Item in $SetupCopies) {
    Copy-Item -LiteralPath (Join-Path -Path $LinuxServerDir -ChildPath $Item.Source) `
        -Destination (Join-Path -Path $SetupDir -ChildPath $Item.Destination) -Force
}

Copy-Item -LiteralPath (Join-Path -Path $LinuxServerDir -ChildPath 'README.md') `
    -Destination (Join-Path -Path $OutputDir -ChildPath 'README.md') -Force
Copy-Item -LiteralPath (Join-Path -Path $LinuxServerDir -ChildPath 'Documentation/INSTALLATION-GUIDE-RU.md') `
    -Destination (Join-Path -Path $SetupDir -ChildPath 'INSTALLATION-GUIDE-RU.md') -Force

Write-Host '[5/5] Creating ZIP with Linux executable permissions...'
New-ReleaseZip -SourceDirectory $OutputDir -DestinationZip $ZipPath

Write-Host 'Publication completed successfully.' -ForegroundColor Green
Write-Host "Package directory: $OutputDir"
Write-Host "ZIP archive: $ZipPath"
Write-Host "Launcher inside package: $LauncherPackageName"
Write-Host 'Executable permissions are stored in the ZIP for ADL.Server, install-adl and Setup/*.sh.'
 -or
                $relativePath -match '^Setup/.*\.sh
            # Unix regular-file type (0100000) plus 0755 or 0644.
            $unixMode = if ($isExecutable) { 0x81ED } else { 0x81A4 }
            $modeAsUInt32 = [uint32]([long]$unixMode * 65536)
            $entry.ExternalAttributes = [System.BitConverter]::ToInt32(
                [System.BitConverter]::GetBytes($modeAsUInt32),
                0
            )

            $inputStream = $null
            $entryStream = $null
            try {
                $inputStream = [System.IO.File]::OpenRead($file.FullName)
                $entryStream = $entry.Open()
                $inputStream.CopyTo($entryStream)
            }
            finally {
                if ($entryStream) { $entryStream.Dispose() }
                if ($inputStream) { $inputStream.Dispose() }
            }
        }
    }
    finally {
        if ($archive) { $archive.Dispose() }
        if ($zipStream) { $zipStream.Dispose() }
    }
}

if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) {
    Stop-Build '.NET SDK was not found.'
}
if (-not (Test-Path -LiteralPath $ServerProject)) {
    Stop-Build "Project was not found: $ServerProject"
}
if (-not (Test-Path -LiteralPath $LinuxServerDir)) {
    Stop-Build "LinuxServer directory was not found: $LinuxServerDir"
}

# The first-run launcher is a native Linux ELF executable, not a .desktop file.
# GNOME Files opens loose .desktop files as text instead of executing them.
$LauncherSource = Join-Path -Path $LinuxServerDir -ChildPath 'Launcher/install-adl'
if (-not (Test-Path -LiteralPath $LauncherSource)) {
    Stop-Build "Native Linux installer launcher was not found: $LauncherSource"
}
$LauncherBytes = [System.IO.File]::ReadAllBytes($LauncherSource)
if ($LauncherBytes.Length -lt 4 -or $LauncherBytes[0] -ne 0x7F -or
    $LauncherBytes[1] -ne 0x45 -or $LauncherBytes[2] -ne 0x4C -or $LauncherBytes[3] -ne 0x46) {
    Stop-Build "Installer launcher is not a Linux ELF executable: $LauncherSource"
}

$SdkVersion = (& dotnet --version).Trim()
if ($LASTEXITCODE -ne 0 -or $SdkVersion -notmatch '^(10|11)\.') {
    Stop-Build "Required .NET SDK 10 or 11. Detected: $SdkVersion"
}

$RequiredLinuxFiles = @(
    $LauncherSource,
    (Join-Path -Path $LinuxServerDir -ChildPath 'Launcher/install-adl.c'),
    (Join-Path -Path $LinuxServerDir -ChildPath 'Scripts/install-adl-gui.sh'),
    (Join-Path -Path $LinuxServerDir -ChildPath 'Scripts/install-adl-gui-root.sh'),
    (Join-Path -Path $LinuxServerDir -ChildPath 'Scripts/install-adl-prerequisites.sh'),
    (Join-Path -Path $LinuxServerDir -ChildPath 'Scripts/install-adl-server.sh'),
    (Join-Path -Path $LinuxServerDir -ChildPath 'Scripts/run-adl-server.sh'),
    (Join-Path -Path $LinuxServerDir -ChildPath 'Scripts/run-adl-server-session.sh'),
    (Join-Path -Path $LinuxServerDir -ChildPath 'Scripts/open-adl-server-terminal.sh'),
    (Join-Path -Path $LinuxServerDir -ChildPath 'README.md'),
    (Join-Path -Path $LinuxServerDir -ChildPath 'Documentation/INSTALLATION-GUIDE-RU.md')
)
foreach ($File in $RequiredLinuxFiles) {
    if (-not (Test-Path -LiteralPath $File)) {
        Stop-Build "Required Linux file was not found: $File"
    }
}

Write-Host '[1/5] Cleaning previous publication...'
if (Test-Path -LiteralPath $OutputDir) { Remove-Item -LiteralPath $OutputDir -Recurse -Force }
if (Test-Path -LiteralPath $TempDir) { Remove-Item -LiteralPath $TempDir -Recurse -Force }
if (Test-Path -LiteralPath $ZipPath) { Remove-Item -LiteralPath $ZipPath -Force }
New-Item -ItemType Directory -Force -Path $ContentDir, $TempDir, $SetupDir | Out-Null

Write-Host '[2/5] Publishing ADL.Server for linux-x64...'
& dotnet publish $ServerProject `
    --configuration Release `
    --runtime linux-x64 `
    --self-contained true `
    -p:PublishSingleFile=true `
    -p:IncludeNativeLibrariesForSelfExtract=true `
    -p:DebugType=None `
    -p:DebugSymbols=false `
    --output $TempDir
if ($LASTEXITCODE -ne 0) { Stop-Build 'dotnet publish failed.' }

$PublishedApp = Join-Path -Path $TempDir -ChildPath 'ADL.Server'
$PublishedWebRoot = Join-Path -Path $TempDir -ChildPath 'wwwroot'
if (-not (Test-Path -LiteralPath $PublishedApp)) { Stop-Build 'Published ADL.Server executable was not found.' }
if (-not (Test-Path -LiteralPath $PublishedWebRoot)) { Stop-Build 'Published wwwroot directory was not found.' }

Write-Host '[3/5] Preparing application files...'
Get-ChildItem -LiteralPath $TempDir -Force | ForEach-Object {
    Copy-Item -LiteralPath $_.FullName -Destination $ContentDir -Recurse -Force
}
Copy-Item -LiteralPath $PublishedApp -Destination (Join-Path -Path $OutputDir -ChildPath 'ADL.Server') -Force
Remove-Item (Join-Path -Path $ContentDir -ChildPath 'ADL.Server') -Force -ErrorAction SilentlyContinue

# Never ship local database credentials or development data.
$LocalDataDir = Join-Path -Path $ContentDir -ChildPath 'data'
$LocalDatabaseSettings = Join-Path -Path $ContentDir -ChildPath 'database-settings.json'
if (Test-Path -LiteralPath $LocalDataDir) { Remove-Item -LiteralPath $LocalDataDir -Recurse -Force }
if (Test-Path -LiteralPath $LocalDatabaseSettings) { Remove-Item -LiteralPath $LocalDatabaseSettings -Force }

$MudBlazorCss = Join-Path -Path $ContentDir -ChildPath 'wwwroot/_content/MudBlazor/MudBlazor.min.css'
if (-not (Test-Path -LiteralPath $MudBlazorCss)) { Stop-Build "MudBlazor static resource was not found: $MudBlazorCss" }
if (-not (Test-Path -LiteralPath (Join-Path -Path $ContentDir -ChildPath 'appsettings.json'))) {
    Stop-Build 'Published appsettings.json was not found.'
}

Write-Host 'Publishing Avalonia desktop applications for linux-x64...'
foreach ($App in $DesktopProjects) {
    $ProjectName = $App.Name
    $ProjectFile = Join-Path -Path $Root -ChildPath "$ProjectName/$ProjectName.csproj"
    $AppTempDir = Join-Path -Path $TempDir -ChildPath $ProjectName
    $AppOutputDir = Join-Path -Path $OutputDir -ChildPath "Projects/$ProjectName"

    if (-not (Test-Path -LiteralPath $ProjectFile)) {
        Stop-Build "Desktop project was not found: $ProjectFile"
    }

    New-Item -ItemType Directory -Force -Path $AppTempDir, $AppOutputDir | Out-Null
    Write-Host "Publishing $ProjectName..."
    & dotnet publish $ProjectFile `
        --configuration Release `
        --runtime linux-x64 `
        --self-contained true `
        -p:UseAppHost=true `
        -p:DebugType=None `
        -p:DebugSymbols=false `
        --output $AppTempDir
    if ($LASTEXITCODE -ne 0) { Stop-Build "dotnet publish failed for $ProjectName." }

    $AppExecutable = Join-Path -Path $AppTempDir -ChildPath $App.Executable
    if (-not (Test-Path -LiteralPath $AppExecutable)) {
        Stop-Build "Published executable was not found: $AppExecutable"
    }

    Get-ChildItem -LiteralPath $AppTempDir -Force | ForEach-Object {
        Copy-Item -LiteralPath $_.FullName -Destination $AppOutputDir -Recurse -Force
    }
}

Write-Host '[4/5] Copying GUI installer, runtime files and Markdown documentation...'
$SetupCopies = @(
    @{ Source = 'Scripts/install-adl-gui.sh'; Destination = 'install-adl-gui.sh' },
    @{ Source = 'Scripts/install-adl-gui-root.sh'; Destination = 'install-adl-gui-root.sh' },
    @{ Source = 'Scripts/install-adl-prerequisites.sh'; Destination = 'install-adl-prerequisites.sh' },
    @{ Source = 'Scripts/install-adl-server.sh'; Destination = 'install-adl-server.sh' },
    @{ Source = 'Scripts/run-adl-server.sh'; Destination = 'run-adl-server.sh' },
    @{ Source = 'Scripts/run-adl-server-session.sh'; Destination = 'run-adl-server-session.sh' },
    @{ Source = 'Scripts/open-adl-server-terminal.sh'; Destination = 'open-adl-server-terminal.sh' }
)
foreach ($Item in $SetupCopies) {
    Copy-Item -LiteralPath (Join-Path -Path $LinuxServerDir -ChildPath $Item.Source) `
        -Destination (Join-Path -Path $SetupDir -ChildPath $Item.Destination) -Force
}

Copy-Item -LiteralPath (Join-Path -Path $LinuxServerDir -ChildPath 'README.md') `
    -Destination (Join-Path -Path $OutputDir -ChildPath 'README.md') -Force
Copy-Item -LiteralPath (Join-Path -Path $LinuxServerDir -ChildPath 'Documentation/INSTALLATION-GUIDE-RU.md') `
    -Destination (Join-Path -Path $SetupDir -ChildPath 'INSTALLATION-GUIDE-RU.md') -Force

Write-Host '[5/5] Creating ZIP with Linux executable permissions...'
New-ReleaseZip -SourceDirectory $OutputDir -DestinationZip $ZipPath

Write-Host 'Publication completed successfully.' -ForegroundColor Green
Write-Host "Package directory: $OutputDir"
Write-Host "ZIP archive: $ZipPath"
Write-Host "Launcher inside package: $LauncherPackageName"
Write-Host 'Executable permissions are stored in the ZIP for ADL.Server, desktop apps, install-adl and Setup/*.sh.'
 -or
                $relativePath -match '^Setup/.*\.sh
            )
            # Unix regular-file type (0100000) plus 0755 or 0644.
            $unixMode = if ($isExecutable) { 0x81ED } else { 0x81A4 }
            $modeAsUInt32 = [uint32]([long]$unixMode * 65536)
            $entry.ExternalAttributes = [System.BitConverter]::ToInt32(
                [System.BitConverter]::GetBytes($modeAsUInt32),
                0
            )

            $inputStream = $null
            $entryStream = $null
            try {
                $inputStream = [System.IO.File]::OpenRead($file.FullName)
                $entryStream = $entry.Open()
                $inputStream.CopyTo($entryStream)
            }
            finally {
                if ($entryStream) { $entryStream.Dispose() }
                if ($inputStream) { $inputStream.Dispose() }
            }
        }
    }
    finally {
        if ($archive) { $archive.Dispose() }
        if ($zipStream) { $zipStream.Dispose() }
    }
}

if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) {
    Stop-Build '.NET SDK was not found.'
}
if (-not (Test-Path -LiteralPath $ServerProject)) {
    Stop-Build "Project was not found: $ServerProject"
}
if (-not (Test-Path -LiteralPath $LinuxServerDir)) {
    Stop-Build "LinuxServer directory was not found: $LinuxServerDir"
}

# The first-run launcher is a native Linux ELF executable, not a .desktop file.
# GNOME Files opens loose .desktop files as text instead of executing them.
$LauncherSource = Join-Path -Path $LinuxServerDir -ChildPath 'Launcher/install-adl'
if (-not (Test-Path -LiteralPath $LauncherSource)) {
    Stop-Build "Native Linux installer launcher was not found: $LauncherSource"
}
$LauncherBytes = [System.IO.File]::ReadAllBytes($LauncherSource)
if ($LauncherBytes.Length -lt 4 -or $LauncherBytes[0] -ne 0x7F -or
    $LauncherBytes[1] -ne 0x45 -or $LauncherBytes[2] -ne 0x4C -or $LauncherBytes[3] -ne 0x46) {
    Stop-Build "Installer launcher is not a Linux ELF executable: $LauncherSource"
}

$SdkVersion = (& dotnet --version).Trim()
if ($LASTEXITCODE -ne 0 -or $SdkVersion -notmatch '^(10|11)\.') {
    Stop-Build "Required .NET SDK 10 or 11. Detected: $SdkVersion"
}

$RequiredLinuxFiles = @(
    $LauncherSource,
    (Join-Path -Path $LinuxServerDir -ChildPath 'Launcher/install-adl.c'),
    (Join-Path -Path $LinuxServerDir -ChildPath 'Scripts/install-adl-gui.sh'),
    (Join-Path -Path $LinuxServerDir -ChildPath 'Scripts/install-adl-gui-root.sh'),
    (Join-Path -Path $LinuxServerDir -ChildPath 'Scripts/install-adl-prerequisites.sh'),
    (Join-Path -Path $LinuxServerDir -ChildPath 'Scripts/install-adl-server.sh'),
    (Join-Path -Path $LinuxServerDir -ChildPath 'Scripts/run-adl-server.sh'),
    (Join-Path -Path $LinuxServerDir -ChildPath 'Scripts/run-adl-server-session.sh'),
    (Join-Path -Path $LinuxServerDir -ChildPath 'Scripts/open-adl-server-terminal.sh'),
    (Join-Path -Path $LinuxServerDir -ChildPath 'README.md'),
    (Join-Path -Path $LinuxServerDir -ChildPath 'Documentation/INSTALLATION-GUIDE-RU.md')
)
foreach ($File in $RequiredLinuxFiles) {
    if (-not (Test-Path -LiteralPath $File)) {
        Stop-Build "Required Linux file was not found: $File"
    }
}

Write-Host '[1/5] Cleaning previous publication...'
if (Test-Path -LiteralPath $OutputDir) { Remove-Item -LiteralPath $OutputDir -Recurse -Force }
if (Test-Path -LiteralPath $TempDir) { Remove-Item -LiteralPath $TempDir -Recurse -Force }
if (Test-Path -LiteralPath $ZipPath) { Remove-Item -LiteralPath $ZipPath -Force }
New-Item -ItemType Directory -Force -Path $ContentDir, $TempDir, $SetupDir | Out-Null

Write-Host '[2/5] Publishing ADL.Server for linux-x64...'
& dotnet publish $ServerProject `
    --configuration Release `
    --runtime linux-x64 `
    --self-contained true `
    -p:PublishSingleFile=true `
    -p:IncludeNativeLibrariesForSelfExtract=true `
    -p:DebugType=None `
    -p:DebugSymbols=false `
    --output $TempDir
if ($LASTEXITCODE -ne 0) { Stop-Build 'dotnet publish failed.' }

$PublishedApp = Join-Path -Path $TempDir -ChildPath 'ADL.Server'
$PublishedWebRoot = Join-Path -Path $TempDir -ChildPath 'wwwroot'
if (-not (Test-Path -LiteralPath $PublishedApp)) { Stop-Build 'Published ADL.Server executable was not found.' }
if (-not (Test-Path -LiteralPath $PublishedWebRoot)) { Stop-Build 'Published wwwroot directory was not found.' }

Write-Host '[3/5] Preparing application files...'
Get-ChildItem -LiteralPath $TempDir -Force | ForEach-Object {
    Copy-Item -LiteralPath $_.FullName -Destination $ContentDir -Recurse -Force
}
Copy-Item -LiteralPath $PublishedApp -Destination (Join-Path -Path $OutputDir -ChildPath 'ADL.Server') -Force
Remove-Item (Join-Path -Path $ContentDir -ChildPath 'ADL.Server') -Force -ErrorAction SilentlyContinue

# Never ship local database credentials or development data.
$LocalDataDir = Join-Path -Path $ContentDir -ChildPath 'data'
$LocalDatabaseSettings = Join-Path -Path $ContentDir -ChildPath 'database-settings.json'
if (Test-Path -LiteralPath $LocalDataDir) { Remove-Item -LiteralPath $LocalDataDir -Recurse -Force }
if (Test-Path -LiteralPath $LocalDatabaseSettings) { Remove-Item -LiteralPath $LocalDatabaseSettings -Force }

$MudBlazorCss = Join-Path -Path $ContentDir -ChildPath 'wwwroot/_content/MudBlazor/MudBlazor.min.css'
if (-not (Test-Path -LiteralPath $MudBlazorCss)) { Stop-Build "MudBlazor static resource was not found: $MudBlazorCss" }
if (-not (Test-Path -LiteralPath (Join-Path -Path $ContentDir -ChildPath 'appsettings.json'))) {
    Stop-Build 'Published appsettings.json was not found.'
}

Write-Host '[4/5] Copying GUI installer, runtime files and Markdown documentation...'
$SetupCopies = @(
    @{ Source = 'Scripts/install-adl-gui.sh'; Destination = 'install-adl-gui.sh' },
    @{ Source = 'Scripts/install-adl-gui-root.sh'; Destination = 'install-adl-gui-root.sh' },
    @{ Source = 'Scripts/install-adl-prerequisites.sh'; Destination = 'install-adl-prerequisites.sh' },
    @{ Source = 'Scripts/install-adl-server.sh'; Destination = 'install-adl-server.sh' },
    @{ Source = 'Scripts/run-adl-server.sh'; Destination = 'run-adl-server.sh' },
    @{ Source = 'Scripts/run-adl-server-session.sh'; Destination = 'run-adl-server-session.sh' },
    @{ Source = 'Scripts/open-adl-server-terminal.sh'; Destination = 'open-adl-server-terminal.sh' }
)
foreach ($Item in $SetupCopies) {
    Copy-Item -LiteralPath (Join-Path -Path $LinuxServerDir -ChildPath $Item.Source) `
        -Destination (Join-Path -Path $SetupDir -ChildPath $Item.Destination) -Force
}

Copy-Item -LiteralPath (Join-Path -Path $LinuxServerDir -ChildPath 'README.md') `
    -Destination (Join-Path -Path $OutputDir -ChildPath 'README.md') -Force
Copy-Item -LiteralPath (Join-Path -Path $LinuxServerDir -ChildPath 'Documentation/INSTALLATION-GUIDE-RU.md') `
    -Destination (Join-Path -Path $SetupDir -ChildPath 'INSTALLATION-GUIDE-RU.md') -Force

Write-Host '[5/5] Creating ZIP with Linux executable permissions...'
New-ReleaseZip -SourceDirectory $OutputDir -DestinationZip $ZipPath

Write-Host 'Publication completed successfully.' -ForegroundColor Green
Write-Host "Package directory: $OutputDir"
Write-Host "ZIP archive: $ZipPath"
Write-Host "Launcher inside package: $LauncherPackageName"
Write-Host 'Executable permissions are stored in the ZIP for ADL.Server, install-adl and Setup/*.sh.'

            )
            # Unix regular-file type (0100000) plus 0755 or 0644.
            $unixMode = if ($isExecutable) { 0x81ED } else { 0x81A4 }
            $modeAsUInt32 = [uint32]([long]$unixMode * 65536)
            $entry.ExternalAttributes = [System.BitConverter]::ToInt32(
                [System.BitConverter]::GetBytes($modeAsUInt32),
                0
            )

            $inputStream = $null
            $entryStream = $null
            try {
                $inputStream = [System.IO.File]::OpenRead($file.FullName)
                $entryStream = $entry.Open()
                $inputStream.CopyTo($entryStream)
            }
            finally {
                if ($entryStream) { $entryStream.Dispose() }
                if ($inputStream) { $inputStream.Dispose() }
            }
        }
    }
    finally {
        if ($archive) { $archive.Dispose() }
        if ($zipStream) { $zipStream.Dispose() }
    }
}

if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) {
    Stop-Build '.NET SDK was not found.'
}
if (-not (Test-Path -LiteralPath $ServerProject)) {
    Stop-Build "Project was not found: $ServerProject"
}
if (-not (Test-Path -LiteralPath $LinuxServerDir)) {
    Stop-Build "LinuxServer directory was not found: $LinuxServerDir"
}

# The first-run launcher is a native Linux ELF executable, not a .desktop file.
# GNOME Files opens loose .desktop files as text instead of executing them.
$LauncherSource = Join-Path -Path $LinuxServerDir -ChildPath 'Launcher/install-adl'
if (-not (Test-Path -LiteralPath $LauncherSource)) {
    Stop-Build "Native Linux installer launcher was not found: $LauncherSource"
}
$LauncherBytes = [System.IO.File]::ReadAllBytes($LauncherSource)
if ($LauncherBytes.Length -lt 4 -or $LauncherBytes[0] -ne 0x7F -or
    $LauncherBytes[1] -ne 0x45 -or $LauncherBytes[2] -ne 0x4C -or $LauncherBytes[3] -ne 0x46) {
    Stop-Build "Installer launcher is not a Linux ELF executable: $LauncherSource"
}

$SdkVersion = (& dotnet --version).Trim()
if ($LASTEXITCODE -ne 0 -or $SdkVersion -notmatch '^(10|11)\.') {
    Stop-Build "Required .NET SDK 10 or 11. Detected: $SdkVersion"
}

$RequiredLinuxFiles = @(
    $LauncherSource,
    (Join-Path -Path $LinuxServerDir -ChildPath 'Launcher/install-adl.c'),
    (Join-Path -Path $LinuxServerDir -ChildPath 'Scripts/install-adl-gui.sh'),
    (Join-Path -Path $LinuxServerDir -ChildPath 'Scripts/install-adl-gui-root.sh'),
    (Join-Path -Path $LinuxServerDir -ChildPath 'Scripts/install-adl-prerequisites.sh'),
    (Join-Path -Path $LinuxServerDir -ChildPath 'Scripts/install-adl-server.sh'),
    (Join-Path -Path $LinuxServerDir -ChildPath 'Scripts/run-adl-server.sh'),
    (Join-Path -Path $LinuxServerDir -ChildPath 'Scripts/run-adl-server-session.sh'),
    (Join-Path -Path $LinuxServerDir -ChildPath 'Scripts/open-adl-server-terminal.sh'),
    (Join-Path -Path $LinuxServerDir -ChildPath 'README.md'),
    (Join-Path -Path $LinuxServerDir -ChildPath 'Documentation/INSTALLATION-GUIDE-RU.md')
)
foreach ($File in $RequiredLinuxFiles) {
    if (-not (Test-Path -LiteralPath $File)) {
        Stop-Build "Required Linux file was not found: $File"
    }
}

Write-Host '[1/5] Cleaning previous publication...'
if (Test-Path -LiteralPath $OutputDir) { Remove-Item -LiteralPath $OutputDir -Recurse -Force }
if (Test-Path -LiteralPath $TempDir) { Remove-Item -LiteralPath $TempDir -Recurse -Force }
if (Test-Path -LiteralPath $ZipPath) { Remove-Item -LiteralPath $ZipPath -Force }
New-Item -ItemType Directory -Force -Path $ContentDir, $TempDir, $SetupDir | Out-Null

Write-Host '[2/5] Publishing ADL.Server for linux-x64...'
& dotnet publish $ServerProject `
    --configuration Release `
    --runtime linux-x64 `
    --self-contained true `
    -p:PublishSingleFile=true `
    -p:IncludeNativeLibrariesForSelfExtract=true `
    -p:DebugType=None `
    -p:DebugSymbols=false `
    --output $TempDir
if ($LASTEXITCODE -ne 0) { Stop-Build 'dotnet publish failed.' }

$PublishedApp = Join-Path -Path $TempDir -ChildPath 'ADL.Server'
$PublishedWebRoot = Join-Path -Path $TempDir -ChildPath 'wwwroot'
if (-not (Test-Path -LiteralPath $PublishedApp)) { Stop-Build 'Published ADL.Server executable was not found.' }
if (-not (Test-Path -LiteralPath $PublishedWebRoot)) { Stop-Build 'Published wwwroot directory was not found.' }

Write-Host '[3/5] Preparing application files...'
Get-ChildItem -LiteralPath $TempDir -Force | ForEach-Object {
    Copy-Item -LiteralPath $_.FullName -Destination $ContentDir -Recurse -Force
}
Copy-Item -LiteralPath $PublishedApp -Destination (Join-Path -Path $OutputDir -ChildPath 'ADL.Server') -Force
Remove-Item (Join-Path -Path $ContentDir -ChildPath 'ADL.Server') -Force -ErrorAction SilentlyContinue

# Never ship local database credentials or development data.
$LocalDataDir = Join-Path -Path $ContentDir -ChildPath 'data'
$LocalDatabaseSettings = Join-Path -Path $ContentDir -ChildPath 'database-settings.json'
if (Test-Path -LiteralPath $LocalDataDir) { Remove-Item -LiteralPath $LocalDataDir -Recurse -Force }
if (Test-Path -LiteralPath $LocalDatabaseSettings) { Remove-Item -LiteralPath $LocalDatabaseSettings -Force }

$MudBlazorCss = Join-Path -Path $ContentDir -ChildPath 'wwwroot/_content/MudBlazor/MudBlazor.min.css'
if (-not (Test-Path -LiteralPath $MudBlazorCss)) { Stop-Build "MudBlazor static resource was not found: $MudBlazorCss" }
if (-not (Test-Path -LiteralPath (Join-Path -Path $ContentDir -ChildPath 'appsettings.json'))) {
    Stop-Build 'Published appsettings.json was not found.'
}

Write-Host '[4/5] Copying GUI installer, runtime files and Markdown documentation...'
$SetupCopies = @(
    @{ Source = 'Scripts/install-adl-gui.sh'; Destination = 'install-adl-gui.sh' },
    @{ Source = 'Scripts/install-adl-gui-root.sh'; Destination = 'install-adl-gui-root.sh' },
    @{ Source = 'Scripts/install-adl-prerequisites.sh'; Destination = 'install-adl-prerequisites.sh' },
    @{ Source = 'Scripts/install-adl-server.sh'; Destination = 'install-adl-server.sh' },
    @{ Source = 'Scripts/run-adl-server.sh'; Destination = 'run-adl-server.sh' },
    @{ Source = 'Scripts/run-adl-server-session.sh'; Destination = 'run-adl-server-session.sh' },
    @{ Source = 'Scripts/open-adl-server-terminal.sh'; Destination = 'open-adl-server-terminal.sh' }
)
foreach ($Item in $SetupCopies) {
    Copy-Item -LiteralPath (Join-Path -Path $LinuxServerDir -ChildPath $Item.Source) `
        -Destination (Join-Path -Path $SetupDir -ChildPath $Item.Destination) -Force
}

Copy-Item -LiteralPath (Join-Path -Path $LinuxServerDir -ChildPath 'README.md') `
    -Destination (Join-Path -Path $OutputDir -ChildPath 'README.md') -Force
Copy-Item -LiteralPath (Join-Path -Path $LinuxServerDir -ChildPath 'Documentation/INSTALLATION-GUIDE-RU.md') `
    -Destination (Join-Path -Path $SetupDir -ChildPath 'INSTALLATION-GUIDE-RU.md') -Force

Write-Host '[5/5] Creating ZIP with Linux executable permissions...'
New-ReleaseZip -SourceDirectory $OutputDir -DestinationZip $ZipPath

Write-Host 'Publication completed successfully.' -ForegroundColor Green
Write-Host "Package directory: $OutputDir"
Write-Host "ZIP archive: $ZipPath"
Write-Host "Launcher inside package: $LauncherPackageName"
Write-Host 'Executable permissions are stored in the ZIP for ADL.Server, install-adl and Setup/*.sh.'

            )
            # Unix regular-file type (0100000) plus 0755 or 0644.
            $unixMode = if ($isExecutable) { 0x81ED } else { 0x81A4 }
            $modeAsUInt32 = [uint32]([long]$unixMode * 65536)
            $entry.ExternalAttributes = [System.BitConverter]::ToInt32(
                [System.BitConverter]::GetBytes($modeAsUInt32),
                0
            )

            $inputStream = $null
            $entryStream = $null
            try {
                $inputStream = [System.IO.File]::OpenRead($file.FullName)
                $entryStream = $entry.Open()
                $inputStream.CopyTo($entryStream)
            }
            finally {
                if ($entryStream) { $entryStream.Dispose() }
                if ($inputStream) { $inputStream.Dispose() }
            }
        }
    }
    finally {
        if ($archive) { $archive.Dispose() }
        if ($zipStream) { $zipStream.Dispose() }
    }
}

if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) {
    Stop-Build '.NET SDK was not found.'
}
if (-not (Test-Path -LiteralPath $ServerProject)) {
    Stop-Build "Project was not found: $ServerProject"
}
if (-not (Test-Path -LiteralPath $LinuxServerDir)) {
    Stop-Build "LinuxServer directory was not found: $LinuxServerDir"
}

# The first-run launcher is a native Linux ELF executable, not a .desktop file.
# GNOME Files opens loose .desktop files as text instead of executing them.
$LauncherSource = Join-Path -Path $LinuxServerDir -ChildPath 'Launcher/install-adl'
if (-not (Test-Path -LiteralPath $LauncherSource)) {
    Stop-Build "Native Linux installer launcher was not found: $LauncherSource"
}
$LauncherBytes = [System.IO.File]::ReadAllBytes($LauncherSource)
if ($LauncherBytes.Length -lt 4 -or $LauncherBytes[0] -ne 0x7F -or
    $LauncherBytes[1] -ne 0x45 -or $LauncherBytes[2] -ne 0x4C -or $LauncherBytes[3] -ne 0x46) {
    Stop-Build "Installer launcher is not a Linux ELF executable: $LauncherSource"
}

$SdkVersion = (& dotnet --version).Trim()
if ($LASTEXITCODE -ne 0 -or $SdkVersion -notmatch '^(10|11)\.') {
    Stop-Build "Required .NET SDK 10 or 11. Detected: $SdkVersion"
}

$RequiredLinuxFiles = @(
    $LauncherSource,
    (Join-Path -Path $LinuxServerDir -ChildPath 'Launcher/install-adl.c'),
    (Join-Path -Path $LinuxServerDir -ChildPath 'Scripts/install-adl-gui.sh'),
    (Join-Path -Path $LinuxServerDir -ChildPath 'Scripts/install-adl-gui-root.sh'),
    (Join-Path -Path $LinuxServerDir -ChildPath 'Scripts/install-adl-prerequisites.sh'),
    (Join-Path -Path $LinuxServerDir -ChildPath 'Scripts/install-adl-server.sh'),
    (Join-Path -Path $LinuxServerDir -ChildPath 'Scripts/run-adl-server.sh'),
    (Join-Path -Path $LinuxServerDir -ChildPath 'Scripts/run-adl-server-session.sh'),
    (Join-Path -Path $LinuxServerDir -ChildPath 'Scripts/open-adl-server-terminal.sh'),
    (Join-Path -Path $LinuxServerDir -ChildPath 'README.md'),
    (Join-Path -Path $LinuxServerDir -ChildPath 'Documentation/INSTALLATION-GUIDE-RU.md')
)
foreach ($File in $RequiredLinuxFiles) {
    if (-not (Test-Path -LiteralPath $File)) {
        Stop-Build "Required Linux file was not found: $File"
    }
}

Write-Host '[1/5] Cleaning previous publication...'
if (Test-Path -LiteralPath $OutputDir) { Remove-Item -LiteralPath $OutputDir -Recurse -Force }
if (Test-Path -LiteralPath $TempDir) { Remove-Item -LiteralPath $TempDir -Recurse -Force }
if (Test-Path -LiteralPath $ZipPath) { Remove-Item -LiteralPath $ZipPath -Force }
New-Item -ItemType Directory -Force -Path $ContentDir, $TempDir, $SetupDir | Out-Null

Write-Host '[2/5] Publishing ADL.Server for linux-x64...'
& dotnet publish $ServerProject `
    --configuration Release `
    --runtime linux-x64 `
    --self-contained true `
    -p:PublishSingleFile=true `
    -p:IncludeNativeLibrariesForSelfExtract=true `
    -p:DebugType=None `
    -p:DebugSymbols=false `
    --output $TempDir
if ($LASTEXITCODE -ne 0) { Stop-Build 'dotnet publish failed.' }

$PublishedApp = Join-Path -Path $TempDir -ChildPath 'ADL.Server'
$PublishedWebRoot = Join-Path -Path $TempDir -ChildPath 'wwwroot'
if (-not (Test-Path -LiteralPath $PublishedApp)) { Stop-Build 'Published ADL.Server executable was not found.' }
if (-not (Test-Path -LiteralPath $PublishedWebRoot)) { Stop-Build 'Published wwwroot directory was not found.' }

Write-Host '[3/5] Preparing application files...'
Get-ChildItem -LiteralPath $TempDir -Force | ForEach-Object {
    Copy-Item -LiteralPath $_.FullName -Destination $ContentDir -Recurse -Force
}
Copy-Item -LiteralPath $PublishedApp -Destination (Join-Path -Path $OutputDir -ChildPath 'ADL.Server') -Force
Remove-Item (Join-Path -Path $ContentDir -ChildPath 'ADL.Server') -Force -ErrorAction SilentlyContinue

# Never ship local database credentials or development data.
$LocalDataDir = Join-Path -Path $ContentDir -ChildPath 'data'
$LocalDatabaseSettings = Join-Path -Path $ContentDir -ChildPath 'database-settings.json'
if (Test-Path -LiteralPath $LocalDataDir) { Remove-Item -LiteralPath $LocalDataDir -Recurse -Force }
if (Test-Path -LiteralPath $LocalDatabaseSettings) { Remove-Item -LiteralPath $LocalDatabaseSettings -Force }

$MudBlazorCss = Join-Path -Path $ContentDir -ChildPath 'wwwroot/_content/MudBlazor/MudBlazor.min.css'
if (-not (Test-Path -LiteralPath $MudBlazorCss)) { Stop-Build "MudBlazor static resource was not found: $MudBlazorCss" }
if (-not (Test-Path -LiteralPath (Join-Path -Path $ContentDir -ChildPath 'appsettings.json'))) {
    Stop-Build 'Published appsettings.json was not found.'
}

Write-Host 'Publishing Avalonia desktop applications for linux-x64...'
foreach ($App in $DesktopProjects) {
    $ProjectName = $App.Name
    $ProjectFile = Join-Path -Path $Root -ChildPath "$ProjectName/$ProjectName.csproj"
    $AppTempDir = Join-Path -Path $TempDir -ChildPath $ProjectName
    $AppOutputDir = Join-Path -Path $OutputDir -ChildPath "Projects/$ProjectName"

    if (-not (Test-Path -LiteralPath $ProjectFile)) {
        Stop-Build "Desktop project was not found: $ProjectFile"
    }

    New-Item -ItemType Directory -Force -Path $AppTempDir, $AppOutputDir | Out-Null
    Write-Host "Publishing $ProjectName..."
    & dotnet publish $ProjectFile `
        --configuration Release `
        --runtime linux-x64 `
        --self-contained true `
        -p:UseAppHost=true `
        -p:DebugType=None `
        -p:DebugSymbols=false `
        --output $AppTempDir
    if ($LASTEXITCODE -ne 0) { Stop-Build "dotnet publish failed for $ProjectName." }

    $AppExecutable = Join-Path -Path $AppTempDir -ChildPath $App.Executable
    if (-not (Test-Path -LiteralPath $AppExecutable)) {
        Stop-Build "Published executable was not found: $AppExecutable"
    }

    Get-ChildItem -LiteralPath $AppTempDir -Force | ForEach-Object {
        Copy-Item -LiteralPath $_.FullName -Destination $AppOutputDir -Recurse -Force
    }
}

Write-Host '[4/5] Copying GUI installer, runtime files and Markdown documentation...'
$SetupCopies = @(
    @{ Source = 'Scripts/install-adl-gui.sh'; Destination = 'install-adl-gui.sh' },
    @{ Source = 'Scripts/install-adl-gui-root.sh'; Destination = 'install-adl-gui-root.sh' },
    @{ Source = 'Scripts/install-adl-prerequisites.sh'; Destination = 'install-adl-prerequisites.sh' },
    @{ Source = 'Scripts/install-adl-server.sh'; Destination = 'install-adl-server.sh' },
    @{ Source = 'Scripts/run-adl-server.sh'; Destination = 'run-adl-server.sh' },
    @{ Source = 'Scripts/run-adl-server-session.sh'; Destination = 'run-adl-server-session.sh' },
    @{ Source = 'Scripts/open-adl-server-terminal.sh'; Destination = 'open-adl-server-terminal.sh' }
)
foreach ($Item in $SetupCopies) {
    Copy-Item -LiteralPath (Join-Path -Path $LinuxServerDir -ChildPath $Item.Source) `
        -Destination (Join-Path -Path $SetupDir -ChildPath $Item.Destination) -Force
}

Copy-Item -LiteralPath (Join-Path -Path $LinuxServerDir -ChildPath 'README.md') `
    -Destination (Join-Path -Path $OutputDir -ChildPath 'README.md') -Force
Copy-Item -LiteralPath (Join-Path -Path $LinuxServerDir -ChildPath 'Documentation/INSTALLATION-GUIDE-RU.md') `
    -Destination (Join-Path -Path $SetupDir -ChildPath 'INSTALLATION-GUIDE-RU.md') -Force

Write-Host '[5/5] Creating ZIP with Linux executable permissions...'
New-ReleaseZip -SourceDirectory $OutputDir -DestinationZip $ZipPath

Write-Host 'Publication completed successfully.' -ForegroundColor Green
Write-Host "Package directory: $OutputDir"
Write-Host "ZIP archive: $ZipPath"
Write-Host "Launcher inside package: $LauncherPackageName"
Write-Host 'Executable permissions are stored in the ZIP for ADL.Server, desktop apps, install-adl and Setup/*.sh.'
 -or
                $relativePath -match '^Setup/.*\.sh
            )
            # Unix regular-file type (0100000) plus 0755 or 0644.
            $unixMode = if ($isExecutable) { 0x81ED } else { 0x81A4 }
            $modeAsUInt32 = [uint32]([long]$unixMode * 65536)
            $entry.ExternalAttributes = [System.BitConverter]::ToInt32(
                [System.BitConverter]::GetBytes($modeAsUInt32),
                0
            )

            $inputStream = $null
            $entryStream = $null
            try {
                $inputStream = [System.IO.File]::OpenRead($file.FullName)
                $entryStream = $entry.Open()
                $inputStream.CopyTo($entryStream)
            }
            finally {
                if ($entryStream) { $entryStream.Dispose() }
                if ($inputStream) { $inputStream.Dispose() }
            }
        }
    }
    finally {
        if ($archive) { $archive.Dispose() }
        if ($zipStream) { $zipStream.Dispose() }
    }
}

if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) {
    Stop-Build '.NET SDK was not found.'
}
if (-not (Test-Path -LiteralPath $ServerProject)) {
    Stop-Build "Project was not found: $ServerProject"
}
if (-not (Test-Path -LiteralPath $LinuxServerDir)) {
    Stop-Build "LinuxServer directory was not found: $LinuxServerDir"
}

# The first-run launcher is a native Linux ELF executable, not a .desktop file.
# GNOME Files opens loose .desktop files as text instead of executing them.
$LauncherSource = Join-Path -Path $LinuxServerDir -ChildPath 'Launcher/install-adl'
if (-not (Test-Path -LiteralPath $LauncherSource)) {
    Stop-Build "Native Linux installer launcher was not found: $LauncherSource"
}
$LauncherBytes = [System.IO.File]::ReadAllBytes($LauncherSource)
if ($LauncherBytes.Length -lt 4 -or $LauncherBytes[0] -ne 0x7F -or
    $LauncherBytes[1] -ne 0x45 -or $LauncherBytes[2] -ne 0x4C -or $LauncherBytes[3] -ne 0x46) {
    Stop-Build "Installer launcher is not a Linux ELF executable: $LauncherSource"
}

$SdkVersion = (& dotnet --version).Trim()
if ($LASTEXITCODE -ne 0 -or $SdkVersion -notmatch '^(10|11)\.') {
    Stop-Build "Required .NET SDK 10 or 11. Detected: $SdkVersion"
}

$RequiredLinuxFiles = @(
    $LauncherSource,
    (Join-Path -Path $LinuxServerDir -ChildPath 'Launcher/install-adl.c'),
    (Join-Path -Path $LinuxServerDir -ChildPath 'Scripts/install-adl-gui.sh'),
    (Join-Path -Path $LinuxServerDir -ChildPath 'Scripts/install-adl-gui-root.sh'),
    (Join-Path -Path $LinuxServerDir -ChildPath 'Scripts/install-adl-prerequisites.sh'),
    (Join-Path -Path $LinuxServerDir -ChildPath 'Scripts/install-adl-server.sh'),
    (Join-Path -Path $LinuxServerDir -ChildPath 'Scripts/run-adl-server.sh'),
    (Join-Path -Path $LinuxServerDir -ChildPath 'Scripts/run-adl-server-session.sh'),
    (Join-Path -Path $LinuxServerDir -ChildPath 'Scripts/open-adl-server-terminal.sh'),
    (Join-Path -Path $LinuxServerDir -ChildPath 'README.md'),
    (Join-Path -Path $LinuxServerDir -ChildPath 'Documentation/INSTALLATION-GUIDE-RU.md')
)
foreach ($File in $RequiredLinuxFiles) {
    if (-not (Test-Path -LiteralPath $File)) {
        Stop-Build "Required Linux file was not found: $File"
    }
}

Write-Host '[1/5] Cleaning previous publication...'
if (Test-Path -LiteralPath $OutputDir) { Remove-Item -LiteralPath $OutputDir -Recurse -Force }
if (Test-Path -LiteralPath $TempDir) { Remove-Item -LiteralPath $TempDir -Recurse -Force }
if (Test-Path -LiteralPath $ZipPath) { Remove-Item -LiteralPath $ZipPath -Force }
New-Item -ItemType Directory -Force -Path $ContentDir, $TempDir, $SetupDir | Out-Null

Write-Host '[2/5] Publishing ADL.Server for linux-x64...'
& dotnet publish $ServerProject `
    --configuration Release `
    --runtime linux-x64 `
    --self-contained true `
    -p:PublishSingleFile=true `
    -p:IncludeNativeLibrariesForSelfExtract=true `
    -p:DebugType=None `
    -p:DebugSymbols=false `
    --output $TempDir
if ($LASTEXITCODE -ne 0) { Stop-Build 'dotnet publish failed.' }

$PublishedApp = Join-Path -Path $TempDir -ChildPath 'ADL.Server'
$PublishedWebRoot = Join-Path -Path $TempDir -ChildPath 'wwwroot'
if (-not (Test-Path -LiteralPath $PublishedApp)) { Stop-Build 'Published ADL.Server executable was not found.' }
if (-not (Test-Path -LiteralPath $PublishedWebRoot)) { Stop-Build 'Published wwwroot directory was not found.' }

Write-Host '[3/5] Preparing application files...'
Get-ChildItem -LiteralPath $TempDir -Force | ForEach-Object {
    Copy-Item -LiteralPath $_.FullName -Destination $ContentDir -Recurse -Force
}
Copy-Item -LiteralPath $PublishedApp -Destination (Join-Path -Path $OutputDir -ChildPath 'ADL.Server') -Force
Remove-Item (Join-Path -Path $ContentDir -ChildPath 'ADL.Server') -Force -ErrorAction SilentlyContinue

# Never ship local database credentials or development data.
$LocalDataDir = Join-Path -Path $ContentDir -ChildPath 'data'
$LocalDatabaseSettings = Join-Path -Path $ContentDir -ChildPath 'database-settings.json'
if (Test-Path -LiteralPath $LocalDataDir) { Remove-Item -LiteralPath $LocalDataDir -Recurse -Force }
if (Test-Path -LiteralPath $LocalDatabaseSettings) { Remove-Item -LiteralPath $LocalDatabaseSettings -Force }

$MudBlazorCss = Join-Path -Path $ContentDir -ChildPath 'wwwroot/_content/MudBlazor/MudBlazor.min.css'
if (-not (Test-Path -LiteralPath $MudBlazorCss)) { Stop-Build "MudBlazor static resource was not found: $MudBlazorCss" }
if (-not (Test-Path -LiteralPath (Join-Path -Path $ContentDir -ChildPath 'appsettings.json'))) {
    Stop-Build 'Published appsettings.json was not found.'
}

Write-Host '[4/5] Copying GUI installer, runtime files and Markdown documentation...'
$SetupCopies = @(
    @{ Source = 'Scripts/install-adl-gui.sh'; Destination = 'install-adl-gui.sh' },
    @{ Source = 'Scripts/install-adl-gui-root.sh'; Destination = 'install-adl-gui-root.sh' },
    @{ Source = 'Scripts/install-adl-prerequisites.sh'; Destination = 'install-adl-prerequisites.sh' },
    @{ Source = 'Scripts/install-adl-server.sh'; Destination = 'install-adl-server.sh' },
    @{ Source = 'Scripts/run-adl-server.sh'; Destination = 'run-adl-server.sh' },
    @{ Source = 'Scripts/run-adl-server-session.sh'; Destination = 'run-adl-server-session.sh' },
    @{ Source = 'Scripts/open-adl-server-terminal.sh'; Destination = 'open-adl-server-terminal.sh' }
)
foreach ($Item in $SetupCopies) {
    Copy-Item -LiteralPath (Join-Path -Path $LinuxServerDir -ChildPath $Item.Source) `
        -Destination (Join-Path -Path $SetupDir -ChildPath $Item.Destination) -Force
}

Copy-Item -LiteralPath (Join-Path -Path $LinuxServerDir -ChildPath 'README.md') `
    -Destination (Join-Path -Path $OutputDir -ChildPath 'README.md') -Force
Copy-Item -LiteralPath (Join-Path -Path $LinuxServerDir -ChildPath 'Documentation/INSTALLATION-GUIDE-RU.md') `
    -Destination (Join-Path -Path $SetupDir -ChildPath 'INSTALLATION-GUIDE-RU.md') -Force

Write-Host '[5/5] Creating ZIP with Linux executable permissions...'
New-ReleaseZip -SourceDirectory $OutputDir -DestinationZip $ZipPath

Write-Host 'Publication completed successfully.' -ForegroundColor Green
Write-Host "Package directory: $OutputDir"
Write-Host "ZIP archive: $ZipPath"
Write-Host "Launcher inside package: $LauncherPackageName"
Write-Host 'Executable permissions are stored in the ZIP for ADL.Server, install-adl and Setup/*.sh.'

            )
            # Unix regular-file type (0100000) plus 0755 or 0644.
            $unixMode = if ($isExecutable) { 0x81ED } else { 0x81A4 }
            $modeAsUInt32 = [uint32]([long]$unixMode * 65536)
            $entry.ExternalAttributes = [System.BitConverter]::ToInt32(
                [System.BitConverter]::GetBytes($modeAsUInt32),
                0
            )

            $inputStream = $null
            $entryStream = $null
            try {
                $inputStream = [System.IO.File]::OpenRead($file.FullName)
                $entryStream = $entry.Open()
                $inputStream.CopyTo($entryStream)
            }
            finally {
                if ($entryStream) { $entryStream.Dispose() }
                if ($inputStream) { $inputStream.Dispose() }
            }
        }
    }
    finally {
        if ($archive) { $archive.Dispose() }
        if ($zipStream) { $zipStream.Dispose() }
    }
}

if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) {
    Stop-Build '.NET SDK was not found.'
}
if (-not (Test-Path -LiteralPath $ServerProject)) {
    Stop-Build "Project was not found: $ServerProject"
}
if (-not (Test-Path -LiteralPath $LinuxServerDir)) {
    Stop-Build "LinuxServer directory was not found: $LinuxServerDir"
}

# The first-run launcher is a native Linux ELF executable, not a .desktop file.
# GNOME Files opens loose .desktop files as text instead of executing them.
$LauncherSource = Join-Path -Path $LinuxServerDir -ChildPath 'Launcher/install-adl'
if (-not (Test-Path -LiteralPath $LauncherSource)) {
    Stop-Build "Native Linux installer launcher was not found: $LauncherSource"
}
$LauncherBytes = [System.IO.File]::ReadAllBytes($LauncherSource)
if ($LauncherBytes.Length -lt 4 -or $LauncherBytes[0] -ne 0x7F -or
    $LauncherBytes[1] -ne 0x45 -or $LauncherBytes[2] -ne 0x4C -or $LauncherBytes[3] -ne 0x46) {
    Stop-Build "Installer launcher is not a Linux ELF executable: $LauncherSource"
}

$SdkVersion = (& dotnet --version).Trim()
if ($LASTEXITCODE -ne 0 -or $SdkVersion -notmatch '^(10|11)\.') {
    Stop-Build "Required .NET SDK 10 or 11. Detected: $SdkVersion"
}

$RequiredLinuxFiles = @(
    $LauncherSource,
    (Join-Path -Path $LinuxServerDir -ChildPath 'Launcher/install-adl.c'),
    (Join-Path -Path $LinuxServerDir -ChildPath 'Scripts/install-adl-gui.sh'),
    (Join-Path -Path $LinuxServerDir -ChildPath 'Scripts/install-adl-gui-root.sh'),
    (Join-Path -Path $LinuxServerDir -ChildPath 'Scripts/install-adl-prerequisites.sh'),
    (Join-Path -Path $LinuxServerDir -ChildPath 'Scripts/install-adl-server.sh'),
    (Join-Path -Path $LinuxServerDir -ChildPath 'Scripts/run-adl-server.sh'),
    (Join-Path -Path $LinuxServerDir -ChildPath 'Scripts/run-adl-server-session.sh'),
    (Join-Path -Path $LinuxServerDir -ChildPath 'Scripts/open-adl-server-terminal.sh'),
    (Join-Path -Path $LinuxServerDir -ChildPath 'README.md'),
    (Join-Path -Path $LinuxServerDir -ChildPath 'Documentation/INSTALLATION-GUIDE-RU.md')
)
foreach ($File in $RequiredLinuxFiles) {
    if (-not (Test-Path -LiteralPath $File)) {
        Stop-Build "Required Linux file was not found: $File"
    }
}

Write-Host '[1/5] Cleaning previous publication...'
if (Test-Path -LiteralPath $OutputDir) { Remove-Item -LiteralPath $OutputDir -Recurse -Force }
if (Test-Path -LiteralPath $TempDir) { Remove-Item -LiteralPath $TempDir -Recurse -Force }
if (Test-Path -LiteralPath $ZipPath) { Remove-Item -LiteralPath $ZipPath -Force }
New-Item -ItemType Directory -Force -Path $ContentDir, $TempDir, $SetupDir | Out-Null

Write-Host '[2/5] Publishing ADL.Server for linux-x64...'
& dotnet publish $ServerProject `
    --configuration Release `
    --runtime linux-x64 `
    --self-contained true `
    -p:PublishSingleFile=true `
    -p:IncludeNativeLibrariesForSelfExtract=true `
    -p:DebugType=None `
    -p:DebugSymbols=false `
    --output $TempDir
if ($LASTEXITCODE -ne 0) { Stop-Build 'dotnet publish failed.' }

$PublishedApp = Join-Path -Path $TempDir -ChildPath 'ADL.Server'
$PublishedWebRoot = Join-Path -Path $TempDir -ChildPath 'wwwroot'
if (-not (Test-Path -LiteralPath $PublishedApp)) { Stop-Build 'Published ADL.Server executable was not found.' }
if (-not (Test-Path -LiteralPath $PublishedWebRoot)) { Stop-Build 'Published wwwroot directory was not found.' }

Write-Host '[3/5] Preparing application files...'
Get-ChildItem -LiteralPath $TempDir -Force | ForEach-Object {
    Copy-Item -LiteralPath $_.FullName -Destination $ContentDir -Recurse -Force
}
Copy-Item -LiteralPath $PublishedApp -Destination (Join-Path -Path $OutputDir -ChildPath 'ADL.Server') -Force
Remove-Item (Join-Path -Path $ContentDir -ChildPath 'ADL.Server') -Force -ErrorAction SilentlyContinue

# Never ship local database credentials or development data.
$LocalDataDir = Join-Path -Path $ContentDir -ChildPath 'data'
$LocalDatabaseSettings = Join-Path -Path $ContentDir -ChildPath 'database-settings.json'
if (Test-Path -LiteralPath $LocalDataDir) { Remove-Item -LiteralPath $LocalDataDir -Recurse -Force }
if (Test-Path -LiteralPath $LocalDatabaseSettings) { Remove-Item -LiteralPath $LocalDatabaseSettings -Force }

$MudBlazorCss = Join-Path -Path $ContentDir -ChildPath 'wwwroot/_content/MudBlazor/MudBlazor.min.css'
if (-not (Test-Path -LiteralPath $MudBlazorCss)) { Stop-Build "MudBlazor static resource was not found: $MudBlazorCss" }
if (-not (Test-Path -LiteralPath (Join-Path -Path $ContentDir -ChildPath 'appsettings.json'))) {
    Stop-Build 'Published appsettings.json was not found.'
}

Write-Host '[4/5] Copying GUI installer, runtime files and Markdown documentation...'
$SetupCopies = @(
    @{ Source = 'Scripts/install-adl-gui.sh'; Destination = 'install-adl-gui.sh' },
    @{ Source = 'Scripts/install-adl-gui-root.sh'; Destination = 'install-adl-gui-root.sh' },
    @{ Source = 'Scripts/install-adl-prerequisites.sh'; Destination = 'install-adl-prerequisites.sh' },
    @{ Source = 'Scripts/install-adl-server.sh'; Destination = 'install-adl-server.sh' },
    @{ Source = 'Scripts/run-adl-server.sh'; Destination = 'run-adl-server.sh' },
    @{ Source = 'Scripts/run-adl-server-session.sh'; Destination = 'run-adl-server-session.sh' },
    @{ Source = 'Scripts/open-adl-server-terminal.sh'; Destination = 'open-adl-server-terminal.sh' }
)
foreach ($Item in $SetupCopies) {
    Copy-Item -LiteralPath (Join-Path -Path $LinuxServerDir -ChildPath $Item.Source) `
        -Destination (Join-Path -Path $SetupDir -ChildPath $Item.Destination) -Force
}

Copy-Item -LiteralPath (Join-Path -Path $LinuxServerDir -ChildPath 'README.md') `
    -Destination (Join-Path -Path $OutputDir -ChildPath 'README.md') -Force
Copy-Item -LiteralPath (Join-Path -Path $LinuxServerDir -ChildPath 'Documentation/INSTALLATION-GUIDE-RU.md') `
    -Destination (Join-Path -Path $SetupDir -ChildPath 'INSTALLATION-GUIDE-RU.md') -Force

Write-Host '[5/5] Creating ZIP with Linux executable permissions...'
New-ReleaseZip -SourceDirectory $OutputDir -DestinationZip $ZipPath

Write-Host 'Publication completed successfully.' -ForegroundColor Green
Write-Host "Package directory: $OutputDir"
Write-Host "ZIP archive: $ZipPath"
Write-Host "Launcher inside package: $LauncherPackageName"
Write-Host 'Executable permissions are stored in the ZIP for ADL.Server, install-adl and Setup/*.sh.'
