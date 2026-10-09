<#
.SYNOPSIS
Exports Unity Package Manager packages from Packages/ as reproducible .tgz files.

.DESCRIPTION
Each archive has a package/ root and a matching release-manifest.json containing
archive SHA-256 hashes and a relative file inventory. Unity .meta files are kept.
Build caches, editor metadata, local secrets, temporary files and recognizable
backups are omitted. Python 3.8 or newer is required.

Tar member order, ownership, modes and timestamps are fixed; the gzip timestamp
and embedded filename are fixed. Identical source content produces identical
bytes with the same Python/zlib implementation. Compression bytes may vary
between Python or zlib versions.

.PARAMETER Package
One or more package IDs to export. Omit to export every direct package folder
under Packages/ that has a valid package.json.

.PARAMETER OutputDirectory
Output folder, absolute or relative to the workspace root. Defaults to Releases/.
The resolved folder must be a child of the workspace.

.PARAMETER PythonPath
Optional path to a Python executable. Otherwise python3, python, then the py -3
launcher are searched on PATH.

.PARAMETER Force
Allow replacing existing release files when their bytes differ.

.PARAMETER DevelopmentPreview
Explicitly export an internal preview with unapproved visuals. The default final
export requires matching production review records in approved-assets.json.
This switch does not make the assets production quality.

.EXAMPLE
.\Tools\Export-UpmPackages.ps1

