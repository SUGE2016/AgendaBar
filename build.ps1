$ErrorActionPreference = 'Stop'
Push-Location $PSScriptRoot
try {
    & dotnet msbuild AgendaBar.csproj /restore /p:RestoreLockedMode=true /t:Rebuild /nologo /verbosity:minimal
    if ($LASTEXITCODE -ne 0) { throw 'Build failed.' }
} finally { Pop-Location }
