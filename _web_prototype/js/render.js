// Canvas rendering: an ink-on-parchment campaign map.
(function () {
  var T = TAW.T, TILE = TAW.TILE, W = TAW.MAP_W, H = TAW.MAP_H;
  var COL = { p: '#2f5d8a', pDark: '#1d3d5e', e: '#a8322d', eDark: '#6e1d1a', ink: '#2b2420', gold: '#d9a521' };
  TAW.COL = COL;
  TAW.cam = { x: 0, y: 0, z: 1 };
  var terrainCanvas = null, fogCanvas = null, fogCtx = null;

  function hash(x, y, s) {
    var n = x * 374761393 + y * 668265263 + (s || 0) * 1442695041;
    n = (n ^ (n >>> 13)) * 1274126177;
    return ((n ^ (n >>> 16)) >>> 0) / 4294967295;
  }

  TAW.buildTerrainCanvas = function () {
    var map = TAW.map;
    var c = document.createElement('canvas'); c.width = W * TILE; c.height = H * TILE;
    var g = c.getContext('2d');
    g.fillStyle = '#e4d8b4'; g.fillRect(0, 0, c.width, c.height);
    var x, y, t, px, py, i;
    for (y = 0; y < H; y++) for (x = 0; x < W; x++) {
      t = map.tiles[y * W + x]; px = x * TILE; py = y * TILE;
      var base = TAW.TERRAIN[t].color;
      if (t === T.ROAD || t === T.TOWN || t === T.SHRINE) base = TAW.TERRAIN[T.OPEN].color;
      g.fillStyle = base; g.fillRect(px, py, TILE + 0.5, TILE + 0.5);
      g.globalAlpha = 0.025 + hash(x, y) * 0.03; g.fillStyle = hash(y, x) > 0.5 ? '#fff' : '#000';
      g.fillRect(px, py, TILE, TILE); g.globalAlpha = 1;
    }
    // paper speckle
    for (i = 0; i < 9000; i++) {
      g.fillStyle = 'rgba(60,40,20,' + (0.04 + hash(i, 7) * 0.06) + ')';
      g.fillRect(hash(i, 1) * c.width, hash(i, 2) * c.height, 1.2, 1.2);
    }
    // roads
    g.strokeStyle = '#a88d62'; g.lineWidth = 5; g.lineCap = 'round';
    var isRoad = function (x, y) { var tt = TAW.tileAt(map, x, y); return tt === T.ROAD || tt === T.BRIDGE || tt === T.TOWN || tt === T.SHRINE; };
    for (y = 0; y < H; y++) for (x = 0; x < W; x++) {
      if (map.tiles[y * W + x] !== T.ROAD) continue;
      [[1, 0], [0, 1], [1, 1], [1, -1]].forEach(function (d) {
        if (!isRoad(x + d[0], y + d[1])) return;
        if (d[0] && d[1] && (isRoad(x + d[0], y) || isRoad(x, y + d[1]))) return;
        g.beginPath(); g.moveTo(x * TILE + 12, y * TILE + 12); g.lineTo((x + d[0]) * TILE + 12, (y + d[1]) * TILE + 12); g.stroke();
      });
    }
    for (y = 0; y < H; y++) for (x = 0; x < W; x++) {
      t = map.tiles[y * W + x]; px = x * TILE; py = y * TILE;
      if (t === T.FOREST) {
        for (i = 0; i < 3; i++) {
          var tx = px + 4 + hash(x, y, i) * 16, ty = py + 6 + hash(y, x, i + 3) * 14;
          g.fillStyle = '#56704a'; g.beginPath(); g.arc(tx, ty, 4 + hash(x, i, y) * 2, 0, 7); g.fill();
          g.fillStyle = '#3f5636'; g.fillRect(tx - 0.7, ty + 3, 1.4, 4);
        }
      } else if (t === T.HILLS) {
        g.strokeStyle = 'rgba(110,80,45,0.75)'; g.lineWidth = 1.4;
        g.beginPath(); g.arc(px + 12, py + 18, 8, Math.PI * 1.1, Math.PI * 1.9); g.stroke();
        if (hash(x, y) > 0.5) { g.beginPath(); g.arc(px + 6, py + 11, 5, Math.PI * 1.1, Math.PI * 1.9); g.stroke(); }
      } else if (t === T.MARSH) {
        g.strokeStyle = 'rgba(70,100,90,0.7)'; g.lineWidth = 1.2;
        for (i = 0; i < 3; i++) { var my = py + 5 + i * 7, mx = px + 3 + hash(x, y, i) * 8; g.beginPath(); g.moveTo(mx, my); g.lineTo(mx + 8, my); g.stroke(); }
        g.strokeStyle = 'rgba(60,90,50,0.8)'; g.beginPath(); g.moveTo(px + 15, py + 20); g.lineTo(px + 15, py + 13); g.moveTo(px + 15, py + 20); g.lineTo(px + 18, py + 14); g.stroke();
      } else if (t === T.RIVER) {
        g.strokeStyle = 'rgba(230,240,245,0.55)'; g.lineWidth = 1;
        g.beginPath(); g.moveTo(px + 3, py + 8 + hash(x, y) * 6); g.quadraticCurveTo(px + 9, py + 4, px + 15, py + 10); g.stroke();
      } else if (t === T.MOUNTAIN) {
        g.fillStyle = '#6e675d'; g.beginPath(); g.moveTo(px + 2, py + 22); g.lineTo(px + 12, py + 3); g.lineTo(px + 22, py + 22); g.fill();
        g.fillStyle = '#eee8dc'; g.beginPath(); g.moveTo(px + 9, py + 9); g.lineTo(px + 12, py + 3); g.lineTo(px + 15, py + 9); g.fill();
      } else if (t === T.BRIDGE) {
        g.fillStyle = '#7f5d3a'; g.fillRect(px - 2, py + 6, TILE + 4, 12);
        g.strokeStyle = '#4e3822'; g.lineWidth = 1;
        for (i = 0; i < 6; i++) { g.beginPath(); g.moveTo(px - 2 + i * 5, py + 6); g.lineTo(px - 2 + i * 5, py + 18); g.stroke(); }
        g.strokeRect(px - 2, py + 6, TILE + 4, 12);
      } else if (t === T.TOWN) {
        g.fillStyle = '#8a6d4d'; g.strokeStyle = COL.ink; g.lineWidth = 1;
        for (i = 0; i < 3; i++) {
          var hx = px + 3 + hash(x, y, i) * 13, hy = py + 4 + hash(y, x, i) * 12;
          g.fillRect(hx, hy, 6, 5); g.strokeRect(hx, hy, 6, 5);
          g.fillStyle = '#5b3f2a'; g.beginPath(); g.moveTo(hx - 1, hy); g.lineTo(hx + 3, hy - 3); g.lineTo(hx + 7, hy); g.fill(); g.fillStyle = '#8a6d4d';
        }
      } else if (t === T.SHRINE) {
        g.strokeStyle = '#8b1e1e'; g.lineWidth = 2.5;
        g.beginPath(); g.moveTo(px + 3, py + 7); g.lineTo(px + 21, py + 7); g.moveTo(px + 5, py + 11); g.lineTo(px + 19, py + 11);
        g.moveTo(px + 7, py + 7); g.lineTo(px + 7, py + 22); g.moveTo(px + 17, py + 7); g.lineTo(px + 17, py + 22); g.stroke();
      }
    }
    // enemy capital walls
    g.strokeStyle = COL.ink; g.lineWidth = 2; g.setLineDash([4, 2]);
    g.strokeRect(53 * TILE - 2, 12 * TILE - 2, 3 * TILE + 4, 3 * TILE + 4); g.setLineDash([]);
    // landmark labels
    g.font = 'italic 11px Georgia, serif'; g.fillStyle = 'rgba(43,36,32,0.75)'; g.textAlign = 'center';
    [['East heights', 35.5, 7.2], ['West heights', 22.5, 2.6], ['Kessa', 54.5, 11.6], ['Ash Hollow', 50.5, 23.4], ['Southern marsh', 30, 25.8],
     ['Southern forest', 42.5, 31.2], ['West forest', 13, 27.2], ['Ancestral Shrine', 45.5, 36.9], ['Northern forest', 47, 9.2],
     ['Lowen', 50.5, 32.9], ['Tarsk', 56.5, 27.9], ['Hollin', 7.5, 25.9], ['Bridge', 30.5, 13.9], ['Reed wood', 20, 31.3], ['Tarsk hills', 52, 22.7]]
      .forEach(function (l) { g.fillText(l[0], l[1] * TILE, l[2] * TILE); });
    // frame
    g.strokeStyle = 'rgba(43,36,32,0.6)'; g.lineWidth = 3; g.strokeRect(1.5, 1.5, c.width - 3, c.height - 3);
    terrainCanvas = c;
    fogCanvas = document.createElement('canvas'); fogCanvas.width = W; fogCanvas.height = H; fogCtx = fogCanvas.getContext('2d');
  };

  TAW.fitCamera = function (cw, ch) {
    var z = Math.min(cw / (W * TILE), ch / (H * TILE));
    TAW.cam.z = z; TAW.cam.minZ = z * 0.9;
    TAW.cam.x = (W * TILE - cw / z) / 2; TAW.cam.y = (H * TILE - ch / z) / 2;
  };
  TAW.toScreen = function (x, y) { var c = TAW.cam; return { x: (x * TILE - c.x) * c.z, y: (y * TILE - c.y) * c.z }; };
  TAW.toWorld = function (sx, sy) { var c = TAW.cam; return { x: (sx / c.z + c.x) / TILE, y: (sy / c.z + c.y) / TILE }; };

  function updateFog(S) {
    var img = fogCtx.createImageData(W, H), d = img.data, vis = TAW.visGrid;
    for (var i = 0; i < W * H; i++) {
      d[i * 4] = 40; d[i * 4 + 1] = 32; d[i * 4 + 2] = 24;
      d[i * 4 + 3] = vis[i] ? 0 : (S.phase === 'over' ? 0 : 105);
    }
    fogCtx.putImageData(img, 0, 0);
  }

  function drawIcon(g, type, x, y, s, col) {
    g.strokeStyle = col; g.fillStyle = col; g.lineWidth = Math.max(1, s * 0.12);
    g.beginPath();
    if (type === 'spear') {
      g.moveTo(x - s * 0.5, y + s * 0.4); g.lineTo(x + s * 0.5, y - s * 0.4);
      g.moveTo(x + s * 0.5, y - s * 0.4); g.lineTo(x + s * 0.2, y - s * 0.35); g.moveTo(x + s * 0.5, y - s * 0.4); g.lineTo(x + s * 0.42, y - s * 0.12);
    } else if (type === 'archer') {
      g.arc(x - s * 0.15, y, s * 0.45, -1.2, 1.2); g.moveTo(x - s * 0.15 + s * 0.45 * Math.cos(-1.2), y + s * 0.45 * Math.sin(-1.2)); g.lineTo(x - s * 0.15 + s * 0.45 * Math.cos(1.2), y + s * 0.45 * Math.sin(1.2));
      g.moveTo(x - s * 0.5, y); g.lineTo(x + s * 0.4, y);
    } else if (type === 'cavalry') {
      g.moveTo(x - s * 0.55, y + s * 0.35); g.lineTo(x + s * 0.55, y - s * 0.35); g.moveTo(x - s * 0.55, y - s * 0.35); g.lineTo(x + s * 0.55, y + s * 0.35);
    } else if (type === 'scout') {
      g.ellipse(x, y, s * 0.5, s * 0.28, 0, 0, 7); g.stroke(); g.beginPath(); g.arc(x, y, s * 0.12, 0, 7); g.fill(); return;
    } else if (type === 'general') {
      g.moveTo(x - s * 0.3, y + s * 0.45); g.lineTo(x - s * 0.3, y - s * 0.45); g.stroke();
      g.beginPath(); g.moveTo(x - s * 0.3, y - s * 0.45); g.lineTo(x + s * 0.45, y - s * 0.25); g.lineTo(x - s * 0.3, y - s * 0.05); g.fill(); return;
    }
    g.stroke();
  }

  function drawCounter(g, S, u, x, y, opts) {
    var z = TAW.cam.z, w = 1.45 * TILE * z, h = 0.95 * TILE * z;
    var side = opts.side, alpha = opts.alpha || 1;
    g.save(); g.globalAlpha = alpha;
    var routing = opts.status === 'routing';
    if (routing) { g.translate(x, y); g.rotate(Math.sin(S.time * 8 + u.id) * 0.15); g.translate(-x, -y); }
    var fill = side === 0 ? COL.p : COL.e;
    if (opts.ghost) fill = 'rgba(0,0,0,0)';
    if (opts.hidden) g.globalAlpha = alpha * 0.55;
    g.fillStyle = fill; g.strokeStyle = side === 0 ? COL.pDark : COL.eDark; g.lineWidth = Math.max(1, 1.5 * z);
    if (opts.ghost) g.setLineDash([3, 3]);
    g.fillRect(x - w / 2, y - h / 2, w, h); g.strokeRect(x - w / 2, y - h / 2, w, h); g.setLineDash([]);
    drawIcon(g, opts.type, x - w * 0.12, y - h * 0.05, h * 0.62, opts.ghost ? (side === 0 ? COL.p : COL.e) : '#f4ecd8');
    if (opts.ghost) {
      g.fillStyle = COL.e; g.font = 'bold ' + Math.max(9, 11 * z) + 'px Georgia'; g.textAlign = 'center';
      g.fillText('?', x + w * 0.33, y + h * 0.15);
    }
    // bars
    if (opts.str !== undefined && !opts.ghost) {
      var bw = w * 0.32, bx = x + w * 0.14, by = y - h * 0.32;
      g.fillStyle = 'rgba(0,0,0,0.35)'; g.fillRect(bx, by, bw, h * 0.18); g.fillRect(bx, by + h * 0.3, bw, h * 0.18);
      g.fillStyle = '#efe6cf'; g.fillRect(bx, by, bw * TAW.clamp(opts.str / opts.maxStr, 0, 1), h * 0.18);
      if (opts.morale !== undefined) {
        var m = opts.morale / 100;
        g.fillStyle = m > 0.55 ? '#8fd17a' : m > 0.32 ? '#e7c14c' : '#e8643c';
        g.fillRect(bx, by + h * 0.3, bw * m, h * 0.18);
      }
      if (opts.food !== undefined) {
        g.fillStyle = 'rgba(0,0,0,0.35)'; g.fillRect(bx, by + h * 0.6, bw, h * 0.14);
        g.fillStyle = opts.food > 30 ? '#d6b56d' : '#c0392b'; g.fillRect(bx, by + h * 0.6, bw * opts.food / 100, h * 0.14);
      }
    }
    if (opts.fort > 0.2) {
      g.strokeStyle = COL.ink; g.lineWidth = Math.max(1, 2 * z * opts.fort);
      g.beginPath(); g.moveTo(x - w / 2 - 2, y + h / 2 + 3); g.lineTo(x + w / 2 + 2, y + h / 2 + 3); g.stroke();
    }
    g.restore();
    if (routing) {
      g.fillStyle = '#fff'; g.strokeStyle = COL.ink; g.lineWidth = 1;
      g.font = 'bold ' + Math.max(9, 12 * z) + 'px Georgia'; g.textAlign = 'center';
      g.strokeText('ROUT', x, y - h * 0.75); g.fillText('ROUT', x, y - h * 0.75);
    }
  }

  TAW.render = function (g, S, ui) {
    var cv = g.canvas, z = TAW.cam.z;
    g.setTransform(1, 0, 0, 1, 0, 0);
    g.fillStyle = '#3a3128'; g.fillRect(0, 0, cv.width, cv.height);
    var o = TAW.toScreen(0, 0);
    g.imageSmoothingEnabled = true;
    g.drawImage(terrainCanvas, o.x, o.y, W * TILE * z, H * TILE * z);

    // planning: deployment zone
    if (S.phase === 'plan') {
      var a = TAW.toScreen(0, 0), b = TAW.toScreen(14, H);
      g.fillStyle = 'rgba(47,93,138,0.10)'; g.fillRect(a.x, a.y, b.x - a.x, b.y - a.y);
      g.strokeStyle = 'rgba(47,93,138,0.8)'; g.setLineDash([8, 6]); g.lineWidth = 2;
      g.beginPath(); g.moveTo(b.x, a.y); g.lineTo(b.x, b.y); g.stroke(); g.setLineDash([]);
      g.fillStyle = 'rgba(29,61,94,0.85)'; g.font = 'bold 13px Georgia'; g.textAlign = 'left';
      g.fillText('Deployment zone', a.x + 8, a.y + 18);
    }

    // supply lines
    S.units.forEach(function (u) {
      var path = TAW.supplyPaths[u.id];
      if (!path || path.length < 2 || u.status === 'broken' || u.fake) return;
      var mine = u.side === 0;
      var sel = ui.selected.indexOf(u.id) >= 0;
      g.lineWidth = sel ? 2.5 : 1.3;
      if (mine) {
        g.strokeStyle = !u.supplied ? 'rgba(192,40,30,0.9)' : u.supplyEff < 0.6 ? 'rgba(200,140,30,0.75)' : 'rgba(60,120,60,' + (sel ? 0.9 : 0.45) + ')';
        g.setLineDash(u.supplied ? [6, 4] : [2, 4]);
        g.beginPath();
        path.forEach(function (p, i) { var s = TAW.toScreen(p.x, p.y); if (i) g.lineTo(s.x, s.y); else g.moveTo(s.x, s.y); });
        g.stroke();
      } else if (S.phase !== 'plan') {
        g.strokeStyle = u.supplied ? 'rgba(130,50,40,0.55)' : 'rgba(130,50,40,0.25)'; g.setLineDash([4, 4]);
        var drawing = false; g.beginPath();
        path.forEach(function (p) {
          var vis = TAW.visGrid[Math.floor(p.y) * W + Math.floor(p.x)] || S.phase === 'over';
          var s = TAW.toScreen(p.x, p.y);
          if (vis) { if (drawing) g.lineTo(s.x, s.y); else { g.moveTo(s.x, s.y); drawing = true; } } else drawing = false;
        });
        g.stroke();
      }
      g.setLineDash([]);
    });

    // depots
    S.depots.forEach(function (d) {
      var s = TAW.toScreen(d.x, d.y), r = 0.55 * TILE * z;
      var known = d.side === 0 || d.origSide === 0 || d.kind === 'home' || TAW.visGrid[Math.floor(d.y) * W + Math.floor(d.x)] || S.phase === 'over' || d.name.indexOf('Ash') === 0 || d.name === 'Bridge camp';
      if (!known) return;
      g.fillStyle = d.side === 0 ? COL.p : COL.e; g.strokeStyle = COL.ink; g.lineWidth = 1.5;
      g.beginPath(); g.moveTo(s.x - r, s.y - r * 0.2); g.lineTo(s.x, s.y - r); g.lineTo(s.x + r, s.y - r * 0.2); g.closePath(); g.fill(); g.stroke();
      g.fillRect(s.x - r * 0.75, s.y - r * 0.2, r * 1.5, r * 1.0); g.strokeRect(s.x - r * 0.75, s.y - r * 0.2, r * 1.5, r * 1.0);
      g.fillStyle = 'rgba(43,36,32,0.9)'; g.font = Math.max(10, 11 * z) + 'px Georgia'; g.textAlign = 'center';
      g.fillText(d.name, s.x, s.y + r * 1.6);
      if (d.capture > 0) {
        g.strokeStyle = COL.gold; g.lineWidth = 3;
        g.beginPath(); g.arc(s.x, s.y, r * 1.4, -Math.PI / 2, -Math.PI / 2 + Math.PI * 2 * Math.min(1, d.capture)); g.stroke();
      }
    });

    // decoy camps
    S.decoys.forEach(function (dc) {
      var show = dc.side === 0 || (dc.seenBy && dc.seenBy[0]) || dc.exposed || S.phase === 'over';
      if (!show) return;
      var s = TAW.toScreen(dc.x, dc.y), r = 0.4 * TILE * z;
      g.globalAlpha = dc.side === 0 ? 0.6 : 1;
      for (var i = 0; i < 3; i++) {
        var tx = s.x + (i - 1) * r * 1.6;
        g.fillStyle = dc.side === 0 ? COL.p : COL.e;
        g.beginPath(); g.moveTo(tx - r * 0.8, s.y + r * 0.6); g.lineTo(tx, s.y - r * 0.7); g.lineTo(tx + r * 0.8, s.y + r * 0.6); g.fill();
      }
      if (!dc.exposed) { g.fillStyle = '#f2a23a'; g.beginPath(); g.arc(s.x, s.y + r * 1.1, r * 0.35 + Math.sin(S.time * 9) * 1, 0, 7); g.fill(); }
      g.globalAlpha = 1;
      if (dc.exposed) {
        g.strokeStyle = COL.ink; g.lineWidth = 2; g.beginPath();
        g.moveTo(s.x - r * 2, s.y - r); g.lineTo(s.x + r * 2, s.y + r); g.moveTo(s.x + r * 2, s.y - r); g.lineTo(s.x - r * 2, s.y + r); g.stroke();
      }
      if (dc.side === 0) { g.fillStyle = COL.pDark; g.font = 'italic ' + Math.max(9, 10 * z) + 'px Georgia'; g.textAlign = 'center'; g.fillText('decoy', s.x, s.y + r * 2.2); }
    });

    // intelligence report markers
    if (ui.showReports) {
      S.reports.forEach(function (r) {
        if (r.x === undefined) return;
        if (S.time - r.t > TAW.DAY_SECONDS * 4 && r.verified !== null) return;
        var s = TAW.toScreen(r.x, r.y), rad = Math.max(7, 0.42 * TILE * z);
        var hl = ui.hoverReport === r.id;
        g.globalAlpha = r.verified === 'false' ? 0.55 : 0.9;
        g.fillStyle = r.verified === 'false' ? '#888' : ['#000', '#c77d2e', '#c9a227', '#7d9a3a', '#3f8a4a', '#2c6e8a'][r.rel];
        g.beginPath(); g.arc(s.x, s.y, hl ? rad * 1.4 : rad, 0, 7); g.fill();
        g.strokeStyle = COL.ink; g.lineWidth = hl ? 2.5 : 1; g.stroke();
        g.fillStyle = '#fff'; g.font = 'bold ' + Math.round(rad * 1.3) + 'px Georgia'; g.textAlign = 'center';
        g.fillText(r.verified === 'false' ? '✗' : r.verified === 'confirmed' ? '✓' : (r.src === 'Scout' ? '!' : '?'), s.x, s.y + rad * 0.45);
        g.globalAlpha = 1;
      });
    }

    // fallback position
    if (S.fallback) {
      var fb = TAW.toScreen(S.fallback.x, S.fallback.y);
      g.strokeStyle = COL.pDark; g.lineWidth = 2;
      g.beginPath(); g.moveTo(fb.x, fb.y + 10); g.lineTo(fb.x, fb.y - 14); g.stroke();
      g.fillStyle = '#e9e0c5'; g.beginPath(); g.moveTo(fb.x, fb.y - 14); g.lineTo(fb.x + 13, fb.y - 9); g.lineTo(fb.x, fb.y - 4); g.fill(); g.stroke();
      g.fillStyle = COL.pDark; g.font = 'italic 11px Georgia'; g.textAlign = 'center'; g.fillText('fallback', fb.x, fb.y + 22);
    }

    // order lines for selected units
    S.units.forEach(function (u) {
      if (u.side !== 0 || ui.selected.indexOf(u.id) < 0 || u.status === 'broken') return;
      var o2 = u.order; if (!o2 || o2.x === undefined) return;
      var s1 = TAW.toScreen(u.x, u.y), s2 = TAW.toScreen(o2.x, o2.y);
      var OC = { move: '#2f5d8a', attack: '#a8322d', hold: '#555', probe: '#8a5a2f', feint: '#8a2f86', ambush: '#2f6e3a', raid: '#b5651d' };
      var legs = [[s1, s2, o2.type]], prev = s2;
      (u.queue || []).forEach(function (q) { var sq = TAW.toScreen(q.x, q.y); legs.push([prev, sq, q.type]); prev = sq; });
      legs.forEach(function (leg) {
        if (Math.hypot(leg[1].x - leg[0].x, leg[1].y - leg[0].y) < 6) return;
        g.strokeStyle = OC[leg[2]] || '#333';
        g.lineWidth = 2; g.setLineDash([7, 5]);
        g.beginPath(); g.moveTo(leg[0].x, leg[0].y); g.lineTo(leg[1].x, leg[1].y); g.stroke(); g.setLineDash([]);
        g.beginPath(); g.arc(leg[1].x, leg[1].y, 5, 0, 7); g.stroke();
      });
    });
    // pending messenger orders (where the order will send them)
    S.messengers.forEach(function (m) {
      var vis = m.side === 0 || TAW.visGrid[Math.floor(m.y) * W + Math.floor(m.x)];
      if (!vis) return;
      var s = TAW.toScreen(m.x, m.y);
      g.fillStyle = m.side === 0 ? '#f8f2e0' : '#f2c9c0'; g.strokeStyle = m.side === 0 ? COL.p : COL.e; g.lineWidth = 2;
      g.beginPath(); g.arc(s.x, s.y, Math.max(3, 4 * z), 0, 7); g.fill(); g.stroke();
      if (m.side === 0) {
        var tu = TAW.unit(S, m.unitId);
        if (tu) { g.strokeStyle = 'rgba(47,93,138,0.35)'; g.lineWidth = 1; g.setLineDash([2, 3]); g.beginPath(); g.moveTo(s.x, s.y); var ts = TAW.toScreen(tu.x, tu.y); g.lineTo(ts.x, ts.y); g.stroke(); g.setLineDash([]); }
      }
    });

    // enemy ghosts (last known positions)
    if (S.phase === 'play') {
      Object.keys(S.ghosts).forEach(function (id) {
        var gh = S.ghosts[id], u = TAW.unit(S, +id);
        if (u && u.vis[0]) return;
        var s = TAW.toScreen(gh.x, gh.y);
        drawCounter(g, S, { id: +id }, s.x, s.y, { side: 1, type: gh.type, ghost: true, alpha: 0.75 });
        g.fillStyle = 'rgba(110,29,26,0.9)'; g.font = 'italic ' + Math.max(9, 10 * z) + 'px Georgia'; g.textAlign = 'center';
        g.fillText('seen day ' + (1 + Math.floor(gh.t / TAW.DAY_SECONDS)), s.x, s.y + 0.95 * TILE * z);
      });
    }

    // units
    S.units.forEach(function (u) {
      if (u.status === 'broken') return;
      var seen = u.side === 0 || u.vis[0] || S.phase === 'over';
      if (!seen) return;
      if (u.side === 1 && S.phase === 'plan') return;
      var s = TAW.toScreen(u.x, u.y);
      var showFake = u.fake && (u.side === 0 || S.phase === 'over');
      drawCounter(g, S, u, s.x, s.y, {
        side: u.side, type: u.type, status: u.status, str: u.fake ? u.maxStr : u.str, maxStr: u.maxStr,
        morale: u.side === 0 && !u.fake ? u.morale : undefined, food: u.side === 0 && !u.fake ? u.food : undefined,
        fort: u.fort, hidden: u.hidden || showFake, alpha: showFake ? 0.6 : 1
      });
      var w = 1.45 * TILE * z, h = 0.95 * TILE * z;
      if (showFake) { g.fillStyle = COL.ink; g.font = 'italic ' + Math.max(9, 10 * z) + 'px Georgia'; g.textAlign = 'center'; g.fillText('straw men', s.x, s.y + h); }
      if (ui.selected.indexOf(u.id) >= 0) {
        g.strokeStyle = COL.gold; g.lineWidth = 3; g.strokeRect(s.x - w / 2 - 3, s.y - h / 2 - 3, w + 6, h + 6);
      }
      if (u.engaged && u.status === 'ok') {
        for (var k = 0; k < 3; k++) {
          var ang = (S.time * 13 + u.id * 3 + k * 2.1) % 6.28;
          g.fillStyle = 'rgba(255,' + (150 + k * 30) + ',60,0.9)';
          g.beginPath(); g.arc(s.x + Math.cos(ang) * w * 0.6, s.y + Math.sin(ang) * h * 0.7, 2 + k, 0, 7); g.fill();
        }
      }
      if (u.firing && u.status === 'ok') {
        var tg = TAW.unit(S, u.firing);
        if (tg && (tg.side === 0 || tg.vis[0])) {
          var ts = TAW.toScreen(tg.x, tg.y), ph = (S.time * 3) % 1;
          g.strokeStyle = 'rgba(43,36,32,0.7)'; g.lineWidth = 1;
          var ax = s.x + (ts.x - s.x) * ph, ay = s.y + (ts.y - s.y) * ph;
          g.beginPath(); g.moveTo(ax, ay); g.lineTo(ax + (ts.x - s.x) * 0.06, ay + (ts.y - s.y) * 0.06); g.stroke();
        }
      }
      if (u.surrounded === 2 && u.status === 'ok') {
        g.strokeStyle = '#c0392b'; g.lineWidth = 2; g.setLineDash([3, 3]);
        g.beginPath(); g.arc(s.x, s.y, w * 0.85, 0, 7); g.stroke(); g.setLineDash([]);
      }
      if (u.side === 0 && u.campfires) { g.fillStyle = '#f2a23a'; g.beginPath(); g.arc(s.x - w * 0.55, s.y + h * 0.55, 3 * z + 1, 0, 7); g.fill(); }
      if (u.side === 0 && u.reserve && S.phase === 'plan') { g.fillStyle = COL.pDark; g.font = 'bold ' + Math.max(9, 10 * z) + 'px Georgia'; g.textAlign = 'center'; g.fillText('RESERVE', s.x, s.y - h * 0.8); }
      if (u.side === 0 && !u.supplied && !u.fake && S.phase === 'play') { g.fillStyle = '#c0392b'; g.font = 'bold ' + Math.max(9, 10 * z) + 'px Georgia'; g.textAlign = 'center'; g.fillText('NO SUPPLY', s.x, s.y + h * 1.05); }
    });

    // siege progress
    if (S.siege.progress > 0 && S.phase === 'play') {
      var cs = TAW.toScreen(54.5, 11.2);
      g.fillStyle = 'rgba(0,0,0,0.5)'; g.fillRect(cs.x - 40, cs.y - 8, 80, 8);
      g.fillStyle = COL.gold; g.fillRect(cs.x - 40, cs.y - 8, 80 * Math.min(1, S.siege.progress / 6), 8);
    }

    // fog of war
    updateFog(S);
    g.imageSmoothingEnabled = true;
    g.drawImage(fogCanvas, o.x, o.y, W * TILE * z, H * TILE * z);

    // selection box
    if (ui.drag && ui.drag.box) {
      g.strokeStyle = COL.gold; g.lineWidth = 1.5; g.setLineDash([4, 3]);
      g.strokeRect(ui.drag.x0, ui.drag.y0, ui.drag.x1 - ui.drag.x0, ui.drag.y1 - ui.drag.y0); g.setLineDash([]);
    }
    // targeting cursor hint
    if (ui.mode && ui.mouse) {
      g.fillStyle = 'rgba(43,36,32,0.85)'; g.font = 'bold 12px Georgia'; g.textAlign = 'left';
      g.fillText(ui.modeLabel || ui.mode, ui.mouse.x + 14, ui.mouse.y - 8);
    }
  };
})();
