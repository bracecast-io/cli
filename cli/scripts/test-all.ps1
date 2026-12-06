#requires -Version 7.0
# Build and test the CLI. Integration tests against an environment run only with BRC_CLI_INTEGRATION=1 and BRC_ENV_URL set.
$ErrorActionPreference = 'Stop'
Push-Location (Split-Path -Parent $PSScriptRoot)
try {
    dotnet test
    if ($LASTEXITCODE) { exit $LASTEXITCODE }
} finally { Pop-Location }
