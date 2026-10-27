[CmdletBinding()]
param(
    [Parameter(Mandatory)]
    [ValidateSet('urp', 'hdrp')]
    [string] $Pipeline,

    [ValidateSet('Prepare', 'Smoke', 'Features', 'PlayerBuild')]
    [string] $Mode = 'Prepare',

    [string] $EditorPath,

    [switch] $WithoutVisuals,

    [ValidatePattern('^[A-Za-z0-9-]*$')]
    [string] $ConsumerSuffix = '',

    # Reuse a previously recorded regression result when only this harness changes.
    [switch] $SkipTests,

    [ValidateRange(1, 180)]
    [int] $TimeoutMinutes = 60
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$taskWorkspaceRoot = [IO.Path]::GetFullPath((Split-Path -Parent $PSScriptRoot)).TrimEnd('\', '/')
$taskPipelineLower = $Pipeline.ToLowerInvariant()
$taskPipelineUpper = $taskPipelineLower.ToUpperInvariant()
$taskProjectName = "TramaRoadsUPM$taskPipelineUpper$ConsumerSuffix"
$taskProjectPath = Join-Path $taskWorkspaceRoot "Unity\$taskProjectName"
$taskOwnerMarker = Join-Path $taskProjectPath '.tramaroads-upm-owned.json'
$taskCorePackageName = 'com.tramaroads.core'
$taskCorePackageRoot = Join-Path $taskWorkspaceRoot "Packages\$taskCorePackageName"
$taskCorePackageJsonPath = Join-Path $taskCorePackageRoot 'package.json'
$taskVisualPackageName = "com.tramaroads.$taskPipelineLower"
$taskVisualPackageRoot = Join-Path $taskWorkspaceRoot "Packages\$taskVisualPackageName"
$taskVisualPackageJsonPath = Join-Path $taskVisualPackageRoot 'package.json'
$taskReleaseRoot = Join-Path $taskWorkspaceRoot 'Releases'
$taskPipelinePackageSuffix = if ($taskPipelineLower -eq 'urp') { 'universal' } else { 'high-definition' }
$taskPipelinePackageName = "com.unity.render-pipelines.$taskPipelinePackageSuffix"
$taskPipelineVersion = '17.6.0'

function Resolve-TaskWorkspacePath {
    param([Parameter(Mandatory)][string] $Path)

    $taskFullPath = [IO.Path]::GetFullPath($Path).TrimEnd('\', '/')
    $taskPrefix = $taskWorkspaceRoot + [IO.Path]::DirectorySeparatorChar
    if (-not $taskFullPath.StartsWith($taskPrefix, [StringComparison]::OrdinalIgnoreCase)) {
        throw "La ruta debe quedar dentro del workspace: $taskWorkspaceRoot"
    }

    $taskCurrent = $taskWorkspaceRoot
    foreach ($taskPart in $taskFullPath.Substring($taskPrefix.Length).Split([char[]]@('\', '/'), [StringSplitOptions]::RemoveEmptyEntries)) {
        $taskCurrent = Join-Path $taskCurrent $taskPart
        if (Test-Path -LiteralPath $taskCurrent) {
            $taskItem = Get-Item -LiteralPath $taskCurrent -Force
            if (($taskItem.Attributes -band [IO.FileAttributes]::ReparsePoint) -ne 0) {
                throw "La ruta contiene un enlace o junction y se rehúsa usarla: $taskCurrent"
            }
        }
    }
    return $taskFullPath
}

function Read-TaskPackageMetadata {
    param([Parameter(Mandatory)][string] $PackageRoot)

    $taskPackageJsonPath = Join-Path $PackageRoot 'package.json'
    if (-not (Test-Path -LiteralPath $taskPackageJsonPath -PathType Leaf)) {
        throw "Falta el package.json fuente: $taskPackageJsonPath"
    }
    $taskJson = Get-Content -LiteralPath $taskPackageJsonPath -Raw | ConvertFrom-Json
    $taskName = [string]$taskJson.name
    $taskVersion = [string]$taskJson.version
    if ($taskName -cne (Split-Path -Leaf $PackageRoot) -or
        $taskName -cnotmatch '^(?:[a-z0-9]+(?:-[a-z0-9]+)*)(?:\.(?:[a-z0-9]+(?:-[a-z0-9]+)*))+$') {
        throw "El nombre UPM '$taskName' no coincide con la carpeta $PackageRoot"
    }
    if ($taskVersion -cnotmatch '^(0|[1-9]\d*)\.(0|[1-9]\d*)\.(0|[1-9]\d*)(?:-((?:0|[1-9]\d*|\d*[A-Za-z-][0-9A-Za-z-]*)(?:\.(?:0|[1-9]\d*|\d*[A-Za-z-][0-9A-Za-z-]*))*))?(?:\+[0-9A-Za-z-]+(?:\.[0-9A-Za-z-]+)*)?$') {
        throw "Versión SemVer inválida en ${taskPackageJsonPath}: '$taskVersion'"
    }
    return [pscustomobject]@{ Name = $taskName; Version = $taskVersion; Json = $taskJson }
}

function Get-TaskTarballRecord {
    param([Parameter(Mandatory)][pscustomobject] $Package)

    $taskFileName = '{0}-{1}.tgz' -f $Package.Name, $Package.Version
    $taskPath = Join-Path $taskReleaseRoot $taskFileName
    if (-not (Test-Path -LiteralPath $taskPath -PathType Leaf)) {
        throw "Falta el tarball $taskPath. Exporte primero el paquete con Tools/Export-UpmPackages.ps1."
    }
    [pscustomobject]@{
        Name = $Package.Name
        Version = $Package.Version
        FileName = $taskFileName
        Path = $taskPath
        Sha256 = (Get-FileHash -LiteralPath $taskPath -Algorithm SHA256).Hash.ToLowerInvariant()
    }
}

function Copy-TaskSettingsTree {
    param(
        [Parameter(Mandatory)][string] $Source,
        [Parameter(Mandatory)][string] $Destination
    )

    $taskSourceFull = [IO.Path]::GetFullPath($Source)
    if (-not (Test-Path -LiteralPath $taskSourceFull -PathType Container)) {
        throw "Falta el ajuste fuente requerido: $taskSourceFull"
    }
    $taskDestinationFull = Resolve-TaskWorkspacePath -Path $Destination
    New-Item -ItemType Directory -Path $taskDestinationFull -Force | Out-Null
    $taskPending = [Collections.Generic.Stack[string]]::new()
    $taskPending.Push($taskSourceFull)
    while ($taskPending.Count -gt 0) {
        $taskSourceDirectory = $taskPending.Pop()
        $taskRelativeDirectory = $taskSourceDirectory.Substring($taskSourceFull.Length).TrimStart('\', '/')
        $taskTargetDirectory = if ($taskRelativeDirectory) { Join-Path $taskDestinationFull $taskRelativeDirectory } else { $taskDestinationFull }
        New-Item -ItemType Directory -Path $taskTargetDirectory -Force | Out-Null
        foreach ($taskChild in Get-ChildItem -LiteralPath $taskSourceDirectory -Force | Sort-Object -Property Name) {
            if (($taskChild.Attributes -band [IO.FileAttributes]::ReparsePoint) -ne 0) {
                throw "No se copia un enlace dentro de los ajustes del proyecto: $($taskChild.FullName)"
            }
            if ($taskChild.PSIsContainer) {
                $taskPending.Push($taskChild.FullName)
                continue
            }
            $taskRelativeFile = $taskChild.FullName.Substring($taskSourceFull.Length).TrimStart('\', '/')
            $taskTargetFile = Join-Path $taskDestinationFull $taskRelativeFile
            New-Item -ItemType Directory -Path (Split-Path -Parent $taskTargetFile) -Force | Out-Null
            Copy-Item -LiteralPath $taskChild.FullName -Destination $taskTargetFile -Force
        }
    }
}

function Copy-TaskSidecarMeta {
    param([Parameter(Mandatory)][string] $SourcePath, [Parameter(Mandatory)][string] $DestinationPath)
    if (Test-Path -LiteralPath $SourcePath -PathType Leaf) {
        $taskTarget = Resolve-TaskWorkspacePath -Path $DestinationPath
        New-Item -ItemType Directory -Path (Split-Path -Parent $taskTarget) -Force | Out-Null
        Copy-Item -LiteralPath $SourcePath -Destination $taskTarget -Force
    }
}

function ConvertTo-TaskWindowsArgument {
    param([Parameter(Mandatory)][AllowEmptyString()][string] $Value)

    if ($Value.Length -gt 0 -and $Value -notmatch '[\s"]') { return $Value }
    $taskBuilder = [Text.StringBuilder]::new()
    [void]$taskBuilder.Append('"')
    $taskBackslashes = 0
    foreach ($taskCharacter in $Value.ToCharArray()) {
        if ($taskCharacter -eq [char]92) {
            $taskBackslashes++
            continue
        }
        if ($taskCharacter -eq [char]34) {
            if ($taskBackslashes -gt 0) { [void]$taskBuilder.Append(([string][char]92) * (2 * $taskBackslashes)) }
            [void]$taskBuilder.Append(([string][char]92))
            [void]$taskBuilder.Append('"')
            $taskBackslashes = 0
            continue
        }
        if ($taskBackslashes -gt 0) {
            [void]$taskBuilder.Append(([string][char]92) * $taskBackslashes)
            $taskBackslashes = 0
        }
        [void]$taskBuilder.Append($taskCharacter)
    }
    if ($taskBackslashes -gt 0) { [void]$taskBuilder.Append(([string][char]92) * (2 * $taskBackslashes)) }
    [void]$taskBuilder.Append('"')
    return $taskBuilder.ToString()
}

function Invoke-TaskUnity {
    param(
        [Parameter(Mandatory)][string] $ResolvedEditorPath,
        [Parameter(Mandatory)][string[]] $Arguments,
        [Parameter(Mandatory)][string] $LogPath,
        [Parameter(Mandatory)][string] $Purpose
    )

    $taskArgumentLine = ($Arguments | ForEach-Object { ConvertTo-TaskWindowsArgument -Value $_ }) -join ' '
    Write-Output "Unity $Purpose ($taskPipelineUpper): $LogPath"
    $taskProcess = Start-Process -FilePath $ResolvedEditorPath -ArgumentList $taskArgumentLine -WindowStyle Hidden -PassThru
    if (-not $taskProcess.WaitForExit($TimeoutMinutes * 60 * 1000)) {
        try { $taskProcess.Kill() } catch { }
        $taskProcess.WaitForExit()
        throw "Unity no terminó en $TimeoutMinutes minutos durante $Purpose. Revisar $LogPath"
    }
    if ($taskProcess.ExitCode -ne 0) {
        $taskTail = if (Test-Path -LiteralPath $LogPath -PathType Leaf) {
            $taskDiagnostics = @(Get-Content -LiteralPath $LogPath | Where-Object { $_ -match 'error CS|Shader error|Exception:|Failed acceptance|cannot bootstrap' } | Select-Object -Last 8)
            if ($taskDiagnostics.Count -gt 0) { $taskDiagnostics -join "`n" }
            else { (Get-Content -LiteralPath $LogPath -Tail 12 | Where-Object { $_ -notlike '##utp:*' }) -join "`n" }
        } else { '(Unity no escribió el log)' }
        throw "Unity terminó con código $($taskProcess.ExitCode) durante $Purpose. Log: $LogPath`n$taskTail"
    }
}

$taskProjectPath = Resolve-TaskWorkspacePath -Path $taskProjectPath
$taskCore = Read-TaskPackageMetadata -PackageRoot $taskCorePackageRoot
$taskVisual = Read-TaskPackageMetadata -PackageRoot $taskVisualPackageRoot
if ($taskVisual.Version -cne $taskCore.Version) {
    throw "Core y visual deben publicar la misma versión preview; se encontraron $($taskCore.Version) y $($taskVisual.Version)."
}
$taskVisualDependency = $taskVisual.Json.dependencies.PSObject.Properties[$taskCorePackageName]
$taskPipelineDependency = $taskVisual.Json.dependencies.PSObject.Properties[$taskPipelinePackageName]
if (-not $taskVisualDependency -or $taskVisualDependency.Value -cne $taskCore.Version) {
    throw "El visual debe depender de Core $($taskCore.Version)."
}
if (-not $taskPipelineDependency -or $taskPipelineDependency.Value -cne $taskPipelineVersion) {
    throw "El visual debe fijar $taskPipelinePackageName en $taskPipelineVersion."
}
$taskCoreTarball = Get-TaskTarballRecord -Package $taskCore
$taskVisualTarball = if (-not $WithoutVisuals) { Get-TaskTarballRecord -Package $taskVisual } else { $null }
if ($WithoutVisuals -and $Mode -in @('Features', 'PlayerBuild')) {
    throw 'La aceptación de funciones y build requiere el paquete visual correspondiente.'
}

$taskSourceProject = Join-Path $taskWorkspaceRoot "Unity\TramaRoads$taskPipelineUpper"
$taskSourceProject = Resolve-TaskWorkspacePath -Path $taskSourceProject
$taskSourceProjectVersion = Join-Path $taskSourceProject 'ProjectSettings\ProjectVersion.txt'
if (-not (Test-Path -LiteralPath $taskSourceProjectVersion -PathType Leaf)) {
    throw "Falta la configuración fuente de Unity: $taskSourceProjectVersion"
}
$taskVersionContents = Get-Content -LiteralPath $taskSourceProjectVersion -Raw
if ($taskVersionContents -notmatch '(?m)^\s*m_EditorVersion:\s*6000\.6\.7f1\s*$') {
    throw "El consumidor fuente debe usar Unity 6000.6.7f1: $taskSourceProjectVersion"
}

$taskMarkerValue = [ordered]@{
    owner = 'TramaRoads.UPMAcceptance'
    schemaVersion = 1
    pipeline = $taskPipelineLower
}
if (Test-Path -LiteralPath $taskProjectPath) {
    if (-not (Test-Path -LiteralPath $taskOwnerMarker -PathType Leaf)) {
        throw "El consumidor ya existe y no contiene el marcador de propiedad. Se rehúsa modificarlo: $taskProjectPath"
    }
    try { $taskExistingMarker = Get-Content -LiteralPath $taskOwnerMarker -Raw | ConvertFrom-Json }
    catch { throw "El marcador de propiedad del consumidor no es válido: $taskOwnerMarker" }
    if ($taskExistingMarker.owner -cne $taskMarkerValue.owner -or
        [int]$taskExistingMarker.schemaVersion -ne $taskMarkerValue.schemaVersion -or
        $taskExistingMarker.pipeline -cne $taskPipelineLower) {
        throw "El consumidor existente no pertenece a esta configuración UPM: $taskProjectPath"
    }
}
else {
    New-Item -ItemType Directory -Path $taskProjectPath -ErrorAction Stop | Out-Null
    [IO.File]::WriteAllText($taskOwnerMarker, (($taskMarkerValue | ConvertTo-Json -Depth 4) + "`n"), [Text.UTF8Encoding]::new($false))
}

# Copy only project settings and pipeline setup assets. Scenes, user materials,
# shaders, Library, caches, and generated outputs are never part of this copy.
Copy-TaskSettingsTree -Source (Join-Path $taskSourceProject 'ProjectSettings') -Destination (Join-Path $taskProjectPath 'ProjectSettings')
if ($taskPipelineLower -eq 'urp') {
    Copy-TaskSettingsTree -Source (Join-Path $taskSourceProject 'Assets\Settings') -Destination (Join-Path $taskProjectPath 'Assets\Settings')
    Copy-TaskSidecarMeta -SourcePath (Join-Path $taskSourceProject 'Assets\Settings.meta') -DestinationPath (Join-Path $taskProjectPath 'Assets\Settings.meta')
}
else {
    Copy-TaskSettingsTree -Source (Join-Path $taskSourceProject 'Assets\HDRPDefaultResources') -Destination (Join-Path $taskProjectPath 'Assets\HDRPDefaultResources')
    Copy-TaskSidecarMeta -SourcePath (Join-Path $taskSourceProject 'Assets\HDRPDefaultResources.meta') -DestinationPath (Join-Path $taskProjectPath 'Assets\HDRPDefaultResources.meta')
    Copy-TaskSettingsTree -Source (Join-Path $taskSourceProject 'Assets\TramaRoadsHDRP\Settings') -Destination (Join-Path $taskProjectPath 'Assets\TramaRoadsHDRP\Settings')
    Copy-TaskSidecarMeta -SourcePath (Join-Path $taskSourceProject 'Assets\TramaRoadsHDRP.meta') -DestinationPath (Join-Path $taskProjectPath 'Assets\TramaRoadsHDRP.meta')
    Copy-TaskSidecarMeta -SourcePath (Join-Path $taskSourceProject 'Assets\TramaRoadsHDRP\Settings.meta') -DestinationPath (Join-Path $taskProjectPath 'Assets\TramaRoadsHDRP\Settings.meta')
}

$taskPackagesPath = Join-Path $taskProjectPath 'Packages'
New-Item -ItemType Directory -Path $taskPackagesPath -Force | Out-Null
$taskDependencies = [ordered]@{}
$taskDependencies[$taskCorePackageName] = 'file:../../../Releases/' + $taskCoreTarball.FileName
if ($taskVisualTarball) {
    $taskDependencies[$taskVisualPackageName] = 'file:../../../Releases/' + $taskVisualTarball.FileName
}
$taskDependencies[$taskPipelinePackageName] = $taskPipelineVersion
$taskManifest = [ordered]@{ dependencies = $taskDependencies }
if (-not $WithoutVisuals) {
    $taskManifest.testables = @($taskCorePackageName)
}
$taskManifestPath = Join-Path $taskPackagesPath 'manifest.json'
[IO.File]::WriteAllText($taskManifestPath, (($taskManifest | ConvertTo-Json -Depth 8) + "`n"), [Text.UTF8Encoding]::new($false))

$taskEditorAssets = Join-Path $taskProjectPath 'Assets\Editor'
New-Item -ItemType Directory -Path $taskEditorAssets -Force | Out-Null
$taskAcceptanceSource = Join-Path $PSScriptRoot 'UpmAcceptance\PackageAcceptance.cs'
if (-not (Test-Path -LiteralPath $taskAcceptanceSource -PathType Leaf)) {
    throw "Falta el harness de aceptación: $taskAcceptanceSource"
}
$taskAcceptanceTarget = Join-Path $taskEditorAssets 'PackageAcceptance.cs'
Copy-Item -LiteralPath $taskAcceptanceSource -Destination $taskAcceptanceTarget -Force
foreach ($taskHelper in Get-ChildItem -LiteralPath (Join-Path $PSScriptRoot 'UpmAcceptance') -Filter '*.cs' -File) {
    if ($taskHelper.Name -ne 'PackageAcceptance.cs') {
        Copy-Item -LiteralPath $taskHelper.FullName -Destination (Join-Path $taskEditorAssets $taskHelper.Name) -Force
    }
}
[IO.File]::WriteAllText((Join-Path $taskEditorAssets 'PackageAcceptance.cs.meta'), "fileFormatVersion: 2`nguid: 4c98f4794ed34a70bc81ae2c8a4a052e`n", [Text.UTF8Encoding]::new($false))

$taskVisualSettings = if ($taskPipelineLower -eq 'urp') {
    [ordered]@{
        shader = 'Trama Roads/URP/Road Surface'
        renderPipelineTag = 'UniversalPipeline'
        profile = 'Packages/com.tramaroads.urp/Runtime/Surfaces/AsphaltSurfaceProfile.asset'
        materials = [ordered]@{
            asphalt = 'Packages/com.tramaroads.urp/Runtime/Materials/Asphalt.mat'
            sidewalk = 'Packages/com.tramaroads.urp/Runtime/Materials/Sidewalk.mat'
            curb = 'Packages/com.tramaroads.urp/Runtime/Materials/Curb.mat'
            whiteMarking = 'Packages/com.tramaroads.urp/Runtime/Materials/PaintWhite.mat'
            yellowMarking = 'Packages/com.tramaroads.urp/Runtime/Materials/PaintYellow.mat'
            signBorder = 'Packages/com.tramaroads.urp/Runtime/Materials/SignRed.mat'
            signText = 'Packages/com.tramaroads.urp/Runtime/Materials/SignText.mat'
        }
    }
}
else {
    [ordered]@{
        shader = 'Trama Roads/HDRP/Road Surface'
        renderPipelineTag = 'HDRenderPipeline'
        profile = 'Packages/com.tramaroads.hdrp/Runtime/Surfaces/AsphaltHDRPSurfaceProfile.asset'
        lightingProfile = 'Assets/TramaRoadsHDRP/Settings/TramaRoadsHDRPVolume.asset'
        pipelineAsset = 'Assets/TramaRoadsHDRP/Settings/TramaRoadsHDRP.asset'
        materials = [ordered]@{
            asphalt = 'Packages/com.tramaroads.hdrp/Runtime/Materials/AsphaltHDRP.mat'
            sidewalk = 'Packages/com.tramaroads.hdrp/Runtime/Materials/SidewalkHDRP.mat'
            curb = 'Packages/com.tramaroads.hdrp/Runtime/Materials/CurbHDRP.mat'
            whiteMarking = 'Packages/com.tramaroads.hdrp/Runtime/Materials/PaintWhiteHDRP.mat'
            yellowMarking = 'Packages/com.tramaroads.hdrp/Runtime/Materials/PaintYellowHDRP.mat'
            signBorder = 'Packages/com.tramaroads.hdrp/Runtime/Materials/SignRedHDRP.mat'
            signText = 'Packages/com.tramaroads.hdrp/Runtime/Materials/SignTextHDRP.mat'
        }
    }
}
$taskConfig = [ordered]@{
    schemaVersion = 1
    pipeline = $taskPipelineLower
    pipelinePackage = $taskPipelinePackageName
    pipelineVersion = $taskPipelineVersion
    visualsIncluded = [bool](-not $WithoutVisuals)
    corePackage = $taskCorePackageName
    coreVersion = $taskCore.Version
    coreTarball = $taskCoreTarball.FileName
    coreTarballSha256 = $taskCoreTarball.Sha256
    visualPackage = if ($taskVisualTarball) { $taskVisualPackageName } else { '' }
    visualVersion = if ($taskVisualTarball) { $taskVisual.Version } else { '' }
    visualTarball = if ($taskVisualTarball) { $taskVisualTarball.FileName } else { '' }
    visualTarballSha256 = if ($taskVisualTarball) { $taskVisualTarball.Sha256 } else { '' }
    visual = $taskVisualSettings
}
$taskConfigPath = Join-Path $taskEditorAssets 'TramaRoadsUpmAcceptance.json'
[IO.File]::WriteAllText($taskConfigPath, (($taskConfig | ConvertTo-Json -Depth 10) + "`n"), [Text.UTF8Encoding]::new($false))
[IO.File]::WriteAllText((Join-Path $taskEditorAssets 'TramaRoadsUpmAcceptance.json.meta'), "fileFormatVersion: 2`nguid: 51c8db1fdb8c46dcaab256483edc98cb`n", [Text.UTF8Encoding]::new($false))

if ($Mode -eq 'Prepare') {
    [pscustomobject]@{
        Mode = $Mode
        Pipeline = $taskPipelineUpper
        ProjectPath = $taskProjectPath
        ManifestPath = $taskManifestPath
        CoreTarball = $taskCoreTarball.FileName
        VisualTarball = if ($taskVisualTarball) { $taskVisualTarball.FileName } else { $null }
        Prepared = $true
        Smoke = 'Not run'
    }
    return
}

. (Join-Path $PSScriptRoot 'Resolve-UnityEditor.ps1')
$taskEditorResolved = Resolve-UnityEditorPath -ProjectPath $taskProjectPath -EditorPath $EditorPath
$taskEditorResolved = [IO.Path]::GetFullPath($taskEditorResolved)
if (-not (Test-Path -LiteralPath $taskEditorResolved -PathType Leaf)) {
    throw "Unity Editor 6000.6.7f1 no está disponible: $taskEditorResolved"
}

$taskValidationDirectory = Join-Path $taskProjectPath 'Reports\Validation'
New-Item -ItemType Directory -Path $taskValidationDirectory -Force | Out-Null
$taskSmokeLog = Join-Path $taskValidationDirectory ('upm-' + $taskPipelineLower + '-smoke.log')
$taskSmokeProof = Join-Path $taskValidationDirectory ('upm-' + $taskPipelineLower + '-proof.json')
$taskSmokeCapture = Join-Path $taskValidationDirectory ('upm-' + $taskPipelineLower + '-starter.png')
$taskUnityBaseArguments = @('-batchmode', '-force-d3d11', '-projectPath', $taskProjectPath)

if (-not $WithoutVisuals -and -not $SkipTests) {
    $taskTestResults = Join-Path $taskValidationDirectory "upm-$taskPipelineLower-editmode-results.xml"
    $taskTestLog = Join-Path $taskValidationDirectory "upm-$taskPipelineLower-editmode-tests.log"
    $taskTestArguments = $taskUnityBaseArguments + @(
        '-runTests', '-testPlatform', 'EditMode', '-testResults', $taskTestResults, '-logFile', $taskTestLog
    )
    Invoke-TaskUnity -ResolvedEditorPath $taskEditorResolved -Arguments $taskTestArguments -LogPath $taskTestLog -Purpose "$taskPipelineUpper EditMode suite"
    if (-not (Test-Path -LiteralPath $taskTestResults -PathType Leaf)) {
        throw "Unity no generó las pruebas $taskPipelineUpper esperadas: $taskTestResults"
    }
    [xml]$taskTestReport = Get-Content -LiteralPath $taskTestResults -Raw
    $taskTestRun = $taskTestReport.'test-run'
    if ([int]$taskTestRun.total -le 0 -or [int]$taskTestRun.failed -gt 0 -or $taskTestRun.result -ne 'Passed') {
        throw "$taskPipelineUpper EditMode falló: total=$($taskTestRun.total), aprobadas=$($taskTestRun.passed), fallidas=$($taskTestRun.failed). Revisar $taskTestLog"
    }
}

$taskSmokeArguments = $taskUnityBaseArguments + @(
    '-executeMethod', 'TramaRoads.UpmAcceptance.PackageAcceptance.Run',
    '-logFile', $taskSmokeLog, '-quit'
)
Invoke-TaskUnity -ResolvedEditorPath $taskEditorResolved -Arguments $taskSmokeArguments -LogPath $taskSmokeLog -Purpose 'package acceptance smoke'
if (-not (Test-Path -LiteralPath $taskSmokeProof -PathType Leaf) -or
    -not (Test-Path -LiteralPath $taskSmokeCapture -PathType Leaf)) {
    throw "Unity no generó la evidencia esperada en $taskValidationDirectory"
}
$taskProof = Get-Content -LiteralPath $taskSmokeProof -Raw | ConvertFrom-Json
if ($taskProof.status -cne 'PASS') {
    throw "La aceptación del paquete no pasó. Revisar $taskSmokeProof y $taskSmokeLog"
}

$taskFeatureProofPath = $null
if ($Mode -in @('Features', 'PlayerBuild')) {
    $taskFeatureProofPath = Join-Path $taskValidationDirectory "release-features-$taskPipelineLower.json"
    $taskFeatureLog = Join-Path $taskValidationDirectory "release-features-$taskPipelineLower.log"
    $taskFeatureArguments = $taskUnityBaseArguments + @(
        '-executeMethod', 'TramaRoads.UpmAcceptance.ReleaseFeatureAcceptance.Run',
        '-logFile', $taskFeatureLog, '-quit'
    )
    Invoke-TaskUnity -ResolvedEditorPath $taskEditorResolved -Arguments $taskFeatureArguments -LogPath $taskFeatureLog -Purpose 'release feature acceptance'
    if (-not (Test-Path -LiteralPath $taskFeatureProofPath -PathType Leaf)) {
        throw "Falta la evidencia de funciones: $taskFeatureProofPath"
    }
    $taskFeatureProof = Get-Content -LiteralPath $taskFeatureProofPath -Raw | ConvertFrom-Json
    if ($taskFeatureProof.status -cne 'PASS') { throw "Falló la aceptación de funciones: $taskFeatureProofPath" }
    if ($Mode -eq 'PlayerBuild') {
        $taskBuildLog = Join-Path $taskValidationDirectory "release-build-$taskPipelineLower.log"
        $taskBuildArguments = $taskUnityBaseArguments + @(
            '-executeMethod', 'TramaRoads.UpmAcceptance.ReleaseFeatureAcceptance.BuildPlayer',
            '-logFile', $taskBuildLog, '-quit'
        )
        Invoke-TaskUnity -ResolvedEditorPath $taskEditorResolved -Arguments $taskBuildArguments -LogPath $taskBuildLog -Purpose 'installed release Windows player build'
        $taskFeatureProof = Get-Content -LiteralPath $taskFeatureProofPath -Raw | ConvertFrom-Json
        if ($taskFeatureProof.status -cne 'PASS' -or $taskFeatureProof.buildStatus -cne 'Succeeded') {
            throw "Falló el build del consumidor instalado: $taskFeatureProofPath"
        }
    }
}

[pscustomobject]@{
    Mode = $Mode
    Pipeline = $taskPipelineUpper
    ProjectPath = $taskProjectPath
    ManifestPath = $taskManifestPath
    CoreTarball = $taskCoreTarball.FileName
    VisualTarball = if ($taskVisualTarball) { $taskVisualTarball.FileName } else { $null }
    Proof = $taskSmokeProof
    Capture = $taskSmokeCapture
    FeatureProof = $taskFeatureProofPath
    EditModeResults = if (-not $WithoutVisuals -and -not $SkipTests) { $taskTestResults } else { $null }
    TestsSkipped = [bool]$SkipTests
    Status = $taskProof.status
}
