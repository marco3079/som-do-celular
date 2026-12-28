# Compila com o compilador que já vem no Windows. Não precisa instalar nada.
param([switch]$Teste)
$ErrorActionPreference = 'Stop'
$csc = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
$out = Join-Path $PSScriptRoot 'dist'
New-Item -ItemType Directory -Force $out | Out-Null
$src = Get-ChildItem "$PSScriptRoot\src\*.cs" | ForEach-Object FullName
$comum = '/nologo', '/optimize+', '/unsafe', '/platform:x64', '/warn:4', '/codepage:65001',
    '/r:System.Windows.Forms.dll', '/r:System.Drawing.dll', '/r:System.Core.dll'
& $csc @comum /target:winexe "/out:$out\SomDoCelular.exe" "/resource:$PSScriptRoot\web\index.html,index.html" "/resource:$PSScriptRoot\web\w.js,w.js" "/win32manifest:$PSScriptRoot\app.manifest" $src
if ($LASTEXITCODE) { throw 'Falha ao compilar' }
if ($Teste) {
    $lib = $src | Where-Object { $_ -notlike '*App.cs' }
    & $csc @comum /target:exe "/out:$out\Teste.exe" $lib "$PSScriptRoot\teste\Teste.cs"
    if ($LASTEXITCODE) { throw 'Falha ao compilar o teste' }
}
Get-ChildItem $out -Filter *.exe | Select-Object Name, Length
