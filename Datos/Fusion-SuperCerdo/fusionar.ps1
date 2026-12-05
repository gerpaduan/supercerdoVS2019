# Fusion SuperCerdo SM + SL en el SQL Server local.
# Arma la base -Dst como copia de la base de San Martin (-SmDb) y le carga San Lorenzo (-SlDb) con las reglas de
# 01-reglas.sql / 02-fusion.sql; despues corre 03-verificar.sql (el juez). Las bases de origen no se modifican.
# Uso y reglas: docs/07-operacion-y-soporte/despliegue-y-publicacion.md "Unificar SuperCerdo SM + SL" y
# docs/DECISIONS.md "Unificacion SuperCerdo SM + SL" (2026-10-27).
param(
    [Parameter(Mandatory)] [string] $SmDb,          # base de San Martin ya restaurada (ej. SuperCerdo_SM_20261026)
    [Parameter(Mandatory)] [string] $SlDb,          # base de San Lorenzo ya restaurada (ej. SuperCerdo_SL_20261026)
    [Parameter(Mandatory)] [string] $Dst,           # base a crear (se reemplaza si existe)
    [string] $MapDb = 'SuperCerdo_old_20260917',    # fusion del 17/9: de ahi salen las decisiones de _MergeMapPersonas/_MergeMapCorte
    [ValidateSet('corregido', 'replica')] [string] $Modo = 'corregido',
    [string] $Instancia = '.\SQLEXPRESS',
    [string] $LogDir = (Join-Path $PSScriptRoot 'logs'),
    # Planilla de candidatos-personas.ps1 con la columna DECISION completa: reemplaza a la union automatica de personas.
    [string] $DecisionesPersonas,
    [switch] $SinVerificar
)
$ErrorActionPreference = 'Stop'
New-Item -ItemType Directory -Force $LogDir | Out-Null
$stamp = Get-Date -Format 'yyyyMMdd-HHmmss'
$log = Join-Path $LogDir "fusion-$Dst-$stamp.log"

# Ejecuta un .sql o una consulta con sqlcmd (autenticacion de Windows contra la instancia local) y corta si falla.
function Invoke-Sql([string] $Archivo, [string] $Consulta, [string] $Base = 'master') {
    $vars = @('-v', "DST=$Dst", "SM=$SmDb", "SL=$SlDb", "MAPDB=$MapDb", "MODO=$Modo")
    # -m 1: oculta los avisos informativos (ej. "Null value is eliminated by an aggregate")
    $sqlArgs = @('-S', $Instancia, '-E', '-C', '-b', '-m', '1', '-l', '30', '-t', '0', '-d', $Base, '-W', '-s', '|') + $vars
    if ($Archivo) { $sqlArgs += @('-i', (Join-Path $PSScriptRoot $Archivo)) } else { $sqlArgs += @('-Q', $Consulta) }
    $salida = & sqlcmd @sqlArgs 2>&1
    $salida | Tee-Object -FilePath $log -Append | Out-Host
    if ($LASTEXITCODE -ne 0) { throw "sqlcmd fallo ($LASTEXITCODE) en $(if ($Archivo) { $Archivo } else { 'consulta' }). Ver $log" }
}

# Guardas: no pisar nunca un origen ni la fusion vieja.
if ($Dst -in @($SmDb, $SlDb, $MapDb)) { throw "-Dst no puede ser una base de origen" }

# Lista de IDs de una consulta (una columna) contra la instancia local.
function Get-Ids([string] $Consulta) {
    $salida = & sqlcmd -S $Instancia -E -C -b -h -1 -W -Q "SET NOCOUNT ON; $Consulta"
    if ($LASTEXITCODE -ne 0) { throw "sqlcmd fallo leyendo IDs: $salida" }
    return @($salida | Where-Object { $_ -match '^\d+$' } | ForEach-Object { [int]$_ })
}

