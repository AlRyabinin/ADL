
$ErrorActionPreference = 'Stop'

$Root = Split-Path -Parent $MyInvocation.MyCommand.Path
$ServerProject = Join-Path $Root 'ADL.Server/ADL.Server.csproj'

$DesktopProjects = @(
    @{ Name = 'AdlpdsConfig'; Executable = 'AdlpdsConfig'; Target = 'Configurator' },
    @{ Name = 'AdlpDBConfigurator'; Executable = 'AdlpDBConfigurator'; Target = 'DBConfigurator' }
)

$LinuxServerDir = Join-Path $Root 'LinuxServer'
$OutputDir = if ($args.Count -gt 0) {
    [System.IO.Path]::GetFullPath($args[0])
}
else {
    Join-Path $Root 'release/ADL-Linux-x64'
}

$TempDir = Join-Path $Root '.build-temp/linux-server'
$ContentDir = Join-Path $OutputDir 'Projects/ADL.Server'
$SetupDir = Join-Path $OutputDir 'Setup'
$ZipPath = "$(Split-Path -Parent $OutputDir)/$(Split-Path -Leaf $OutputDir).zip"
$LauncherPackageName = 'install-adl'

function Stop-Build([string]$Message) {
    Write-Host "ERROR: $Message" -ForegroundColor Red
    exit 1
}

function Set-ZipUnixAttributes {
    param(
        [System.IO.Compression.ZipArchiveEntry]$Entry,
        [int]$UnixMode
    )

    $Attributes = [uint32]([long]$UnixMode * 65536)

    $Entry.ExternalAttributes = [System.BitConverter]::ToInt32(
        [System.BitConverter]::GetBytes($Attributes),
        0
    )
}

