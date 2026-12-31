# Instala o driver virtual FHubLuz (Iluminacao Dinamica). Rode como administrador, na pasta com FHubLuz.inf, .dll e .cat.
#   -SoConferir  -> mostra o que faria, sem mudar nada
# O que muda no Windows:
#   1. cria um certificado so para este driver, assina o catalogo e APAGA a chave privada (ninguem mais assina nada com ele)
#   2. poe a parte publica em "Autoridades Raiz Confiaveis" e "Fornecedores Confiaveis" do computador
#   3. cria o aparelho virtual Root\FHubLuz e instala o driver nele
# Para desfazer tudo: driver-remover.ps1
param([switch]$SoConferir)
$ErrorActionPreference = 'Stop'
$pasta = if (Test-Path (Join-Path $PSScriptRoot 'FHubLuz.inf')) { $PSScriptRoot } else { Join-Path (Split-Path $PSScriptRoot -Parent) 'dist\driver' }
$inf = Join-Path $pasta 'FHubLuz.inf'; $cat = Join-Path $pasta 'FHubLuz.cat'
foreach ($f in $inf, $cat, (Join-Path $pasta 'FHubLuz.dll')) { if (-not (Test-Path $f)) { throw "falta $f (rode ferramentas\compilar-driver.ps1)" } }
if ([Environment]::OSVersion.Version.Build -lt 22621) { throw 'precisa do Windows 11 22H2 ou mais novo' }

Add-Type -TypeDefinition @'
using System; using System.ComponentModel; using System.Runtime.InteropServices; using System.Text;
public static class FHubLuzPnp {
  [StructLayout(LayoutKind.Sequential)] struct DEV { public int cb; public Guid g; public uint inst; public IntPtr r; }
  [DllImport("setupapi.dll", SetLastError=true)] static extern IntPtr SetupDiCreateDeviceInfoList(ref Guid g, IntPtr h);
  [DllImport("setupapi.dll", SetLastError=true, CharSet=CharSet.Unicode)] static extern bool SetupDiCreateDeviceInfoW(IntPtr s, string nome, ref Guid g, string desc, IntPtr h, uint f, ref DEV d);
  [DllImport("setupapi.dll", SetLastError=true, CharSet=CharSet.Unicode)] static extern bool SetupDiSetDeviceRegistryPropertyW(IntPtr s, ref DEV d, uint p, byte[] b, int n);
  [DllImport("setupapi.dll", SetLastError=true)] static extern bool SetupDiCallClassInstaller(uint f, IntPtr s, ref DEV d);
  [DllImport("setupapi.dll")] static extern bool SetupDiDestroyDeviceInfoList(IntPtr s);
  [DllImport("newdev.dll", SetLastError=true, CharSet=CharSet.Unicode)] static extern bool UpdateDriverForPlugAndPlayDevicesW(IntPtr h, string hw, string inf, uint f, out bool reinicia);
  public static void Criar(string hw) {
    var g = new Guid("745a17a0-74d3-11d0-b6fe-00a0c90f57da"); var s = SetupDiCreateDeviceInfoList(ref g, IntPtr.Zero);
    if (s == new IntPtr(-1)) throw new Win32Exception();
    try {
      var d = new DEV(); d.cb = Marshal.SizeOf(typeof(DEV));
      if (!SetupDiCreateDeviceInfoW(s, "FHubLuz", ref g, null, IntPtr.Zero, 1, ref d)) throw new Win32Exception();
      var b = Encoding.Unicode.GetBytes(hw + "\0\0");
      if (!SetupDiSetDeviceRegistryPropertyW(s, ref d, 1, b, b.Length)) throw new Win32Exception();
      if (!SetupDiCallClassInstaller(0x19, s, ref d)) throw new Win32Exception();
    } finally { SetupDiDestroyDeviceInfoList(s); }
  }
  public static bool Instalar(string hw, string inf) { bool r; if (!UpdateDriverForPlugAndPlayDevicesW(IntPtr.Zero, hw, inf, 1, out r)) throw new Win32Exception(); return r; }
}
'@
$ids = { @(Get-PnpDevice -Class HIDClass -ErrorAction SilentlyContinue | Where-Object { $_.HardwareID -contains 'Root\FHubLuz' }) }
$existe = @(& $ids).Count -gt 0
if ($SoConferir) { Write-Host "ok para instalar: $inf (aparelho ja existe: $existe)"; return }

$eu = New-Object Security.Principal.WindowsPrincipal([Security.Principal.WindowsIdentity]::GetCurrent())
if (-not $eu.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) { throw 'abra o PowerShell como administrador' }
$nome = 'CN=FHubLuz (driver local)'
$antigos = @(Get-ChildItem Cert:\LocalMachine\Root, Cert:\LocalMachine\TrustedPublisher | Where-Object Subject -eq $nome)

$cert = New-SelfSignedCertificate -Subject $nome -Type CodeSigningCert -KeyExportPolicy NonExportable -CertStoreLocation Cert:\LocalMachine\My -NotAfter (Get-Date).AddYears(10)
$cer = Join-Path $env:TEMP "fhubluz-$PID.cer"
try {
    Export-Certificate -Cert $cert -FilePath $cer | Out-Null
    Import-Certificate $cer -CertStoreLocation Cert:\LocalMachine\Root | Out-Null
    Import-Certificate $cer -CertStoreLocation Cert:\LocalMachine\TrustedPublisher | Out-Null
    $a = Set-AuthenticodeSignature $cat -Certificate $cert -HashAlgorithm SHA256
    if ($a.Status -ne 'Valid') { throw "assinatura: $($a.StatusMessage)" }
} finally {
    Remove-Item "Cert:\LocalMachine\My\$($cert.Thumbprint)" -DeleteKey -ErrorAction Continue
    Remove-Item $cer -ErrorAction SilentlyContinue
}
$antigos | Remove-Item -ErrorAction SilentlyContinue
if (-not $existe) { [FHubLuzPnp]::Criar('Root\FHubLuz') }
$reinicia = [FHubLuzPnp]::Instalar('Root\FHubLuz', $inf)
& $ids | Format-List Status, Problem, FriendlyName, InstanceId | Out-String | Write-Host
if ($reinicia) { Write-Host 'O Windows pediu para reiniciar.' }
Write-Host 'Pronto. Veja em Configuracoes > Personalizacao > Iluminacao Dinamica.'
