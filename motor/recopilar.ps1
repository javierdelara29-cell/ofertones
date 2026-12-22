# Una pasada completa: precios de todas las tiendas y un rato de historico antiguo.
#   -MinutosHistorico N   tiempo maximo dedicado a buscar precios pasados (0 = nada)
#   -Valoraciones N       juegos de Steam cuya nota se mira en esta pasada
#   -SoloHistorico        no vuelve a leer las tiendas
param(
    [double]$MinutosHistorico = 45,
    [int]$Valoraciones = 40,
    [switch]$SoloHistorico
)
$ErrorActionPreference = 'Stop'
$raiz = Split-Path $PSScriptRoot -Parent

# Nunca dos pasadas a la vez sobre el mismo historico.
$cerrojo = New-Object System.Threading.Mutex($false, 'Local\Ofertones')
try { $mio = $cerrojo.WaitOne(0) } catch [System.Threading.AbandonedMutexException] { $mio = $true }
if (-not $mio) { Write-Output 'Ya hay una pasada en marcha: los precios se leyeron al empezarla y ahora busca historico.'; exit 0 }

try {
    $codigo = [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'Ofertones.cs'), [Text.Encoding]::UTF8)
    Add-Type -TypeDefinition $codigo -ReferencedAssemblies 'System.Web.Extensions', 'System.Core', 'System'
    $motor = New-Object Ofertones.Motor((Join-Path $PSScriptRoot 'fuentes.json'), (Join-Path $raiz 'datos'))
    if (-not $SoloHistorico) {
        [void]$motor.Pasada()
        $motor.Valoraciones($Valoraciones)
    }
    if ($MinutosHistorico -gt 0) { $motor.RellenarPasado($MinutosHistorico) }
}
finally { $cerrojo.ReleaseMutex() }
