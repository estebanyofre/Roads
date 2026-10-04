param(
    [ValidateSet('Verify', 'Capture', 'Network', 'NetworkCapture', 'NetworkBuild')]
    [string]$Action = 'Verify',
    [string]$ProjectPath,
    [string]$EditorPath
)

$ErrorActionPreference = 'Stop'
$taskRoot = Split-Path -Parent $PSScriptRoot
$taskProject = if ([string]::IsNullOrEmpty($ProjectPath)) { Join-Path $taskRoot 'Unity\TramaRoadsHDRP' } else { [IO.Path]::GetFullPath($ProjectPath) }
$taskLog = Join-Path $taskRoot ('unity-hdrp-' + $Action.ToLowerInvariant() + '.log')
. (Join-Path $PSScriptRoot 'Resolve-UnityEditor.ps1')
$EditorPath = Resolve-UnityEditorPath -ProjectPath $taskProject -EditorPath $EditorPath
if (-not (Test-Path -LiteralPath (Join-Path $taskProject 'Packages\manifest.json'))) {
    throw "Proyecto HDRP incompleto: falta Packages\manifest.json."
}

$taskMethods = @{
    Verify = 'TramaRoads.HDRP.Editor.HdrpVisualDemoBuilder.BuildValidateAndCapture'
    Capture = 'TramaRoads.HDRP.Editor.HdrpVisualDemoBuilder.CaptureDemo'
    Network = 'TramaRoads.Editor.NetworkDemoBuilder.BuildValidateAndCapture'
    NetworkCapture = 'TramaRoads.Editor.NetworkDemoBuilder.Capture'
    NetworkBuild = 'TramaRoads.Editor.NetworkDemoBuilder.BuildPlayer'
}
$taskArguments = @(
    '-batchmode',
    '-force-d3d11',
    '-projectPath', ('"' + $taskProject + '"'),
    '-quit',
    '-executeMethod', $taskMethods[$Action],
    '-logFile', ('"' + $taskLog + '"')
)
Write-Output "Unity HDRP: $Action. Log: $taskLog"
$taskProcess = Start-Process -FilePath $EditorPath -ArgumentList $taskArguments -WindowStyle Hidden -PassThru
$taskProcess.WaitForExit()
if ($taskProcess.ExitCode -ne 0) {
    throw "Unity HDRP terminó con código $($taskProcess.ExitCode). Revisar $taskLog"
}
Write-Output "Unity HDRP terminó correctamente. Revisar Reports para la evidencia de $Action."
