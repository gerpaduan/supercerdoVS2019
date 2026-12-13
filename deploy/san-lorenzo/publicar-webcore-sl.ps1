# Publica en San Lorenzo (SL) un paquete WebCore (win-x64 self-contained) ya armado. Se corre EN EL SERVIDOR (PowerShell
# como administrador, via SSH). Copia el esquema de deploy/servidor-sm/publicar-webcore-sm.ps1 pero para IIS + ASP.NET
# Core Module: el sitio vive en C:\inetpub\wwwroot\web\CarniSysWeb y se frena/arranca el pool CarniSysWebCore.
#
# Dos modos (ver docs/07-operacion-y-soporte/despliegue-y-publicacion.md, seccion "Tercer destino: San Lorenzo"):
#   Chequeo  : SOLO LECTURA. Identidad del servidor (hash del dll, config, AFIP, disco, pools) y chequeo de la base con
#              deploy/servidor-sm/chequeo-base-sm.sql. No toca nada.
#   Publicar : verifica el zip -> (opcional) backup de la base + scripts SQL -> backup del sitio -> frena el pool ->
#              copia (robocopy /E, nunca borra) sin tocar config ni AFIP -> arranca -> sonda. Si algo falla despues de
#              frenar el pool, vuelve sola al backup.
#
#   powershell -NoProfile -ExecutionPolicy Bypass -File publicar-webcore-sl.ps1 -Modo Chequeo -Carpeta C:\WebCore_upload
#   powershell -NoProfile -ExecutionPolicy Bypass -File publicar-webcore-sl.ps1 -Modo Publicar -Carpeta ... -Zip x.zip -Sha256 ABC... -UrlSonda https://IP/CarniSysWeb/Login/Index -AplicarSql
param(
    [Parameter(Mandatory = $true)][ValidateSet('Chequeo', 'Publicar')][string]$Modo,
    [Parameter(Mandatory = $true)][string]$Carpeta,
    [string]$Zip,
    [string]$Sha256,
    [string]$UrlSonda,
    [string]$DllVivoEsperado,
    [string]$Sitio = 'C:\inetpub\wwwroot\web\CarniSysWeb',
    [string]$Respaldos = 'C:\inetpub\wwwroot\web',
    [string]$Pool = 'CarniSysWebCore',
    [string]$InstanciaSql = '.\sqlexpress',
    [string]$BaseSql = 'SuperCerdo',
    [string]$CarpetaBackupSql = 'C:\Program Files (x86)\Microsoft SQL Server\MSSQL10.SQLEXPRESS\MSSQL\Backup',
    [switch]$AplicarSql
)

$ErrorActionPreference = 'Stop'
# En Windows PowerShell 5.1 la barra de progreso hace lentisimo Expand-Archive y ensucia la salida por SSH.
$ProgressPreference = 'SilentlyContinue'

# Lo que vive solo en el servidor: la copia no lo pisa.
$carpetasProtegidas = @('AFIP')
$archivosProtegidos = @('WebCore.dll.config', 'App.config')

# Los scripts SQL de SQL Server que el codigo nuevo necesita (aditivos e idempotentes), en este orden.
$scriptsSql = @('20261126-Create_PosClaveUnica_Alter_agregarVenta.sql', '20261127-Create_FormatosCodigoBarras_SuperCerdo.sql', '20261208-Create_EgresosCaja_Atencion.sql', '20261209-Alter_LineaVenta_LineaExpendio_add_TaraKg.sql', '20261210-Alter_CortePor_add_TaraKg.sql', '20261210b-Alter_AuditoriaEliminaciones_add_Venta.sql', '20261212-Create_AuditoriaAutorizacionesRegistro.sql')
# Tablas que estos scripts crean: son las unicas "FALTA" aceptables en el chequeo previo.
$faltasAceptadas = @('PosClaveUnica', 'FormatosCodigoBarras')

# robocopy devuelve 0-7 cuando salio bien y 8 o mas cuando fallo.
function Invoke-Robocopy([string[]]$argumentos) {
    & robocopy.exe @argumentos /R:2 /W:5 /NFL /NDL /NJH /NP | Out-Host
    if ($LASTEXITCODE -ge 8) { throw "robocopy fallo (codigo $LASTEXITCODE)" }
}

function Get-Hash12([string]$ruta) {
    if (-not (Test-Path -LiteralPath $ruta -PathType Leaf)) { return '(no existe)' }
    return (Get-FileHash -LiteralPath $ruta -Algorithm SHA256).Hash.Substring(0, 12)
}

