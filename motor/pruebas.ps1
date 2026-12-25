# Pruebas unitarias sin dependencias para el motor de Ofertones (Ofertones.cs + Fitness.cs).
# Ejecutar desde la raiz o motor\: powershell -NoProfile -ExecutionPolicy Bypass -File motor\pruebas.ps1
$ErrorActionPreference = 'Stop'

$dirMotor = $PSScriptRoot
$cs = @('Ofertones.cs', 'Fitness.cs') | ForEach-Object { [IO.File]::ReadAllText((Join-Path $dirMotor $_), [Text.Encoding]::UTF8) }
Add-Type -TypeDefinition ($cs -join "`n") -ReferencedAssemblies 'System.Web.Extensions', 'System.Core', 'System'

$ok = 0
$mal = 0

function Probar {
    param([string]$Nombre, [scriptblock]$Bloque)
    try {
        & $Bloque
        $script:ok++
    }
    catch {
        $script:mal++
        Write-Host "FALLO: $Nombre -> $($_.Exception.Message)" -ForegroundColor Red
    }
}

function Igual {
    param($Esperado, $Actual, [string]$Nota = '')
    if ($Esperado -is [double] -or $Actual -is [double]) {
        if ([Math]::Abs([double]$Esperado - [double]$Actual) -gt 0.001) {
            throw "Esperado $Esperado, obtenido $Actual. $Nota"
        }
        return
    }
    if ($Esperado -ne $Actual) {
        throw "Esperado '$Esperado', obtenido '$Actual'. $Nota"
    }
}

# ---- Euros() ----
Probar 'Euros formato espanol con miles' { Igual 1264.0 ([Ofertones.Motor]::Euros('1.264,00')) }
Probar 'Euros con espacios internos y nbsp' {
    Igual 1264.5 ([Ofertones.Motor]::Euros('1 264,50'))
    Igual 19.99 ([Ofertones.Motor]::Euros('19,' + [char]0x00a0 + '99'))
}
Probar 'Euros formato US con coma de miles' { Igual 1299.95 ([Ofertones.Motor]::Euros('1,299.95')) }
Probar 'Euros entero con punto de miles' { Igual 1299.0 ([Ofertones.Motor]::Euros('1.299')) }
Probar 'Euros decimal menor que 1 con tres cifras' { Igual 0.5 ([Ofertones.Motor]::Euros('0.500')) }

# ---- QuitarParametroPagina() ----
Probar 'QuitarParametroPagina al final con ?' { Igual 'https://ejemplo.es/cat' ([Ofertones.Motor]::QuitarParametroPagina('https://ejemplo.es/cat?page={p}')) }
Probar 'QuitarParametroPagina al final con &' { Igual 'https://ejemplo.es/cat?limit=250' ([Ofertones.Motor]::QuitarParametroPagina('https://ejemplo.es/cat?limit=250&page={p}')) }
Probar 'QuitarParametroPagina al principio con mas parametros' { Igual 'https://ejemplo.es/cat?orden=asc' ([Ofertones.Motor]::QuitarParametroPagina('https://ejemplo.es/cat?page={p}&orden=asc')) }

# ---- Medir() ----
function MedirTexto([string]$txt) {
    $c = [double]0
    $u = [string]$null
    [Ofertones.Motor]::Medir($txt, [ref]$c, [ref]$u)
    return @{ cant = $c; um = $u }
}

