# Ofertones

Radar de ofertas en dos secciones, cada una con su aspecto: tecnología parece una terminal y fitness, una sala de pesas.

- **Tecnología** (`Ofertones.html`): unos 900 productos de MediaMarkt, Alternate, Steam, Chollometro y Amazon.
- **Fitness** (`OfertonesFit.html`): unos 7.500 productos de 21 tiendas. Proteína, creatina, barritas, pre-entreno, salsas cero, cremas, vitaminas y accesorios, con su **precio por kilo**.

De cada producto enseña el precio mínimo y máximo registrado, su gráfica y su valoración. Se actualiza solo.

Funciona en Windows 10 y 11 sin instalar nada: usa el PowerShell que ya trae el sistema.

## Ponerlo en marcha

1. Descarga la carpeta y déjala donde vaya a quedarse.
2. Haz doble clic en `Actualizar ahora.cmd` para la primera recogida de precios (unos cinco minutos).
3. Abre `Ofertones.html` u `OfertonesFit.html` con doble clic. Arriba puedes saltar de una a otra.
4. Para que se actualice solo, abre PowerShell en la carpeta y crea la tarea:

```powershell
powershell -ExecutionPolicy Bypass -File motor\programar.ps1
```

Los precios se guardan en `datos\`, que no se sube al repositorio: cada PC reúne su propio histórico.

## Cómo se actualiza

Una tarea programada de Windows, llamada **Ofertones**, hace una pasada cada hora mientras tengas la sesión iniciada y el PC no esté suspendido:

1. Lee los precios de tecnología (alrededor de un minuto) y, cada tres horas, los de fitness (unos cinco minutos).
2. Renueva las valoraciones: casi todas las tiendas en cada pasada, Alternate cada tres días y Steam cada semana. También abre algunas fichas de MyProtein y Myvitamins para saber cuánto trae el bote.
3. Dedica el resto, hasta 45 minutos en total, a buscar precios antiguos en Wayback Machine, hasta que no quede ninguno pendiente.

La página abierta se pone al día sola. Para forzar una pasada, usa `Actualizar ahora.cmd`.

Quitar la tarea:

```powershell
powershell -ExecutionPolicy Bypass -File motor\programar.ps1 -Quitar
```

Volver a crearla (también si mueves la carpeta o cambias la frecuencia):

```powershell
powershell -ExecutionPolicy Bypass -File motor\programar.ps1
```

## Tiendas de tecnología

| Tienda | De dónde sale | Precios antiguos |
|---|---|---|
| MediaMarkt | listados públicos | sí |
| Alternate | listados públicos | sí |
| Steam | ofertas destacadas | no |
| Chollometro | canal RSS | no |
| Amazon | canal de bajadas de camelcamelcamel, solo tecnología | no |

PcComponentes, Worten, Fnac y Neobyte bloquean los programas automáticos, así que no están.

## Tiendas de fitness

| Tipo | Tiendas | Precios antiguos |
|---|---|---|
| Nutrición deportiva | MyProtein, Myvitamins, Zumub, Nutrimarket, Life Pro, Tienda Culturista, Vitobest, Nutrisport, MegaPlus, Best Protein | sí |
| Nutrición deportiva | GymBeam | no |
| Farmacia y parafarmacia | Atida, Dosfarma | muy pocos |
| Farmacia, deporte y ecológico | Promofarma, Forum Sport, Planeta Huerto | no |
| Supermercados | Eroski, Ahorramas, Supermercados MAS: solo lo cero y lo proteico | no |
| Ofertas sueltas | Chollometro, Amazon (camelcamelcamel) | no |

Dosfarma y Planeta Huerto cortan el paso a los programas automáticos a ratos. Cuando lo hacen, esta herramienta para, lo vuelve a intentar en la siguiente pasada y mantiene sus últimos precios 48 horas; después dejan de salir hasta que vuelvan a responder.

HSN, Nutritienda, Prozis, Decathlon y Carrefour bloquean los programas automáticos; Bulk no enseña los precios sin abrir un navegador. Por eso no están, aunque Promofarma vende algunos productos de HSN.

### Precio por kilo

Sale de dividir el precio entre el tamaño que anuncia la tienda, y se compara con lo normal entre productos parecidos: un aislado con otros aislados, una crema de cacahuete con otras. Donde no tiene sentido comparar (vitaminas, aminoácidos, pre-entrenos) solo se enseña. Si un producto tiene varios tamaños, vale el que la tienda enseña en su listado, que suele ser el pequeño. En cápsulas se enseña el precio por unidad. Los lotes y los accesorios no llevan precio por kilo.

## Valoraciones

| Producto de | Nota | Qué es |
|---|---|---|
| MediaMarkt | sobre 5 | opiniones de su web |
| Alternate | sobre 5 | opiniones de su tienda alemana, que vende los mismos productos y reúne muchas más |
| Tiendas de fitness | sobre 5 | opiniones de su propia web, en las que las publican |
| Steam | % de reseñas positivas | reseñas en español; si la ficha pide la edad, la nota de Metacritic sobre 100 |
| Chollometro | grados | votos al chollo, no al producto |
| Amazon | no hay | su canal no la trae |

Para filtrar y ordenar, los porcentajes se pasan a escala de 5 (90 % = 4,5). «Mejor valorados» tiene en cuenta cuántas opiniones hay: un 5 de una sola persona no gana a un 4,8 de mil.

## Línea de comandos

El buscador de las dos secciones entiende palabras sueltas y estas opciones, terminadas en espacio o Intro. En fitness, las más usadas están también como botones.

| Opción | Qué hace |
|---|---|
| `--min` | solo mínimos históricos |
| `--nota=4,5` | valoración mínima |
| `--max=200` | precio máximo |
| `--tienda=steam` | una tienda |
| `--cat=audio` | una categoría |
| `--stock` | oculta los productos agotados |
| `--kilo` | ordena por precio por kilo (solo en fitness) |
| `--cupon` | aplica el precio con cupón de tienda al filtrar y ordenar (solo en fitness) |
| `--vig` | solo productos vigilados |
| `--limpiar` | quita todos los filtros |

Los filtros activos se muestran como etiquetas clicables y se sincronizan en la dirección (`#cat=...&orden=...`), así que puedes guardar marcadores o abrir directamente una ficha (`#id=...`). En fitness, al elegir una categoría con varios subtipos (como proteína aislada, suero o caseína) aparecen subfiltros automáticos.