# sqlcmd con la cuenta de Windows de la sesion SSH (en SQL Server 2008 el grupo Administradores es sysadmin).
function Invoke-SqlcmdExe([string[]]$argumentos) {
    $salida = & sqlcmd.exe -S $InstanciaSql -E -b -W @argumentos 2>&1
    if ($LASTEXITCODE -ne 0) { throw "sqlcmd fallo (codigo $LASTEXITCODE): $($salida -join ' | ')" }
    return $salida
}

# Corre el chequeo de solo lectura y devuelve las lineas "seccion|estado|detalle" (sin la 2da grilla).
function Get-ChequeoBase {
    $archivo = Join-Path $Carpeta 'chequeo-base-sm.sql'
    if (-not (Test-Path -LiteralPath $archivo)) { throw "Falta $archivo" }
    $salida = Invoke-SqlcmdExe @('-d', $BaseSql, '-s', '|', '-i', $archivo)
    return @($salida | Where-Object { $_ -match '^[^|]+\|(INFO|OK|FALTA|APLICAR|REVISAR|AVISO)\|' })
}

function Write-Identidad {
    Write-Host "== Identidad de SL =="
    Write-Host "Equipo: $env:COMPUTERNAME | usuario: $(whoami)"
    Write-Host "Sitio: $Sitio | WebCore.dll: $(Get-Hash12 (Join-Path $Sitio 'WebCore.dll')) | WebCore.dll.config: $(Get-Hash12 (Join-Path $Sitio 'WebCore.dll.config')) | web.config: $(Get-Hash12 (Join-Path $Sitio 'web.config'))"
    Write-Host "Archivos del sitio: $((Get-ChildItem -LiteralPath $Sitio -Recurse -File -Force | Measure-Object).Count) | AFIP: $((Get-ChildItem -LiteralPath (Join-Path $Sitio 'AFIP') -Recurse -File -Force -ErrorAction SilentlyContinue | Measure-Object).Count) archivos"
    $disco = Get-PSDrive -Name ($Sitio.Substring(0, 1))
    Write-Host ("Disco {0}: libres {1:N1} GB" -f $disco.Name, ($disco.Free / 1GB))
    Import-Module WebAdministration
    foreach ($nombre in @($Pool, 'web', 'SuperCerdo')) {
        $estado = if (Test-Path "IIS:\AppPools\$nombre") { (Get-WebAppPoolState -Name $nombre).Value } else { '(no existe)' }
        Write-Host "Pool ${nombre}: $estado"
    }
    $sqlcmd = Get-Command sqlcmd.exe -ErrorAction SilentlyContinue
    Write-Host "sqlcmd: $(if ($sqlcmd) { $sqlcmd.Source } else { 'NO ENCONTRADO' })"
}

function Wait-Pool([string]$estadoBuscado) {
    foreach ($intento in 1..20) {
        if ((Get-WebAppPoolState -Name $Pool).Value -eq $estadoBuscado) { return }
        Start-Sleep -Seconds 2
    }
    throw "El pool $Pool no llego a $estadoBuscado"
}

function Stop-Sitio {
    if ((Get-WebAppPoolState -Name $Pool).Value -ne 'Stopped') { Stop-WebAppPool -Name $Pool }
    Wait-Pool 'Stopped'
    Start-Sleep -Seconds 3
}

function Start-Sitio {
    # Gotcha conocido (incidencias-frecuentes): el Start justo despues del Stop puede fallar con 0x80070425; se reintenta.
    foreach ($intento in 1..5) {
        try { Start-WebAppPool -Name $Pool; Wait-Pool 'Started'; return }
        catch { Write-Host "  arranque $intento : $($_.Exception.Message)"; Start-Sleep -Seconds 3 }
    }
    throw "No arranco el pool $Pool"
}

# Sonda con curl.exe (Invoke-WebRequest de PowerShell 5.1 falla contra el certificado autofirmado de SL).
function Test-Sitio {
    foreach ($intento in 1..15) {
        Start-Sleep -Seconds 3
        $cuerpo = (& curl.exe -sk --max-time 15 -w '|%{http_code}' $UrlSonda) -join ' '
        # El titulo de la pagina cambio entre versiones ("Ingresar a CARNISYS" -> "Ingresar"): se busca el formulario de login.
        if ($cuerpo -match '\|200$' -and $cuerpo -match 'carnisys-login-form|Ingresar a CARNISYS') { return $true }
        Write-Host "  sonda $intento : HTTP $([regex]::Match($cuerpo, '\|(\d+)$').Groups[1].Value)"
    }
    return $false
}

Import-Module WebAdministration
Write-Identidad

