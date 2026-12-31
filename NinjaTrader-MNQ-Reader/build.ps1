param(
    [string]$NinjaTraderBin = 'C:\Program Files\NinjaTrader 8\bin'
)
$ErrorActionPreference = 'Stop'
$project = Join-Path $PSScriptRoot 'MnqReader.csproj'
$dll = Join-Path $NinjaTraderBin 'NinjaTrader.Client.dll'
if (-not (Test-Path -LiteralPath $dll -PathType Leaf)) {
    throw "Missing $dll. Supply -NinjaTraderBin with the correct folder."
}
if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) {
    throw 'Install a .NET SDK and the .NET Framework 4.8 Developer Pack (or Visual Studio with .NET desktop development).'
}
& dotnet build $project -c Release "-p:NinjaTraderBin=$NinjaTraderBin"
if ($LASTEXITCODE -ne 0) { throw "Build failed (exit $LASTEXITCODE)." }
Write-Host "Built: $(Join-Path $PSScriptRoot 'bin\Release\net48\MnqReader.exe')"
