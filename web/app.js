// Pinta los precios que deja el motor y comprueba novedades cada minuto. Funciona abriendo el HTML con doble clic.
// Lo que cambia de una pagina a otra (datos, precio por kilo) va en los data- del <body>; el aspecto de fitness, en fitness.css.
{
  const PAG = { datos: 'datos/ofertas.js', memoria: 'ofertones', ...document.body.dataset };
  PAG.estado = PAG.datos.replace(/[^/]+$/, 'estado.js');
  const KILO = 'kilo' in PAG;
  const $ = id => document.getElementById(id);
  const DIA = 86400, SEMANA = 7 * DIA, TANDA = 48;
  const VACIO = { texto: '', tienda: '', cat: '', sub: '', orden: 'mejor', min: false, stock: false, cupon: false, vig: false, nota: 0, max: 0 };
  const quieto = matchMedia('(prefers-reduced-motion: reduce)').matches;
  let datos = null, lista = [], mostradas = TANDA, mediaCat = {}, normalUd = {}, primera = true;
  let fichaAbierta = '', pendienteId = '', ultimaComprobacion = 0, debTimer = 0;
  const filtro = { ...VACIO };
  let vigilados = {};

  try { vigilados = JSON.parse(localStorage.getItem(PAG.memoria + '-vig') || '{}') || {}; } catch { vigilados = {}; }

  // ---------------------------------------------------------------- formatos
  const esc = s => String(s ?? '').replace(/[&<>"']/g, c => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' }[c]));
  const enlace = u => /^https:\/\//.test(u || '') ? esc(u) : '#';
  const nf = (n, d) => n.toLocaleString('es-ES', { minimumFractionDigits: d, maximumFractionDigits: d, useGrouping: 'always' });
  const euros = n => nf(n, Math.abs(n - Math.round(n)) < 0.005 ? 0 : 2) + ' €';
  const pct = x => nf(Math.round(x * 100), 0) + ' %';
  const etiqueta = n => `<span class="precio">${euros(n).slice(0, -2)}<i> €</i></span>`;
  const f = (t, o) => new Date(t * 1000).toLocaleString('es-ES', o);
  const fecha = t => f(t, { day: 'numeric', month: 'short', year: 'numeric' });
  const fechaHora = t => f(t, { day: 'numeric', month: 'short', year: 'numeric', hour: '2-digit', minute: '2-digit' });
  const mesAno = t => f(t, { month: 'long', year: 'numeric' });
  const cuando = t => new Date(t * 1000).toDateString() === new Date().toDateString() ? f(t, { hour: '2-digit', minute: '2-digit' }) : f(t, { day: 'numeric', month: 'short' });
  const hace = t => {
    const m = Math.max(0, Math.round((Date.now() / 1000 - t) / 60));
    if (m < 1) return 'hace un momento';
    if (m < 60) return `hace ${m} min`;
    const h = Math.round(m / 60);
    return h < 48 ? `hace ${h} h` : `hace ${Math.round(h / 24)} días`;
  };
  const mediana = v => { const o = [...v].sort((a, b) => a - b), k = o.length >> 1; return o.length % 2 ? o[k] : (o[k - 1] + o[k]) / 2; };
  // El precio por kilo solo se compara entre cosas parecidas: un aislado con otros aislados, una crema de cacahuete con otras.
  // Cada fila: categoria, que nombres entran (el primero que encaja manda) y como se llama ese grupo.
  const GRUPOS = [
    ['Proteína en polvo', /vegan|vegetal|guisante|soja|arroz/i, 'proteína vegetal'], ['Proteína en polvo', /case[ií]n/i, 'caseína'], ['Proteína en polvo', /beef|vacuno|ternera|huevo|egg/i, 'proteína de carne o huevo'],
    ['Proteína en polvo', /isolat|aislad|\biso|hydro|hidroliz|clear/i, 'proteína aislada'], ['Proteína en polvo', /whey|suero|prote/i, 'proteína de suero'],
    ['Creatina', /^(?!.*(barrita|gomi|gummi|dextros|carbo)).*(creapure|creavitalis)/i, 'creatina con sello de pureza'], ['Creatina', /^(?!.*(barrita|gomi|gummi|colágeno|dextros)).*creatin/i, 'creatina'],
    ['Barritas', /prote|crunch|carb killa|zero|low sugar/i, 'barritas proteicas'], ['Barritas', /./, 'otras barritas'],
    ['Salsas cero', /./, 'salsas cero'], ['Cremas para untar', /cacahuete|peanut/i, 'crema de cacahuete'], ['Avena y harinas', /avena|oat/i, 'avena'],
    ['Gainers y carbohidratos', /gainer|ganador|mass\b|masa/i, 'gainers'], ['Gainers y carbohidratos', /amilopect|amylopect|c[iy]clo ?dex|cyclic|cluster|palatinos/i, 'ciclodextrina y amilopectina'], ['Gainers y carbohidratos', /maltodex|dextros/i, 'dextrosa y maltodextrina']
  ];
  const familia = p => p.cant > 0 && p.um !== 'ud' && (GRUPOS.find(([c, r]) => c === p.cat && r.test(p.nombre)) || [])[2] || '';
  const UNIDAD = { kg: 'kilo', l: 'litro', ud: 'unidad' };
  const POR = { kg: '€/kg', l: '€/l', ud: '€/ud' };
  const precioEf = p => (filtro.cupon && p.cupon > 0 && p.cupon < p.precio) ? p.cupon : p.precio;
  const puEf = p => p.cant > 0 ? precioEf(p) / p.cant : 0;
  const porUd = (p, v = p.pu) => `${nf(v, 2)} ${POR[p.um]}`;
  const cantidad = p => p.um === 'ud' ? `${nf(p.cant, 0)} uds` : p.cant < 1 ? `${nf(p.cant * 1000, 0)} ${p.um === 'kg' ? 'g' : 'ml'}` : `${nf(p.cant, p.cant % 1 ? 2 : 0)} ${p.um}`;
  const norm = s => s.toLowerCase().normalize('NFD').replace(/[\u0300-\u036f]/g, '');

  // ---------------------------------------------------------------- estado URL + memoria
  function leerEstadoInicial() {
    const raw = location.hash.replace(/^#/, '');
    if (raw) {
      const sp = new URLSearchParams(raw);
      pendienteId = sp.get('id') || '';
      const tieneFiltros = ['q', 'tienda', 'cat', 'sub', 'orden', 'min', 'stock', 'cupon', 'vig', 'nota', 'max'].some(k => sp.has(k));
      if (tieneFiltros) {
        Object.assign(filtro, VACIO, {
          texto: sp.get('q') || '',
          tienda: sp.get('tienda') || '',
          cat: sp.get('cat') || '',
          sub: sp.get('sub') || '',
          orden: sp.get('orden') || 'mejor',
          min: sp.get('min') === '1',
          stock: sp.get('stock') === '1',
          cupon: KILO && sp.get('cupon') === '1',
          vig: sp.get('vig') === '1',
          nota: Math.min(5, Math.max(0, parseFloat(sp.get('nota') || '0') || 0)),
          max: Math.max(0, parseFloat(sp.get('max') || '0') || 0)
        });
        return;
      }
    }
    try { Object.assign(filtro, VACIO, JSON.parse(localStorage.getItem(PAG.memoria) || '{}')); } catch { /* sin memoria */ }
    if (!KILO) { filtro.cupon = false; filtro.sub = ''; if (filtro.orden === 'kilo') filtro.orden = 'mejor'; }
  }

  function escribirHash() {
    const sp = new URLSearchParams();
    if (filtro.texto.trim()) sp.set('q', filtro.texto.trim());
    if (filtro.tienda) sp.set('tienda', filtro.tienda);
    if (filtro.cat) sp.set('cat', filtro.cat);
    if (filtro.sub) sp.set('sub', filtro.sub);
    if (filtro.orden && filtro.orden !== 'mejor') sp.set('orden', filtro.orden);
    if (filtro.min) sp.set('min', '1');
    if (filtro.stock) sp.set('stock', '1');
    if (KILO && filtro.cupon) sp.set('cupon', '1');
    if (filtro.vig) sp.set('vig', '1');
    if (filtro.nota) sp.set('nota', String(filtro.nota));
    if (filtro.max) sp.set('max', String(filtro.max));
    if (fichaAbierta) sp.set('id', fichaAbierta);
    const qs = sp.toString();
    try { history.replaceState(null, '', qs ? '#' + qs : location.pathname + location.search); } catch { /* file:// restringido */ }
  }

  function guardarVigilados() {
    try { localStorage.setItem(PAG.memoria + '-vig', JSON.stringify(vigilados)); } catch { /* sin memoria */ }
    actualizarConteoVigilados();
  }

  function actualizarConteoVigilados() {
    const n = Object.keys(vigilados).length;
    if ($('n-vig')) $('n-vig').textContent = n ? `(${n})` : '';
    if ($('exp-vig')) $('exp-vig').hidden = !n;
  }

  function cumpleObjetivo(p) {
    if (!Object.prototype.hasOwnProperty.call(vigilados, p.id) || p.agotado) return false;
    const obj = vigilados[p.id];
    const actual = p.cupon > 0 && p.cupon < p.precio ? p.cupon : p.precio;
    return obj > 0 ? actual <= obj + 0.004 : p.nivel === 'minimo';
  }

  // ---------------------------------------------------------------- lectura de cada producto
  function analizar(p) {
    const obs = p.h.map(([t, v]) => ({ t, v, copia: false, fin: false }));
    if (!obs.length || obs[obs.length - 1].t < p.visto) obs.push({ t: p.visto, v: p.precio, copia: false, fin: true });
    obs.sort((a, b) => a.t - b.t);
    const pts = [...p.w.map(([t, v]) => ({ t, v, copia: true })), ...obs];
    pts.sort((a, b) => a.t - b.t);

    const min = pts.reduce((a, b) => b.v < a.v ? b : a), max = pts.reduce((a, b) => b.v > a.v ? b : a);
    const dias = (pts[pts.length - 1].t - pts[0].t) / DIA;

    // Un precio por semana: en el seguimiento propio se propaga el precio vigente entre cambios continuos,
    // para que no haga falta guardar puntos diarios repetidos en historico.json.
    const semanas = new Map();
    for (const [t, v] of p.w) semanas.set(Math.floor(t / SEMANA), v);
    for (let i = 0; i < obs.length; i++) {
      const a = obs[i], b = obs[i + 1];
      const w0 = Math.floor(a.t / SEMANA);
      semanas.set(w0, a.v);
      if (b) {
        const continuo = b.fin || Math.abs(b.v - a.v) > 0.004 || (b.t - a.t) < SEMANA;
        if (continuo) {
          const w1 = Math.floor(b.t / SEMANA);
          for (let w = w0 + 1; w < w1; w++) semanas.set(w, a.v);
        }
      }
    }
    const habitual = mediana([...semanas.values()]);
    const fiable = dias >= 21 && semanas.size >= 3;
    const dto = p.refe > p.precio ? (p.refe - p.precio) / p.refe : 0;
    const ahorro = fiable ? (habitual - p.precio) / habitual : 0;
    const inflado = fiable && dto >= 0.1 && ahorro < 0.02;
    // Precio por kilo frente a lo normal en su categoria. Si sale baratisimo suele ser que el tamano esta mal: no puntua.
    const fam = familia(p), pu = p.cant > 0 ? p.precio / p.cant : 0, normal = fam ? normalUd[fam + p.um] || 0 : 0;
    const rel = normal ? 1 - pu / normal : 0, valor = rel > 0.75 ? 0 : Math.max(-0.5, rel);

    let nivel, sello;
    if (!fiable) { nivel = 'nuevo'; sello = 'poco histórico'; }
    else if (p.precio <= min.v * 1.001 && max.v > min.v * 1.02) { nivel = 'minimo'; sello = 'mínimo histórico'; }
    else if (max.v <= min.v * 1.02) { nivel = 'normal'; sello = 'precio estable'; }
    else if (p.precio <= min.v * 1.05) { nivel = 'cerca'; sello = 'casi en mínimo'; }
    else if (p.precio >= habitual * 1.05) { nivel = 'caro'; sello = 'más caro'; }
    else if (ahorro >= 0.05) { nivel = 'normal'; sello = `−${pct(ahorro)} real`; }
    else { nivel = 'normal'; sello = 'lo de siempre'; }
    const chollo = nivel === 'nuevo' && valor >= 0.2;
    if (chollo) sello = `−${pct(valor)} ${POR[p.um]}`;
    if (p.agotado) sello = 'agotado';

    // Si su tienda lleva tiempo sin responder, ese precio ya no es seguro: baja en el ranking y se avisa en la tarjeta.
    const viejo = datos.generado - p.visto > Math.max(datos.cadaMinutos * 120, 6 * 3600);
    // Con pocas opiniones la nota se acerca a la media (4,3): un 5 de una sola persona no gana a un 4,8 de mil.
    const n = p.nval || (p.val ? 30 : 0), pond = p.val ? (n * p.val + 12 * 4.3) / (n + 12) : 0;
    const base = { minimo: 100, cerca: 60, nuevo: 0, normal: 15, caro: -20 }[nivel];
    const puntos = base + ahorro * 120 + (nivel === 'minimo' ? Math.min(15, dias / 30) : 0) + (nivel === 'nuevo' ? Math.min(dto, 0.6) * (KILO ? 8 : p.cat === 'Juegos' ? 25 : 55) + Math.min(valor, 0.65) * 90 : inflado ? 0 : dto * 15)
      + (nivel === 'nuevo' ? 0 : Math.min(valor, 0.45) * 40) + (pond ? Math.max(-30, Math.min(12, (pond - 4.3) * 30)) : 0) - (p.agotado ? 300 : 0) - (viejo ? 80 : 0) - (KILO && /\bsample\b|\bmuestra\b/i.test(p.nombre) ? 40 : 0);

    // Solo bajadas reales entre observaciones propias (nunca saltos desde una copia antigua de Wayback Machine).
    let cambio = 0, de = 0;
    for (let i = 1; i < obs.length; i++) if (Math.abs(obs[i].v - obs[i - 1].v) > 0.004) { cambio = obs[i].t; de = obs[i - 1].v; }
    return { ...p, pts, min, max, habitual, fiable, dto, ahorro, inflado, nivel, sello, chollo, fam, pu, normal, valor, viejo, puntos, pond, cambio, de, buscar: norm(p.nombre + ' ' + p.cat + ' ' + p.tienda + ' ' + fam) };
  }

  function explicar(p) {
    const desde = mesAno(p.pts[0].t);
    let s;
    if (p.nivel === 'minimo') s = `Nunca lo hemos visto más barato desde ${desde}. Lo normal es que ronde los ${euros(p.habitual)}.`;
    else if (p.nivel === 'cerca') s = `Solo ${euros(p.precio - p.min.v)} por encima de su mínimo, que fue de ${euros(p.min.v)} el ${fecha(p.min.t)}.`;
    else if (p.nivel === 'caro') s = `Mejor esperar: suele costar unos ${euros(p.habitual)} y ha llegado a bajar a ${euros(p.min.v)}.`;
    else if (p.nivel === 'nuevo') s = `Hay muy pocos precios registrados para saber si es buen momento.`;
    else if (p.max.v <= p.min.v * 1.02) s = `Apenas se ha movido desde ${desde}.`;
    else s = `Suele rondar los ${euros(p.habitual)}. Su mínimo fue de ${euros(p.min.v)} el ${fecha(p.min.t)}.`;
    if (p.inflado) s += ` La tienda anuncia un ${pct(p.dto)} de descuento, pero este es su precio de siempre.`;
    if (p.normal && p.valor) s += ` Sale a ${porUd(p)}: un ${pct(Math.abs(p.valor))} ${p.valor > 0 ? 'menos' : 'más'} que lo normal en ${p.fam} (${nf(p.normal, 2)} ${POR[p.um]}).`;
    if (p.viejo) s += ` Ojo: este precio es de ${hace(p.visto)} porque la tienda no responde en las últimas pasadas.`;
    return s;
  }

  // ---------------------------------------------------------------- piezas
  const foto = (p, color) => p.img && /^https:\/\//.test(p.img)
    ? `<div class="foto${p.tienda === 'Steam' ? ' arte' : ''}${color ? ' color' : ''}"><img src="${esc(p.img)}" alt="" loading="lazy" data-cat="${esc(p.cat)}"></div>`
    : `<div class="foto sin" aria-hidden="true">${esc(p.cat)}</div>`;
  const tachado = p => p.dto > 0
    ? `<span class="tachado">${p.tipoRef === 'PVPR' ? 'PVPR' : 'antes'} <s>${euros(p.refe)}</s><br><b>−${pct(p.dto)}</b> según la tienda</span>` : '';
  const porKilo = p => {
    const usaCupon = filtro.cupon && p.cupon > 0 && p.cupon < p.precio;
    const lineaKilo = p.pu
      ? `<p class="kilo"><b>${porUd(p, usaCupon ? puEf(p) : p.pu)}</b> ${usaCupon ? 'con cupón · ' : ''}${cantidad(p)}</p>`
      : (KILO ? '<p class="kilo nada">tamaño sin confirmar</p>' : '');
    const lineaCupon = p.cupon ? `<p class="kilo"><b>${euros(p.cupon)}</b> con el cupón de la tienda</p>` : '';
    const lineaViejo = p.viejo ? `<p class="kilo viejo">precio de ${hace(p.visto)} (tienda sin responder)</p>` : '';
    const lineaMeta = cumpleObjetivo(p)
      ? `<p class="kilo meta">★ ${vigilados[p.id] > 0 ? `bajo tu objetivo (${euros(vigilados[p.id])})` : 'vigilado en mínimo histórico'}</p>` : '';
    return lineaKilo + lineaCupon + lineaViejo + lineaMeta;
  };
  const estrellas = v => `<span class="estrellas" style="--lleno:${(v / 5 * 100).toFixed(1)}%" aria-hidden="true">★★★★★</span>`;
  const opiniones = n => `${nf(n, 0)} ${n === 1 ? 'opinión' : 'opiniones'}`;
  // Steam da un porcentaje de votos positivos y Metacritic una nota sobre 100: se ensenan tal cual, sin pasarlas a "x/5".
  const cifra = p => p.dval ? esc(p.dval) : nf(p.val, p.val >= 4.95 && p.val < 5 ? 2 : 1);
  const nota = p => {
    if (p.val) return `<div class="nota">${estrellas(p.val)}<span><b>${cifra(p)}</b>${p.dval ? '' : '/5'}</span><span>(${p.nval ? opiniones(p.nval) : esc(p.fval)})</span></div>`;
    if (p.dval) return `<div class="nota"><span><b>${esc(p.dval)}</b> en ${esc(p.fval)}</span></div>`;
    return '<div class="nota nada">sin opiniones todavía</div>';
  };

  function recorrido(p) {
    if (p.max.v - p.min.v < 0.005) return `<div class="recorrido"><div class="extremos"><span>${p.pts[0].t < Date.now() / 1000 - DIA ? 'Sin cambios desde el ' + fecha(p.pts[0].t) : 'Vigilado desde hoy'}</span></div></div>`;
    const x = (p.precio - p.min.v) / (p.max.v - p.min.v) * 100;
    return `<div class="recorrido"><div class="pista"><i style="left:clamp(4px, ${x.toFixed(1)}%, 100% - 4px)"></i></div>
      <div class="extremos"><span>mín <b>${euros(p.min.v)}</b></span><span>máx <b>${euros(p.max.v)}</b></span></div></div>`;
  }

  const tarjeta = p => {
    const enVig = Object.prototype.hasOwnProperty.call(vigilados, p.id);
    const pMostrar = precioEf(p);
    return `<article class="oferta ${p.nivel}${p.chollo ? ' chollo' : ''}">
      <p class="tit">${enVig ? '<span class="marca-vig" title="Producto vigilado">★</span>' : ''}${esc(p.tienda)}</p><p class="sello" style="margin:0">${esc(p.sello)}</p>
      ${foto(p)}
      <h2><button type="button" data-id="${esc(p.id)}">${esc(p.nombre)}</button></h2>
      ${nota(p)}
      <div class="importe">${etiqueta(pMostrar)}${tachado(p)}</div>${porKilo(p)}
      ${recorrido(p)}</article>`;
  };

  // ---------------------------------------------------------------- grafico
  function ticks(a, b, n) {
    const paso0 = (b - a) / n, mag = 10 ** Math.floor(Math.log10(paso0));
    const paso = [1, 2, 2.5, 5, 10].map(k => k * mag).find(k => k >= paso0);
    const r = [];
    for (let v = Math.ceil(a / paso) * paso; v <= b + 1e-9; v += paso) r.push(v);
    return r;
  }

  function desmontarGrafico(raiz) {
    if (!raiz) return;
    for (const c of raiz.querySelectorAll('.grafico')) {
      if (c._ojo) { c._ojo.disconnect(); c._ojo = null; }
    }
  }

  function grafico(caja, p) {
    if (caja._ojo) { caja._ojo.disconnect(); caja._ojo = null; }
    caja.innerHTML = `<svg tabindex="0" role="img" aria-label="Precio de ${esc(p.nombre)}: mínimo ${euros(p.min.v)}, máximo ${euros(p.max.v)}, ahora ${euros(p.precio)}. Usa las flechas para recorrerlo."></svg><div class="globo" hidden></div>`;
    const svg = caja.firstElementChild, globo = caja.lastElementChild;
    let sel = -1, px = [];

    const pintar = () => {
      const W = svg.clientWidth, H = svg.clientHeight;
      if (!W || !H) return;
      const m = { i: 58, d: 14, a: 26, b: 30 };
      const t0 = p.pts[0].t, t1 = Math.max(p.pts[p.pts.length - 1].t, t0 + DIA);
      const plano = p.max.v - p.min.v < 0.005;
      const hueco = plano ? p.min.v * 0.1 : (p.max.v - p.min.v) * 0.16;
      const v0 = Math.max(0, p.min.v - hueco), v1 = p.max.v + hueco;
      const X = t => m.i + (t - t0) / (t1 - t0) * (W - m.i - m.d), Y = v => H - m.b - (v - v0) / (v1 - v0) * (H - m.a - m.b);
      let s = '';
      for (const v of ticks(v0, v1, 5)) s += `<line class="eje" x1="${m.i}" x2="${W - m.d}" y1="${Y(v)}" y2="${Y(v)}"/><text x="${m.i - 8}" y="${Y(v) + 4}" text-anchor="end">${nf(v, v % 1 ? 1 : 0)}</text>`;
      const n = Math.max(2, Math.min(5, Math.floor((W - m.i - m.d) / 110), Math.floor((t1 - t0) / DIA) + 1));
      const corto = (t1 - t0) < 75 * DIA;
      for (let i = 0; i < n; i++) {
        const t = t0 + (t1 - t0) * i / (n - 1), anc = i === 0 ? 'start' : i === n - 1 ? 'end' : 'middle';
        s += `<text x="${X(t)}" y="${H - 8}" text-anchor="${anc}">${f(t, corto ? { day: 'numeric', month: 'short' } : { month: 'short', year: '2-digit' })}</text>`;
      }
      // Entre copias antiguas, recta; con seguimiento propio, el precio se mantiene hasta que cambia.
      let d = '';
      p.pts.forEach((q, i) => {
        const ant = p.pts[i - 1];
        d += !i ? `M${X(q.t)} ${Y(q.v)}` : (ant.copia ? '' : `L${X(q.t)} ${Y(ant.v)}`) + `L${X(q.t)} ${Y(q.v)}`;
      });
      const u = p.pts[p.pts.length - 1], suelo = H - m.b;
      s += `<path class="bano" d="${d}L${X(u.t)} ${suelo}L${X(t0)} ${suelo}Z"/>`;
      if (!plano) {
        s += `<line class="ref" x1="${m.i}" x2="${W - m.d}" y1="${Y(p.min.v)}" y2="${Y(p.min.v)}"/><line class="ref" x1="${m.i}" x2="${W - m.d}" y1="${Y(p.max.v)}" y2="${Y(p.max.v)}"/>
          <text class="ref-t" x="${m.i + 4}" y="${Y(p.min.v) + 17}">mín ${euros(p.min.v)}</text><text class="ref-t" x="${W - m.d}" y="${Y(p.max.v) - 8}" text-anchor="end">máx ${euros(p.max.v)}</text>`;
      }
      s += `<path class="linea" d="${d}"/>`;
      for (const q of p.pts) if (q.copia) s += `<circle class="copia" cx="${X(q.t)}" cy="${Y(q.v)}" r="4.5"/>`;
      if (sel >= 0) s += `<line class="mira" x1="${X(p.pts[sel].t)}" x2="${X(p.pts[sel].t)}" y1="${m.a - 8}" y2="${suelo}"/>`;
      s += `<circle class="hoy" cx="${X(u.t)}" cy="${Y(u.v)}" r="6"/>`;
      if (sel >= 0) s += `<circle class="hoy" cx="${X(p.pts[sel].t)}" cy="${Y(p.pts[sel].v)}" r="6.5"/>`;
      svg.innerHTML = s;
      px = p.pts.map(q => X(q.t));

      globo.hidden = sel < 0;
      if (sel >= 0) {
        const q = p.pts[sel];
        globo.innerHTML = `<b>${euros(q.v)}</b>${fecha(q.t)}`;
        const x = Math.min(Math.max(px[sel] - globo.offsetWidth / 2, 0), W - globo.offsetWidth);
        const arriba = Y(q.v) - globo.offsetHeight - 14;
        globo.style.transform = `translate(${x}px, ${arriba < 0 ? Y(q.v) + 16 : arriba}px)`;
      }
    };
    const ir = i => { if (i !== sel) { sel = i; pintar(); } };
    svg.onpointermove = e => {
      if (!px.length) return;
      const x = e.clientX - svg.getBoundingClientRect().left;
      ir(px.reduce((b, v, i) => Math.abs(v - x) < Math.abs(px[b] - x) ? i : b, 0));
    };
    svg.onpointerleave = svg.onblur = () => ir(-1);
    svg.onkeydown = e => {
      const k = { ArrowLeft: -1, ArrowRight: 1 }[e.key];
      if (!k) return;
      e.preventDefault();
      ir(Math.min(p.pts.length - 1, Math.max(0, (sel < 0 ? p.pts.length : sel) + k)));
    };
    const ojo = new ResizeObserver(pintar);
    ojo.observe(svg);
    caja._ojo = ojo;
  }

  // ---------------------------------------------------------------- efectos
  const letras = { O: '01110 10001 10001 10001 10001 10001 01110', F: '11111 10000 10000 11110 10000 10000 10000', E: '11111 10000 10000 11110 10000 10000 11111',
    R: '11110 10001 10001 11110 10100 10010 10001', T: '11111 00100 00100 00100 00100 00100 00100', N: '10001 11001 10101 10011 10001 10001 10001', S: '01111 10000 10000 01110 00001 00001 11110' };
  function pintarLogo() {
    let luz = '', sombra = '', x0 = 0;
    for (const l of 'OFERTONES') {
      letras[l].split(' ').forEach((fila, y) => [...fila].forEach((b, x) => {
        if (b === '0') return;
        sombra += `M${(x0 + x) * 10 + 4} ${y * 10 + 4}h9v9h-9z`;
        luz += `M${(x0 + x) * 10} ${y * 10}h9v9h-9z`;
      }));
      x0 += 6;
    }
    $('logo').innerHTML = `<span class="sr-only">Ofertones</span><svg viewBox="0 0 ${x0 * 10 - 6} 74" aria-hidden="true"><path class="sombra" d="${sombra}"/><path class="luz" d="${luz}"/></svg>`;
  }

  // Lluvia de caracteres detras de la cabecera; se para si no se ve o si el sistema pide menos movimiento.
  function lluvia() {
    const c = $('lluvia'), g = c.getContext('2d'), signos = 'アイウエオカキクケコサシスセソタチツテト0123456789€%<>/=+';
    let col = [], W = 0, H = 0, visible = true;
    const medir = () => {
      W = c.width = c.clientWidth; H = c.height = c.clientHeight;
      col = Array.from({ length: Math.ceil(W / 18) }, () => Math.random() * -H / 9);
      g.fillStyle = '#030704'; g.fillRect(0, 0, W, H);
      if (quieto) for (let i = 0; i < 60; i++) paso();
    };
    const paso = () => {
      g.fillStyle = 'rgba(3,7,4,.09)'; g.fillRect(0, 0, W, H);
      g.font = '15px monospace'; g.fillStyle = '#2fd873';
      col.forEach((y, i) => {
        g.fillText(signos[Math.random() * signos.length | 0], i * 18, y * 18);
        col[i] = y * 18 > H && Math.random() > 0.96 ? 0 : y + 1;
      });
    };
    const talla = new ResizeObserver(() => { if (c.clientWidth !== W || Math.abs(c.clientHeight - H) > 60) medir(); });
    talla.observe(c);
    const vista = new IntersectionObserver(e => { visible = e[0].isIntersecting; });
    vista.observe(c);
    if (!quieto) setInterval(() => { if (visible && !document.hidden) paso(); }, 80);
  }

  function descifrar(el) {
    if (quieto || !el || !$('lluvia')) return;
    const fin = el.textContent, ruido = '#$%&/=+*<>01';
    let i = 0;
    el.setAttribute('aria-label', fin);
    const reloj = setInterval(() => {
      i += Math.max(1, fin.length / 18);
      el.textContent = [...fin].map((c, k) => k < i || c === ' ' ? c : ruido[Math.random() * ruido.length | 0]).join('');
      if (i >= fin.length) clearInterval(reloj);
    }, 40);
  }

  // Mientras no hay historico que dibujar: el mejor precio por kilo de cada tienda en ese mismo grupo.
  function comparar(p) {
    const suyos = lista.filter(q => q.fam === p.fam && q.um === p.um && !q.agotado && !q.viejo && q.valor > -0.5 && (!q.normal || q.pu > q.normal * 0.25)).sort((a, b) => a.pu - b.pu);
    const tiendas = new Set([p.tienda]), otros = suyos.filter(q => !tiendas.has(q.tienda) && tiendas.add(q.tienda)).slice(0, 6);
    const filas = [p, ...otros].sort((a, b) => a.pu - b.pu), tope = Math.max(p.normal, ...filas.map(q => q.pu));
    const barra = v => `<i style="width:${(v / tope * 100).toFixed(1)}%"></i>`;
    return `<ol class="barras">${filas.map(q => `<li${q === p ? ' class="este"' : ''}><button type="button" data-id="${esc(q.id)}"><span class="que">${esc(q.tienda)}: ${esc(q.nombre)}</span><b>${porUd(q)}</b>${barra(q.pu)}</button></li>`).join('')}
      <li class="medio"><span class="que">Lo normal en ${esc(p.fam)}</span><b>${nf(p.normal, 2)} ${POR[p.um]}</b>${barra(p.normal)}</li></ol>`;
  }

  // ---------------------------------------------------------------- secciones
  function pintarCabecera() {
    const minimos = lista.filter(p => p.nivel === 'minimo' && !p.agotado).length, chollos = lista.filter(p => p.chollo && !p.agotado).length;
    $('resumen').innerHTML = `${nf(lista.length, 0)} productos vigilados, <b>${minimos || !chollos ? (minimos ? nf(minimos, 0) : 'ninguno') + ' en su mínimo histórico' : nf(chollos, 0) + ' con el kilo a buen precio'}</b>`;
    const p = [...lista].sort((a, b) => b.puntos - a.puntos)[0];
    if (!p) return;
    $('objetivo').innerHTML = `<h2 class="tit">la mejor oferta ahora</h2>${foto(p)}
      <p class="nombre">${esc(p.nombre)}</p>${nota(p)}
      <div class="tirada">${etiqueta(p.precio)}<p class="contra">${p.fiable ? `suele costar <b>${euros(p.habitual)}</b><br>ha llegado a <b>${euros(p.max.v)}</b><br>ahora, <b>−${pct(Math.max(0, p.ahorro))}</b> real` : p.chollo ? `sale a <b>${porUd(p)}</b><br>lo normal en ${esc(p.fam)}<br>es <b>${nf(p.normal, 2)} ${POR[p.um]}</b>` : p.dto ? `${p.tipoRef === 'PVPR' ? 'PVPR' : 'antes'} <b>${euros(p.refe)}</b><br>según la tienda` : ''}</p></div>
      <div class="botones"><a class="boton lleno" href="${enlace(p.url)}" target="_blank" rel="noopener noreferrer">ver en ${esc(p.tienda)}</a><button class="boton" type="button" data-id="${esc(p.id)}">abrir ficha</button></div>`;
    desmontarGrafico($('senal'));
    if (!p.fiable && p.normal) $('senal').innerHTML = `<h2 class="tit">su ${UNIDAD[p.um]} frente a otros</h2>${comparar(p)}`;
    else {
      $('senal').innerHTML = `<h2 class="tit">su precio desde ${mesAno(p.pts[0].t)}</h2><div class="grafico"></div>`;
      grafico($('senal').querySelector('.grafico'), p);
    }

    const bajadas = lista.filter(q => q.cambio > Date.now() / 1000 - 45 * DIA && q.precio < q.de * 0.99).sort((a, b) => b.cambio - a.cambio || (b.de - b.precio) / b.de - (a.de - a.precio) / a.de).slice(0, 7);
    $('registro').innerHTML = '<h2 class="tit">últimas bajadas detectadas</h2>' + (bajadas.length
      ? '<ol>' + bajadas.map(q => `<li><button type="button" data-id="${esc(q.id)}"><time>${cuando(q.cambio)}</time><span class="baja">▼ ${pct((q.de - q.precio) / q.de)}</span><span class="que">${esc(q.nombre)}</span><span class="pasa">${euros(q.de)} → <b>${euros(q.precio)}</b></span></button></li>`).join('') + '</ol>'
      : '<p>Ninguna todavía. Aquí irán saliendo en cuanto un precio baje.</p>');
    if (primera) { primera = false; descifrar($('objetivo').querySelector('.nombre')); }
  }

  function sincronizar() {
    $('f-tienda').value = filtro.tienda;
    if (![...$('f-orden').options].some(o => o.value === filtro.orden)) filtro.orden = 'mejor';
    $('f-orden').value = filtro.orden;
    $('f-texto').value = filtro.texto;
    $('f-min').checked = filtro.min;
    if ($('f-stock')) $('f-stock').checked = filtro.stock;
    if ($('f-cupon')) $('f-cupon').checked = filtro.cupon;
    if ($('f-vig')) $('f-vig').checked = filtro.vig;
    $('f-nota').value = [...$('f-nota').options].some(o => +o.value === filtro.nota) ? String(filtro.nota) : '0';
    $('f-max').value = filtro.max || '';
    for (const x of $('f-cats').children) x.setAttribute('aria-pressed', x.dataset.cat === filtro.cat);
    pintarSubs();
    pintarActivos();
    actualizarConteoVigilados();
  }

  function pintarSubs() {
    const caja = $('f-subs');
    if (!KILO || !caja) return;
    if (!filtro.cat) { filtro.sub = ''; caja.hidden = true; caja.innerHTML = ''; return; }
    const porSub = {};
    for (const p of lista) if (p.cat === filtro.cat && p.fam) porSub[p.fam] = (porSub[p.fam] || 0) + 1;
    const subs = Object.keys(porSub).sort((a, b) => porSub[b] - porSub[a]);
    if (subs.length < 2) { filtro.sub = ''; caja.hidden = true; caja.innerHTML = ''; return; }
    if (filtro.sub && !porSub[filtro.sub]) filtro.sub = '';
    const totalCat = lista.filter(p => p.cat === filtro.cat).length;
    caja.hidden = false;
    caja.innerHTML = [['', `Todo en ${filtro.cat}`, totalCat], ...subs.map(s => [s, s.charAt(0).toUpperCase() + s.slice(1), porSub[s]])]
      .map(([v, t, n]) => `<button type="button" data-sub="${esc(v)}" aria-pressed="${v === filtro.sub}">${esc(t)}<small>${n}</small></button>`).join('');
  }

  function pintarActivos() {
    const caja = $('f-activos');
    if (!caja) return;
    const chips = [];
    const txt = filtro.texto.replace(/--\S*/g, '').trim();
    if (txt) chips.push(['texto', `«${txt}»`]);
    if (filtro.tienda) chips.push(['tienda', filtro.tienda]);
    if (filtro.cat) chips.push(['cat', filtro.cat]);
    if (filtro.sub) chips.push(['sub', filtro.sub]);
    if (filtro.nota) chips.push(['nota', `Nota ≥ ${nf(filtro.nota, filtro.nota % 1 ? 1 : 0)}`]);
    if (filtro.max) chips.push(['max', `Hasta ${euros(filtro.max)}`]);
    if (filtro.min) chips.push(['min', 'Solo mínimos']);
    if (filtro.stock) chips.push(['stock', 'Sin agotados']);
    if (KILO && filtro.cupon) chips.push(['cupon', 'Con cupón']);
    if (filtro.vig) chips.push(['vig', 'Solo vigilados']);
    caja.hidden = !chips.length;
    caja.innerHTML = chips.map(([k, t]) => `<button type="button" data-quitar="${k}">${esc(t)} <span aria-hidden="true">×</span></button>`).join('')
      + (chips.length > 1 ? '<button type="button" class="todo" data-quitar="todo">Quitar todo</button>' : '');
  }

  function pintarFiltros() {
    const porCat = {}, tiendas = {};
    for (const p of lista) { porCat[p.cat] = (porCat[p.cat] || 0) + 1; tiendas[p.tienda] = 1; }
    if (filtro.cat && !porCat[filtro.cat]) { filtro.cat = ''; filtro.sub = ''; }
    if (filtro.tienda && !tiendas[filtro.tienda]) filtro.tienda = '';
    const cats = Object.keys(porCat).sort((a, b) => (a === 'Otros') - (b === 'Otros') || porCat[b] - porCat[a]);
    $('f-cats').innerHTML = [['', 'Todo', lista.length], ...cats.map(c => [c, c, porCat[c]])]
      .map(([v, t, n]) => `<button type="button" data-cat="${esc(v)}">${esc(t)}<small>${n}</small></button>`).join('');
    $('f-tienda').innerHTML = '<option value="">Todas</option>' + Object.keys(tiendas).sort().map(t => `<option>${esc(t)}</option>`).join('');
    sincronizar();
  }

  const ordenes = {
    mejor: (a, b) => b.puntos - a.puntos,
    valorados: (a, b) => b.pond - a.pond,
    ahorro: (a, b) => (a.agotado - b.agotado) || (b.ahorro - a.ahorro),
    tienda: (a, b) => (a.agotado - b.agotado) || (b.dto - a.dto),
    kilo: (a, b) => (a.agotado - b.agotado) || (!a.pu - !b.pu) || ((a.um === 'ud') - (b.um === 'ud')) || (puEf(a) - puEf(b)),
    barato: (a, b) => (a.agotado - b.agotado) || (precioEf(a) - precioEf(b)),
    caro: (a, b) => (a.agotado - b.agotado) || (precioEf(b) - precioEf(a)),
    nuevo: (a, b) => b.cambio - a.cambio
  };

  function pintarLista() {
    const palabras = norm(filtro.texto.replace(/--\S*/g, '')).split(/\s+/).filter(Boolean);
    const hallados = lista.filter(p => (!filtro.cat || p.cat === filtro.cat) && (!filtro.sub || p.fam === filtro.sub)
      && (!filtro.tienda || p.tienda === filtro.tienda) && (!filtro.min || p.nivel === 'minimo')
      && (!filtro.stock || !p.agotado) && (!filtro.vig || Object.prototype.hasOwnProperty.call(vigilados, p.id))
      && (!filtro.nota || p.val >= filtro.nota) && (!filtro.max || precioEf(p) <= filtro.max)
      && palabras.every(w => p.buscar.includes(w))).sort(ordenes[filtro.orden] || ordenes.mejor);
    const n = hallados.length, enMin = hallados.filter(p => p.nivel === 'minimo').length;
    $('cuenta').textContent = n ? `${nf(n, 0)} ${n === 1 ? 'resultado' : 'resultados'}${enMin && !filtro.min ? `, ${enMin} en su mínimo histórico` : ''}` : '';
    $('rejilla').innerHTML = n ? hallados.slice(0, mostradas).map(tarjeta).join('')
      : `<div class="vacio"><h2>0 resultados</h2><p>${filtro.vig ? 'No tienes productos vigilados que cumplan estos filtros. Abre cualquier ficha y pulsa «Vigilar».' : filtro.min ? 'Ninguno de estos productos está ahora en su mínimo histórico. Quita esa casilla para ver el resto.' : 'Prueba con menos palabras o quita algún filtro.'}</p><button class="boton" type="button" id="limpiar">quitar filtros</button></div>`;
    $('mas').hidden = n <= mostradas;
    $('mas').textContent = `ver ${Math.min(TANDA, n - mostradas)} más`;
    pintarActivos();
    try { localStorage.setItem(PAG.memoria, JSON.stringify(filtro)); } catch { /* sin memoria */ }
    escribirHash();
  }

  function pintarPie() {
    $('tiendas').innerHTML = datos.tiendas.map(t => {
      const suyos = lista.filter(p => p.tienda === t.tienda), con = suyos.filter(p => p.val || p.dval).length;
      return `<li class="${t.paginasOk ? '' : 'mal'}"><b>${esc(t.tienda === 'Amazon' ? 'Amazon, vía camelcamelcamel' : t.tienda)}</b>${suyos.length} productos, ${con} con valoración<br>${t.paginasOk ? 'leída ' + hace(t.ultima) : `<em>no responde${t.ultima ? ' desde ' + hace(t.ultima) : ''}</em>`}</li>`;
    }).join('');
    $('pendientes').innerHTML = datos.porRevisar ? `<b>Pendiente.</b> Quedan ${nf(datos.porRevisar, 0)} productos por buscar en Wayback Machine. Se completan solos, unos cuantos en cada pasada.` : '';
  }

  function pintarEstado() {
    if (!datos) return;
    const s = Date.now() / 1000 - datos.generado, faltan = Math.round(datos.cadaMinutos - s / 60), cuanto = faltan > 90 ? `unas ${Math.round(faltan / 60)} h` : `unos ${faltan} min`;
    const viejo = s > datos.cadaMinutos * 150;
    $('estado').classList.toggle('viejo', viejo);
    $('estado').textContent = viejo ? `sin actualizar desde ${hace(datos.generado)}` : `precios de ${hace(datos.generado)}, ${faltan > 0 ? `próxima pasada en ${cuanto}` : 'pasada en curso'}`;
  }

  // ---------------------------------------------------------------- ficha
  function valoracion(p) {
    const media = mediaCat[p.cat];
    if (p.val) return `<div class="grande"><b>${p.dval ? cifra(p).replace(' positivas', '') : cifra(p)}</b><div>${estrellas(p.val)}<small>${p.nval ? `${opiniones(p.nval)} en ${esc(p.fval)}` : `en ${esc(p.fval)}`}</small></div></div>
      ${p.dval ? `<p>${p.nval ? 'Porcentaje de reseñas positivas en español.' : 'Nota media de la prensa, sobre 100.'}</p>` : p.nval < 10 ? '<p>Son muy pocas opiniones: tómalo con pinzas.</p>' : media ? `<p>La media en ${esc(p.cat)} es de ${nf(media, 1)}: este está ${Math.abs(p.val - media) < 0.05 ? 'justo en ella' : p.val > media ? 'por encima' : 'por debajo'}.</p>` : ''}`;
    if (p.dval) return `<div class="grande"><b>${esc(p.dval)}</b><div><small>votos al chollo en ${esc(p.fval)}, no al producto</small></div></div>`;
    return `<p class="nada">${p.tienda === 'Amazon' ? 'El canal de Amazon que leemos no trae valoraciones. Las verás en su ficha.' : 'Nadie lo ha valorado todavía en las tiendas que leemos.'}</p>`;
  }

  const dibujable = p => p.max.v > p.min.v || p.pts[p.pts.length - 1].t - p.pts[0].t > 3 * DIA;   // con un dia de datos no hay nada que dibujar
  function abrir(id) {
    const p = lista.find(x => x.id === id), v = $('ficha');
    if (!p) return;
    desmontarGrafico(v);
    fichaAbierta = p.id;
    const enVig = Object.prototype.hasOwnProperty.call(vigilados, p.id);
    const obj = enVig ? vigilados[p.id] : 0;
    v.className = 'ficha ' + p.nivel;
    v.innerHTML = `<div class="barra-v"><span>${esc(p.tienda)} / ${esc(p.cat)} / ${esc(p.sello)}</span><button class="cerrar" type="button">cerrar</button></div>
      <div class="dentro">
      <div class="cab">${foto(p, true)}<div><h2 id="ficha-nombre">${esc(p.nombre)}</h2><div class="importe">${etiqueta(p.precio)}${tachado(p)}</div>${porKilo(p)}</div></div>
      <p class="juicio">${esc(explicar(p))}</p>
      <div class="dos">
        <section class="panel"><h3 class="tit">precios</h3><dl class="cifras">
          <div><dt>Mínimo</dt><dd>${euros(p.min.v)}<small>${fecha(p.min.t)}</small></dd></div>
          <div><dt>Habitual</dt><dd>${p.fiable ? euros(p.habitual) : '?'}<small>${p.fiable ? 'lo más normal' : 'faltan datos'}</small></dd></div>
          <div><dt>Máximo</dt><dd>${euros(p.max.v)}<small>${fecha(p.max.t)}</small></dd></div></dl></section>
        <section class="panel valor"><h3 class="tit">valoración general</h3>${valoracion(p)}</section>
      </div>
      ${dibujable(p) ? '<div class="grafico"></div>' : ''}
      <p class="leyenda">${p.w.length ? 'Cada punto ' + (KILO ? 'azul' : 'verde') + ' es una copia antigua de la ficha; entre dos puntos el precio pudo ser otro.' : 'Todavía no hay copias antiguas de este producto.'} Seguimiento propio desde el ${fecha(p.h[0] ? p.h[0][0] : p.visto)}.</p>
      ${p.normal ? `<section class="panel frente"><h3 class="tit">su ${UNIDAD[p.um]} frente a otros</h3>${comparar(p)}</section>` : ''}
      <details><summary>${p.pts.length > 1 ? `Ver los ${p.pts.length} precios registrados` : 'Ver el único precio registrado'}</summary><div class="rueda"><table><thead><tr><th>Fecha</th><th>Precio</th><th>Origen</th></tr></thead>
        <tbody>${[...p.pts].reverse().map(q => `<tr><td>${fechaHora(q.t)}</td><td>${euros(q.v)}</td><td>${q.copia ? 'copia antigua' : 'seguimiento'}</td></tr>`).join('')}</tbody></table></div></details>
      <div class="botones">
        <a class="boton lleno" href="${enlace(p.url)}" target="_blank" rel="noopener noreferrer">ver en ${esc(p.tienda)}</a>
        <div class="vigilar">
          <button class="boton" type="button" data-vig-toggle="${esc(p.id)}">${enVig ? '★ Vigilado' : '☆ Vigilar'}</button>
          <label>Avisar si baja de <input id="vig-obj" data-vig-id="${esc(p.id)}" type="number" min="0" step="0.5" inputmode="decimal" placeholder="mínimo" value="${enVig && obj > 0 ? obj : ''}"></label>
        </div>
      </div></div>`;
    if (!v.open) v.showModal();
    v.scrollTop = 0;
    if (dibujable(p)) grafico(v.querySelector('.grafico'), p);
    escribirHash();
  }

  function exportarVigilados() {
    const blob = new Blob([JSON.stringify(vigilados, null, 2)], { type: 'application/json' });
    const a = document.createElement('a');
    a.href = URL.createObjectURL(blob);
    a.download = 'vigilados.json';
    a.click();
    setTimeout(() => URL.revokeObjectURL(a.href), 2000);
    avisar(`Descargado vigilados.json: guárdalo en ${KILO ? 'datos\\fitness\\' : 'datos\\'} para recibir avisos de Windows.`);
  }

  // ---------------------------------------------------------------- datos
  function avisar(txt) {
    $('aviso').textContent = txt; $('aviso').hidden = false;
    clearTimeout(avisar.t); avisar.t = setTimeout(() => { $('aviso').hidden = true; }, 5500);
  }

  window.recibirEstado = pub => {
    if (!datos || pub !== datos.publicado) cargar();
    else pintarEstado();
  };

  window.recibirOfertas = d => {
    if (datos && d.publicado === datos.publicado) return pintarEstado();
    const antes = datos && new Map(datos.productos.map(p => [p.id, p.precio]));
    const nuevos = antes && d.generado !== datos.generado;
    datos = d;
    const ud = {};
    for (const p of d.productos) { const g = familia(p); if (g) (ud[g + p.um] ||= []).push(p.precio / p.cant); }
    normalUd = Object.fromEntries(Object.entries(ud).filter(([, v]) => v.length >= 8).map(([c, v]) => [c, mediana(v)]));
    lista = d.productos.map(analizar);
    // Seis sabores o tamanos de lo mismo no son seis ofertas: el primero se queda arriba y los demas bajan un poco cada uno.
    const iguales = {};
    for (const p of [...lista].sort((a, b) => b.puntos - a.puntos)) {
      const k = p.fam ? p.tienda + '|' + p.fam : [p.tienda, p.cat, p.precio, p.cant].join('|');
      p.puntos -= Math.min(5, iguales[k] = (iguales[k] ?? -1) + 1) * 9;
    }
    const grupos = {};
    for (const p of lista) if (p.val && p.nval >= 5) (grupos[p.cat] ||= []).push(p.val);
    mediaCat = Object.fromEntries(Object.entries(grupos).filter(([, v]) => v.length >= 5).map(([c, v]) => [c, v.reduce((a, b) => a + b) / v.length]));
    pintarCabecera(); pintarFiltros(); pintarLista(); pintarPie(); pintarEstado();
    if (pendienteId) {
      const id = pendienteId; pendienteId = '';
      abrir(id);
    }
    if (nuevos) {
      const bajan = d.productos.filter(p => antes.has(p.id) && p.precio < antes.get(p.id) - 0.004).length;
      avisar(bajan ? `Precios renovados: ${bajan} ${bajan === 1 ? 'ha bajado' : 'han bajado'}` : 'Precios renovados, sin bajadas nuevas');
    }
  };

  function cargar() {
    ultimaComprobacion = Date.now();
    const s = document.createElement('script');
    s.src = PAG.datos + '?t=' + ultimaComprobacion;
    s.onload = () => s.remove();
    s.onerror = () => {
      s.remove();
      if (datos) return;
      $('estado').textContent = 'aún no hay precios';
      document.querySelector('.paneles').hidden = true;
      $('rejilla').innerHTML = '<div class="vacio"><h2>Todavía no se ha recogido ningún precio</h2><p>Haz doble clic en «Actualizar ahora.cmd», en la carpeta de Ofertones. La primera pasada tarda unos minutos y esta página se rellenará sola.</p></div>';
    };
    document.head.append(s);
  }

  // Comprueba primero estado.js (~50 bytes) para no recargar ofertas.js (4 MB) cuando no ha cambiado nada.
  function comprobar() {
    if (document.hidden) return;
    if (!datos) return cargar();
    ultimaComprobacion = Date.now();
    const s = document.createElement('script');
    s.src = PAG.estado + '?t=' + ultimaComprobacion;
    s.onload = () => s.remove();
    s.onerror = () => { s.remove(); cargar(); };   // compatibilidad si todavia no existe estado.js
    document.head.append(s);
  }

  // ---------------------------------------------------------------- linea de comandos
  function ejecutar(texto, inmediato) {
    const buscarEn = (vals, v) => vals.find(x => norm(x).startsWith(norm(v))) || '';
    const num = v => parseFloat(String(v).replace(',', '.')) || 0;
    const ops = {
      min: () => { filtro.min = true; },
      stock: () => { filtro.stock = true; },
      vig: () => { filtro.vig = true; },
      nota: v => { filtro.nota = Math.min(5, num(v)); },
      max: v => { filtro.max = num(v); },
      tienda: v => { filtro.tienda = buscarEn([...new Set(lista.map(p => p.tienda))], v); },
      cat: v => { filtro.cat = buscarEn([...new Set(lista.map(p => p.cat))], v); filtro.sub = ''; },
      limpiar: () => { Object.assign(filtro, VACIO); texto = ''; }
    };
    if (KILO) {
      ops.kilo = () => { filtro.orden = 'kilo'; };
      ops.cupon = () => { filtro.cupon = true; };
    }
    let hubo = false;
    texto = texto.replace(/--([a-z]+)(?:=("[^"]*"|\S*))?\s/gi, (todo, op, v) => {
      const fn = ops[op.toLowerCase()];
      if (!fn) return todo;
      hubo = true; fn((v || '').replace(/"/g, ''));
      return '';
    });
    filtro.texto = hubo && !texto.trim() ? '' : texto;
    if (hubo) sincronizar();
    if (hubo || inmediato) cambiar();
    else cambiarDiferido();
  }

  function quitarFiltro(clave) {
    if (clave === 'todo') Object.assign(filtro, VACIO);
    else if (clave === 'cat') { filtro.cat = ''; filtro.sub = ''; }
    else if (clave in VACIO) filtro[clave] = VACIO[clave];
    sincronizar();
    cambiar();
  }

  // ---------------------------------------------------------------- eventos
  const cambiar = () => { clearTimeout(debTimer); mostradas = TANDA; pintarLista(); };
  const cambiarDiferido = () => { clearTimeout(debTimer); debTimer = setTimeout(cambiar, 130); };

  $('filtros').onsubmit = e => { e.preventDefault(); ejecutar($('f-texto').value + ' ', true); };
  $('f-texto').oninput = e => ejecutar(e.target.value, false);
  $('f-tienda').onchange = e => { filtro.tienda = e.target.value; cambiar(); };
  $('f-orden').onchange = e => { filtro.orden = e.target.value; cambiar(); };
  $('f-nota').onchange = e => { filtro.nota = +e.target.value; cambiar(); };
  $('f-max').oninput = e => { filtro.max = +e.target.value || 0; cambiarDiferido(); };
  $('f-min').onchange = e => { filtro.min = e.target.checked; cambiar(); };
  if ($('f-stock')) $('f-stock').onchange = e => { filtro.stock = e.target.checked; cambiar(); };
  if ($('f-cupon')) $('f-cupon').onchange = e => { filtro.cupon = e.target.checked; cambiar(); };
  if ($('f-vig')) $('f-vig').onchange = e => { filtro.vig = e.target.checked; cambiar(); };
  if ($('exp-vig')) $('exp-vig').onclick = exportarVigilados;
  $('mas').onclick = () => { mostradas += TANDA; pintarLista(); };

  $('ficha').addEventListener('close', () => {
    desmontarGrafico($('ficha'));
    fichaAbierta = '';
    escribirHash();
  });

  $('ficha').addEventListener('input', e => {
    if (e.target.id !== 'vig-obj') return;
    const id = e.target.dataset.vigId;
    const val = Math.max(0, parseFloat(e.target.value) || 0);
    vigilados[id] = val;
    const btn = $('ficha').querySelector('[data-vig-toggle]');
    if (btn) btn.textContent = '★ Vigilado';
    guardarVigilados();
    pintarLista();
  });

  document.addEventListener('click', e => {
    if (e.target === $('ficha')) {
      const r = $('ficha').getBoundingClientRect();
      if (e.clientX < r.left || e.clientX > r.right || e.clientY < r.top || e.clientY > r.bottom) $('ficha').close();
      return;
    }
    const b = e.target.closest('[data-id], [data-op], [data-cat], [data-sub], [data-quitar], [data-vig-toggle], .cerrar, #limpiar');
    if (!b) return;
    if (b.dataset.id) abrir(b.dataset.id);
    else if (b.dataset.op) ejecutar($('f-texto').value.trimEnd() + ' ' + b.dataset.op, true);
    else if (b.dataset.quitar) quitarFiltro(b.dataset.quitar);
    else if (b.dataset.vigToggle) {
      const id = b.dataset.vigToggle;
      if (Object.prototype.hasOwnProperty.call(vigilados, id)) {
        delete vigilados[id];
        b.textContent = '☆ Vigilar';
        const inp = $('vig-obj'); if (inp) inp.value = '';
      } else {
        const inp = $('vig-obj');
        vigilados[id] = inp ? Math.max(0, parseFloat(inp.value) || 0) : 0;
        b.textContent = '★ Vigilado';
      }
      guardarVigilados();
      pintarLista();
    }
    else if (b.id === 'limpiar') ejecutar('--limpiar ', true);
    else if (b.className === 'cerrar') $('ficha').close();
    else if (b.closest('#f-cats')) { filtro.cat = b.dataset.cat; filtro.sub = ''; sincronizar(); cambiar(); }
    else if (b.closest('#f-subs')) { filtro.sub = b.dataset.sub; sincronizar(); cambiar(); }
  });

  document.addEventListener('keydown', e => {
    if (e.key === '/' && !/INPUT|SELECT|TEXTAREA/.test(document.activeElement.tagName) && !$('ficha').open) { e.preventDefault(); $('f-texto').focus(); }
  });
  document.addEventListener('error', e => {   // foto caida: en su lugar, la categoria
    const i = e.target;
    if (i.tagName === 'IMG' && i.dataset.cat) { const c = i.parentElement; c.className = 'foto sin'; c.textContent = i.dataset.cat; }
  }, true);
  document.addEventListener('visibilitychange', () => {
    if (!document.hidden) {
      pintarEstado();
      if (Date.now() - ultimaComprobacion >= 60000) comprobar();
    }
  });
  window.addEventListener('hashchange', () => {
    leerEstadoInicial();
    if (!datos) return;
    sincronizar();
    pintarLista();
    if (pendienteId) { const id = pendienteId; pendienteId = ''; abrir(id); }
    else if ($('ficha').open) $('ficha').close();
  });

  leerEstadoInicial();
  if ($('lluvia')) { pintarLogo(); lluvia(); }   // solo en tecnologia
  cargar();
  setInterval(comprobar, 60000);
  setInterval(() => { if (!document.hidden) pintarEstado(); }, 30000);
}