# ---------------------------------------------------------------- Modo Chequeo (solo lectura)
if ($Modo -eq 'Chequeo') {
    Write-Host "`n== Chequeo de la base $BaseSql en $InstanciaSql (solo lectura) =="
    $lineas = Get-ChequeoBase
    $lineas | Where-Object { $_ -notmatch '\|OK\|' } | ForEach-Object { Write-Host $_ }
    Write-Host "(lineas OK omitidas: $(@($lineas | Where-Object { $_ -match '\|OK\|' }).Count))"
    Write-Host "`nChequeo terminado: no se toco nada." -ForegroundColor Green
    exit 0
}

# ---------------------------------------------------------------- Modo Publicar
foreach ($parametro in @('Zip', 'Sha256', 'UrlSonda')) { if (-not (Get-Variable $parametro -ValueOnly)) { throw "Falta -$parametro" } }
if (-not (Test-Path -LiteralPath (Join-Path $Sitio 'WebCore.dll'))) { throw "No hay WebCore en $Sitio" }
$configVivo = Join-Path $Sitio 'WebCore.dll.config'
if (-not (Test-Path -LiteralPath $configVivo)) { throw "Falta $configVivo" }
$zipRuta = Join-Path $Carpeta $Zip
$hashZip = (Get-FileHash -LiteralPath $zipRuta -Algorithm SHA256).Hash
if ($hashZip -ne $Sha256.Trim()) { throw "El zip no es el esperado (SHA256 $hashZip)" }
if ($DllVivoEsperado -and (Get-Hash12 (Join-Path $Sitio 'WebCore.dll')) -ne $DllVivoEsperado) {
    throw "El WebCore.dll vivo no es el esperado ($DllVivoEsperado): SL no esta en la version que se penso. No se toco nada."
}

$marca = Get-Date -Format 'yyyyMMdd-HHmm'
$respaldo = Join-Path $Respaldos "CarniSysWeb-backup-$marca"
$staging = Join-Path $Carpeta "stage_$marca"
if (Test-Path -LiteralPath $respaldo) { throw "Ya existe $respaldo : esperar un minuto y repetir" }

# Restos de corridas anteriores que fallaron (cada uno pesa unos 230 MB y el disco de SL tiene poco margen).
Get-ChildItem -LiteralPath $Carpeta -Directory -Filter 'stage_*' -ErrorAction SilentlyContinue | Remove-Item -Recurse -Force
Write-Host "`nDescomprimiendo en $staging"
Expand-Archive -LiteralPath $zipRuta -DestinationPath $staging
if (-not (Test-Path -LiteralPath (Join-Path $staging 'WebCore.dll'))) { throw 'El zip no trae WebCore.dll en la raiz' }
foreach ($config in $archivosProtegidos) {
    if (Test-Path -LiteralPath (Join-Path $staging $config)) { throw "El zip trae $config : no es un paquete valido" }
}
# web.config: el del paquete pisa al vivo (robocopy). Si difiere hay que mirarlo antes (en SL lleva la config del ANCM).
$webConfigIgual = (Get-Hash12 (Join-Path $staging 'web.config')) -eq (Get-Hash12 (Join-Path $Sitio 'web.config'))
Write-Host "web.config del paquete identico al vivo: $webConfigIgual"
if (-not $webConfigIgual) { throw 'web.config del paquete distinto al vivo: revisar a mano antes de publicar. No se toco nada.' }

