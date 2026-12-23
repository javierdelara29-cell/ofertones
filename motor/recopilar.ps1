# Una pasada completa: precios de todas las tiendas y un rato de historico antiguo.
# Lleva las dos secciones: tecnologia (fuentes.json -> datos) y fitness (fitness.json -> datos\fitness).
#   -MinutosHistorico N   minutos que puede durar la pasada buscando precios pasados (0 = no buscar)
#   -Valoraciones N       juegos de Steam cuya nota se mira en esta pasada
#   -Fichas N             fichas de MyProtein y Myvitamins que se abren para saber el tamano del bote
#   -Todo                 lee tambien fitness aunque todavia no le toque
#   -SoloHistorico        no vuelve a leer las tiendas
param(
    [double]$MinutosHistorico = 45,
    [int]$Valoraciones = 40,
    [int]$Fichas = 60,
    [switch]$Todo,
    [switch]$SoloHistorico
)
$ErrorActionPreference = 'Stop'
$raiz = Split-Path $PSScriptRoot -Parent
$reloj = [Diagnostics.Stopwatch]::StartNew()

# Nunca dos pasadas a la vez sobre el mismo historico.
$cerrojo = New-Object System.Threading.Mutex($false, 'Local\Ofertones')
try { $mio = $cerrojo.WaitOne(0) } catch [System.Threading.AbandonedMutexException] { $mio = $true }
if (-not $mio) { Write-Output 'Ya hay una pasada en marcha: los precios se leyeron al empezarla y ahora busca historico.'; exit 0 }

try {
    $codigo = (@('Ofertones.cs', 'Fitness.cs') | ForEach-Object { [IO.File]::ReadAllText((Join-Path $PSScriptRoot $_), [Text.Encoding]::UTF8) }) -join "`n"
    Add-Type -TypeDefinition $codigo -ReferencedAssemblies 'System.Web.Extensions', 'System.Core', 'System'
    $datosFitness = Join-Path $raiz 'datos\fitness'
    [void][IO.Directory]::CreateDirectory($datosFitness)
    $tecnologia = New-Object Ofertones.Motor((Join-Path $PSScriptRoot 'fuentes.json'), (Join-Path $raiz 'datos'))
    $fitness = New-Object Ofertones.Motor((Join-Path $PSScriptRoot 'fitness.json'), $datosFitness)

    if (-not $SoloHistorico) {
        [void]$tecnologia.Pasada()
        # Fitness son muchas mas paginas: se lee cada tres horas, no cada hora.
        if ($Todo -or $fitness.Toca()) { [void]$fitness.Pasada() }
        $tecnologia.Valoraciones($Valoraciones)
        $fitness.Valoraciones($Fichas)
    }

    # Una seccion detras de otra, nunca las dos a la vez contra archive.org.
    $quedan = $MinutosHistorico - $reloj.Elapsed.TotalMinutes
    if ($quedan -gt 1) { $tecnologia.RellenarPasado($quedan / 2) }
    $quedan = $MinutosHistorico - $reloj.Elapsed.TotalMinutes
    if ($quedan -gt 1) { $fitness.RellenarPasado($quedan) }
}
finally { $cerrojo.ReleaseMutex() }
