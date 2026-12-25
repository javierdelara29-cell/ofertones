// Lectores de las tiendas de nutricion deportiva, categorias y precio por kilo.
// Se compila junto a Ofertones.cs (usa sus mismos "using").
namespace Ofertones
{
    public partial class Motor
    {
        // ---------------------------------------------------------------- lectores

        List<Producto> LeerFitness(Tarea t, string s)
        {
            switch (t.tienda)
            {
                case "MyProtein": return LeerMyProtein(s, "myp-", "https://www.myprotein.es", t.tienda);
                case "Myvitamins": return LeerMyProtein(s, "myv-", "https://www.myvitamins.es", t.tienda);
                case "GymBeam": return LeerGymBeam(s);
                case "Zumub": return LeerZumub(s);
                case "Nutrimarket": return LeerGrupoLifePro(s, "nm-", t.tienda);
                case "Life Pro": return LeerGrupoLifePro(s, "lp-", t.tienda);
                case "Vitobest": return LeerPrestaShop(s, "vit-", t.tienda);
                case "Nutrisport": return LeerPrestaShop(s, "nsp-", t.tienda);
                case "MegaPlus": return LeerPrestaShop(s, "meg-", t.tienda);
                case "Best Protein": return LeerPrestaShop(s, "bst-", t.tienda);
                case "Tienda Culturista": return LeerCulturista(s);
                case "Atida": return LeerJsonLd(s, "ati-", t.tienda);
                case "Dosfarma": return LeerJsonLd(s, "dos-", t.tienda);
                case "Promofarma": return LeerJsonLd(s, "pro-", t.tienda);
                case "Forum Sport": return LeerForum(s);
                case "Planeta Huerto": return LeerShopify(s, "ph-", "https://www.planetahuerto.es");
                case "Eroski": return LeerEroski(s);
                case "Supermercados MAS": return LeerMas(s);
                case "Ahorramas": return LeerAhorramas(s);
                default: throw new Exception("tienda sin lector: " + t.tienda);
            }
        }

        const string Dinero = @"([0-9][0-9.,\s]*?)\s*(?:€|&euro;)";
        static string Uno(string s, string patron) { return Regex.Match(s, patron, RegexOptions.Singleline).Groups[1].Value; }
        static string SinEtiquetas(string s) { return Limpiar(Regex.Replace(s, "<[^>]+>", " ")); }
        static double EnPunto(string s) { double v; return double.TryParse(s, NumberStyles.Number, Inv, out v) ? v : 0; }
        static string[] Trozos(string s, string inicio) { return Regex.Split(s, "(?=" + inicio + ")").Skip(1).ToArray(); }

        static void Notar(Producto p, double val, int n, string fuente)
        {
            if (val <= 0 || val > 5) return;
            p.val = val; p.nval = n; p.fval = fuente; p.tval = Ahora();
        }

        List<Producto> LeerMyProtein(string s, string pre, string web, string tienda)
        {
            var antes = new Dictionary<string, double>();
            foreach (string a in Trozos(s, @"<product-card-wrapper|<div[^>]*class=""[^""]*product-card-element"))
            {
                string id = Uno(a, @"href=""[^""]*/p/[^""]*?/(\d+)/");
                string viejo = Uno(SinEtiquetas(a), @"Antes\s*" + Dinero);
                if (id != "" && viejo != "") antes[id] = Euros(viejo);
            }
            var l = new List<Producto>();
            foreach (Match m in Regex.Matches(s, @"<script[^>]*application/ld\+json[^>]*>(.*?)</script>", RegexOptions.Singleline))
            {
                if (!Regex.IsMatch(m.Groups[1].Value, "\"ItemList\"")) continue;
                foreach (var it in Recorrer(json.DeserializeObject(m.Groups[1].Value)))
                {
                    if (!Es(it, "Product") || !it.ContainsKey("url") || !it.ContainsKey("offers")) continue;
                    var of = it["offers"] as Dictionary<string, object>;
                    string url = Texto(it, "url"), id = Uno(url, @"/(\d+)/?$");
                    if (of == null || id == "") continue;
                    var p = new Producto
                    {
                        id = pre + id, nombre = Limpiar(Texto(it, "name")), precio = EnPunto(Texto(of, "price")),
                        url = url.StartsWith("http") ? url : web + url, tipoRef = "anterior"
                    };
                    string img = Texto(it, "image");
                    if (img.StartsWith("https://")) p.img = web + "/images?url=" + img + "&format=webp&auto=avif&width=320&height=320&fit=cover";
                    double v; if (antes.TryGetValue(id, out v)) p.refe = v;
                    var ar = it.ContainsKey("aggregateRating") ? it["aggregateRating"] as Dictionary<string, object> : null;
                    if (ar != null) Notar(p, EnPunto(Texto(ar, "ratingValue")), (int)EnPunto(Texto(ar, "reviewCount")), tienda);
                    l.Add(p);
                }
            }
            return l;
        }

        List<Producto> LeerGymBeam(string s)
        {
            var l = new List<Producto>();
            s = s.Replace("<!-- -->", "");
            foreach (string a in Trozos(s, @"<a href=""[^""]*"" title=""[^""]*"" aria-label=""Link to "))
            {
                string id = Uno(a, @"id=""product_item_(\d+)"""), url = Uno(a, @"^<a href=""([^""]+)""");
                int corte = a.IndexOf("data-fid=\"product-card-price\"");
                if (id == "" || corte < 0) continue;
                string pie = a.Substring(corte), txt = SinEtiquetas(pie.Contains("</a>") ? pie.Substring(0, pie.IndexOf("</a>")) : pie);
                txt = txt.Substring(txt.IndexOf('>') + 1);
                var mu = Regex.Match(txt, @"\(\s*" + Dinero + @"\s*/\s*(\w+)\s*\)");
                var precios = Regex.Matches(mu.Success ? txt.Substring(0, mu.Index) : txt, Dinero).Cast<Match>().Select(m => Euros(m.Groups[1].Value)).Where(v => v > 0).ToList();
                if (precios.Count == 0) continue;
                var p = new Producto
                {
                    id = "gb-" + id, url = url, nombre = Regex.Replace(Limpiar(Uno(a, @"title=""([^""]*)""")), @"\s*[-–]\s*GymBeam\b", ""),
                    precio = precios.Min(), refe = precios.Count > 1 ? precios.Max() : 0, tipoRef = "anterior"
                };
                // La foto original: las reducidas (/_image) solo las sirve dentro de su propia web.
                string img = Uri.UnescapeDataString(Uno(a, @"<img src=""/_image\?href=([^""&]+)"));
                if (img.StartsWith("https://")) p.img = img;
                if (mu.Success)
                {
                    double porUnidad = Euros(mu.Groups[1].Value);
                    string u = mu.Groups[2].Value.ToLowerInvariant();
                    p.um = u == "kg" ? "kg" : u == "l" ? "l" : "ud";
                    if (porUnidad > 0) p.cant = p.precio / porUnidad;
                    // Sale de una division entre precios redondeados: 61 capsulas son 60 y 0,3499 kg son 350 g.
                    p.cant = p.um == "ud" ? (p.cant > 20 ? Math.Round(p.cant / 5) * 5 : Math.Round(p.cant)) : p.cant >= 0.05 ? Math.Round(p.cant * 200) / 200 : Math.Round(p.cant, 3);
                }
                string n = Uno(txt, @"\(([\d.]+K?)\+?\)");
                int cuantas = n.EndsWith("K") ? (int)(EnPunto(n.TrimEnd('K')) * 1000) : (int)EnPunto(n.Replace(".", ""));
                Notar(p, EnPunto(Uno(txt, @"\b([0-5]\.\d)\s*\(")), cuantas, "GymBeam");
                p.agotado = Regex.IsMatch(a, @">\s*(?:Agotado|No disponible)\s*<", RegexOptions.IgnoreCase);
                l.Add(p);
            }
            return l;
        }

