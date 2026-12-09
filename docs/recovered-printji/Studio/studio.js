/* PrintJi Mockup Studio.
   The box is folded from the REAL die: the same cut and crease lines that go to the die maker. The cut lines give
   every panel and flap its true shape, the creases are the hinges. One slider takes it from the flat sheet to the
   formed box to the closed box. Artwork is placed on the flat die (drag it on the box or on the sheet), so what is
   seen is what would be printed. Lighting, soft shadows, backgrounds, rotation, and a PNG out.
   Opened by PrintJi (which hands over the die), or in a browser with ?svg=<file>&box=<key>. */
(function () {
  'use strict';
  var Q = new URLSearchParams(location.search);
  var $ = function (id) { return document.getElementById(id); };
  var num = function (v, d) { v = parseFloat(v); return isFinite(v) && v > 0 ? v : d; };
  var NL = String.fromCharCode(10);
  var hosted = !!(window.chrome && window.chrome.webview);
  var box = { key: Q.get('box') || 'c_ste', label: Q.get('label') || '', L: num(Q.get('l'), 80), W: num(Q.get('w'), 30), H: num(Q.get('h'), 110) };

  // ───────────── what each style is ─────────────
  // tubeV: panels side by side, glued into a tube that stands up; the top closure is the lid.
  // tubeH: the same lying down (panels stacked up the sheet).     tray: a base with walls; a big panel beyond a wall is the lid.
  // On top of a family: gable (a carry box's roof and handles), roll (a wall whose outer half rolls over inside),
  // web (corner webs that fold in with the walls), clam (two tapered trays hinged at the back), cover (a petal
  // cover over a tuck carton). warp: nothing stiff — the faces bend (a pillow box). low: the base is the lower big panel.
  var STYLE = {
    c_ste: { fam: 'tubeV' }, rte: { fam: 'tubeV' }, tuck_lock: { fam: 'tubeV' }, tuck_lid: { fam: 'tubeV' }, coffee: { fam: 'tubeV' },
    c_hang: { fam: 'tubeV' }, c_seal: { fam: 'tubeV' }, c_sleeve: { fam: 'tubeV' }, f0201: { fam: 'tubeV' }, f0203: { fam: 'tubeV' },
    f0410: { fam: 'tubeH' },
    f0427: { fam: 'tray' }, f0426: { fam: 'tray' }, f0421: { fam: 'tray' }, f0300: { fam: 'tray', twoPiece: true },
    hinged: { fam: 'tray', low: true, roll: true }, c_cake: { fam: 'tray', web: true }, burger: { fam: 'tray', low: true, clam: true },
    c_crash: { fam: 'tubeV', flatTabs: true }, bag: { fam: 'tubeV', bag: true }, tub: { fam: 'tubeV', taper: true }, pail: { fam: 'tray', hub: true, pail: true },
    pillow: { fam: 'warp' }, flower: { fam: 'tray', twoPiece: true, cover: true }, carry: { fam: 'tubeV', gable: true }
  };
  function style() { return STYLE[box.key] || { fam: 'flat' }; }

  var st = { board: 'white', finish: 'matte', light: 'studio', lightAng: -35, shadow: 0.55, bg: 0, bgCustom: null, spin: false, px: 2, fold: 2, turn: 0, tilt: 0 };
  var BOARDS = { white: { name: 'White board', c: '#FBFAF7', i: '#EFEDE8' }, kraft: { name: 'Kraft', c: '#B98F5E', i: '#B08656' },
                 black: { name: 'Black board', c: '#1B1B1D', i: '#242426' }, grey: { name: 'Grey back', c: '#FBFAF7', i: '#A9A9A4' } };
  var FINISH = { matte: { name: 'Matte', r: 0.82, env: 0.35 }, satin: { name: 'Satin', r: 0.5, env: 0.6 }, gloss: { name: 'Gloss', r: 0.18, env: 1.0 } };
  var LIGHTS = {
    soft:     { name: 'Soft',      key: 1.5, fill: 1.05, rim: 0.2, elev: 62, blur: 9, amb: 0.55 },
    studio:   { name: 'Studio',    key: 2.3, fill: 0.6,  rim: 0.7, elev: 48, blur: 5, amb: 0.3 },
    dramatic: { name: 'Dramatic',  key: 3.2, fill: 0.12, rim: 1.3, elev: 34, blur: 3, amb: 0.1 },
    top:      { name: 'Top light', key: 2.4, fill: 0.5,  rim: 0.3, elev: 82, blur: 7, amb: 0.35 } };
  var BGS = [
    { name: 'Studio white', a: '#FFFFFF', b: '#D9DEE5' }, { name: 'Soft grey', a: '#EEF0F3', b: '#B9C0CA' },
    { name: 'Warm paper', a: '#FBF3E6', b: '#E2CFAE' }, { name: 'Blush', a: '#FDEDEE', b: '#EFC3C8' },
    { name: 'Mint', a: '#EAF7F0', b: '#B5DCC7' }, { name: 'Sky', a: '#EAF3FC', b: '#B6CFEA' },
    { name: 'Navy', a: '#2A4470', b: '#0E1B33' }, { name: 'Charcoal', a: '#4A4E55', b: '#17191C' }];
  var SIZES = [{ n: 'Screen', k: 1 }, { n: 'Large', k: 2 }, { n: 'Print (4×)', k: 4 }];

  // ───────────── scene ─────────────
  var canvas = $('view');
  var renderer = new THREE.WebGLRenderer({ canvas: canvas, antialias: true, alpha: true, preserveDrawingBuffer: true });
  renderer.setPixelRatio(Math.min(window.devicePixelRatio || 1, 2));
  renderer.outputEncoding = THREE.sRGBEncoding;
  renderer.toneMapping = THREE.ACESFilmicToneMapping;
  renderer.toneMappingExposure = 1.18;
  renderer.physicallyCorrectLights = true;
  renderer.shadowMap.enabled = true;
  renderer.shadowMap.type = THREE.PCFShadowMap;      // (this one honours shadow.radius)
  renderer.setClearColor(0x000000, 0);
  var scene = new THREE.Scene();
  var camera = new THREE.PerspectiveCamera(32, 1, 0.05, 200);

  (function environment() {                          // what the board reflects: a bright ceiling, two softboxes, a dark floor
    var c = document.createElement('canvas'); c.width = 1024; c.height = 512;
    var g = c.getContext('2d'), sky = g.createLinearGradient(0, 0, 0, 512);
    sky.addColorStop(0, '#FFFFFF'); sky.addColorStop(0.42, '#C9CED6'); sky.addColorStop(0.5, '#8E949D'); sky.addColorStop(1, '#3A3D43');
    g.fillStyle = sky; g.fillRect(0, 0, 1024, 512);
    g.fillStyle = '#FFFFFF'; g.fillRect(150, 110, 190, 120); g.fillRect(650, 90, 230, 130);
    g.fillStyle = 'rgba(255,244,230,.9)'; g.fillRect(440, 150, 90, 60);
    var tex = new THREE.CanvasTexture(c);
    tex.mapping = THREE.EquirectangularReflectionMapping; tex.encoding = THREE.sRGBEncoding;
    var pm = new THREE.PMREMGenerator(renderer);
    scene.environment = pm.fromEquirectangular(tex).texture;
    tex.dispose(); pm.dispose();
  })();

  // The key light is a softbox, not a point: ten lights spread over its face, each casting its own shadow.
  // Together they give what a studio gives: a shadow that is sharp where the box stands and soft far from it.
  var KEYS = [];
  for (var kn = 0; kn < 10; kn++) {
    var kl = new THREE.DirectionalLight(0xffffff, 0.25);
    kl.castShadow = true; kl.shadow.mapSize.set(1024, 1024);
    kl.shadow.bias = -0.0008; kl.shadow.normalBias = 0.012; kl.shadow.radius = 5;
    scene.add(kl); scene.add(kl.target); KEYS.push(kl);
  }
  var fill = new THREE.DirectionalLight(0xDDE8FF, 0.6); scene.add(fill);
  var rim = new THREE.DirectionalLight(0xFFF1DD, 0.6); scene.add(rim);
  var amb = new THREE.HemisphereLight(0xFFFFFF, 0x8B8F96, 0.3); scene.add(amb);

  // The floor only shows shadow. three.js multiplies the lights' shadows together (in the shade of ANY light =
  // black), which turns ten soft lights back into one hard shadow: here they are averaged instead.
  var floorMat = new THREE.ShadowMaterial({ opacity: 0.3 });
  floorMat.onBeforeCompile = function (sh) {
    sh.fragmentShader = sh.fragmentShader.replace('#include <shadowmask_pars_fragment>', [
      'float getShadowMask() {',
      '  float shadow = 0.0; float n = 0.0;',
      '  #ifdef USE_SHADOWMAP',
      '  #if NUM_DIR_LIGHT_SHADOWS > 0',
      '  DirectionalLightShadow directionalLight;',
      '  #pragma unroll_loop_start',
      '  for ( int i = 0; i < NUM_DIR_LIGHT_SHADOWS; i ++ ) {',
      '    directionalLight = directionalLightShadows[ i ];',
      '    shadow += receiveShadow ? getShadow( directionalShadowMap[ i ], directionalLight.shadowMapSize, directionalLight.shadowBias, directionalLight.shadowRadius, vDirectionalShadowCoord[ i ] ) : 1.0;',
      '    n += 1.0;',
      '  }',
      '  #pragma unroll_loop_end',
      '  #endif',
      '  #endif',
      '  return n > 0.0 ? shadow / n : 1.0;',
      '}'].join(NL));
  };
  var floor = new THREE.Mesh(new THREE.PlaneGeometry(80, 80), floorMat);
  floor.rotation.x = -Math.PI / 2; floor.receiveShadow = true; scene.add(floor);

  // ───────────── the die ─────────────
  var die = null;      // {W, H (page mm), cut:[{pts,closed}], crease:[...], mask, groups, K, ...}
  var model = new THREE.Group(); scene.add(model);     // turn / tilt
  var seat = new THREE.Group(); model.add(seat);       // puts the folded box on the floor

  function parseSvg(text) {
    var m = /viewBox="([^"]+)"/.exec(text), vb = m ? m[1].trim().split(/[\s,]+/).map(Number) : [0, 0, 100, 100];
    var out = { W: vb[2], H: vb[3], cut: [], crease: [] };
    var re = /<g id="(\w+)"[^>]*>([\s\S]*?)<\/g>/g, g;
    while ((g = re.exec(text))) {
      var lay = g[1] === 'CutContour' ? out.cut : g[1] === 'Crease' ? out.crease : null;
      if (!lay) continue;
      var pd = / d="([^"]+)"/g, d;
      while ((d = pd.exec(g[2]))) {
        var tok = d[1].match(/[MLCZ]|-?[\d.]+(?:e-?\d+)?/g) || [], cur = null, cmd = '', i = 0;
        while (i < tok.length) {
          var t = tok[i];
          if (/[MLCZ]/.test(t)) { cmd = t; i++; if (t === 'Z' && cur) { cur.closed = true; cur = null; } continue; }
          if (cmd === 'M') { cur = { pts: [[+tok[i], +tok[i + 1]]], closed: false }; lay.push(cur); i += 2; cmd = 'L'; }
          else if (cmd === 'L') { if (cur) cur.pts.push([+tok[i], +tok[i + 1]]); i += 2; }
          else if (cmd === 'C') {                                   // a curve: flattened, the fold engine needs points
            var p0 = cur.pts[cur.pts.length - 1], c = [+tok[i], +tok[i + 1], +tok[i + 2], +tok[i + 3], +tok[i + 4], +tok[i + 5]];
            for (var s = 1; s <= 10; s++) { var u = s / 10, v = 1 - u;
              cur.pts.push([v * v * v * p0[0] + 3 * v * v * u * c[0] + 3 * v * u * u * c[2] + u * u * u * c[4], v * v * v * p0[1] + 3 * v * v * u * c[1] + 3 * v * u * u * c[3] + u * u * u * c[5]]); }
            i += 6;
          } else i++;
        }
      }
    }
    return out;
  }
  function segsOf(paths) {
    var s = [];
    paths.forEach(function (p) { for (var i = 0; i + 1 < p.pts.length; i++) s.push([p.pts[i][0], p.pts[i][1], p.pts[i + 1][0], p.pts[i + 1][1]]);
      if (p.closed && p.pts.length > 2) { var a = p.pts[p.pts.length - 1], b = p.pts[0]; s.push([a[0], a[1], b[0], b[1]]); } });
    return s;
  }

  // Panels, straight from the drawing. Every knife line and every crease is drawn on a fine grid; the outside is
  // flooded in from the corner, and what is left is board. On the board, each patch walled in by knife and crease
  // lines is one stiff panel — whatever its shape, whatever angle its edges run at. A crease with a panel on each
  // side is the hinge between them.
  function makeMask(d) {
    var ppm = Math.min(5, Math.sqrt(4e6 / (d.W * d.H))), w = Math.ceil(d.W * ppm), h = Math.ceil(d.H * ppm), N = w * h;
    function raster(paths) {
      var c = document.createElement('canvas'); c.width = w; c.height = h;
      var g = c.getContext('2d'); g.fillStyle = '#000'; g.fillRect(0, 0, w, h); g.strokeStyle = '#fff'; g.lineWidth = 1.7; g.lineCap = 'round'; g.lineJoin = 'round';
      g.beginPath();
      paths.forEach(function (p) { g.moveTo(p.pts[0][0] * ppm, p.pts[0][1] * ppm); for (var i = 1; i < p.pts.length; i++) g.lineTo(p.pts[i][0] * ppm, p.pts[i][1] * ppm); if (p.closed) g.closePath(); });
      g.stroke();
      var px = g.getImageData(0, 0, w, h).data, out = new Uint8Array(N);
      for (var n = 0; n < N; n++) if (px[n * 4] > 90) out[n] = 1;
      return out;
    }
    var cut = raster(d.cut), cr = raster(d.crease), out = new Uint8Array(N), stack = [0], n, x, y, q;
    while (stack.length) {                                           // the outside
      q = stack.pop(); if (out[q] || cut[q]) continue; out[q] = 1; x = q % w; y = (q - x) / w;
      if (x > 0) stack.push(q - 1); if (x < w - 1) stack.push(q + 1); if (y > 0) stack.push(q - w); if (y < h - 1) stack.push(q + w);
    }
    var board = new Uint8Array(N);
    for (n = 0; n < N; n++) board[n] = (!out[n] && !cut[n]) ? 1 : 0;
    for (n = 0; n < N; n++) if (cut[n]) { x = n % w; y = (n - x) / w;      // a knife pixel with board beside it is board (a slit, the blank's edge)
      for (var dy = -2; dy <= 2 && !board[n]; dy++) for (var dx = -2; dx <= 2; dx++) { var xx = x + dx, yy = y + dy; if (xx >= 0 && yy >= 0 && xx < w && yy < h && !out[yy * w + xx] && !cut[yy * w + xx]) { board[n] = 2; break; } } }
    // A crease is often drawn a few millimetres short of the knife (a tuck flap's crease stops at its lock slits).
    // The fold does not stop there: each crease is carried on, straight, until it meets a knife, another crease or
    // the edge of the board — otherwise the two panels would be one through the gap.
    var cr0 = cr.slice(), ext = [];                                  // (stop at creases as DRAWN, not at our own extension)
    segsOf(d.crease).forEach(function (s) {
      var L = Math.hypot(s[2] - s[0], s[3] - s[1]); if (L < 0.3) return;
      [[s[2], s[3], (s[2] - s[0]) / L, (s[3] - s[1]) / L], [s[0], s[1], (s[0] - s[2]) / L, (s[1] - s[3]) / L]].forEach(function (e) {
        for (var st = 0.5; st < 9 * ppm; st += 0.5) {
          var px = Math.round(e[0] * ppm + e[2] * st), py = Math.round(e[1] * ppm + e[3] * st);
          if (px < 1 || py < 1 || px >= w - 1 || py >= h - 1) break;
          var p = py * w + px;
          if (!board[p] || cut[p]) break;
          if (cr0[p] && st > 3.5) break;
          ext.push(p, p + 1, p + w);
        }
      });
    });
    ext.forEach(function (p) { cr[p] = 1; });
    var id = new Uint16Array(N), regs = [null];
    for (n = 0; n < N; n++) {
      if (id[n] || !board[n] || cut[n] || cr[n]) continue;
      var r = { id: regs.length, px: 0, x0: w, y0: h, x1: 0, y1: 0, links: [] }; regs.push(r); stack = [n];
      while (stack.length) {
        q = stack.pop(); if (id[q] || !board[q] || cut[q] || cr[q]) continue; id[q] = r.id; r.px++;
        x = q % w; y = (q - x) / w; if (x < r.x0) r.x0 = x; if (x > r.x1) r.x1 = x; if (y < r.y0) r.y0 = y; if (y > r.y1) r.y1 = y;
        if (x > 0) stack.push(q - 1); if (x < w - 1) stack.push(q + 1); if (y > 0) stack.push(q - w); if (y < h - 1) stack.push(q + w);
      }
    }
    for (var pass = 0; pass < 4; pass++) {                           // the lines themselves belong to the panel beside them
      var add = [];
      for (n = 0; n < N; n++) if (!id[n] && board[n]) { x = n % w;
        var v = (x > 0 && id[n - 1]) || (x < w - 1 && id[n + 1]) || (n >= w && id[n - w]) || (n < N - w && id[n + w]); if (v) add.push(n, v); }
      for (var a = 0; a < add.length; a += 2) { id[add[a]] = add[a + 1]; var rr = regs[add[a + 1]]; x = add[a] % w; y = (add[a] - x) / w; if (x < rr.x0) rr.x0 = x; if (x > rr.x1) rr.x1 = x; if (y < rr.y0) rr.y0 = y; if (y > rr.y1) rr.y1 = y; }
    }
    d.ppm = ppm; d.rw = w; d.rh = h; d.rid = id; d.regs = regs;
    d.region = function (mx, my) { var ix = Math.round(mx * ppm), iy = Math.round(my * ppm); return ix >= 0 && iy >= 0 && ix < w && iy < h ? id[iy * w + ix] : 0; };
    d.board = function (mx, my) { return d.region(mx, my) > 0; };
  }

  function buildPanels(d) {
    var ppm = d.ppm, bb = [1e9, 1e9, -1e9, -1e9];
    segsOf(d.cut).forEach(function (s) { bb[0] = Math.min(bb[0], s[0], s[2]); bb[1] = Math.min(bb[1], s[1], s[3]); bb[2] = Math.max(bb[2], s[0], s[2]); bb[3] = Math.max(bb[3], s[1], s[3]); });
    d.bb = bb;
    var groups = [];
    d.regs.forEach(function (r) { if (!r) return;
      r.area = r.px / (ppm * ppm); r.bb = [r.x0 / ppm, r.y0 / ppm, (r.x1 + 1) / ppm, (r.y1 + 1) / ppm]; r.speck = r.area < 6; groups.push(r); });
    // hinges: walk every crease; where it has one panel on its left and another on its right, those two are hinged on it
    var hk = {};
    segsOf(d.crease).forEach(function (s) {
      var L = Math.hypot(s[2] - s[0], s[3] - s[1]); if (L < 0.3) return;
      var ux = (s[2] - s[0]) / L, uy = (s[3] - s[1]) / L;
      if (ux < -1e-9 || (Math.abs(ux) < 1e-9 && uy < 0)) { ux = -ux; uy = -uy; }          // one direction per line
      var nx = -uy, ny = ux, off = 0.7, ang = Math.round(Math.atan2(uy, ux) * 180 / Math.PI), dist = Math.round((s[0] * nx + s[1] * ny) / 0.25);
      for (var t = 0.25; t < L; t += 0.5) {
        var px = s[0] + (s[2] - s[0]) * t / L, py = s[1] + (s[3] - s[1]) * t / L;
        var a = d.region(px + nx * off, py + ny * off), b = d.region(px - nx * off, py - ny * off);
        if (!a || !b || a === b) continue;
        var k = Math.min(a, b) + '_' + Math.max(a, b) + '_' + ang + '_' + dist, e = hk[k], along = px * ux + py * uy;
        if (!e) e = hk[k] = { a: a, b: b, ux: ux, uy: uy, px: px, py: py, lo: along, hi: along, len: 0 };
        e.len += 0.5; if (along < e.lo) e.lo = along; if (along > e.hi) e.hi = along;
      }
    });
    var bestOf = {};
    Object.keys(hk).forEach(function (k) { var e = hk[k], pk = Math.min(e.a, e.b) + '_' + Math.max(e.a, e.b); if (!bestOf[pk] || e.len > bestOf[pk].len) bestOf[pk] = e; });
    Object.keys(bestOf).forEach(function (pk) { var e = bestOf[pk];
      // the hinge as a line: its middle point, its direction, which way it mostly runs, and where it sits
      var base = e.px * e.ux + e.py * e.uy, mid = (e.lo + e.hi) / 2 - base;
      e.mx = e.px + e.ux * mid; e.my = e.py + e.uy * mid; e.v = Math.abs(e.uy) > Math.abs(e.ux); e.c = e.v ? e.mx : e.my;
      d.regs[e.a].links.push(e); d.regs[e.b].links.push(e); });
    d.groups = groups;
  }

  // The fold tree: from the biggest panel of each piece outwards, panel by panel through the creases.
  function isDiag(e) { return !!e && e.len >= 2 && Math.abs(e.ux) > 0.15 && Math.abs(e.uy) > 0.15; }
  function buildTree(d) {
    var S = style(), R = d.regs, pieces = [];
    // the pieces first: everything joined through creases is one piece (a two-piece die may hold two kinds of box)
    var comp = {}, comps = [];
    d.groups.forEach(function (g0) {
      if (g0.speck || comp[g0.id]) return;
      var c = { all: [], fam: S.fam }, stack = [g0]; comp[g0.id] = c;
      while (stack.length) { var g = stack.pop(); c.all.push(g);
        g.links.forEach(function (e) { if (e.len < 2) return; var o = R[e.a === g.id ? e.b : e.a]; if (o.speck || comp[o.id]) return; comp[o.id] = c; stack.push(o); }); }
      comps.push(c);
    });
    // a petal cover and its carton: the piece with the pleated corners is the cover, the other is a tuck carton
    if (S.cover) comps.forEach(function (c) { c.cover = c.all.some(function (g) { return g.links.some(isDiag); }); c.fam = c.cover ? 'tray' : 'tubeV'; });
    comps.forEach(function (c) {
      var fam = c.fam, tube = fam === 'tubeV' || fam === 'tubeH';
      // a tube starts from one of its body panels — the biggest patch that has a crease running the tube's way.
      // (On a full-overlap case the closing flaps are bigger than the walls; starting from a flap folds nonsense.)
      var bodyish = function (g) { return g.links.some(function (e) { return e.len >= 2 && e.v === (fam === 'tubeV'); }) && g.links.length >= 2; };
      var order = c.all.slice().sort(function (a, b) { return (tube ? (bodyish(b) ? 1 : 0) - (bodyish(a) ? 1 : 0) : 0) || b.area - a.area; });
      var root = order[0];
      // a cover's top is the panel with a wall on every side, however deep those walls are
      if (c.cover || S.hub) { var sides = function (g) { return g.links.filter(function (e) { return e.len >= 2 && (Math.abs(e.ux) < 0.02 || Math.abs(e.uy) < 0.02); }).length; }; order.forEach(function (g) { if (sides(g) > sides(root)) root = g; }); }
      // a box whose lid is as big as its base: the base is the one lower down the sheet
      if (S.low) order.forEach(function (g) { if (g.area >= 0.85 * order[0].area && g.bb[1] > root.bb[1]) root = g; });
      var piece = { root: root, all: [root], fam: fam, cover: !!c.cover, rank: tube && bodyish(root) ? 1 : 0 }, seen = {};
      root.parent = null; root.depth = 0; root.kids = []; seen[root.id] = 1;
      // a panel hangs from the LONGEST crease that reaches it; creases shorter than 2 mm hinge nothing
      for (;;) {
        var best = null;
        piece.all.forEach(function (g) { g.links.forEach(function (e) {
          if (e.len < 2) return; var o = R[e.a === g.id ? e.b : e.a]; if (seen[o.id] || o.speck) return;
          // (round a foot, every wall hangs from the foot itself, however long the creases to its neighbours are)
          var w = e.len + (S.hub && g === root ? 1e6 : 0);
          if (!best || w > best.w) best = { e: e, from: g, to: o, w: w }; }); });
        if (!best) break;
        var o = best.to; seen[o.id] = 1; o.parent = best.from; o.hinge = best.e; o.depth = best.from.depth + 1; o.kids = []; best.from.kids.push(o); piece.all.push(o);
      }
      piece.area = piece.all.reduce(function (s, g) { return s + g.area; }, 0);
      pieces.push(piece);
    });
    pieces.sort(function (a, b) { return (a.cover ? 1 : 0) - (b.cover ? 1 : 0) || b.rank - a.rank || b.root.area - a.root.area; });
    var biggest = pieces.reduce(function (m, p) { return Math.max(m, p.area); }, 0);
    // slivers of waste are not pieces; nor is the slug of a punched hole (a hang slot, a lock slot): a patch with
    // no crease anywhere, small beside the blank
    pieces = pieces.filter(function (p) { return p.area > 60 && !(p.all.length === 1 && p.area < 0.3 * biggest); });
    d.pieces = pieces;
    pieces.forEach(function (p, pn) {
      var fam = p.fam, root = p.root, bodyV = fam === 'tubeV', rc = [(root.bb[0] + root.bb[2]) / 2, (root.bb[1] + root.bb[3]) / 2];
      p.speed = 1; p.lean = 0; p.spin = 0;
      p.all.forEach(function (g) {
        g.piece = pn; g.lid = false; g.angle = 90; g.t0 = 0; g.t1 = 1; g.main = false; g.end = ''; g.fn = null; g.hide = false;
        if (!g.parent) { g.role = 'root'; return; }
        if (fam === 'tubeV' || fam === 'tubeH') {
          // the body is the row of panels joined by creases running the tube's way; everything hanging off it is a closure
          var body = true, q = g, first = null;
          while (q.parent) { if (q.hinge.v !== bodyV) { body = false; first = q; } q = q.parent; }
          g.role = body ? 'body' : 'closure';
          if (!body) { g.end = first.hinge.c < (bodyV ? rc[1] : rc[0]) ? 'top' : 'bottom'; g.lid = g.end === 'top';
            g.main = first.hinge.len >= 0.8 * (bodyV ? (root.bb[2] - root.bb[0]) : (root.bb[3] - root.bb[1])); }
        } else g.role = 'wall';
      });
      if (fam === 'tray' && !S.clam && !S.pail && !p.cover) {
        // a panel nearly as big as the base, out beyond a wall, is the lid — with everything that hangs from it
        root.kids.forEach(function (k) {
          var walk = function (q, inLid) { var now = inLid || (q !== k && q.area >= 0.55 * root.area); q.lid = now; q.kids.forEach(function (x) { walk(x, now); }); };
          walk(k, false);
        });
      }
      // when each panel folds: 0..1 forms the box, 1..2 closes the lid
      p.all.forEach(function (g) {
        if (!g.parent) return;
        if (g.lid) {
          var dl = 0, q = g; while (q.parent && q.parent.lid) { dl++; q = q.parent; }
          if (fam === 'tray') { g.t0 = 1 + Math.min(0.5, dl * 0.28); g.t1 = Math.min(2, g.t0 + 0.6); }
          else { var mainLid = g.main || (g.parent && g.parent.lid && g.parent.main); g.t0 = mainLid ? 1.38 : 1.0; g.t1 = g.t0 + (mainLid ? 0.6 : 0.5); }
        } else if (g.role === 'body') { g.t0 = Math.min(0.42, (g.depth - 1) * 0.14); g.t1 = g.t0 + 0.42; }
        else if (g.role === 'closure') { g.t0 = g.main ? 0.74 : 0.6; g.t1 = g.t0 + 0.26; }
        else { g.t0 = Math.min(0.55, (g.depth - 1) * 0.2); g.t1 = Math.min(1, g.t0 + 0.42); }
      });
      if (S.gable) gableRule(d, p);
      if (S.flatTabs) flatTabRule(p);
      if (S.taper) taperRule(p);
      if (S.bag) bagRule(d, p);
      if (S.pail) pailRule(d, p);
      if (S.roll) rollRule(p);
      if (S.web) webRule(p);
      if (S.clam) clamRule(d, p);
      if (p.cover) coverRule(p);
      if (S.cover && !p.cover) p.speed = 2;                 // the carton is made and shut before its cover comes down
      p.hasLid = !!S.clam || p.all.some(function (g) { return g.lid; });
    });
    if (S.fam === 'warp') pillowPlan(d);
    d.hasLid = S.fam === 'warp' || pieces.some(function (p) { return p.hasLid; }) || (!!S.twoPiece && pieces.length > 1);
    d.canFold = S.fam !== 'flat' && pieces.length > 0 && (S.fam === 'warp' ? !!d.pillow : pieces[0].all.length > 2);
  }

  // ───────────── folds that are not a plain right angle ─────────────
  // a panel's angle over the fold slider, as stops: [[at, degrees], …], eased between
  function keys(k) {
    return function (T) {
      if (T <= k[0][0]) return k[0][1];
      for (var i = 1; i < k.length; i++) if (T <= k[i][0]) return k[i - 1][1] + (k[i][1] - k[i - 1][1]) * ease((T - k[i - 1][0]) / (k[i][0] - k[i - 1][0]));
      return k[k.length - 1][1];
    };
  }
  var DEG = 180 / Math.PI;
  function across(g) { var e = g.hinge; return e.v ? g.bb[2] - g.bb[0] : g.bb[3] - g.bb[1]; }       // how far a panel reaches from its crease
  function parallel(a, b) { return Math.abs(a.ux * b.ux + a.uy * b.uy) > 0.95; }

  // Carry box (gable top): the two roof panels lean in until their handle panels meet in the middle, and the
  // handles stand up together. The triangular ends go in first, under the roof.
  function gableRule(d, p) {
    p.all.forEach(function (g) {
      if (!g.parent || !g.lid) return;
      if (g.hinge.len < 5 && g.area < 0.1 * p.root.area) { g.hide = true; return; }            // the slug of a slot, still on a thread of crease
      if (g.parent.lid) return;
      if (!g.main) { g.fn = keys([[1.0, 0], [1.4, 97]]); return; }
      var side = null;                                                                          // the wall beside this one: its width is the box's depth
      g.parent.links.forEach(function (e) { if (e.v !== g.hinge.v) return; var o = d.regs[e.a === g.parent.id ? e.b : e.a]; if (!o.lid && (o.role === 'body' || o.role === 'root') && (!side || o.area > side.area)) side = o; });
      var half = side ? (side.bb[2] - side.bb[0]) / 2 : across(g), s = across(g), th = 90;
      if (s > half) th = Math.asin(Math.max(0, half - 0.3) / s) * DEG;
      g.fn = keys([[1.3, 0], [1.95, th]]);
      g.kids.forEach(function (k) {
        if (parallel(k.hinge, g.hinge) && k.area > 0.2 * g.area) { k.fn = keys([[1.3, 0], [1.95, -th]]); k.kids.forEach(function (x) { x.fn = keys([[0, 0]]); }); }
        else k.fn = keys([[0, 0]]);
      });
    });
  }

  // Roll-over wall: the outer half of a wall rolls right over, down the inside of the wall, and holds the ears.
  function rollRule(p) {
    p.all.forEach(function (g) {
      if (!g.parent || g.lid || !g.parent.parent || g.parent.lid) return;
      if (parallel(g.hinge, g.parent.hinge)) g.fn = keys([[0.35, 0], [0.95, 176]]);
    });
  }

  // Webbed corner (cake box): the square between two walls is creased corner to corner. As the walls rise the
  // two triangles close on each other, pointing into the box; then the doubled web is pressed against a wall.
  function webAngles(th) {                         // walls at th (radians) → [first triangle from its wall, second from the first], degrees
    var c = Math.cos(th), s = Math.sin(th), Rr = Math.sqrt(c * c + 2 * s * s), ph = Math.atan2(Math.SQRT2 * s, c) + Math.acos(Math.min(1, 1 / Rr));
    var a = -Math.cos(ph), z = Math.SQRT2 * Math.sin(ph);
    var eA = [-c, 0, s], eB = [0, -c, s], D = [a, a, z];
    var X = function (u, v) { return [u[1] * v[2] - u[2] * v[1], u[2] * v[0] - u[0] * v[2], u[0] * v[1] - u[1] * v[0]]; };
    var nA = X(eA, D), nB = X(D, eB), la = Math.hypot(nA[0], nA[1], nA[2]), lb = Math.hypot(nB[0], nB[1], nB[2]);
    var dot = la > 1e-9 && lb > 1e-9 ? (nA[0] * nB[0] + nA[1] * nB[1] + nA[2] * nB[2]) / (la * lb) : 1;
    return [ph * DEG, Math.acos(Math.max(-1, Math.min(1, dot))) * DEG];
  }
  function webRule(p) {
    p.all.forEach(function (g) {
      if (!g.parent || !isDiag(g.hinge) || !g.parent.parent) return;
      var tri = g.parent, wall = tri.parent;
      var wallAt = function (T) { return (Math.PI / 2) * ease((T - wall.t0) / (wall.t1 - wall.t0)); };
      tri.fn = function (T) { var a = webAngles(wallAt(T))[0]; return a + (173 - a) * ease((T - 0.5) / 0.4); };
      g.fn = function (T) { return -Math.min(176, webAngles(wallAt(T))[1]); };
    });
  }

  // How much a wall widens away from its crease, as an angle (0 = square sides). Measured on the panel itself.
  function flareOf(d, g, e) {
    var nx = -e.uy, ny = e.ux, ppm = d.ppm, W = d.rw, cx = (g.bb[0] + g.bb[2]) / 2, cy = (g.bb[1] + g.bb[3]) / 2, pts = [], tmax = 0;
    if ((cx - e.mx) * nx + (cy - e.my) * ny < 0) { nx = -nx; ny = -ny; }
    for (var y = g.y0; y <= g.y1; y += 2) for (var x = g.x0; x <= g.x1; x += 2) if (d.rid[y * W + x] === g.id) {
      var t = (x / ppm - e.mx) * nx + (y / ppm - e.my) * ny, s = (x / ppm - e.mx) * e.ux + (y / ppm - e.my) * e.uy; pts.push(t, s); if (t > tmax) tmax = t; }
    var lo = [1e9, 1e9], hi = [-1e9, -1e9];
    for (var i = 0; i < pts.length; i += 2) { var f = pts[i] / tmax, k = f > 0.2 && f < 0.3 ? 0 : f > 0.7 && f < 0.8 ? 1 : -1; if (k < 0) continue; if (pts[i + 1] < lo[k]) lo[k] = pts[i + 1]; if (pts[i + 1] > hi[k]) hi[k] = pts[i + 1]; }
    if (hi[0] < lo[0] || hi[1] < lo[1] || tmax < 2) return 0;
    return Math.max(0, Math.atan2(((hi[1] - lo[1]) - (hi[0] - lo[0])) / 2, 0.5 * tmax));
  }
  // Clamshell (burger box): two tapered trays joined at the back. A tapered wall does not stand square: it
  // leans out just far enough for its slanted side to meet its neighbour's. The lid tray swings over on the
  // crease between the two back walls, and the front flap comes up over it and tucks in.
  function clamRule(d, p) {
    var base = p.root, top = null;
    p.all.forEach(function (g) { if (g !== base && g.parent && (!top || g.area > top.area)) top = g; });
    if (!top || !top.parent || top.parent.parent === null) return;
    var back2 = top.parent, back1 = back2.parent;                    // lid's back wall, base's back wall
    var lean = function (own, nb) { return Math.acos(Math.max(0, Math.min(1, Math.sin(nb) / Math.cos(own)))) * DEG; };
    var tray = function (walls) {                                    // [{g, e}] → each wall's angle, from its own flare and its neighbours'
      walls.forEach(function (w) { w.f = flareOf(d, w.g, w.e); });
      walls.forEach(function (w) { var n = 0, sum = 0; walls.forEach(function (o) { if (o !== w && !parallel(o.e, w.e)) { sum += o.f; n++; } }); w.g.th = lean(w.f, n ? sum / n : 0); });
      walls.forEach(function (w) { var n = 0, sum = 0; walls.forEach(function (o) { if (o !== w && !parallel(o.e, w.e)) { sum += o.g.th; n++; } }); w.g.nb = n ? sum / n : 90; });
    };
    var bw = base.kids.map(function (k) { return { g: k, e: k.hinge }; }); tray(bw);
    var tw = top.kids.filter(function (k) { return !isDiag(k.hinge); }).map(function (k) { return { g: k, e: k.hinge }; }); tw.push({ g: back2, e: top.hinge }); tray(tw);
    var tab = function (w) { w.kids.forEach(function (k) { if (isDiag(k.hinge)) k.fn = keys([[0.4, 0], [0.85, Math.acos(Math.cos(w.th / DEG) * Math.cos(w.nb / DEG)) * DEG + 1.5]]); }); };
    var front1 = null, front2 = null;
    base.kids.forEach(function (k) { k.fn = keys([[0, 0], [0.45, k.th]]); tab(k); if (k !== back1 && k.kids.some(function (x) { return parallel(x.hinge, k.hinge); })) front1 = k; });
    top.kids.forEach(function (k) { if (isDiag(k.hinge)) return; k.fn = keys([[0.15, 0], [0.6, k.th]]); tab(k); if (parallel(k.hinge, top.hinge)) front2 = k; });
    tab(back2);
    var shut = 180 - back1.th - back2.th - 0.8;
    back2.fn = keys([[0.25, 0], [1, shut - 100], [1.7, shut]]);
    top.fn = keys([[0.15, 0], [0.6, back2.th]]);
    if (front1 && front2) front1.kids.forEach(function (k) {
      if (!parallel(k.hinge, front1.hinge)) return;
      k.fn = keys([[1.5, 0], [1.85, 180 - front1.th - front2.th - 1.5]]);
      k.kids.forEach(function (x) { x.fn = keys([[1.75, 0], [2, front2.th + 4]]); });
    });
  }
  // The clamshell's lid front carries its two glue wings with no crease drawn between (thin board just bends
  // there). They fold where the back wall's wings do: on the line from the corner to the end of the free edge.
  function clamCreases(d) {
    var hs = segsOf(d.crease).filter(function (s) { return Math.abs(s[1] - s[3]) < 0.05 && Math.abs(s[0] - s[2]) > 5; });
    if (!hs.length) return;
    var yh = hs.reduce(function (m, s) { return Math.min(m, s[1]); }, 1e9), xa = 1e9, xb = -1e9, yt = 1e9, xl = 1e9, xr = -1e9;
    hs.forEach(function (s) { if (Math.abs(s[1] - yh) < 0.5) { xa = Math.min(xa, s[0], s[2]); xb = Math.max(xb, s[0], s[2]); } });
    d.cut.forEach(function (c) { c.pts.forEach(function (q) { if (q[1] < yt) yt = q[1]; }); });
    d.cut.forEach(function (c) { c.pts.forEach(function (q) { if (q[1] < yt + 0.3) { xl = Math.min(xl, q[0]); xr = Math.max(xr, q[0]); } }); });
    if (!(yt < yh - 5) || !(xl < xa) || !(xr > xb)) return;
    d.crease.push({ pts: [[xa, yh], [xl, yt]], closed: false }, { pts: [[xb, yh], [xr, yt]], closed: false });
  }

  // The roll-over flap at the lid's front edge is wider than the box, again with no crease drawn: its two ends
  // wrap round the front corners. They fold on the lid's own side creases, carried on to the flap's edge.
  function earCreases(d) {
    var hs = segsOf(d.crease).filter(function (s) { return Math.abs(s[1] - s[3]) < 0.05 && Math.abs(s[0] - s[2]) > 5; });
    if (!hs.length) return;
    var yh = hs.reduce(function (m, s) { return Math.min(m, s[1]); }, 1e9), xa = 1e9, xb = -1e9, yt = 1e9;
    hs.forEach(function (s) { if (Math.abs(s[1] - yh) < 0.5) { xa = Math.min(xa, s[0], s[2]); xb = Math.max(xb, s[0], s[2]); } });
    d.cut.forEach(function (c) { c.pts.forEach(function (q) { if (q[1] < yt) yt = q[1]; }); });
    if (!(yt < yh - 5)) return;
    d.crease.push({ pts: [[xa, yh], [xa, yt]], closed: false }, { pts: [[xb, yh], [xb, yt]], closed: false });
  }

  // Crash-lock bottom: the glue tab at the end of each big flap is stuck to the small flap beside it; once
  // the carton is squared up it lies flat in the bottom with them.
  function flatTabRule(p) {
    p.all.forEach(function (g) { if (g.parent && g.role === 'closure' && isDiag(g.hinge)) g.fn = keys([[0, 0]]); });
  }

  // Tapered tub (popcorn box): the walls lean, so its corners are not square and its blank is a fan. The
  // corner angle and the bottom's angle both come from how far apart a wall's two side creases spread.
  function taperRule(p) {
    var root = p.root, hs = root.links.filter(function (e) { return e.len >= 2 && e.v; });
    if (hs.length < 2) return;
    var up = function (e) { return e.uy > 0 ? [-e.ux, -e.uy] : [e.ux, e.uy]; }, a = up(hs[0]), b = up(hs[1]);
    var phi = Math.acos(Math.max(-1, Math.min(1, a[0] * b[0] + a[1] * b[1]))) / 2, tp = Math.tan(phi);
    var corner = Math.acos(Math.min(1, tp * tp)) * DEG, beta = Math.asin(Math.min(1, tp));
    p.lean = beta; p.spin = Math.atan2(a[0] + b[0], -(a[1] + b[1]));
    p.all.forEach(function (g) {
      if (!g.parent) return;
      g.fn = keys([[g.t0, 0], [g.t1, g.role === 'body' ? corner : 90 - beta * DEG]]);
    });
  }

  // Carry bag. Most of its creases are only there so the finished bag can lie flat (the gusset's centre line,
  // the V at its foot, the line W/2 above the bottom): in the open bag they stay flat. The top is turned over
  // inside; the bottom is folded in like the end of a parcel — gussets first, then the long flaps over them,
  // their corners tucked under as triangles.
  function bagRule(d, p) {
    var hs = segsOf(d.crease), ys = [], centre = [], near = function (v, w) { return Math.abs(v - w) < 1; };
    hs.forEach(function (s) { if (Math.abs(s[1] - s[3]) < 0.05 && Math.abs(s[0] - s[2]) > 5 && !ys.some(function (y) { return near(y, s[1]); })) ys.push(s[1]); });
    ys.sort(function (a, b) { return a - b; });
    if (ys.length < 3) return;
    var y0 = ys[0], yB = ys[ys.length - 1], yV = ys[ys.length - 2], xs = {}, xmin = 1e9, mid = (d.bb[0] + d.bb[2]) / 2;
    hs.forEach(function (s) { if (Math.abs(s[0] - s[2]) < 0.05 && Math.abs(s[1] - s[3]) > 5) { var k = Math.round(s[0] * 2); xs[k] = Math.max(xs[k] || -1e9, s[1], s[3]); } });
    Object.keys(xs).forEach(function (k) { if (xs[k] < yB - 1) centre.push(k / 2); else xmin = Math.min(xmin, k / 2); });
    var isCentre = function (x) { return centre.some(function (c) { return near(c, x); }); };
    p.all.forEach(function (g) {
      g.lid = false;
      if (!g.parent) return;
      var e = g.hinge, horiz = Math.abs(e.uy) < 0.05, vert = Math.abs(e.ux) < 0.05, k;
      if (horiz) {
        if (near(e.my, y0)) k = [[0, 0], [0.3, 178]];
        else if (near(e.my, yB)) k = isCentre(e.mx) ? [[0.6, 0], [0.85, 92.5]] : [[0.75, 0], [1, e.mx < mid ? 91 : 89.6]];
        else k = [[0, 0]];
      } else if (vert) {
        if (isCentre(e.mx)) k = [[0, 0]];
        else if (e.my > yB) k = [[0.75, 0], [1, -177]];
        else if (e.my < y0) k = [[0, 0], [0.3, -90]];
        else k = [[0.25, 0], [0.7, near(e.mx, xmin) ? 90.8 : 90]];
      } else k = e.my > yB ? [[0.75, 0], [1, 177]] : [[0, 0]];
      g.fn = keys(k);
    });
  }

  // Takeaway pail: tapered walls round a foot, and nothing cut at the corners. The web between two walls is
  // creased down its middle; once the walls are up its two halves lie on each other, turned back flat against
  // a wall. Top: the two short flaps go down first, the long ones over them.
  function pailRule(d, p) {
    var base = p.root, walls = base.kids.map(function (k) { return { g: k, e: k.hinge }; });
    walls.forEach(function (w) { w.f = flareOf(d, w.g, w.e); });
    walls.forEach(function (w) { var n = 0, sum = 0; walls.forEach(function (o) { if (o !== w && !parallel(o.e, w.e)) { sum += o.f; n++; } }); w.th = Math.acos(Math.max(0, Math.min(1, Math.sin(n ? sum / n : 0) / Math.cos(w.f)))) * DEG; });
    var tops = [];
    walls.forEach(function (w) {
      w.g.fn = keys([[0, 0], [0.5, w.th]]);
      w.g.kids.forEach(function (k) {
        if (parallel(k.hinge, w.e)) { tops.push({ g: k, th: w.th }); return; }
        k.fn = keys([[0.25, 0], [0.8, -175]]);
        k.kids.forEach(function (x) { x.fn = keys([[0.25, 0], [0.8, 177]]); });
      });
    });
    tops.sort(function (a, b) { return a.g.area - b.g.area; });
    tops.forEach(function (t, n) {
      var shut = 180 - t.th, late = n >= tops.length / 2;
      t.g.lid = true;
      t.g.fn = keys(late ? [[1.4, 0], [2, shut - (n % 2 ? 0.2 : 1.0)]] : [[1, 0], [1.5, shut + 2.5]]);
      t.g.kids.forEach(function (x) { x.lid = true; x.fn = keys([[0, 0]]); });
    });
  }

  // Petal cover: its walls lean out like a skirt, and each corner's two leaves are gathered into a pleat.
  function coverRule(p) {
    p.root.kids.forEach(function (w) {
      w.fn = keys([[0, 0], [0.55, 72]]);
      w.kids.forEach(function (a) { a.fn = keys([[0.2, 0], [0.8, 38]]); a.kids.forEach(function (b) { b.fn = keys([[0.3, 0], [0.9, -150]]); }); });
    });
  }

  // Pillow box: nothing in it is a stiff panel. The sheet is folded double, glued into a flat sleeve, and when
  // the curved end flaps are pushed in the two faces bow apart. Each face becomes part of a cylinder; an end
  // flap is that cylinder mirrored in the plane its curved crease lies in. One number — how far the faces have
  // bowed — moves the whole box, exactly as it does in the hand.
  function pillowPlan(d) {
    var hs = segsOf(d.crease).filter(function (s) { return Math.abs(s[1] - s[3]) < 0.05 && Math.abs(s[0] - s[2]) > 20; });
    var ys = []; hs.forEach(function (s) { if (!ys.some(function (y) { return Math.abs(y - s[1]) < 0.5; })) ys.push(s[1]); }); ys.sort(function (a, b) { return a - b; });
    if (ys.length < 2) return;
    var y1 = ys[0], y2 = ys[1], xa = 1e9, xb = -1e9, w = y2 - y1, inset = 0;
    hs.forEach(function (s) { xa = Math.min(xa, s[0], s[2]); xb = Math.max(xb, s[0], s[2]); });
    d.crease.forEach(function (c) { c.pts.forEach(function (q) { if (Math.abs(q[1] - y1) > 1 && Math.abs(q[1] - y2) > 1 && Math.abs(q[1] - y2 - w) > 1 && q[0] < (xa + xb) / 2) inset = Math.max(inset, q[0] - xa); }); });
    if (inset < 1 || inset > w / 2) inset = w / 5;
    var lo = 0.01, hi = Math.PI / 2;                                  // the half-angle of a face's arc whose rise is the crease's inset
    for (var i = 0; i < 40; i++) { var m = (lo + hi) / 2; if (w * (1 - Math.cos(m)) / (2 * m) < inset) lo = m; else hi = m; }
    d.pillow = { y1: y1, y2: y2, xa: xa, xb: xb, w: w, d: inset, a: lo };
  }
  function pillowAt(P, x, y, rho, a, out) {
    var w = P.w, R = w / (2 * a), ca = Math.cos(a), Y, Z, zz = 0, sg = 1, lens = rho > Math.PI - 1e-4, lift = Math.sin(rho / 2), v, t, dd = P.d;
    if (y >= P.y1 && y <= P.y2) { v = y - P.y1 - w / 2; Y = R * Math.sin(v / R); zz = R * (Math.cos(v / R) - ca); Z = zz; }
    else if (y > P.y2) { t = y - P.y2; sg = -1; dd = P.d * 0.93;
      if (lens) { v = t - w / 2; Y = -R * Math.sin(v / R); zz = R * (Math.cos(v / R) - ca); Z = -zz - 0.2; }
      else { Y = w / 2 + t * Math.cos(rho); Z = -t * Math.sin(rho) - 0.2 * lift; } }
    else { t = P.y1 - y; sg = -1; dd = P.d * 0.93;
      if (lens) { v = w / 2 - t; Y = -R * Math.sin(v / R); zz = R * (Math.cos(v / R) - ca); Z = -zz - 0.1; }
      else { Y = -w / 2 - t * Math.cos(rho); Z = -t * Math.sin(rho) - 0.1 * lift; } }
    var X = x, s = R * (1 - ca);
    if (lens && s > 0.02) {                                           // past the plane of the curved crease: the flap, mirrored
      var end = x > (P.xa + P.xb) / 2 ? 1 : -1, xe = end > 0 ? P.xb : P.xa, tt = (x - xe) * end, N = Math.hypot(s, dd), dist = (tt * s + zz * dd) / N;
      if (dist > 0) { tt -= 2 * dist * s / N; var z2 = zz - 2 * dist * dd / N; X = xe + tt * end; Z = sg * z2 - (sg < 0 ? 0.2 : 0); }
    }
    out[0] = X; out[1] = Y; out[2] = Z;
  }
  var pv = [0, 0, 0];
  function warpPiece(p, T) {
    var P = die.pillow, K = die.K, rho = Math.PI * ease(Math.min(1, T)), a = Math.max(1e-3, P.a * ease(T - 1)), yc = P.y1 + P.w / 2;
    p.all.forEach(function (g) {
      if (!g.grid) return;
      var pos = g.mesh.geometry.attributes.position, sx = g.grid.x, sy = g.grid.y;
      for (var i = 0; i < sx.length; i++) { pillowAt(P, sx[i], sy[i], rho, a, pv); pos.setXYZ(i, (pv[0] - p.centre[0]) * K, pv[2] * K, (pv[1] + yc - p.centre[1]) * K); }
      pos.needsUpdate = true; g.mesh.geometry.computeVertexNormals(); g.mesh.geometry.computeBoundingBox(); g.mesh.geometry.computeBoundingSphere();
    });
  }

  var texOut = null, cvOut = null, baseOut = null, baseIn = null, TPPM = 4, panelTex = [];
  // the artwork is one picture of the whole sheet; a panel's own shape is a small cut-out of its own. So the
  // panel's corners carry two addresses: `uv` into its cut-out, `uvDie` into the sheet.
  function dieUv(sh) {
    sh.vertexShader = 'attribute vec2 uvDie;' + NL + 'varying vec2 vUvDie;' + NL + sh.vertexShader.replace('#include <uv_vertex>', '#include <uv_vertex>' + NL + 'vUvDie = uvDie;');
    sh.fragmentShader = 'varying vec2 vUvDie;' + NL + sh.fragmentShader.replace('#include <map_fragment>',
      'vec4 texelColor = texture2D( map, vUvDie );' + NL + 'texelColor = mapTexelToLinear( texelColor );' + NL + 'diffuseColor *= texelColor;');
  }
  function buildMeshes(d) {
    while (seat.children.length) seat.remove(seat.children[0]);
    panelTex.forEach(function (t) { t.dispose(); }); panelTex = [];
    d.K = 2.4 / Math.max(d.bb[2] - d.bb[0], d.bb[3] - d.bb[1]);
    TPPM = Math.min(10, 4096 / Math.max(d.W, d.H));
    cvOut = document.createElement('canvas'); cvOut.width = Math.round(d.W * TPPM); cvOut.height = Math.round(d.H * TPPM);
    if (texOut) texOut.dispose();
    texOut = new THREE.CanvasTexture(cvOut); texOut.encoding = THREE.sRGBEncoding; texOut.anisotropy = renderer.capabilities.getMaxAnisotropy();
    baseOut = new THREE.MeshStandardMaterial({ map: texOut, metalness: 0, alphaTest: 0.5, side: THREE.FrontSide });
    baseIn = new THREE.MeshStandardMaterial({ color: 0xffffff, metalness: 0, alphaTest: 0.5, side: THREE.BackSide, roughness: 0.9, envMapIntensity: 0.25 });
    var K = d.K, ppm = d.ppm, W = d.rw;
    d.mats = [];
    d.pieces.forEach(function (p) {
      p.holder = new THREE.Group(); seat.add(p.holder);          // the piece's place on the table
      p.stand = new THREE.Group(); p.holder.add(p.stand);        // how the piece is turned to sit as a box
      p.centre = [(p.root.bb[0] + p.root.bb[2]) / 2, (p.root.bb[1] + p.root.bb[3]) / 2];
      var warp = p.fam === 'warp';
      p.all.forEach(function (g) {
        var hx = p.centre[0], hy = p.centre[1];
        g.grid = null;
        if (g.parent && !warp) { hx = g.hinge.mx; hy = g.hinge.my; }
        g.hp = [hx, hy];
        // the panel's shape: its own patch of the grid, white where it is board
        var x0 = Math.max(0, g.x0 - 1), y0 = Math.max(0, g.y0 - 1), x1 = Math.min(d.rw - 1, g.x1 + 1), y1 = Math.min(d.rh - 1, g.y1 + 1), cw = x1 - x0 + 1, ch = y1 - y0 + 1;
        var c = document.createElement('canvas'); c.width = cw; c.height = ch;
        var cg = c.getContext('2d'), img = cg.createImageData(cw, ch), dd = img.data;
        for (var yy = 0; yy < ch; yy++) for (var xx = 0; xx < cw; xx++) { var on = d.rid[(y0 + yy) * W + x0 + xx] === g.id ? 255 : 0, o = (yy * cw + xx) * 4; dd[o] = dd[o + 1] = dd[o + 2] = on; dd[o + 3] = 255; }
        cg.putImageData(img, 0, 0);
        var mt = new THREE.CanvasTexture(c); mt.generateMipmaps = false; mt.minFilter = THREE.LinearFilter; mt.magFilter = THREE.LinearFilter; panelTex.push(mt);
        var mx0 = (x0 - 0.5) / ppm, my0 = (y0 - 0.5) / ppm, mx1 = (x1 + 0.5) / ppm, my1 = (y1 + 0.5) / ppm; g.bbm = [mx0, my0, mx1, my1];
        var geo = new THREE.BufferGeometry(), corners = [[mx0, my0, 0, 1], [mx1, my0, 1, 1], [mx1, my1, 1, 0], [mx0, my1, 0, 0]], pos = [], uv = [], uvd = [], idx = [0, 2, 1, 0, 3, 2];
        if (warp) {
          var gx = Math.max(2, Math.ceil((mx1 - mx0) / 0.75)), gy = Math.max(2, Math.ceil((my1 - my0) / 0.75)); idx = []; g.grid = { x: [], y: [] };
          for (var iy = 0; iy <= gy; iy++) for (var ix = 0; ix <= gx; ix++) { var fx = ix / gx, fy = iy / gy, sx = mx0 + (mx1 - mx0) * fx, sy = my0 + (my1 - my0) * fy;
            g.grid.x.push(sx); g.grid.y.push(sy); pos.push((sx - hx) * K, 0, (sy - hy) * K); uv.push(fx, 1 - fy); uvd.push(sx / d.W, 1 - sy / d.H); }
          for (iy = 0; iy < gy; iy++) for (ix = 0; ix < gx; ix++) { var q0 = iy * (gx + 1) + ix, q1 = q0 + 1, q3 = q0 + gx + 1, q2 = q3 + 1; idx.push(q0, q2, q1, q0, q3, q2); }
        } else
        corners.forEach(function (v) { pos.push((v[0] - hx) * K, 0, (v[1] - hy) * K); uv.push(v[2], v[3]); uvd.push(v[0] / d.W, 1 - v[1] / d.H); });
        geo.setAttribute('position', new THREE.Float32BufferAttribute(pos, 3)); geo.setAttribute('uv', new THREE.Float32BufferAttribute(uv, 2));
        geo.setAttribute('uvDie', new THREE.Float32BufferAttribute(uvd, 2)); geo.setIndex(idx); geo.computeVertexNormals();
        var mo = baseOut.clone(); mo.map = texOut; mo.alphaMap = mt; mo.onBeforeCompile = dieUv;
        var mi = baseIn.clone(); mi.alphaMap = mt;
        var md = new THREE.MeshDepthMaterial({ depthPacking: THREE.RGBADepthPacking, alphaMap: mt, alphaTest: 0.5, side: THREE.DoubleSide });
        d.mats.push(mo, mi);
        g.pivot = new THREE.Group();
        var a = new THREE.Mesh(geo, mo), b = new THREE.Mesh(geo, mi);
        a.castShadow = b.castShadow = true; a.receiveShadow = b.receiveShadow = true; a.customDepthMaterial = md; b.customDepthMaterial = md;
        a.userData.g = g; g.mesh = a; g.matOut = mo; g.matIn = mi; g.pivot.add(a); g.pivot.add(b);
        a.visible = b.visible = !g.hide;
        if (g.parent && !warp) {
          g.pivot.position.set((hx - g.parent.hp[0]) * K, 0, (hy - g.parent.hp[1]) * K);
          // the crease's direction on the sheet, and which way round is "away from the printed side"
          var ax = new THREE.Vector3(g.hinge.ux, 0, g.hinge.uy), gc = [(g.bb[0] + g.bb[2]) / 2, (g.bb[1] + g.bb[3]) / 2];
          var nx = -g.hinge.uy, ny = g.hinge.ux, sd = (gc[0] - hx) * nx + (gc[1] - hy) * ny >= 0 ? 1 : -1;
          var side = new THREE.Vector3(nx * sd, 0, ny * sd);
          g.axis = ax; g.sign = new THREE.Vector3().crossVectors(ax, side).y < 0 ? 1 : -1;
          g.parent.pivot.add(g.pivot);
        } else p.stand.add(g.pivot);
      });
    });
    paintOutside(); applyFinish();
  }

  // ───────────── artwork (on the flat die, in mm) ─────────────
  var arts = [], sel = -1, lastPanel = null;
  var showSel = false, selTimer = 0;
  function paintOutside() {
    if (!die) return;
    var c = cvOut, g = c.getContext('2d'), k = TPPM;
    g.setTransform(1, 0, 0, 1, 0, 0); g.clearRect(0, 0, c.width, c.height);
    g.fillStyle = BOARDS[st.board].c; g.fillRect(0, 0, c.width, c.height);
    g.imageSmoothingQuality = 'high';
    arts.forEach(function (a) {
      g.save(); g.translate(a.x * k, a.y * k); g.rotate(a.rot * Math.PI / 180); g.drawImage(a.img, -a.w / 2 * k, -a.h / 2 * k, a.w * k, a.h * k); g.restore();
    });
    // a crease shows on real board as a faint pressed line
    g.strokeStyle = 'rgba(0,0,0,.10)'; g.lineWidth = Math.max(1, 0.35 * k); g.beginPath();
    die.crease.forEach(function (p) { g.moveTo(p.pts[0][0] * k, p.pts[0][1] * k); for (var i = 1; i < p.pts.length; i++) g.lineTo(p.pts[i][0] * k, p.pts[i][1] * k); });
    g.stroke();
    if (showSel && sel >= 0 && arts[sel]) {
      var a = arts[sel]; g.save(); g.translate(a.x * k, a.y * k); g.rotate(a.rot * Math.PI / 180);
      g.strokeStyle = 'rgba(232,89,12,.95)'; g.lineWidth = Math.max(2, 0.6 * k); g.setLineDash([2.2 * k, 1.4 * k]);
      g.strokeRect(-a.w / 2 * k, -a.h / 2 * k, a.w * k, a.h * k); g.restore();
    }
    texOut.needsUpdate = true; dirty = true;
  }
  function flash() { showSel = true; paintOutside(); clearTimeout(selTimer); selTimer = setTimeout(function () { showSel = false; paintOutside(); }, 1600); }
  function artAt(x, y) {
    for (var n = arts.length - 1; n >= 0; n--) { var a = arts[n], c = Math.cos(-a.rot * Math.PI / 180), s = Math.sin(-a.rot * Math.PI / 180), dx = x - a.x, dy = y - a.y;
      if (Math.abs(dx * c - dy * s) <= a.w / 2 && Math.abs(dx * s + dy * c) <= a.h / 2) return n; }
    return -1;
  }
  // where a new picture goes when no panel has been clicked: the face a customer looks at — the lid's big panel
  // on a box with a lid over a base (the base's printed side is underneath), the front panel on a carton
  function facePanel() {
    var p0 = die.pieces[0]; if (!p0) return null;
    if (style().fam === 'tray') {
      var lids = die.groups.filter(function (g) { return g.pivot && g.lid; }).sort(function (x, y) { return y.area - x.area; });
      if (lids.length) return lids[0];
      if (style().twoPiece && die.pieces[1]) return die.pieces[1].root;
    }
    return p0.root;
  }
  function panelBox() { var g = lastPanel || facePanel(); return g ? g.bb : die.bb; }
  function place(mode) {
    var a = arts[sel]; if (!a) return;
    var b = panelBox(), bw = b[2] - b[0], bh = b[3] - b[1], ar = a.img.naturalWidth / a.img.naturalHeight;
    if (Math.abs(Math.round(a.rot / 90)) % 2 === 1) { var t = bw; bw = bh; bh = t; }
    if (mode === 'fit' || mode === 'fill') { var wide = (bw / bh > ar) === (mode === 'fill'); a.w = wide ? bw : bh * ar; a.h = a.w / ar; a.base = a.w; }
    a.x = (b[0] + b[2]) / 2; a.y = (b[1] + b[3]) / 2;
    paintOutside(); syncArt();
  }
  function addImage(img) {
    var ar = img.naturalWidth / img.naturalHeight;
    arts.push({ img: img, x: 0, y: 0, w: 10, h: 10 / ar, rot: 0, base: 10 }); sel = arts.length - 1;
    place('fit'); flash(); $('hint').style.display = 'none';
  }
  function loadFile(f) { if (!f || !/^image\//.test(f.type)) return; var img = new Image(); img.onload = function () { addImage(img); }; img.src = URL.createObjectURL(f); }
  function scaleArt(k) { var a = arts[sel]; if (!a) return; var w = Math.min(6000, Math.max(3, a.w * k)); a.h *= w / a.w; a.w = w; paintOutside(); }
  function syncArt() {
    var a = arts[sel];
    ['remove', 'scale', 'rot', 'fit', 'fill', 'centre', 'turn90', 'front'].forEach(function (id) { $(id).disabled = !a; });
    $('artCount').textContent = arts.length ? 'Picture ' + (sel + 1) + ' of ' + arts.length + (lastPanel ? '' : ' · click a panel, then Fit') : 'No picture yet';
    if (!a) return;
    var pc = Math.round(a.w / (a.base || a.w) * 100);
    $('scale').value = Math.min(400, Math.max(5, pc)); $('scaleV').textContent = pc + '%';
    $('rot').value = a.rot || 0; $('rotV').textContent = Math.round(a.rot || 0) + '°';
  }

  // ───────────── folding ─────────────
  var ease = function (u) { u = Math.min(1, Math.max(0, u)); return u * u * (3 - 2 * u); };
  var tmpBox = new THREE.Box3(), qFlat = new THREE.Quaternion(), qUp = new THREE.Quaternion(), X1 = new THREE.Vector3(1, 0, 0), Y1 = new THREE.Vector3(0, 1, 0), qSpin = new THREE.Quaternion();
  function applyFold() {
    if (!die) return;
    var T0 = die.canFold ? st.fold : 0;
    model.rotation.set(0, 0, 0); model.position.set(0, 0, 0); seat.position.set(0, 0, 0);
    die.pieces.forEach(function (p, pn) {
      var T = Math.min(2, T0 * p.speed), fam = p.fam, form = ease(Math.min(1, T));
      if (fam === 'warp') warpPiece(p, T);
      else p.all.forEach(function (g) {
        if (!g.parent) return;
        if (g.fn) { g.pivot.quaternion.setFromAxisAngle(g.axis, g.sign * g.fn(T) * Math.PI / 180); return; }
        var u = ease((T - g.t0) / (g.t1 - g.t0));
        // panels that end up lying on one another must not share a plane: each generation stops a hair earlier
        var a = (g.angle - Math.min(2.2, 0.55 * Math.max(0, g.depth - 1))) * u;
        g.pivot.quaternion.setFromAxisAngle(g.axis, g.sign * a * Math.PI / 180);
      });
      // flat: printed side up on the table. formed: a tube stands on its end, a tray turns over onto its base
      var lidPiece = style().twoPiece && pn > 0;
      qUp.setFromAxisAngle(X1, fam === 'tubeV' ? Math.PI / 2 + p.lean : (lidPiece || fam === 'warp' ? 0 : Math.PI));
      if (p.spin) qUp.multiply(qSpin.setFromAxisAngle(Y1, p.spin));      // a fan-shaped blank: the root wall is not square to the sheet
      p.stand.quaternion.copy(qFlat).slerp(qUp, form);
      p.holder.position.set(0, 0, 0);
    });
    model.updateMatrixWorld(true);
    // each piece on the floor; the pieces side by side as they lie on the sheet
    var K = die.K, base = die.pieces[0];
    die.pieces.forEach(function (p) {
      tmpBox.setFromObject(p.holder);
      var cx = (tmpBox.min.x + tmpBox.max.x) / 2, cz = (tmpBox.min.z + tmpBox.max.z) / 2;
      var homeX = (p.centre[0] - (die.bb[0] + die.bb[2]) / 2) * K, homeZ = (p.centre[1] - (die.bb[1] + die.bb[3]) / 2) * K;
      p.holder.position.set(homeX - cx, -tmpBox.min.y + 0.0015, homeZ - cz);
      p.size = [tmpBox.max.x - tmpBox.min.x, tmpBox.max.y - tmpBox.min.y, tmpBox.max.z - tmpBox.min.z]; p.home = [homeX, homeZ];
    });
    if (style().twoPiece && die.pieces.length > 1) {
      // the lid of a two-piece box: lifted, carried over the base and lowered onto it
      var T = T0, lid = die.pieces[1], u = ease(T - 1), lift = Math.sin(Math.PI * Math.min(1, Math.max(0, T - 1))) * (base.size[1] + lid.size[1]) * 0.9;
      // a petal cover rides a little above its carton (the two together make the box's height); a plain lid sits on it
      var rest = Math.max(0, base.size[1] + (lid.cover ? 10 * K : 0) - lid.size[1]) + 0.004;
      lid.holder.position.x += (base.home[0] - lid.home[0]) * u; lid.holder.position.z += (base.home[1] - lid.home[1]) * u;
      lid.holder.position.y += rest * u + lift;
    }
    model.updateMatrixWorld(true);
    tmpBox.setFromObject(seat);
    seat.position.set(-(tmpBox.min.x + tmpBox.max.x) / 2, 0, -(tmpBox.min.z + tmpBox.max.z) / 2);
    die.height = tmpBox.max.y;
    model.rotation.set(st.tilt * Math.PI / 180, st.turn * Math.PI / 180, 0, 'YXZ');
    model.updateMatrixWorld(true);
    tmpBox.setFromObject(model);
    if (st.tilt) { model.position.y = -tmpBox.min.y + 0.0015; model.updateMatrixWorld(true); tmpBox.setFromObject(model); }
    orbit.target.set(0, Math.max(0.05, tmpBox.max.y / 2), 0);
    // the camera stands back just far enough to hold the whole thing, flat sheet or small closed box alike
    var sz = tmpBox.getSize(new THREE.Vector3()), diag = Math.sqrt(sz.x * sz.x + sz.y * sz.y + sz.z * sz.z);
    orbit.fit = Math.max(1.6, diag * 0.5 / Math.sin(16 * Math.PI / 180) * 1.12);
    dirty = true;
  }

  function applyFinish() {
    if (!die || !die.groups) return; var f = FINISH[st.finish], inside = new THREE.Color(BOARDS[st.board].i).convertSRGBToLinear();
    die.groups.forEach(function (g) { if (!g.matOut) return; g.matOut.roughness = f.r; g.matOut.envMapIntensity = f.env; g.matIn.color.copy(inside); });
    dirty = true;
  }
  function applyLight() {
    var p = LIGHTS[st.light], a = st.lightAng * Math.PI / 180, el = p.elev * Math.PI / 180, R = 9;
    var centre = new THREE.Vector3(Math.sin(a) * Math.cos(el) * R, Math.sin(el) * R, Math.cos(a) * Math.cos(el) * R);
    var side = new THREE.Vector3(Math.cos(a), 0, -Math.sin(a)), up = new THREE.Vector3().crossVectors(centre.clone().normalize(), side).normalize();
    var spread = p.blur * 0.11;
    KEYS.forEach(function (kl, n) {
      // spread evenly over a disc (a sunflower's seed pattern): no rows, so no steps in the shadow
      var rr = Math.sqrt((n + 0.5) / KEYS.length), an = n * 2.39996323;
      kl.position.copy(centre).addScaledVector(side, rr * Math.cos(an) * spread).addScaledVector(up, rr * Math.sin(an) * spread);
      kl.target.position.set(0, 0.5, 0); kl.intensity = p.key / KEYS.length;
      var sc = kl.shadow.camera, half = 4.2; sc.left = -half; sc.right = half; sc.top = half; sc.bottom = -half; sc.near = 1; sc.far = 28; sc.updateProjectionMatrix();
    });
    fill.intensity = p.fill; rim.intensity = p.rim; amb.intensity = p.amb;
    fill.position.set(-Math.sin(a) * 6, 3.5, Math.cos(a) * 6 + 2); rim.position.set(-Math.sin(a) * 5, 4, -Math.cos(a) * 7);
    floorMat.opacity = st.shadow * 0.7; dirty = true;
  }
  function tint(hex, k) { var n = parseInt(hex.slice(1), 16), r = n >> 16, g = (n >> 8) & 255, b = n & 255, f = function (v) { return Math.round(k > 0 ? v + (255 - v) * k : v * (1 + k)); }; return 'rgb(' + f(r) + ',' + f(g) + ',' + f(b) + ')'; }
  function bgStops() { return st.bgCustom ? { a: tint(st.bgCustom, 0.55), m: st.bgCustom, b: tint(st.bgCustom, -0.28) } : BGS[st.bg]; }
  function applyBg() { var b = bgStops(); $('bg').style.background = 'radial-gradient(120% 90% at 50% 38%, ' + b.a + ' 0%, ' + (b.m ? b.m + ' 55%, ' : '') + b.b + ' 100%)'; }

  // ───────────── camera ─────────────
  var orbit = { th: 0.62, ph: 1.12, r: 8.4, fit: 8.4, zoom: 1, target: new THREE.Vector3(), to: null };
  function placeCamera() { var o = orbit; o.r += (o.fit * o.zoom - o.r) * (o.snap ? 1 : 0.18); o.snap = false; if (Math.abs(o.fit * o.zoom - o.r) > 0.002) dirty = true; camera.position.set(o.target.x + o.r * Math.sin(o.ph) * Math.sin(o.th), o.target.y + o.r * Math.cos(o.ph), o.target.z + o.r * Math.sin(o.ph) * Math.cos(o.th)); camera.lookAt(o.target); }
  var VIEWS = { hero: [0.62, 1.12], front: [0, 1.5], side: [Math.PI / 2, 1.5], back: [Math.PI, 1.5], top: [0.0001, 0.1] };
  function flyTo(th, ph) { var d = th - orbit.th; d = Math.atan2(Math.sin(d), Math.cos(d)); orbit.to = { th0: orbit.th, ph0: orbit.ph, dth: d, dph: ph - orbit.ph, t: 0 }; }

  // ───────────── picking ─────────────
  var ray = new THREE.Raycaster(), ptr = new THREE.Vector2();
  function hit(ev) {
    if (!die) return null;
    var r = canvas.getBoundingClientRect();
    ptr.set(((ev.clientX - r.left) / r.width) * 2 - 1, -((ev.clientY - r.top) / r.height) * 2 + 1);
    ray.setFromCamera(ptr, camera);
    var meshes = []; die.groups.forEach(function (g) { if (g.mesh) meshes.push(g.mesh); });
    var hs = ray.intersectObjects(meshes, false);
    for (var i = 0; i < hs.length; i++) { var g = hs[i].object.userData.g, x = g.bbm[0] + hs[i].uv.x * (g.bbm[2] - g.bbm[0]), y = g.bbm[1] + (1 - hs[i].uv.y) * (g.bbm[3] - g.bbm[1]); if (die.region(x, y) === g.id) return { g: g, x: x, y: y }; }
    return null;
  }
  var drag = null;
  canvas.addEventListener('pointerdown', function (ev) {
    canvas.setPointerCapture(ev.pointerId);
    var h = hit(ev);
    if (h && ev.button === 0 && !ev.altKey) {
      lastPanel = h.g;
      var n = artAt(h.x, h.y);
      if (n >= 0) { if (n !== sel) { sel = n; flash(); } syncArt(); drag = { kind: 'art', sx: h.x, sy: h.y, ax: arts[n].x, ay: arts[n].y }; canvas.className = 'art'; return; }
      syncArt();
    }
    drag = { kind: 'orbit', x: ev.clientX, y: ev.clientY, th: orbit.th, ph: orbit.ph }; orbit.to = null; canvas.className = 'orbit';
  });
  canvas.addEventListener('pointermove', function (ev) {
    if (!drag) { var hh = hit(ev); canvas.className = hh && artAt(hh.x, hh.y) >= 0 ? 'art' : ''; return; }
    if (drag.kind === 'orbit') { orbit.th = drag.th - (ev.clientX - drag.x) * 0.008; orbit.ph = Math.min(3.0, Math.max(0.06, drag.ph - (ev.clientY - drag.y) * 0.006)); dirty = true; return; }
    var h = hit(ev); if (!h) return;
    var a = arts[sel]; a.x = drag.ax + (h.x - drag.sx); a.y = drag.ay + (h.y - drag.sy); paintOutside();
  });
  function endDrag() { drag = null; canvas.className = ''; }
  canvas.addEventListener('pointerup', endDrag); canvas.addEventListener('pointercancel', endDrag);
  canvas.addEventListener('wheel', function (ev) {
    ev.preventDefault();
    var h = hit(ev), k = Math.exp(-ev.deltaY * 0.0012), n = h ? artAt(h.x, h.y) : -1;
    // over a picture the wheel sizes the picture; anywhere else it moves the camera
    if (n >= 0) { sel = n; scaleArt(k); syncArt(); }
    else { orbit.zoom = Math.min(3, Math.max(0.35, orbit.zoom / k)); dirty = true; }
  }, { passive: false });

  // ───────────── panel ─────────────
  function chips(host, items, isOn, pick) { var el = $(host); el.innerHTML = ''; items.forEach(function (it) { var b = document.createElement('button'); b.className = 'chip' + (isOn(it) ? ' on' : ''); b.textContent = it.name; b.onclick = function () { pick(it); }; el.appendChild(b); }); }
  function refresh() {
    chips('board', Object.keys(BOARDS).map(function (k) { return { k: k, name: BOARDS[k].name }; }), function (it) { return it.k === st.board; }, function (it) { st.board = it.k; paintOutside(); applyFinish(); refresh(); });
    chips('finish', Object.keys(FINISH).map(function (k) { return { k: k, name: FINISH[k].name }; }), function (it) { return it.k === st.finish; }, function (it) { st.finish = it.k; applyFinish(); refresh(); });
    chips('lights', Object.keys(LIGHTS).map(function (k) { return { k: k, name: LIGHTS[k].name }; }), function (it) { return it.k === st.light; }, function (it) { st.light = it.k; applyLight(); refresh(); });
    chips('sizes', SIZES.map(function (s) { return { k: s.k, name: s.n }; }), function (it) { return it.k === st.px; }, function (it) { st.px = it.k; refresh(); });
    var bg = $('bgs'); bg.innerHTML = '';
    BGS.forEach(function (b, n) { var d = document.createElement('div'); d.className = 'sw' + (!st.bgCustom && n === st.bg ? ' on' : ''); d.title = b.name; d.style.background = 'radial-gradient(circle at 50% 35%, ' + b.a + ', ' + b.b + ')'; d.onclick = function () { st.bg = n; st.bgCustom = null; applyBg(); refresh(); }; bg.appendChild(d); });
    syncArt(); syncFold();
  }
  function syncFold() {
    var can = !!(die && die.canFold), max = die && die.hasLid ? 200 : 100;
    $('fold').max = max; $('fold').disabled = !can; $('fold').value = Math.round(Math.min(st.fold * 100, max));
    ['fFlat', 'fOpen', 'fClosed', 'play'].forEach(function (id) { $(id).disabled = !can; });
    $('fClosed').style.display = die && die.hasLid ? '' : 'none';
    $('fOpen').textContent = die && die.hasLid ? 'Open' : 'Folded';
    $('fFlat').classList.toggle('on', st.fold <= 0.001); $('fOpen').classList.toggle('on', Math.abs(st.fold - 1) < 0.001); $('fClosed').classList.toggle('on', st.fold >= 1.999);
    $('foldNote').textContent = !die ? '' : can ? 'Slide to fold the sheet into the box' + (die.hasLid ? ' and close it.' : '.') : 'This die could not be folded; it is shown as the flat sheet.';
  }
  var anim = null;
  function foldTo(v, secs) { anim = { from: st.fold, to: v, t: 0, d: secs || Math.max(0.5, Math.abs(v - st.fold) * 1.5) }; }
  $('fold').oninput = function () { anim = null; st.fold = this.value / 100; applyFold(); syncFold(); };
  $('fFlat').onclick = function () { foldTo(0); }; $('fOpen').onclick = function () { foldTo(1); }; $('fClosed').onclick = function () { foldTo(2); };
  $('play').onclick = function () { var top = die && die.hasLid ? 2 : 1; st.fold = 0; applyFold(); foldTo(top, top * 2.6); };
  $('turn').oninput = function () { st.turn = +this.value; $('turnV').textContent = this.value + '°'; applyFold(); };
  $('tilt').oninput = function () { st.tilt = +this.value; $('tiltV').textContent = this.value + '°'; applyFold(); };
  $('upright').onclick = function () { st.turn = st.tilt = 0; $('turn').value = $('tilt').value = 0; $('turnV').textContent = $('tiltV').textContent = '0°'; applyFold(); };
  $('lay').onclick = function () { st.tilt = st.tilt === 90 ? 0 : 90; $('tilt').value = st.tilt; $('tiltV').textContent = st.tilt + '°'; applyFold(); };
  $('pick').onclick = function () { $('file').click(); };
  $('file').onchange = function () { loadFile(this.files[0]); this.value = ''; };
  $('remove').onclick = function () { if (sel < 0) return; arts.splice(sel, 1); sel = arts.length - 1; paintOutside(); syncArt(); };
  $('front').onclick = function () { if (sel < 0) return; var a = arts.splice(sel, 1)[0]; arts.push(a); sel = arts.length - 1; paintOutside(); syncArt(); };
  $('scale').oninput = function () { var a = arts[sel]; if (!a) return; scaleArt((a.base || a.w) * this.value / 100 / a.w); $('scaleV').textContent = this.value + '%'; };
  $('rot').oninput = function () { var a = arts[sel]; if (!a) return; a.rot = +this.value; $('rotV').textContent = this.value + '°'; paintOutside(); };
  $('fit').onclick = function () { place('fit'); }; $('fill').onclick = function () { place('fill'); }; $('centre').onclick = function () { place('centre'); };
  $('turn90').onclick = function () { var a = arts[sel]; if (!a) return; a.rot = ((Math.round(a.rot / 90) + 1) * 90 + 180) % 360 - 180; paintOutside(); syncArt(); };
  $('lightAng').oninput = function () { st.lightAng = +this.value; $('lightAngV').textContent = this.value + '°'; applyLight(); };
  $('shadow').oninput = function () { st.shadow = this.value / 100; $('shadowV').textContent = this.value + '%'; applyLight(); };
  $('bgColor').oninput = function () { st.bgCustom = this.value; applyBg(); refresh(); };
  Array.prototype.forEach.call(document.querySelectorAll('[data-view]'), function (b) { b.onclick = function () { var v = VIEWS[b.getAttribute('data-view')]; st.spin = false; $('spin').classList.remove('on'); flyTo(v[0], v[1]); }; });
  $('spin').onclick = function () { st.spin = !st.spin; this.classList.toggle('on', st.spin); orbit.to = null; };
  ['dimL', 'dimW', 'dimH'].forEach(function (id, n) { $(id).onchange = function () {
    var v = Math.min(800, Math.max(10, num(this.value, 50))); this.value = v; box[['L', 'W', 'H'][n]] = v;
    if (hosted) { $('sizeNote').textContent = 'Drawing the die…'; window.chrome.webview.postMessage(JSON.stringify({ type: 'die', box: box.key, l: box.L, w: box.W, h: box.H })); }
  }; });

  var stage = $('stage'), depth = 0;
  stage.addEventListener('dragenter', function (e) { e.preventDefault(); depth++; $('drop').classList.add('on'); });
  stage.addEventListener('dragover', function (e) { e.preventDefault(); });
  stage.addEventListener('dragleave', function () { if (--depth <= 0) { depth = 0; $('drop').classList.remove('on'); } });
  stage.addEventListener('drop', function (e) { e.preventDefault(); depth = 0; $('drop').classList.remove('on'); var h = hit(e); if (h) lastPanel = h.g; loadFile(e.dataTransfer.files[0]); });
  window.addEventListener('paste', function (e) { var it = Array.prototype.filter.call((e.clipboardData || {}).items || [], function (x) { return /^image\//.test(x.type); })[0]; if (it) loadFile(it.getAsFile()); });

  // ───────────── picture out ─────────────
  function snapshot(scale, transparent) {
    var w = canvas.clientWidth, h = canvas.clientHeight, old = renderer.getPixelRatio(), was = showSel;
    if (was) { showSel = false; paintOutside(); }
    renderer.setPixelRatio(scale); renderer.setSize(w, h, false); orbit.snap = true; placeCamera(); renderer.render(scene, camera);
    var out = document.createElement('canvas'); out.width = canvas.width; out.height = canvas.height;
    var g = out.getContext('2d');
    if (!transparent) { var b = bgStops(), gr = g.createRadialGradient(out.width / 2, out.height * 0.38, 0, out.width / 2, out.height * 0.38, Math.max(out.width * 1.2, out.height * 0.9) * 0.72);
      gr.addColorStop(0, b.a); if (b.m) gr.addColorStop(0.55, b.m); gr.addColorStop(1, b.b); g.fillStyle = gr; g.fillRect(0, 0, out.width, out.height); }
    g.drawImage(canvas, 0, 0);
    renderer.setPixelRatio(old); renderer.setSize(w, h, false); dirty = true;
    return out;
  }
  $('export').onclick = function () {
    var out = snapshot(st.px * Math.max(1, Math.min(2, window.devicePixelRatio || 1)), $('transparent').checked);
    var name = (box.key + '_' + box.L + 'x' + box.W + 'x' + box.H + '_mockup.png').replace(/[^\w.\-]+/g, '_');
    if (hosted) { window.chrome.webview.postMessage(JSON.stringify({ type: 'save', name: name, png: out.toDataURL('image/png') })); $('saved').textContent = 'Choose where to save it…'; }
    else out.toBlob(function (b) { var a = document.createElement('a'); a.href = URL.createObjectURL(b); a.download = name; a.click(); $('saved').textContent = 'Saved ' + out.width + ' × ' + out.height + ' px'; });
  };
  if (hosted) window.chrome.webview.addEventListener('message', function (e) {
    var m = e.data; if (typeof m === 'string') { try { m = JSON.parse(m); } catch (x) { return; } }
    if (m && m.type === 'saved') $('saved').textContent = m.ok ? 'Saved: ' + m.name : (m.why || 'Not saved');
    if (m && m.type === 'die') { if (m.ok) { loadDie(m.svg); $('sizeNote').textContent = ''; } else $('sizeNote').textContent = m.why || 'This size cannot be drawn.'; }
  });

  // ───────────── a die arrives ─────────────
  function loadDie(svgText) {
    var keep = die ? arts.map(function (a) { return { a: a, fx: (a.x - die.bb[0]) / (die.bb[2] - die.bb[0]), fy: (a.y - die.bb[1]) / (die.bb[3] - die.bb[1]), k: 1 / (die.bb[2] - die.bb[0]) }; }) : [];
    var d = parseSvg(svgText);
    if (!d.cut.length) { $('foldNote').textContent = 'The die could not be read.'; return; }
    if (style().clam) clamCreases(d);
    if (style().roll) earCreases(d);
    makeMask(d); buildPanels(d);
    var first = !die; die = d; lastPanel = null;
    buildTree(d); buildMeshes(d);
    // a new size: the pictures keep their place on the sheet, in proportion
    keep.forEach(function (o) { var s = (d.bb[2] - d.bb[0]) * o.k; o.a.x = d.bb[0] + o.fx * (d.bb[2] - d.bb[0]); o.a.y = d.bb[1] + o.fy * (d.bb[3] - d.bb[1]); o.a.w *= s; o.a.h *= s; o.a.base *= s; });
    if (first) st.fold = d.canFold ? (d.hasLid ? 2 : 1) : 0;
    if (!d.canFold) { st.fold = 0; if (first) orbit.ph = 0.62; }
    paintOutside(); applyFold(); applyLight(); refresh();
    $('subtitle').textContent = (box.label || box.key) + ' · folded from the real die';
    window.studio.ready = true;
  }

  window.studio = {
    ready: false, loadDie: loadDie,
    state: function () { return { box: box, fold: +st.fold.toFixed(3), canFold: !!(die && die.canFold), hasLid: !!(die && die.hasLid), pieces: die ? die.pieces.length : 0, panels: die ? die.pieces.map(function (p) { return p.all.length; }) : [], lidPanels: die ? die.groups.filter(function (g) { return g.lid && g.pivot; }).length : 0,
      arts: arts.map(function (a) { return { x: +a.x.toFixed(1), y: +a.y.toFixed(1), w: +a.w.toFixed(1), h: +a.h.toFixed(1), rot: a.rot }; }), light: st.light, bg: st.bgCustom || BGS[st.bg].name }; },
    addImageUrl: function (url) { var i = new Image(); i.onload = function () { addImage(i); }; i.src = url; },
    fold: function (v) { anim = null; st.fold = v; applyFold(); syncFold(); },
    view: function (th, ph, zoom) { orbit.th = th; orbit.ph = ph; if (zoom) orbit.zoom = zoom; orbit.snap = true; dirty = true; },
    png: function (k) { return snapshot(k || 1, false).toDataURL('image/png'); },
    tree: function () { return die ? die.groups.filter(function (g) { return g.pivot; }).map(function (g) { return { id: g.id, parent: g.parent ? g.parent.id : -1, role: g.role, lid: g.lid, main: !!g.main, end: g.end || '', bb: g.bb.map(function (v) { return +v.toFixed(1); }), area: Math.round(g.area), t: [g.t0, g.t1], hinge: g.hinge ? (g.hinge.v ? 'v' : 'h') + g.hinge.c.toFixed(1) + ' len' + Math.round(g.hinge.len) : '' }; }) : []; }
  };

  // ───────────── run ─────────────
  var dirty = true;
  function resize() { var w = stage.clientWidth, h = stage.clientHeight; renderer.setSize(w, h, false); camera.aspect = w / h; camera.updateProjectionMatrix(); dirty = true; }
  window.addEventListener('resize', resize);
  var last = performance.now();
  function frame(now) {
    var dt = Math.min(0.05, (now - last) / 1000); last = now;
    if (anim) { anim.t = Math.min(1, anim.t + dt / anim.d); st.fold = anim.from + (anim.to - anim.from) * anim.t; applyFold(); syncFold(); if (anim.t >= 1) anim = null; }
    if (orbit.to) { var o = orbit.to; o.t = Math.min(1, o.t + dt / 0.55); var e = 1 - Math.pow(1 - o.t, 3); orbit.th = o.th0 + o.dth * e; orbit.ph = o.ph0 + o.dph * e; dirty = true; if (o.t >= 1) orbit.to = null; }
    else if (st.spin && !drag) { orbit.th += dt * 0.5; dirty = true; }
    if (dirty) { dirty = false; placeCamera(); renderer.render(scene, camera); }
    requestAnimationFrame(frame);
  }
  ['l1', 'l2', 'l3'].forEach(function (k, n) { if (Q.get(k)) $('lab' + (n + 1)).textContent = Q.get(k); });
  $('dimL').value = box.L; $('dimW').value = box.W; $('dimH').value = box.H;
  if (!hosted) ['dimL', 'dimW', 'dimH'].forEach(function (id) { $(id).disabled = true; });
  applyBg(); resize(); applyLight(); refresh();
  requestAnimationFrame(frame);
  if (hosted) window.chrome.webview.postMessage(JSON.stringify({ type: 'die', box: box.key, l: box.L, w: box.W, h: box.H }));
  else if (Q.get('svg')) fetch(Q.get('svg')).then(function (r) { return r.text(); }).then(loadDie);
})();
