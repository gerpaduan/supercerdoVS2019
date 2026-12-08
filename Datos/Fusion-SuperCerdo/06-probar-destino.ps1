# Prueba independiente de la fusion SuperCerdo: compara el destino (carnisys empresa 1 en Postgres, o la SuperCerdo
# de SQL Server) directo contra las bases de origen SM y SL, persona por persona. No usa las tablas fusion.* ni el
# mapa de la fusion: las uniones salen de la planilla del usuario. Solo lectura en las tres bases.
# Uso y alcance: docs/07-operacion-y-soporte/despliegue-y-publicacion.md "Unificar SuperCerdo SM + SL" (paso 5).
param(
    [Parameter(Mandatory)] [string] $SmDb,          # base de San Martin restaurada (ej. SuperCerdo_SM_20261205)
    [Parameter(Mandatory)] [string] $SlDb,          # base de San Lorenzo restaurada (ej. SuperCerdo_SL_20261205)
    [Parameter(Mandatory)] [string] $Planilla,      # la misma planilla que se paso a fusionar.ps1 -DecisionesPersonas
    [ValidateSet('carnisys', 'SuperCerdo')] [string] $Destino = 'carnisys',
    [string] $DstDb = 'SuperCerdo',                 # base de SQL Server cuando -Destino SuperCerdo
    [string] $Instancia = '.\SQLEXPRESS',
    [string] $PgDb = 'carnisys',
    [int] $IdEmpresa = 1,                           # empresa de carnisys donde se volco SuperCerdo
    [string] $HostsEnv = (Join-Path $HOME 'hosts\postgres-local.env'),   # accesos de Postgres (convencion ~/hosts)
    [string] $Psql = 'C:\Program Files\PostgreSQL\17\bin\psql.exe',
    # reporte con nombres de clientes: va fuera del repo
    [string] $Salida = "C:\backups\prueba-$($Destino.ToLower())-$(Get-Date -Format 'yyyyMMdd-HHmm').csv"
)
$ErrorActionPreference = 'Stop'
$Offset = 1000000           # mismo OFFSET que 02-fusion.sql: las personas de SL que entran nuevas llevan id + 1.000.000
$Tolerancia = 0.005         # importes y kilos: SQL Server suma en float y Postgres en numeric; difieren en decimales lejanos

foreach ($b in $SmDb, $SlDb, $DstDb) { if ($b -notmatch '^[A-Za-z0-9_]+$') { throw "Nombre de base invalido: $b" } }

# --- Planilla: idSL -> persona de SM (o NUEVA). Mismas reglas que fusionar.ps1 (OK / NUEVA / id de SM). ---
# Se replica la lectura en vez de compartirla: fusionar.ps1 es un script, no un modulo, y aca solo hace falta el mapa.
if (-not (Test-Path $Planilla)) { throw "No existe la planilla $Planilla" }
$sep = if ((Get-Content $Planilla -TotalCount 1) -match ';') { ';' } else { ',' }
$mapaSL = @{}       # idSL -> id esperado en el destino
foreach ($f in @(Import-Csv $Planilla -Delimiter $sep)) {
    $idSL = [int]([string]$f.idSL).Trim()
    $valor = ([string]$f.DECISION).Trim().ToUpperInvariant()
    $sug = ([string]$f.idSM_sugerido).Trim()
    if ($valor -eq 'OK') { $mapaSL[$idSL] = if ($sug -match '^\d+$') { [int]$sug } else { $idSL + $Offset } }
    elseif ($valor -eq 'NUEVA') { $mapaSL[$idSL] = $idSL + $Offset }
    elseif ($valor -match '^\d+$') { $mapaSL[$idSL] = [int]$valor }
    else { throw "Planilla: idSL $idSL con DECISION '$valor' (corregirla y validarla con fusionar.ps1)" }
}

# --- Lectura de SQL Server (autenticacion de Windows, como candidatos-personas.ps1) ---
function Read-SqlServer([string] $Base, [string] $Consulta) {
    $cn = New-Object System.Data.SqlClient.SqlConnection "Server=$Instancia;Database=$Base;Integrated Security=true;TrustServerCertificate=true"
    try {
        $da = New-Object System.Data.SqlClient.SqlDataAdapter $Consulta, $cn
        $da.SelectCommand.CommandTimeout = 600
        $dt = New-Object System.Data.DataTable
        [void]$da.Fill($dt)
        return , $dt
    } finally { $cn.Dispose() }
}

