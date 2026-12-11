# Se corre en la PC de desarrollo: sube a Servidor SM el paquete WebCore y el script publicar-webcore-sm.ps1, y lo
# ejecuta alli. Host, puerto y usuario salen de ~/hosts/servidorsm.env (nunca la clave: la piden scp y ssh, y la
# escribe la persona). La primera vez ssh pregunta si se confia en el servidor.
#
#   powershell -NoProfile -ExecutionPolicy Bypass -File subir-y-publicar-sm.ps1 -Zip C:\ruta\WebCore-sm-AAAAMMDD.zip
#
# -BorrarSobrantes: solo si una corrida anterior listo archivos que el paquete no trae y se decidio borrarlos.
param(
    [Parameter(Mandatory = $true)][string]$Zip,
    [string]$ArchivoHost = (Join-Path $HOME 'hosts\servidorsm.env'),
    [string]$CarpetaRemota = 'C:\WebCore_upload',
    [switch]$BorrarSobrantes,
    # Script SQL (aditivo e idempotente) que se aplica en SM ANTES de publicar, con la cuenta de Windows de la sesion SSH.
    # Si falla, no se publica.
    # OJO: en Servidor SM la cuenta del SSH (carnisys-deploy) NO tiene acceso a la base (error 18456), asi que alli este
    # parametro no sirve: el script SQL se corre aparte con un usuario de SQL (ver despliegue-y-publicacion.md, 2026-12-10).
    [string]$ScriptSql,
    [string]$InstanciaSql = '.\SQLEXPRESS',
    [string]$BaseSql = 'SuperCerdo'
)

$ErrorActionPreference = 'Stop'

$scriptPublicar = Join-Path $PSScriptRoot 'publicar-webcore-sm.ps1'
$aSubir = @($Zip, $scriptPublicar)
if ($ScriptSql) { $aSubir += $ScriptSql }
foreach ($archivo in ($aSubir + $ArchivoHost)) {
    if (-not (Test-Path -LiteralPath $archivo -PathType Leaf)) { throw "No existe $archivo" }
}

# Solo se leen las tres claves necesarias para conectar.
$conexion = @{}
foreach ($linea in Get-Content -LiteralPath $ArchivoHost) {
    if ($linea -match '^\s*(HOST_IP|SSH_PORT|SSH_USER)\s*=\s*(.*?)\s*$') { $conexion[$Matches[1]] = $Matches[2].Trim('"', "'") }
}
foreach ($clave in @('HOST_IP', 'SSH_PORT', 'SSH_USER')) {
    if (-not $conexion[$clave]) { throw "Falta $clave en $ArchivoHost" }
}
$destinoSsh = '{0}@{1}' -f $conexion['SSH_USER'], $conexion['HOST_IP']

$nombreZip = Split-Path -Leaf $Zip
if ($nombreZip -match '\s') { throw 'El nombre del zip no puede tener espacios' }
$hashZip = (Get-FileHash -LiteralPath $Zip -Algorithm SHA256).Hash

Write-Host "Subiendo $nombreZip (SHA256 $hashZip). Va a pedir la clave." -ForegroundColor Cyan
& scp -P $conexion['SSH_PORT'] @aSubir "${destinoSsh}:$($CarpetaRemota.Replace('\', '/'))/"
if ($LASTEXITCODE -ne 0) { throw "scp fallo (codigo $LASTEXITCODE): no se publico nada" }

if ($ScriptSql) {
    $nombreSql = Split-Path -Leaf $ScriptSql
    Write-Host "Aplicando $nombreSql en la base $BaseSql. Va a pedir la clave." -ForegroundColor Cyan
    & ssh -p $conexion['SSH_PORT'] $destinoSsh "sqlcmd -S $InstanciaSql -E -b -d $BaseSql -i $CarpetaRemota\$nombreSql"
    if ($LASTEXITCODE -ne 0) { throw "El script SQL fallo (codigo $LASTEXITCODE): no se publico el codigo. Correrlo a mano en SSMS y repetir sin -ScriptSql." }
}

$comando = "powershell -NoProfile -ExecutionPolicy Bypass -File $CarpetaRemota\publicar-webcore-sm.ps1 " +
    "-Zip $CarpetaRemota\$nombreZip -Sha256 $hashZip"
if ($BorrarSobrantes) { $comando += ' -BorrarSobrantes' }

Write-Host 'Publicando en el servidor. Va a pedir la clave otra vez.' -ForegroundColor Cyan
& ssh -p $conexion['SSH_PORT'] $destinoSsh $comando
$resultado = $LASTEXITCODE
if ($resultado -eq 0) { Write-Host 'Listo: publicado.' -ForegroundColor Green }
else { Write-Host "No quedo publicado (codigo $resultado): leer los mensajes de arriba." -ForegroundColor Red }
exit $resultado
