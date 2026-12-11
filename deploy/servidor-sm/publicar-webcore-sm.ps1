# Publica en Servidor SM un paquete WebCore (win-x64 self-contained) ya armado. Se corre EN EL SERVIDOR, en PowerShell
# como administrador. Pasos: verifica el zip -> respalda C:\WebCore -> detiene watchdog y app -> copia espejada
# (sin tocar config, AFIP ni watchdog) -> arranca -> sonda /Login. Si algo falla despues de detener la app, vuelve sola
# al respaldo. NO toca la base: los scripts SQL van antes (ver docs/07-operacion-y-soporte/despliegue-y-publicacion.md).
#
#   powershell -NoProfile -ExecutionPolicy Bypass -File publicar-webcore-sm.ps1 -Zip C:\WebCore_upload\x.zip -Sha256 ABC...
#
# Si en el destino hay archivos que el paquete no trae (y no estan protegidos), los lista y NO toca nada: revisar la
# lista y repetir con -BorrarSobrantes.
# -SinTareas: solo para ensayar el copiado en una carpeta de prueba (no toca tareas programadas, procesos ni sonda).
param(
    [Parameter(Mandatory = $true)][string]$Zip,
    [Parameter(Mandatory = $true)][string]$Sha256,
    [string]$Destino = 'C:\WebCore',
    [string]$Respaldos = 'C:\',
    [string]$UrlSonda = 'http://127.0.0.1:5250/Login',
    [string]$TareaApp = 'WebCoreApp',
    [string]$TareaWatchdog = 'WebCoreAppWatchdog',
    [switch]$BorrarSobrantes,
    [switch]$SinTareas
)

$ErrorActionPreference = 'Stop'
# En Windows PowerShell 5.1 la barra de progreso hace lentisimo Expand-Archive y ensucia la salida por SSH.
$ProgressPreference = 'SilentlyContinue'

# Lo que vive solo en el servidor: la copia espejada no lo pisa ni lo borra.
$carpetasProtegidas = @('AFIP', '_installers')
$archivosProtegidos = @('WebCore.dll.config', 'App.config', 'App.config.sm.template', 'watchdog.ps1', 'watchdog.log',
    'register-webcore-tasks-sm.ps1', 'WebCore.dll.config.backup-preactividades')

# robocopy devuelve 0-7 cuando salio bien y 8 o mas cuando fallo.
function Invoke-Robocopy([string[]]$argumentos) {
    & robocopy.exe @argumentos /R:2 /W:5 /NFL /NDL /NJH /NP | Out-Host
    if ($LASTEXITCODE -ge 8) { throw "robocopy fallo (codigo $LASTEXITCODE)" }
}

