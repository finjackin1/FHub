# Compila o FHubLuz (driver virtual da Iluminacao Dinamica) em dist\driver e testa a logica. Nao instala nem assina nada.
# Precisa do MSVC + SDK do Windows e do WDK extraido do NuGet (Microsoft.Windows.WDK.x64) em ..\_ferramentas\wdk, ou FINJ_WDK.
$ErrorActionPreference = 'Stop'
$raiz = Split-Path $PSScriptRoot -Parent
$fonte = Join-Path $raiz 'fonte\Driver\FHubLuz'; $obj = Join-Path $fonte 'obj'; $dist = Join-Path $raiz 'dist\driver'
$wdk = @($env:FINJ_WDK, (Join-Path $raiz '..\_ferramentas\wdk')) | Where-Object { $_ -and (Test-Path "$_\c\Include\wdf\umdf\2.31\wdf.h") } | Select-Object -First 1
if (-not $wdk) { throw 'WDK nao encontrado: extraia o pacote NuGet Microsoft.Windows.WDK.x64 em ..\_ferramentas\wdk' }
$wdk = (Resolve-Path "$wdk\c").Path
$vs = & "${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer\vswhere.exe" -latest -products * -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath
if (-not $vs) { throw 'compilador C++ (MSVC) nao encontrado' }
New-Item -ItemType Directory -Force $obj, $dist | Out-Null
cmd /c "`"$vs\VC\Auxiliary\Build\vcvars64.bat`" >nul 2>&1 && set" | ForEach-Object { $k, $v = $_ -split '=', 2; if ($k -and $v) { Set-Item "env:$k" $v } }
function Rodar($exe, $a) { $o = & $exe @a | Out-String; if ($LASTEXITCODE -ne 0) { Write-Host $o; throw "$(Split-Path $exe -Leaf) falhou" }; $o.Trim() }
Push-Location $fonte
try {
    Rodar 'cl.exe' @('/nologo', '/utf-8', '/W4', '/WX', '/MT', '/Foobj\', '/Feobj\teste.exe', 'teste.c') | Out-Null
    Rodar "$obj\teste.exe" @() | Write-Host
    Rodar 'cl.exe' @('/nologo', '/utf-8', '/c', '/O2', '/W4', '/WX', '/wd4324', '/MT', '/GS', '/guard:cf', '/DUNICODE', '/D_UNICODE', '/D_AMD64_', '/DUMDF_DRIVER', '/DUMDF_VERSION_MAJOR=2', '/DUMDF_VERSION_MINOR=31',
        '/external:W0', "/external:I$wdk\Include\wdf\umdf\2.31", "/external:I$wdk\Include\10.0.26100.0\km", '/external:anglebrackets', '/Foobj\', 'driver.c') | Out-Null
    Rodar 'link.exe' @('/nologo', '/DLL', '/SUBSYSTEM:WINDOWS', '/guard:cf', '/OPT:REF', '/OPT:ICF', "/OUT:$dist\FHubLuz.dll", "/IMPLIB:$obj\FHubLuz.lib", 'obj\driver.obj',
        "$wdk\Lib\wdf\umdf\x64\2.31\WdfDriverStubUm.lib", 'ntdll.lib', 'kernel32.lib') | Out-Null
    Copy-Item FHubLuz.inf $dist -Force
    $iv = Get-ChildItem "$wdk\tools" -Recurse -Filter infverif.exe | Where-Object FullName -match '\\x64\\' | Select-Object -First 1 -ExpandProperty FullName
    Rodar $iv @('/v', '/w', "$dist\FHubLuz.inf") | Write-Host
    $ic = Get-ChildItem "$wdk\bin" -Recurse -Filter Inf2Cat.exe | Select-Object -First 1 -ExpandProperty FullName
    Rodar $ic @("/driver:$dist", '/os:10_CO_X64', '/uselocaltime') | Write-Host
} finally { Pop-Location }
Copy-Item (Join-Path $PSScriptRoot 'driver-instalar.ps1'), (Join-Path $PSScriptRoot 'driver-remover.ps1') $dist -Force -ErrorAction SilentlyContinue
Get-ChildItem $dist | Select-Object Name, Length | Format-Table | Out-String | Write-Host