Probar 'Medir miles con espacio (1 200 g)' {
    $r = MedirTexto 'Weider Pro Whey Complex Protein Chocolate Fondant 1 200 g'
    Igual 1.2 $r.cant; Igual 'kg' $r.um
}
Probar 'Medir no confunde Formula 1 500g ni Omega 3 500g' {
    $r1 = MedirTexto 'Formula 1 500g Vainilla'
    $r2 = MedirTexto 'Omega 3 500g'
    $r3 = MedirTexto 'Pack 2 500g'
    Igual 0.5 $r1.cant; Igual 0.5 $r2.cant; Igual 0.5 $r3.cant
}
Probar 'Medir no toma por miles las proporciones ni los numeros del nombre' {
    foreach ($x in @('BCAA 2:1:1 500g', 0.5), @('BCAA 8-1-1 400g', 0.4), @('Mega Protein Whey+5 900 g', 0.9), @('Barrita proteica low sugar, caja 105 g', 0.105), @('Creatina 0,500 g', 0.0), @('Agua con gas 12 latas 330 ml', 3.96), @('30 sticks 150 g', 0.15), @('Vitamina B12 Comprimidos', 0.0), @('Creatina 2x60 capsulas', 120.0)) {
        Igual $x[1] (MedirTexto $x[0]).cant $x[0]
    }
}
Probar 'ClasificarFitness separa lo que es para beber del polvo' {
    foreach ($x in @('226ers Isotonic Drink 1kg Cola', 'Geles y energ*'), @('Protein Shake - Rich Chocolate 2000g', 'Prote*'), @('Weider Bebida de Proteinas Sabor Fresa 500ml', 'Bebidas'), @('Etixx Energy gel Bebida Isotonica 12 X60 ml', 'Geles y energ*'), @('Protein Gusto - Mug Cake 45g', 'Prote*'), @('Protein Coffee Mug', 'Accesorios')) {
        $c = [Ofertones.Motor]::ClasificarFitness($x[0])
        if ($c -notlike $x[1]) { throw "$($x[0]) -> $c" }
    }
}
Probar 'Medir multipack con texto intermedio (Pack 6x Barritas ... 55 g)' {
    $r1 = MedirTexto 'Pack 6x Barritas brownie, Paleobull, 55 g'
    $r2 = MedirTexto 'Pack 10 x Barrita energética dátiles y cacao, 50 g'
    Igual 0.33 $r1.cant; Igual 'kg' $r1.um
    Igual 0.50 $r2.cant; Igual 'kg' $r2.um
}
Probar 'Medir no multiplica bolsas de peso total (110 Gr 9 Uds)' {
    $r = MedirTexto 'Harlems (chocolate Rings) 110 Gr 9 Uds Chocolate'
    Igual 0.11 $r.cant; Igual 'kg' $r.um
}
Probar 'Medir descarta caja sin numero de unidades' {
    $r = MedirTexto '226ers Caja High Fructose Gel 80g Banana'
    Igual 0.0 $r.cant; Igual $null $r.um
}
Probar 'Medir caja explicita 24x50g y capsulas 2x60' {
    $r1 = MedirTexto 'Barrita Proteínas Crujiente Go On! 24x50g'
    $r2 = MedirTexto 'Creatina 2x60 cápsulas vegetales'
    Igual 1.2 $r1.cant; Igual 'kg' $r1.um
    Igual 120.0 $r2.cant; Igual 'ud' $r2.um
}