## Productos vigilados y avisos de Windows

Desde cualquier ficha puedes pulsar **Vigilar** y, si quieres, fijar un precio objetivo en euros (si lo dejas vacío, avisa al alcanzar mínimo histórico). Los vigilados se guardan en el navegador y pueden filtrarse con **Solo vigilados**.

Si además quieres recibir notificaciones nativas de Windows cuando bajen en una pasada:

1. Pulsa **Exportar avisos Windows** junto a los filtros para descargar `vigilados.json`.
2. Guárdalo en `datos\vigilados.json` (tecnología) o `datos\fitness\vigilados.json` (fitness).

## Pruebas

Para validar el motor y los lectores de precios, tamaños y categorías sin hacer peticiones a internet:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File motor\pruebas.ps1
```

## Cambiar cosas

Los listados de los que salen las notas de Alternate están en `valoracionesAlternate`, en el mismo archivo que el resto.

En `motor\fuentes.json` (tecnología) y `motor\fitness.json` (fitness) se cambian la frecuencia, las categorías y cuántas páginas se leen de cada una. Sirve cualquier categoría de MediaMarkt o Alternate: copia una línea y pon su dirección.

## Carpetas

- `datos\historico.json` y `datos\fitness\historico.json`: todos los precios guardados. Es lo único que no se puede recuperar si se borra; hay una copia de la pasada anterior en `historico.json.bak` (el motor la usa solo si el principal se daña, y aparta el dañado como `historico.json.danado`). Si no puede leer ninguno de los dos, la pasada se para sin tocarlos y lo apunta en `registro.log`.
- `datos\estado.js` y `datos\ofertas.js`: versión publicada y datos que lee la web (`estado.js` evita recargar el catálogo entero cuando no ha habido cambios).
- `datos\registro.log`: qué ha pasado en cada pasada.
- `motor\`: el recopilador (`Ofertones.cs`, `Fitness.cs`), su caché compilada (`Ofertones.dll`) y las pruebas (`pruebas.ps1`). `web\`: el aspecto y la lógica de las páginas (`estilo.css` para las dos y `fitness.css` solo para fitness).
