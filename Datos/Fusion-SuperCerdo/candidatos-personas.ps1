# Planilla de candidatos para unir personas de San Lorenzo (SL) con las de San Martin (SM) antes de la fusion.
# Solo lectura sobre las bases restauradas (y la fusion del 17/9 para mostrar lo que se decidio entonces).
# Genera dos archivos con los mismos datos: la planilla CSV (columna DECISION a completar) y el asistente HTML
# (asistente-personas.html con los datos adentro), que muestra una persona por vez y descarga la planilla ya decidida.
# Cualquiera de las dos se pasa a fusionar.ps1 -DecisionesPersonas.
# Uso y valores de DECISION: docs/07-operacion-y-soporte/despliegue-y-publicacion.md "Unificar SuperCerdo SM + SL".
param(
    [Parameter(Mandatory)] [string] $SmDb,          # base de San Martin restaurada (ej. SuperCerdo_SM_20261205)
    [Parameter(Mandatory)] [string] $SlDb,          # base de San Lorenzo restaurada (ej. SuperCerdo_SL_20261205)
    [string] $MapDb = 'SuperCerdo_old_20260917',    # fusion del 17/9 (_MergeMapPersonas); si no esta ONLINE se omite
    [string] $Instancia = '.\SQLEXPRESS',
    [string] $Salida = "C:\backups\fusion-personas-$(Get-Date -Format 'yyyyMMdd').csv",
    # asistente con datos personales adentro: va junto a la planilla, fuera del repo
    [string] $SalidaAsistente = "C:\backups\asistente-personas-$(Get-Date -Format 'yyyyMMdd').html"
)
$ErrorActionPreference = 'Stop'

# Umbrales de puntaje (0-100) para agrupar las filas; solo ordenan la planilla, no deciden nada.
$PuntajeFuerte = 85
$PuntajeDudoso = 50
$CantidadCandidatos = 5     # el asistente muestra hasta 5; la planilla CSV, la sugerida + 2

# Normalizacion y similitud en C#: en PowerShell puro, ~55.000 pares con Levenshtein tardan minutos.
Add-Type -TypeDefinition @'
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
public static class SimilitudPersonas {
    // palabras que no distinguen a una persona (formas societarias, articulos)
    static readonly HashSet<string> Vacias = new HashSet<string>(new[] {
        "S", "A", "SA", "SRL", "SAS", "SH", "SC", "SOC", "SOCIEDAD", "DE", "DEL", "LA", "LAS", "LOS", "EL", "Y", "E" });

