<#
.SYNOPSIS
  Compila el agente de balanza, lo firma y lo deja listo para publicar en WebCore (Utilidades + auto-actualizacion).
.DESCRIPTION
  1. Compila Carnisys.Balanza.Agent en Release (MSBuild de Visual Studio).
  2. Copia el .exe a WebCore\wwwroot\Content\downloads\.
  3. Lo firma y escribe Carnisys.Balanza.Agent.json con scripts\firmar-agente.ps1 (comun a los dos agentes desde 2026-12-19):
     clave PRIVADA de ~/hosts/carnisys-balanza-firma.env, comprobada contra la PUBLICA de AgentesComun\VerificacionAgentes.cs.
  Despues hay que commitear ambos archivos (el .gitignore ignora *.exe: usar `git add -f` para el .exe) y desplegar WebCore.
  Ver docs/06-datos-e-integraciones/balanzas-e-impresoras.md.
.PARAMETER SinCompilar
  Usa el .exe ya compilado en Carnisys.Balanza.Agent\bin\Release (no recompila).
.EXAMPLE
  powershell -ExecutionPolicy Bypass -File scripts\publicar-agente-balanza.ps1
#>
param([switch]$SinCompilar)

$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent $PSScriptRoot
$proyecto = Join-Path $repo 'Carnisys.Balanza.Agent\Carnisys.Balanza.Agent.csproj'
$salida = Join-Path $repo 'Carnisys.Balanza.Agent\bin\Release'
$exeCompilado = Join-Path $salida 'Carnisys.Balanza.Agent.exe'
$destinoDir = Join-Path $repo 'WebCore\wwwroot\Content\downloads'
$exeDestino = Join-Path $destinoDir 'Carnisys.Balanza.Agent.exe'
$manifiesto = Join-Path $destinoDir 'Carnisys.Balanza.Agent.json'

# --- 1) Compilar ---
if (-not $SinCompilar) {
    $vswhere = Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio\Installer\vswhere.exe'
    $msbuild = $null
    if (Test-Path $vswhere) { $msbuild = & $vswhere -latest -find 'MSBuild\**\Bin\MSBuild.exe' | Select-Object -First 1 }
    if (-not $msbuild) { throw 'No se encontro MSBuild (Visual Studio). El agente es .NET Framework y no compila con dotnet build.' }
    & $msbuild $proyecto -p:Configuration=Release -v:m -nologo
    if ($LASTEXITCODE -ne 0) { throw 'La compilacion fallo.' }
}
if (-not (Test-Path $exeCompilado)) { throw "No existe $exeCompilado" }

# --- 2) Copiar ---
New-Item -ItemType Directory -Force $destinoDir | Out-Null
Copy-Item $exeCompilado $exeDestino -Force

# --- 3) Firmar y escribir el manifiesto (comun a los dos agentes) ---
$r = & (Join-Path $PSScriptRoot 'firmar-agente.ps1') -Exe $exeDestino -Manifiesto $manifiesto

"Agente $($r.Version) firmado y listo."
"  exe        : $exeDestino ($($r.Tamano) bytes)"
"  sha256     : $($r.Sha256)"
"  manifiesto : $manifiesto"
"Siguiente: git add -f WebCore/wwwroot/Content/downloads/Carnisys.Balanza.Agent.exe WebCore/wwwroot/Content/downloads/Carnisys.Balanza.Agent.json, commit y deploy."
