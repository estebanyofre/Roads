param([ValidateSet('urp','hdrp')][string]$Pipeline = 'urp')
$ErrorActionPreference = 'Stop'
$taskRoot = Split-Path -Parent $PSScriptRoot
$taskSuffix = if ($Pipeline -eq 'hdrp') { 'HDRP' } else { 'URP' }
$taskProject = Join-Path $taskRoot "Unity/TramaRoads${taskSuffix}CleanAcceptance"
if (-not (Test-Path -LiteralPath "$taskProject/ProjectSettings/ProjectVersion.txt")) {
    throw 'Se requiere el consumidor CleanAcceptance aislado. No usar escenas principales.'
}
$taskEditorFolder = Join-Path $taskProject 'Assets/Editor'
New-Item -ItemType Directory -Path $taskEditorFolder -Force | Out-Null
foreach ($taskHarness in @('EditorSignsAcceptance.cs','PbrVisualAcceptance.cs')) {
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot "EditorAcceptance/$taskHarness") -Destination (Join-Path $taskEditorFolder $taskHarness) -Force
}
$taskVfxFolder = Join-Path $taskProject 'Assets/TramaRoadsUser/VFX/Shaders'
New-Item -ItemType Directory -Path $taskVfxFolder -Force | Out-Null
Copy-Item -LiteralPath (Join-Path $taskRoot "Packages/com.tramaroads.$Pipeline/Runtime/Shaders/TramaRoadVfx$taskSuffix.shader") -Destination $taskVfxFolder -Force
if ($Pipeline -eq 'hdrp') {
    $taskShaderFolder = Join-Path $taskProject 'Assets/TramaRoadsHDRP/Shaders'
    New-Item -ItemType Directory -Path $taskShaderFolder -Force | Out-Null
    $taskShaderText = [IO.File]::ReadAllText((Join-Path $taskRoot 'Packages/com.tramaroads.hdrp/Runtime/Shaders/TramaRoadSurfaceHDRP.shader'))
    $taskShaderText = $taskShaderText.Replace('Packages/com.tramaroads.hdrp/Runtime/Shaders/TramaRoadPuddleResponse.hlsl', 'Assets/TramaRoadsHDRP/Shaders/TramaRoadPuddleResponse.hlsl')
    [IO.File]::WriteAllText((Join-Path $taskShaderFolder 'TramaRoadSurfaceHDRP.shader'), $taskShaderText)
    Copy-Item -LiteralPath (Join-Path $taskRoot 'Packages/com.tramaroads.hdrp/Runtime/Shaders/TramaRoadPuddleResponse.hlsl') -Destination $taskShaderFolder -Force
}
else {
    $taskShaderFolder = Join-Path $taskProject 'Assets/TramaRoads/Shaders'
    New-Item -ItemType Directory -Path $taskShaderFolder -Force | Out-Null
    Copy-Item -LiteralPath (Join-Path $taskRoot 'Packages/com.tramaroads.urp/Runtime/Shaders/TramaRoadSurfaceURP.shader') -Destination $taskShaderFolder -Force
}
. (Join-Path $PSScriptRoot 'Resolve-UnityEditor.ps1')
$taskEditor = Resolve-UnityEditorPath -ProjectPath $taskProject
$taskLog = Join-Path $taskRoot "unity-pbr-$Pipeline.log"
$taskProcess = Start-Process $taskEditor -ArgumentList @('-batchmode','-force-d3d11','-projectPath',('"'+$taskProject+'"'),'-quit','-executeMethod','TramaRoads.WorkspaceAcceptance.PbrVisualAcceptance.Run','-logFile',('"'+$taskLog+'"')) -WindowStyle Hidden -PassThru
$taskProcess.WaitForExit()
if ($taskProcess.ExitCode -ne 0) { throw "Captura $Pipeline falló; revisar $taskLog." }
Write-Output "Capturas PBR/VFX $Pipeline PASS; Reports/VisualQuality/PBR-v1 y Reports/Validation/EditorSigns20261008."