.EXAMPLE
.\Tools\Export-UpmPackages.ps1 -Package com.tramaroads.core
#>
[CmdletBinding()]
param(
    [Alias('Packages', 'PackageName')]
    [string[]] $Package,

    [string] $OutputDirectory,

    [string] $PythonPath,

    [switch] $Force,

    [switch] $DevelopmentPreview
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$taskWorkspaceRoot = [IO.Path]::GetFullPath((Split-Path -Parent $PSScriptRoot)).TrimEnd('\', '/')
$taskPackagesRoot = Join-Path $taskWorkspaceRoot 'Packages'
if (-not (Test-Path -LiteralPath $taskPackagesRoot -PathType Container)) {
    throw "No existe la carpeta Packages esperada: $taskPackagesRoot"
}

function Get-TaskFullPath {
    param([Parameter(Mandatory)][string] $Path)

    if ([IO.Path]::IsPathRooted($Path)) {
        return [IO.Path]::GetFullPath($Path)
    }
    return [IO.Path]::GetFullPath((Join-Path $taskWorkspaceRoot $Path))
}

function Test-TaskPathInsideWorkspace {
    param([Parameter(Mandatory)][string] $Path)

    $taskNormalized = [IO.Path]::GetFullPath($Path).TrimEnd('\', '/')
    $taskPrefix = $taskWorkspaceRoot + [IO.Path]::DirectorySeparatorChar
    if (-not $taskNormalized.StartsWith($taskPrefix, [StringComparison]::OrdinalIgnoreCase)) {
        throw "La salida debe ser una carpeta hija del workspace: $taskWorkspaceRoot"
    }

    # Reject existing junctions/symlinks along the destination path so a folder
    # that looks local cannot redirect release files outside the workspace.
    $taskRelative = $taskNormalized.Substring($taskPrefix.Length)
    $taskCurrent = $taskWorkspaceRoot
    foreach ($taskPart in $taskRelative.Split([char[]]@('\', '/'), [StringSplitOptions]::RemoveEmptyEntries)) {
        $taskCurrent = Join-Path $taskCurrent $taskPart
        if (Test-Path -LiteralPath $taskCurrent) {
            $taskItem = Get-Item -LiteralPath $taskCurrent -Force
            if (($taskItem.Attributes -band [IO.FileAttributes]::ReparsePoint) -ne 0) {
                throw "La salida contiene un enlace o junction que no se permite: $taskCurrent"
            }
        }
    }
    return $taskNormalized
}

function Test-TaskExcludedName {
    param(
        [Parameter(Mandatory)][string] $Name,
        [Parameter(Mandatory)][bool] $IsDirectory
    )

    $taskLower = $Name.ToLowerInvariant()
    if ($IsDirectory) {
        return $taskLower -in @(
            '.git', '.hg', '.svn', '.codex', '.agents', '.aws', '.secrets', '.ssh',
            '.cache', '.vs', '.idea', '.vscode', '.thumbnails', '__pycache__',
            'node_modules', 'library', 'temp', 'obj', 'build', 'builds', 'logs',
            'usersettings', 'memorycaptures', 'recordings'
        )
    }

    # Preserve Unity's Samples~ convention. Only file names with recognizable
    # backup/temp/cache suffixes are omitted; a trailing tilde on a directory
    # is never treated as a backup marker.
    $taskBaseName = $Name
    if ($taskBaseName.EndsWith('.meta', [StringComparison]::OrdinalIgnoreCase)) {
        $taskBaseName = $taskBaseName.Substring(0, $taskBaseName.Length - 5)
    }
    $taskBaseLower = $taskBaseName.ToLowerInvariant()
    if ($taskBaseLower -in @('.ds_store', 'thumbs.db', 'desktop.ini')) { return $true }
    if ($taskBaseName -match '(?i)\.(bak|backup|old|orig|rej|tmp|temp|swp|swo|pyc|pyo|log|trace)$') { return $true }
    if ($taskBaseName -match '(?i)\.blend\d+$') { return $true }
    if ($taskBaseName -match '(?i)^~\$') { return $true }
    if ($taskBaseName.EndsWith('~', [StringComparison]::Ordinal)) { return $true }
    if ($taskBaseName -match '^(?i:\.env)(\..*)?$' -and $taskBaseName -notin @('.env.example', '.env.sample')) { return $true }
    if ($taskBaseLower -in @('.npmrc', '.pypirc', '.netrc', '.git-credentials', 'credentials.json', 'service-account.json')) { return $true }
    if ($taskBaseName -match '(?i)\.(key|pem|p12|pfx|jks|keystore|secret|token)$') { return $true }
    return $false
}

function Get-TaskPackagePlan {
    param([Parameter(Mandatory)][IO.DirectoryInfo] $PackageDirectory)

    $taskPackageJsonPath = Join-Path $PackageDirectory.FullName 'package.json'
    if (-not (Test-Path -LiteralPath $taskPackageJsonPath -PathType Leaf)) {
        throw "El paquete no contiene package.json: $($PackageDirectory.Name)"
    }
    $taskPackageJson = Get-Content -LiteralPath $taskPackageJsonPath -Raw | ConvertFrom-Json
    $taskName = [string]$taskPackageJson.name
    $taskVersion = [string]$taskPackageJson.version

    if ($taskName -cnotmatch '^(?:[a-z0-9]+(?:-[a-z0-9]+)*)(?:\.(?:[a-z0-9]+(?:-[a-z0-9]+)*))+$') {
        throw "Nombre UPM inválido en ${taskPackageJsonPath}: '$taskName'"
    }
    if ($taskName -cne $PackageDirectory.Name) {
        throw "El name '$taskName' no coincide con la carpeta '$($PackageDirectory.Name)'"
    }
    $taskSemVer = '^(0|[1-9]\d*)\.(0|[1-9]\d*)\.(0|[1-9]\d*)(?:-((?:0|[1-9]\d*|\d*[A-Za-z-][0-9A-Za-z-]*)(?:\.(?:0|[1-9]\d*|\d*[A-Za-z-][0-9A-Za-z-]*))*))?(?:\+[0-9A-Za-z-]+(?:\.[0-9A-Za-z-]+)*)?$'
    if ($taskVersion -cnotmatch $taskSemVer) {
        throw "Versión SemVer inválida en ${taskPackageJsonPath}: '$taskVersion'"
    }

    $taskDirectories = [Collections.Generic.List[string]]::new()
    $taskFiles = [Collections.Generic.List[string]]::new()
    $taskStack = [Collections.Generic.Stack[string]]::new()
    $taskStack.Push($PackageDirectory.FullName)
    while ($taskStack.Count -gt 0) {
        $taskParent = $taskStack.Pop()
        $taskChildren = @(Get-ChildItem -LiteralPath $taskParent -Force | Sort-Object -Property Name)
        foreach ($taskChild in $taskChildren) {
            if (($taskChild.Attributes -band [IO.FileAttributes]::ReparsePoint) -ne 0) { continue }
            if (Test-TaskExcludedName -Name $taskChild.Name -IsDirectory $taskChild.PSIsContainer) { continue }

            $taskRelative = $taskChild.FullName.Substring($PackageDirectory.FullName.Length).TrimStart('\', '/').Replace('\', '/')
            if ($taskChild.PSIsContainer) {
                $taskDirectories.Add($taskRelative)
                $taskStack.Push($taskChild.FullName)
            }
            else {
                $taskFiles.Add($taskRelative)
            }
        }
    }
    if (-not $taskFiles.Contains('package.json')) {
        throw "package.json quedó excluido del plan de exportación: $taskName"
    }

    return [pscustomobject]@{
        Name = $taskName
        Version = $taskVersion
        Source = $PackageDirectory.FullName
        Directories = @($taskDirectories | Sort-Object -CaseSensitive)
        Files = @($taskFiles | Sort-Object -CaseSensitive)
    }
}

function Resolve-TaskPython {
    param([string] $RequestedPath)

    if ($RequestedPath) {
        $taskCandidate = Get-Item -LiteralPath $RequestedPath -ErrorAction Stop
        if ($taskCandidate.PSIsContainer) { throw "PythonPath debe apuntar al ejecutable de Python: $RequestedPath" }
        return [pscustomobject]@{ Executable = $taskCandidate.FullName; PrefixArguments = @() }
    }

    foreach ($taskCommandName in @('python3', 'python', 'py')) {
        $taskCommand = Get-Command -Name $taskCommandName -CommandType Application -ErrorAction SilentlyContinue | Select-Object -First 1
        if (-not $taskCommand) { continue }
        $taskPrefix = if ($taskCommandName -eq 'py') { @('-3') } else { @() }
        return [pscustomobject]@{ Executable = $taskCommand.Source; PrefixArguments = $taskPrefix }
    }
    throw 'Se requiere Python 3 para escribir .tgz con metadatos y gzip deterministas. Instale Python 3 o indique -PythonPath.'
}

function Invoke-TaskPythonArchive {
    param(
        [Parameter(Mandatory)][string] $Executable,
        [Parameter(Mandatory)][AllowNull()][AllowEmptyCollection()][string[]] $PrefixArguments,
        [Parameter(Mandatory)][string] $Source,
        [Parameter(Mandatory)][string] $PlanPath,
        [Parameter(Mandatory)][string] $ArchivePath,
        [Parameter(Mandatory)][string] $IndexPath
    )

    $taskPythonCode = @'
import gzip
import hashlib
import json
import os
import pathlib
import sys
import tarfile

if sys.version_info < (3, 8):
    raise SystemExit("Python 3.8 or newer is required")

source = pathlib.Path(sys.argv[1]).resolve(strict=True)
plan_path = pathlib.Path(sys.argv[2])
archive_path = pathlib.Path(sys.argv[3])
index_path = pathlib.Path(sys.argv[4])
plan = json.loads(plan_path.read_text(encoding="utf-8"))

def contained_path(relative):
    candidate = source.joinpath(*relative.split("/"))
    resolved = candidate.resolve(strict=True)
    if os.path.commonpath((str(source), str(resolved))) != str(source):
        raise RuntimeError("A package entry resolves outside its package root")
    return candidate

class HashingReader:
    def __init__(self, stream):
        self.stream = stream
        self.digest = hashlib.sha256()
        self.count = 0
    def read(self, size=-1):
        data = self.stream.read(size)
        self.digest.update(data)
        self.count += len(data)
        return data

files = sorted(plan["files"])
directories = sorted(plan["directories"])
inventory = []
with archive_path.open("wb") as raw:
    with gzip.GzipFile(filename="", mode="wb", compresslevel=9, fileobj=raw, mtime=0) as gz:
        with tarfile.open(fileobj=gz, mode="w|", format=tarfile.PAX_FORMAT) as archive:
            directory_entries = [""] + directories
            for relative in directory_entries:
                info = tarfile.TarInfo("package/" if not relative else "package/" + relative.rstrip("/") + "/")
                info.type = tarfile.DIRTYPE
                info.mode = 0o755
                info.uid = 0
                info.gid = 0
                info.uname = ""
                info.gname = ""
                info.mtime = 0
                info.size = 0
                archive.addfile(info)
            for relative in files:
                path = contained_path(relative)
                if path.is_symlink() or not path.is_file():
                    raise RuntimeError("A package file changed type during export")
                size = path.stat().st_size
                info = tarfile.TarInfo("package/" + relative)
                info.mode = 0o644
                info.uid = 0
                info.gid = 0
                info.uname = ""
                info.gname = ""
                info.mtime = 0
                info.size = size
                with path.open("rb") as stream:
                    reader = HashingReader(stream)
                    archive.addfile(info, reader)
                if reader.count != size or path.stat().st_size != size:
                    raise RuntimeError("A package file changed while it was being exported: " + relative)
                inventory.append({"path": relative, "bytes": size, "sha256": reader.digest.hexdigest()})

result = {"files": inventory, "directories": directories}
index_path.write_text(json.dumps(result, ensure_ascii=False, separators=(",", ":")) + "\n", encoding="utf-8")
'@

    $taskArguments = @($PrefixArguments | Where-Object { $null -ne $_ }) + @('-c', $taskPythonCode, $Source, $PlanPath, $ArchivePath, $IndexPath)
    & $Executable @taskArguments
    if ($LASTEXITCODE -ne 0) {
        throw "Python no pudo crear el archivo determinista para $Source (código $LASTEXITCODE)."
    }
}

if (-not $OutputDirectory) { $OutputDirectory = Join-Path $taskWorkspaceRoot 'Releases' }
    $taskOutputPath = Test-TaskPathInsideWorkspace -Path (Get-TaskFullPath -Path $OutputDirectory)
    $taskPackagesNormalized = [IO.Path]::GetFullPath($taskPackagesRoot).TrimEnd('\', '/')
    $taskPackagesPrefix = $taskPackagesNormalized + [IO.Path]::DirectorySeparatorChar
    if ($taskOutputPath.Equals($taskPackagesNormalized, [StringComparison]::OrdinalIgnoreCase) -or
        $taskOutputPath.StartsWith($taskPackagesPrefix, [StringComparison]::OrdinalIgnoreCase)) {
        throw 'La salida no puede estar dentro de Packages/ porque se volvería a empaquetar en exportaciones posteriores.'
    }

$taskAvailablePackages = @{}
foreach ($taskDirectory in Get-ChildItem -LiteralPath $taskPackagesRoot -Directory -Force | Sort-Object -Property Name) {
    if (($taskDirectory.Attributes -band [IO.FileAttributes]::ReparsePoint) -ne 0) { continue }
    $taskPackageJsonPath = Join-Path $taskDirectory.FullName 'package.json'
    if (-not (Test-Path -LiteralPath $taskPackageJsonPath -PathType Leaf)) { continue }
    $taskCandidate = Get-TaskPackagePlan -PackageDirectory $taskDirectory
    $taskAvailablePackages.Add($taskCandidate.Name, $taskCandidate)
}
if ($taskAvailablePackages.Count -eq 0) { throw "No se encontraron paquetes UPM directos en $taskPackagesRoot" }

if ($Package -and $Package.Count -gt 0) {
    $taskRequested = @($Package | ForEach-Object { $_.Trim() } | Where-Object { $_ })
    if ($taskRequested.Count -eq 0) { throw 'El parámetro -Package no contiene nombres.' }
    $taskDuplicate = @($taskRequested | Group-Object -CaseSensitive | Where-Object Count -gt 1)
    if ($taskDuplicate.Count -gt 0) { throw "Paquete repetido: $($taskDuplicate[0].Name)" }
    $taskSelectedPackages = foreach ($taskName in $taskRequested) {
        if (-not $taskAvailablePackages.ContainsKey($taskName)) {
            throw "No se encontró el paquete '$taskName'. Nombres disponibles: $(@($taskAvailablePackages.Keys | Sort-Object) -join ', ')"
        }
        $taskAvailablePackages[$taskName]
    }
}
else {
    $taskSelectedPackages = @($taskAvailablePackages.Values | Sort-Object -Property Name)
}
$taskSelectedPackages = @($taskSelectedPackages | Sort-Object -Property Name)

$taskPython = Resolve-TaskPython -RequestedPath $PythonPath

if (-not $DevelopmentPreview) {
    $taskQualityArguments = @($taskPython.PrefixArguments | Where-Object { $null -ne $_ }) + @(
        (Join-Path $PSScriptRoot 'Verify-VisualRelease.py')
    )
    foreach ($taskVisualPackage in $taskSelectedPackages) {
        $taskQualityArguments += @('--package', $taskVisualPackage.Name)
    }
    & $taskPython.Executable @taskQualityArguments
    if ($LASTEXITCODE -ne 0) {
        throw 'La exportación final requiere materiales y texturas aprobados. Revisar Reports/VisualQuality/approved-assets.json. Las previews internas usan -DevelopmentPreview explícitamente.'
    }
}
else {
    Write-Warning 'Exportación de desarrollo: sus recursos visuales no se presentan como materiales/texturas finales AAA.'
}
if (-not (Test-Path -LiteralPath $taskOutputPath -PathType Container)) {
    New-Item -ItemType Directory -Path $taskOutputPath -Force | Out-Null
}
$taskOutputPath = Test-TaskPathInsideWorkspace -Path $taskOutputPath

$taskTempToken = [Guid]::NewGuid().ToString('N')
$taskTempRoot = Join-Path $taskOutputPath ".upm-export-$taskTempToken"
New-Item -ItemType Directory -Path $taskTempRoot -ErrorAction Stop | Out-Null
$taskMarkerPath = Join-Path $taskTempRoot '.owner'
[IO.File]::WriteAllText($taskMarkerPath, $taskTempToken, [Text.UTF8Encoding]::new($false))

try {
    $taskReleasePackages = [Collections.Generic.List[object]]::new()
    $taskPlannedOutputs = [Collections.Generic.List[object]]::new()

    foreach ($taskPackagePlan in $taskSelectedPackages) {
        $taskSafeStem = '{0}-{1}' -f $taskPackagePlan.Name, $taskPackagePlan.Version
        $taskArchiveName = $taskSafeStem + '.tgz'
        $taskPlanPath = Join-Path $taskTempRoot ($taskSafeStem + '.plan.json')
        $taskArchiveTempPath = Join-Path $taskTempRoot $taskArchiveName
        $taskIndexPath = Join-Path $taskTempRoot ($taskSafeStem + '.index.json')
        $taskPlanJson = [ordered]@{
            files = @($taskPackagePlan.Files)
            directories = @($taskPackagePlan.Directories)
        } | ConvertTo-Json -Depth 4 -Compress
        [IO.File]::WriteAllText($taskPlanPath, $taskPlanJson, [Text.UTF8Encoding]::new($false))

        Invoke-TaskPythonArchive -Executable $taskPython.Executable -PrefixArguments $taskPython.PrefixArguments `
            -Source $taskPackagePlan.Source -PlanPath $taskPlanPath -ArchivePath $taskArchiveTempPath -IndexPath $taskIndexPath

        $taskArchiveHash = (Get-FileHash -LiteralPath $taskArchiveTempPath -Algorithm SHA256).Hash.ToLowerInvariant()
        $taskIndex = Get-Content -LiteralPath $taskIndexPath -Raw | ConvertFrom-Json
        $taskPackageRecord = [ordered]@{
            name = $taskPackagePlan.Name
            version = $taskPackagePlan.Version
            tarball = $taskArchiveName
            bytes = (Get-Item -LiteralPath $taskArchiveTempPath).Length
            sha256 = $taskArchiveHash
            entryCount = @($taskIndex.files).Count
            directoryCount = @($taskIndex.directories).Count + 1
            directories = @($taskIndex.directories)
            files = @($taskIndex.files | ForEach-Object {
                [ordered]@{ path = $_.path; bytes = $_.bytes; sha256 = $_.sha256 }
            })
        }
        $taskReleasePackages.Add($taskPackageRecord)
        $taskPlannedOutputs.Add([pscustomobject]@{ Temporary = $taskArchiveTempPath; Name = $taskArchiveName })
    }

    $taskManifest = [ordered]@{
        formatVersion = 1
        packages = @($taskReleasePackages)
    }
    $taskManifestJson = ($taskManifest | ConvertTo-Json -Depth 12) + "`n"
    $taskManifestTempPath = Join-Path $taskTempRoot 'release-manifest.json'
    [IO.File]::WriteAllText($taskManifestTempPath, $taskManifestJson, [Text.UTF8Encoding]::new($false))
    $taskPlannedOutputs.Add([pscustomobject]@{ Temporary = $taskManifestTempPath; Name = 'release-manifest.json' })

    # Check every destination before committing any file. Different content
    # requires -Force; identical bytes are left untouched.
    $taskCommitPlan = [Collections.Generic.List[object]]::new()
    foreach ($taskOutput in $taskPlannedOutputs) {
        $taskDestination = Join-Path $taskOutputPath $taskOutput.Name
        if (Test-Path -LiteralPath $taskDestination -PathType Container) {
            throw "Un archivo de release colisiona con una carpeta existente: $taskDestination"
        }
        if (Test-Path -LiteralPath $taskDestination -PathType Leaf) {
            $taskExistingHash = (Get-FileHash -LiteralPath $taskDestination -Algorithm SHA256).Hash
            $taskNewHash = (Get-FileHash -LiteralPath $taskOutput.Temporary -Algorithm SHA256).Hash
            if ($taskExistingHash -ne $taskNewHash -and -not $Force) {
                throw "Ya existe contenido distinto en '$taskDestination'. Use -Force para reemplazarlo explícitamente."
            }
            if ($taskExistingHash -eq $taskNewHash) { continue }
        }
        $taskCommitPlan.Add([pscustomobject]@{ Temporary = $taskOutput.Temporary; Destination = $taskDestination })
    }

    foreach ($taskCommit in $taskCommitPlan) {
        Move-Item -LiteralPath $taskCommit.Temporary -Destination $taskCommit.Destination -Force:$Force.IsPresent
    }

    [pscustomobject]@{
        OutputDirectory = $taskOutputPath
        Packages = @($taskReleasePackages | ForEach-Object { [pscustomobject]@{ Name = $_.name; Version = $_.version; Tarball = $_.tarball; Sha256 = $_.sha256 } })
        Manifest = (Join-Path $taskOutputPath 'release-manifest.json')
        Reproducibility = 'Tar order, ownership, modes and timestamps are fixed; gzip mtime and embedded filename are fixed. Bytes are reproducible with the same Python and zlib implementation; compression output can vary across Python/zlib versions.'
    }
}
finally {
    $taskExpectedTemp = Join-Path $taskOutputPath ".upm-export-$taskTempToken"
    if ([IO.Path]::GetFullPath($taskTempRoot) -ne [IO.Path]::GetFullPath($taskExpectedTemp) -or
        -not (Test-Path -LiteralPath $taskMarkerPath -PathType Leaf) -or
        (Get-Content -LiteralPath $taskMarkerPath -Raw) -ne $taskTempToken) {
        throw 'Se omitió limpiar la carpeta temporal porque su ruta o marca de propiedad no coincide.'
    }
    Remove-Item -LiteralPath $taskTempRoot -Recurse -Force
}