# Planilla de personas: se valida completa ANTES de tocar ninguna base. Valores de DECISION:
#   OK     = acepta idSM_sugerido (si no hay sugerida, la persona entra nueva)
#   NUEVA  = la persona de SL entra como persona nueva
#   numero = idPersona de SM con la que se une
$decisiones = @()
if ($DecisionesPersonas) {
    if ($Modo -ne 'corregido') { throw "-DecisionesPersonas solo vale en modo corregido (replica reproduce el 17/9)" }
    if (-not (Test-Path $DecisionesPersonas)) { throw "No existe la planilla $DecisionesPersonas" }
    # Excel en espanol guarda con ";"; si alguien la guardo con "," tambien se acepta
    $encabezado = Get-Content $DecisionesPersonas -TotalCount 1
    $sep = if ($encabezado -match ';') { ';' } else { ',' }
    $filas = @(Import-Csv $DecisionesPersonas -Delimiter $sep)
    foreach ($col in 'idSL', 'DECISION', 'idSM_sugerido') {
        if (-not ($filas[0].PSObject.Properties.Name -contains $col)) { throw "La planilla no tiene la columna $col" }
    }
    $idsSL = Get-Ids "SELECT idPersona FROM [$SlDb].dbo.Personas"
    $idsSM = @{}; foreach ($i in (Get-Ids "SELECT idPersona FROM [$SmDb].dbo.Personas")) { $idsSM[$i] = $true }
    $problemas = New-Object System.Collections.Generic.List[string]
    $vistas = @{}
    foreach ($f in $filas) {
        $idTxt = ([string]$f.idSL).Trim()
        if ($idTxt -notmatch '^\d+$') { $problemas.Add("fila con idSL invalido: '$idTxt'"); continue }
        $id = [int]$idTxt
        if ($vistas.ContainsKey($id)) { $problemas.Add("idSL $id repetido"); continue }
        $vistas[$id] = $true
        $valor = ([string]$f.DECISION).Trim().ToUpperInvariant()
        $sug = ([string]$f.idSM_sugerido).Trim()
        $idSM = $null
        # (no usar switch: un "continue" adentro de un switch no salta a la siguiente fila del foreach)
        if ($valor -eq '') { $problemas.Add("idSL $id ($($f.nombreSL)): DECISION vacia"); continue }
        elseif ($valor -eq 'OK') { if ($sug -match '^\d+$') { $idSM = [int]$sug } }
        elseif ($valor -eq 'NUEVA') { }
        elseif ($valor -match '^\d+$') { $idSM = [int]$valor }
        else { $problemas.Add("idSL $id ($($f.nombreSL)): DECISION '$valor' no es OK, NUEVA ni un id de SM"); continue }
        if ($null -ne $idSM -and -not $idsSM.ContainsKey($idSM)) { $problemas.Add("idSL $id ($($f.nombreSL)): el id de SM $idSM no existe en $SmDb") }
        $decisiones += [pscustomobject]@{ idSL = $id; idSM = $idSM; valor = $valor }
    }
    foreach ($i in $idsSL) { if (-not $vistas.ContainsKey($i)) { $problemas.Add("idSL $i esta en $SlDb y no en la planilla") } }
    foreach ($i in $vistas.Keys) { if ($i -notin $idsSL) { $problemas.Add("idSL $i esta en la planilla y no en $SlDb") } }
    if ($problemas.Count -gt 0) {
        $problemas | Select-Object -First 40 | ForEach-Object { Write-Host "  - $_" -ForegroundColor Yellow }
        throw "La planilla tiene $($problemas.Count) problema(s); no se toco ninguna base."
    }
    $unidas = @($decisiones | Where-Object { $null -ne $_.idSM }).Count
    Write-Host "Planilla OK: $($decisiones.Count) personas de SL, $unidas se unen con SM y $($decisiones.Count - $unidas) entran nuevas." -ForegroundColor Green
}

