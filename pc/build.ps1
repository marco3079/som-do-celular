# Compila com o compilador que já vem no Windows. Não precisa instalar nada.
param([switch]$Teste)
$ErrorActionPreference = 'Stop'
$csc = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
$out = Join-Path $PSScriptRoot 'dist'
New-Item -ItemType Directory -Force $out | Out-Null
$src = Get-ChildItem "$PSScriptRoot\src\*.cs" | ForEach-Object FullName
$fw = Split-Path $csc
$winmd = "$env:WINDIR\System32\WinMetadata"   # API do Bluetooth, já presente no Windows
$comum = '/nologo', '/optimize+', '/unsafe', '/platform:x64', '/warn:4', '/codepage:65001',
    '/r:System.Windows.Forms.dll', '/r:System.Drawing.dll', '/r:System.Core.dll',
    "/r:$fw\System.Runtime.dll", "/r:$fw\System.Runtime.WindowsRuntime.dll", "/r:$fw\System.Threading.Tasks.dll", "/r:$fw\System.Runtime.InteropServices.WindowsRuntime.dll",
    "/r:$winmd\Windows.Foundation.winmd", "/r:$winmd\Windows.Devices.winmd", "/r:$winmd\Windows.Media.winmd"
& $csc @comum /target:winexe "/out:$out\SomDoCelular.exe" "/resource:$PSScriptRoot\web\index.html,index.html" "/resource:$PSScriptRoot\web\w.js,w.js" "/win32icon:$PSScriptRoot\icone.ico" "/win32manifest:$PSScriptRoot\app.manifest" $src
if ($LASTEXITCODE) { throw 'Falha ao compilar' }
if ($Teste) {
    $lib = $src | Where-Object { $_ -notmatch '(App|Janela|Controles|Telas|Menu)\.cs$' }
    & $csc @comum /target:exe "/out:$out\Teste.exe" $lib "$PSScriptRoot\teste\Teste.cs"
    if ($LASTEXITCODE) { throw 'Falha ao compilar o teste' }
}
Get-ChildItem $out -Filter *.exe | Select-Object Name, Length
