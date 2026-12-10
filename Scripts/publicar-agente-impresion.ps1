<#
.SYNOPSIS
  Compila el agente de impresion y lo deja listo para publicar en WebCore (Utilidades).
.DESCRIPTION
  1. Compila PrintAgent en Release (dotnet build: el proyecto es estilo SDK sobre net472).
  2. Copia el .exe a WebCore\wwwroot\Content\downloads\CarniSys.PrintAgent.exe (instalador de un solo archivo).
  3. Escribe CarniSys.PrintAgent.json (version, sha256, tamano, fecha) al lado del .exe: lo lee Utilidades para mostrar
     Instalar / Reinstalar.
  A diferencia del de balanza, todavia no se firma ni se actualiza solo (PENDIENTE: /actualizar con firma RSA).
  Despues hay que commitear ambos archivos (el .gitignore ignora *.exe: usar `git add -f` para el .exe) y desplegar WebCore.
  Ver docs/06-datos-e-integraciones/balanzas-e-impresoras.md.
.PARAMETER SinCompilar
  Usa el .exe ya compilado en PrintAgent\bin\Release\net472 (no recompila).
.EXAMPLE
  powershell -ExecutionPolicy Bypass -File scripts\publicar-agente-impresion.ps1
#>
param([switch]$SinCompilar)

$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent $PSScriptRoot
$proyecto = Join-Path $repo 'PrintAgent\CarniSys.PrintAgent.csproj'
$exeCompilado = Join-Path $repo 'PrintAgent\bin\Release\net472\CarniSys.PrintAgent.exe'
$destinoDir = Join-Path $repo 'WebCore\wwwroot\Content\downloads'
$exeDestino = Join-Path $destinoDir 'CarniSys.PrintAgent.exe'
$manifiesto = Join-Path $destinoDir 'CarniSys.PrintAgent.json'

# --- 1) Compilar ---
if (-not $SinCompilar) {
    & dotnet build $proyecto -c Release -v q -nologo
    if ($LASTEXITCODE -ne 0) { throw 'La compilacion fallo.' }
}
if (-not (Test-Path $exeCompilado)) { throw "No existe $exeCompilado" }

# --- 2) Copiar ---
New-Item -ItemType Directory -Force $destinoDir | Out-Null
Copy-Item $exeCompilado $exeDestino -Force
$bytes = [IO.File]::ReadAllBytes($exeDestino)
$sha = [System.Security.Cryptography.SHA256]::Create()
$hash = ([BitConverter]::ToString($sha.ComputeHash($bytes)) -replace '-', '').ToLowerInvariant()

# --- 3) Manifiesto ---
$version = [Diagnostics.FileVersionInfo]::GetVersionInfo($exeDestino).FileVersion
$version3 = (($version.Split('.'))[0..2] -join '.')
$json = [ordered]@{
    version = $version3
    sha256  = $hash
    tamano  = $bytes.Length
    fecha   = (Get-Date).ToString('yyyy-MM-ddTHH:mm:ss')
} | ConvertTo-Json
[IO.File]::WriteAllText($manifiesto, $json, (New-Object System.Text.UTF8Encoding($false)))

"Agente de impresion $version3 listo."
"  exe        : $exeDestino ($($bytes.Length) bytes)"
"  sha256     : $hash"
"  manifiesto : $manifiesto"
"Siguiente: git add -f WebCore/wwwroot/Content/downloads/CarniSys.PrintAgent.exe WebCore/wwwroot/Content/downloads/CarniSys.PrintAgent.json, commit y deploy."