    // mayusculas, sin acentos, solo letras y digitos, sin palabras vacias; devuelve las palabras
    public static string[] Palabras(string texto) {
        if (string.IsNullOrWhiteSpace(texto)) return new string[0];
        var sb = new StringBuilder();
        foreach (var ch in texto.Normalize(NormalizationForm.FormD)) {
            if (CharUnicodeInfo.GetUnicodeCategory(ch) == UnicodeCategory.NonSpacingMark) continue;
            sb.Append(char.IsLetterOrDigit(ch) ? char.ToUpperInvariant(ch) : ' ');
        }
        return sb.ToString().Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries)
                 .Where(p => !Vacias.Contains(p)).Distinct().ToArray();
    }

    public static string Clave(string texto) { return string.Join(" ", Palabras(texto).OrderBy(p => p)); }

    public static string Digitos(string texto) {
        return texto == null ? "" : new string(texto.Where(char.IsDigit).ToArray());
    }

    static int Levenshtein(string a, string b) {
        var prev = new int[b.Length + 1]; var cur = new int[b.Length + 1];
        for (int j = 0; j <= b.Length; j++) prev[j] = j;
        for (int i = 1; i <= a.Length; i++) {
            cur[0] = i;
            for (int j = 1; j <= b.Length; j++)
                cur[j] = Math.Min(Math.Min(cur[j - 1] + 1, prev[j] + 1), prev[j - 1] + (a[i - 1] == b[j - 1] ? 0 : 1));
            var t = prev; prev = cur; cur = t;
        }
        return prev[b.Length];
    }

    // Puntaje 0-100 del parecido entre dos nombres:
    // 60% palabras en comun (Jaccard o contencion, lo mayor) + 40% Levenshtein sobre las palabras ordenadas.
    // La contencion cubre "PEREZ JUAN" contra "CARNICERIA JUAN PEREZ".
    public static int PuntajeNombre(string a, string b) {
        var pa = Palabras(a); var pb = Palabras(b);
        if (pa.Length == 0 || pb.Length == 0) return 0;
        var ka = string.Join(" ", pa.OrderBy(p => p)); var kb = string.Join(" ", pb.OrderBy(p => p));
        if (ka == kb) return 95;
        // dos palabras "coinciden" si son iguales o difieren en a lo sumo 1 letra (palabras de 5+ letras)
        int comunes = pa.Count(x => pb.Any(y => x == y || (x.Length >= 5 && y.Length >= 5 && Levenshtein(x, y) <= 1)));
        double jaccard = (double)comunes / (pa.Length + pb.Length - comunes);
        double contencion = (double)comunes / Math.Min(pa.Length, pb.Length) * 0.9;
        double lev = 1.0 - (double)Levenshtein(ka, kb) / Math.Max(ka.Length, kb.Length);
        return (int)Math.Round(60 * Math.Max(jaccard, contencion) + 40 * lev);
    }
}
'@

# Lee una consulta en un DataTable (autenticacion de Windows contra la instancia local).
function Get-Tabla([string] $Base, [string] $Consulta) {
    $cn = New-Object System.Data.SqlClient.SqlConnection "Server=$Instancia;Database=$Base;Integrated Security=true;TrustServerCertificate=true"
    try {
        $da = New-Object System.Data.SqlClient.SqlDataAdapter $Consulta, $cn
        $da.SelectCommand.CommandTimeout = 300
        $dt = New-Object System.Data.DataTable
        [void]$da.Fill($dt)
        return , $dt
    } finally { $cn.Dispose() }
}

# Perfil de cada persona: datos de la ficha + actividad (ventas, compras, pagos) + saldo de cuenta corriente.
# Saldo = Debito - Credito de MovCtaCte (para un cliente, positivo = nos debe).
$consultaPerfil = @'
SET NOCOUNT ON;
SELECT p.idPersona, p.razonSocial, p.cuit, p.telefono, p.domicilio, p.ciudad, p.tipo, p.ctaCte,
       ISNULL(v.n, 0) ventas, v.ult ultVenta, ISNULL(c.n, 0) compras, c.ult ultCompra, ISNULL(pg.n, 0) pagos,
       ISNULL(m.saldo, 0) saldo, ISNULL(m.n, 0) movCtaCte
FROM dbo.Personas p
LEFT JOIN (SELECT idPersona, COUNT(*) n, MAX(fechaVenta) ult FROM dbo.Ventas GROUP BY idPersona) v ON v.idPersona = p.idPersona
LEFT JOIN (SELECT idProveedor, COUNT(*) n, MAX(fechaCompra) ult FROM dbo.Compras GROUP BY idProveedor) c ON c.idProveedor = p.idPersona
LEFT JOIN (SELECT idPersona, COUNT(*) n FROM dbo.Pagos GROUP BY idPersona) pg ON pg.idPersona = p.idPersona
LEFT JOIN (SELECT idPersona, COUNT(*) n, SUM(CASE WHEN tipo = 'Debito' THEN importe ELSE -importe END) saldo
           FROM dbo.MovCtaCte GROUP BY idPersona) m ON m.idPersona = p.idPersona;
'@

Write-Host "Leyendo personas de $SmDb y $SlDb..."
$sm = Get-Tabla $SmDb $consultaPerfil
$sl = Get-Tabla $SlDb $consultaPerfil

