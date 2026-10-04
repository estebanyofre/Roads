param(
    [ValidateSet('Verify', 'Capture', 'CreateDemo', 'DayNight', 'Tests', 'Performance', 'Network', 'NetworkCapture', 'NetworkBuild')]
    [string]$Action = 'Verify',
    [string]$ProjectPath,
    [string]$EditorPath
)

$ErrorActionPreference = 'Stop'
$taskRoot = Split-Path -Parent $PSScriptRoot
$taskProject = if ([string]::IsNullOrEmpty($ProjectPath)) { Join-Path $taskRoot 'Unity\TramaRoadsURP' } else { [IO.Path]::GetFullPath($ProjectPath) }
$taskLog = Join-Path $taskRoot ('unity-' + $Action.ToLowerInvariant() + '.log')
. (Join-Path $PSScriptRoot 'Resolve-UnityEditor.ps1')
$EditorPath = Resolve-UnityEditorPath -ProjectPath $taskProject -EditorPath $EditorPath

$taskMethods = @{
    Verify = 'TramaRoads.Editor.VisualDemoBuilder.RefreshAndVerify'
    Capture = 'TramaRoads.Editor.VisualDemoBuilder.CaptureVisualDemo'
    CreateDemo = 'TramaRoads.Editor.VisualDemoBuilder.CreateVisualDemo'
    DayNight = 'TramaRoads.Editor.VisualDemoDayNightCapture.CaptureDayAndNight'
    Performance = 'TramaRoads.Editor.PerformanceBaselineAnalyzer.AnalyzeAndWrite'
    Network = 'TramaRoads.Editor.NetworkDemoBuilder.BuildValidateAndCapture'
    NetworkCapture = 'TramaRoads.Editor.NetworkDemoBuilder.Capture'
    NetworkBuild = 'TramaRoads.Editor.NetworkDemoBuilder.BuildPlayer'
}
$taskArguments = @('-batchmode', '-force-d3d11', '-projectPath', ('"' + $taskProject + '"'))
if ($Action -eq 'Tests') {
    $taskReportFolder = Join-Path $taskRoot 'Reports\Validation'
    New-Item -ItemType Directory -Path $taskReportFolder -Force | Out-Null
    $taskTestResults = Join-Path $taskReportFolder 'editmode-results.xml'
    if (Test-Path -LiteralPath $taskTestResults) {
        Remove-Item -LiteralPath $taskTestResults -Force
    }
    $taskArguments += @('-runTests', '-testPlatform', 'EditMode', '-testResults', ('"' + $taskTestResults + '"'))
}
else {
    $taskArguments += @('-quit', '-executeMethod', $taskMethods[$Action])
}
$taskArguments += @('-logFile', ('"' + $taskLog + '"'))
Write-Output "Unity: $Action. Log: $taskLog"
$taskProcess = Start-Process -FilePath $EditorPath -ArgumentList $taskArguments -WindowStyle Hidden -PassThru
$taskProcess.WaitForExit()
if ($taskProcess.ExitCode -ne 0) {
    throw "Unity terminó con código $($taskProcess.ExitCode). Revisar $taskLog"
}
Write-Output "Unity terminó correctamente. Revisar Reports para la evidencia de $Action."
if ($Action -eq 'Tests' -and -not (Test-Path -LiteralPath $taskTestResults)) {
    throw "Unity no generó el informe de pruebas esperado: $taskTestResults"
}
if ($Action -eq 'Tests') {
    [xml]$taskTestReport = Get-Content -LiteralPath $taskTestResults
    $taskRun = $taskTestReport.'test-run'
    if ([int]$taskRun.total -le 0 -or [int]$taskRun.failed -gt 0) {
        throw "Suite inválida: total=$($taskRun.total), passed=$($taskRun.passed), failed=$($taskRun.failed)."
    }
    Write-Output "EditMode: $($taskRun.passed)/$($taskRun.total) aprobadas; $($taskRun.skipped) omitidas."
}
