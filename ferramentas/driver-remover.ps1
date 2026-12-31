# Desfaz o driver-instalar.ps1: tira o aparelho virtual, o driver e o certificado. Rode como administrador.
$ErrorActionPreference = 'Stop'
$eu = New-Object Security.Principal.WindowsPrincipal([Security.Principal.WindowsIdentity]::GetCurrent())
if (-not $eu.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) { throw 'abra o PowerShell como administrador' }
Get-PnpDevice -Class HIDClass -ErrorAction SilentlyContinue | Where-Object { $_.HardwareID -contains 'Root\FHubLuz' } | ForEach-Object { pnputil /remove-device $_.InstanceId }
Get-WindowsDriver -Online | Where-Object { (Split-Path $_.OriginalFileName -Leaf) -eq 'FHubLuz.inf' } | ForEach-Object { pnputil /delete-driver $_.Driver /uninstall /force }
Get-ChildItem Cert:\LocalMachine\Root, Cert:\LocalMachine\TrustedPublisher, Cert:\LocalMachine\My | Where-Object Subject -eq 'CN=FHubLuz (driver local)' | Remove-Item
Write-Host 'FHubLuz removido.'
