param()

$ErrorActionPreference = 'Stop'
$taskRoot = Split-Path -Parent $PSScriptRoot
$taskReportFolder = Join-Path $taskRoot 'Reports\Validation'
[xml]$taskTests = Get-Content -LiteralPath (Join-Path $taskReportFolder 'editmode-results.xml')
if ([int]$taskTests.'test-run'.total -lt 28 -or [int]$taskTests.'test-run'.failed -gt 0 -or
    $taskTests.'test-run'.result -ne 'Passed') {
    throw 'La suite debe estar aprobada antes de sincronizar las demos.'
}
$taskFingerprints = @('urp', 'hdrp') | ForEach-Object {
    $taskValidation = Get-Content -LiteralPath (Join-Path $taskReportFolder "network-structures-$_.md") -Raw
    if ($taskValidation -notmatch 'Resultado: PASS\.') { throw "La red $_ no está aprobada." }
    (Get-Content -LiteralPath (Join-Path $taskReportFolder "network-fingerprint-$_.txt") -Raw).Trim()
}
if ($taskFingerprints[0] -ne $taskFingerprints[1]) { throw 'Las redes no tienen el mismo fingerprint.' }
$taskFingerprintHash = (Get-FileHash -LiteralPath (Join-Path $taskReportFolder 'network-fingerprint-urp.txt')).Hash
foreach ($taskPipelineName in @('urp', 'hdrp')) {
    $taskNetworkReport = Get-Content -LiteralPath (Join-Path $taskReportFolder "network-structures-$taskPipelineName.md") -Raw
    if ($taskNetworkReport -notmatch [regex]::Escape($taskFingerprintHash)) {
        throw "El fingerprint guardado no coincide con el informe $taskPipelineName."
    }
}

