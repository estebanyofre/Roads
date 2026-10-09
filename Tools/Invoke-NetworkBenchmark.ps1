param(
    [ValidateSet('urp', 'hdrp')]
    [string]$Pipeline = 'urp',
    [int]$TimeoutSeconds = 180,
    [ValidateRange(320, 7680)]
    [int]$Width = 1920,
    [ValidateRange(200, 4320)]
    [int]$Height = 1080,
    [string]$OutputName = '',
    [string]$PlayerPath = ''
)

$ErrorActionPreference = 'Stop'
$taskRoot = Split-Path -Parent $PSScriptRoot
$taskPlayer = Join-Path $taskRoot "Unity\Builds\$Pipeline\TramaRoadsDemo.exe"
if (-not [string]::IsNullOrWhiteSpace($PlayerPath)) {
    $taskPlayer = [IO.Path]::GetFullPath($PlayerPath)
    $taskWorkspacePrefix = [IO.Path]::GetFullPath($taskRoot).TrimEnd([IO.Path]::DirectorySeparatorChar) + [IO.Path]::DirectorySeparatorChar
    if (-not $taskPlayer.StartsWith($taskWorkspacePrefix, [StringComparison]::OrdinalIgnoreCase) -or
        [IO.Path]::GetExtension($taskPlayer) -ine '.exe') {
        throw 'PlayerPath debe ser una build .exe dentro del workspace.'
    }
}
if ([string]::IsNullOrWhiteSpace($OutputName)) {
    $taskOutputStem = "network-runtime-$Pipeline"
}
else {
    if ([System.IO.Path]::GetFileName($OutputName) -ne $OutputName -or
        $OutputName -notmatch '^[A-Za-z0-9][A-Za-z0-9._-]*$') {
        throw 'OutputName debe ser un nombre de archivo simple, sin directorios ni caracteres especiales.'
    }
    $taskOutputExtension = [System.IO.Path]::GetExtension($OutputName)
    if ($taskOutputExtension -and $taskOutputExtension -ine '.json') {
        throw 'OutputName solo admite la extensión .json.'
    }
    $taskOutputStem = [System.IO.Path]::GetFileNameWithoutExtension($OutputName)
    if ([string]::IsNullOrWhiteSpace($taskOutputStem)) {
        throw 'OutputName no puede estar vacío.'
    }
}
$taskReport = Join-Path $taskRoot "Reports\Validation\$taskOutputStem.json"
$taskCapture = [System.IO.Path]::ChangeExtension($taskReport, '.render.png')
$taskLog = Join-Path $taskRoot "Reports\Validation\$taskOutputStem.log"
if (-not (Test-Path -LiteralPath $taskPlayer)) {
    throw "No existe la build $Pipeline. Ejecutar NetworkBuild primero."
}
if ($TimeoutSeconds -le 0) { throw 'TimeoutSeconds debe ser positivo.' }
if ([long]$Width * [long]$Height -gt [long]33177600) {
    throw 'La resolución no puede superar 33.177.600 píxeles.'
}
if (Test-Path -LiteralPath $taskReport) { Remove-Item -LiteralPath $taskReport -Force }
if (Test-Path -LiteralPath $taskCapture) { Remove-Item -LiteralPath $taskCapture -Force }