function Stop-WebCore {
    if ($SinTareas) { return }
    Disable-ScheduledTask -TaskName $TareaWatchdog | Out-Null
    Stop-ScheduledTask -TaskName $TareaApp
    # La tarea no siempre mata el proceso: se cierra el WebCore.exe que corre desde la carpeta de destino. Se busca por
    # CIM (2026-12-11): el proceso corre como SYSTEM y Get-Process puede devolverle la ruta vacia; con eso no se cerraba
    # y la copia fallaba con WebCore.dll/WebCore.exe en uso (ver docs/07-operacion-y-soporte/incidencias-frecuentes.md).
    $prefijo = $Destino.TrimEnd('\') + '\'
    foreach ($intento in 1..15) {
        $vivos = @(Get-CimInstance Win32_Process -Filter "Name='WebCore.exe'" |
            Where-Object { $_.ExecutablePath -and $_.ExecutablePath.StartsWith($prefijo, [StringComparison]::OrdinalIgnoreCase) })
        if ($vivos.Count -eq 0) { break }
        $vivos | ForEach-Object { Stop-Process -Id $_.ProcessId -Force -ErrorAction SilentlyContinue }
        Start-Sleep -Seconds 2
    }
    if ($vivos.Count -gt 0) { throw "WebCore.exe sigue corriendo (Id $($vivos.ProcessId -join ', ')): no se pudo detener" }
    # Margen para que Windows suelte los archivos del proceso cerrado.
    Start-Sleep -Seconds 2
}

function Start-WebCore {
    if ($SinTareas) { return }
    Start-ScheduledTask -TaskName $TareaApp
}

function Test-WebCore {
    if ($SinTareas) { return $true }
    # Hasta 60 s para que arranque.
    foreach ($intento in 1..20) {
        Start-Sleep -Seconds 3
        try {
            if ((Invoke-WebRequest -Uri $UrlSonda -UseBasicParsing -TimeoutSec 10).StatusCode -eq 200) { return $true }
        }
        catch { Write-Host "  sonda $intento : $($_.Exception.Message)" }
    }
    return $false
}

# 1. Comprobaciones previas (si algo falla, no se toco nada).
if (-not (Test-Path -LiteralPath (Join-Path $Destino 'WebCore.dll'))) { throw "No hay WebCore en $Destino" }
if (-not (Test-Path -LiteralPath (Join-Path $Destino 'WebCore.dll.config'))) { throw "Falta $Destino\WebCore.dll.config" }
$hashZip = (Get-FileHash -LiteralPath $Zip -Algorithm SHA256).Hash
if ($hashZip -ne $Sha256.Trim()) { throw "El zip no es el esperado (SHA256 $hashZip)" }
if (-not $SinTareas) {
    Get-ScheduledTask -TaskName $TareaApp | Out-Null
    Get-ScheduledTask -TaskName $TareaWatchdog | Out-Null
}

$marca = Get-Date -Format 'yyyyMMdd-HHmm'
$respaldo = Join-Path $Respaldos "WebCore_backup_$marca"
$staging = Join-Path ([IO.Path]::GetTempPath()) "webcore-staging-$marca"
if (Test-Path -LiteralPath $respaldo) { throw "Ya existe $respaldo : esperar un minuto y repetir" }

Write-Host "Descomprimiendo en $staging"
Expand-Archive -LiteralPath $Zip -DestinationPath $staging
if (-not (Test-Path -LiteralPath (Join-Path $staging 'WebCore.dll'))) { throw 'El zip no trae WebCore.dll en la raiz' }
foreach ($config in @('WebCore.dll.config', 'App.config')) {
    if (Test-Path -LiteralPath (Join-Path $staging $config)) { throw "El zip trae $config : no es un paquete valido" }
}

# La copia espejada borra lo que el paquete no trae: antes se muestra que seria y se pide confirmarlo.
$raizStaging = (Get-Item -LiteralPath $staging).FullName.TrimEnd('\')
$raizDestino = (Get-Item -LiteralPath $Destino).FullName.TrimEnd('\')
$sobrantes = @(Get-ChildItem -LiteralPath $raizDestino -Recurse -File -Force | Where-Object {
        $relativa = $_.FullName.Substring($raizDestino.Length + 1)
        $carpetas = @($relativa.Split('\') | Select-Object -SkipLast 1)
        -not (Test-Path -LiteralPath (Join-Path $raizStaging $relativa)) -and
        ($archivosProtegidos -notcontains $_.Name) -and
        -not ($carpetas | Where-Object { $carpetasProtegidas -contains $_ })
    } | ForEach-Object { $_.FullName })
if ($sobrantes.Count -gt 0) {
    Write-Host "Archivos del servidor que el paquete no trae ($($sobrantes.Count)):"
    $sobrantes | ForEach-Object { Write-Host "  $_" }
    if (-not $BorrarSobrantes) {
        Remove-Item -LiteralPath $staging -Recurse -Force
        Write-Host 'No se toco nada. Si se pueden borrar, repetir con -BorrarSobrantes.' -ForegroundColor Yellow
        exit 2
    }
}

$hashConfig = (Get-FileHash -LiteralPath (Join-Path $Destino 'WebCore.dll.config') -Algorithm SHA256).Hash

# 2. Respaldo completo (con config y AFIP).
Write-Host "Respaldo en $respaldo"
Invoke-Robocopy @($Destino, $respaldo, '/E')

# 3. Publicar. Desde aca, cualquier error vuelve al respaldo.
try {
    Stop-WebCore
    Write-Host "Copiando la version nueva"
    Invoke-Robocopy (@($staging, $Destino, '/MIR', '/XD') + $carpetasProtegidas + @('/XF') + $archivosProtegidos)
    if ((Get-FileHash -LiteralPath (Join-Path $Destino 'WebCore.dll.config') -Algorithm SHA256).Hash -ne $hashConfig) {
        throw 'Cambio WebCore.dll.config'
    }
    Start-WebCore
    if (-not (Test-WebCore)) { throw 'La aplicacion no responde despues de publicar' }
}
catch {
    Write-Host "FALLO: $($_.Exception.Message). Volviendo a $respaldo" -ForegroundColor Red
    # Aunque no se pueda detener, se sigue: la vuelta atras tiene que terminar y dejar el watchdog encendido.
    try { Stop-WebCore } catch { Write-Host "  $($_.Exception.Message)" -ForegroundColor Red }
    Invoke-Robocopy @($respaldo, $Destino, '/MIR', '/XD', 'AFIP')
    Start-WebCore
    $volvio = Test-WebCore
    if (-not $SinTareas) { Enable-ScheduledTask -TaskName $TareaWatchdog | Out-Null }
    Write-Host "Version anterior restaurada. Responde: $volvio" -ForegroundColor Yellow
    exit 1
}

if (-not $SinTareas) { Enable-ScheduledTask -TaskName $TareaWatchdog | Out-Null }
Remove-Item -LiteralPath $staging -Recurse -Force
Write-Host "Publicado OK. Respaldo para volver atras: $respaldo" -ForegroundColor Green
exit 0
