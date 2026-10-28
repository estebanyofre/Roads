param(
    [ValidateSet('urp', 'hdrp')][string]$Pipeline = 'urp',
    [switch]$Streamed,
    [switch]$ShowWindow
)
$repo = Split-Path -Parent $PSScriptRoot
$name = if ($Streamed) { 'HighwayStreamed.exe' } else { 'HighwayDemo.exe' }
$player = Join-Path $repo "Unity/Builds/highway-$Pipeline/$name"
$report = Join-Path $repo "Reports/Validation/highway-$Pipeline-benchmark$(if ($Streamed) { '-streamed' }).json"
if (!(Test-Path -LiteralPath $player)) { throw "Build the player first: $player" }
New-Item -ItemType Directory -Force -Path (Split-Path -Parent $report) | Out-Null
if (Test-Path -LiteralPath $report) { Remove-Item -LiteralPath $report }
$windowStyle = if ($ShowWindow) { 'Normal' } else { 'Hidden' }
$process = Start-Process -FilePath $player -ArgumentList @("-highwayBenchmark", "-highwayReport", "`"$report`"") -WindowStyle $windowStyle -PassThru
if (!$process.WaitForExit(600000)) { $process.Kill(); throw "Benchmark timed out after 10 minutes." }
if ($process.ExitCode -ne 0) { throw "Player exited with code $($process.ExitCode)" }
if (!(Test-Path -LiteralPath $report)) { throw "Player did not produce a report: $report" }
Write-Output "Report: $report"
