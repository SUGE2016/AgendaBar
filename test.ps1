$ErrorActionPreference = 'Stop'
Push-Location $PSScriptRoot
try {
    & .\build.ps1
    $testDir = Join-Path $PSScriptRoot ('.build\test-' + [guid]::NewGuid().ToString('N'))
    New-Item -ItemType Directory -Path $testDir -Force | Out-Null
    $oldData = $env:AGENDABAR_HOME
    try {
        $env:AGENDABAR_HOME = Join-Path $testDir 'data'
        $result = Start-Process -FilePath .\bin\AgendaBar.exe -ArgumentList '--self-test' -WindowStyle Hidden -Wait -PassThru -RedirectStandardOutput (Join-Path $testDir 'stdout.txt') -RedirectStandardError (Join-Path $testDir 'stderr.txt')
        Get-Content (Join-Path $testDir 'stdout.txt')
        if ($result.ExitCode -ne 0) { Get-Content (Join-Path $testDir 'stderr.txt'); throw 'Self-test failed.' }
    } finally { $env:AGENDABAR_HOME = $oldData }
} finally { Pop-Location }
