// Map construction, pathfinding and distance fields.
(function () {
  var T = TAW.T, W = TAW.MAP_W, H = TAW.MAP_H;

  function hash(x, y) {
    var n = x * 374761393 + y * 668265263;
    n = (n ^ (n >>> 13)) * 1274126177;
    return ((n ^ (n >>> 16)) >>> 0) / 4294967295;
  }

  TAW.buildMap = function () {
    var tiles = new Uint8Array(W * H);
    function set(x, y, v) { if (x >= 0 && y >= 0 && x < W && y < H) tiles[y * W + x] = v; }
    function get(x, y) { return tiles[y * W + x]; }
    function blob(cx, cy, rx, ry, v, rough, onlyOn) {
      for (var y = Math.floor(cy - ry - 2); y <= cy + ry + 2; y++) {
        for (var x = Math.floor(cx - rx - 2); x <= cx + rx + 2; x++) {
          if (x < 0 || y < 0 || x >= W || y >= H) continue;
          var dx = (x - cx) / rx, dy = (y - cy) / ry;
          var d = dx * dx + dy * dy - (rough ? (hash(x, y) - 0.5) * rough : 0);
          if (d <= 1 && (onlyOn === undefined || get(x, y) === onlyOn)) set(x, y, v);
        }
      }
    }
    function line(points, v, overRiver) {
      for (var i = 0; i < points.length - 1; i++) {
        var a = points[i], b = points[i + 1];
        var steps = Math.max(Math.abs(b[0] - a[0]), Math.abs(b[1] - a[1]));
        for (var s = 0; s <= steps; s++) {
          var x = Math.round(a[0] + (b[0] - a[0]) * s / steps);
          var y = Math.round(a[1] + (b[1] - a[1]) * s / steps);
          var cur = get(x, y);
          if (cur === T.RIVER) { if (overRiver) set(x, y, T.BRIDGE); }
          else if (cur !== T.TOWN && cur !== T.MOUNTAIN && cur !== T.SHRINE && cur !== T.BRIDGE) set(x, y, v);
        }
      }
    }

    // Hills
    blob(35.5, 12, 3, 5, T.HILLS, 0.5);    // east bank heights over the bridge
    blob(22.5, 6, 3, 3, T.HILLS, 0.5);     // west bank heights
    blob(10, 31, 3, 2.5, T.HILLS, 0.5);    // south-west knoll
    blob(52, 25, 2.5, 2, T.HILLS, 0.4);
    // Forests
    blob(13, 22, 4, 4, T.FOREST, 0.6);
    blob(42.5, 26, 4, 4, T.FOREST, 0.6);
    blob(47, 5, 5, 3, T.FOREST, 0.6);
    blob(20, 34, 4, 2.5, T.FOREST, 0.6);
    blob(25, 17, 2, 2.5, T.FOREST, 0.5);
    // Marsh around the lake the river drains into
    blob(30, 30, 9, 5, T.MARSH, 0.5);
    // River from the north edge into the lake
    for (var y = 0; y <= 28; y++) {
      var cx = 30 + Math.round(1.6 * Math.sin(y / 4.5));
      set(cx, y, T.RIVER); set(cx + 1, y, T.RIVER);
    }
    blob(30, 30, 4, 2.6, T.RIVER, 0.3);
    // Mountain ridge east of the bridge heights, making the enemy depot a pocket
    blob(47.5, 16, 1.2, 3.5, T.MOUNTAIN, 0.4);
    blob(41, 1, 4, 1.4, T.MOUNTAIN, 0.4);
    blob(8, 2, 4, 1.4, T.MOUNTAIN, 0.4);

    // Towns, villages and the shrine
    for (var tx = 53; tx <= 55; tx++) for (var ty = 12; ty <= 14; ty++) set(tx, ty, T.TOWN); // enemy capital
    set(3, 12, T.TOWN); set(4, 12, T.TOWN); set(3, 13, T.TOWN); set(4, 13, T.TOWN);          // player base
    set(50, 31, T.TOWN); set(56, 26, T.TOWN); set(7, 24, T.TOWN);                              // villages
    set(45, 35, T.SHRINE);

    // Roads (the road over the river becomes the bridge)
    line([[4, 12], [14, 12], [22, 11], [29, 12], [33, 12], [40, 13], [46, 13], [53, 13]], T.ROAD, true);
    line([[42, 13], [45, 19], [50, 21]], T.ROAD, false);
    line([[4, 13], [5, 22], [7, 24], [8, 30], [12, 37], [30, 37], [40, 36], [45, 35], [50, 31], [56, 26], [55, 15]], T.ROAD, false);

    return {
      w: W, h: H, tiles: tiles,
      capital: { x: 54, y: 13 },
      playerBase: { x: 4, y: 12.5 },
      shrine: { x: 45, y: 35 },
      villages: [{ x: 50, y: 31, side: 1, name: 'Lowen village' }, { x: 56, y: 26, side: 1, name: 'Tarsk village' }, { x: 7, y: 24, side: 0, name: 'Hollin village' }],
      bridge: { x: 30.5, y: 12 }
    };
  };

  TAW.tileAt = function (map, x, y) {
    x = Math.floor(x); y = Math.floor(y);
    if (x < 0 || y < 0 || x >= W || y >= H) return T.MOUNTAIN;
    return map.tiles[y * W + x];
  };
  TAW.terrainAt = function (map, x, y) { return TAW.TERRAIN[TAW.tileAt(map, x, y)]; };
  TAW.passable = function (map, x, y) { return TAW.terrainAt(map, x, y).pass; };

  // Binary heap keyed by f
  function Heap() { this.a = []; }
  Heap.prototype.push = function (n, f) {
    var a = this.a; a.push([f, n]); var i = a.length - 1;
    while (i > 0) { var p = (i - 1) >> 1; if (a[p][0] <= a[i][0]) break; var t = a[p]; a[p] = a[i]; a[i] = t; i = p; }
  };
  Heap.prototype.pop = function () {
    var a = this.a, top = a[0], last = a.pop();
    if (a.length) {
      a[0] = last; var i = 0;
      for (;;) {
        var l = i * 2 + 1, r = l + 1, m = i;
        if (l < a.length && a[l][0] < a[m][0]) m = l;
        if (r < a.length && a[r][0] < a[m][0]) m = r;
        if (m === i) break; var t = a[m]; a[m] = a[i]; a[i] = t; i = m;
      }
    }
    return top[1];
  };
  Heap.prototype.size = function () { return this.a.length; };

  var DIRS = [[1, 0, 1], [-1, 0, 1], [0, 1, 1], [0, -1, 1], [1, 1, 1.414], [1, -1, 1.414], [-1, 1, 1.414], [-1, -1, 1.414]];

  function stepCost(map, x, y, nx, ny, d, slowFactor) {
    var t = TAW.TERRAIN[map.tiles[ny * W + nx]];
    if (!t.pass) return -1;
    if (d[2] > 1) { // no corner cutting
      if (!TAW.TERRAIN[map.tiles[y * W + nx]].pass || !TAW.TERRAIN[map.tiles[ny * W + x]].pass) return -1;
    }
    var m = t.move;
    if (slowFactor && (t === TAW.TERRAIN[T.FOREST] || t === TAW.TERRAIN[T.MARSH])) m *= slowFactor;
    return d[2] / m;
  }

  // A* from world point to world point. Returns list of waypoints (world coords) or null.
  TAW.findPath = function (map, sx, sy, gx, gy, slowFactor) {
    var sxi = Math.floor(sx), syi = Math.floor(sy), gxi = Math.floor(gx), gyi = Math.floor(gy);
    if (!TAW.passable(map, gx, gy)) {
      var near = TAW.nearestPassable(map, gx, gy);
      if (!near) return null; gxi = near.x; gyi = near.y; gx = near.x + 0.5; gy = near.y + 0.5;
    }
    if (!TAW.passable(map, sx, sy)) {
      var ns = TAW.nearestPassable(map, sx, sy); if (!ns) return null; sxi = ns.x; syi = ns.y;
    }
    var start = syi * W + sxi, goal = gyi * W + gxi;
    if (start === goal) return [{ x: gx, y: gy }];
    var g = new Float32Array(W * H).fill(1e9), came = new Int32Array(W * H).fill(-1), closed = new Uint8Array(W * H);
    var open = new Heap(); g[start] = 0; open.push(start, 0);
    var found = false, iter = 0;
    while (open.size() && iter++ < 6000) {
      var cur = open.pop();
      if (closed[cur]) continue; closed[cur] = 1;
      if (cur === goal) { found = true; break; }
      var x = cur % W, y = (cur / W) | 0;
      for (var i = 0; i < 8; i++) {
        var d = DIRS[i], nx = x + d[0], ny = y + d[1];
        if (nx < 0 || ny < 0 || nx >= W || ny >= H) continue;
        var n = ny * W + nx; if (closed[n]) continue;
        var c = stepCost(map, x, y, nx, ny, d, slowFactor); if (c < 0) continue;
        var ng = g[cur] + c;
        if (ng < g[n]) {
          g[n] = ng; came[n] = cur;
          var hx = Math.abs(nx - gxi), hy = Math.abs(ny - gyi);
          open.push(n, ng + (Math.max(hx, hy) + 0.414 * Math.min(hx, hy)) / 1.35);
        }
      }
    }
    if (!found) return null;
    var path = [], c2 = goal;
    while (c2 !== start && c2 >= 0) { path.push({ x: (c2 % W) + 0.5, y: ((c2 / W) | 0) + 0.5 }); c2 = came[c2]; }
    path.reverse();
    // simplify: drop collinear points
    var out = [];
    for (var k = 0; k < path.length; k++) {
      if (k > 0 && k < path.length - 1) {
        var a = path[k - 1], b = path[k], c3 = path[k + 1];
        if ((b.x - a.x) === (c3.x - b.x) && (b.y - a.y) === (c3.y - b.y)) continue;
      }
      out.push(path[k]);
    }
    out[out.length - 1] = { x: gx, y: gy };
    return out;
  };

  TAW.nearestPassable = function (map, x, y) {
    var xi = Math.floor(x), yi = Math.floor(y);
    for (var r = 0; r < 8; r++) {
      for (var dy = -r; dy <= r; dy++) for (var dx = -r; dx <= r; dx++) {
        if (Math.max(Math.abs(dx), Math.abs(dy)) !== r) continue;
        var nx = xi + dx, ny = yi + dy;
        if (nx >= 0 && ny >= 0 && nx < W && ny < H && TAW.TERRAIN[map.tiles[ny * W + nx]].pass) return { x: nx, y: ny };
      }
    }
    return null;
  };

  // Dijkstra distance field (travel cost) from a point; used for supply lines.
  TAW.distanceField = function (map, x, y) {
    var dist = new Float32Array(W * H).fill(1e9), closed = new Uint8Array(W * H);
    var s = Math.floor(y) * W + Math.floor(x);
    var open = new Heap(); dist[s] = 0; open.push(s, 0);
    while (open.size()) {
      var cur = open.pop(); if (closed[cur]) continue; closed[cur] = 1;
      var cx = cur % W, cy = (cur / W) | 0;
      for (var i = 0; i < 8; i++) {
        var d = DIRS[i], nx = cx + d[0], ny = cy + d[1];
        if (nx < 0 || ny < 0 || nx >= W || ny >= H) continue;
        var n = ny * W + nx; if (closed[n]) continue;
        // supply follows easy ground: roads are cheap, rough ground expensive
        var c = stepCost(map, cx, cy, nx, ny, d, 0.8); if (c < 0) continue;
        if (dist[cur] + c < dist[n]) { dist[n] = dist[cur] + c; open.push(n, dist[n]); }
      }
    }
    return dist;
  };

  // Walk down a distance field from (x,y) to its source. Returns tile-centre points.
  TAW.traceField = function (map, field, x, y) {
    var pts = [], cx = Math.floor(x), cy = Math.floor(y), guard = 0;
    if (field[cy * W + cx] >= 1e9) return null;
    pts.push({ x: x, y: y });
    while (field[cy * W + cx] > 0 && guard++ < 400) {
      var best = -1, bv = field[cy * W + cx];
      for (var i = 0; i < 8; i++) {
        var nx = cx + DIRS[i][0], ny = cy + DIRS[i][1];
        if (nx < 0 || ny < 0 || nx >= W || ny >= H) continue;
        var v = field[ny * W + nx]; if (v < bv) { bv = v; best = i; }
      }
      if (best < 0) break;
      cx += DIRS[best][0]; cy += DIRS[best][1];
      pts.push({ x: cx + 0.5, y: cy + 0.5 });
    }
    return pts;
  };
})();
