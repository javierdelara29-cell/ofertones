# Una pasada completa: precios de todas las tiendas y un rato de historico antiguo.
# Lleva las dos secciones: tecnologia (fuentes.json -> datos) y fitness (fitness.json -> datos\fitness).
#   -MinutosHistorico N   minutos que puede durar la pasada buscando precios pasados (0 = no buscar)
#   -Valoraciones N       juegos de Steam cuya nota se mira en esta pasada
#   -Fichas N             fichas de MyProtein y Myvitamins que se abren para saber el tamano del bote
#   -Todo                 lee tambien fitness aunque todavia no le toque
#   -SoloHistorico        no vuelve a leer las tiendas
#   -Esperar              pide detener la fase Wayback en curso y espera para lanzar esta pasada
param(
    [double]$MinutosHistorico = 45,
    [int]$Valoraciones = 40,
    [int]$Fichas = 60,
    [switch]$Todo,
    [switch]$SoloHistorico,
    [switch]$Esperar
)
$ErrorActionPreference = 'Stop'
$raiz = Split-Path $PSScriptRoot -Parent
$dirDatos = Join-Path $raiz 'datos'
$dirFitness = Join-Path $dirDatos 'fitness'
[void][IO.Directory]::CreateDirectory($dirFitness)
$archivoParar = Join-Path $dirDatos '.parar'
$reloj = [Diagnostics.Stopwatch]::StartNew()

function Enviar-AvisoWindows {
    param([string[]]$Lineas)
    if (-not $Lineas -or $Lineas.Count -eq 0) { return }
    try {
        [void][Windows.UI.Notifications.ToastNotificationManager, Windows.UI.Notifications, ContentType = WindowsRuntime]
        [void][Windows.Data.Xml.Dom.XmlDocument, Windows.Data.Xml.Dom.XmlDocument, ContentType = WindowsRuntime]
        $titulo = if ($Lineas.Count -eq 1) { 'Ofertones: bajada vigilada' } else { "Ofertones: $($Lineas.Count) avisos de precio" }
        $cuerpo = ($Lineas | Select-Object -First 3) -join "`n"
        if ($Lineas.Count -gt 3) { $cuerpo += "`n... y $($Lineas.Count - 3) mas" }
        $escTitulo = [Security.SecurityElement]::Escape($titulo)
        $escCuerpo = [Security.SecurityElement]::Escape($cuerpo)
        $xml = New-Object Windows.Data.Xml.Dom.XmlDocument
        $xml.LoadXml("<toast><visual><binding template='ToastGeneric'><text>$escTitulo</text><text>$escCuerpo</text></binding></visual></toast>")
        $toast = [Windows.UI.Notifications.ToastNotification]::new($xml)
        $appId = '{1AC14E77-02E7-4E5D-B744-2EB1AE5198B7}\WindowsPowerShell\v1.0\powershell.exe'
        [Windows.UI.Notifications.ToastNotificationManager]::CreateToastNotifier($appId).Show($toast)
    }
    catch {
        # En entornos sin centro de notificaciones, basta con dejar constancia en el registro.
    }
}

function Cargar-Motor {
    $cs = @('Ofertones.cs', 'Fitness.cs') | ForEach-Object { Join-Path $PSScriptRoot $_ }
    $dll = Join-Path $PSScriptRoot 'Ofertones.dll'
    $recompilar = -not (Test-Path $dll)
    if (-not $recompilar) {
        $fechaDll = (Get-Item $dll).LastWriteTimeUtc
        foreach ($f in $cs) { if ((Get-Item $f).LastWriteTimeUtc -gt $fechaDll) { $recompilar = $true; break } }
    }
    if ($recompilar) {
        $codigo = ($cs | ForEach-Object { [IO.File]::ReadAllText($_, [Text.Encoding]::UTF8) }) -join "`n"
        $tmpDir = Join-Path ([IO.Path]::GetTempPath()) ("ofertones-build-" + [Guid]::NewGuid().ToString('N'))
        [void][IO.Directory]::CreateDirectory($tmpDir)
        try {
            $tmpDll = Join-Path $tmpDir 'Ofertones.dll'
            Add-Type -TypeDefinition $codigo -OutputAssembly $tmpDll -ReferencedAssemblies 'System.Web.Extensions', 'System.Core', 'System'
            try {
                Move-Item $tmpDll $dll -Force
                Add-Type -Path $dll
                return
            }
            catch {
                Add-Type -Path $tmpDll
                return
            }
        }
        finally {
            if (Test-Path $tmpDir) { Remove-Item $tmpDir -Recurse -Force -ErrorAction SilentlyContinue }
        }
    }
    Add-Type -Path $dll
}

# Nunca dos pasadas a la vez sobre el mismo historico.
$cerrojo = New-Object System.Threading.Mutex($false, 'Local\Ofertones')
$mio = $false
try { $mio = $cerrojo.WaitOne(0) } catch [System.Threading.AbandonedMutexException] { $mio = $true }
if (-not $mio) {
    if ($Esperar) {
        Write-Output 'Hay una pasada en marcha; pidiendo pausa en el historico para actualizar ahora...'
        [IO.File]::WriteAllText($archivoParar, 'parar')
        try {
            try { $mio = $cerrojo.WaitOne(45000) } catch [System.Threading.AbandonedMutexException] { $mio = $true }
        }
        finally {
            if (Test-Path $archivoParar) { Remove-Item $archivoParar -Force -ErrorAction SilentlyContinue }
        }
    }
    if (-not $mio) {
        Write-Output 'Ya hay una pasada en marcha: los precios se leyeron al empezarla y ahora busca historico.'
        exit 0
    }
}

try {
    if (Test-Path $archivoParar) { Remove-Item $archivoParar -Force -ErrorAction SilentlyContinue }
    Cargar-Motor

    $tecnologia = New-Object Ofertones.Motor((Join-Path $PSScriptRoot 'fuentes.json'), $dirDatos)
    $fitness = New-Object Ofertones.Motor((Join-Path $PSScriptRoot 'fitness.json'), $dirFitness)
    $tecnologia.ArchivoParar = $archivoParar
    $fitness.ArchivoParar = $archivoParar

    if (-not $SoloHistorico) {
        [void]$tecnologia.Pasada()
        $leyoFitness = $Todo -or $fitness.Toca()
        # Fitness son muchas mas paginas: se lee cada tres horas, no cada hora.
        if ($leyoFitness) { [void]$fitness.Pasada() }

        $avisos = New-Object System.Collections.Generic.List[string]
        foreach ($a in $tecnologia.ComprobarAvisos()) { $avisos.Add($a) }
        if ($leyoFitness) { foreach ($a in $fitness.ComprobarAvisos()) { $avisos.Add($a) } }
        if ($avisos.Count -gt 0) {
            foreach ($a in $avisos) { $tecnologia.Registrar("AVISO VIGILADO: $a") }
            Enviar-AvisoWindows $avisos.ToArray()
        }

        $tecnologia.Valoraciones($Valoraciones)
        $fitness.Valoraciones($Fichas)
    }

    # Una seccion detras de otra, nunca las dos a la vez contra archive.org.
    $quedan = $MinutosHistorico - $reloj.Elapsed.TotalMinutes
    if ($quedan -gt 1) { $tecnologia.RellenarPasado($quedan / 2) }
    $quedan = $MinutosHistorico - $reloj.Elapsed.TotalMinutes
    if ($quedan -gt 1) { $fitness.RellenarPasado($quedan) }
}
finally {
    if ($mio) { $cerrojo.ReleaseMutex() }
    $cerrojo.Dispose()
}