# --- Lectura de Postgres con el rol de la app y RLS de la empresa: se ve lo mismo que ve la aplicacion ---
$pgVars = @{}
if ($Destino -eq 'carnisys') {
    if (-not (Test-Path $HostsEnv)) { throw "No existe $HostsEnv (accesos de Postgres)" }
    foreach ($l in Get-Content $HostsEnv) { if ($l -match '^([A-Z_]+)=(.*)$') { $pgVars[$Matches[1]] = $Matches[2].Trim() } }
    foreach ($k in 'DB_APP_ROLE', 'DB_APP_PASSWORD') { if (-not $pgVars[$k]) { throw "$HostsEnv no tiene $k" } }
}
function Read-Postgres([string] $Consulta) {
    $env:PGPASSWORD = $pgVars['DB_APP_PASSWORD']     # nunca se imprime; se borra al terminar
    try {
        $pgHost = if ($pgVars['HOST']) { $pgVars['HOST'] } else { 'localhost' }
        $pgPort = if ($pgVars['PORT']) { $pgVars['PORT'] } else { '5432' }
        $salida = & $Psql -h $pgHost -p $pgPort -U $pgVars['DB_APP_ROLE'] -d $PgDb -q -At -F '|' -v ON_ERROR_STOP=1 `
            -c "SET app.id_empresa = '$IdEmpresa'" -c $Consulta 2>&1
        if ($LASTEXITCODE -ne 0) { throw "psql fallo: $salida" }
    } finally { Remove-Item Env:PGPASSWORD -ErrorAction SilentlyContinue }
    $dt = New-Object System.Data.DataTable
    foreach ($c in 'm', 'p', 's', 'v') { [void]$dt.Columns.Add($c) }
    # el 4to campo puede traer "|" (hay razones sociales como "La Oma | Antunez ..."): se corta en 4 como maximo
    foreach ($l in @($salida)) { $p = ([string]$l) -split '\|', 4; if ($p.Count -eq 4) { [void]$dt.Rows.Add($p[0], $p[1], $p[2], $p[3]) } }
    return , $dt
}

# --- Metricas: cada fila = (metrica, persona, sucursal, valor). La persona es la de la base que se lee. ---
# Ventas: cantidad, lineas, kilos e importe bruto (cantKg * precioKg) por persona y sucursal.
# Cuenta corriente: saldo = SUM(importe), la misma suma que muestra la app (CuentaCorrientePg.obtenerSaldoPersona).
# Pagos: cantidad e importe, separando los eliminados. Compras: cantidad por proveedor y sucursal.
$consultaSS = @'
SELECT m, p, s, v FROM (
  SELECT v.idPersona p, v.idSucursal s, CAST(COUNT(*) AS float) n, CAST(SUM(ISNULL(l.n, 0)) AS float) lineas,
         SUM(ISNULL(l.kg, 0)) kg, SUM(ISNULL(l.imp, 0)) imp
  FROM dbo.Ventas v
  LEFT JOIN (SELECT idVenta, COUNT(*) n, SUM(cantKg) kg, SUM(cantKg * precioKg) imp FROM dbo.LineaVenta GROUP BY idVenta) l ON l.idVenta = v.idVenta
  GROUP BY v.idPersona, v.idSucursal) x
CROSS APPLY (VALUES ('ventas.cantidad', n), ('ventas.lineas', lineas), ('ventas.kg', kg), ('ventas.importe', imp)) u(m, v)
UNION ALL
SELECT m, p, NULL, v FROM (
  SELECT idPersona p, CAST(COUNT(*) AS float) n, SUM(CAST(importe AS float)) saldo, CAST(SUM(CASE WHEN quitadoCtaCte = 1 THEN 1 ELSE 0 END) AS float) quitados
  FROM dbo.MovCtaCte GROUP BY idPersona) x
CROSS APPLY (VALUES ('ctacte.movimientos', n), ('ctacte.saldo', saldo), ('ctacte.quitados', quitados)) u(m, v)
UNION ALL
SELECT m, p, s, v FROM (
  SELECT idPersona p, idSucursal s, CAST(SUM(CASE WHEN ISNULL(eliminado, 0) = 0 THEN 1 ELSE 0 END) AS float) n,
         SUM(CASE WHEN ISNULL(eliminado, 0) = 0 THEN CAST(importe AS float) ELSE 0 END) imp,
         CAST(SUM(CASE WHEN eliminado = 1 THEN 1 ELSE 0 END) AS float) elim
  FROM dbo.Pagos GROUP BY idPersona, idSucursal) x
CROSS APPLY (VALUES ('pagos.cantidad', n), ('pagos.importe', imp), ('pagos.eliminados', elim)) u(m, v)
UNION ALL
SELECT 'compras.cantidad', idProveedor, idSucursal, CAST(COUNT(*) AS float) FROM dbo.Compras GROUP BY idProveedor, idSucursal
'@
# Misma consulta en Postgres (nombres en minuscula; booleanos con ::int). RLS ya filtra la empresa.
$consultaPG = @'
SELECT m, p, s, v FROM (
  SELECT v.idpersona p, v.idsucursal s, COUNT(*)::float8 n, SUM(COALESCE(l.n, 0))::float8 lineas,
         SUM(COALESCE(l.kg, 0))::float8 kg, SUM(COALESCE(l.imp, 0))::float8 imp
  FROM ventas v
  LEFT JOIN (SELECT idventa, COUNT(*) n, SUM(cantkg) kg, SUM(cantkg * preciokg) imp FROM lineaventa GROUP BY idventa) l ON l.idventa = v.idventa
  GROUP BY v.idpersona, v.idsucursal) x
CROSS JOIN LATERAL (VALUES ('ventas.cantidad', n), ('ventas.lineas', lineas), ('ventas.kg', kg), ('ventas.importe', imp)) u(m, v)
UNION ALL
SELECT m, p, NULL, v FROM (
  SELECT idpersona p, COUNT(*)::float8 n, SUM(importe)::float8 saldo, SUM(CASE WHEN quitadoctacte::int = 1 THEN 1 ELSE 0 END)::float8 quitados
  FROM movctacte GROUP BY idpersona) x
CROSS JOIN LATERAL (VALUES ('ctacte.movimientos', n), ('ctacte.saldo', saldo), ('ctacte.quitados', quitados)) u(m, v)
UNION ALL
SELECT m, p, s, v FROM (
  SELECT idpersona p, idsucursal s, SUM(CASE WHEN COALESCE(eliminado::int, 0) = 0 THEN 1 ELSE 0 END)::float8 n,
         SUM(CASE WHEN COALESCE(eliminado::int, 0) = 0 THEN importe ELSE 0 END)::float8 imp,
         SUM(CASE WHEN eliminado::int = 1 THEN 1 ELSE 0 END)::float8 elim
  FROM pagos GROUP BY idpersona, idsucursal) x
CROSS JOIN LATERAL (VALUES ('pagos.cantidad', n), ('pagos.importe', imp), ('pagos.eliminados', elim)) u(m, v)
UNION ALL
SELECT 'compras.cantidad', idproveedor, idsucursal, COUNT(*)::float8 FROM compras GROUP BY idproveedor, idsucursal
'@

$inv = [System.Globalization.CultureInfo]::InvariantCulture
function Get-Texto($x) { if ($null -eq $x -or $x -is [System.DBNull] -or [string]$x -eq '') { 'null' } else { [string]$x } }

# Suma las filas de una base en $Acum (clave "metrica|persona|sucursal"), traduciendo la persona con $Traducir.
function Add-Filas($Tabla, $Acum, [scriptblock] $Traducir, [string] $Origen, $Origenes) {
    foreach ($r in $Tabla.Rows) {
        $persona = Get-Texto $r['p']
        if ($Traducir) { $persona = & $Traducir $persona }
        $clave = "$($r['m'])|$persona|$(Get-Texto $r['s'])"
        $valor = if ($r['v'] -is [System.DBNull] -or [string]$r['v'] -eq '') { 0.0 } else { [double]::Parse([string]$r['v'], $inv) }
        if ($Acum.ContainsKey($clave)) { $Acum[$clave] += $valor } else { $Acum[$clave] = $valor }
        if ($Origenes -and $persona -ne 'null') { if (-not $Origenes.ContainsKey($persona)) { $Origenes[$persona] = New-Object System.Collections.Generic.SortedSet[string] }; [void]$Origenes[$persona].Add($Origen + $r['p']) }
    }
}

Write-Host "Leyendo $SmDb, $SlDb y el destino ($Destino)..." -ForegroundColor Cyan
$sm = Read-SqlServer $SmDb $consultaSS
$sl = Read-SqlServer $SlDb $consultaSS
$dst = if ($Destino -eq 'carnisys') { Read-Postgres $consultaPG } else { Read-SqlServer $DstDb $consultaSS }

# Personas de cada base: para el control de "toda persona tiene destino" y para detectar referencias huerfanas.
$personasSM = @{}; foreach ($r in (Read-SqlServer $SmDb 'SELECT idPersona, razonSocial FROM dbo.Personas').Rows) { $personasSM[[string]$r[0]] = [string]$r[1] }
$personasSL = @{}; foreach ($r in (Read-SqlServer $SlDb 'SELECT idPersona, razonSocial FROM dbo.Personas').Rows) { $personasSL[[string]$r[0]] = [string]$r[1] }
$personasDst = @{}
if ($Destino -eq 'carnisys') {
    $t = Read-Postgres "SELECT 'persona', idpersona, idempresa, razonsocial FROM personas"
    foreach ($r in $t.Rows) { if ([string]$r['s'] -eq [string]$IdEmpresa) { $personasDst[[string]$r['p']] = [string]$r['v'] } }
    $empresa0 = @($t.Rows | Where-Object { [string]$_['s'] -ne [string]$IdEmpresa }).Count
    # personas que 05-volcar-a-carnisys.sql conserva porque las referencia un titular fiscal de la empresa (no vienen de SM/SL)
    $titulares = @{}; foreach ($r in (Read-Postgres "SELECT 'titular', idpersona, NULL, NULL FROM titulares_fiscales").Rows) { $titulares[[string]$r['p']] = $true }
} else {
    foreach ($r in (Read-SqlServer $DstDb 'SELECT idPersona, razonSocial FROM dbo.Personas').Rows) { $personasDst[[string]$r[0]] = [string]$r[1] }
    $empresa0 = 0; $titulares = @{}
}

# --- Esperado = SM tal cual + SL traducido por la planilla. Una referencia de SL a una persona que no existe en SL
#     queda con el mismo numero (asi lo hace 02-fusion.sql, estrategia 'mapa'): se cuenta como aviso. ---
$esperado = @{}; $obtenido = @{}; $origenes = @{}
$huerfanasSL = @{}
$traducirSL = {
    param($p)
    if ($p -eq 'null' -or $p -eq '0') { return $p }
    $i = [int]$p
    if ($mapaSL.ContainsKey($i)) { return [string]$mapaSL[$i] }
    $huerfanasSL[$p] = $true
    return $p
}
Add-Filas $sm $esperado $null 'SM' $origenes
Add-Filas $sl $esperado $traducirSL 'SL' $origenes
Add-Filas $dst $obtenido $null '' $null

# --- Comparacion clave por clave ---
$filas = New-Object System.Collections.Generic.List[object]
$resumen = @{}
$claves = New-Object System.Collections.Generic.HashSet[string]
foreach ($k in $esperado.Keys) { [void]$claves.Add($k) }
foreach ($k in $obtenido.Keys) { [void]$claves.Add($k) }
foreach ($k in $claves) {
    $m, $p, $s = $k -split '\|'
    $e = if ($esperado.ContainsKey($k)) { $esperado[$k] } else { 0.0 }
    $o = if ($obtenido.ContainsKey($k)) { $obtenido[$k] } else { 0.0 }
    $ok = [Math]::Abs($e - $o) -le ($Tolerancia + 1e-9 * [Math]::Abs($e))
    if (-not $resumen.ContainsKey($m)) { $resumen[$m] = [pscustomobject]@{ metrica = $m; claves = 0; ok = 0; falla = 0; esperado = 0.0; obtenido = 0.0 } }
    $resumen[$m].claves++; if ($ok) { $resumen[$m].ok++ } else { $resumen[$m].falla++ }
    $resumen[$m].esperado += $e; $resumen[$m].obtenido += $o
    $filas.Add([pscustomobject]@{
        resultado = if ($ok) { 'OK' } else { 'FALLA' }; metrica = $m; personaDestino = $p
        nombre = if ($personasDst.ContainsKey($p)) { $personasDst[$p] } else { '' }
        sucursal = $s
        esperado = $e.ToString('0.####', $inv); obtenido = $o.ToString('0.####', $inv); diferencia = ($o - $e).ToString('0.####', $inv)
        origenes = if ($origenes.ContainsKey($p)) { ($origenes[$p] -join ' ') } else { '' }
    })
}

# --- Controles de personas: toda persona de SM y SL tiene destino y no sobra ninguna en el destino ---
$esperadas = @{}
foreach ($id in $personasSM.Keys) { $esperadas[$id] = "SM$id" }
foreach ($id in $personasSL.Keys) { $d = [string]$mapaSL[[int]$id]; if (-not $d) { throw "Persona SL $id ($($personasSL[$id])) no esta en la planilla" }; $esperadas[$d] = (@($esperadas[$d], "SL$id") | Where-Object { $_ }) -join ' ' }
$faltan = @($esperadas.Keys | Where-Object { -not $personasDst.ContainsKey($_) })
$sobran = @($personasDst.Keys | Where-Object { -not $esperadas.ContainsKey($_) -and -not $titulares.ContainsKey($_) })
$deTitular = @($personasDst.Keys | Where-Object { -not $esperadas.ContainsKey($_) -and $titulares.ContainsKey($_) })
$unificadas = @($mapaSL.GetEnumerator() | Where-Object { $_.Value -lt $Offset }).Count

$filas | Sort-Object resultado, metrica, personaDestino, sucursal |
    Export-Csv $Salida -Delimiter ';' -NoTypeInformation -Encoding UTF8

# --- Resumen en consola ---
Write-Host ""
Write-Host "Destino: $Destino$(if ($Destino -eq 'carnisys') { " (empresa $IdEmpresa, rol de la app con RLS)" } else { " ($DstDb)" })"
Write-Host ("Personas: SM {0}, SL {1} ({2} unidas a SM, {3} nuevas); destino {4} (esperadas {5})" -f $personasSM.Count, $personasSL.Count, $unificadas, ($personasSL.Count - $unificadas), $personasDst.Count, $esperadas.Count)
if ($empresa0) { Write-Host "  personas de otras empresas visibles por RLS (compartidas, no se comparan): $empresa0" }
Write-Host ("  faltan en el destino: {0}{1}" -f $faltan.Count, $(if ($faltan) { ' -> ' + (($faltan | Select-Object -First 10 | ForEach-Object { "$_ ($($esperadas[$_]))" }) -join ', ') }))
Write-Host ("  sobran en el destino (sin origen): {0}{1}" -f $sobran.Count, $(if ($sobran) { ' -> ' + (($sobran | Select-Object -First 10 | ForEach-Object { "$_ $($personasDst[$_])" }) -join ', ') }))
if ($deTitular.Count) { Write-Host "  conservadas por un titular fiscal (no vienen de SM/SL, esperado): $(($deTitular | ForEach-Object { "$_ $($personasDst[$_])" }) -join ', ')" }
if ($huerfanasSL.Count) {
    # quedan con el mismo numero: si ese numero existe en SM, sus movimientos de SL pasan a esa persona de SM
    $detalleH = $huerfanasSL.Keys | Sort-Object { [int]$_ } | ForEach-Object { if ($personasSM.ContainsKey($_)) { "$_ (cae en SM $_ $($personasSM[$_]))" } else { "$_ (no existe en ninguna base)" } }
    Write-Host "  AVISO: referencias de SL a personas borradas de SL: $($detalleH -join ', ')" -ForegroundColor Yellow
}
Write-Host ""
$resumen.Values | Sort-Object metrica | Format-Table metrica, claves, ok, falla, @{ n = 'total esperado'; e = { $_.esperado.ToString('N2') } }, @{ n = 'total obtenido'; e = { $_.obtenido.ToString('N2') } } -AutoSize | Out-Host
$fallas = @($filas | Where-Object { $_.resultado -eq 'FALLA' })
if ($fallas.Count) {
    Write-Host "Primeras diferencias:" -ForegroundColor Yellow
    $fallas | Sort-Object metrica, personaDestino | Select-Object -First 25 | Format-Table metrica, personaDestino, nombre, sucursal, esperado, obtenido, origenes -AutoSize | Out-Host
}
$todoOk = ($fallas.Count -eq 0 -and $faltan.Count -eq 0 -and $sobran.Count -eq 0)
Write-Host $(if ($todoOk) { 'RESULTADO: todo coincide con SM + SL' } else { "RESULTADO: $($fallas.Count) diferencia(s), $($faltan.Count) persona(s) faltante(s), $($sobran.Count) sobrante(s)" }) -ForegroundColor $(if ($todoOk) { 'Green' } else { 'Yellow' })
Write-Host "Detalle por persona y metrica: $Salida"
