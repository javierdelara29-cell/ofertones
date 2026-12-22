# Ofertones

Radar de ofertas de tecnología con aspecto de terminal. Vigila unos 770 productos de MediaMarkt, Alternate, Steam, Chollometro y Amazon, y enseña de cada uno el precio mínimo y máximo registrado, su gráfica y su valoración. Se actualiza solo cada hora.

Funciona en Windows 10 y 11 sin instalar nada: usa el PowerShell que ya trae el sistema.

## Ponerlo en marcha

1. Descarga la carpeta y déjala donde vaya a quedarse.
2. Haz doble clic en `Actualizar ahora.cmd` para la primera recogida de precios (un par de minutos).
3. Abre `Ofertones.html` con doble clic.
4. Para que se actualice solo, abre PowerShell en la carpeta y crea la tarea:

```powershell
powershell -ExecutionPolicy Bypass -File motor\programar.ps1
```

Los precios se guardan en `datos\`, que no se sube al repositorio: cada PC reúne su propio histórico.

## Cómo se actualiza

Una tarea programada de Windows, llamada **Ofertones**, hace una pasada cada hora mientras tengas la sesión iniciada:

1. Lee los precios de todas las tiendas (alrededor de un minuto).
2. Renueva las valoraciones: MediaMarkt en cada pasada, Alternate cada tres días y Steam cada semana.
3. Dedica hasta 45 minutos a buscar precios antiguos en Wayback Machine, hasta que no quede ninguno pendiente.

La página abierta se pone al día sola. Para forzar una pasada, usa `Actualizar ahora.cmd`.

Quitar la tarea:

```powershell
powershell -ExecutionPolicy Bypass -File motor\programar.ps1 -Quitar
```

Volver a crearla (también si mueves la carpeta o cambias la frecuencia):

```powershell
powershell -ExecutionPolicy Bypass -File motor\programar.ps1
```

## Tiendas

| Tienda | De dónde sale | Precios antiguos |
|---|---|---|
| MediaMarkt | listados públicos | sí |
| Alternate | listados públicos | sí |
| Steam | ofertas destacadas | no |
| Chollometro | canal RSS | no |
| Amazon | canal de bajadas de camelcamelcamel, solo tecnología | no |

PcComponentes, Worten, Fnac y Neobyte bloquean los programas automáticos, así que no están.

## Valoraciones

| Producto de | Nota | Qué es |
|---|---|---|
| MediaMarkt | sobre 5 | opiniones de su web |
| Alternate | sobre 5 | opiniones de su tienda alemana, que vende los mismos productos y reúne muchas más |
| Steam | % de reseñas positivas | reseñas en español; si la ficha pide la edad, la nota de Metacritic sobre 100 |
| Chollometro | grados | votos al chollo, no al producto |
| Amazon | no hay | su canal no la trae |

Para filtrar y ordenar, los porcentajes se pasan a escala de 5 (90 % = 4,5). «Mejor valorados» tiene en cuenta cuántas opiniones hay: un 5 de una sola persona no gana a un 4,8 de mil.

## Línea de comandos

El buscador entiende palabras sueltas y estas opciones, terminadas en espacio o Intro:

| Opción | Qué hace |
|---|---|
| `--min` | solo mínimos históricos |
| `--nota=4,5` | valoración mínima |
| `--max=200` | precio máximo |
| `--tienda=steam` | una tienda |
| `--cat=audio` | una categoría |
| `--limpiar` | quita todos los filtros |

## Cambiar cosas

Los listados de los que salen las notas de Alternate están en `valoracionesAlternate`, en el mismo archivo que el resto.

En `motor\fuentes.json` se cambian la frecuencia, las categorías y cuántas páginas se leen de cada una. Sirve cualquier categoría de MediaMarkt o Alternate: copia una línea y pon su dirección.

## Carpetas

- `datos\historico.json`: todos los precios guardados. Es lo único que no se puede recuperar si se borra; hay una copia de la pasada anterior en `historico.json.bak`.
- `datos\registro.log`: qué ha pasado en cada pasada.
- `motor\`: el recopilador. `web\`: el aspecto de la página.
