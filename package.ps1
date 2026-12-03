$ErrorActionPreference = 'Stop'
Push-Location $PSScriptRoot
try {
    & .\test.ps1
    $version = (Get-Content VERSION -Raw).Trim()
    $stage = Join-Path $PSScriptRoot ('.build\package-' + [guid]::NewGuid().ToString('N'))
    $out = Join-Path $PSScriptRoot 'artifacts'
    New-Item -ItemType Directory -Path $stage,$out -Force | Out-Null
    $files = @('AgendaBar.exe','AgendaBar.exe.config','Ical.Net.dll','NodaTime.dll','Portable.System.DateTimeOnly.dll','System.Buffers.dll','System.Memory.dll','System.Numerics.Vectors.dll','System.Runtime.CompilerServices.Unsafe.dll')
    foreach ($file in $files) { Copy-Item -LiteralPath (Join-Path 'bin' $file) -Destination $stage }
    foreach ($file in @('LICENSE','QUICKSTART.md','THIRD_PARTY_NOTICES.md')) { Copy-Item -LiteralPath $file -Destination $stage }
    Copy-Item -LiteralPath licenses,docs,skills,examples -Destination $stage -Recurse
    Compress-Archive -Path (Join-Path $stage '*') -DestinationPath (Join-Path $out 'AgendaBar-windows-x64.zip') -Force
    & dotnet build launcher\AgendaBar.Launcher.csproj --nologo -v:minimal -p:RestoreLockedMode=true
    if ($LASTEXITCODE -ne 0) { throw 'Standalone launcher build failed.' }
    Copy-Item -LiteralPath .build\launcher-bin\AgendaBar.exe -Destination (Join-Path $out 'AgendaBar.exe')
    $smoke = Start-Process -FilePath (Join-Path $out 'AgendaBar.exe') -ArgumentList '--self-test' -WindowStyle Hidden -Wait -PassThru -RedirectStandardOutput (Join-Path $stage 'launcher-test.txt') -RedirectStandardError (Join-Path $stage 'launcher-error.txt')
    if ($smoke.ExitCode -ne 0) { Get-Content (Join-Path $stage 'launcher-error.txt'); throw 'Standalone executable self-test failed.' }
    $source = Join-Path $PSScriptRoot ('.build\source-' + [guid]::NewGuid().ToString('N'))
    New-Item -ItemType Directory -Path $source -Force | Out-Null
    foreach ($file in @('src','assets','.github','docs','licenses','skills','examples','.gitignore','.gitattributes','AgendaBar.csproj','global.json','NuGet.Config','packages.lock.json','VERSION','README.md','QUICKSTART.md','LICENSE','THIRD_PARTY_NOTICES.md','CONTRIBUTING.md','build.ps1','test.ps1','package.ps1')) {
        Copy-Item -LiteralPath $file -Destination $source -Recurse
    }
    New-Item -ItemType Directory -Path (Join-Path $source 'launcher') -Force | Out-Null
    foreach ($file in @('Launcher.cs','AgendaBar.Launcher.csproj','packages.lock.json')) { Copy-Item -LiteralPath (Join-Path 'launcher' $file) -Destination (Join-Path $source 'launcher') }
    Compress-Archive -Path (Join-Path $source '*') -DestinationPath (Join-Path $out 'AgendaBar-source.zip') -Force
    $lines = foreach ($name in @('AgendaBar.exe','AgendaBar-windows-x64.zip','AgendaBar-source.zip')) {
        '{0}  {1}' -f (Get-FileHash (Join-Path $out $name) -Algorithm SHA256).Hash.ToLowerInvariant(),$name
    }
    [IO.File]::WriteAllLines((Join-Path $out 'SHA256SUMS.txt'),$lines,[Text.UTF8Encoding]::new($false))
    Write-Output "AgendaBar $version ready in artifacts."
} finally { Pop-Location }
