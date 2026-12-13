# Se corre en la PC de desarrollo: sube a San Lorenzo (SL) los scripts (y, en modo Publicar, el paquete WebCore) y corre
# publicar-webcore-sl.ps1 alli. Host, puerto, usuario e IP de la LAN salen de ~/hosts/sanlorenzo.env (nunca la clave: la
# piden scp y ssh, y la escribe la persona). Antes de usarlo, confirmar con el usuario que la PC de SL esta libre.
#
#   1) Solo lectura:  powershell -NoProfile -ExecutionPolicy Bypass -File subir-y-publicar-sl.ps1 -Modo Chequeo
#   2) Publicar:      powershell -NoProfile -ExecutionPolicy Bypass -File subir-y-publicar-sl.ps1 -Modo Publicar -Zip C:\ruta\x.zip -AplicarSql
#
# -DllVivoEsperado: los primeros 12 caracteres del SHA256 del WebCore.dll que SL deberia tener hoy (aborta si no coincide).
param(
    [Parameter(Mandatory = $true)][ValidateSet('Chequeo', 'Publicar')][string]$Modo,
    [string]$Zip,
    [string]$DllVivoEsperado,
    [string]$ArchivoHost = (Join-Path $HOME 'hosts\sanlorenzo.env'),
    [string]$CarpetaRemota = 'C:\WebCore_upload',
    [switch]$AplicarSql
)

$ErrorActionPreference = 'Stop'

# Este script vive en <repo>\deploy\san-lorenzo: $deploy = <repo>\deploy y $raiz = <repo>.
$deploy = Split-Path -Parent $PSScriptRoot
$raiz = Split-Path -Parent $deploy
$aSubir = @(
    (Join-Path $PSScriptRoot 'publicar-webcore-sl.ps1'),
    (Join-Path $deploy 'servidor-sm\chequeo-base-sm.sql'),
    (Join-Path $raiz 'Datos\DB-Procedures\20261126-Create_PosClaveUnica_Alter_agregarVenta.sql'),
    (Join-Path $raiz 'Datos\DB-Procedures\20261127-Create_FormatosCodigoBarras_SuperCerdo.sql'),
    (Join-Path $raiz 'Datos\DB-Procedures\20261208-Create_EgresosCaja_Atencion.sql'),
    (Join-Path $raiz 'Datos\DB-Procedures\20261209-Alter_LineaVenta_LineaExpendio_add_TaraKg.sql'),
    (Join-Path $raiz 'Datos\DB-Procedures\20261210-Alter_CortePor_add_TaraKg.sql'),
    (Join-Path $raiz 'Datos\DB-Procedures\20261210b-Alter_AuditoriaEliminaciones_add_Venta.sql'),
    (Join-Path $raiz 'Datos\DB-Procedures\20261212-Create_AuditoriaAutorizacionesRegistro.sql')
)
foreach ($archivo in ($aSubir + $ArchivoHost)) {
    if (-not (Test-Path -LiteralPath $archivo -PathType Leaf)) { throw "No existe $archivo" }
}

# Solo se leen las claves necesarias para conectar y probar el sitio (HOST_IP, SSH_PORT, SSH_USER, LAN_IP: primer token).
$conexion = @{}
foreach ($linea in Get-Content -LiteralPath $ArchivoHost) {
    if ($linea -match '^\s*(HOST_IP|SSH_PORT|SSH_USER|LAN_IP)\s*=\s*(\S+)') { $conexion[$Matches[1]] = $Matches[2].Trim('"', "'") }
}
foreach ($clave in @('HOST_IP', 'SSH_PORT', 'SSH_USER', 'LAN_IP')) {
    if (-not $conexion[$clave]) { throw "Falta $clave en $ArchivoHost" }
}
$destinoSsh = '{0}@{1}' -f $conexion['SSH_USER'], $conexion['HOST_IP']
$remotoScp = $CarpetaRemota.Replace('\', '/')

# La carpeta remota puede no existir. El shell por SSH de SL es cmd.exe (no PowerShell): sin pipes ni sintaxis de PowerShell.
Write-Host "1/3 Creando $CarpetaRemota en SL. Va a pedir la clave." -ForegroundColor Cyan
& ssh -p $conexion['SSH_PORT'] $destinoSsh "if not exist $CarpetaRemota mkdir $CarpetaRemota"
if ($LASTEXITCODE -ne 0) { throw "ssh fallo (codigo $LASTEXITCODE): no se hizo nada" }

$archivos = @($aSubir)
$argsRemotos = "-Modo $Modo -Carpeta $CarpetaRemota"
if ($Modo -eq 'Publicar') {
    if (-not $Zip -or -not (Test-Path -LiteralPath $Zip -PathType Leaf)) { throw 'En modo Publicar hace falta -Zip con un archivo existente' }
    $nombreZip = Split-Path -Leaf $Zip
    if ($nombreZip -match '\s') { throw 'El nombre del zip no puede tener espacios' }
    $hashZip = (Get-FileHash -LiteralPath $Zip -Algorithm SHA256).Hash
    $archivos += $Zip
    $urlSonda = 'https://{0}/CarniSysWeb/Login/Index' -f $conexion['LAN_IP']
    $argsRemotos += " -Zip $nombreZip -Sha256 $hashZip -UrlSonda $urlSonda"
    if ($DllVivoEsperado) { $argsRemotos += " -DllVivoEsperado $DllVivoEsperado" }
    if ($AplicarSql) { $argsRemotos += ' -AplicarSql' }
    Write-Host "Paquete $nombreZip (SHA256 $hashZip)"
}

Write-Host '2/3 Subiendo archivos. Va a pedir la clave otra vez.' -ForegroundColor Cyan
& scp -P $conexion['SSH_PORT'] @archivos "${destinoSsh}:$remotoScp/"
if ($LASTEXITCODE -ne 0) { throw "scp fallo (codigo $LASTEXITCODE): no se publico nada" }

Write-Host "3/3 Corriendo en el servidor ($Modo). Va a pedir la clave otra vez." -ForegroundColor Cyan
& ssh -p $conexion['SSH_PORT'] $destinoSsh "powershell -NoProfile -ExecutionPolicy Bypass -File $CarpetaRemota\publicar-webcore-sl.ps1 $argsRemotos"
$resultado = $LASTEXITCODE
if ($resultado -eq 0) { Write-Host "Listo ($Modo)." -ForegroundColor Green }
else { Write-Host "No termino bien (codigo $resultado): leer los mensajes de arriba." -ForegroundColor Red }
exit $resultado
