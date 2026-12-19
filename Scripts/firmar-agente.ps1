<#
.SYNOPSIS
  Firma un .exe de agente ya copiado a WebCore\wwwroot\Content\downloads y escribe su manifiesto (<Agente>.json).
.DESCRIPTION
  Comun a scripts\publicar-agente-balanza.ps1 y publicar-agente-impresion.ps1 (2026-12-19: los dos agentes usan la misma clave).
  1. Firma el .exe (RSA-2048, SHA-256) con la clave PRIVADA de ~/hosts/carnisys-balanza-firma.env (nunca se imprime ni va al repo).
  2. Comprueba que la firma se verifica con la clave PUBLICA embebida en AgentesComun\VerificacionAgentes.cs (si no cierra, los
     agentes instalados rechazarian la descarga: aborta sin escribir el manifiesto).
  3. Escribe el manifiesto (version, sha256, firma, tamano, fecha): lo leen Utilidades (Instalar/Actualizar) y los agentes
     (POST /actualizar e /instalar-agente).
  Ver docs/06-datos-e-integraciones/balanzas-e-impresoras.md.
.PARAMETER Exe
  Ruta del .exe a firmar (el de downloads).
.PARAMETER Manifiesto
  Ruta del .json a escribir al lado.
#>
param(
    [Parameter(Mandatory = $true)][string]$Exe,
    [Parameter(Mandatory = $true)][string]$Manifiesto
)

$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent $PSScriptRoot
$archivoClave = Join-Path $env:USERPROFILE 'hosts\carnisys-balanza-firma.env'
$fuenteClave = Join-Path $repo 'AgentesComun\VerificacionAgentes.cs'

if (-not (Test-Path $Exe)) { throw "No existe $Exe" }
$bytes = [IO.File]::ReadAllBytes($Exe)

# --- 1) Firmar con la clave privada (fuera del repo) ---
if (-not (Test-Path $archivoClave)) { throw "Falta la clave de firma: $archivoClave (ver docs/06-datos-e-integraciones/balanzas-e-impresoras.md)" }
$linea = Get-Content $archivoClave | Where-Object { $_ -like 'FIRMA_PRIVATE_KEY_XML=*' } | Select-Object -First 1
if (-not $linea) { throw 'El archivo de clave no tiene FIRMA_PRIVATE_KEY_XML.' }
$rsa = New-Object System.Security.Cryptography.RSACryptoServiceProvider
$rsa.FromXmlString($linea.Substring('FIRMA_PRIVATE_KEY_XML='.Length))
$sha = [System.Security.Cryptography.SHA256]::Create()
$firma = $rsa.SignData($bytes, $sha)
$hash = ([BitConverter]::ToString($sha.ComputeHash($bytes)) -replace '-', '').ToLowerInvariant()

# --- 2) Comprobar contra la clave publica embebida en los agentes ---
$m = [regex]::Match((Get-Content $fuenteClave -Raw), 'ClavePublicaXml\s*=\s*"((?:[^"\\]|\\.)*)"')
if (-not $m.Success) { throw "No se pudo leer la clave publica de $fuenteClave" }
$rsaPublica = New-Object System.Security.Cryptography.RSACryptoServiceProvider
$rsaPublica.FromXmlString($m.Groups[1].Value.Replace('\"', '"'))
if (-not $rsaPublica.VerifyData($bytes, $sha, $firma)) {
    throw 'La firma NO se verifica con la clave publica embebida en los agentes: la clave privada de ~/hosts no corresponde. No se publica.'
}

# --- 3) Manifiesto ---
$version = [Diagnostics.FileVersionInfo]::GetVersionInfo($Exe).FileVersion
$version3 = (($version.Split('.'))[0..2] -join '.')
$json = [ordered]@{
    version = $version3
    sha256  = $hash
    firma   = [Convert]::ToBase64String($firma)
    tamano  = $bytes.Length
    fecha   = (Get-Date).ToString('yyyy-MM-ddTHH:mm:ss')
} | ConvertTo-Json
[IO.File]::WriteAllText($Manifiesto, $json, (New-Object System.Text.UTF8Encoding($false)))

[pscustomobject]@{ Version = $version3; Sha256 = $hash; Tamano = $bytes.Length }