function New-ReleaseZip {
    param(
        [string]$SourceDirectory,
        [string]$DestinationZip
    )

    Add-Type -AssemblyName System.IO.Compression

    if (Test-Path -LiteralPath $DestinationZip) {
        Remove-Item -LiteralPath $DestinationZip -Force
    }

    $PackageRoot = (Split-Path -Leaf $SourceDirectory) + '/'

    $ZipStream = [System.IO.File]::Open(
        $DestinationZip,
        [System.IO.FileMode]::CreateNew,
        [System.IO.FileAccess]::ReadWrite,
        [System.IO.FileShare]::None
    )

    $Archive = [System.IO.Compression.ZipArchive]::new(
        $ZipStream,
        [System.IO.Compression.ZipArchiveMode]::Create,
        $true,
        [System.Text.Encoding]::UTF8
    )

    try {
        # Сохраняем пустые каталоги в ZIP.
        $Directories = @(
            Get-ChildItem -LiteralPath $SourceDirectory -Directory -Recurse -Force |
            Sort-Object FullName
        )

        foreach ($Directory in $Directories) {
            $RelativePath = $Directory.FullName.Substring(
                $SourceDirectory.Length
            ).TrimStart([char[]]@('\', '/'))

            $RelativePath = $RelativePath.Replace('\', '/')

            $Entry = $Archive.CreateEntry(
                $PackageRoot + $RelativePath + '/'
            )

            # Каталог: Unix 0755.
            Set-ZipUnixAttributes -Entry $Entry -UnixMode 0x41ED
        }

        # Добавляем файлы.
        $Files = @(
            Get-ChildItem -LiteralPath $SourceDirectory -File -Recurse -Force |
            Sort-Object FullName
        )

        foreach ($File in $Files) {
            $RelativePath = $File.FullName.Substring(
                $SourceDirectory.Length
            ).TrimStart([char[]]@('\', '/'))

            # Нормализуем разделители Windows перед проверкой путей.
            $RelativePath = $RelativePath.Replace('\', '/')

            $Entry = $Archive.CreateEntry(
                $PackageRoot + $RelativePath,
                [System.IO.Compression.CompressionLevel]::Optimal
            )

            # Исполняемые файлы:
            # - ADL.Server;
            # - оба настольных конфигуратора;
            # - нативный Linux-установщик install-adl;
            # - все shell-скрипты;
            # - desktop-файлы.
            $IsExecutable = (
                $RelativePath -in @(
                    'ADL.Server',
                    'AdlpdsConfig',
                    'AdlpDBConfigurator',
                    $LauncherPackageName
                ) -or
                $RelativePath -match '(?i)\.sh$' -or
                $RelativePath -match '(?i)\.desktop$'
            )

            # 0100755 — исполняемый файл.
            # 0100644 — обычный файл.
            $UnixMode = if ($IsExecutable) {
                0x81ED
            }
            else {
                0x81A4
            }

            Set-ZipUnixAttributes -Entry $Entry -UnixMode $UnixMode

            $InputStream = [System.IO.File]::OpenRead($File.FullName)
            $EntryStream = $Entry.Open()

            try {
                $InputStream.CopyTo($EntryStream)
            }
            finally {
                $EntryStream.Dispose()
                $InputStream.Dispose()
            }
        }
    }
    finally {
        $Archive.Dispose()
        $ZipStream.Dispose()
    }

    # Указываем в ZIP, что платформа-источник — Unix.
    # Это необходимо для корректной интерпретации Unix-прав в Ubuntu.
    $Bytes = [System.IO.File]::ReadAllBytes($DestinationZip)

    # Созданный ZipArchive не добавляет комментарий к архиву,
    # поэтому запись EOCD находится в последних 22 байтах.
    $EocdIndex = $Bytes.Length - 22

    if (
        $EocdIndex -lt 0 -or
        $Bytes[$EocdIndex] -ne 0x50 -or
        $Bytes[$EocdIndex + 1] -ne 0x4B -or
        $Bytes[$EocdIndex + 2] -ne 0x05 -or
        $Bytes[$EocdIndex + 3] -ne 0x06
    ) {
        Stop-Build 'ZIP end-of-central-directory record was not found.'
    }

    $EntryCount = [System.BitConverter]::ToUInt16(
        $Bytes,
        $EocdIndex + 10
    )

    $CentralOffset = [System.BitConverter]::ToUInt32(
        $Bytes,
        $EocdIndex + 16
    )

    if (
        $EntryCount -eq 65535 -or
        $CentralOffset -eq [uint32]::MaxValue
    ) {
        Stop-Build 'ZIP64 archives are not supported by this ZIP permission handler.'
    }

    $Position = [int]$CentralOffset

    for ($Index = 0; $Index -lt $EntryCount; $Index++) {
        if (
            $Position + 46 -gt $Bytes.Length -or
            $Bytes[$Position] -ne 0x50 -or
            $Bytes[$Position + 1] -ne 0x4B -or
            $Bytes[$Position + 2] -ne 0x01 -or
            $Bytes[$Position + 3] -ne 0x02
        ) {
            Stop-Build "Invalid ZIP central directory entry at offset $Position."
        }

        # Version made by: Unix (3), ZIP version 2.0.
        $Bytes[$Position + 5] = 3

        $NameLength = [System.BitConverter]::ToUInt16(
            $Bytes,
            $Position + 28
        )

        $ExtraLength = [System.BitConverter]::ToUInt16(
            $Bytes,
            $Position + 30
        )

        $CommentLength = [System.BitConverter]::ToUInt16(
            $Bytes,
            $Position + 32
        )

        $Position += 46 + $NameLength + $ExtraLength + $CommentLength
    }

    [System.IO.File]::WriteAllBytes($DestinationZip, $Bytes)

    Write-Host 'Unix permissions have been written to ZIP.' -ForegroundColor Green
}

# Проверка инструментов и каталогов.
if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) {
    Stop-Build '.NET SDK was not found.'
}

if (-not (Test-Path -LiteralPath $ServerProject)) {
    Stop-Build "Project was not found: $ServerProject"
}

if (-not (Test-Path -LiteralPath $LinuxServerDir)) {
    Stop-Build "LinuxServer directory was not found: $LinuxServerDir"
}

# Проверка нативного Linux-установщика.
$LauncherSource = Join-Path $LinuxServerDir 'Launcher/install-adl'

if (-not (Test-Path -LiteralPath $LauncherSource)) {
    Stop-Build "Native Linux installer launcher was not found: $LauncherSource"
}

$LauncherBytes = [System.IO.File]::ReadAllBytes($LauncherSource)

if (
    $LauncherBytes.Length -lt 4 -or
    $LauncherBytes[0] -ne 0x7F -or
    $LauncherBytes[1] -ne 0x45 -or
    $LauncherBytes[2] -ne 0x4C -or
    $LauncherBytes[3] -ne 0x46
) {
    Stop-Build "Installer launcher is not a Linux ELF executable: $LauncherSource"
}

# Проверка версии .NET SDK.
$SdkVersion = (& dotnet --version).Trim()

if ($LASTEXITCODE -ne 0 -or $SdkVersion -notmatch '^(10|11)\.') {
    Stop-Build "Required .NET SDK 10 or 11. Detected: $SdkVersion"
}

# Проверка обязательных файлов.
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

foreach ($File in $RequiredLinuxFiles) {
    if (-not (Test-Path -LiteralPath $File)) {
        Stop-Build "Required Linux file was not found: $File"
    }
}

# ЭТАП 1. Очистка предыдущей сборки.
Write-Host '[1/5] Cleaning previous publication...'

if (Test-Path -LiteralPath $OutputDir) {
    Remove-Item -LiteralPath $OutputDir -Recurse -Force
}

if (Test-Path -LiteralPath $TempDir) {
    Remove-Item -LiteralPath $TempDir -Recurse -Force
}

if (Test-Path -LiteralPath $ZipPath) {
    Remove-Item -LiteralPath $ZipPath -Force
}

New-Item -ItemType Directory -Force -Path $ContentDir, $TempDir, $SetupDir |
    Out-Null

# ЭТАП 2. Публикация ADL.Server.
Write-Host '[2/5] Publishing ADL.Server...'

& dotnet publish $ServerProject `
    --configuration Release `
    --runtime linux-x64 `
    --self-contained true `
    -p:PublishSingleFile=true `
    -p:IncludeNativeLibrariesForSelfExtract=true `
    -p:DebugType=None `
    -p:DebugSymbols=false `
    --output $TempDir

if ($LASTEXITCODE -ne 0) {
    Stop-Build 'dotnet publish failed for ADL.Server.'
}

$PublishedApp = Join-Path $TempDir 'ADL.Server'

if (-not (Test-Path -LiteralPath $PublishedApp)) {
    Stop-Build 'Published ADL.Server executable was not found.'
}

if (-not (Test-Path -LiteralPath (Join-Path $TempDir 'wwwroot'))) {
    Stop-Build 'Published wwwroot directory was not found.'
}

Get-ChildItem -LiteralPath $TempDir -Force | ForEach-Object {
    Copy-Item -LiteralPath $_.FullName -Destination $ContentDir -Recurse -Force
}

Copy-Item -LiteralPath $PublishedApp `
    -Destination (Join-Path $OutputDir 'ADL.Server') `
    -Force

Remove-Item (Join-Path $ContentDir 'ADL.Server') `
    -Force `
    -ErrorAction SilentlyContinue

# Не включаем локальную базу и настройки подключения.
$LocalDataDir = Join-Path $ContentDir 'data'
$LocalDatabaseSettings = Join-Path $ContentDir 'database-settings.json'

if (Test-Path -LiteralPath $LocalDataDir) {
    Remove-Item -LiteralPath $LocalDataDir -Recurse -Force
}

if (Test-Path -LiteralPath $LocalDatabaseSettings) {
    Remove-Item -LiteralPath $LocalDatabaseSettings -Force
}

if (-not (Test-Path -LiteralPath (Join-Path $ContentDir 'wwwroot/_content/MudBlazor/MudBlazor.min.css'))) {
    Stop-Build 'MudBlazor static resource was not found.'
}

if (-not (Test-Path -LiteralPath (Join-Path $ContentDir 'appsettings.json'))) {
    Stop-Build 'Published appsettings.json was not found.'
}

# ЭТАП 3. Публикация настольных конфигураторов.
Write-Host '[3/5] Publishing desktop configurators...'

foreach ($App in $DesktopProjects) {
    $ProjectFile = Join-Path $Root "$($App.Name)/$($App.Name).csproj"
    $AppTempDir = Join-Path $TempDir $App.Name
    $AppOutputFile = Join-Path $OutputDir $App.Executable
    $LibrariesDir = Join-Path $OutputDir "Projects/$($App.Target)/Libraries"

    if (-not (Test-Path -LiteralPath $ProjectFile)) {
        Stop-Build "Desktop project was not found: $ProjectFile"
    }

    New-Item -ItemType Directory -Force -Path $AppTempDir, $LibrariesDir |
        Out-Null

    & dotnet publish $ProjectFile `
        --configuration Release `
        --runtime linux-x64 `
        --self-contained true `
        -p:PublishSingleFile=true `
        -p:IncludeNativeLibrariesForSelfExtract=true `
        -p:DebugType=None `
        -p:DebugSymbols=false `
        --output $AppTempDir

    if ($LASTEXITCODE -ne 0) {
        Stop-Build "dotnet publish failed for $($App.Name)."
    }

    $AppExecutable = Join-Path $AppTempDir $App.Executable

    if (-not (Test-Path -LiteralPath $AppExecutable)) {
        Stop-Build "Published executable was not found: $AppExecutable"
    }

    Copy-Item -LiteralPath $AppExecutable -Destination $AppOutputFile -Force

    Get-ChildItem -LiteralPath $AppTempDir -Force |
        Where-Object { $_.Name -ne $App.Executable } |
        ForEach-Object {
            Copy-Item -LiteralPath $_.FullName -Destination $LibrariesDir -Recurse -Force
        }

    if ($App.Target -eq 'Configurator') {
        New-Item -ItemType Directory -Force -Path `
            (Join-Path $OutputDir 'Projects/Configurator/LibFirmwareDevice/adlfw'), `
            (Join-Path $OutputDir 'Projects/Configurator/LibFirmwareDevice/hex'), `
            (Join-Path $OutputDir 'Projects/Configurator/Configurations') |
            Out-Null
    }
}

if (-not (Test-Path -LiteralPath (Join-Path $ContentDir 'wwwroot/_content/MudBlazor/MudBlazor.min.css'))) {
    Stop-Build 'MudBlazor CSS is missing.'
}

# ЭТАП 4. Копирование установщика и документации.
Write-Host '[4/5] Copying installer and documentation...'

Copy-Item -LiteralPath $LauncherSource `
    -Destination (Join-Path $OutputDir $LauncherPackageName) `
    -Force

$SetupCopies = @(
    @{ Source = 'Scripts/install-adl-gui.sh'; Destination = 'install-adl-gui.sh' },
    @{ Source = 'Scripts/install-adl-gui-root.sh'; Destination = 'install-adl-gui-root.sh' },
    @{ Source = 'Scripts/install-adl-prerequisites.sh'; Destination = 'install-adl-prerequisites.sh' },
    @{ Source = 'Scripts/install-adl-server.sh'; Destination = 'install-adl-server.sh' },
    @{ Source = 'Scripts/run-adl-server.sh'; Destination = 'run-adl-server.sh' },
    @{ Source = 'Scripts/open-adl-server-terminal.sh'; Destination = 'open-adl-server-terminal.sh' }
)

foreach ($Item in $SetupCopies) {
    Copy-Item -LiteralPath (Join-Path $LinuxServerDir $Item.Source) `
        -Destination (Join-Path $SetupDir $Item.Destination) `
        -Force
}

Copy-Item -LiteralPath (Join-Path $LinuxServerDir 'README.md') `
    -Destination (Join-Path $OutputDir 'README.md') `
    -Force

Copy-Item -LiteralPath (Join-Path $LinuxServerDir 'Documentation/INSTALLATION-GUIDE-RU.md') `
    -Destination (Join-Path $SetupDir 'INSTALLATION-GUIDE-RU.md') `
    -Force

# ЭТАП 5. Создание ZIP с Unix-правами.
Write-Host '[5/5] Creating ZIP with Linux executable permissions...'

New-ReleaseZip -SourceDirectory $OutputDir -DestinationZip $ZipPath

Write-Host ''
Write-Host 'Publication completed successfully.' -ForegroundColor Green
Write-Host "Package directory: $OutputDir"
Write-Host "ZIP archive: $ZipPath"
Write-Host "Linux installer: $(Join-Path $OutputDir $LauncherPackageName)"
Write-Host 'Linux installer permissions: 755'
