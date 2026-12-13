param(
    [Parameter(Mandatory = $true)]
    [string]$PythonPath,
    [string]$DatabasePath = ''
)
# Compatibility entrypoint for tasks saved before the C# launcher.
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '..')).Path
$manager = Join-Path $root 'scheduler\bin\Release\net10.0\ScheduleManager.exe'
if (-not (Test-Path -LiteralPath $manager -PathType Leaf)) {
    [Console]::Error.WriteLine('C# scrape launcher missing. Run: dotnet build scheduler -c Release')
    exit 2
}
if (-not $DatabasePath) { $DatabasePath = 'data\pricewatch.sqlite3' }
$arguments = @('launch-scrape', $DatabasePath)
Push-Location -LiteralPath $root
try {
    & $manager @arguments
    $code = $LASTEXITCODE
} finally {
    Pop-Location
}
exit $code