$taskReceipts = foreach ($taskPipeline in @('URP', 'HDRP')) {
    $taskSource = Join-Path $taskRoot "Unity\TramaRoads${taskPipeline}CleanAcceptance"
    $taskTarget = Join-Path $taskRoot "Unity\TramaRoads$taskPipeline"
    $taskFolders = if ($taskPipeline -eq 'URP') {
        @('Assets\TramaRoadsNetwork', 'Assets\TramaRoads\Materials', 'Assets\TramaRoads\Surfaces',
          'Assets\TramaRoads\Scenes', 'Assets\TramaRoads\Shaders', 'Assets\TramaRoads\Textures\Generated')
    } else {
        @('Assets\TramaRoadsNetwork', 'Assets\TramaRoadsHDRP\Materials', 'Assets\TramaRoadsHDRP\Surfaces',
          'Assets\TramaRoadsHDRP\Scenes', 'Assets\TramaRoadsHDRP\Shaders', 'Assets\TramaRoadsHDRP\Textures', 'Assets\TramaRoadsHDRP\Settings')
    }
    $taskCopied = [Collections.Generic.List[string]]::new()
    foreach ($taskRelativeFolder in $taskFolders) {
        $taskSourceFolder = Join-Path $taskSource $taskRelativeFolder
        if (-not (Test-Path -LiteralPath $taskSourceFolder -PathType Container)) { throw "Falta $taskSourceFolder" }
        New-Item -ItemType Directory -Path (Join-Path $taskTarget $taskRelativeFolder) -Force | Out-Null
        $taskSourceFiles = Get-ChildItem -LiteralPath $taskSourceFolder -File -Recurse
        if (Test-Path -LiteralPath ($taskSourceFolder + '.meta')) {
            $taskSourceFiles = @((Get-Item -LiteralPath ($taskSourceFolder + '.meta'))) + @($taskSourceFiles)
        }
        foreach ($taskFile in $taskSourceFiles) {
            $taskRelativeFile = $taskFile.FullName.Substring($taskSource.Length + 1)
            $taskDestination = Join-Path $taskTarget $taskRelativeFile
            New-Item -ItemType Directory -Path (Split-Path -Parent $taskDestination) -Force | Out-Null
            Copy-Item -LiteralPath $taskFile.FullName -Destination $taskDestination -Force
            if ((Get-FileHash -LiteralPath $taskFile.FullName).Hash -ne (Get-FileHash -LiteralPath $taskDestination).Hash) {
                throw "Hash diferente al copiar $taskRelativeFile"
            }
            $taskCopied.Add($taskRelativeFile)
        }
    }
    foreach ($taskSetting in @('GraphicsSettings.asset', 'QualitySettings.asset', 'EditorBuildSettings.asset')) {
        $taskRelativeFile = 'ProjectSettings\' + $taskSetting
        $taskFrom = Join-Path $taskSource $taskRelativeFile
        $taskTo = Join-Path $taskTarget $taskRelativeFile
        Copy-Item -LiteralPath $taskFrom -Destination $taskTo -Force
        if ((Get-FileHash -LiteralPath $taskFrom).Hash -ne (Get-FileHash -LiteralPath $taskTo).Hash) {
            throw "Hash diferente al copiar $taskRelativeFile"
        }
        $taskCopied.Add($taskRelativeFile)
    }

    # Resolve references against consumer assets, the shared package and the consumer's installed dependencies.
    $taskKnownGuids = [Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
    foreach ($taskGuidRoot in @((Join-Path $taskTarget 'Assets'),
        (Join-Path $taskRoot 'Packages\com.tramaroads.core'), (Join-Path $taskTarget 'Library\PackageCache'))) {
        if (-not (Test-Path -LiteralPath $taskGuidRoot -PathType Container)) { continue }
        foreach ($taskMeta in Get-ChildItem -LiteralPath $taskGuidRoot -Filter '*.meta' -File -Recurse) {
            $taskMatch = [regex]::Match((Get-Content -LiteralPath $taskMeta.FullName -Raw), '(?m)^guid:\s*([a-fA-F0-9]{32})')
            if ($taskMatch.Success) { $null = $taskKnownGuids.Add($taskMatch.Groups[1].Value) }
        }
    }
    $taskReferenced = [Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
    foreach ($taskRelativeFile in $taskCopied) {
        if ([IO.Path]::GetExtension($taskRelativeFile) -notin @('.unity', '.asset', '.mat', '.prefab', '.terrainlayer')) { continue }
        foreach ($taskMatch in [regex]::Matches((Get-Content -LiteralPath (Join-Path $taskTarget $taskRelativeFile) -Raw),
            'guid:\s*([a-fA-F0-9]{32})')) {
            $taskGuid = $taskMatch.Groups[1].Value
            # Unity built-in resources use the reserved zero-prefixed GUID namespace.
            if ($taskGuid -notmatch '^0{16}') { $null = $taskReferenced.Add($taskGuid) }
        }
    }
    $taskMissing = @($taskReferenced | Where-Object { -not $taskKnownGuids.Contains($_) })
    if ($taskMissing.Count -gt 0) { throw "GUID sin resolver en ${taskPipeline}: $($taskMissing -join ', ')" }
    [pscustomobject]@{
        Pipeline = $taskPipeline
        CopiedFiles = $taskCopied.Count
        AllFileHashesEqual = $true
        ReferencedGuids = $taskReferenced.Count
        UnresolvedGuids = $taskMissing.Count
        Files = @($taskCopied)
    }
}
[pscustomobject]@{
    SyncedUtc = [DateTime]::UtcNow.ToString('o')
    TestResultsSha256 = (Get-FileHash -LiteralPath (Join-Path $taskReportFolder 'editmode-results.xml')).Hash
    PassedTests = [int]$taskTests.'test-run'.passed
    CenterlineFingerprint = $taskFingerprintHash
    Note = 'Only listed Trama demo assets and three project settings copied. URP template Assets/Settings is preserved. No Library, Packages, UserSettings or user content deleted. Reference check covers copied YAML, not every transitive serialized field of template/dependency assets; rendered equivalence is validated separately.'
    Consumers = @($taskReceipts)
} | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath (Join-Path $taskReportFolder 'network-demo-sync.json') -Encoding utf8
Write-Output 'Demos sincronizadas, hashes iguales y referencias de assets resueltas.'
