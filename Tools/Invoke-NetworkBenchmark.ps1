param(
    [ValidateSet('urp', 'hdrp')]
    [string]$Pipeline = 'urp',
    [int]$TimeoutSeconds = 180
)

$ErrorActionPreference = 'Stop'
$taskRoot = Split-Path -Parent $PSScriptRoot
$taskPlayer = Join-Path $taskRoot "Unity\Builds\$Pipeline\TramaRoadsDemo.exe"
$taskReport = Join-Path $taskRoot "Reports\Validation\network-runtime-$Pipeline.json"
$taskCapture = [System.IO.Path]::ChangeExtension($taskReport, '.render.png')
$taskLog = Join-Path $taskRoot "Reports\Validation\network-runtime-$Pipeline.log"
if (-not (Test-Path -LiteralPath $taskPlayer)) {
    throw "No existe la build $Pipeline. Ejecutar NetworkBuild primero."
}
if ($TimeoutSeconds -le 0) { throw 'TimeoutSeconds debe ser positivo.' }
if (Test-Path -LiteralPath $taskReport) { Remove-Item -LiteralPath $taskReport -Force }
if (Test-Path -LiteralPath $taskCapture) { Remove-Item -LiteralPath $taskCapture -Force }
$taskBaseArguments = @('-force-d3d11', '-screen-fullscreen', '0', '-screen-width', '1280', '-screen-height', '720',
    '-tramaBenchmark', '-tramaReport', ('"' + $taskReport + '"'), '-logFile', ('"' + $taskLog + '"'))
foreach ($taskMode in @('window', 'offscreen')) {
    if (Test-Path -LiteralPath $taskReport) { Remove-Item -LiteralPath $taskReport -Force }
    if (Test-Path -LiteralPath $taskCapture) { Remove-Item -LiteralPath $taskCapture -Force }
    $taskArguments = $taskBaseArguments
    if ($taskMode -eq 'offscreen') { $taskArguments += '-tramaOffscreen' }
    $taskProcess = Start-Process -FilePath $taskPlayer -ArgumentList $taskArguments -WindowStyle Hidden -PassThru
    $taskClock = [Diagnostics.Stopwatch]::StartNew()
    while (-not $taskProcess.WaitForExit(250)) {
        if ($taskClock.Elapsed.TotalSeconds -ge $TimeoutSeconds) {
            Stop-Process -Id $taskProcess.Id -Force
            throw "La muestra $Pipeline superó el tiempo máximo. Revisar $taskLog."
        }
    }
    if ($taskProcess.ExitCode -ne 0 -or -not (Test-Path -LiteralPath $taskReport)) {
        throw "La muestra $Pipeline no produjo un informe válido. Revisar $taskLog."
    }
    $taskResult = Get-Content -LiteralPath $taskReport -Raw | ConvertFrom-Json
    if ($taskResult.samples -lt 240) { throw 'La muestra de rendimiento está incompleta.' }
    if ($taskMode -eq 'window') {
        if (-not $taskResult.renderingObserved -or -not $taskResult.drawCallsAvailable -or $taskResult.meanDrawCalls -le 0) {
            Write-Output 'La ventana oculta no registró draw calls positivos. Repitiendo mediante solicitudes SRP a un target de 1280x720.'
            continue
        }
    }
    else {
        $taskCapturePathMatches = [string]::Equals([string]$taskResult.renderCapturePath, $taskCapture,
            [System.StringComparison]::OrdinalIgnoreCase)
        $taskCaptureExists = $taskCapturePathMatches -and (Test-Path -LiteralPath $taskCapture -PathType Leaf)
        $taskCaptureBytes = if ($taskCaptureExists) { (Get-Item -LiteralPath $taskCapture).Length } else { 0 }
        $taskOffscreenProofValid =
            $taskResult.renderMode -eq 'offscreen-standard-request' -and
            $taskResult.endCameraRenderingCallbacks -ge 240 -and
            $taskResult.renderProbeSampledPixelCount -gt 0 -and
            $taskResult.renderProbeNonUniformPixelCount -gt 0 -and
            $taskResult.visibleStreetMeshRendererCount -gt 0 -and
            $taskResult.renderProbeRoadPixelDifferenceCount -gt 0 -and
            $taskCaptureExists -and $taskCaptureBytes -gt 8 -and
            $taskResult.submitRenderRequestCpuSamples -ge 240 -and
            $taskResult.meanSubmitRenderRequestCpuMs -ge 0 -and
            $taskResult.p95SubmitRenderRequestCpuMs -ge 0 -and
            -not $taskResult.gpuTimingAvailable -and $taskResult.meanGpuMs -lt 0
        if (-not $taskOffscreenProofValid) {
            throw 'La prueba offscreen no confirmó callbacks de cámara, píxeles no uniformes, contribución visible de calzada y PNG reciente.'
        }
    }
    Write-Output "Benchmark $Pipeline guardado: $taskReport"
    Write-Output "Modo de renderizado: $($taskResult.renderMode)"
    if ($taskMode -eq 'offscreen') {
        Write-Output "Render confirmado: callbacks $($taskResult.endCameraRenderingCallbacks); muestras no uniformes $($taskResult.renderProbeNonUniformPixelCount)/$($taskResult.renderProbeSampledPixelCount); MeshRenderers de calzada en frustum $($taskResult.visibleStreetMeshRendererCount); muestras distintas al ocultar calzada $($taskResult.renderProbeRoadPixelDifferenceCount)."
        Write-Output "PNG de inspección: $taskCapture"
        Write-Output "CPU SubmitRenderRequest medio/p95: $($taskResult.meanSubmitRenderRequestCpuMs)/$($taskResult.p95SubmitRenderRequestCpuMs) ms; mide CPU del envío, no GPU."
    }
    else {
        Write-Output "Frame medio $($taskResult.meanFrameMs) ms; draw calls medio $($taskResult.meanDrawCalls)."
    }
    Write-Output "GPU: $($taskResult.graphicsDevice); GPU disponible: $($taskResult.gpuTimingAvailable); frame GPU: $($taskResult.meanGpuMs) ms"
    break
}
