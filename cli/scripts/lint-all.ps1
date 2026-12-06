#requires -Version 7.0
# Formatting and analyzers; the build already treats warnings as errors.
$ErrorActionPreference = 'Stop'
Push-Location (Split-Path -Parent $PSScriptRoot)
try {
    dotnet format Bracecast.Cli.slnx --verify-no-changes --exclude src/Contracts/Generated
    if ($LASTEXITCODE) { exit $LASTEXITCODE }
} finally { Pop-Location }