# ---- ClasificarFitness() y Afinar() ----
Probar 'Afinar ganadores de peso en espanol' {
    $p = New-Object Ofertones.Producto
    $p.nombre = 'Titan - 7kg - Fresa - Ganadores De Peso Con Proteína - Lifepro'
    $p.precio = 63.9
    $p.tienda = 'Planeta Huerto'
    [Ofertones.Motor]::Afinar($p, 'Farmacia')
    Igual 'Gainers y carbohidratos' $p.cat
    Igual 7.0 $p.cant
}
Probar 'Afinar batido RTD fuera de Proteina en polvo' {
    $p = New-Object Ofertones.Producto
    $p.nombre = 'High Protein Shake 500 Gr 1 Ud. Vainilla'
    $p.precio = 3.99
    $p.tienda = 'Planeta Huerto'
    [Ofertones.Motor]::Afinar($p, 'Farmacia')
    Igual 'Bebidas' $p.cat
}
Probar 'Afinar avena que viene de categoria Gainers y carbohidratos' {
    $p = New-Object Ofertones.Producto
    $p.nombre = 'Copos de Avena Competition 1kg'
    $p.precio = 4.5
    $p.tienda = 'MegaPlus'
    [Ofertones.Motor]::Afinar($p, 'Gainers y carbohidratos')
    Igual 'Avena y harinas' $p.cat
}
Probar 'Afinar Farmacia no reconocida va a Otros salvo Myvitamins' {
    $p1 = New-Object Ofertones.Producto
    $p1.nombre = 'Sal Rosa Del Himalaya Fina Bio 1 Kg'
    $p1.precio = 3.09; $p1.tienda = 'Planeta Huerto'
    [Ofertones.Motor]::Afinar($p1, 'Farmacia')
    Igual 'Otros' $p1.cat

    $p2 = New-Object Ofertones.Producto
    $p2.nombre = 'Beauty Complex 60 Perlas'
    $p2.precio = 12.99; $p2.tienda = 'Myvitamins'
    [Ofertones.Motor]::Afinar($p2, 'Farmacia')
    Igual 'Vitaminas y salud' $p2.cat
}
Probar 'Afinar XL Pack no es lote y conserva su peso' {
    $p = New-Object Ofertones.Producto
    $p.nombre = 'Proteína eco de avena Energy Feelings 500 g XL Pack'
    $p.precio = 14.5; $p.tienda = 'Planeta Huerto'
    [Ofertones.Motor]::Afinar($p, 'Farmacia')
    Igual 'Proteína en polvo' $p.cat
    Igual 0.5 $p.cant
}
Probar 'Afinar accesorios borra cant y um' {
    $p1 = New-Object Ofertones.Producto
    $p1.nombre = 'Myprotein Recycled Metal Straw Bottle 900ml'
    $p1.precio = 15.0; $p1.tienda = 'MyProtein'
    [Ofertones.Motor]::Afinar($p1, 'Snacks proteicos')
    Igual 'Accesorios' $p1.cat
    Igual 0.0 $p1.cant
    Igual $null $p1.um

    $p2 = New-Object Ofertones.Producto
    $p2.nombre = 'Cinta de resistencia de Myprotein (2-16 kg)'
    $p2.precio = 9.99; $p2.tienda = 'MyProtein'
    [Ofertones.Motor]::Afinar($p2, 'Accesorios')
    Igual 'Accesorios' $p2.cat
    Igual 0.0 $p2.cant
}

