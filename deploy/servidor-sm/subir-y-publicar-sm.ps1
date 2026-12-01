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
    [switch]$BorrarSobrantes
)

$ErrorActionPreference = 'Stop'

$scriptPublicar = Join-Path $PSScriptRoot 'publicar-webcore-sm.ps1'
foreach ($archivo in @($Zip, $scriptPublicar, $ArchivoHost)) {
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

Write-Host "1/2 Subiendo $nombreZip (SHA256 $hashZip). Va a pedir la clave." -ForegroundColor Cyan
& scp -P $conexion['SSH_PORT'] $Zip $scriptPublicar "${destinoSsh}:$($CarpetaRemota.Replace('\', '/'))/"
if ($LASTEXITCODE -ne 0) { throw "scp fallo (codigo $LASTEXITCODE): no se publico nada" }

$comando = "powershell -NoProfile -ExecutionPolicy Bypass -File $CarpetaRemota\publicar-webcore-sm.ps1 " +
    "-Zip $CarpetaRemota\$nombreZip -Sha256 $hashZip"
if ($BorrarSobrantes) { $comando += ' -BorrarSobrantes' }

Write-Host '2/2 Publicando en el servidor. Va a pedir la clave otra vez.' -ForegroundColor Cyan
& ssh -p $conexion['SSH_PORT'] $destinoSsh $comando
$resultado = $LASTEXITCODE
if ($resultado -eq 0) { Write-Host 'Listo: publicado.' -ForegroundColor Green }
else { Write-Host "No quedo publicado (codigo $resultado): leer los mensajes de arriba." -ForegroundColor Red }
exit $resultado
