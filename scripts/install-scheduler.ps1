param(
    [ValidatePattern('^([01]\d|2[0-3]):[0-5]\d$')]
    [string]$At = '09:00',
    [string]$PythonPath = ''
)
# Backward-compatible command-line installer for the C# schedule manager.
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$manager = Join-Path $root 'scheduler\bin\Release\net10.0\ScheduleManager.exe'
if (-not (Test-Path -LiteralPath $manager -PathType Leaf)) {
    throw 'Schedule manager missing. Run: dotnet build scheduler -c Release'
}
$arguments = @('save', $At, 'daily', 'Monday')
if ($PythonPath) { $arguments += $PythonPath }
Push-Location -LiteralPath $root
try {
    & $manager @arguments
    $code = $LASTEXITCODE
} finally {
    Pop-Location
}
exit $code