# ---- LeerPrestaShop() y LeerShopify() ----
$tmpDir = Join-Path ([IO.Path]::GetTempPath()) ("ofertones-test-" + [Guid]::NewGuid().ToString('N'))
[void][IO.Directory]::CreateDirectory($tmpDir)
try {
    $cfgPath = Join-Path $tmpDir 'cfg.json'
    [IO.File]::WriteAllText($cfgPath, '{"tema":"fitness","minutosEntrePasadas":180,"pausaEntrePeticionesMs":10,"horasVisible":48,"fuentes":[]}', [Text.Encoding]::UTF8)
    $motor = New-Object Ofertones.Motor($cfgPath, $tmpDir)

    Probar 'LeerPrestaShop corrige decimales en slug de Vitobest (18_kg -> 1.8 kg, 7_kg -> 7 kg)' {
        $html = @'
<article class="product-miniature" data-id-product="474">
  <a href="https://www.vitobest.com/es/474-amylopectin.html#/38-tamano-18_kg" class="product_name">Amylopectin</a>
  <span class="price">27,00 €</span>
</article>
<article class="product-miniature" data-id-product="471">
  <a href="https://www.vitobest.com/es/471-avena.html#/38-tamano-7_kg" class="product_name">Harina de Avena</a>
  <span class="price">43,20 €</span>
</article>
'@
        $res = $motor.LeerPrestaShop($html, 'vit-', 'Vitobest')
        Igual 2 $res.Count
        [Ofertones.Motor]::Afinar($res[0], 'Gainers y carbohidratos')
        [Ofertones.Motor]::Afinar($res[1], 'Avena y harinas')
        Igual 1.8 $res[0].cant
        Igual 7.0 $res[1].cant
    }

    Probar 'LeerShopify prefiere variante disponible y no hereda 30x100gr a variante suelta' {
        $shopify = @'
{
  "products": [
    {
      "id": 1001,
      "title": "Barrita Flap Jack Gourmet 30x100gr",
      "handle": "flap-jack",
      "images": [{"src": "https://cdn.example.com/a.jpg"}],
      "variants": [
        {"title": "1 unidad", "price": "3.60", "compare_at_price": null, "available": true, "grams": 0},
        {"title": "Caja 30 uds", "price": "72.00", "compare_at_price": null, "available": true, "grams": 3000}
      ]
    },
    {
      "id": 1002,
      "title": "Creatina Monohidrato 500g",
      "handle": "creatina",
      "images": [],
      "variants": [
        {"title": "250g", "price": "8.00", "compare_at_price": null, "available": false, "grams": 250},
        {"title": "500g", "price": "14.50", "compare_at_price": "19.90", "available": true, "grams": 500}
      ]
    }
  ]
}
'@
        $res = $motor.LeerShopify($shopify, 'ph-', 'https://www.planetahuerto.es')
        Igual 2 $res.Count
        [Ofertones.Motor]::Afinar($res[0], 'Barritas')
        Igual 3.6 $res[0].precio
        Igual 0.0 $res[0].cant "No debe heredar 3 kg de la caja al precio de 1 unidad"
        Igual $false $res[0].agotado

        [Ofertones.Motor]::Afinar($res[1], 'Creatina')
        Igual 14.5 $res[1].precio "Debe elegir la variante disponible mas barata"
        Igual 0.5 $res[1].cant
        Igual $false $res[1].agotado
    }

    Probar 'LeerNotaSteam toma el total de la ficha, no el ultimo mes' {
        $p = New-Object Ofertones.Producto
        $rese = 'rese' + [char]0xF1 + 'as'; $ult = [char]0xFA + 'ltimos'
        $html = "<div data-tooltip-html=`"El 91 % de las 1,870 $rese de los usuarios en los $ult 30 d`"></div><div data-tooltip-html=`"El 97 % de las 28.085 $rese de los usuarios en tu idioma son positivas.`"></div>"
        Igual $true ([Ofertones.Motor]::LeerNotaSteam($p, $html))
        Igual 4.85 $p.val
        Igual 28085 $p.nval
        Igual '97 % positivas' $p.dval
        Igual $false ([Ofertones.Motor]::LeerNotaSteam($p, "<div data-tooltip-html=`"No existen $rese de usuarios`"></div>"))
        Igual 28085 $p.nval 'Sin puntuacion en la ficha no debe tocar la nota'
    }

    # ---- El historico nunca se pierde ----
    function Nuevo([string]$Nombre, [string]$Principal, [string]$Copia) {
        $d = Join-Path $tmpDir $Nombre
        [void][IO.Directory]::CreateDirectory($d)
        if ($Principal) { [IO.File]::WriteAllText((Join-Path $d 'historico.json'), $Principal) }
        if ($Copia) { [IO.File]::WriteAllText((Join-Path $d 'historico.json.bak'), $Copia) }
        return $d
    }
    function SeDetiene([string]$Dir) {
        try { [void](New-Object Ofertones.Motor($cfgPath, $Dir)); return $false } catch { return $true }
    }
    $sano = '{"productos":[{"id":"mm-1","tienda":"MediaMarkt","nombre":"Teclado","url":"https://e.es/1","cat":"X","precio":10,"visto":1,"h":[{"t":1,"p":10}],"w":[]}],"generado":1}'

    Probar 'Historico y copia danados: se para sin tocar nada' {
        $d = Nuevo 'danados' '{"productos":[{"id":"x' '{"prod'
        Igual $true (SeDetiene $d)
        Igual '{"productos":[{"id":"x' ([IO.File]::ReadAllText((Join-Path $d 'historico.json')))
        Igual '{"prod' ([IO.File]::ReadAllText((Join-Path $d 'historico.json.bak')))
    }
    Probar 'Historico bloqueado por otro programa: se para y no usa la copia vieja' {
        $d = Nuevo 'bloqueado' $sano $sano
        $abierto = [IO.File]::Open((Join-Path $d 'historico.json'), 'Open', 'Read', 'None')
        try { Igual $true (SeDetiene $d) } finally { $abierto.Close() }
        Igual $sano ([IO.File]::ReadAllText((Join-Path $d 'historico.json')))
    }
    Probar 'Historico danado con copia buena: la recupera y aparta el danado' {
        $d = Nuevo 'recupera' '{roto' $sano
        [void](New-Object Ofertones.Motor($cfgPath, $d))
        Igual $sano ([IO.File]::ReadAllText((Join-Path $d 'historico.json')))
        Igual $sano ([IO.File]::ReadAllText((Join-Path $d 'historico.json.bak')))
        Igual '{roto' ([IO.File]::ReadAllText((Join-Path $d 'historico.json.danado')))
    }
    Probar 'Sin historico ni copia: primera vez, empieza de cero' {
        Igual $false (SeDetiene (Nuevo 'primera' '' ''))
    }

    # ---- Las correcciones llegan a lo ya guardado ----
    $privado = [Reflection.BindingFlags]'Instance,NonPublic'
    $campoTareas = [Ofertones.Motor].GetField('tareas', $privado)
    $campoIndice = [Ofertones.Motor].GetField('indice', $privado)
    $anotar = [Ofertones.Motor].GetMethod('Anotar', $privado)

    Probar 'La prioridad se cuenta por tienda y es igual en todas las paginas de un listado' {
        $c = Join-Path $tmpDir 'cfg3.json'
        [IO.File]::WriteAllText($c, '{"minutosEntrePasadas":60,"pausaEntrePeticionesMs":10,"horasVisible":48,"fuentes":[{"tienda":"A","categoria":"x","url":"https://a.es/x?p={p}","paginas":3},{"tienda":"B","categoria":"x","url":"https://b.es/x?p={p}","paginas":2},{"tienda":"B","categoria":"y","url":"https://b.es/y?p={p}","paginas":2}]}')
        $m = New-Object Ofertones.Motor($c, (Nuevo 'prioridad' '' ''))
        Igual '0 0 0 0 0 2 2' (@($campoTareas.GetValue($m) | ForEach-Object { $_.prioridad }) -join ' ')
    }
    Probar 'Anotar corrige categoria y tamano guardados, y respeta el tamano de una ficha' {
        $hist = '{"productos":[' +
            '{"id":"a","tienda":"T","nombre":"Titan","cat":"Prote","orden":4,"precio":9,"cant":7,"um":"kg","visto":1,"h":[],"w":[]},' +
            '{"id":"b","tienda":"T","nombre":"Caja","cat":"Barritas","orden":2,"precio":3.6,"cant":3,"um":"kg","visto":1,"h":[],"w":[]},' +
            '{"id":"c","tienda":"MyProtein","nombre":"Whey","cat":"Prote","orden":2,"precio":20,"cant":1,"um":"kg","tcant":5,"visto":1,"h":[],"w":[]},' +
            '{"id":"d","tienda":"GymBeam","nombre":"Zero Sirup","cat":"Salsas","orden":0,"precio":5.5,"cant":0.35,"um":"l","visto":1,"h":[],"w":[]}]}'
        $m = New-Object Ofertones.Motor($cfgPath, (Nuevo 'corrige' $hist ''))
        foreach ($x in @(@('a', 'Gainers', 3, 7, 'Titan 7kg'), @('b', 'Barritas', 2, 0, 'Caja Gel 80g'), @('c', 'Otra', 9, 0.05, 'Whey 50g'), @('d', 'Salsas', 0, 0, 'Zero Sirup'))) {
            $n = New-Object Ofertones.Producto
            $n.id = $x[0]; $n.nombre = $x[4]; $n.cat = $x[1]; $n.orden = $x[2]; $n.cant = $x[3]; $n.sinMedir = ($x[0] -eq 'b'); $n.um = $(if ($x[3]) { 'kg' } else { $null }); $n.precio = 5
            [void]$anotar.Invoke($m, [object[]]@($n.psobject.BaseObject, [long]100, $null))
        }
        $i = $campoIndice.GetValue($m)
        Igual 'Gainers' $i['a'].cat
        Igual 0.0 $i['b'].cant 'El tamano de la caja no debe quedarse'
        Igual 1.0 $i['c'].cant 'El tamano leido en la ficha se respeta'
        Igual 0.35 $i['d'].cant 'Si el nombre no dice tamano, se conserva el guardado'
        Igual 'Prote' $i['c'].cat 'Un listado con menos prioridad no cambia la categoria'
    }

    Probar 'Anotar aplica las reglas nuevas aunque hoy salga en un listado peor' {
        $m = New-Object Ofertones.Motor($cfgPath, (Nuevo 'listado' '{"productos":[{"id":"a","tienda":"T","nombre":"Copos de Avena 1kg","cat":"Gainers y carbohidratos","orden":0,"precio":4,"visto":1,"h":[],"w":[]}]}' ''))
        $lista = New-Object 'System.Collections.Generic.List[Ofertones.Tarea]'
        foreach ($c in 'Gainers y carbohidratos', 'Ofertas') { $x = New-Object Ofertones.Tarea; $x.categoria = $c; $lista.Add($x) }
        $n = New-Object Ofertones.Producto; $n.id = 'a'; $n.nombre = 'Copos de Avena 1kg'; $n.cat = 'Otros'; $n.orden = 1; $n.precio = 4
        [void]$anotar.Invoke($m, [object[]]@($n.psobject.BaseObject, [long]100, $lista.psobject.BaseObject))
        Igual 'Avena y harinas' $campoIndice.GetValue($m)['a'].cat
        Igual 0 $campoIndice.GetValue($m)['a'].orden
    }
    Probar 'Afinar solo da por malo un tamano de envase, no una dosis' {
        foreach ($x in @('Creatina 5g Plus', $false), @('226ers Caja High Fructose Gel 80g', $true), @('Creatina 500g', $false)) {
            $p = New-Object Ofertones.Producto; $p.nombre = $x[0]; $p.precio = 20
            [Ofertones.Motor]::Afinar($p, 'Creatina')
            Igual $x[1] $p.sinMedir $x[0]
        }
    }
    Probar 'EsperaPedida solo admite esperas cortas en segundos' {
        Igual '-1 -1 -1 -1 3000 20000' (@($null, '300', 'Fri, 25 Dec 2026 18:00:00 GMT', '9999999999', '1', '20' | ForEach-Object { [Ofertones.Motor]::EsperaPedida([NullString]::Value) * [int]($null -eq $_) + $(if ($null -ne $_) { [Ofertones.Motor]::EsperaPedida($_) } else { 0 }) }) -join ' ')
    }

    Probar 'ComprobarAvisos vuelve a avisar si sube y baja otra vez' {
        $ahora = [DateTimeOffset]::UtcNow.ToUnixTimeSeconds()
        $d = Nuevo 'avisos' ('{"productos":[{"id":"a","tienda":"T","nombre":"Teclado","precio":40,"visto":' + $ahora + ',"h":[{"t":1,"p":60}],"w":[]}],"generado":' + $ahora + '}') ''
        [IO.File]::WriteAllText((Join-Path $d 'vigilados.json'), '{"a":45}')
        $m = New-Object Ofertones.Motor($cfgPath, $d)
        $p = $campoIndice.GetValue($m)['a']
        $veces = foreach ($precio in 40, 40, 60, 42, 42, 41) { $p.precio = $precio; $m.ComprobarAvisos().Count }
        Igual '1 0 0 1 0 1' ($veces -join ' ')
    }
    Probar 'Recuperacion automatica desde historico.json.bak y ComprobarAvisos sin duplicar' {
        $dirRec = Join-Path $tmpDir 'rec'
        [void][IO.Directory]::CreateDirectory($dirRec)
        $ahora = [DateTimeOffset]::UtcNow.ToUnixTimeSeconds()
        $bakJson = '{"productos":[{"id":"mm-1","tienda":"MediaMarkt","nombre":"Teclado Test","url":"https://www.mediamarkt.es/1","cat":"Periféricos","precio":39.99,"visto":' + $ahora + ',"h":[{"t":' + ($ahora - 86400) + ',"p":59.99},{"t":' + $ahora + ',"p":39.99}],"w":[]}],"generado":' + $ahora + '}'
        [IO.File]::WriteAllText((Join-Path $dirRec 'historico.json'), '{corrupto!!!', [Text.Encoding]::UTF8)
        [IO.File]::WriteAllText((Join-Path $dirRec 'historico.json.bak'), $bakJson, [Text.Encoding]::UTF8)
        [IO.File]::WriteAllText((Join-Path $dirRec 'vigilados.json'), '{"mm-1":45}', [Text.Encoding]::UTF8)

        $mRec = New-Object Ofertones.Motor($cfgPath, $dirRec)
        $av1 = $mRec.ComprobarAvisos()
        Igual 1 $av1.Count "Debe recuperar mm-1 del .bak y disparar aviso por bajar de 45 EUR"
        $av2 = $mRec.ComprobarAvisos()
        Igual 0 $av2.Count "No debe repetir aviso al mismo precio"
    }

    Probar 'Pasada publica ofertas.js y estado.js y limpia cant en Accesorios' {
        $dirPub = Join-Path $tmpDir 'pub'
        [void][IO.Directory]::CreateDirectory($dirPub)
        $ahora = [DateTimeOffset]::UtcNow.ToUnixTimeSeconds()
        $hist = '{"productos":[{"id":"myp-acc","tienda":"MyProtein","nombre":"Botella 900ml","url":"https://www.myprotein.es/1","cat":"Accesorios","precio":12,"cant":0.9,"um":"l","visto":' + $ahora + ',"h":[{"t":' + $ahora + ',"p":12}],"w":[]}],"generado":' + $ahora + '}'
        [IO.File]::WriteAllText((Join-Path $dirPub 'historico.json'), $hist, [Text.Encoding]::UTF8)
        $mPub = New-Object Ofertones.Motor($cfgPath, $dirPub)
        [void]$mPub.Pasada()
        Igual $true (Test-Path (Join-Path $dirPub 'ofertas.js'))
        Igual $true (Test-Path (Join-Path $dirPub 'estado.js'))
        $ofTxt = [IO.File]::ReadAllText((Join-Path $dirPub 'ofertas.js'), [Text.Encoding]::UTF8)
        Igual $true ($ofTxt.Contains('"cant":0')) "Accesorios deben publicarse con cant:0"
        $estTxt = [IO.File]::ReadAllText((Join-Path $dirPub 'estado.js'), [Text.Encoding]::UTF8)
        Igual $true ($estTxt.StartsWith('window.recibirEstado('))
    }
}
finally {
    if (Test-Path $tmpDir) { Remove-Item $tmpDir -Recurse -Force -ErrorAction SilentlyContinue }
}

Write-Host "`nResultado: $ok pruebas bien, $mal fallos." -ForegroundColor $(if ($mal -eq 0) { 'Green' } else { 'Red' })
if ($mal -gt 0) { exit 1 }
