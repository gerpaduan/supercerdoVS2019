# Genera el ícono del .exe de un agente local (el que se ve en Descargas, el Escritorio y el Explorador)
# a partir del MISMO dibujo de su bandeja (BrandUi.Dibujar, sin punto de estado), para que no haya dos diseños.
# Requiere el agente ya compilado: carga el .exe por reflexión (no lo ejecuta). Solo hace falta correrlo si cambia el dibujo;
# después hay que volver a compilar el agente para que el .exe tome el .ico nuevo.
# Uso: powershell -ExecutionPolicy Bypass -File Scripts\generar-icono-agente.ps1 -Agente impresion
#      powershell -ExecutionPolicy Bypass -File Scripts\generar-icono-agente.ps1 -Agente balanza
param(
    [Parameter(Mandatory = $true)][ValidateSet('impresion', 'balanza')][string]$Agente
)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing, System.Windows.Forms
$repo = Split-Path -Parent $PSScriptRoot

# Dónde está el .exe compilado de cada agente, el tipo que dibuja y dónde va el .ico (el que nombra su csproj).
$agentes = @{
    impresion = @{ Exe = 'PrintAgent\bin\Release\net472\CarniSys.PrintAgent.exe'; Tipo = 'CarniSys.PrintAgent.BrandUi'; Ico = 'PrintAgent\agente-impresion.ico' }
    balanza   = @{ Exe = 'Carnisys.Balanza.Agent\bin\Release\Carnisys.Balanza.Agent.exe'; Tipo = 'Carnisys.Balanza.Agent.BrandUi'; Ico = 'Carnisys.Balanza.Agent\agente-balanza.ico' }
}
$elegido = $agentes[$Agente]
$Exe = Join-Path $repo $elegido.Exe
$Salida = Join-Path $repo $elegido.Ico
if (-not (Test-Path $Exe)) { throw "No existe $Exe. Compilá el agente en Release antes (ver docs/06-datos-e-integraciones/balanzas-e-impresoras.md)." }

# Tamaños que pide Windows según la vista del Explorador (íconos chicos, medianos, grandes y extra grandes).
$tamanos = @(16, 20, 24, 32, 40, 48, 64, 128, 256)

# Se cargan los bytes (no bloquea el .exe) y se pide el dibujo sin punto de estado (estado = null).
$asm = [Reflection.Assembly]::Load([IO.File]::ReadAllBytes($Exe))
$tipo = $asm.GetType($elegido.Tipo)
if ($null -eq $tipo) { throw "No se encontró $($elegido.Tipo) en el .exe." }
$dibujar = $tipo.GetMethod('Dibujar')
if ($null -eq $dibujar) { throw "No se encontró $($elegido.Tipo).Dibujar en el .exe." }

# Cada tamaño se guarda como PNG dentro del .ico (formato admitido por Windows desde Vista).
$imagenes = foreach ($lado in $tamanos) {
    $bmp = $dibujar.Invoke($null, @($lado, $null))
    $ms = New-Object IO.MemoryStream
    $bmp.Save($ms, [Drawing.Imaging.ImageFormat]::Png); $bmp.Dispose()
    , $ms.ToArray()
}

# Formato ICO: cabecera de 6 bytes, una entrada de 16 bytes por imagen y después los datos.
$salidaMs = New-Object IO.MemoryStream
$w = New-Object IO.BinaryWriter($salidaMs)
$w.Write([UInt16]0); $w.Write([UInt16]1); $w.Write([UInt16]$tamanos.Count)
$offset = 6 + 16 * $tamanos.Count
for ($i = 0; $i -lt $tamanos.Count; $i++) {
    $lado = $tamanos[$i]
    $ladoByte = if ($lado -ge 256) { 0 } else { $lado }   # 0 significa 256 en el formato ICO
    $w.Write([byte]$ladoByte); $w.Write([byte]$ladoByte)
    $w.Write([byte]0); $w.Write([byte]0)                    # sin paleta, reservado
    $w.Write([UInt16]1); $w.Write([UInt16]32)               # planos, bits por píxel
    $w.Write([UInt32]$imagenes[$i].Length); $w.Write([UInt32]$offset)
    $offset += $imagenes[$i].Length
}
foreach ($img in $imagenes) { $w.Write($img) }
$w.Flush()
[IO.File]::WriteAllBytes($Salida, $salidaMs.ToArray())
"Ícono generado: $Salida ($($salidaMs.Length) bytes, tamaños $($tamanos -join ', '))"