# Decisiones del 17/9 (si la base vieja esta disponible). idPersona_Final >= 1.000.000 = entro nueva.
$dec179 = @{}
$estadoMap = Get-Tabla 'master' "SELECT state_desc FROM sys.databases WHERE name = N'$($MapDb.Replace("'", "''"))'"
if ($estadoMap.Rows.Count -eq 1 -and $estadoMap.Rows[0].state_desc -eq 'ONLINE') {
    foreach ($r in (Get-Tabla $MapDb 'SELECT idPersona_SL, idPersona_Final, Motivo FROM dbo._MergeMapPersonas').Rows) {
        $dec179[[int]$r.idPersona_SL] = $r
    }
} else { Write-Warning "$MapDb no esta ONLINE: la planilla sale sin las decisiones del 17/9." }

$smPorId = @{}
foreach ($r in $sm.Rows) { $smPorId[[int]$r.idPersona] = $r }

$ar = [Globalization.CultureInfo]::GetCultureInfo('es-AR')
function Fmt-Fecha($v) { if ($v -is [DBNull] -or $null -eq $v) { '' } else { ([datetime]$v).ToString('yyyy-MM-dd') } }
function Fmt-Monto($v) { if ($v -is [DBNull] -or $null -eq $v) { '' } else { ([double]$v).ToString('0.00', $ar) } }
# CUIT y telefono como texto para Excel (si no, muestra 2,03E+10)
function Fmt-Texto($v) { if ($v -is [DBNull] -or [string]::IsNullOrWhiteSpace([string]$v)) { '' } else { '="' + ([string]$v).Trim().Replace('"', "'") + '"' } }
function Txt($v) { if ($v -is [DBNull] -or $null -eq $v) { '' } else { ([string]$v).Trim() } }

# Puntaje de un par SL-SM: CUIT igual manda (100); si no, nombre + 10 si coincide el telefono.
function Get-Puntaje($a, $b) {
    $ca = [SimilitudPersonas]::Digitos((Txt $a.cuit)); $cb = [SimilitudPersonas]::Digitos((Txt $b.cuit))
    if ($ca.Length -ge 8 -and $ca -eq $cb) { return @{ p = 100; motivo = 'CUIT igual' } }
    $p = [SimilitudPersonas]::PuntajeNombre((Txt $a.razonSocial), (Txt $b.razonSocial))
    $motivo = if ($p -eq 95) { 'nombre igual' } elseif ($p -gt 0) { 'nombre parecido' } else { '' }
    $ta = [SimilitudPersonas]::Digitos((Txt $a.telefono)); $tb = [SimilitudPersonas]::Digitos((Txt $b.telefono))
    if ($ta.Length -ge 6 -and $tb.Length -ge 6 -and $ta.Substring([Math]::Max(0, $ta.Length - 8)) -eq $tb.Substring([Math]::Max(0, $tb.Length - 8))) {
        $p = [Math]::Min(99, $p + 10); $motivo = ($motivo + ' + telefono igual').Trim(' ', '+')
    }
    if ($ca.Length -ge 8 -and $cb.Length -ge 8 -and $ca -ne $cb) { $motivo += ' (CUIT distinto)' }
    return @{ p = $p; motivo = $motivo }
}

