// Input, side panel, planning phase, debrief, field notebook and menus.
(function () {
  var DAY = TAW.DAY_SECONDS, T = TAW.T;
  var UI = TAW.ui = {
    selected: [], mode: null, modeLabel: '', mouse: null, drag: null, showReports: true,
    tab: 'orders', planTab: 'factors', speed: 1, paused: true, hoverReport: null, planTimer: 240,
    newReports: 0, forced: false, lastSide: '', guessed: null
  };
  var $ = function (id) { return document.getElementById(id); };
  var cv, ctx;
  function S() { return TAW.S; }
  function esc(s) { return String(s).replace(/[&<>"]/g, function (c) { return { '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;' }[c]; }); }
  function stars(n) { return '★★★★★'.slice(0, n) + '<span style="color:#cbbd9c">' + '★★★★★'.slice(n) + '</span>'; }
  function pct(v) { return Math.round(v) + '%'; }
  function bar(v, max, col) { return '<div class="bar"><i style="width:' + Math.max(0, Math.min(100, v / max * 100)) + '%;background:' + col + '"></i></div>'; }
  function moraleCol(m) { return m > 55 ? '#5aa055' : m > 32 ? '#d4a52a' : '#d2553a'; }

  // ---------------------------------------------------------------- init
  UI.init = function () {
    cv = $('cv'); ctx = cv.getContext('2d');
    window.addEventListener('resize', UI.resize);
    UI.resize();
    cv.addEventListener('mousedown', onDown);
    window.addEventListener('mousemove', onMove);
    window.addEventListener('mouseup', onUp);
    cv.addEventListener('contextmenu', function (e) { e.preventDefault(); onRight(e); });
    cv.addEventListener('wheel', onWheel, { passive: false });
    cv.addEventListener('mouseleave', function () { $('tip').style.display = 'none'; UI.mouse = null; });
    window.addEventListener('keydown', onKey);
    $('side').addEventListener('mousedown', onSideAction);
    $('side').addEventListener('mouseover', function (e) {
      var r = e.target.closest('[data-rep]'); UI.hoverReport = r ? +r.getAttribute('data-rep') : null;
    });
    document.querySelectorAll('#speedBtns button').forEach(function (b) {
      b.addEventListener('click', function () { setSpeed(+b.getAttribute('data-speed')); });
    });
    $('bReports').addEventListener('click', function () { UI.showReports = !UI.showReports; updateTop(); });
    $('bHelp').addEventListener('click', function () { showHelp(); });
    $('bMenu').addEventListener('click', function () { UI.paused = true; showMenu(); });
    var sel = $('tObj');
    Object.keys(TAW.OBJECTIVES).forEach(function (k) { var o = document.createElement('option'); o.value = k; o.textContent = TAW.OBJECTIVES[k].label; sel.appendChild(o); });
    sel.addEventListener('change', function () {
      var s = S(); if (!s) return;
      if (s.phase === 'plan') { s.planning.objective = sel.value; s.sides[0].objective = sel.value; UI.renderSide(true); return; }
      if (s.phase !== 'play') return;
      s.sides[0].objective = sel.value;
      s.orderSlowUntil = s.time + DAY * 2;
      TAW.log(s, 'You changed the plan to "' + TAW.OBJECTIVES[sel.value].label + '". Riders will be slower for two days while officers re-learn it.', 'bad');
    });
    document.querySelectorAll('.overlay').forEach(function (o) {
      o.addEventListener('click', function (e) {
        var b = e.target.closest('[data-act]'); if (b) overlayAction(b.getAttribute('data-act'), b);
      });
    });
    TAW.onLog = function (l) { pushLog(l.text, l.kind); };
    TAW.onReport = function () { UI.newReports++; };
    TAW.onFinish = function () { setTimeout(showDebrief, 900); };
    showMenu();
  };

  UI.resize = function () {
    var r = $('view').getBoundingClientRect();
    cv.width = r.width; cv.height = r.height;
    if (TAW.cam.z === 1 || !UI.fitted) { TAW.fitCamera(cv.width, cv.height); UI.fitted = true; }
  };

  function setSpeed(sp) {
    if (sp === 0) UI.paused = !UI.paused;
    else { UI.speed = sp; UI.paused = false; }
    updateTop();
  }

  function pushLog(text, kind) {
    var d = document.createElement('div'); d.className = kind || ''; d.textContent = text;
    var L = $('log'); L.appendChild(d);
    while (L.children.length > 6) L.removeChild(L.firstChild);
    setTimeout(function () { if (d.parentNode) d.parentNode.removeChild(d); }, 12500);
  }

  // ---------------------------------------------------------------- picking
  function unitAt(w, opts) {
    var s = S(), best = null, bd = 0.85;
    s.units.forEach(function (u) {
      if (u.status === 'broken') return;
      if (u.side === 1 && !u.vis[0]) return;
      if (u.side === 1 && s.phase === 'plan') return;
      if (opts && opts.side !== undefined && u.side !== opts.side) return;
      var d = Math.hypot(u.x - w.x, (u.y - w.y) * 1.4);
      if (d < bd) { bd = d; best = u; }
    });
    return best;
  }
  function ghostAt(w) {
    var s = S(), best = null, bd = 0.85;
    Object.keys(s.ghosts).forEach(function (id) {
      var g = s.ghosts[id]; var d = Math.hypot(g.x - w.x, (g.y - w.y) * 1.4);
      if (d < bd) { bd = d; best = { id: +id, g: g }; }
    });
    return best;
  }
  function reportAt(sx, sy) {
    var s = S(); if (!UI.showReports) return null;
    var best = null;
    s.reports.forEach(function (r) {
      if (r.x === undefined) return;
      if (s.time - r.t > DAY * 4 && r.verified !== null) return;
      var p = TAW.toScreen(r.x, r.y);
      if (Math.hypot(p.x - sx, p.y - sy) < Math.max(9, 0.42 * TAW.TILE * TAW.cam.z)) best = r;
    });
    return best;
  }
  function selUnits() { var s = S(); return UI.selected.map(function (id) { return TAW.unit(s, id); }).filter(function (u) { return u && u.status !== 'broken' && !u.fake; }); }

  // ---------------------------------------------------------------- mouse
  function evPos(e) { var r = cv.getBoundingClientRect(); return { x: e.clientX - r.left, y: e.clientY - r.top }; }

  function onDown(e) {
    var s = S(); if (!s) return;
    var p = evPos(e), w = TAW.toWorld(p.x, p.y);
    if (e.button === 1) { UI.drag = { pan: true, sx: p.x, sy: p.y, cx: TAW.cam.x, cy: TAW.cam.y }; e.preventDefault(); return; }
    if (e.button !== 0) return;
    if (UI.mode) return;
    var u = unitAt(w, { side: 0 });
    if (s.phase === 'plan' && u && !u.fake) {
      UI.drag = { unit: u.id, moved: false, x0: p.x, y0: p.y };
      if (UI.selected.indexOf(u.id) < 0) UI.selected = e.shiftKey ? UI.selected.concat([u.id]) : [u.id];
      UI.renderSide(true);
      return;
    }
    UI.drag = { box: false, x0: p.x, y0: p.y, x1: p.x, y1: p.y };
  }

  function onMove(e) {
    var s = S(); if (!s || !cv) return;
    var p = evPos(e);
    var inside = p.x >= 0 && p.y >= 0 && p.x <= cv.width && p.y <= cv.height;
    UI.mouse = inside ? p : null;
    var d = UI.drag;
    if (d && d.pan) { TAW.cam.x = d.cx - (p.x - d.sx) / TAW.cam.z; TAW.cam.y = d.cy - (p.y - d.sy) / TAW.cam.z; clampCam(); return; }
    if (d && d.unit) {
      var u = TAW.unit(s, d.unit), w = TAW.toWorld(p.x, p.y);
      if (Math.hypot(p.x - d.x0, p.y - d.y0) > 4) d.moved = true;
      if (d.moved && w.x > 1 && w.x < 13.8 && w.y > 0.6 && w.y < TAW.MAP_H - 0.6 && TAW.passable(TAW.map, w.x, w.y)) {
        u.x = w.x; u.y = w.y; u.homeX = w.x; u.homeY = w.y; u.order = { type: 'hold', x: w.x, y: w.y }; u.path = null;
      }
      return;
    }
    if (d && d.x0 !== undefined && d.box !== undefined) {
      d.x1 = p.x; d.y1 = p.y;
      if (Math.abs(d.x1 - d.x0) > 6 || Math.abs(d.y1 - d.y0) > 6) d.box = true;
    }
    if (inside) updateTip(p); else $('tip').style.display = 'none';
  }

  function onUp(e) {
    var s = S(); if (!s || !cv) return;
    var d = UI.drag; UI.drag = null;
    var p = evPos(e), w = TAW.toWorld(p.x, p.y);
    if (d && d.pan) return;
    if (e.button !== 0) return;
    if (UI.mode && e.target === cv) { modeClick(w, e.shiftKey); return; }
    if (!d) return;
    if (d.unit) { if (d.moved) { TAW.visibilityNow(s); TAW.supplyNow(s); } UI.renderSide(true); return; }
    if (d.x0 !== undefined && (Math.abs(p.x - d.x0) > 6 || Math.abs(p.y - d.y0) > 6)) { d.box = true; d.x1 = p.x; d.y1 = p.y; }
    if (d.box) {
      var a = TAW.toWorld(Math.min(d.x0, d.x1), Math.min(d.y0, d.y1)), b = TAW.toWorld(Math.max(d.x0, d.x1), Math.max(d.y0, d.y1));
      var ids = s.units.filter(function (u) { return u.side === 0 && !u.fake && u.status !== 'broken' && u.x >= a.x && u.x <= b.x && u.y >= a.y && u.y <= b.y; }).map(function (u) { return u.id; });
      UI.selected = e.shiftKey ? UI.selected.concat(ids) : ids;
    } else {
      var rep = reportAt(p.x, p.y);
      var u = unitAt(w);
      if (u && u.side === 0 && !u.fake) {
        if (e.shiftKey) { var i = UI.selected.indexOf(u.id); if (i >= 0) UI.selected.splice(i, 1); else UI.selected.push(u.id); }
        else UI.selected = [u.id];
      } else if (rep) { UI.tab = 'intel'; UI.hoverReport = rep.id; }
      else if (!e.shiftKey) UI.selected = [];
    }
    UI.renderSide(true);
  }

  function onRight(e) {
    var s = S(); if (!s || s.phase === 'over') return;
    if (UI.mode) { UI.mode = null; return; }
    var p = evPos(e), w = TAW.toWorld(p.x, p.y);
    var units = selUnits(); if (!units.length) return;
    var foe = unitAt(w, { side: 1 });
    var gh = !foe && ghostAt(w);
    var order = foe ? { type: 'attack', targetId: foe.id, x: foe.x, y: foe.y } : gh ? { type: 'attack', x: gh.g.x, y: gh.g.y } : { type: 'move', x: w.x, y: w.y };
    giveOrder(units, order, e.shiftKey);
  }

  function onWheel(e) {
    e.preventDefault();
    var p = evPos(e), before = TAW.toWorld(p.x, p.y);
    var z = TAW.cam.z * (e.deltaY < 0 ? 1.12 : 1 / 1.12);
    TAW.cam.z = Math.max(TAW.cam.minZ || 0.3, Math.min(3, z));
    TAW.cam.x = before.x * TAW.TILE - p.x / TAW.cam.z;
    TAW.cam.y = before.y * TAW.TILE - p.y / TAW.cam.z;
    clampCam();
  }
  function clampCam() {
    var c = TAW.cam, ww = TAW.MAP_W * TAW.TILE, hh = TAW.MAP_H * TAW.TILE;
    var vw = cv.width / c.z, vh = cv.height / c.z;
    c.x = vw >= ww ? (ww - vw) / 2 : Math.max(-40, Math.min(ww - vw + 40, c.x));
    c.y = vh >= hh ? (hh - vh) / 2 : Math.max(-40, Math.min(hh - vh + 40, c.y));
  }
  UI.panKeys = {};
  UI.tickPan = function (dt) {
    var k = UI.panKeys, sp = 600 * dt / TAW.cam.z;
    if (k.left) TAW.cam.x -= sp; if (k.right) TAW.cam.x += sp; if (k.up) TAW.cam.y -= sp; if (k.down) TAW.cam.y += sp;
    if (k.left || k.right || k.up || k.down) clampCam();
  };

  function onKey(e) {
    var s = S();
    if (e.target.tagName === 'SELECT' || e.target.tagName === 'INPUT') return;
    var down = e.type === 'keydown';
    var map = { ArrowLeft: 'left', ArrowRight: 'right', ArrowUp: 'up', ArrowDown: 'down' };
    if (map[e.key]) { UI.panKeys[map[e.key]] = down; e.preventDefault(); return; }
    if (!down || !s) return;
    if (document.querySelector('.overlay.show')) { if (e.key === 'Escape') hideOverlays(); return; }
    if (e.key === ' ') { e.preventDefault(); if (s.phase === 'play') setSpeed(0); return; }
    if (e.key === '1') return setSpeed(1);
    if (e.key === '2') return setSpeed(2);
    if (e.key === '3') return setSpeed(4);
    if (e.key === 'Escape') { UI.mode = null; UI.selected = []; UI.renderSide(true); return; }
    var up = e.key.toUpperCase();
    Object.keys(TAW.ORDERS).forEach(function (k) { if (TAW.ORDERS[k].key === up && selUnits().length) startMode(k); });
  }
  window.addEventListener('keyup', function (e) {
    var map = { ArrowLeft: 'left', ArrowRight: 'right', ArrowUp: 'up', ArrowDown: 'down' };
    if (map[e.key]) UI.panKeys[map[e.key]] = false;
  });

  function startMode(m) {
    var labels = { fallback: 'Click to set the fallback position', depot: 'Click where to build a forward depot (150)', decoy: 'Click where to set a decoy camp (100)', dummy: 'Click where to raise a straw regiment (60)' };
    UI.mode = m;
    UI.modeLabel = labels[m] || (TAW.ORDERS[m].label + ': click a target (right-click to cancel)');
  }

  function modeClick(w, keep) {
    var s = S(), m = UI.mode, err = null;
    if (!keep) UI.mode = null;
    if (m === 'fallback') { s.fallback = { x: w.x, y: w.y }; TAW.log(s, 'Fallback position set ' + TAW.placeName(w.x, w.y) + '. Routed troops will rally there.', 'info'); UI.renderSide(true); return; }
    if (m === 'depot') err = TAW.buildForwardDepot(s, w.x, w.y);
    else if (m === 'decoy') err = TAW.buildDecoyCamp(s, w.x, w.y);
    else if (m === 'dummy') err = TAW.buildDummy(s, w.x, w.y);
    else if (TAW.ORDERS[m]) {
      var foe = unitAt(w, { side: 1 });
      var o = { type: m, x: w.x, y: w.y };
      if (m === 'attack' && foe) { o.targetId = foe.id; o.x = foe.x; o.y = foe.y; }
      giveOrder(selUnits(), o, keep);
      return;
    }
    if (err) pushLog(err, 'bad');
    UI.renderSide(true);
  }

  function giveOrder(units, order, append) {
    var s = S(); if (!units.length) return;
    order.forced = UI.forced;
    if (append) order.append = true;
    var ids = units.map(function (u) { return u.id; });
    // spread multiple units around the point so they do not stack
    if (ids.length > 1 && !order.targetId) {
      ids.forEach(function (id, i) {
        var o = JSON.parse(JSON.stringify(order));
        var ang = i * 2.4, r = i === 0 ? 0 : 1.1 + 0.25 * i;
        o.x += Math.cos(ang) * r; o.y += Math.sin(ang) * r;
        if (!TAW.passable(TAW.map, o.x, o.y)) { o.x = order.x; o.y = order.y; }
        TAW.issueOrder(s, 0, [id], o);
      });
    } else TAW.issueOrder(s, 0, ids, order);
    if (s.phase === 'plan') {
      s.planning.ordered = s.planning.ordered || {};
      ids.forEach(function (id) { s.planning.ordered[id] = true; });
      s.planning.orders = Object.keys(s.planning.ordered).length;
    }
    UI.renderSide(true);
  }

  // ---------------------------------------------------------------- tooltip
  function updateTip(p) {
    var s = S(), tip = $('tip'), w = TAW.toWorld(p.x, p.y), html = '';
    var rep = reportAt(p.x, p.y), u = unitAt(w), gh = !u && ghostAt(w);
    if (rep) {
      html = '<b>' + esc(rep.src) + '</b> <span class="stars">' + stars(rep.rel) + '</span> · day ' + rep.day + '<br>' + esc(rep.text) +
        (rep.verified ? '<br><i>' + (rep.verified === 'false' ? 'Proved false' : 'Confirmed by your troops') + '</i>' : '');
    } else if (u && u.side === 0) {
      html = unitTip(u);
    } else if (u) {
      var ut = TAW.UNIT_TYPES[u.type];
      html = '<b>Enemy ' + esc(u.name) + '</b><br>' + ut.label + ', about ' + Math.round((u.fake ? u.maxStr : u.str) / 100) * 100 + ' men' +
        (u.status === 'routing' || u.feigning ? '<br><b>Fleeing in disorder</b>' : '') + (u.engaged ? '<br>Engaged in battle' : '');
    } else if (gh) {
      html = '<b>Enemy ' + TAW.UNIT_TYPES[gh.g.type].label + '</b> (last seen day ' + (1 + Math.floor(gh.g.t / DAY)) + ')<br>About ' + Math.round(gh.g.apparent / 100) * 100 + ' men when seen. It may have moved.';
    } else {
      var tr = TAW.terrainAt(TAW.map, w.x, w.y);
      if (w.x < 0 || w.y < 0 || w.x > TAW.MAP_W || w.y > TAW.MAP_H) { tip.style.display = 'none'; return; }
      html = '<b>' + tr.name + '</b> <i>(' + tr.sun + ')</i>';
      if (tr.pass) html += '<br>Movement ×' + tr.move + ' · Defence ×' + tr.def + (tr.sight !== 1 ? ' · Sight ×' + tr.sight : '') + (tr.hides ? '<br>Hides troops from distant eyes. Good for ambush.' : '');
      else html += '<br>Impassable';
      if (!TAW.visGrid[Math.floor(w.y) * TAW.MAP_W + Math.floor(w.x)] && s.phase === 'play') html += '<br><i>Not seen by your troops</i>';
    }
    tip.innerHTML = html; tip.style.display = 'block';
    var x = p.x + 16, y = p.y + 14;
    if (x + 290 > cv.width) x = p.x - 290;
    if (y + 120 > cv.height) y = p.y - 110;
    tip.style.left = x + 'px'; tip.style.top = y + 'px';
  }
  function unitTip(u) {
    if (u.fake) return '<b>Straw regiment</b><br>Banners and straw men. Fools distant eyes only.';
    var ut = TAW.UNIT_TYPES[u.type];
    return '<b>' + esc(u.name) + '</b><br>Captain ' + esc(u.captain) + ' (' + TAW.TRAITS[u.trait].label + ')<br>' +
      Math.round(u.str) + ' / ' + u.maxStr + ' men · morale ' + Math.round(u.morale) + ' · food ' + Math.round(u.food) +
      '<br>Fatigue ' + Math.round(u.fatigue) + (u.fort > 0.1 ? ' · dug in ' + pct(u.fort * 100) : '') +
      '<br>Order: ' + TAW.ORDERS[u.order.type].label + (u.status === 'routing' ? ' · <b>ROUTING</b>' : '') +
      (!u.supplied ? '<br><b style="color:#ff9a7a">Supply line cut</b>' : '');
  }

  // ---------------------------------------------------------------- top bar
  function updateTop() {
    var s = S(); if (!s) return;
    var P = s.sides[0], E = s.sides[1];
    $('tDay').innerHTML = s.phase === 'plan' ? 'Planning · <b>' + Math.floor(UI.planTimer / 60) + ':' + ('0' + Math.floor(UI.planTimer % 60)).slice(-2) + '</b> left'
      : 'Day <b>' + TAW.day(s) + '</b> of ' + TAW.MAX_DAYS;
    $('tTreas').textContent = Math.round(P.treasury);
    $('tTreas').style.color = P.treasury < 300 ? '#ff9a7a' : '';
    $('tSup').style.width = P.support + '%'; $('tSup').style.background = P.support > 45 ? '#8fd17a' : P.support > 25 ? '#e7c14c' : '#e8643c';
    $('tSupN').textContent = Math.round(P.support);
    var r = E.support;
    $('tRes').textContent = r > 55 ? 'Firm' : r > 38 ? 'Wavering' : r > 22 ? 'Shaken' : 'Near collapse';
    var obj = s.phase === 'plan' ? (s.planning.objective || '') : P.objective;
    if ($('tObj').value !== obj) $('tObj').value = obj || 'decisive';
    document.querySelectorAll('#speedBtns button').forEach(function (b) {
      var sp = +b.getAttribute('data-speed');
      b.classList.toggle('on', sp === 0 ? UI.paused : (!UI.paused && UI.speed === sp));
    });
    $('bReports').classList.toggle('on', UI.showReports);
    $('pausedBadge').style.display = (UI.paused && s.phase === 'play') ? 'block' : 'none';
  }
  UI.updateTop = updateTop;

  // ---------------------------------------------------------------- side panel
  UI.renderSide = function (force) {
    var s = S(); if (!s) return;
    var html = s.phase === 'plan' ? planPanel(s) : playPanel(s);
    if (force || html !== UI.lastSide) { $('side').innerHTML = html; UI.lastSide = html; }
  };

  function reportsHtml(s, limit) {
    var list = s.reports.slice().reverse().slice(0, limit || 60);
    if (!list.length) return '<p class="hint">No reports yet.</p>';
    var colors = ['#000', '#c77d2e', '#c9a227', '#7d9a3a', '#3f8a4a', '#2c6e8a'];
    return list.map(function (r) {
      var cls = 'report' + (r.verified === 'false' ? ' false' : '') + (S().time - r.t < DAY * 0.5 && s.phase === 'play' ? ' new' : '');
      var ver = r.verified === 'false' ? ' · proved false' : r.verified === 'confirmed' ? ' · confirmed' : '';
      return '<div class="' + cls + '" style="border-left-color:' + colors[r.rel] + '" data-act="report:' + r.id + '" data-rep="' + r.id + '">' +
        '<div class="meta"><span><b>' + esc(r.src) + '</b> <span class="stars">' + stars(r.rel) + '</span></span><span>' + (r.day ? 'day ' + r.day : 'before war') + ver + '</span></div>' +
        esc(r.text) + '</div>';
    }).join('');
  }

  function factors(s) {
    var pl = s.planning;
    var good = s.units.filter(function (u) { if (u.side !== 0 || u.type === 'general') return false; var t = TAW.tileAt(TAW.map, u.x, u.y); return t === T.HILLS || t === T.FOREST; }).length;
    var calc = calcCount(s);
    return [
      ['The Way', 'Loyalty and public support', 'Support ' + Math.round(s.sides[0].support), 'Support ~' + (Math.round(s.sides[1].support / 5) * 5), 'you'],
      ['Heaven', 'Weather and season', 'Clear autumn, dry roads', 'Same sky', 'even'],
      ['Earth', 'Terrain', good >= 2 ? good + ' regiments on strong ground' : 'Mostly open ground', 'Holds the heights over the bridge', good >= 2 ? 'even' : 'enemy'],
      ['The Commander', 'Preparation of the general', calc + ' of 7 calculations', 'Experienced, character unknown', calc >= 5 ? 'you' : calc >= 3 ? 'even' : 'enemy'],
      ['Method', 'Supply and discipline', 'Short lines from your base', 'Stocked forward camps', 'even']
    ];
  }
  function calcItems(s) {
    var pl = s.planning;
    var good = s.units.filter(function (u) { if (u.side !== 0 || u.type === 'general') return false; var t = TAW.tileAt(TAW.map, u.x, u.y); return t === T.HILLS || t === T.FOREST; }).length;
    return [
      ['Read the intelligence reports', pl.readIntel],
      ['Studied the enemy general\'s record', pl.readRecord],
      ['Chose an objective', !!pl.objective],
      ['Set a fallback position', !!s.fallback],
      ['Kept a regiment in reserve', s.units.some(function (u) { return u.side === 0 && u.reserve; })],
      ['Gave initial orders to 3+ regiments', (pl.orders || 0) >= 3],
      ['Placed 2+ regiments on strong ground', good >= 2]
    ];
  }
  function calcCount(s) { return calcItems(s).filter(function (c) { return c[1]; }).length; }

  function planPanel(s) {
    var pl = s.planning, t = UI.planTab;
    if (t === 'intel') pl.readIntel = true;
    if (t === 'general') pl.readRecord = true;
    var h = '<h2>Planning in the temple</h2>';
    h += '<p class="hint">The war has not begun. Orders given now take effect instantly when it starts. Once it starts, every order travels by rider.</p>';
    h += '<button class="btn primary" data-act="begin" style="width:100%;padding:8px">Begin the campaign</button>';
    h += '<h3>Calculations (' + calcCount(s) + ' of 7)</h3>';
    h += calcItems(s).map(function (c) { return '<div>' + (c[1] ? '<span class="check">✔</span> ' : '<span class="uncheck">○</span> ') + c[0] + '</div>'; }).join('');
    h += '<p class="hint">Each calculation raises starting morale. Five or more also gives prepared positions and faster riders.</p>';
    var tabs = [['intel', 'Intelligence'], ['general', 'Enemy general'], ['factors', 'Five factors'], ['objective', 'Objective'], ['deploy', 'Deploy']];
    h += '<div class="tabs">' + tabs.map(function (x) { return '<button class="tab' + (t === x[0] ? ' on' : '') + '" data-act="ptab:' + x[0] + '">' + x[1] + '</button>'; }).join('') + '</div>';
    if (t === 'intel') {
      h += '<p class="hint">Every report has a source and a reliability rating. Some are false. Markers show on the map; hover for details.</p>' + reportsHtml(s);
    } else if (t === 'general') {
      h += '<div class="unitcard"><div class="nm">' + TAW.ENEMY_GENERAL + '</div><div class="sub">Commander of the Kessa army</div></div>';
      h += '<h3>Known record (hearsay)</h3>';
      s.ai.recordFaults.forEach(function (f) { h += '<div class="report" style="border-left-color:#c9a227">' + esc(TAW.FAULTS[f].record) + '</div>'; });
      h += '<p class="hint">Every general has a weakness. His will show in how he fights, not in what people say about him. Watch what he does.</p>';
    } else if (t === 'factors') {
      h += '<table class="t"><tr><th>Factor</th><th>You</th><th>Enemy</th></tr>';
      var lead = { you: 0, enemy: 0 };
      factors(s).forEach(function (f) {
        lead[f[4]] = (lead[f[4]] || 0) + 1;
        h += '<tr><td><b>' + f[0] + '</b><br><span class="hint">' + f[1] + '</span></td><td class="' + (f[4] === 'you' ? 'factor-lead-you' : '') + '">' + f[2] + '</td><td class="' + (f[4] === 'enemy' ? 'factor-lead-enemy' : '') + '">' + f[3] + '</td></tr>';
      });
      h += '</table><p class="hint">You lead in <b>' + (lead.you || 0) + '</b>, the enemy in <b>' + (lead.enemy || 0) + '</b>. Deploy well and plan fully to change this.</p>';
    } else if (t === 'objective') {
      Object.keys(TAW.OBJECTIVES).forEach(function (k) {
        var o = TAW.OBJECTIVES[k];
        h += '<button class="btn' + (pl.objective === k ? ' on' : '') + '" data-act="obj:' + k + '" style="width:100%;text-align:left;margin-bottom:5px"><b>' + o.label + '</b><br><span class="hint">' + o.desc + '</span></button>';
      });
      h += '<p class="hint">You can change the objective during the war, but your officers need time to adjust: riders travel slower for two days.</p>';
    } else {
      h += '<p class="hint">Drag regiments anywhere inside the blue zone. Hills and forest are strong ground. Select a regiment, then use the buttons below, or right-click the map to give it an opening order.</p>';
      h += '<button class="btn" data-act="reserve">Mark selected as reserve</button> <button class="btn" data-act="fallback">Set fallback position</button>';
      h += selectedHtml(s, true);
    }
    return h;
  }

  function selectedHtml(s, planning) {
    var us = selUnits(), h = '';
    if (!us.length) {
      h += '<h3>Your regiments</h3><p class="hint">Click a regiment or drag a box to select. Right-click the map to move or attack.</p>';
      s.units.filter(function (u) { return u.side === 0 && !u.fake && u.status !== 'broken'; }).forEach(function (u) {
        h += '<div class="unitcard" data-act="selunit:' + u.id + '" style="cursor:pointer;padding:4px 8px"><div class="row"><span class="nm">' + esc(u.name) + '</span><span class="sub">' +
          (u.status === 'routing' ? '<b style="color:#a8322d">ROUTING</b>' : TAW.ORDERS[u.order.type].label) + (u.reserve ? ' · reserve' : '') + '</span></div>' +
          bar(u.morale, 100, moraleCol(u.morale)) + '</div>';
      });
      return h;
    }
    h += '<h3>Selected (' + us.length + ')</h3>';
    us.slice(0, 4).forEach(function (u) {
      var msg = s.messengers.filter(function (m) { return m.unitId === u.id && m.side === 0; })[0];
      var dep = s.depots.filter(function (d) { return d.id === u.supplyDepot; })[0];
      h += '<div class="unitcard"><div class="row"><span class="nm">' + esc(u.name) + '</span><span class="sub">' + Math.round(u.str) + ' / ' + u.maxStr + ' men</span></div>' +
        '<div class="sub" title="' + esc(TAW.TRAITS[u.trait].desc) + '">Captain ' + esc(u.captain) + ' · <b>' + TAW.TRAITS[u.trait].label + '</b>: ' + TAW.TRAITS[u.trait].desc + '</div>' +
        '<div class="row"><span>Strength</span><span>' + pct(u.str / u.maxStr * 100) + '</span></div>' + bar(u.str, u.maxStr, '#7a6a55') +
        '<div class="row"><span>Morale</span><span>' + Math.round(u.morale) + (u.status === 'routing' ? ' · <b style="color:#a8322d">ROUTING</b>' : '') + '</span></div>' + bar(u.morale, 100, moraleCol(u.morale)) +
        '<div class="row"><span>Food</span><span>' + Math.round(u.food) + '</span></div>' + bar(u.food, 100, u.food > 30 ? '#c9a24d' : '#c0392b') +
        '<div class="row"><span>Fatigue</span><span>' + Math.round(u.fatigue) + '</span></div>' + bar(u.fatigue, 100, '#8a7f9a') +
        (planning ? '' : '<div class="sub">Supply: ' + (!u.supplied ? '<b style="color:#a8322d">line cut!</b>' : (dep ? esc(dep.name) : 'none') + ', ' + pct(u.supplyEff * 100) + ' delivered') + '</div>') +
        '<div class="sub">Order: <b>' + TAW.ORDERS[u.order.type].label + '</b>' + (u.order.forced ? ' (forced march)' : '') + (u.fort > 0.1 ? ' · dug in ' + pct(u.fort * 100) : '') +
        (u.surrounded === 2 ? ' · <b>surrounded</b>' : '') + (u.flanked ? ' · <b>flanked</b>' : '') + '</div>' +
        (msg ? '<div class="sub" style="color:#2f5d8a">A rider is on the way with new orders: ' + TAW.ORDERS[msg.order.type].label + '.</div>' : '') +
        '</div>';
    });
    if (us.length > 4) h += '<p class="hint">…and ' + (us.length - 4) + ' more.</p>';
    h += '<div class="orders">' + Object.keys(TAW.ORDERS).map(function (k) {
      var o = TAW.ORDERS[k];
      return '<button class="btn' + (UI.mode === k ? ' on' : '') + '" data-act="order:' + k + '" title="' + esc(o.intent) + '">' + o.label + '<kbd>' + o.key + '</kbd></button>';
    }).join('') + '<button class="btn' + (UI.forced ? ' on' : '') + '" data-act="forced" title="Units move 50% faster but tire quickly. Tired troops fight badly.">Forced march ' + (UI.forced ? 'on' : 'off') + '</button></div>';
    var lastMode = UI.mode && TAW.ORDERS[UI.mode];
    h += '<p class="hint">' + (lastMode ? '<b>' + lastMode.label + ':</b> ' + lastMode.intent : 'Hover over an order to see its intent. Captains act on the intent when things change.') + '</p>';
    if (!planning) {
      var cf = us.every(function (u) { return u.campfires; });
      h += '<button class="btn' + (cf ? ' on' : '') + '" data-act="campfires" title="The enemy will think these regiments are twice as strong. Costs 15 treasury per regiment per day.">Extra campfires ' + (cf ? 'on' : 'off') + ' (15/day each)</button>';
    }
    return h;
  }

  function playPanel(s) {
    if (s.phase === 'over') return '<h2>The war is over</h2><button class="btn primary" data-act="debrief">Open the debrief</button>';
    var t = UI.tab;
    if (t === 'intel') UI.newReports = 0;
    var h = '<div class="tabs">' +
      '<button class="tab' + (t === 'orders' ? ' on' : '') + '" data-act="tab:orders">Orders</button>' +
      '<button class="tab' + (t === 'intel' ? ' on' : '') + '" data-act="tab:intel">Intelligence' + (UI.newReports ? '<span class="badge">' + UI.newReports + '</span>' : '') + '</button>' +
      '<button class="tab' + (t === 'tools' ? ' on' : '') + '" data-act="tab:tools">Supply &amp; tricks</button></div>';
    if (t === 'orders') h += selectedHtml(s, false);
    else if (t === 'intel') h += '<p class="hint">Click a report to look at that place. Trust what is expensive to fake. Check rumours with your own eyes.</p>' + reportsHtml(s);
    else {
      h += '<h3>Supply</h3><p class="hint">Regiments draw food along the dashed lines. Green is good, amber means the line is long and carries less, red means it is cut. Hungry troops lose morale, then strength, then desert.</p>';
      h += '<button class="btn" data-act="depot">Build forward depot (150)</button>';
      s.depots.filter(function (d) { return d.side === 0; }).forEach(function (d) {
        h += '<div class="sub">• ' + esc(d.name) + (d.kind === 'home' ? '' : ': stock ' + Math.round(d.stock)) + '</div>';
      });
      h += '<h3>Deception</h3><p class="hint">The enemy only knows what his own troops see. A trick can be exposed if his scouts come close.</p>';
      h += '<button class="btn" data-act="decoy">Decoy camp (100)</button> <button class="btn" data-act="dummy">Straw regiment (60)</button>';
      h += '<p class="hint">Also: give a regiment the <b>Feigned retreat</b> order, or turn on <b>Extra campfires</b> in its Orders panel.</p>';
      h += '<h3>Command</h3><button class="btn" data-act="fallback">Move fallback position</button>';
      h += '<p class="hint">Orders travel by rider from your headquarters (the flag). Keep it close to the action, but safe. Riders can be captured.</p>';
    }
    return h;
  }

  function onSideAction(e) {
    var b = e.target.closest('[data-act]'); if (!b) return;
    e.preventDefault();
    var s = S(), a = b.getAttribute('data-act'), parts = a.split(':'), k = parts[0], v = parts[1];
    if (k === 'tab') UI.tab = v;
    else if (k === 'ptab') UI.planTab = v;
    else if (k === 'obj') { s.planning.objective = v; s.sides[0].objective = v; }
    else if (k === 'order') { if (selUnits().length) startMode(v); }
    else if (k === 'forced') UI.forced = !UI.forced;
    else if (k === 'campfires') { var on = !selUnits().every(function (u) { return u.campfires; }); selUnits().forEach(function (u) { u.campfires = on; }); }
    else if (k === 'reserve') { selUnits().forEach(function (u) { if (u.type !== 'general') u.reserve = !u.reserve; }); }
    else if (k === 'fallback' || k === 'depot' || k === 'decoy' || k === 'dummy') startMode(k);
    else if (k === 'begin') beginBattle();
    else if (k === 'selunit') UI.selected = [+v];
    else if (k === 'debrief') showDebrief();
    else if (k === 'report') {
      var r = s.reports.filter(function (x) { return x.id === +v; })[0];
      if (r && r.x !== undefined) centerOn(r.x, r.y);
      r.seen = true;
    }
    UI.renderSide(true); updateTop();
  }

  function centerOn(x, y) {
    TAW.cam.x = x * TAW.TILE - cv.width / 2 / TAW.cam.z;
    TAW.cam.y = y * TAW.TILE - cv.height / 2 / TAW.cam.z;
    clampCam();
  }

  function beginBattle() {
    var s = S(); if (s.phase !== 'plan') return;
    TAW.startBattle(s);
    UI.tab = 'orders'; UI.paused = false; UI.speed = 1;
    UI.renderSide(true); updateTop();
  }
  UI.beginBattle = beginBattle;

  // ---------------------------------------------------------------- overlays
  function hideOverlays() { document.querySelectorAll('.overlay').forEach(function (o) { o.classList.remove('show'); }); }
  function show(id) { hideOverlays(); $(id).classList.add('show'); }

  function showMenu() {
    var nb = loadNotebook(), s = S();
    var h = '<h1>The Art of War</h1><p class="hint" style="font-size:15px">A pausable strategy game about commanding, not clicking. Plan before battle, read an enemy who lies to you, keep your army fed, break morale instead of killing every soldier, and score highest when you win without fighting.</p>';
    h += '<div class="menu-btns">';
    if (s && s.phase === 'play') h += '<button class="btn primary" data-act="resume">Return to the war</button>';
    h += '<button class="btn ' + (s && s.phase === 'play' ? '' : 'primary') + '" data-act="new">Begin a new war</button>';
    h += '<button class="btn" data-act="help">How to play</button>';
    h += '<button class="btn" data-act="notebook">Field notebook (' + Object.keys(nb.principles).length + ' of ' + Object.keys(TAW.PRINCIPLES).length + ' principles)</button></div>';
    if (nb.history.length) {
      h += '<h2>Your last wars</h2><table class="t"><tr><th>#</th><th>Result</th><th>Score</th><th>What decided it</th></tr>';
      nb.history.slice(-5).reverse().forEach(function (m) {
        h += '<tr><td>' + m.n + '</td><td>' + esc(m.title) + '</td><td>' + m.score + '</td><td>' + esc(m.principles.join(', ')) + '</td></tr>';
      });
      h += '</table>';
    }
    h += '<p class="hint" style="margin-top:20px">Prototype build: one map, one river crossing, one enemy general with a hidden fault. Supply, morale and routing, and deception with intelligence reports.</p>';
    $('menuSheet').innerHTML = h;
    show('menu');
  }
  UI.showMenu = showMenu;

  function showHelp() {
    UI.paused = true; updateTop();
    var h = '<h1>How to play</h1>';
    h += '<div class="cols"><div><h2>Your job</h2><p>You are the general, not every soldier. You beat the enemy by making him give up: break his supply, his morale and his court\'s will to fight. A bloodless win scores highest. A long or costly war can lose even if you win the battles.</p>' +
      '<h2>The war in four phases</h2><ol><li><b>Plan.</b> Read the reports, study the enemy general, pick an objective, deploy, set a fallback and a reserve, and give opening orders.</li><li><b>Maneuver.</b> Scout, probe, deceive and guard your supply lines.</li><li><b>Battle.</b> Orders go out by rider. Break morale, do not count bodies.</li><li><b>Debrief.</b> See what really decided the war, and replay any turning point.</li></ol>' +
      '<h2>Winning and losing</h2><p>Best to worst: the enemy surrenders without battle; his army routs after a short fight; it is destroyed in long fighting; his capital falls to siege; a pyrrhic win that ruins your treasury or support. You lose if public support hits zero, your army breaks, or your base falls.</p></div>' +
      '<div><h2>Controls</h2><ul><li><b>Left-click</b> or drag a box: select regiments. Shift adds to the selection.</li><li><b>Right-click</b>: move, or attack an enemy under the cursor. <b>Shift</b> while giving an order adds it as a waypoint after the current one, so you can send troops the long way round.</li><li><b>Order keys</b>: M move, A attack, H hold, P probe, F feigned retreat, B ambush, R raid. Then click the target.</li><li><b>Space</b> pause (always allowed), <b>1 2 3</b> speed, <b>mouse wheel</b> zoom, <b>arrow keys</b> or middle-drag to pan.</li></ul>' +
      '<h2>What to watch</h2><ul><li><b>Riders</b>: orders travel from your headquarters at rider speed, and riders can be caught.</li><li><b>Captains</b>: bold, cautious, loyal or ambitious. They act on your intent when things change.</li><li><b>Supply lines</b>: dashed lines to your depots. Cut ones turn red. Hungry troops lose morale and then desert.</li><li><b>Morale</b>: units break and run long before they die. Flank attacks, hunger, fatigue and nearby routs lower it. A surrounded unit with no way out fights to the end.</li><li><b>Fog and reports</b>: you see only what your troops see. Everything else is a report with a source and reliability. Some are lies. Ghost counters mark where enemies were last seen.</li><li><b>Terrain</b>: hover the map. Heights defend well, forests hide troops, the bridge is a deathtrap.</li><li><b>Cost</b>: each day costs treasury and public support.</li></ul></div></div>';
    h += '<button class="btn primary" data-act="close">Back</button>';
    $('helpSheet').innerHTML = h;
    show('help');
  }

  function overlayAction(a, el) {
    var s = S();
    if (a === 'new') { hideOverlays(); TAW.newMatch(); }
    else if (a === 'resume' || a === 'close') { hideOverlays(); if (s && s.phase === 'over') showDebrief(); }
    else if (a === 'help') showHelp();
    else if (a === 'menu') showMenu();
    else if (a === 'notebook') showNotebook();
    else if (a.indexOf('guess:') === 0) { UI.guessed = a.slice(6); showDebrief(); }
    else if (a.indexOf('replay:') === 0) {
      var t = +a.slice(7);
      var snap = null;
      TAW.snapshots.forEach(function (sn) { if (sn.t <= t) snap = sn; });
      if (!snap) return;
      TAW.S = TAW.restoreSnapshot(snap);
      TAW.S.phase = 'play'; TAW.S.result = null;
      TAW.visibilityNow(TAW.S); TAW.supplyNow(TAW.S);
      UI.selected = []; UI.paused = true; UI.guessed = null;
      hideOverlays(); UI.renderSide(true); updateTop();
      pushLog('Replaying from day ' + snap.day + '. The game is paused: try a different decision.', 'info');
    }
  }

  // ---------------------------------------------------------------- debrief
  function turningPoints(s) {
    var evs = s.events.slice().filter(function (e) { return TAW.PRINCIPLES[e.principle]; });
    evs.forEach(function (e) {
      if (e.type === 'fault' && (s.ai.exploited[s.ai.fault] || (s.result && s.result.win))) e.impact = Math.max(e.impact, 6);
    });
    evs.sort(function (a, b) { return b.impact - a.impact || a.t - b.t; });
    var out = [], perType = {};
    evs.forEach(function (e) {
      if (out.length >= 5) return;
      if ((perType[e.type] || 0) >= 2) return;
      perType[e.type] = (perType[e.type] || 0) + 1;
      out.push(e);
    });
    if (out.length > 3) out = out.filter(function (e, i) { return i < 3 || e.impact >= 4; });
    return out.sort(function (a, b) { return a.t - b.t; });
  }

  function showDebrief() {
    var s = S(), r = s.result; if (!r) return;
    UI.paused = true;
    recordNotebook(s);
    var P = s.sides[0], E = s.sides[1], ai = s.ai, F = TAW.FAULTS[ai.fault];
    var h = '<h1>' + esc(r.title) + '</h1>';
    h += '<div class="cols"><div><div class="big">' + r.score + '</div><div class="hint">points</div>' +
      '<table class="t" style="margin-top:8px">' + r.parts.map(function (p) { return '<tr><td>' + p[0] + '</td><td style="text-align:right">' + p[1] + '</td></tr>'; }).join('') + '</table></div>';
    h += '<div><table class="t"><tr><th></th><th>You</th><th>Enemy</th></tr>' +
      '<tr><td>Men lost</td><td>' + Math.round(P.cas + (P.deserted || 0)) + ' (' + pct(r.pLoss * 100) + ')</td><td>' + Math.round(E.cas + (E.deserted || 0)) + ' (' + pct(r.eLoss * 100) + ')</td></tr>' +
      '<tr><td>Treasury left</td><td>' + Math.round(P.treasury) + ' / ' + P.treasury0 + '</td><td>' + Math.round(E.treasury) + '</td></tr>' +
      '<tr><td>Public support</td><td>' + Math.round(P.support) + '</td><td>' + Math.round(E.support) + '</td></tr>' +
      '<tr><td>Days of war</td><td colspan="2">' + r.days + ' (' + r.combatDays + ' with fighting)</td></tr></table>' +
      '<ol class="ranks" style="font-size:13px">' + ['Enemy surrenders without battle', 'Enemy gives up after a short, decisive fight', 'Enemy beaten only after prolonged fighting', 'Enemy capital taken by siege', 'Pyrrhic victory: you won, but ruined your state'].map(function (x, i) {
        return '<li class="' + (r.rank === i + 1 ? 'me' : '') + '">' + x + (r.rank === i + 1 ? ' ← you' : '') + '</li>';
      }).join('') + '</ol></div></div>';

    h += '<h2>Turning points</h2>';
    var tps = turningPoints(s);
    if (!tps.length) h += '<p class="hint">Nothing decisive happened.</p>';
    tps.forEach(function (e) {
      var pr = TAW.PRINCIPLES[e.principle];
      h += '<div class="tp ' + (e.good ? 'good' : 'bad') + '"><div class="day">Day ' + e.day + '</div><div>' + esc(e.text) + '</div>' +
        '<div style="margin-top:6px"><span class="tag">Ch. ' + pr.ch + ' · ' + pr.chapter + '</span><b>' + pr.name + '</b></div>' +
        '<div class="quote">“' + esc(pr.quote) + '”</div>' +
        (e.type === 'surrender' ? '' : '<button class="btn" data-act="replay:' + e.t + '">Replay from day ' + e.day + '</button>') + '</div>';
    });

    h += '<h2>The enemy general\'s hidden fault</h2>';
    if (!UI.guessed) {
      h += '<p>Before the reveal: which fault do you think ' + TAW.ENEMY_GENERAL + ' had?</p><div class="faultbtns">' +
        Object.keys(TAW.FAULTS).map(function (k) { return '<button class="btn" data-act="guess:' + k + '">' + TAW.FAULTS[k].label + '</button>'; }).join('') +
        '<button class="btn" data-act="guess:none">I could not tell</button></div>';
    } else {
      var right = UI.guessed === ai.fault;
      var used = ai.exploited[ai.fault] || (ai.triggered[ai.fault] && r.win);
      h += '<p><b>' + F.label + '.</b> ' + F.behaviour + ' ' + (UI.guessed === 'none' ? 'You did not name a fault.' : right ? '<span class="check">You read him correctly.</span>' : 'You guessed ' + TAW.FAULTS[UI.guessed].label.toLowerCase() + '.') + '</p>';
      h += '<table class="t"><tr><td>Tells to watch for</td><td>' + F.tells + '</td></tr><tr><td>How to exploit it</td><td>' + F.exploit + '</td></tr>' +
        '<tr><td>Did it show?</td><td>' + (ai.triggered[ai.fault] ? 'Yes, on day ' + (1 + Math.floor(ai.triggered[ai.fault] / DAY)) + '.' : 'No. You never pressed him in the way that would reveal it.') + '</td></tr>' +
        '<tr><td>Did you use it?</td><td>' + (used ? 'Yes.' : 'No.') + '</td></tr></table>';
      h += '<div class="quote">“' + esc(TAW.PRINCIPLES.variation.quote) + '”</div>';
    }

    h += '<h2>What the enemy really had</h2><table class="t"><tr><th>Force</th><th>Truth</th><th>Fate</th></tr>';
    s.units.filter(function (u) { return u.side === 1; }).forEach(function (u) {
      h += '<tr><td>' + esc(u.name) + '</td><td>' + (u.fake ? '<b>Dummy</b>: straw men and banners' : TAW.UNIT_TYPES[u.type].label + ', ' + u.maxStr + ' men') + '</td><td>' +
        (u.fake ? (u.exposed ? 'You exposed it' : 'Never exposed') : u.status === 'broken' ? 'Scattered' : u.status === 'routing' ? 'Routing' : Math.round(u.str) + ' men left') + '</td></tr>';
    });
    s.decoys.filter(function (d) { return d.side === 1; }).forEach(function (d) {
      h += '<tr><td>' + esc(d.name) + '</td><td><b>Decoy</b>: empty tents and extra fires</td><td>' + (d.exposed ? 'You exposed it' : 'Never exposed') + '</td></tr>';
    });
    h += '</table>';
    var lies = s.reports.filter(function (x) { return x.truth === false; });
    h += '<h3>Reports that were lies (' + lies.length + ' of ' + s.reports.length + ')</h3>';
    if (!lies.length) h += '<p class="hint">None.</p>';
    lies.forEach(function (x) {
      h += '<div class="report" style="border-left-color:#a8322d"><div class="meta"><span><b>' + esc(x.src) + '</b> <span class="stars">' + stars(x.rel) + '</span></span><span>' + (x.day ? 'day ' + x.day : 'before war') + (x.verified === 'false' ? ' · you checked it' : ' · never checked') + '</span></div>' + esc(x.text) +
        (x.faultHint ? ' <i>(misleading hint about the general)</i>' : '') + '</div>';
    });
    h += '<div style="margin-top:22px"><button class="btn primary" data-act="new">Fight another war</button> <button class="btn" data-act="notebook">Field notebook</button> <button class="btn" data-act="menu">Main menu</button></div>';
    $('debriefSheet').innerHTML = h;
    show('debrief');
    UI.renderSide(true);
  }
  UI.showDebrief = showDebrief;

  // ---------------------------------------------------------------- field notebook
  function loadNotebook() {
    try { var n = JSON.parse(localStorage.getItem('taw_notebook') || 'null'); if (n && n.principles) return n; } catch (e) { }
    return { principles: {}, history: [], matches: 0, recorded: [] };
  }
  function saveNotebook(n) { try { localStorage.setItem('taw_notebook', JSON.stringify(n)); } catch (e) { } }
  function recordNotebook(s) {
    var nb = loadNotebook(), key = s.seed + ':' + Math.round(s.time);
    if (nb.recorded.indexOf(key) >= 0) return;
    nb.recorded.push(key); if (nb.recorded.length > 50) nb.recorded.shift();
    nb.matches++;
    var date = new Date().toLocaleDateString();
    s.events.forEach(function (e) {
      if (!e.good || !TAW.PRINCIPLES[e.principle] || nb.principles[e.principle]) return;
      nb.principles[e.principle] = { match: nb.matches, date: date, text: e.text, day: e.day };
    });
    var tps = turningPoints(s).map(function (e) { return TAW.PRINCIPLES[e.principle].name; });
    var uniq = tps.filter(function (x, i) { return tps.indexOf(x) === i; }).slice(0, 3);
    nb.history.push({ n: nb.matches, title: s.result.title, score: s.result.score, principles: uniq, date: date });
    if (nb.history.length > 30) nb.history.shift();
    saveNotebook(nb);
  }
  function showNotebook() {
    var nb = loadNotebook();
    var h = '<h1>Field notebook</h1><p class="hint">Each entry fills in the first time you use a principle well in a war. Wars fought: ' + nb.matches + '.</p>';
    var keys = Object.keys(TAW.PRINCIPLES).sort(function (a, b) { return TAW.PRINCIPLES[a].ch - TAW.PRINCIPLES[b].ch; });
    keys.forEach(function (k) {
      var p = TAW.PRINCIPLES[k], e = nb.principles[k];
      if (e) h += '<div class="nb"><span class="tag">Ch. ' + p.ch + ' · ' + p.chapter + '</span><b>' + p.name + '</b><div class="quote">“' + esc(p.quote) + '”</div><div class="hint">First used well in war #' + e.match + ' (' + esc(e.date) + '), day ' + e.day + ': ' + esc(e.text) + '</div></div>';
      else h += '<div class="nb locked"><span class="tag">Ch. ' + p.ch + ' · ' + p.chapter + '</span><b>Not yet discovered</b></div>';
    });
    h += '<button class="btn primary" data-act="' + (S() && S().phase === 'over' ? 'close' : 'menu') + '">Back</button>';
    $('notebookSheet').innerHTML = h;
    show('notebook');
  }

  // ---------------------------------------------------------------- per-frame
  UI.frame = function (dtReal) {
    var s = S(); if (!s) return;
    UI.tickPan(dtReal);
    if (s.phase === 'plan' && !document.querySelector('.overlay.show')) {
      UI.planTimer -= dtReal;
      if (UI.planTimer <= 0) { UI.planTimer = 0; pushLog('Time for planning is up. The campaign begins.', 'info'); beginBattle(); }
    }
    TAW.render(ctx, s, UI);
  };
})();