        List<Producto> LeerZumub(string s)
        {
            var l = new List<Producto>();
            foreach (string a in Trozos(s, @"<div class=""product-detail"))
            {
                var mp = Regex.Match(a, @"product_id=""(\d+)""><b class=""real_price"">\s*&euro;([\d.,]+)</b>(?:<span class=""strike"">\s*&euro;([\d.,]+))?");
                var mt = Regex.Match(a, @"<div class=""manu""><a href=""([^""]+)"">\s*<p>(.*?)</p>", RegexOptions.Singleline);
                if (!mp.Success || !mt.Success) continue;
                var p = new Producto
                {
                    id = "zum-" + mp.Groups[1].Value, url = mt.Groups[1].Value, nombre = SinEtiquetas(mt.Groups[2].Value),
                    img = Uno(a, @"<img src=""(https://[^""]+)"""), precio = EnPunto(mp.Groups[2].Value.Replace(",", "")),
                    refe = EnPunto(mp.Groups[3].Value.Replace(",", "")), tipoRef = "anterior"
                };
                string e = Uno(a, @"star-rate star-([\d-]+)");
                Notar(p, EnPunto(e.Replace('-', '.')), (int)EnPunto(Uno(a, @"<span>\((\d+)\)</span>")), "Zumub");
                l.Add(p);
            }
            return l;
        }

        // Life Pro y Nutrimarket son del mismo grupo y usan la misma web.
        List<Producto> LeerGrupoLifePro(string s, string pre, string tienda)
        {
            var l = new List<Producto>();
            foreach (string a in Trozos(s, @"<div[^>]*tw-min-w-\[156px\]"))
            {
                string url = Uno(a, @"href=""(https://[^""]+\.html[^""]*)""");
                string nombre = SinEtiquetas(Uno(a, @"<p class=""tw-body3-strong[^""]*"">(.*?)</p>"));
                double precio = Euros(Uno(a, @"aria-label=""Precio"">\s*" + Dinero));
                if (url == "" || nombre == "" || precio <= 0) continue;
                url = Regex.Replace(url, "#.*$", "");
                var p = new Producto
                {
                    id = pre + Uno(url, @"/([^/]+)\.html$"), url = url, nombre = Suavizar(nombre), precio = precio,
                    img = Regex.Replace(Uno(a, @"(https://[^""\s]+-home_default/[^""\s]+?\.(?:jpg|webp|png))"), @"\.webp$", ".jpg"),
                    refe = Euros(Uno(a, @"tw-line-through"">\s*" + Dinero)), tipoRef = "anterior",
                    cupon = Euros(Uno(a, @"tw-italic"">\s*" + Dinero + @"\s*</span>\s*<span[^>]*>\s*CON CUP")),
                    agotado = Regex.IsMatch(a, @"out_of_stock"">\s*Sin stock", RegexOptions.IgnoreCase)
                };
                Notar(p, EnPunto(Uno(a, @"--dbpc-r:\s*([\d.]+)%")) / 20, (int)EnPunto(Uno(a, @"tw-text-n-70"">\((\d+)\)")), tienda);
                if (p.nval == 0) { p.val = 0; p.tval = 0; p.fval = null; }
                l.Add(p);
            }
            return l;
        }

        public List<Producto> LeerPrestaShop(string s, string pre, string tienda)
        {
            var l = new List<Producto>();
            foreach (string a in Trozos(s, @"<article[^>]*product-miniature"))
            {
                string id = Uno(a, @"data-id-product=""(\d+)""");
                var mt = Regex.Match(a, @"<a href=""([^""]+)""(?:\s+class=""product_name[^""]*"")?[^>]*>\s*(?:<h\d[^>]*>)?\s*([^<\s][^<]*)<", RegexOptions.Singleline);
                double precio = Euros(Uno(a, @"class=""(?:product-)?price\s*""[^>]*>\s*(?:<span[^>]*>)?\s*" + Dinero));
                if (id == "" || !mt.Success || precio <= 0) continue;
                string url = mt.Groups[1].Value, nombre = SinEtiquetas(mt.Groups[2].Value);
                // Vitobest y MegaPlus dejan el tamano en la direccion: ...#/38-tamano-500_g_11_lb
                string tam = Uno(url, @"(?:tamano|envase|peso|formato|cantidad)-(\d+(?:_\d+)?_?(?:kg|g|gr|ml|l|caps\w*|comp\w*|uds?))(?:_|/|$)").Replace("_", " ");
                tam = Regex.Replace(tam, @"^(\d) (\d+) (kg|l)", "$1.$2 $3", Ic);
                // PrestaShop elimina el punto/coma en slugs de atributos ("1,8 kg" -> "18_kg", "0,5 kg" -> "05_kg").
                var mDec = Regex.Match(tam, @"^(\d)(\d{1,2}) (kg|l)$", Ic);
                if (mDec.Success)
                {
                    double bruto = EnPunto(mDec.Groups[1].Value + mDec.Groups[2].Value);
                    if (mDec.Groups[1].Value == "0" || (bruto >= 11 && precio / bruto < 5.0))
                        tam = mDec.Groups[1].Value + "." + mDec.Groups[2].Value + " " + mDec.Groups[3].Value;
                }
                if (tam != "" && !Regex.IsMatch(nombre, @"\d\s*(?:g|gr|kg|ml|l)\b", Ic)) nombre += " " + tam;
                l.Add(new Producto
                {
                    id = pre + id, url = Regex.Replace(url, "#.*$", ""), nombre = Suavizar(nombre), precio = precio,
                    img = Uno(a, @"(https://[^""\s]+-(?:home_default|catalog_medium)/[^""\s]+)"),
                    refe = Euros(Uno(a, @"regular-price[^>]*>\s*" + Dinero)), tipoRef = "anterior",
                    agotado = Regex.IsMatch(a, @">\s*(?:Agotado|Sin stock|Fuera de stock)\s*<", Ic)
                });
            }
            return l;
        }