# Memoria: con poca RAM libre SQL Server Express ya dejo bases en RECOVERY_PENDING (error 701).
$libreMb = [int]((Get-CimInstance Win32_OperatingSystem).FreePhysicalMemory / 1024)
if ($libreMb -lt 700) { Write-Warning "Solo $libreMb MB de RAM libre: cerrar programas antes de seguir puede evitar el error 701 de SQL Server." }

Write-Host "== 1/4 copia de $SmDb como $Dst" -ForegroundColor Cyan
$dataDir = (& sqlcmd -S $Instancia -E -C -h -1 -W -Q "SET NOCOUNT ON; SELECT CAST(SERVERPROPERTY('InstanceDefaultDataPath') AS nvarchar(400))").Trim()
$bak = Join-Path $dataDir "fusion_$SmDb.bak"
Invoke-Sql -Consulta "BACKUP DATABASE [$SmDb] TO DISK = N'$bak' WITH COPY_ONLY, INIT, FORMAT"
$archivos = & sqlcmd -S $Instancia -E -C -h -1 -W -s '|' -Q "SET NOCOUNT ON; RESTORE FILELISTONLY FROM DISK = N'$bak'"
$moves = ($archivos | Where-Object { $_ -match '\|' } | ForEach-Object {
    $p = $_ -split '\|'; $ext = if ($p[2] -eq 'L') { '_log.ldf' } else { '.mdf' }
    # archivos con fecha y hora: nunca chocan con los de otra base (ej. una renombrada que conserva SuperCerdo.mdf)
    "MOVE N'$($p[0])' TO N'$(Join-Path $dataDir "${Dst}_$stamp$ext")'" }) -join ', '
Invoke-Sql -Consulta ("IF DB_ID(N'$Dst') IS NOT NULL BEGIN ALTER DATABASE [$Dst] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [$Dst]; END; " +
    "RESTORE DATABASE [$Dst] FROM DISK = N'$bak' WITH $moves; ALTER DATABASE [$Dst] SET RECOVERY SIMPLE; ALTER DATABASE [$Dst] SET AUTO_CLOSE OFF;")
Remove-Item $bak -Force

Write-Host "== 2/4 reglas (modo $Modo)" -ForegroundColor Cyan
Invoke-Sql -Archivo '01-reglas.sql'
if ($decisiones.Count -gt 0) {
    # la planilla ya se valido arriba: solo enteros y textos fijos, sin datos del usuario en el SQL
    $valores = @($decisiones | ForEach-Object { "($($_.idSL), $(if ($null -eq $_.idSM) { 'NULL' } else { $_.idSM }), N'$($_.valor)')" })
    for ($i = 0; $i -lt $valores.Count; $i += 500) {
        $lote = $valores[$i..([Math]::Min($i + 499, $valores.Count - 1))] -join ', '
        Invoke-Sql -Base $Dst -Consulta "SET NOCOUNT ON; INSERT INTO fusion.DecisionPersona (idSL, idSM, valorPlanilla) VALUES $lote"
    }
    Invoke-Sql -Base $Dst -Consulta "SET NOCOUNT ON; INSERT INTO fusion.Log (paso, filas, detalle) SELECT 'planilla personas', COUNT(*), N'$((Split-Path $DecisionesPersonas -Leaf).Replace("'", "''"))' FROM fusion.DecisionPersona"
}
Write-Host "== 3/4 fusion" -ForegroundColor Cyan
Invoke-Sql -Archivo '02-fusion.sql'
Invoke-Sql -Base $Dst -Consulta "SET NOCOUNT ON; SELECT paso, tabla, filas, LEFT(detalle, 300) detalle FROM fusion.Log ORDER BY id"

if (-not $SinVerificar) {
    Write-Host "== 4/4 verificacion" -ForegroundColor Cyan
    Invoke-Sql -Archivo '03-verificar.sql' -Base $Dst
}
Write-Host "Listo. Log: $log" -ForegroundColor Green
