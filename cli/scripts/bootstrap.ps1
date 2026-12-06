#requires -Version 7.0
# Restore the CLI's packages.
$ErrorActionPreference = 'Stop'
Push-Location (Split-Path -Parent $PSScriptRoot)
try {
    dotnet restore
    if ($LASTEXITCODE) { exit $LASTEXITCODE }
} finally { Pop-Location }