$taskBaseArguments = @(
    '-force-d3d11', '-screen-fullscreen', '0',
    '-screen-width', "$Width", '-screen-height', "$Height",
    '-tramaWidth', "$Width", '-tramaHeight', "$Height",
    '-tramaBenchmark', '-tramaReport', ('"' + $taskReport + '"'),
    '-logFile', ('"' + $taskLog + '"')
)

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
    if ($taskResult.requestedWidth -ne $Width -or $taskResult.requestedHeight -ne $Height) {
        throw 'El informe no conserva las dimensiones solicitadas al runtime.'
    }
    $taskDimensionsMatch = $taskResult.width -eq $Width -and $taskResult.height -eq $Height

    if ($taskMode -eq 'window') {
        if ($taskResult.renderMode -ne 'window') { throw 'El runtime no informó el modo de ventana esperado.' }
        if (-not $taskDimensionsMatch -or -not $taskResult.windowResolutionMatchesTarget) {
            Write-Output "La ventana reportó $($taskResult.width)x$($taskResult.height), no ${Width}x${Height}. Se intentará el target offscreen; esa prueba no dará un veredicto de 60 Hz."
            continue
        }

        $taskGraphicsDeviceValid =
            -not [string]::IsNullOrWhiteSpace([string]$taskResult.graphicsDevice) -and
            -not [string]::IsNullOrWhiteSpace([string]$taskResult.graphicsApi) -and
            $taskResult.graphicsApi -ne 'Null'
        $taskExpectedBudgetStatus = if ([double]$taskResult.p95GpuMs -le 16.667) { 'within' } else { 'over' }
        $taskWindowGpuProofValid =
            $taskResult.renderingObserved -and
            $taskResult.windowRenderingObserved -and
            $taskResult.gpuTimingAvailable -and
            $taskResult.gpuFrameBudgetAvailable -and
            $taskResult.gpuFrameBudgetMs -gt 0 -and
            [Math]::Abs([double]$taskResult.gpuFrameBudgetMs - 16.667) -lt 0.001 -and
            $taskResult.gpuFrameBudgetSampleCount -ge 120 -and
            $taskResult.endCameraRenderingCallbacks -ge 240 -and
            $taskResult.gpuFrameBudgetStatus -eq $taskExpectedBudgetStatus -and
            [bool]$taskResult.gpuFrameBudgetMet -eq ($taskExpectedBudgetStatus -eq 'within') -and
            $taskResult.meanGpuMs -gt 0 -and $taskResult.p95GpuMs -gt 0 -and
            $taskGraphicsDeviceValid
        if (-not $taskWindowGpuProofValid) {
            Write-Output 'La ventana no confirmó cámara renderizada y tiempos GPU válidos. Se intentará offscreen; esa prueba no dará un veredicto de 60 Hz.'
            continue
        }
    }
    else {
        if ($taskResult.renderMode -ne 'offscreen-standard-request') {
            throw 'El runtime no informó el modo offscreen esperado.'
        }
        if (-not $taskDimensionsMatch) {
            throw "El target offscreen reportó $($taskResult.width)x$($taskResult.height), no ${Width}x${Height}."
        }

        $taskCapturePathMatches = [string]::Equals([string]$taskResult.renderCapturePath, $taskCapture,
            [System.StringComparison]::OrdinalIgnoreCase)
        $taskCaptureExists = $taskCapturePathMatches -and (Test-Path -LiteralPath $taskCapture -PathType Leaf)
        $taskCaptureBytes = if ($taskCaptureExists) { (Get-Item -LiteralPath $taskCapture).Length } else { 0 }
        $taskOffscreenProofValid =
            $taskResult.endCameraRenderingCallbacks -ge 240 -and
            $taskResult.renderProbeSampledPixelCount -gt 0 -and
            $taskResult.renderProbeNonUniformPixelCount -gt 0 -and
            $taskResult.visibleStreetMeshRendererCount -gt 0 -and
            $taskResult.renderProbeRoadPixelDifferenceCount -gt 0 -and
            $taskCaptureExists -and $taskCaptureBytes -gt 8 -and
            $taskResult.submitRenderRequestCpuSamples -ge 240 -and
            $taskResult.meanSubmitRenderRequestCpuMs -ge 0 -and
            $taskResult.p95SubmitRenderRequestCpuMs -ge 0 -and
            -not $taskResult.windowRenderingObserved -and
            -not $taskResult.windowResolutionMatchesTarget -and
            -not $taskResult.gpuTimingAvailable -and $taskResult.meanGpuMs -lt 0 -and
            -not $taskResult.gpuFrameBudgetAvailable -and $taskResult.gpuFrameBudgetMs -lt 0 -and
            $taskResult.gpuFrameBudgetStatus -eq 'unavailable'
        if (-not $taskOffscreenProofValid) {
            throw 'La prueba offscreen no confirmó dimensiones, callbacks de cámara, píxeles no uniformes, contribución visible de calzada y PNG reciente.'
        }
    }

    Write-Output "Benchmark $Pipeline guardado: $taskReport"
    Write-Output "Modo de renderizado: $($taskResult.renderMode); resolución reportada: $($taskResult.width)x$($taskResult.height) (solicitada ${Width}x${Height})."
    if ($taskMode -eq 'offscreen') {
        Write-Output "Render confirmado: callbacks $($taskResult.endCameraRenderingCallbacks); muestras no uniformes $($taskResult.renderProbeNonUniformPixelCount)/$($taskResult.renderProbeSampledPixelCount); MeshRenderers de calzada en frustum $($taskResult.visibleStreetMeshRendererCount); muestras distintas al ocultar calzada $($taskResult.renderProbeRoadPixelDifferenceCount)."
        Write-Output "PNG de inspección: $taskCapture"
        Write-Output "CPU SubmitRenderRequest medio/p95: $($taskResult.meanSubmitRenderRequestCpuMs)/$($taskResult.p95SubmitRenderRequestCpuMs) ms; solo mide CPU de envío. GPU y veredicto de 60 Hz: no disponibles en modo offscreen."
    }
    else {
        $taskBudgetStatus = if ($taskResult.gpuFrameBudgetMet) { 'dentro' } else { 'supera' }
        Write-Output "Ventana observada: $($taskResult.endCameraRenderingCallbacks) callbacks de cámara; draw calls medio $($taskResult.meanDrawCalls)."
        Write-Output "GPU p95 $($taskResult.p95GpuMs) ms; presupuesto GPU $($taskResult.gpuFrameBudgetMs) ms: $taskBudgetStatus. Señal GPU solamente; no garantiza el FPS total del juego."
    }
    Write-Output "GPU: $($taskResult.graphicsDevice); tiempos GPU disponibles: $($taskResult.gpuTimingAvailable)"
    break
}