Write-Host "Comparando $($sl.Rows.Count) personas de SL contra $($sm.Rows.Count) de SM..."
$candidatosPorSL = @{}
$filas = foreach ($l in $sl.Rows) {
    $id = [int]$l.idPersona
    $ranking = foreach ($s in $sm.Rows) {
        $r = Get-Puntaje $l $s
        if ($r.p -gt 0) { [pscustomobject]@{ s = $s; p = $r.p; motivo = $r.motivo } }
    }
    $ranking = @($ranking | Sort-Object p -Descending | Select-Object -First $CantidadCandidatos)

    # Sugerida: la union del 17/9 si existio y la persona de SM sigue existiendo; si no, el mejor candidato.
    $d = $dec179[$id]; $texto179 = ''; $sug = $null; $grupo = $null; $puntaje = ''; $motivo = ''
    if ($d) {
        $texto179 = "$($d.Motivo) -> $($d.idPersona_Final)"
        $fin = [int]$d.idPersona_Final
        if ($fin -lt 1000000 -and $smPorId.ContainsKey($fin)) {
            $sug = $smPorId[$fin]; $grupo = '1 UNIDA EL 17/9'
            $r = Get-Puntaje $l $sug; $puntaje = $r.p; $motivo = $r.motivo
        }
    }
    if (-not $sug -and $ranking.Count -gt 0 -and $ranking[0].p -ge $PuntajeDudoso) {
        $sug = $ranking[0].s; $puntaje = $ranking[0].p; $motivo = $ranking[0].motivo
        $grupo = if ($ranking[0].p -ge $PuntajeFuerte) { '2 COINCIDENCIA FUERTE' } else { '3 DUDOSA' }
    }
    if (-not $grupo) { $grupo = '4 SIN CANDIDATO' }

    # Candidatos del asistente: la sugerida primero y despues los mejores que no son ella (hasta $CantidadCandidatos)
    $resto = @($ranking | Where-Object { -not $sug -or [int]$_.s.idPersona -ne [int]$sug.idPersona })
    $lista = New-Object System.Collections.Generic.List[object]
    if ($sug) { $lista.Add([ordered]@{ id = [int]$sug.idPersona; p = [int]$puntaje; motivo = $motivo }) }
    foreach ($o in $resto) { if ($lista.Count -lt $CantidadCandidatos) { $lista.Add([ordered]@{ id = [int]$o.s.idPersona; p = [int]$o.p; motivo = $o.motivo }) } }
    $candidatosPorSL[$id] = $lista

    # Candidatos 2 y 3 de la planilla: los mejores que no son la sugerida
    $otros = @($resto | Select-Object -First 2 | ForEach-Object { "$($_.s.idPersona) $(Txt $_.s.razonSocial) [$($_.p)]" })

    [pscustomobject][ordered]@{
        grupo = $grupo; DECISION = ''
        idSL = $id; nombreSL = Txt $l.razonSocial; cuitSL = Fmt-Texto $l.cuit; telSL = Fmt-Texto $l.telefono
        domicilioSL = (Txt $l.domicilio) + $(if ((Txt $l.ciudad)) { ', ' + (Txt $l.ciudad) } else { '' })
        tipoSL = Txt $l.tipo; ctaCteSL = Txt $l.ctaCte; ventasSL = $l.ventas; ultVentaSL = Fmt-Fecha $l.ultVenta
        comprasSL = $l.compras; ultCompraSL = Fmt-Fecha $l.ultCompra; pagosSL = $l.pagos; saldoSL = Fmt-Monto $l.saldo
        decision17_9 = $texto179
        idSM_sugerido = if ($sug) { [int]$sug.idPersona } else { '' }
        nombreSM = if ($sug) { Txt $sug.razonSocial } else { '' }
        cuitSM = if ($sug) { Fmt-Texto $sug.cuit } else { '' }
        telSM = if ($sug) { Fmt-Texto $sug.telefono } else { '' }
        domicilioSM = if ($sug) { (Txt $sug.domicilio) + $(if ((Txt $sug.ciudad)) { ', ' + (Txt $sug.ciudad) } else { '' }) } else { '' }
        tipoSM = if ($sug) { Txt $sug.tipo } else { '' }
        ctaCteSM = if ($sug) { Txt $sug.ctaCte } else { '' }
        ventasSM = if ($sug) { $sug.ventas } else { '' }
        ultVentaSM = if ($sug) { Fmt-Fecha $sug.ultVenta } else { '' }
        comprasSM = if ($sug) { $sug.compras } else { '' }
        saldoSM = if ($sug) { Fmt-Monto $sug.saldo } else { '' }
        puntaje = $puntaje; motivo = $motivo
        candidato2 = if ($otros.Count -ge 1) { $otros[0] } else { '' }
        candidato3 = if ($otros.Count -ge 2) { $otros[1] } else { '' }
        smSugeridaVeces = 0
    }
}

