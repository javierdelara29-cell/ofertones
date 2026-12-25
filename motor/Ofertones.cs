// Motor de Ofertones: lee las tiendas, guarda el historico y publica datos\ofertas.js.
// Lo compila recopilar.ps1 al vuelo con el compilador que trae Windows (C# 5).
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace Ofertones
{
    public class Punto
    {
        public long t;      // segundos desde 1970
        public double p;    // euros
    }

    public class Producto
    {
        public string id, tienda, nombre, url, img, cat;
        public double precio;
        public double refe;          // precio tachado que publica la tienda (0 = no hay)
        public string tipoRef;       // PVPR o anterior
        public bool agotado;
        public long alta, visto;
        public double val;           // valoracion media sobre 5 (0 = no hay)
        public int nval;             // cuantas opiniones la forman
        public string fval, dval;    // de donde sale y, si no va en estrellas, como lo dice la fuente
        public long tval;            // cuando se miro
        public bool archivado;       // ya se busco su pasado en Wayback Machine
        public int intentos;         // veces que archive.org ha fallado al buscarlo
        // Solo en fitness:
        public double cant;          // cuanto trae, en la unidad de um (0 = no se sabe)
        public string um;            // kg, l o ud (capsulas, sobres...)
        public long tcant;           // cuando se miro la ficha para saberlo
        public int orden;            // en que listado salio: el primero de fuentes manda para la categoria
        public string skus;          // variantes del mismo tamano, para leer copias antiguas
        public double cupon;         // precio con el cupon que anuncia la tienda
        [ScriptIgnore] public string pista;   // descripcion corta, solo para clasificar
        [ScriptIgnore] public bool sinMedir;  // trae un tamano, pero no vale: ni heredar el del titulo ni conservar el guardado
        public List<Punto> h = new List<Punto>();   // observado por esta herramienta
        public List<Punto> w = new List<Punto>();   // copias antiguas de la ficha
    }

    public class EstadoTienda
    {
        public string tienda, error;
        public int productos, paginasOk, paginasMal;
        public int siguiente;        // si la tienda pidio parar, por donde seguir la proxima vez
        public long ultima;
    }

    public class Base
    {
        public List<Producto> productos = new List<Producto>();
        public long listadosNota;   // ultima vez que se leyeron los listados de valoraciones
        public List<EstadoTienda> tiendas = new List<EstadoTienda>();
        public Dictionary<string, long> copiasDe = new Dictionary<string, long>();   // cuando se pidio la lista de copias de cada tienda
        public Dictionary<string, double> notificados = new Dictionary<string, double>();   // ultimo precio avisado por id
        public long generado;
    }

    public class Tarea
    {
        public string tienda, categoria, url;
        public string serie;         // paginas del mismo listado
        public int pagina;
        public int prioridad;        // posicion del listado entre los de su tienda
    }

    public partial class Motor
    {
        const string Agente = "Mozilla/5.0 (compatible; Ofertones/1.0; uso personal)";
        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

        readonly string dirDatos;
        readonly bool fitness;
        readonly int pausaMs, minutosEntrePasadas, horasVisible;
        readonly Dictionary<string, int> pausas = new Dictionary<string, int>();   // tiendas que piden ir mas despacio
        readonly List<Tarea> tareas = new List<Tarea>();
        readonly List<string> listadosNota = new List<string>();
        [ThreadStatic] static JavaScriptSerializer jsonHilo;
        static JavaScriptSerializer json
        {
            get
            {
                if (jsonHilo == null) jsonHilo = new JavaScriptSerializer { MaxJsonLength = int.MaxValue, RecursionLimit = 200 };
                return jsonHilo;
            }
        }
        readonly object candado = new object();
        Base bd;
        Dictionary<string, Producto> indice;
        bool copiaHecha;
        readonly HashSet<string> cortadas = new HashSet<string>();   // tiendas que en esta pasada han pedido parar

        public string ArchivoParar { get; set; }

        public Motor(string rutaFuentes, string dirDatos)
        {
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            ServicePointManager.DefaultConnectionLimit = 16;
            this.dirDatos = dirDatos;
            Directory.CreateDirectory(dirDatos);

            var cfg = (Dictionary<string, object>)json.DeserializeObject(File.ReadAllText(rutaFuentes, Encoding.UTF8));
            minutosEntrePasadas = Convert.ToInt32(cfg["minutosEntrePasadas"]);
            pausaMs = Convert.ToInt32(cfg["pausaEntrePeticionesMs"]);
            horasVisible = Convert.ToInt32(cfg["horasVisible"]);
            fitness = cfg.ContainsKey("tema") && (string)cfg["tema"] == "fitness";
            if (cfg.ContainsKey("pausas"))
                foreach (var x in (Dictionary<string, object>)cfg["pausas"]) pausas[x.Key] = Convert.ToInt32(x.Value);
            // La prioridad se cuenta dentro de cada tienda, como el orden ya guardado en el historico, y es la misma en todas
            // las paginas de un listado: asi un producto que cambia de pagina sigue recibiendo su categoria.
            var leidas = new Dictionary<string, int>();
            foreach (Dictionary<string, object> f in (IEnumerable)cfg["fuentes"])
            {
                string tienda = (string)f["tienda"], serie = (string)f["url"];
                int paginas = Convert.ToInt32(f["paginas"]), prioridad;
                leidas.TryGetValue(tienda, out prioridad);
                for (int p = 1; p <= paginas; p++)
                {
                    string u = p == 1 ? QuitarParametroPagina(serie) : serie.Replace("{p}", p.ToString());
                    tareas.Add(new Tarea { tienda = tienda, categoria = (string)f["categoria"], url = u, serie = serie, pagina = p, prioridad = prioridad });
                }
                leidas[tienda] = prioridad + paginas;
            }
            if (cfg.ContainsKey("valoracionesAlternate"))
                foreach (string u in (IEnumerable)cfg["valoracionesAlternate"]) listadosNota.Add(u);
            Cargar();
        }

        public static string QuitarParametroPagina(string serie)
        {
            string u = Regex.Replace(serie, @"([?&])\w+=\{p\}(&?)", m =>
            {
                if (m.Groups[1].Value == "?" && m.Groups[2].Value == "&") return "?";
                return m.Groups[2].Value;
            });
            return u.TrimEnd('?', '&');
        }

        // ---------------------------------------------------------------- almacen

        string RutaBase { get { return Path.Combine(dirDatos, "historico.json"); } }

        // null = se abre, pero el contenido esta danado. Si no se deja abrir (otro programa lo tiene cogido), lanza la
        // excepcion: ese archivo puede estar perfecto y no hay que darlo por perdido.
        static Base LeerBaseArchivo(string ruta)
        {
            string texto;
            for (int intento = 1; ; intento++)
            {
                try { texto = File.ReadAllText(ruta, Encoding.UTF8); break; }
                catch (IOException) { if (intento >= 6) throw; Thread.Sleep(250 * intento); }
            }
            Base b;
            try { b = json.Deserialize<Base>(texto); }
            catch (OutOfMemoryException) { throw; }
            catch (Exception) { return null; }
            if (b == null) return null;
            if (b.productos == null) b.productos = new List<Producto>();
            if (b.tiendas == null) b.tiendas = new List<EstadoTienda>();
            if (b.copiasDe == null) b.copiasDe = new Dictionary<string, long>();
            if (b.notificados == null) b.notificados = new Dictionary<string, double>();
            return b;
        }

        // El historico no se puede volver a conseguir: solo se empieza de cero si nunca lo ha habido. Si lo hay y no se
        // puede leer, ni el ni su copia, la pasada se para aqui sin tocar ningun archivo.
        void Cargar()
        {
            string copia = RutaBase + ".bak";
            bool hay = File.Exists(RutaBase), hayCopia = File.Exists(copia);
            if (!hay && !hayCopia) bd = new Base();
            else
            {
                try
                {
                    if (hay) bd = LeerBaseArchivo(RutaBase);
                    if (bd == null && hayCopia)
                    {
                        bd = LeerBaseArchivo(copia);
                        if (bd != null)
                        {
                            // El danado se aparta por si se pudiera salvar algo, y la copia buena pasa a ser el principal.
                            if (hay) File.Copy(RutaBase, RutaBase + ".danado", true);
                            EscribirSeguro(RutaBase, File.ReadAllText(copia, Encoding.UTF8), false);
                            Registrar("AVISO: historico.json " + (hay ? "danado" : "no estaba") + "; recuperado de historico.json.bak");
                        }
                    }
                    if (bd == null) throw new InvalidDataException("historico.json y su copia estan danados");
                }
                catch (Exception e)
                {
                    Registrar("ERROR: no se puede leer el historico y la pasada se para sin tocarlo: " + e.Message);
                    throw;
                }
            }
            ReconstruirIndice();
        }

        void ReconstruirIndice()
        {
            indice = new Dictionary<string, Producto>(bd.productos.Count);
            foreach (var p in bd.productos)
                if (!string.IsNullOrEmpty(p.id)) indice[p.id] = p;
        }

        // Escribe primero a un temporal: si se corta la luz, el historico anterior sigue entero.
        static void EscribirSeguro(string ruta, string texto, bool conCopia)
        {
            string tmp = ruta + ".tmp";
            byte[] bytes = new UTF8Encoding(false).GetBytes(texto);
            using (var fs = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                fs.Write(bytes, 0, bytes.Length);
                fs.Flush(true);   // hasta el disco: si no, un apagon podria dejar vacios el archivo y su copia
            }
            if (!File.Exists(ruta)) { File.Move(tmp, ruta); return; }
            // El antivirus o el navegador pueden tenerlo cogido un instante.
            for (int intento = 1; ; intento++)
            {
                try { File.Replace(tmp, ruta, conCopia ? ruta + ".bak" : null); return; }
                catch (IOException) { if (intento >= 6) throw; Thread.Sleep(250 * intento); }
            }
        }

        void Guardar() { Guardar(true); }

        void Guardar(bool publicar)
        {
            bool hacerCopia = !copiaHecha;
            EscribirSeguro(RutaBase, json.Serialize(bd), hacerCopia);
            if (hacerCopia) copiaHecha = true;
            if (publicar) Publicar();
        }

        public void Registrar(string texto)
        {
            string linea = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  " + texto;
            Console.WriteLine(linea);
            string ruta = Path.Combine(dirDatos, "registro.log");
            lock (candado)
            {
                if (File.Exists(ruta) && new FileInfo(ruta).Length > 500000)
                    File.WriteAllLines(ruta, File.ReadAllLines(ruta).Reverse().Take(1000).Reverse());
                File.AppendAllText(ruta, linea + Environment.NewLine, Encoding.UTF8);
            }
        }

        static long Ahora() { return DateTimeOffset.UtcNow.ToUnixTimeSeconds(); }

        // ---------------------------------------------------------------- red

        static string Descargar(string url, int segundos, out string urlFinal)
        {
            var r = (HttpWebRequest)WebRequest.Create(url);
            r.UserAgent = Agente;
            // Sin pedir JSON: PrestaShop lo toma al pie de la letra y deja de mandar la pagina.
            r.Accept = "text/html,application/xhtml+xml,application/xml;q=0.9,*/*;q=0.8";
            r.Headers["Accept-Language"] = "es-ES,es;q=0.9";
            r.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;
            r.Timeout = r.ReadWriteTimeout = segundos * 1000;
            using (var resp = (HttpWebResponse)r.GetResponse())
            using (var sr = new StreamReader(resp.GetResponseStream(), Encoding.UTF8))
            {
                urlFinal = resp.ResponseUri.ToString();
                return sr.ReadToEnd();
            }
        }

        // ---------------------------------------------------------------- pasada de precios

        // Con margen, para que una pasada que se adelanta unos minutos no se salte el turno.
        public bool Toca() { return Ahora() - bd.generado >= (minutosEntrePasadas - 15) * 60L; }

        public int Pasada()
        {
            copiaHecha = false;   // nueva pasada: el primer guardado rota historico.json.bak
            long ahora = Ahora();
            var porTienda = tareas.GroupBy(t => t.tienda).ToList();
            var hilos = porTienda.Select(g => Task.Factory.StartNew(
                () => PasadaTienda(g.Key, g.ToList(), ahora), TaskCreationOptions.LongRunning)).ToArray();
            Task.WaitAll(hilos);

            bd.tiendas = hilos.Select(h => h.Result).ToList();
            // Purgar ofertas efimeras (Chollometro/Amazon) que llevan mas de 90 dias sin aparecer.
            long caducaEfimero = ahora - 90 * 86400L;
            if (bd.productos.RemoveAll(p => (p.tienda == "Chollometro" || p.tienda == "Amazon") && p.visto < caducaEfimero) > 0)
                ReconstruirIndice();
            bd.generado = Ahora();
            Guardar(true);
            return bd.tiendas.Sum(t => t.productos);
        }

        static int SiguienteSerie(List<Tarea> lista, int actual)
        {
            string serie = lista[actual].serie;
            for (int k = 1; k < lista.Count; k++)
            {
                int idx = (actual + k) % lista.Count;
                if (lista[idx].serie != serie && lista[idx].pagina == 1) return idx;
            }
            return 0;
        }

        // Cuanto pide esperar la tienda, si lo dice en segundos y es poco. Si no, -1: no se insiste.
        public static int EsperaPedida(string retryAfter)
        {
            int seg;
            if (retryAfter == null || !int.TryParse(retryAfter.Trim(), out seg) || seg < 0 || seg > 30) return -1;
            return Math.Max(3, seg) * 1000;
        }

        EstadoTienda PasadaTienda(string tienda, List<Tarea> lista, long ahora)
        {
            var est = new EstadoTienda { tienda = tienda };
            var previo = bd.tiendas.FirstOrDefault(t => t.tienda == tienda);
            if (previo != null) est.ultima = previo.ultima;
            int espera, desde = previo == null ? 0 : previo.siguiente % lista.Count;
            if (!pausas.TryGetValue(tienda, out espera)) espera = pausaMs;
            var ordenVisto = new Dictionary<string, int>();
            string acabada = null;   // listado del que ya se ha leido la ultima pagina
            bool pausa = false;

            for (int k = 0; k < lista.Count; k++)
            {
                int i = (desde + k) % lista.Count;
                if (lista[i].serie == acabada) continue;
                if (pausa) Thread.Sleep(espera);
                pausa = true;
                bool reintentado = false;
                while (true)
                {
                    try
                    {
                        string final;
                        string cuerpo = Descargar(lista[i].url, 25, out final);
                        var hallados = Leer(lista[i], cuerpo);   // null = se lee bien, pero ahora no hay nada del tema
                        if (hallados != null && hallados.Count == 0 && lista[i].pagina == 1) throw new Exception("la pagina no trae productos reconocibles");
                        int nuevos = 0;
                        if (hallados != null)
                            lock (candado)
                                foreach (var p in hallados)
                                {
                                    int ordPrev;
                                    bool yaEstaba = ordenVisto.TryGetValue(p.id, out ordPrev);
                                    if (yaEstaba && lista[i].prioridad >= ordPrev) continue;   // manda el primer listado en que sale
                                    ordenVisto[p.id] = lista[i].prioridad;
                                    if (!yaEstaba) nuevos++;
                                    p.orden = lista[i].prioridad;
                                    Anotar(p, ahora, lista);
                                }
                        if (nuevos == 0 && lista[i].pagina > 1) acabada = lista[i].serie;
                        est.paginasOk++;
                        break;
                    }
                    catch (Exception e)
                    {
                        var we = e as WebException;
                        int codigo = 0;
                        int pedida = -1;
                        using (var hr = we == null ? null : we.Response as HttpWebResponse)
                        {
                            if (hr != null)
                            {
                                codigo = (int)hr.StatusCode;
                                pedida = EsperaPedida(hr.Headers["Retry-After"]);
                            }
                        }
                        // Un 404 mas alla de la primera pagina solo dice que el listado se ha acabado.
                        if (codigo == 404 && lista[i].pagina > 1) { acabada = lista[i].serie; break; }
                        // Un unico reintento, y solo si la propia tienda dice que se vuelva enseguida.
                        if (codigo == 429 && pedida > 0 && !reintentado)
                        {
                            reintentado = true;
                            Thread.Sleep(pedida);
                            continue;
                        }
                        est.paginasMal++;
                        est.error = e.Message;
                        Registrar("AVISO " + tienda + ": " + lista[i].url + " -> " + e.Message);
                        // Si la tienda pide parar, se para: si ya avanzo alguna pagina sigue por aqui,
                        // pero si fallo en la primera peticion salta a la siguiente serie para no atascarse.
                        if (codigo == 429 || codigo == 403)
                        {
                            est.siguiente = (est.paginasOk == 0 || lista[i].pagina > 1) ? SiguienteSerie(lista, i) : i;
                            lock (candado) cortadas.Add(tienda);
                            k = lista.Count;   // salir del bucle exterior
                        }
                        break;
                    }
                }
            }
            est.productos = ordenVisto.Count;
            if (est.paginasOk > 0) est.ultima = Ahora();
            Registrar(tienda + ": " + ordenVisto.Count + " productos, " + est.paginasOk + " paginas bien, " + est.paginasMal + " mal");
            return est;
        }

        void Anotar(Producto n, long ahora, List<Tarea> lista)
        {
            Producto p;
            long vistoAntes = 0;
            if (!indice.TryGetValue(n.id, out p))
            {
                p = n;
                p.alta = ahora;
                bd.productos.Add(p);
                indice[p.id] = p;
            }
            else
            {
                vistoAntes = p.visto;
                p.nombre = n.nombre; p.url = n.url; p.precio = n.precio;
                p.refe = n.refe; p.tipoRef = n.tipoRef; p.agotado = n.agotado; p.cupon = n.cupon;
                if (n.cat != null && (p.cat == null || n.orden <= p.orden)) { p.cat = n.cat; p.orden = n.orden; }
                else if (fitness && lista != null && p.orden < lista.Count)
                {
                    // Hoy solo sale en un listado menos preciso (ofertas, novedades): conserva su seccion, con las reglas de ahora.
                    var r = new Producto { nombre = n.nombre, tienda = n.tienda, precio = n.precio, pista = n.pista };
                    Afinar(r, lista[p.orden].categoria);
                    if (r.cat != null) p.cat = r.cat;
                }
                if (p.cat == "Accesorios" || p.cat == "Packs") { p.cant = 0; p.um = null; p.skus = null; }
                else if (p.tcant > 0 && p.cant > 0) { }   // el de la ficha es el del envase entero: manda sobre el del nombre
                else if (n.cant > 0) { p.cant = n.cant; p.um = n.um; }
                // El nombre trae un tamano, pero no vale (una caja sin decir de cuantas): el guardado era de una lectura peor.
                // Si no trae ninguno se conserva, porque salio del precio por kilo de la tienda.
                else if (n.sinMedir) { p.cant = 0; p.um = null; }
                if (!string.IsNullOrEmpty(n.img)) p.img = n.img;
                if (n.tval > 0) { p.val = n.val; p.nval = n.nval; p.fval = n.fval; p.dval = n.dval; p.tval = n.tval; }
            }
            p.visto = ahora;
            var ult = p.h.LastOrDefault();
            // Solo guarda puntos cuando cambia el precio (o tras una ausencia > 7 dias): evita inflar historico.json y ofertas.js.
            if (ult == null || Math.Abs(ult.p - p.precio) > 0.004 || (vistoAntes > 0 && ahora - vistoAntes >= 7 * 86400L))
                p.h.Add(new Punto { t = ahora, p = p.precio });
        }

        // ---------------------------------------------------------------- lectores por tienda

        List<Producto> Leer(Tarea t, string s)
        {
            List<Producto> l;
            switch (t.tienda)
            {
                case "MediaMarkt": l = LeerMediaMarkt(s); break;
                case "Alternate": l = LeerAlternate(s); break;
                case "Steam": l = LeerSteam(s); break;
                case "Chollometro": l = LeerChollometro(s); break;
                case "Amazon": l = LeerCamel(s); break;
                default: l = LeerFitness(t, s); break;
            }
            if (l == null) return null;
            foreach (var p in l)
            {
                p.tienda = t.tienda;
                p.precio = Math.Round(p.precio, 2);
                if (fitness) Afinar(p, p.cat ?? t.categoria);
                else if (p.cat == null) p.cat = t.categoria;
                if (p.refe <= p.precio) { p.refe = 0; p.tipoRef = null; }
                if (p.cupon >= p.precio) p.cupon = 0;
            }
            if (fitness && l.RemoveAll(p => p.cat == null) > 0 && l.Count == 0) return null;
            return l.Where(p => p.precio > 0 && !string.IsNullOrEmpty(p.nombre)).ToList();
        }

        List<Producto> LeerMediaMarkt(string s)
        {
            var l = new List<Producto>();
            foreach (Match m in Regex.Matches(s, @"<script[^>]*application/ld\+json[^>]*>(.*?)</script>", RegexOptions.Singleline))
            {
                if (!m.Groups[1].Value.Contains("\"ItemList\"")) continue;
                var raiz = (Dictionary<string, object>)json.DeserializeObject(m.Groups[1].Value);
                foreach (Dictionary<string, object> e in (IEnumerable)raiz["itemListElement"])
                {
                    var it = e.ContainsKey("item") ? e["item"] as Dictionary<string, object> : null;
                    if (it == null || !it.ContainsKey("offers") || !it.ContainsKey("url")) continue;
                    var of = it["offers"] as Dictionary<string, object>;
                    if (of == null || !of.ContainsKey("price") || of["price"] == null) continue;
                    string url = (string)it["url"];
                    var mid = Regex.Match(url, @"-(\d+)\.html");
                    if (!mid.Success) continue;
                    string num = mid.Groups[1].Value;
                    var p = new Producto
                    {
                        id = "mm-" + num, url = url,
                        nombre = WebUtility.HtmlDecode((string)it["name"]),
                        precio = Convert.ToDouble(of["price"], Inv)
                    };
                    if (it.ContainsKey("image") && it["image"] is string) p.img = (string)it["image"] + "/fee_325_225_png";
                    var mr = Regex.Match(s, "\"id\":\"Media:es:" + num + "\",\"currency\":.{0,2600}?\"strikePrice\":(?:null|\\{\"__typename\":\"[^\"]*\",\"amount\":([0-9.]+).{0,120}?\"type\":\"([A-Z]+)\")", RegexOptions.Singleline);
                    if (mr.Success && mr.Groups[1].Success)
                    {
                        p.refe = double.Parse(mr.Groups[1].Value, Inv);
                        p.tipoRef = mr.Groups[2].Value == "RRP" ? "PVPR" : "anterior";
                    }
                    var ms = Regex.Match(s, "\"CofrOnlineStatusFeature:Media:es:" + num + "\":\\{.{0,200}?\"isAvailableForDelivery\":(true|false)", RegexOptions.Singleline);
                    p.agotado = ms.Success && ms.Groups[1].Value == "false";
                    var ar = it.ContainsKey("aggregateRating") ? it["aggregateRating"] as Dictionary<string, object> : null;
                    if (ar != null && ar.ContainsKey("ratingValue") && ar.ContainsKey("reviewCount"))
                    {
                        p.val = Convert.ToDouble(ar["ratingValue"], Inv);
                        p.nval = Convert.ToInt32(ar["reviewCount"]);
                        p.fval = "MediaMarkt";
                        p.tval = Ahora();
                    }
                    l.Add(p);
                }
            }
            return l;
        }

        List<Producto> LeerAlternate(string s)
        {
            var l = new List<Producto>();
            foreach (string a in Regex.Split(s, @"(?=<a href=""[^""]+/html/product/\d+""[^>]*productBox)").Skip(1))
            {
                var mu = Regex.Match(a, @"^<a href=""([^""]+/html/product/(\d+))""");
                var mt = Regex.Match(a, @"product-name[^""]*"">(.*?)</div>", RegexOptions.Singleline);
                var mp = Regex.Match(a, @"<span class=""price[^""]*"">\s*€\s*([0-9.,]+)");
                if (!mu.Success || !mt.Success || !mp.Success) continue;
                var mr = Regex.Match(a, @"line-through[^>]*>\s*€?\s*([0-9.,]+)");
                var mi = Regex.Match(a, @"<img src=""([^""]+)""[^>]*productPicture");
                l.Add(new Producto
                {
                    id = "alt-" + mu.Groups[2].Value,
                    url = "https://www.alternate.es" + mu.Groups[1].Value,
                    nombre = Limpiar(Regex.Replace(mt.Groups[1].Value, "<[^>]+>", "")),
                    img = mi.Success ? "https://www.alternate.es" + mi.Groups[1].Value : null,
                    precio = Euros(mp.Groups[1].Value),
                    refe = mr.Success ? Euros(mr.Groups[1].Value) : 0,
                    tipoRef = mr.Success ? "anterior" : null
                });
            }
            return l;
        }

        // Steam mezcla juegos para adultos entre las novedades; aqui no se ensenan.
        static readonly Regex Adultos = new Regex(@"\b(hentai|sex|sexy|nsfw|porn\w*|erotic\w*|lewd)\b", RegexOptions.IgnoreCase);

        List<Producto> LeerSteam(string s)
        {
            var l = new Dictionary<string, Producto>();
            var raiz = (Dictionary<string, object>)json.DeserializeObject(s);
            foreach (var bloque in raiz.Values.OfType<Dictionary<string, object>>())
            {
                if (!bloque.ContainsKey("items")) continue;
                foreach (var it in ((IEnumerable)bloque["items"]).OfType<Dictionary<string, object>>())
                {
                    if (!it.ContainsKey("discounted") || !(it["discounted"] is bool) || !(bool)it["discounted"]) continue;
                    if ((string)it["currency"] != "EUR" || it["original_price"] == null) continue;
                    if (Adultos.IsMatch((string)it["name"])) continue;
                    string tipo = Convert.ToInt32(it["type"]) == 1 ? "sub" : "app";
                    string id = "steam-" + tipo + it["id"];
                    l[id] = new Producto
                    {
                        id = id,
                        url = "https://store.steampowered.com/" + tipo + "/" + it["id"] + "/",
                        nombre = (string)it["name"],
                        img = (string)it["header_image"],
                        precio = Convert.ToDouble(it["final_price"], Inv) / 100,
                        refe = Convert.ToDouble(it["original_price"], Inv) / 100,
                        tipoRef = "anterior"
                    };
                }
            }
            return l.Values.ToList();
        }

        List<Producto> LeerChollometro(string s)
        {
            var l = new List<Producto>();
            bool alguno = false;
            foreach (string a in s.Split(new[] { "<item>" }, StringSplitOptions.None).Skip(1))
            {
                alguno = true;
                string cat = Regex.Match(a, @"<category><!\[CDATA\[(.*?)\]\]>").Groups[1].Value;
                if (!fitness && !Regex.IsMatch(cat, "Electr[oó]nica|Gaming|Inform[aá]tica|Tecnolog|Telefon", RegexOptions.IgnoreCase)) continue;
                var mp = Regex.Match(a, @"price=""([0-9.,]+)\s*€");
                var mu = Regex.Match(a, @"<link>(https://www\.chollometro\.com/[^<?]*-(\d+))");
                if (!mp.Success || !mu.Success) continue;
                string nombre = Limpiar(Regex.Match(a, @"<title><!\[CDATA\[(.*?)\]\]>", RegexOptions.Singleline).Groups[1].Value);
                var mg = Regex.Match(nombre, @"^(-?\d+)\s*[º°]");
                nombre = Regex.Replace(nombre, @"^-?\d+\s*[º°]\s*-\s*", "");
                if (fitness && !FitnessSeguro.IsMatch(nombre)) continue;
                l.Add(new Producto
                {
                    dval = mg.Success ? mg.Groups[1].Value + "°" : null, fval = mg.Success ? "Chollometro" : null, tval = mg.Success ? Ahora() : 0,
                    id = "cho-" + mu.Groups[2].Value,
                    url = mu.Groups[1].Value,
                    nombre = nombre,
                    img = Regex.Match(a, @"media:content[^>]*url=""([^""]+)""").Groups[1].Value.Replace("/re/150x150/", "/re/300x300/"),
                    precio = Euros(mp.Groups[1].Value),
                    cat = (fitness ? ClasificarFitness(nombre) : Clasificar(nombre)) ?? "Otros"
                });
            }
            return alguno && l.Count == 0 ? null : l;
        }

        List<Producto> LeerCamel(string s)
        {
            var l = new List<Producto>();
            bool alguno = false;
            foreach (string a in s.Split(new[] { "<item>" }, StringSplitOptions.None).Skip(1))
            {
                var mt = Regex.Match(a, @"<title>(.*?) - down [\d.,]+% \([\d.,]+€\) to ([\d.,]+)€ from ([\d.,]+)€", RegexOptions.Singleline);
                var mu = Regex.Match(a, @"/product/([A-Z0-9]{10})</link>");
                if (!mt.Success || !mu.Success) continue;
                alguno = true;
                string nombre = Limpiar(mt.Groups[1].Value);
                string cat = !fitness ? Clasificar(nombre) : FitnessSeguro.IsMatch(nombre) ? ClasificarFitness(nombre) ?? "Otros" : null;
                if (cat == null) continue;   // el canal trae de todo; aqui solo interesa lo del tema
                l.Add(new Producto
                {
                    id = "amz-" + mu.Groups[1].Value,
                    url = "https://www.amazon.es/dp/" + mu.Groups[1].Value,
                    nombre = nombre, cat = cat,
                    precio = Euros(mt.Groups[2].Value),
                    refe = Euros(mt.Groups[3].Value),
                    tipoRef = "anterior"
                });
            }
            return alguno && l.Count == 0 ? null : l;   // canal correcto pero sin nada del tema ahora mismo
        }

        static readonly string[,] Reglas = {
            { "Gráficas",       @"\b(RTX|GTX|Radeon|GeForce|tarjeta gr[aá]fica)\b(?!.*(port[aá]til|laptop))" },
            { "Portátiles",     @"\b(port[aá]til|laptop|notebook|macbook|chromebook|ultrabook)\b(?!.*(soporte|funda|mochila|cargador))" },
            { "Tablets",        @"\b(tablet|ipad|galaxy tab|kindle|ebook)\b(?!.*funda)" },
            { "Móviles",        @"\b(smartphone|iphone|m[oó]vil|galaxy [sza]\d+|redmi|poco [xfmc]\d|pixel \d|motorola|oneplus|realme)\b(?!.*(funda|protector|soporte|cargador|cable))" },
            { "Relojes",        @"\b(smartwatch|reloj inteligente|apple watch|galaxy watch|garmin|amazfit|pulsera de actividad)\b" },
            { "Televisores",    @"\b(televisor|smart ?tv|oled \d{2}|qled|fire tv|chromecast|google tv|proyector)\b" },
            { "Monitores",      @"\b(monitor)\b(?!.*(beb[eé]|tensi[oó]n))" },
            { "Audio",          @"\b(auriculares?|earbuds|airpods|altavoz|altavoces|barra de sonido|soundbar|micr[oó]fono)\b" },
            { "Almacenamiento", @"\b(ssd|nvme|disco duro|pendrive|microsd|tarjeta sd|nas)\b" },
            { "Memoria RAM",    @"\b(ddr[45]|memoria ram)\b" },
            { "Procesadores",   @"\b(ryzen \d|core i\d|core ultra|procesador)\b" },
            { "Placas base",    @"\b(placa base)\b" },
            { "Periféricos",    @"\b(teclado|rat[oó]n|webcam|alfombrilla|hub usb|docking|impresora|router|repetidor wifi|mesh)\b" },
            { "Consolas",       @"\b(ps5|playstation|xbox|nintendo|switch 2|steam deck|joy-con|dualsense)\b" },
            { "Otros",          @"\b(c[aá]mara ip|c[aá]mara (de )?vigilancia|power ?bank|cargador|usb-?c|gan|enchufe inteligente|alexa|echo dot|drone|dron|dashcam|gopro|robot aspirador|bluetooth|wifi)\b" }
        };

        public static string Clasificar(string nombre)
        {
            for (int i = 0; i < Reglas.GetLength(0); i++)
                if (Regex.IsMatch(nombre, Reglas[i, 1], RegexOptions.IgnoreCase)) return Reglas[i, 0];
            return null;
        }

        public static string Limpiar(string s)
        {
            return Regex.Replace(WebUtility.HtmlDecode(WebUtility.HtmlDecode(s ?? "")), @"\s+", " ").Trim();
        }

        // "1.264,00", "1 264,00" o "1,264.00" -> 1264
        public static double Euros(string s)
        {
            if (string.IsNullOrEmpty(s)) return 0;
            s = Regex.Replace(s, @"[\s\u00a0]+", "").TrimEnd('.', ',');
            int uc = s.LastIndexOf(','), up = s.LastIndexOf('.');
            if (uc >= 0 && up >= 0)
                s = uc > up ? s.Replace(".", "").Replace(',', '.') : s.Replace(",", "");
            else if (uc >= 0)
                s = s.Replace(',', '.');
            else if (Regex.IsMatch(s, @"^[1-9]\d{0,2}(\.\d{3})+$"))
                s = s.Replace(".", "");
            double v;
            return double.TryParse(s, NumberStyles.Number, Inv, out v) ? v : 0;
        }

        // ---------------------------------------------------------------- valoraciones

        // MediaMarkt las trae en su listado. Las de Alternate salen de los listados de su tienda alemana, que usa
        // los mismos codigos de producto y reune muchas mas opiniones; sus fichas sueltas no se piden, porque las
        // rechaza. Las de Steam se miran juego a juego y se dan por buenas durante una semana.
        public void Valoraciones(int maximo)
        {
            if (fitness) { Fichas(maximo); return; }
            long ahora = Ahora(), limite = ahora - horasVisible * 3600L, caduca = ahora - 7 * 86400L;
            if (ahora - bd.listadosNota > 3 * 86400L && !cortadas.Contains("Alternate")) ValorarListados();
            if (cortadas.Contains("Steam")) return;
            List<Producto> cola;
            lock (candado)
                cola = bd.productos.Where(p => p.tienda == "Steam" && p.visto >= limite && p.tval < caduca && !p.id.StartsWith("steam-sub"))
                    .OrderBy(p => p.tval).Take(maximo).ToList();
            if (ValorarJuegos(cola) > 0) Guardar(true);
        }

        void ValorarListados()
        {
            int vistos = 0, con = 0, leidos = 0;
            foreach (string url in listadosNota)
            {
                Thread.Sleep(3000);
                try
                {
                    string final, s = Descargar(url, 25, out final);
                    leidos++;
                    lock (candado)
                        foreach (string a in Regex.Split(s, @"(?=<a href=""[^""]+/html/product/\d+""[^>]*productBox)").Skip(1))
                        {
                            Producto p;
                            if (!indice.TryGetValue("alt-" + Regex.Match(a, @"/html/product/(\d+)""").Groups[1].Value, out p)) continue;
                            vistos++;
                            var m = Regex.Match(a, @"([\d.]+) Sterne bei ([\d.]+) Bewertung");
                            int n = m.Success ? int.Parse(m.Groups[2].Value.Replace(".", "")) : 0;
                            if (n == 0 && p.nval > 0) continue;   // no borrar una nota buena
                            p.val = n > 0 ? double.Parse(m.Groups[1].Value, Inv) : 0;
                            p.nval = n;
                            p.fval = n > 0 ? "Alternate (Alemania)" : null;
                            p.tval = Ahora();
                            if (n > 0) con++;
                        }
                }
                catch (Exception e)
                {
                    Registrar("AVISO valoraciones: " + url + " -> " + e.Message);
                    var we = e as WebException;
                    int codigo = 0;
                    using (var hr = we == null ? null : we.Response as HttpWebResponse)
                        if (hr != null) codigo = (int)hr.StatusCode;
                    if (codigo == 429 || codigo == 403) break;
                }
            }
            if (leidos == listadosNota.Count) bd.listadosNota = Ahora();
            if (vistos > 0) Guardar(true);
            Registrar("Valoraciones en listados de Alternate: " + vistos + " productos, " + con + " con opiniones");
        }

        int ValorarJuegos(List<Producto> cola)
        {
            int hechos = 0, con = 0, fallos = 0;
            foreach (var p in cola)
            {
                Thread.Sleep(pausaMs);
                try
                {
                    ValorarSteam(p);
                    p.tval = Ahora();
                    hechos++;
                    fallos = 0;
                    if (p.val > 0) con++;
                }
                catch (Exception e)
                {
                    var we = e as WebException;
                    int codigo = 0;
                    using (var hr = we == null ? null : we.Response as HttpWebResponse)
                        if (hr != null) codigo = (int)hr.StatusCode;
                    if (codigo == 404) { p.tval = Ahora(); continue; }
                    Registrar("AVISO valoracion " + p.id + ": " + e.Message);
                    if (++fallos >= 3 || codigo == 429 || codigo == 403) break;
                }
            }
            if (cola.Count > 0) Registrar("Valoraciones Steam: " + hechos + " fichas miradas, " + con + " con opiniones");
            return hechos;
        }

        // El total de resenas en espanol que ensena la ficha. False si Steam no da puntuacion (tiene muy pocas o pide la edad).
        public static bool LeerNotaSteam(Producto p, string html)
        {
            foreach (Match m in Regex.Matches(html, "data-tooltip-html=\"El (\\d+)\\s*% de las ([\\d.,]+)\\s+reseñas([^\"]*)\""))
            {
                if (m.Groups[3].Value.Contains("ltimos")) continue;   // solo el total, no el ultimo mes
                p.val = int.Parse(m.Groups[1].Value) / 20.0;
                p.nval = int.Parse(Regex.Replace(m.Groups[2].Value, "[.,]", ""));
                p.dval = m.Groups[1].Value + " % positivas";
                p.fval = "Steam";
                return true;
            }
            return false;
        }

        // La direccion appreviews de Steam reenvia a la portada (25/12/2026), asi que se lee la ficha.
        void ValorarSteam(Producto p)
        {
            string final, num = p.id.Substring("steam-app".Length);
            string s = Descargar("https://store.steampowered.com/app/" + num + "/?l=spanish", 25, out final);
            if (LeerNotaSteam(p, s) || p.nval > 0) return;   // si hoy no se ve, se queda la que ya tenia
            // Los juegos para adultos piden la edad antes de ensenar la ficha: para ellos, la nota de Metacritic.
            Thread.Sleep(pausaMs);
            s = Descargar("https://store.steampowered.com/api/appdetails?appids=" + num + "&filters=metacritic", 25, out final);
            var mc = Regex.Match(s, "\"score\":(\\d+)");
            if (!mc.Success) return;
            p.val = int.Parse(mc.Groups[1].Value) / 20.0;
            p.nval = 0;
            p.dval = mc.Groups[1].Value + "/100";
            p.fval = "Metacritic";
        }

        // ---------------------------------------------------------------- pasado: Wayback Machine

        bool DebeParar(DateTime fin)
        {
            return DateTime.UtcNow >= fin || (!string.IsNullOrEmpty(ArchivoParar) && File.Exists(ArchivoParar));
        }

        bool DormirHasta(int ms, DateTime fin)
        {
            var hasta = DateTime.UtcNow.AddMilliseconds(ms);
            while (DateTime.UtcNow < hasta)
            {
                if (DebeParar(fin)) return false;
                int paso = (int)Math.Min(500, Math.Max(1, (hasta - DateTime.UtcNow).TotalMilliseconds));
                Thread.Sleep(paso);
            }
            return !DebeParar(fin);
        }

        static bool TienePasado(Producto p)
        {
            return p.tienda == "MediaMarkt" || p.tienda == "Alternate" || p.tienda == "Zumub" || FichaUnica.Contains(p.tienda)
                || ((p.tienda == "MyProtein" || p.tienda == "Myvitamins") && !string.IsNullOrEmpty(p.skus));
        }

        double PrecioDeFicha(Producto p, string s)
        {
            if (fitness) return PrecioAntiguoFitness(p, s);
            Match m;
            if (p.tienda == "MediaMarkt")
            {
                string num = p.id.Substring(3);
                m = Regex.Match(s, "\"@type\":\"Product\",\"sku\":\"" + num + "\".{0,6000}?\"offers\":\\{[^{}]*?\"price\":\"?([0-9.]+)", RegexOptions.Singleline);
                if (!m.Success) m = Regex.Match(s, "\"id\":\"Media:es:" + num + "\",\"currency\":.{0,700}?\"price\":\\{\"__typename\":\"[^\"]*\",\"amount\":([0-9.]+)", RegexOptions.Singleline);
            }
            else m = Regex.Match(s, "\"offers\":\\s*\\{[^{}]*?\"price\":\\s*\"?([0-9.]+)", RegexOptions.Singleline);
            double v;
            return m.Success && double.TryParse(m.Groups[1].Value, NumberStyles.Number, Inv, out v) ? v : 0;
        }

        // Archive.org corta si se le pide deprisa: como mucho dos a la vez, y si se queja se espera.
        string DescargarArchivo(string url, DateTime fin, out string final)
        {
            for (int intento = 0; ; intento++)
            {
                if (!DormirHasta(600, fin)) throw new OperationCanceledException();
                int timeout = (int)Math.Max(8, Math.Min(40, (fin - DateTime.UtcNow).TotalSeconds));
                if (timeout <= 8 && DateTime.UtcNow.AddSeconds(8) >= fin) throw new OperationCanceledException();
                try
                {
                    return Descargar(url, timeout, out final);
                }
                catch (WebException e)
                {
                    int codigo = 0;
                    using (var r = e.Response as HttpWebResponse)
                        if (r != null) codigo = (int)r.StatusCode;
                    if (codigo == 404 || codigo == 403) throw;
                    if (intento >= 2) throw;
                    int esperaMs = 20000 * (intento + 1);
                    if (DateTime.UtcNow.AddMilliseconds(esperaMs + 10000) >= fin) throw new OperationCanceledException();
                    if (!DormirHasta(esperaMs, fin)) throw new OperationCanceledException();
                }
            }
        }

        public void RellenarPasado(double minutos)
        {
            var fin = DateTime.UtcNow.AddMinutes(minutos);
            long limite = Ahora() - horasVisible * 3600L;
            // Los primeros de cada listado (lo que mas vende la tienda), turnando categorias.
            var cola = bd.productos
                .Where(p => !p.archivado && p.visto >= limite && TienePasado(p))
                .GroupBy(p => p.tienda + p.cat)
                .SelectMany(g => g.Select((p, i) => new { p, i }))
                .OrderBy(x => x.p.intentos).ThenBy(x => x.i).Select(x => x.p).ToList();
            if (cola.Count == 0 || DebeParar(fin)) return;
            Registrar("Historico: " + cola.Count + " productos en cola, " + minutos.ToString("0", Inv) + " min de margen");

            int descartados = 0;
            if (fitness)
            {
                descartados = DescartarSinCopia(cola, fin);
                if (descartados > 0)
                {
                    GuardarSeguroSinInterrumpir(true);
                    cola.RemoveAll(p => p.archivado);
                }
            }

            int hechos = 0, puntos = 0, fallos = 0, pendientes = 0;
            bool huboPuntos = false;
            var ultimoGuardado = DateTime.UtcNow;
            try
            {
                foreach (var p in cola)
                {
                    if (DebeParar(fin) || fallos >= 4) break;
                    try
                    {
                        int n = PasadoDe(p, fin);
                        puntos += n;
                        p.archivado = true;
                        fallos = 0;
                        hechos++;
                        pendientes++;
                        if (n > 0) huboPuntos = true;
                    }
                    catch (OperationCanceledException) { break; }
                    catch (AggregateException ae)
                    {
                        if (ae.Flatten().InnerExceptions.All(ex => ex is OperationCanceledException)) break;
                        fallos++;
                        pendientes++;
                        if (++p.intentos >= 3) p.archivado = true;   // no va a haber manera: que no ocupe la cola para siempre
                        Registrar("AVISO historico " + p.id + ": " + ae.GetBaseException().Message);
                        continue;
                    }
                    catch (Exception e)
                    {
                        fallos++;
                        pendientes++;
                        if (++p.intentos >= 3) p.archivado = true;   // no va a haber manera: que no ocupe la cola para siempre
                        Registrar("AVISO historico " + p.id + ": " + e.GetBaseException().Message);
                        continue;
                    }

                    if (pendientes >= 20 || (DateTime.UtcNow - ultimoGuardado).TotalMinutes >= 2)
                    {
                        GuardarSeguroSinInterrumpir(huboPuntos);
                        pendientes = 0;
                        huboPuntos = false;
                        ultimoGuardado = DateTime.UtcNow;
                    }
                }
            }
            finally
            {
                if (pendientes > 0 || huboPuntos) GuardarSeguroSinInterrumpir(true);
            }
            Registrar("Historico: " + hechos + " productos revisados, " + puntos + " precios antiguos recuperados");
        }

        void GuardarSeguroSinInterrumpir(bool publicar)
        {
            try { Guardar(publicar); }
            catch (Exception e) { Registrar("AVISO guardado: " + e.GetBaseException().Message); }
        }

        static string Clave(string url)
        {
            string s = Regex.Replace(url, @"^https?://(www\.)?|[?#].*$", "");
            return Uri.UnescapeDataString(Regex.Replace(s, @":\d+(?=/)", "")).TrimEnd('/').ToLowerInvariant();
        }

        // Una sola consulta por tienda dice que fichas tienen alguna copia; las demas no hace falta preguntarlas una a una.
        int DescartarSinCopia(List<Producto> cola, DateTime fin)
        {
            int sin = 0;
            const int tope = 60000;
            foreach (var g in cola.GroupBy(p => p.tienda).Where(g => g.Count() >= 15).ToList())
            {
                long pedida;
                if (bd.copiasDe.TryGetValue(g.Key, out pedida) && Ahora() - pedida < 7 * 86400L) continue;
                if (DebeParar(fin) || DateTime.UtcNow.AddMinutes(1.5) >= fin) break;
                var urls = g.Select(p => p.url).ToList();
                string comun = urls[0];
                foreach (string u in urls) while (!u.StartsWith(comun, StringComparison.Ordinal)) comun = comun.Substring(0, comun.Length - 1);
                comun = comun.Substring(0, comun.LastIndexOf('/') + 1);
                if (comun.Length < 12) continue;
                try
                {
                    if (!DormirHasta(4000, fin)) break;
                    string urlCdx = "https://web.archive.org/cdx/search/cdx?matchType=prefix&collapse=urlkey&filter=statuscode:200&fl=original&limit=" + tope + "&from="
                        + DateTime.UtcNow.AddYears(-2).ToString("yyyyMMdd") + "&url=" + Uri.EscapeDataString(comun);
                    string final, s = null;
                    for (int intento = 0; intento < 2; intento++)
                    {
                        try { s = Descargar(urlCdx, 75, out final); break; }
                        catch (WebException we)
                        {
                            int codigo = 0;
                            using (var hr = we.Response as HttpWebResponse)
                                if (hr != null) codigo = (int)hr.StatusCode;
                            if (intento == 0 && (codigo == 503 || codigo == 429) && DormirHasta(15000, fin)) continue;
                            throw;
                        }
                    }
                    if (s == null) continue;
                    var filas = s.Split('\n').Select(x => x.Trim()).Where(x => x.StartsWith("http")).ToList();
                    if (filas.Count == 0 || filas.Count >= tope || s.Contains("<html")) continue;   // incompleto: no se marca en copiasDe
                    bd.copiasDe[g.Key] = Ahora();
                    var con = new HashSet<string>(filas.Select(Clave));
                    int antes = sin;
                    foreach (var p in g) if (!con.Contains(Clave(p.url))) { p.archivado = true; sin++; }
                    Registrar("Historico: " + g.Key + ", " + (g.Count() - sin + antes) + " de " + g.Count() + " productos tienen copias antiguas");
                }
                catch (Exception e) { Registrar("Historico: sin lista de copias de " + g.Key + " (" + e.GetBaseException().Message + "); se reintentara en la proxima pasada"); }
            }
            return sin;
        }

        int PasadoDe(Producto p, DateTime fin)
        {
            if (DebeParar(fin)) throw new OperationCanceledException();
            string final, ficha = new Uri(p.url).GetLeftPart(UriPartial.Query);
            string desde = DateTime.UtcNow.AddYears(-2).ToString("yyyyMMdd");
            string cdx = DescargarArchivo("https://web.archive.org/cdx/search/cdx?filter=statuscode:200&fl=timestamp&collapse=timestamp:7&limit=200&from="
                + desde + "&url=" + Uri.EscapeDataString(ficha), fin, out final);
            var marcas = cdx.Split('\n').Select(x => x.Trim()).Where(x => Regex.IsMatch(x, @"^\d{14}$")).ToList();

            const int max = 6;   // repartidas entre la primera y la ultima copia
            if (marcas.Count > max)
                marcas = Enumerable.Range(0, max).Select(i => marcas[(int)Math.Round(i * (marcas.Count - 1) / (double)(max - 1))]).Distinct().ToList();

            int caidas = 0;
            var nuevos = new List<Punto>();
            Parallel.ForEach(marcas, new ParallelOptions { MaxDegreeOfParallelism = 2 }, ts =>
            {
                if (DebeParar(fin)) throw new OperationCanceledException();
                string cuerpo, final2;
                try { cuerpo = DescargarArchivo("https://web.archive.org/web/" + ts + "id_/" + ficha, fin, out final2); }
                catch (WebException e)
                {
                    int codigo = 0;
                    using (var hr = e.Response as HttpWebResponse)
                        if (hr != null) codigo = (int)hr.StatusCode;
                    if (codigo == 0 || codigo == 429) throw;
                    if (codigo >= 500) Interlocked.Increment(ref caidas);
                    return;   // esa copia esta rota; las demas pueden valer
                }
                double v = PrecioDeFicha(p, cuerpo);
                if (v <= 0) return;
                if (v > p.precio * 5 || v < p.precio / 5)
                {
                    Registrar("Historico " + p.id + ": descarto " + v.ToString(Inv) + " de " + ts + " (actual " + p.precio.ToString(Inv) + ")");
                    return;
                }
                var real = Regex.Match(final2, @"/web/(\d{14})");
                var f = DateTime.ParseExact(real.Success ? real.Groups[1].Value : ts, "yyyyMMddHHmmss", Inv, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal);
                lock (nuevos) nuevos.Add(new Punto { t = new DateTimeOffset(f).ToUnixTimeSeconds(), p = v });
            });
            // Si no ha servido ninguna porque archive.org fallaba, el producto sigue pendiente.
            if (nuevos.Count == 0 && caidas > 0) throw new Exception("archive.org no ha servido ninguna de sus copias");
            p.w = nuevos.GroupBy(x => x.t).Select(g => g.First()).OrderBy(x => x.t).ToList();
            return p.w.Count;
        }

        // ---------------------------------------------------------------- avisos de productos vigilados

        // Lee datos\vigilados.json (exportado desde la web o editado a mano: { "id": precioObjetivo })
        // y devuelve los avisos nuevos para mostrar notificaciones nativas en Windows.
        public List<string> ComprobarAvisos()
        {
            var avisos = new List<string>();
            string ruta = Path.Combine(dirDatos, "vigilados.json");
            if (!File.Exists(ruta)) return avisos;
            Dictionary<string, object> vig;
            try { vig = json.DeserializeObject(File.ReadAllText(ruta, Encoding.UTF8)) as Dictionary<string, object>; }
            catch (Exception e) { Registrar("AVISO vigilados.json: " + e.Message); return avisos; }
            if (vig == null) return avisos;

            long limite = bd.generado - horasVisible * 3600L;
            bool cambio = false;
            foreach (string id in bd.notificados.Keys.Where(k => !vig.ContainsKey(k)).ToList()) { bd.notificados.Remove(id); cambio = true; }
            foreach (var kv in vig)
            {
                Producto p;
                if (!indice.TryGetValue(kv.Key, out p) || p.visto < limite || p.agotado) continue;
                double objetivo = 0;
                try { objetivo = Convert.ToDouble(kv.Value, Inv); } catch (Exception) { continue; }

                double actual = p.cupon > 0 && p.cupon < p.precio ? p.cupon : p.precio;
                bool cumple = false;
                string motivo = null;
                if (objetivo > 0)
                {
                    if (actual <= objetivo + 0.004)
                    {
                        cumple = true;
                        motivo = "baja a " + actual.ToString("0.00", Inv) + " EUR (objetivo " + objetivo.ToString("0.00", Inv) + " EUR)";
                    }
                }
                else
                {
                    // Objetivo 0 = avisar en minimo historico con al menos 2 precios registrados.
                    var todos = p.w.Concat(p.h).Select(x => x.p).ToList();
                    if (todos.Count >= 2 && actual <= todos.Min() + 0.004 && todos.Max() > todos.Min() * 1.02)
                    {
                        cumple = true;
                        motivo = "en minimo historico: " + actual.ToString("0.00", Inv) + " EUR";
                    }
                }
                // Al dejar de cumplirse se olvida el aviso: si vuelve a bajar, se avisa otra vez.
                if (!cumple) { if (bd.notificados.Remove(p.id)) cambio = true; continue; }
                double ya;
                if (bd.notificados.TryGetValue(p.id, out ya) && actual >= ya - 0.004) continue;
                bd.notificados[p.id] = actual;
                cambio = true;
                avisos.Add(p.tienda + " | " + p.nombre + " — " + motivo);
            }
            if (cambio) GuardarSeguroSinInterrumpir(false);
            return avisos;
        }

        // ---------------------------------------------------------------- salida para la web

        void Publicar()
        {
            long limite = bd.generado - horasVisible * 3600L;
            long publicado = Ahora();
            Func<List<Punto>, object> plano = l => l.Select(x => new object[] { x.t, Math.Round(x.p, 2) }).ToArray();
            var visibles = bd.productos.Where(p => p.visto >= limite && !(p.tienda == "Steam" && Adultos.IsMatch(p.nombre))).ToList();
            // Un precio por kilo disparatado casi siempre es un tamano mal puesto por la tienda (el peso de una barrita
            // con el precio de la caja): mejor no ensenarlo.
            var raros = new HashSet<Producto>();
            foreach (var p in visibles)
                if (p.cant > 0 && (p.cat == "Accesorios" || p.cat == "Packs")) raros.Add(p);
            foreach (var g in visibles.Where(p => p.cant > 0 && !raros.Contains(p)).GroupBy(p => p.cat + p.um).Where(g => g.Count() >= 8))
            {
                var o = g.Select(p => p.precio / p.cant).OrderBy(x => x).ToList();
                double normal = o[o.Count / 2];
                foreach (var p in g) if (p.precio / p.cant > normal * 4.5 || p.precio / p.cant < normal / 6) raros.Add(p);
            }
            var salida = new Dictionary<string, object> {
                { "generado", bd.generado },
                { "publicado", publicado },
                { "cadaMinutos", minutosEntrePasadas },
                { "tiendas", bd.tiendas },
                { "porRevisar", visibles.Count(p => !p.archivado && TienePasado(p)) },
                { "productos", visibles.Select(p => new Dictionary<string, object> {
                    { "id", p.id }, { "tienda", p.tienda }, { "nombre", p.nombre }, { "url", p.url }, { "img", p.img },
                    { "cat", p.cat }, { "precio", Math.Round(p.precio, 2) }, { "refe", Math.Round(p.refe, 2) }, { "tipoRef", p.tipoRef },
                    { "agotado", p.agotado }, { "val", Math.Round(p.val, 2) }, { "nval", p.nval }, { "fval", p.fval }, { "dval", p.dval }, { "cant", raros.Contains(p) ? 0 : Math.Round(p.cant, 4) }, { "um", raros.Contains(p) ? null : p.um }, { "cupon", p.cupon }, { "visto", p.visto }, { "h", plano(p.h) }, { "w", plano(p.w) }
                }).ToList() }
            };
            EscribirSeguro(Path.Combine(dirDatos, "ofertas.js"), "window.recibirOfertas(" + json.Serialize(salida) + ");", false);
            EscribirSeguro(Path.Combine(dirDatos, "estado.js"), "window.recibirEstado(" + publicado + "," + bd.generado + ");", false);
        }
    }
}