# --- Base de datos (solo con -AplicarSql): chequeo -> backup verificado -> scripts
if ($AplicarSql) {
    Write-Host "`n== Base: chequeo previo =="
    $lineas = Get-ChequeoBase
    $lineas | Where-Object { $_ -notmatch '\|OK\|' -and $_ -notmatch '\|INFO\|' } | ForEach-Object { Write-Host $_ }
    $faltas = @($lineas | Where-Object { $_ -match '\|FALTA\|' })
    # SL tiene diferencias de esquema de antes (columnas idEmpresa, tablas de WhatsApp, 6 parametros de SP: chequeo del
    # 2026-12-04, ver el doc de despliegue) que el codigo de este deploy no usa y que no se tocan aca. Lo que si frena:
    # que falte un procedimiento o una version de SP (secciones 5 y 7), que el codigo nuevo si necesita.
    $faltasCriticas = @($faltas | Where-Object { $_ -match '^(5 Procedimientos|7 Version de SP)\|' })
    if ($faltasCriticas.Count -gt 0) { throw "Faltan procedimientos o versiones de SP: $($faltasCriticas -join ' || '). No se toco nada." }
    $faltasPropias = @($faltas | Where-Object { $linea = $_; $faltasAceptadas | Where-Object { $linea -match [regex]::Escape($_) } })
    Write-Host "FALTA que estos scripts resuelven: $($faltasPropias.Count) | FALTA de antes que no se tocan: $($faltas.Count - $faltasPropias.Count)"
    $estadoSp = @($lineas | Where-Object { $_ -match 'agregarVenta (es el esperado|ya devuelve SCOPE_IDENTITY)' })
    if ($estadoSp.Count -eq 0) { throw 'agregarVenta de SL no es el esperado (o no existe): NO correr 20261126. No se toco nada.' }
    $spYaAplicado = $estadoSp[0] -match 'ya devuelve SCOPE_IDENTITY'

    # El chequeo general no conoce las tablas de egresos (2026-12-08): se miran aparte para no saltear su script.
    $sqlEgresos = "SET NOCOUNT ON; SELECT CASE WHEN OBJECT_ID('dbo.EgresosCajaHistorial','U') IS NULL THEN 'FALTA' ELSE 'OK' END"
    $egresosAplicado = @(Invoke-SqlcmdExe @('-d', $BaseSql, '-h', '-1', '-Q', $sqlEgresos)) -contains 'OK'

    # Tampoco conoce la columna de tara por linea (2026-12-09): sin ella el codigo nuevo no puede guardar ventas pesadas.
    $sqlTara = "SET NOCOUNT ON; SELECT CASE WHEN COL_LENGTH('dbo.LineaVenta','taraKg') IS NULL OR COL_LENGTH('dbo.LineaExpendio','taraKg') IS NULL THEN 'FALTA' ELSE 'OK' END"
    $taraAplicada = @(Invoke-SqlcmdExe @('-d', $BaseSql, '-h', '-1', '-Q', $sqlTara)) -contains 'OK'

    # Ni la tara de las pantallas de carga ni el modulo VENTA de "Registros eliminados" (2026-12-10).
    $sqlTaraCarga = "SET NOCOUNT ON; SELECT CASE WHEN COL_LENGTH('dbo.CortePorMovimiento','taraKg') IS NULL OR COL_LENGTH('dbo.CortePorCompra','taraKg') IS NULL OR COL_LENGTH('dbo.CortePorEmbutido','taraKg') IS NULL THEN 'FALTA' ELSE 'OK' END"
    $taraCargaAplicada = @(Invoke-SqlcmdExe @('-d', $BaseSql, '-h', '-1', '-Q', $sqlTaraCarga)) -contains 'OK'
    $sqlVentas = "SET NOCOUNT ON; SELECT CASE WHEN EXISTS (SELECT 1 FROM sys.check_constraints WHERE name = 'CK_AuditoriaEliminaciones_modulo' AND definition LIKE '%VENTA%') THEN 'OK' ELSE 'FALTA' END"
    $ventasAplicado = @(Invoke-SqlcmdExe @('-d', $BaseSql, '-h', '-1', '-Q', $sqlVentas)) -contains 'OK'

    # Ni la tabla de autorizaciones al guardar sin permiso (2026-12-12): sin ella no se puede autorizar con otro usuario.
    $sqlAutorizaciones = "SET NOCOUNT ON; SELECT CASE WHEN OBJECT_ID('dbo.AuditoriaAutorizacionesRegistro','U') IS NULL THEN 'FALTA' ELSE 'OK' END"
    $autorizacionesAplicada = @(Invoke-SqlcmdExe @('-d', $BaseSql, '-h', '-1', '-Q', $sqlAutorizaciones)) -contains 'OK'

    if ($spYaAplicado -and $faltasPropias.Count -eq 0 -and $egresosAplicado -and $taraAplicada -and $taraCargaAplicada -and $ventasAplicado -and $autorizacionesAplicada) {
        # Por ejemplo, de una corrida anterior que aplico los scripts y despues volvio atras el codigo.
        Write-Host "`nLa base ya tiene los scripts aplicados: no se repite el backup ni los scripts."
    }
    else {
        $bak = Join-Path $CarpetaBackupSql "${BaseSql}_PRE_deploy_$marca.bak"
        Write-Host "`nBackup de la base en $bak"
        Invoke-SqlcmdExe @('-Q', "BACKUP DATABASE [$BaseSql] TO DISK = N'$bak' WITH COPY_ONLY, CHECKSUM, INIT") | Out-Host
        Invoke-SqlcmdExe @('-Q', "RESTORE VERIFYONLY FROM DISK = N'$bak' WITH CHECKSUM") | Out-Host

        foreach ($nombre in $scriptsSql) {
            Write-Host "Aplicando $nombre"
            Invoke-SqlcmdExe @('-d', $BaseSql, '-i', (Join-Path $Carpeta $nombre)) | Out-Host
        }
    }
    Write-Host 'Chequeo posterior:'
    $despues = Get-ChequeoBase
    $despues | Where-Object { $linea = $_; ($linea -match 'agregarVenta') -or ($linea -match '^2 Sin conexion\|') } | ForEach-Object { Write-Host $_ }
    $siguenFaltando = @($despues | Where-Object { $linea = $_; ($linea -match '\|FALTA\|') -and ($faltasAceptadas | Where-Object { $linea -match [regex]::Escape($_) }) })
    if (-not (@(Invoke-SqlcmdExe @('-d', $BaseSql, '-h', '-1', '-Q', $sqlEgresos)) -contains 'OK')) { throw 'No quedaron las tablas de egresos: no se publica el codigo.' }
    if (-not (@(Invoke-SqlcmdExe @('-d', $BaseSql, '-h', '-1', '-Q', $sqlTara)) -contains 'OK')) { throw 'No quedo la columna taraKg: no se publica el codigo.' }
    if (-not (@(Invoke-SqlcmdExe @('-d', $BaseSql, '-h', '-1', '-Q', $sqlTaraCarga)) -contains 'OK')) { throw 'No quedo la columna taraKg de las pantallas de carga: no se publica el codigo.' }
    if (-not (@(Invoke-SqlcmdExe @('-d', $BaseSql, '-h', '-1', '-Q', $sqlVentas)) -contains 'OK')) { throw 'No quedo el modulo VENTA en AuditoriaEliminaciones: no se publica el codigo.' }
    if (-not (@(Invoke-SqlcmdExe @('-d', $BaseSql, '-h', '-1', '-Q', $sqlAutorizaciones)) -contains 'OK')) { throw 'No quedo la tabla AuditoriaAutorizacionesRegistro: no se publica el codigo.' }
    if ($siguenFaltando.Count -gt 0) { throw "Despues de los scripts todavia falta: $($siguenFaltando -join ' || '). No se publica el codigo." }
    if (@($despues | Where-Object { $_ -match 'agregarVenta ya devuelve SCOPE_IDENTITY' }).Count -eq 0) { throw 'agregarVenta no quedo con SCOPE_IDENTITY: no se publica el codigo.' }
}