# Avisar cuando la misma persona de SM es sugerida para varias de SL (puede estar bien, pero conviene mirarlo)
$veces = $filas | Where-Object { $_.idSM_sugerido -ne '' } | Group-Object idSM_sugerido
foreach ($g in $veces) { foreach ($f in $g.Group) { $f.smSugeridaVeces = $g.Count } }

$filas = $filas | Sort-Object grupo, @{ e = { if ($_.puntaje -eq '') { 0 } else { [int]$_.puntaje } }; Descending = $true }, nombreSL
# UTF-8 con BOM y ";" para que Excel en espanol lo abra en columnas y con acentos
$filas | ConvertTo-Csv -Delimiter ';' -NoTypeInformation | Set-Content -Path $Salida -Encoding UTF8
Write-Host "Planilla: $Salida"

# Asistente: la plantilla del repo + los datos (personas de SL en el orden de la planilla, todas las de SM para buscar).
# Valores crudos (sin el ="..." de Excel); saldo como numero.
function Get-Perfil($r) {
    [ordered]@{
        id = [int]$r.idPersona; nombre = Txt $r.razonSocial; cuit = Txt $r.cuit; tel = Txt $r.telefono
        dom = (Txt $r.domicilio) + $(if ((Txt $r.ciudad)) { ', ' + (Txt $r.ciudad) } else { '' })
        tipo = Txt $r.tipo; ctaCte = (Txt $r.ctaCte) -eq '1'
        ventas = [int]$r.ventas; ultVenta = Fmt-Fecha $r.ultVenta; compras = [int]$r.compras; ultCompra = Fmt-Fecha $r.ultCompra
        pagos = [int]$r.pagos; saldo = [Math]::Round([double]$r.saldo, 2); movCtaCte = [int]$r.movCtaCte
    }
}
$slPorId = @{}; foreach ($r in $sl.Rows) { $slPorId[[int]$r.idPersona] = $r }
$datosAsistente = [ordered]@{
    generado = (Get-Date -Format 'yyyy-MM-dd HH:mm'); smDb = $SmDb; slDb = $SlDb
    planilla = (Split-Path $Salida -Leaf)
    sl = @($filas | ForEach-Object {
        $p = Get-Perfil $slPorId[[int]$_.idSL]
        $p['grupo'] = $_.grupo; $p['dec179'] = $_.decision17_9
        $p['sug'] = if ($_.idSM_sugerido -ne '') { [int]$_.idSM_sugerido } else { $null }
        # .ToArray() y no @(...): en Windows PowerShell @() sobre una List de [ordered] falla ("tipos de argumentos no coinciden")
        $p['cands'] = $candidatosPorSL[[int]$_.idSL].ToArray()
        $p })
    sm = @($sm.Rows | ForEach-Object { Get-Perfil $_ })
}
$plantilla = Get-Content (Join-Path $PSScriptRoot 'asistente-personas.html') -Raw -Encoding UTF8
# ConvertTo-Json de Windows PowerShell escapa < y > (<): el JSON no puede cerrar el <script> que lo contiene
$json = $datosAsistente | ConvertTo-Json -Depth 6 -Compress
if ($plantilla.IndexOf('/*__DATOS__*/null') -lt 0) { throw "asistente-personas.html no tiene el marcador /*__DATOS__*/null" }
$plantilla.Replace('/*__DATOS__*/null', $json) | Set-Content -Path $SalidaAsistente -Encoding UTF8
Write-Host "Asistente: $SalidaAsistente"
$filas | Group-Object grupo | Sort-Object Name | ForEach-Object { '{0,-24} {1,4}' -f $_.Name, $_.Count } | Out-Host