        // Supermercados: de cada pasillo solo se queda lo cero y lo proteico (ver DeSuper).
        List<Producto> LeerEroski(string s)
        {
            var l = new List<Producto>();
            foreach (string a in Trozos(s, @"<div class=""col border-0 product-item-lineal item-type-1"))
            {
                string datos = WebUtility.HtmlDecode(Uno(a, @"data-metrics=""([^""]+)"""));
                string id = Uno(datos, @"""item_id"":""(\d+)""");
                double precio = EnPunto(Uno(datos, @"""price"":([\d.]+)"));
                if (id == "" || precio <= 0) continue;
                l.Add(new Producto
                {
                    id = "ero-" + id, precio = precio, nombre = Limpiar(Uno(a, @"<img[^>]*\stitle=""([^""]+)""")),
                    url = "https://supermercado.eroski.es" + Uno(a, @"href=""https://supermercado\.eroski\.es(?::443)?(/es/productdetail/[^""?]+)"),
                    img = "https://supermercado.eroski.es/images/" + id + ".jpg",
                    refe = Euros(Uno(a, @"price-before"">[^<\d]*([\d.,]+)")), tipoRef = "anterior"
                });
            }
            return l;
        }

        List<Producto> LeerMas(string s)
        {
            var l = new List<Producto>();
            foreach (Match m in Regex.Matches(s, @"<script[^>]*application/ld\+json[^>]*>(.*?)</script>", RegexOptions.Singleline))
            {
                if (!m.Groups[1].Value.Contains("\"offers\"")) continue;
                foreach (var it in Recorrer(json.DeserializeObject(m.Groups[1].Value)).Where(x => Es(x, "Product") && x.ContainsKey("offers")))
                {
                    var of = Recorrer(it["offers"]).FirstOrDefault(x => Es(x, "Offer"));
                    if (of == null || Texto(it, "sku") == "") continue;
                    l.Add(new Producto
                    {
                        id = "mas-" + Texto(it, "sku"), nombre = Limpiar(Texto(it, "name")), url = Texto(it, "url"), img = Texto(it, "image"),
                        precio = EnPunto(Texto(of, "price")), agotado = Texto(of, "availability").EndsWith("OutOfStock")
                    });
                }
            }
            return l;
        }

        List<Producto> LeerAhorramas(string s)
        {
            var l = new List<Producto>();
            foreach (string a in Trozos(s, @"<div class=""product"" data-pid="))
            {
                string id = Uno(a, @"data-pid=""(\d+)"""), url = Uno(a, @"<a href=""(/[^""]+\.html)""");
                double precio = EnPunto(Uno(a, @"class=""sales"">\s*<span class=""value"" content=""([\d.]+)"""));
                if (id == "" || url == "" || precio <= 0) continue;
                l.Add(new Producto
                {
                    id = "aho-" + id, url = "https://www.ahorramas.com" + url, precio = precio,
                    nombre = Limpiar(Uno(a, @"<img class=""tile-image""[^>]*\salt=""([^""]+)""")),
                    img = WebUtility.HtmlDecode(Uno(a, @"<img class=""tile-image""\s*src=""([^""]+)""")),
                    refe = EnPunto(Uno(a, @"strike-through list"">\s*<span class=""value"" content=""([\d.]+)""")), tipoRef = "anterior"
                });
            }
            return l;
        }

        // Farmacias que publican cada producto en JSON-LD (Atida, Dosfarma, Promofarma).
        List<Producto> LeerJsonLd(string s, string pre, string tienda)
        {
            var l = new Dictionary<string, Producto>();
            foreach (Match m in Regex.Matches(s, @"<script[^>]*application/ld\+json[^>]*>(.*?)</script>", RegexOptions.Singleline))
            {
                if (!m.Groups[1].Value.Contains("\"offers\"")) continue;
                object raiz;
                try { raiz = json.DeserializeObject(m.Groups[1].Value); } catch (Exception) { continue; }
                foreach (var it in Recorrer(raiz).Where(x => Es(x, "Product") && x.ContainsKey("offers")))
                {
                    // La primera oferta es la de una unidad; las siguientes, por llevarse varias.
                    var of = Recorrer(it["offers"]).FirstOrDefault(x => Es(x, "Offer"));
                    if (of == null) continue;
                    string url = Texto(it, "url"); if (url == "") url = Texto(of, "url");
                    string id = Texto(it, "sku"); if (id == "") id = Uno(url, @"/([^/?]+)/?$");
                    if (id == "" || !url.StartsWith("https://")) continue;
                    var p = new Producto
                    {
                        id = pre + id, url = url, nombre = Suavizar(Limpiar(Texto(it, "name"))), img = Texto(it, "image"),
                        precio = EnPunto(Texto(of, "price")), agotado = Texto(of, "availability").EndsWith("OutOfStock")
                    };
                    var ar = it.ContainsKey("aggregateRating") ? it["aggregateRating"] as Dictionary<string, object> : null;
                    if (ar != null && EnPunto(Texto(ar, "reviewCount")) > 0)
                    {
                        double sobre = EnPunto(Texto(ar, "bestRating"));   // Promofarma puntua sobre 10
                        Notar(p, EnPunto(Texto(ar, "ratingValue")) * 5 / (sobre > 0 ? sobre : 5), (int)EnPunto(Texto(ar, "reviewCount")), tienda);
                    }
                    l[p.id] = p;
                }
            }
            return l.Values.ToList();
        }

        List<Producto> LeerCulturista(string s)
        {
            var l = new List<Producto>();
            foreach (string a in Trozos(s, @"<div class=""product-container"" itemscope"))
            {
                string id = Uno(a, @"itemprop=""sku"">(\d+)<"), url = Uno(a, @"<a href=""(https://[^""]+\.html)""");
                double precio = EnPunto(Uno(a, @"itemprop=""price""[^>]*content=""([\d.]+)"""));
                if (id == "" || url == "" || precio <= 0) continue;
                var p = new Producto
                {
                    id = "cul-" + id, url = url, precio = precio, nombre = Suavizar(SinEtiquetas(Uno(a, @"class=""product-name"">(.*?)</span>"))),
                    img = Uno(a, @"data-src=""(https://[^""]+-home_default/[^""]+)"""), refe = Euros(Uno(a, @"old-price[^>]*>\s*" + Dinero)), tipoRef = "anterior",
                    agotado = Regex.IsMatch(a, @"itemprop=""availability"" href=""[^""]*OutOfStock")
                };
                int n = (int)EnPunto(Uno(a, @"numeroreviews"">\((\d+)\)"));
                if (n > 0) Notar(p, Regex.Matches(a, @"checked=""checked""").Count, n, "Tienda Culturista");
                l.Add(p);
            }
            return l;
        }

        List<Producto> LeerForum(string s)
        {
            var l = new List<Producto>();
            foreach (string a in Trozos(s, @"<li class=""product-preview-grid"))
            {
                string id = Uno(a, @"data-id=""(\d+)"""), url = Uno(a, @"<a href=""(/es-es/[^""]+-p)""");
                double precio = EnPunto(Uno(a, @"data-price=""([\d.]+)"""));
                if (id == "" || url == "" || precio <= 0) continue;
                string marca = Limpiar(Uno(a, @"data-brand=""([^""]*)""")), nombre = Suavizar(Limpiar(Uno(a, @"data-title=""([^""]*)""")));
                double refe = Euros(Uno(a, @"class=""[^""]*(?:old|before|strike)[^""]*""[^>]*>\s*" + Dinero));
                l.Add(new Producto
                {
                    id = "for-" + id, url = "https://www.forumsport.com" + url, precio = precio,
                    nombre = nombre.IndexOf(marca, StringComparison.OrdinalIgnoreCase) < 0 ? marca + " " + nombre : nombre,
                    img = Regex.Replace(WebUtility.HtmlDecode(Uno(a, @"<img[^>]*?src=""(/(?:es-es/images|medias)/[^""\s]+)""")), "^/", "https://www.forumsport.com/"),
                    refe = precio < refe ? refe : 0, tipoRef = "anterior"
                });
            }
            return l;
        }

        // Planeta Huerto: catalogo de Shopify en JSON.
        public List<Producto> LeerShopify(string s, string pre, string web)
        {
            var l = new List<Producto>();
            var raiz = (Dictionary<string, object>)json.DeserializeObject(s);
            foreach (var it in ((IEnumerable)raiz["products"]).OfType<Dictionary<string, object>>())
            {
                var vs = ((IEnumerable)it["variants"]).OfType<Dictionary<string, object>>().Where(v => EnPunto(Texto(v, "price")) > 0).OrderBy(v => EnPunto(Texto(v, "price"))).ToList();
                if (vs.Count == 0) continue;
                var disp = vs.Where(v => Texto(v, "available") == "True").ToList();
                var elegida = (disp.Count > 0 ? disp : vs)[0];
                double precio = EnPunto(Texto(elegida, "price"));
                double maxPrecio = EnPunto(Texto(vs[vs.Count - 1], "price"));
                string titulo = Suavizar(Limpiar(Texto(it, "title")));
                string vTit = Limpiar(Texto(elegida, "title"));
                bool tieneVTit = vs.Count > 1 && !string.IsNullOrEmpty(vTit) && !vTit.Equals("Default Title", StringComparison.OrdinalIgnoreCase);

                double vCant = 0; string vUm = null;
                if (tieneVTit) Medir(vTit, out vCant, out vUm);
                // Si el producto tiene varias variantes con gran salto de precio (p. ej. 1 barrita vs caja de 30),
                // no heredar el tamano de caja del titulo padre.
                bool varianteDistinta = vs.Count > 1 && maxPrecio >= precio * 3.0 && vCant <= 0;
                if (varianteDistinta)
                {
                    double gramos = EnPunto(Texto(elegida, "grams"));
                    if (gramos >= 15 && gramos <= 30000) { vCant = gramos / 1000.0; vUm = "kg"; }
                }
                string nombre = titulo;
                if (tieneVTit && nombre.IndexOf(vTit, StringComparison.OrdinalIgnoreCase) < 0 && vTit.Length <= 40)
                    nombre += " (" + vTit + ")";

                var foto = ((IEnumerable)it["images"]).OfType<Dictionary<string, object>>().FirstOrDefault();
                string imgSrc = foto == null ? null : Texto(foto, "src");
                l.Add(new Producto
                {
                    id = pre + Texto(it, "id"), url = web + "/products/" + Texto(it, "handle"), nombre = nombre,
                    img = string.IsNullOrEmpty(imgSrc) ? null : imgSrc + (imgSrc.Contains("?") ? "&" : "?") + "width=360",
                    precio = precio, refe = EnPunto(Texto(elegida, "compare_at_price")), tipoRef = "anterior",
                    cant = vCant, um = vUm, sinMedir = varianteDistinta && vCant <= 0,
                    agotado = disp.Count == 0
                });
            }
            return l;
        }

        // ---------------------------------------------------------------- JSON-LD suelto

        // Todos los objetos de un JSON, por hondo que esten.
        static IEnumerable<Dictionary<string, object>> Recorrer(object o)
        {
            var d = o as Dictionary<string, object>;
            if (d != null)
            {
                yield return d;
                foreach (var v in d.Values) foreach (var x in Recorrer(v)) yield return x;
            }
            else if (o is IEnumerable && !(o is string))
                foreach (var v in (IEnumerable)o) foreach (var x in Recorrer(v)) yield return x;
        }
        static bool Es(Dictionary<string, object> d, string tipo) { return d.ContainsKey("@type") && (d["@type"] as string) == tipo; }
        static string Texto(Dictionary<string, object> d, string k)
        {
            object v;
            if (!d.TryGetValue(k, out v) || v == null) return "";
            var lista = v as object[];
            if (lista != null) v = lista.Length > 0 ? lista[0] : "";
            return Convert.ToString(v, Inv);
        }

        class Variante { public double precio, cant; public string um, sku; }

        // Los tamanos de una ficha con su precio (MyProtein y Myvitamins los publican todos).
        List<Variante> Variantes(string s)
        {
            var l = new List<Variante>();
            foreach (Match m in Regex.Matches(s, @"<script[^>]*application/ld\+json[^>]*>(.*?)</script>", RegexOptions.Singleline))
            {
                if (!m.Groups[1].Value.Contains("\"offers\"")) continue;
                object raiz;
                try { raiz = json.DeserializeObject(m.Groups[1].Value); } catch (Exception) { continue; }
                foreach (var d in Recorrer(raiz))
                {
                    if (!Es(d, "Product") || !d.ContainsKey("offers")) continue;
                    foreach (var of in Recorrer(d["offers"]).Where(x => Es(x, "Offer")))
                    {
                        double v = EnPunto(Texto(of, "price"));
                        if (v <= 0) continue;
                        var x = new Variante { precio = v, sku = Texto(of, "sku") };
                        if (x.sku == "") x.sku = Texto(d, "sku");
                        Medir(Texto(d, "size"), out x.cant, out x.um);
                        if (x.cant <= 0) Medir(Texto(of, "name"), out x.cant, out x.um);
                        if (x.cant <= 0) Medir(Texto(d, "name"), out x.cant, out x.um);
                        l.Add(x);
                    }
                }
            }
            return l;
        }

        // ---------------------------------------------------------------- cuanto trae

        static readonly Regex Miles = new Regex(@"\b([1-9]\d?)[.](\d{3})(?=\s*(?:g|gr|grs|gramos|ml)\b)");
        static readonly Regex MilesEspacio = new Regex(@"(?<!\b(?:pack|lote|caja|formula|f[oó]rmula|fase|tipo|omega|vitamina|vit|n[º°]?|step|stage|level|tier|x)\s)(?<![:+\-./\d]|\d\s)\b([1-9])\s(\d{3})(?=\s*(?:g|gr|grs|gramos|ml)\b)");
        const string Num = @"(\d+(?:\.\d+)?)", Uni = @"(kgs?|kilos?|g|gr|grs|gramos?|ml|cl|l|litros?)\b";
        static readonly Regex NporM = new Regex(@"(?<![\d.])(\d{1,3})\s*(x|×|\*|(?:uds?|unidades|barritas?|sobres|sticks?|geles|sachets|bolsas|monodosis|botellas|latas)\.?\s*(?:de|x)?)\s*" + Num + @"\s*" + Uni);
        static readonly Regex MporN = new Regex(@"(?<![\d.])" + Num + @"\s*(kgs?|gr?|grs|ml|l)\s*(?:x|×|\*)\s*(\d{1,3})\b");
        static readonly Regex Peso = new Regex(@"(?<![\d.])" + Num + @"\s*" + Uni + @"(?!\s*(?:de\s+)?(?:prote|carb|az[uú]c|fibra|cafe|bcaa|eaa|por\b|/))");
        static readonly Regex Capsulas = new Regex(@"(?<![\d.]|\b[a-wyz])(\d{2,4})\s*(?:ch\.?\s*|(?:soft|hard|veg(?:an|etales|gie)?|v)[\s.-]*)?(?:c[aá]ps?(?:ulas?)?|tab(?:s|letas?|lets?)?|compr?(?:imidos)?|perlas|gels|gominolas|gummies|masticables|pastillas|kaps?)\b");
        static readonly Regex CajaExplicita = new Regex(@"(?<![\d.,])(\d{1,2})\s*(?:[x×]\s*)?(barritas?|bars?|geles?|sobres?|sticks?|latas?|botellas?)\b");
        static readonly Regex CajaUds = new Regex(@"(?<![\d.,])(\d{1,2})\s*(?:[x×]\s*)?(?:uds?|unidades)\b");

        static double Base1(double v, string u, out string um)
        {
            um = u.StartsWith("k") || u.StartsWith("g") ? "kg" : "l";
            if (u.StartsWith("k") || u.StartsWith("l")) return v;
            return u == "cl" ? v / 100 : v / 1000;
        }

        // Kilos, litros o unidades que dice un texto. 0 si no queda claro.
        public static void Medir(string texto, out double cant, out string um)
        {
            cant = 0; um = null;
            if (string.IsNullOrEmpty(texto)) return;
            string s = Regex.Replace(texto.ToLowerInvariant().Replace('\u00a0', ' '), @"[®™]", " ");
            s = Miles.Replace(Regex.Replace(s, @"(\d),(\d)", "$1.$2"), "$1$2");
            s = MilesEspacio.Replace(s, "$1$2");

            var m = NporM.Match(s);
            if (m.Success)
            {
                double uno = Base1(EnPunto(m.Groups[3].Value), m.Groups[4].Value, out um);
                // "30 sticks 150 g" son 150 g en total; "12 barritas de 45 g", 540 g.
                bool total = uno >= 0.12 && !Regex.IsMatch(m.Groups[2].Value, @"x|×|\*|\bde\b|latas|botellas");
                cant = total ? uno : EnPunto(m.Groups[1].Value) * uno;
            }
            else if ((m = MporN.Match(s)).Success) cant = EnPunto(m.Groups[3].Value) * Base1(EnPunto(m.Groups[1].Value), m.Groups[2].Value, out um);
            else
            {
                var mc = Capsulas.Match(s);
                if (mc.Success)
                {
                    var veces = Regex.Match(s.Substring(0, mc.Index), @"(?<![\d.])([2-6])\s*x\s*$");   // 2x60 capsulas
                    cant = EnPunto(mc.Groups[1].Value) * (veces.Success ? EnPunto(veces.Groups[1].Value) : 1); um = "ud"; return;
                }
                var pesos = new List<double>(); string u1 = null;
                foreach (Match x in Peso.Matches(s))
                {
                    string u; double v = Base1(EnPunto(x.Groups[1].Value), x.Groups[2].Value, out u);
                    if (v < 0.015) continue;      // "9 g de energia" no es el tamano del bote
                    if (!pesos.Contains(v)) pesos.Add(v);
                    u1 = u1 ?? u;
                }
                // Dos pesos en un lote ("whey 1kg + creatina 500g") no se pueden comparar con nada.
                if (pesos.Count == 0 || (pesos.Count > 1 && s.Contains("+"))) return;
                cant = pesos.Max(); um = u1;
                // "Pack 6x Barritas ..., 55 g" o "Barrita 35 g ... 12 uds": la caja entera.
                var mExp = CajaExplicita.Match(s);
                var mUds = CajaUds.Match(s);
                bool multiplicado = false;
                if (cant < 0.13 && mExp.Success && EnPunto(mExp.Groups[1].Value) > 1) { cant *= EnPunto(mExp.Groups[1].Value); multiplicado = true; }
                else if (cant <= 0.095 && mUds.Success && EnPunto(mUds.Groups[1].Value) > 1) { cant *= EnPunto(mUds.Groups[1].Value); multiplicado = true; }
                // "Caja High Fructose Gel 80g" sin indicar cuantas unidades trae: no dividir el precio de la caja por un solo gel.
                if (!multiplicado && cant < 0.15 && Regex.IsMatch(s, @"\b(caja|display)\b(?!\s*(?:de\s*)?\d)")) { cant = 0; um = null; return; }
            }
            if (cant < 0.015 || cant > 30) { cant = 0; um = null; }
        }

        // ---------------------------------------------------------------- categorias

        const RegexOptions Ic = RegexOptions.IgnoreCase;
        static readonly Regex EsSalsa = new Regex(@"\b(salsas?|sauces?|k[eé]tchup|mayo\w*|mostaza|barbacoa|bbq|siropes?|syrups?|sirup|jarabe|dressing|ali[ñn]\w+|vinagre\w*|vinagreta|sauzero|mojo|guacamole|alioli|pesto|tomate frito|soja en spray|cebolla caramelizada)\b", Ic);
        static readonly Regex EsCero = new Regex(@"\b(zero|cero|sauzero|servivita|light|skinny|lite)\b|\b0\s?(?:%|kcal|calor|cal\b)|\bsin (?:az[uú]car|calor|grasa)|\bbaj[ao]s? en (?:calor|az[uú]car|grasa)|\b(?:sugar|fat|calorie)[- ]?free\b|\bno sugar\b|\blow (?:cal|sugar|fat)", Ic);
        static readonly Regex EsUntar = new Regex(@"\b(butter|mantequillas?|cacahuetes?|crema (?:de|prote|choco)\w*|choco ?cream|spread|untar|cream (?:hazel|choco|pist)\w*|(?:hazelnut|pistachio|almond|peanut|choco\w*|protein) crea?me?)\b", Ic);
        static readonly Regex EsSabor = new Regex(@"\b(flavdrops|flavou?r drops|gotas|saborizante|aromas?|edulcorante|endulzante|stevia|eritritol|erythritol|sucralosa|xilitol|flavou?ring)\b", Ic);

        static readonly string[,] ReglasFit = {
            { "Accesorios",         @"\b(shaker|mezclador|coctelera|botella|bottles?|coffee cup|tumbler|mug(?!\s*cake)|termo|thermos|bid[oó]n|guantes?|straps?|cintur[oó]n|mochila|bolsa de deporte|camiseta|sudadera|pantal[oó]n|leggings?|calcetines|gorra|toalla|mancuernas?|kettlebell|pesa rusa|rodillo|foam roller|esterilla|comba|mu[ñn]equeras?|rodilleras?|coderas?|bandas? (?:el[aá]sticas?|de resistencia)|cintas? (?:el[aá]sticas?|de resistencia)|pastillero|riñonera|chaleco|pantalones|shorts|sujetador|tabla de equilibrio|barra ol[ií]mpica|discos?|toallas?)\b" },
            { "Barritas",           @"\b(barritas?|bars?|flapjacks?|wafers?|barquillos?)\b" },
            { "Creatina",           @"\b(creatin[ae]?s?|crea\w*pure|creatrust|kre-?alkalyn)\b" },
            { "Pre-entreno",        @"\b(pre-?entren\w*|pre-?workout|pump|citrulina|citrulline|beta-?alanin[ae]|cafe[ií]na|caffeine|[oó]xido n[ií]trico)\b" },
            { "Aminoácidos",        @"\b(bcaa\w*|eaa\w*|amino\w*|glutamin[ae]|leucin[ae]|arginin[ae]|hmb|taurin[ae]|l-?tirosina|lisina)\b" },
            { "Quemagrasas",        @"\b(quemagrasas|quemador\w*|carnitin[ae]|termog[eé]nic\w*|fat burner|cla|thermo\w*)\b" },
            { "Gainers y carbohidratos", @"\b(gainer|ganador(?:es)? de peso|mass|carbo\w*|maltodextrina|dextrosa|ciclodextrina|cyclic dextrin|amilopectina|vitargo|crema de arroz|cream of rice)\b" },
            { "Snacks proteicos",   @"\b(cookies?|galletas?|brownies?|snacks?|chips|crisps|nachos|tortitas?|pancakes?|gofres?|pudding|mousse|chocolate prote\w*|palomitas|jerky|cecina|pizza|pasta|cereales|granola|muesli)\b" },
            { "Proteína en polvo",  @"\b(prote[ií]n\w*|\w*whey|isolate|aislado|case[ií]n\w*|iso ?100|suero)\b" },
            { "Avena y harinas",    @"\b(avena|harinas?|oats?|porridge)\b" },
            { "Geles y energía",    @"\b(gel(?:es)?|isot[oó]nic\w*|electrol[iy]t\w*|hidrataci[oó]n|hydration|recuperador|recovery)\b" },
            { "Bebidas",            @"\b(bebidas?|drink|batidos? listos?|rtd|latas?|energy drink|bolero)\b" },
            { "Vitaminas y salud",  @"\b(vitamin\w*|multivit\w*|omega|magnesio|zma|zinc|hierro|calcio|potasio|col[aá]geno|collagen|ashwagandha|melatonina|probi[oó]tic\w*|curcuma|c[uú]rcuma|glucosamina|gominolas|probiotic\w*|coenzima|maca|tribulus|espirulina)\b" }
        };

        // Los sabores enganan ("whey sabor cookies", "avena galleta"): lo que es polvo o harina se decide antes.
        static readonly Regex EsPolvo = new Regex(@"\b(\w*whey|isolate|case[ií]na|casein|prote[ií]na (?:vegana|en polvo|de suero|aislada|de guisante|de soja))\b", Ic);
        static readonly Regex EsHarina = new Regex(@"\b(harinas?|oatmeal|copos de avena|crema de arroz)\b", Ic);
        static readonly Regex NoPolvo = new Regex(@"\b(barritas?|bars?|flapjacks?|wafers?|cookies? de|galletas? (?:de|prote)\w*|tortitas?|pancakes?|gofres?|pudding|mousse|crema prote\w*|spread|batidos? listos?|rtd|gainer|ganador(?:es)? de peso|creatin\w*)\b", Ic);

        // Lo que ya viene para beber se vende por mililitros; un "recovery drink" o un "protein shake" de 1 kg es polvo.
        static readonly Regex EsListo = new Regex(@"\b(bebidas?|drink|batidos?|shake)\b.*\d\s*ml\b|\bprotein shake\b.*\b1 ud\b", Ic);
        static readonly Regex EnDosis = new Regex(@"\d\s*(sobres|sticks?|viales|ampollas|sachets)\b", Ic);

        public static string ClasificarFitness(string nombre)
        {
            if (EsListo.IsMatch(nombre) && !Regex.IsMatch(nombre, @"\bgel(es)?\b", Ic)) return "Bebidas";
            if (Regex.IsMatch(nombre, @"\bclaras?\b.*\b(huevo|l[ií]quidas?)\b|\begg whites?\b.*\bliquid", Ic)) return "Lácteos y claras";
            if (EsHarina.IsMatch(nombre) && (!NoPolvo.IsMatch(nombre) || Regex.IsMatch(nombre, @"^(oatmeal|harina|copos)\b", Ic))) return "Avena y harinas";
            if (EsPolvo.IsMatch(nombre) && !NoPolvo.IsMatch(nombre)) return "Proteína en polvo";
            if (Regex.IsMatch(nombre, @"\b(hydro)?gel(es)?\b", Ic) && !Regex.IsMatch(nombre, @"\bgel (de ducha|fr[ií]o|muscular)", Ic)) return "Geles y energía";
            if (EsUntar.IsMatch(nombre) && !Regex.IsMatch(nombre, @"\b(barritas?|bars?|cookies?|prote[ií]na de|whey isolate)\b", Ic)) return "Cremas para untar";
            if (EsSalsa.IsMatch(nombre) && !Regex.IsMatch(nombre, @"\b(gominolas?|gummies|c[aá]ps\w*|comprimidos|galletas?|tortitas?|barritas?|chips|snacks?)\b", Ic)) return EsCero.IsMatch(nombre) ? "Salsas cero" : "Otras salsas";
            for (int i = 0; i < ReglasFit.GetLength(0); i++)
                if (Regex.IsMatch(nombre, ReglasFit[i, 1], Ic)) return ReglasFit[i, 0];
            return EsSabor.IsMatch(nombre) ? "Sabores y endulzantes" : null;
        }

        // Chollometro y Amazon traen de todo: aqui solo entra lo que es fitness sin duda.
        static readonly Regex FitnessSeguro = new Regex(@"\b(prote[ií]na (?:en polvo|whey|de suero|vegana|aislad\w+)|whey|creatina|barritas? (?:de prote|prote|energ)\w*|bcaa|pre-?entreno|(?:mantequilla|crema) de cacahuete|gainer|omega[- ]?3|col[aá]geno|magnesio|multivitam\w*|isot[oó]nic\w*|myprotein|prozis|hsn|optimum nutrition|mancuernas?|kettlebell|pesas? rusas?|banco de (?:musculaci[oó]n|pesas)|esterilla|cinta de correr|bicicleta est[aá]tica|bandas? el[aá]sticas?|shaker|foam roller)\b|\b(?:salsa|ketchup|sirope|mayonesa)\b.*\b(?:zero|0 ?%|sin az[uú]car)", Ic);

        // La seccion de la tienda manda, salvo cuando el nombre deja claro que es otra cosa.
        static readonly HashSet<string> Mezcladas = new HashSet<string> { "Ofertas", "Farmacia", "Proteína en polvo", "Gainers y carbohidratos", "Snacks proteicos", "Salsas", "Salsas cero", "Barritas", "Geles y energía", "Bebidas" };
        static readonly Regex PackFormatoUnico = new Regex(@"\b(?:xl|eco|refill|value|family|mega|pouch|travel|ahorro)\s+pack\b", Ic);

        // Pasillos de supermercado: null = no es ni cero ni proteico y no entra.
        static string DeSuper(string n)
        {
            if (EsSalsa.IsMatch(n)) return EsCero.IsMatch(n) ? "Salsas cero" : null;
            if (EsUntar.IsMatch(n)) return Regex.IsMatch(n, @"100 ?%|prote|sin az[uú]car|natural", Ic) ? "Cremas para untar" : null;
            if (!Regex.IsMatch(n, @"\bprote\w*|\bwhey\b|\bcreatin|\bisot[oó]nic|\bskyr\b", Ic)) return null;
            if (Regex.IsMatch(n, @"\b(batido|bebida|leche|shake|drink)\b", Ic)) return "Bebidas";
            if (Regex.IsMatch(n, @"\b(yogur\w*|postre|pud+ing?|natillas?|mousse|queso|skyr|flan|gelatina|k[eé]fir|crema|helado)\b", Ic)) return "Lácteos y claras";
            string c = ClasificarFitness(n);
            return c == "Proteína en polvo" && !Regex.IsMatch(n, @"\b(whey|polvo|bote|bolsa)\b", Ic) ? "Snacks proteicos" : c;
        }

        // El nombre dice un tamano de envase, aunque Medir no lo haya dado por bueno. Los "5 g" de una dosis no cuentan.
        static bool NombraTamano(string nombre)
        {
            string um;
            return Peso.Matches(Regex.Replace(nombre.ToLowerInvariant(), @"(\d),(\d)", "$1.$2")).Cast<Match>()
                .Any(m => Base1(EnPunto(m.Groups[1].Value), m.Groups[2].Value, out um) >= 0.015);
        }

        public static void Afinar(Producto p, string origen)
        {
            string todo = p.nombre + " " + p.pista;
            p.cat = origen;
            bool esLote = Regex.IsMatch(p.nombre, @"\b(packs?|lote|bundle)\b|\d\s*(?:k?g|caps\w*)\b.*\+.*\d\s*(?:k?g|caps\w*)\b", Ic)
                && !Regex.IsMatch(p.nombre, @"\bregalo\b|\b(barritas?|bars?)\b", Ic)
                && !PackFormatoUnico.IsMatch(p.nombre)
                && !origen.StartsWith("Salsas");
            if (origen == "Súper") { p.cat = DeSuper(p.nombre); if (p.cat == null) return; }
            else if (esLote) p.cat = "Packs";
            else if (Mezcladas.Contains(origen))
            {
                string c = ClasificarFitness(p.nombre);
                if (origen == "Salsas" && !EsSalsa.IsMatch(p.nombre) && !EsUntar.IsMatch(p.nombre) && !EsSabor.IsMatch(p.nombre)) p.cat = c;   // especias, mermeladas...: null = fuera
                else if (origen.StartsWith("Salsas"))
                    p.cat = EsUntar.IsMatch(p.nombre) && !EsSalsa.IsMatch(p.nombre) ? "Cremas para untar" : EsSabor.IsMatch(p.nombre) ? "Sabores y endulzantes"
                        : origen == "Salsas cero" || EsCero.IsMatch(todo) ? "Salsas cero" : "Otras salsas";
                else if (origen == "Ofertas") p.cat = c ?? "Otros";
                else if (origen == "Farmacia") p.cat = c ?? (p.tienda == "Myvitamins" || EnDosis.IsMatch(p.nombre) || Capsulas.IsMatch(p.nombre.ToLowerInvariant()) ? "Vitaminas y salud" : "Otros");
                else if (c == null) p.cat = origen;
                else if (origen == "Gainers y carbohidratos") p.cat = c == "Avena y harinas" ? c : origen;
                else if (origen == "Proteína en polvo")
                    p.cat = Regex.IsMatch(p.nombre, @"col[aá]geno|collagen", Ic) ? "Vitaminas y salud"
                        : c == "Aminoácidos" || c == "Pre-entreno" || c == "Quemagrasas" || c == "Vitaminas y salud" || c == "Geles y energía" ? origen : c;
                else if ((origen == "Barritas" || origen == "Snacks proteicos" || origen == "Bebidas") && (c == "Proteína en polvo" || c == "Aminoácidos" || c == "Vitaminas y salud" || c == "Pre-entreno" || c == "Creatina" || (c == "Geles y energía" && origen != "Barritas"))) p.cat = origen;
                else p.cat = c;
            }
            if (p.cant <= 0 && !p.sinMedir)
            {
                Medir(p.nombre, out p.cant, out p.um);
                p.sinMedir = p.cant <= 0 && NombraTamano(p.nombre);
            }
            if (p.cat == "Packs" || p.cat == "Accesorios" || (p.cant > 0 && p.um == "kg" && (p.precio / p.cant > 900 || p.precio / p.cant < 0.8))) { p.cant = 0; p.um = null; }
        }

        // "CREATINA CREAPURE 500G" -> "Creatina Creapure 500g"
        public static string Suavizar(string s)
        {
            if (s.Count(char.IsLower) > s.Count(char.IsUpper)) return s;
            s = CultureInfo.GetCultureInfo("es-ES").TextInfo.ToTitleCase(s.ToLowerInvariant());
            s = Regex.Replace(s, @"(\d)\s?(G|Gr|Kg|Ml|L|Mg|Caps|Tabs|Uds?)\b", m => m.Groups[1].Value + m.Groups[2].Value.ToLowerInvariant());
            return Regex.Replace(s, @"\b(Bcaa|Eaa|Hmb|Zma|Cla|Hcl|Atp|Usa|Xxl|Ii|Iii)\b", m => m.Value.ToUpperInvariant());
        }

        // ---------------------------------------------------------------- fichas: tamano y numero de opiniones

        // MyProtein y Myvitamins no dicen en el listado cuanto trae el bote mas barato: se mira en la ficha, una vez al mes.
        void Fichas(int maximo)
        {
            long ahora = Ahora(), limite = ahora - horasVisible * 3600L;
            var hilos = bd.productos
                .Where(p => (p.tienda == "MyProtein" || p.tienda == "Myvitamins") && p.visto >= limite && ahora - p.tcant > 30 * 86400L && !cortadas.Contains(p.tienda))
                .GroupBy(p => p.tienda)
                .Select(g => Task.Factory.StartNew(() => FichasDe(g.Key, g.OrderBy(p => p.tcant).Take(maximo).ToList()), TaskCreationOptions.LongRunning)).ToArray();
            if (hilos.Length == 0) return;
            Task.WaitAll(hilos);
            Guardar();
        }

        void FichasDe(string tienda, List<Producto> cola)
        {
            int bien = 0, seguidos = 0;
            foreach (var p in cola)
            {
                Thread.Sleep(pausaMs);
                try
                {
                    string final, s = Descargar(new Uri(p.url).AbsoluteUri, 25, out final);
                    var v = Variantes(s).Where(x => x.cant > 0).ToList();
                    // La variante que cuesta lo que dice el listado; si ninguna coincide, no se adivina.
                    // MyProtein cambia unos gramos segun el sabor (405 a 450 g): se toma el tamano central.
                    var iguales = v.Where(x => Math.Abs(x.precio - p.precio) < 0.02).OrderBy(x => x.cant).ToList();
                    var esta = iguales.Count == 0 ? null : iguales[iguales.Count / 2];
                    var ar = Regex.Match(s, "\"aggregateRating\"\\s*:\\s*\\{(.{0,300}?)\\}", RegexOptions.Singleline);
                    lock (candado)
                    {
                        if (esta != null && p.cat != "Packs" && p.cat != "Accesorios") { p.cant = esta.cant; p.um = esta.um; p.skus = string.Join(",", iguales.Select(x => x.sku).Distinct().Take(40)); }
                        double val = EnPunto(Uno(ar.Groups[1].Value, "\"ratingValue\"\\s*:\\s*\"?([\\d.]+)"));
                        int n = (int)EnPunto(Uno(ar.Groups[1].Value, "\"reviewCount\"\\s*:\\s*\"?(\\d+)"));
                        if (n > 0) Notar(p, val, n, tienda);
                        p.tcant = Ahora();
                    }
                    bien++; seguidos = 0;
                }
                catch (Exception e)
                {
                    var we = e as WebException;
                    int codigo = 0;
                    using (var hr = we == null ? null : we.Response as HttpWebResponse)
                        if (hr != null) codigo = (int)hr.StatusCode;
                    if (codigo == 404 || codigo == 410) { lock (candado) p.tcant = Ahora(); continue; }
                    Registrar("AVISO ficha " + p.id + ": " + e.GetBaseException().Message);
                    if (codigo == 429 || codigo == 403) break;
                    if (++seguidos >= 3) break;
                }
            }
            Registrar(tienda + ": " + bien + " fichas miradas para saber tamano y opiniones");
        }

        // Tiendas con una ficha por tamano: su precio antiguo vale tal cual.
        static readonly HashSet<string> FichaUnica = new HashSet<string> {
            "Nutrimarket", "Life Pro", "Tienda Culturista", "Vitobest", "Nutrisport", "MegaPlus", "Best Protein", "Atida", "Dosfarma" };

        // Precio de una copia antigua: solo vale el del mismo tamano que se compara hoy.
        double PrecioAntiguoFitness(Producto p, string s)
        {
            if (FichaUnica.Contains(p.tienda))
            {
                double v1 = EnPunto(Uno(s, @"<meta[^>]*property=""product:price:amount""[^>]*content=""([\d.]+)"""));
                if (v1 <= 0) v1 = EnPunto(Uno(s, @"nm-price__current""[^>]*content=""([\d.]+)"""));   // Nutrimarket, desde finales de 2026
                if (v1 <= 0) v1 = EnPunto(Uno(s, @"itemprop=""price""[^>]*content=""([\d.]+)"""));
                if (v1 > 0) return Math.Round(v1, 2);
                var primera = Variantes(s).FirstOrDefault();
                return primera == null ? 0 : Math.Round(primera.precio, 2);
            }
            if (p.tienda == "Zumub")
            {
                return EnPunto(Uno(s, @"product_id=""" + p.id.Substring(4) + @"""[^>]*>(?:<span[^>]*>)?<b\s+class=""real_price"">\s*&euro;([\d.,]+)").Replace(",", ""));
            }
            if (p.cant <= 0) return 0;
            var ids = (p.skus ?? "").Split(',');
            var v = Variantes(s).Where(x => ids.Contains(x.sku)).ToList();
            return v.Count == 0 ? 0 : v.Min(x => x.precio);
        }
    }
}
