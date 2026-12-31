# FHub — compila e empacota. Uso:
#   ferramentas\empacotar.ps1            -> publica dist\FHub (autocontido, atualiza NO LUGAR), roda o autoteste e reabre o FHub
#   ferramentas\empacotar.ps1 -Rapido    -> só compila (Debug) e põe os programas em fonte\FHub\bin\...\programas (para testar)
#   ferramentas\empacotar.ps1 -Foto <pasta> [-Rapido] -> depois tira as fotos de cada aba (autoteste --foto)
param([switch]$Rapido, [string]$Foto = "")
$ErrorActionPreference = 'Stop'
$raiz = Split-Path $PSScriptRoot -Parent
# dotnet com SDK: FINJ_DOTNET > ..\_ferramentas\dotnet (preparar-pc.ps1) > A:\opt\dotnet > PATH
$dn = @($env:FINJ_DOTNET, (Join-Path $raiz '..\_ferramentas\dotnet\dotnet.exe'), 'A:\opt\dotnet\dotnet.exe') + @((Get-Command dotnet -All -ErrorAction SilentlyContinue).Source) |
    Where-Object { $_ -and (Test-Path $_) -and (& $_ --list-sdks 2>$null) } | Select-Object -First 1
if (-not $dn) { throw '.NET SDK nao encontrado: rode _perfil\preparar-pc.ps1' }
$dn = (Resolve-Path $dn).Path
$env:DOTNET_ROOT = Split-Path $dn; $env:DOTNET_NOLOGO = '1'; $env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
# pacotes baixados ficam ao lado do dotnet portátil (sobrevivem à formatação), não em %USERPROFILE%\.nuget
if ($dn -notlike "$env:ProgramFiles*") { $env:NUGET_PACKAGES = Join-Path (Split-Path (Split-Path $dn)) 'nuget-pacotes' }
$programas = Get-ChildItem (Join-Path $raiz 'fonte\Programas') -Directory

function Compilar($proj, $cfg, $saida) {
    $a = @('build', $proj, '-c', $cfg, '-nologo', '-clp:ErrorsOnly', '-v', 'q')
    if ($saida) { $a += @('-o', $saida) }
    $o = & $dn @a 2>&1 | Out-String
    if ($LASTEXITCODE -ne 0) { ($o -split "`n" | Where-Object { $_ -match 'error' } | ForEach-Object { ($_ -replace '\[A:[^\]]*\]', '' -replace '^.*fonte\\', '').Trim() } | Select-Object -Unique) -join "`n" | Write-Host; throw "falhou: $proj" }
}

function FecharFHub {
    $ps = Get-Process FHub -ErrorAction SilentlyContinue
    $script:estavaAberto = [bool]$ps
    # pede para sair (faz o "ao fechar" de cada programa); à força só se não atender
    foreach ($p in $ps) { try { Start-Process $p.Path -ArgumentList '--sair' -Wait } catch {} }
    foreach ($p in $ps) { try { $p.WaitForExit(8000) | Out-Null } catch {} }
    Get-Process FHub -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue
}

if ($Rapido) {
    Compilar (Join-Path $raiz 'fonte\FHub\FHub.csproj') 'Debug' $null
    $bin = Get-ChildItem (Join-Path $raiz 'fonte\FHub\bin\Debug') -Directory | Sort-Object LastWriteTime -Descending | Select-Object -First 1 -ExpandProperty FullName
    New-Item -ItemType Directory -Force (Join-Path $bin 'programas') | Out-Null
    foreach ($p in $programas) {
        Compilar (Join-Path $p.FullName "$($p.Name).csproj") 'Debug' $null
        $pd = Get-ChildItem (Join-Path $p.FullName 'bin\Debug') -Directory | Sort-Object LastWriteTime -Descending | Select-Object -First 1 -ExpandProperty FullName
        Copy-Item (Join-Path $pd "$($p.Name).dll") (Join-Path $bin 'programas') -Force
    }
    $exe = Join-Path $bin 'FHub.exe'
} else {
    $tmp = Join-Path $env:TEMP "fhub-build-$(Get-Random)"
    try {
        $pub = Join-Path $tmp 'FHub'
        $o = & $dn publish (Join-Path $raiz 'fonte\FHub\FHub.csproj') -c Release -r win-x64 --self-contained true -p:PublishReadyToRun=false -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:DebugType=None -o $pub -nologo -v q 2>&1 | Out-String
        if ($LASTEXITCODE -ne 0) { Write-Host $o; throw 'publish falhou' }
        New-Item -ItemType Directory -Force (Join-Path $pub 'programas') | Out-Null
        $pub = (Get-Item $pub).FullName # %TEMP% pode vir curto (FINJAC~1) e estragar o Substring abaixo
        foreach ($p in $programas) {
            $s = Join-Path $tmp "p-$($p.Name)"
            Compilar (Join-Path $p.FullName "$($p.Name).csproj") 'Release' $s
            Copy-Item (Join-Path $s "$($p.Name).dll") (Join-Path $pub 'programas') -Force
        }
        Copy-Item (Join-Path $raiz 'LICENSE') (Join-Path $pub 'LICENSE.txt'); Copy-Item (Join-Path $raiz 'THIRD-PARTY-NOTICES.txt') $pub
        FecharFHub
        # atualiza dist\FHub NO LUGAR: só copia o que mudou (config, dados e relatórios ficam)
        $dist = Join-Path $raiz 'dist\FHub'; New-Item -ItemType Directory -Force $dist | Out-Null
        $n = 0
        Get-ChildItem $pub -Recurse -File | ForEach-Object {
            $rel = $_.FullName.Substring($pub.Length + 1); $dst = Join-Path $dist $rel
            if (-not (Test-Path $dst) -or (Get-FileHash $dst).Hash -ne (Get-FileHash $_.FullName).Hash) {
                New-Item -ItemType Directory -Force (Split-Path $dst) | Out-Null; Copy-Item $_.FullName $dst -Force; $n++
            }
        }
        Write-Host "dist\FHub atualizado: $n arquivo(s)"
        $exe = Join-Path $dist 'FHub.exe'
    } finally { Remove-Item $tmp -Recurse -Force -ErrorAction SilentlyContinue }
}

# autoteste (fora da tela, sem rede nem aparelho)
$argsT = if ($Foto) { @('--foto', $Foto) } else { @('--teste') }
$p = Start-Process $exe -ArgumentList $argsT -PassThru
if (-not $p.WaitForExit(90000)) { Stop-Process -Id $p.Id -Force; throw 'autoteste travou' }
Get-Content (Join-Path (Split-Path $exe) 'relatorios\autoteste.txt') | Write-Host
if ($p.ExitCode -ne 0) { throw "autoteste falhou ($($p.ExitCode))" }
# reabre só se estava aberto antes do build (regra da casa: fechou para o build, abre de novo, o .exe NOVO)
if (-not $Rapido -and $script:estavaAberto) { Start-Process $exe | Out-Null; Write-Host 'FHub reaberto (dist\FHub).' }
