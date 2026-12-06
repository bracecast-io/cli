#requires -Version 7.0
# Write the CLI reference the website's CLI page is built from. A CLI test fails when the file is stale.
$ErrorActionPreference = 'Stop'
$cli = Split-Path -Parent $PSScriptRoot
$out = Join-Path (Split-Path -Parent $cli) 'website/src/data/cli-reference.json'
$json = dotnet run --project (Join-Path $cli 'src') -- reference
if ($LASTEXITCODE) { exit $LASTEXITCODE }
[IO.File]::WriteAllText($out, (($json -join "`n").TrimEnd() + "`n"), [Text.UTF8Encoding]::new($false))
Write-Host "wrote $out"