# --- Codigo
$hashConfig = Get-Hash12 $configVivo
$archivosAfip = (Get-ChildItem -LiteralPath (Join-Path $Sitio 'AFIP') -Recurse -File -Force -ErrorAction SilentlyContinue | Measure-Object).Count

Write-Host "`nBackup del sitio en $respaldo"
Invoke-Robocopy @($Sitio, $respaldo, '/E')

try {
    Stop-Sitio
    Write-Host 'Copiando la version nueva'
    Invoke-Robocopy (@($staging, $Sitio, '/E', '/XD') + $carpetasProtegidas + @('/XF') + $archivosProtegidos)
    if ((Get-Hash12 $configVivo) -ne $hashConfig) { throw 'Cambio WebCore.dll.config' }
    Start-Sitio
    if (-not (Test-Sitio)) { throw 'La aplicacion no responde despues de publicar' }
}
catch {
    Write-Host "FALLO: $($_.Exception.Message). Volviendo a $respaldo" -ForegroundColor Red
    Stop-Sitio
    Invoke-Robocopy @($respaldo, $Sitio, '/E', '/XD', 'AFIP')
    Start-Sitio
    Write-Host "Version anterior restaurada. Responde: $(Test-Sitio)" -ForegroundColor Yellow
    Remove-Item -LiteralPath $staging -Recurse -Force -ErrorAction SilentlyContinue
    exit 1
}

$afipDespues = (Get-ChildItem -LiteralPath (Join-Path $Sitio 'AFIP') -Recurse -File -Force -ErrorAction SilentlyContinue | Measure-Object).Count
Write-Host "WebCore.dll: $(Get-Hash12 (Join-Path $Sitio 'WebCore.dll')) | config: $(Get-Hash12 $configVivo) | AFIP antes/despues: $archivosAfip/$afipDespues"
foreach ($nombre in @($Pool, 'web', 'SuperCerdo')) {
    if (Test-Path "IIS:\AppPools\$nombre") { Write-Host "Pool ${nombre}: $((Get-WebAppPoolState -Name $nombre).Value)" }
}
Remove-Item -LiteralPath $staging -Recurse -Force
Write-Host "Publicado OK. Respaldo para volver atras: $respaldo" -ForegroundColor Green
exit 0
