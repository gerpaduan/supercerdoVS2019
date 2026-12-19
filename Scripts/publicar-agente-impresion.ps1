<#
.SYNOPSIS
  Compila el agente de impresion, lo firma y lo deja listo para publicar en WebCore (Utilidades + auto-actualizacion).
.DESCRIPTION
  1. Compila PrintAgent en Release (dotnet build: el proyecto es estilo SDK sobre net472).
  2. Copia el .exe a WebCore\wwwroot\Content\downloads\CarniSys.PrintAgent.exe (instalador de un solo archivo).
  3. Lo firma y escribe CarniSys.PrintAgent.json (version, sha256, firma, tamano, fecha) con scripts\firmar-agente.ps1, con la
     misma clave que el de balanza (desde 2.3.0, 2026-12-19). Sin firma, el agente no se puede actualizar solo ni lo puede
     instalar el agente de balanza (POST /actualizar e /instalar-agente).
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

# --- 3) Firmar y escribir el manifiesto (misma clave que el de balanza, 2026-12-19) ---
$r = & (Join-Path $PSScriptRoot 'firmar-agente.ps1') -Exe $exeDestino -Manifiesto $manifiesto

"Agente de impresion $($r.Version) firmado y listo."
"  exe        : $exeDestino ($($r.Tamano) bytes)"
"  sha256     : $($r.Sha256)"
"  manifiesto : $manifiesto"
"Siguiente: git add -f WebCore/wwwroot/Content/downloads/CarniSys.PrintAgent.exe WebCore/wwwroot/Content/downloads/CarniSys.PrintAgent.json, commit y deploy."
