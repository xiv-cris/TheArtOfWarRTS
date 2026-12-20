// Simulation: orders and messengers, movement, combat, morale, supply,
// intelligence, cost of war and victory.
(function () {
  var T = TAW.T, DAY = TAW.DAY_SECONDS;
  var dist = TAW.dist, clamp = TAW.clamp;
  var COMBAT_TYPES = { spear: 1, archer: 1, cavalry: 1 };

  TAW.supplyPaths = {}; // derived, not saved: unitId -> [{x,y}]
  TAW.visGrid = new Uint8Array(TAW.MAP_W * TAW.MAP_H);

  TAW.LANDMARKS = [
    { name: 'the bridge', x: 30.5, y: 12 }, { name: 'the east heights', x: 35.5, y: 12 },
    { name: 'the west heights', x: 22.5, y: 6 }, { name: 'the Bridge camp', x: 42.5, y: 13.5 },
    { name: 'Ash Hollow', x: 50.5, y: 21.5 }, { name: 'Kessa, the enemy capital', x: 54, y: 13 },
    { name: 'your base', x: 4, y: 12.5 }, { name: 'the southern marsh', x: 30, y: 31 },
    { name: 'the southern forest', x: 42.5, y: 26 }, { name: 'the west forest', x: 13, y: 22 },
    { name: 'the Ancestral Shrine', x: 45, y: 35 }, { name: 'Lowen village', x: 50, y: 31 },
    { name: 'Tarsk village', x: 56, y: 26 }, { name: 'Hollin village', x: 7, y: 24 },
    { name: 'the northern forest', x: 47, y: 5 }, { name: 'the south road', x: 22, y: 37 },
    { name: 'the Tarsk hills', x: 52, y: 25 }, { name: 'the reed wood', x: 20, y: 34 },
    { name: 'the south-west knoll', x: 10, y: 31 }, { name: 'the river woods', x: 25, y: 17 }
  ];
  TAW.placeName = function (x, y) {
    var best = null, bd = 1e9;
    TAW.LANDMARKS.forEach(function (l) { var d = dist(l, { x: x, y: y }); if (d < bd) { bd = d; best = l; } });
    return (bd < 3 ? 'at ' : 'near ') + best.name;
  };

  TAW.log = function (S, text, kind) {
    S.log = S.log || [];
    S.log.push({ t: S.time, day: TAW.day(S), text: text, kind: kind || 'info' });
    if (S.log.length > 120) S.log.shift();
    if (TAW.onLog) TAW.onLog(S.log[S.log.length - 1]);
  };

  TAW.addEvent = function (S, ev) {
    ev.t = S.time; ev.day = TAW.day(S); ev.id = S.nextId++;
    S.events.push(ev);
    if (ev.logText !== false) TAW.log(S, ev.short || ev.text, ev.good ? 'good' : 'bad');
    return ev;
  };
  function once(S, key) { if (S.flags[key]) return false; S.flags[key] = true; return true; }

  TAW.general = function (S, side) {
    for (var i = 0; i < S.units.length; i++) { var u = S.units[i]; if (u.side === side && u.type === 'general' && u.status !== 'broken') return u; }
    return null;
  };
  function enemiesOf(S, u) { return S.units.filter(function (v) { return v.side !== u.side && v.status !== 'broken'; }); }
  function sightOf(u) { return TAW.UNIT_TYPES[u.type].sight * TAW.terrainAt(TAW.map, u.x, u.y).sight; }
  TAW.sightOf = sightOf;
  function strNear(S, side, p, r, visibleTo) {
    var s = 0;
    S.units.forEach(function (v) {
      if (v.side !== side || v.status !== 'ok' || dist(v, p) > r) return;
      if (visibleTo !== undefined && !v.vis[visibleTo]) return;
      if (visibleTo === undefined && v.fake) return;
      s += v.fake ? v.maxStr : v.str;
    });
    return s;
  }
  TAW.strNear = strNear;
  function nearestVisibleEnemy(S, u, maxD) {
    var best = null, bd = maxD || 1e9;
    S.units.forEach(function (v) {
      if (v.side === u.side || v.status === 'broken' || !v.vis[u.side]) return;
      var d = dist(u, v); if (d < bd) { bd = d; best = v; }
    });
    return best;
  }
  function retreatPoint(S, u) {
    if (u.side === 0 && S.fallback) return S.fallback;
    var best = null, bd = 1e9;
    S.depots.forEach(function (d) { if (d.side !== u.side) return; var dd = dist(d, u); if (dd < bd) { bd = dd; best = d; } });
    return best ? { x: best.x, y: best.y } : { x: u.homeX, y: u.homeY };
  }

  // ---------------- Orders ----------------
  TAW.issueOrder = function (S, side, ids, order) {
    var gen = TAW.general(S, side);
    var origin = gen || (side === 0 ? TAW.map.playerBase : TAW.map.capital);
    var sent = 0;
    ids.forEach(function (id) {
      var u = TAW.unit(S, id);
      if (!u || u.side !== side || u.status === 'broken' || u.fake) return;
      var o = JSON.parse(JSON.stringify(order));
      if (S.phase === 'plan' || u.type === 'general' || dist(origin, u) < 2.2) { applyOrder(S, u, o); return; }
      if (!o.append) S.messengers = S.messengers.filter(function (m) { return !(m.unitId === id && m.side === side); });
      var spd = 3.2;
      if (side === 0) {
        if (S.time < S.orderSlowUntil) spd *= 0.6;
        if (S.planning.calc >= 5) spd *= 1.2;
      }
      S.messengers.push({ id: S.nextId++, side: side, x: origin.x, y: origin.y, unitId: id, order: o, speed: spd, sentAt: S.time, checked: [] });
      sent++;
    });
    return sent;
  };

  function applyOrder(S, u, o) {
    if (u.status === 'routing') { u.pendingOrder = o; return; }
    // waypoint orders queue behind the current order
    if (o.append && u.order && u.order.type !== 'hold') { u.queue = u.queue || []; u.queue.push(o); return; }
    if (!o.fromQueue) u.queue = [];
    if (o.targetId) { var tg = TAW.unit(S, o.targetId); if (tg) { o.x = tg.x; o.y = tg.y; } }
    o.sx = u.x; o.sy = u.y; o.phase = 'go'; o.t0 = S.time;
    var stay = o.type === 'hold' && dist(u, o) < 0.7;
    u.order = o; u.hidden = false; u.feigning = o.type === 'feint'; u.pursuing = !!o.pursue;
    if (!stay) u.fort = 0;
    u.path = null;
  }
  TAW.applyOrder = applyOrder;

  function updateMessengers(S, dt) {
    var keep = [];
    S.messengers.forEach(function (m) {
      var u = TAW.unit(S, m.unitId);
      if (!u || u.status === 'broken') return;
      var dx = u.x - m.x, dy = u.y - m.y, d = Math.sqrt(dx * dx + dy * dy), step = m.speed * dt;
      if (d <= step + 0.4) { applyOrder(S, u, m.order); return; }
      m.x += dx / d * step; m.y += dy / d * step;
      for (var i = 0; i < S.units.length; i++) {
        var e = S.units[i];
        if (e.side === m.side || !TAW.isFighting(e) || e.type === 'general') continue;
        if (dist(e, m) < 1.5 && m.checked.indexOf(e.id) < 0) {
          m.checked.push(e.id);
          if (TAW.rand(S) < 0.35) { messengerCaptured(S, m, u, e); return; }
        }
      }
      keep.push(m);
    });
    S.messengers = keep;
  }

  function countEv(S, type) { return S.events.filter(function (e) { return e.type === type; }).length; }
  function logOnly(S, ev) { TAW.log(S, ev.short || ev.text, ev.good ? 'good' : 'bad'); }
  function messengerCaptured(S, m, u, captor) {
    var where = TAW.placeName(m.x, m.y);
    var what = TAW.ORDERS[m.order.type].label.toLowerCase();
    if (m.side === 0) {
      S.ai.leaked.push({ unitId: u.id, order: m.order, t: S.time, str: u.str });
      (countEv(S, 'messenger_captured') < 2 ? TAW.addEvent : logOnly)(S, { type: 'messenger_captured', good: false, impact: 3, principle: 'spies', x: m.x, y: m.y,
        text: 'Your rider carrying "' + what + '" orders to the ' + u.name + ' was captured ' + where + '. The enemy read your plan.',
        short: 'A rider carrying orders to the ' + u.name + ' has gone missing ' + where + '.' });
    } else {
      var tgt = TAW.placeName(m.order.x, m.order.y);
      TAW.addReport(S, { src: 'Intercept', rel: 5, text: 'Captured enemy rider: the ' + u.name + ' is ordered to ' + what + ' ' + tgt + '.', x: m.order.x, y: m.order.y, truth: true, claim: u.str });
      (countEv(S, 'messenger_intercepted') < 2 ? TAW.addEvent : logOnly)(S, { type: 'messenger_intercepted', good: true, impact: 3, principle: 'spies', x: m.x, y: m.y,
        text: 'Your ' + captor.name + ' caught an enemy rider ' + where + ' and learned his orders: ' + what + ' ' + tgt + '.' });
    }
  }

  // ---------------- Behaviour ----------------
  function arrived(u, p) { return dist(u, p) < 0.6; }
  function toHold(S, u, x, y) { u.order = { type: 'hold', x: x, y: y, sx: x, sy: y, phase: 'go', t0: S.time }; u.feigning = false; u.pursuing = false; u.path = null; u.queue = []; }
  // order finished: take the next queued waypoint order, or hold here
  function done(S, u, x, y) {
    if (u.queue && u.queue.length) {
      var q = u.queue.shift(); q.fromQueue = true; q.append = false;
      var rest = u.queue; applyOrder(S, u, q); u.queue = rest;
      return;
    }
    toHold(S, u, x, y);
  }

  function behave(S, u) {
    if (u.fake || u.status === 'broken') { u.goal = null; return; }
    u.wantFight = true;
    if (u.status === 'routing') { u.goal = retreatPoint(S, u); u.wantFight = false; return; }
    var o = u.order, near;
    switch (o.type) {
      case 'hold':
        u.goal = arrived(u, o) ? null : { x: o.x, y: o.y };
        // zone of control: step out to meet enemies that come close to the held ground
        if (!u.engaged && u.type !== 'archer' && u.type !== 'general' && u.type !== 'scout') {
          var intr = null, idist = 3.2;
          S.units.forEach(function (v) {
            if (v.side === u.side || v.status !== 'ok' || !v.vis[u.side]) return;
            var d = dist(u, v);
            if (d < idist && dist(v, o) < 3) { idist = d; intr = v; }
          });
          if (intr) u.goal = { x: intr.x, y: intr.y };
        }
        if (u.trait === 'cautious' && u.engaged && u.type !== 'general') {
          var foe = strNear(S, 1 - u.side, u, 3), mine = strNear(S, u.side, u, 3);
          if (foe > mine * 2.2) {
            var rp = retreatPoint(S, u);
            if (u.side === 0) TAW.log(S, 'Your ' + u.name + ' (cautious) falls back, badly outnumbered.', 'info');
            applyOrder(S, u, { type: 'move', x: rp.x, y: rp.y });
          }
        }
        break;
      case 'move':
        u.goal = { x: o.x, y: o.y };
        near = nearestVisibleEnemy(S, u, 3);
        if (near && o.phase === 'go' && near.status === 'ok') {
          o.phase = 'contact';
          var foeStr = near.fake ? near.maxStr : near.str;
          if (u.trait === 'bold' || (u.trait === 'ambitious' && foeStr < u.str)) {
            if (u.type !== 'scout' && u.type !== 'general') {
              applyOrder(S, u, { type: 'attack', targetId: near.id, x: near.x, y: near.y, forced: o.forced });
              if (u.side === 0) TAW.log(S, 'Your ' + u.name + ' (' + u.trait + ') meets the enemy and attacks.', 'info');
            }
          } else if (u.trait === 'cautious') {
            toHold(S, u, u.x, u.y);
            if (u.side === 0) TAW.log(S, 'Your ' + u.name + ' (cautious) halts on contact and holds.', 'info');
          }
        }
        if (arrived(u, o)) done(S, u, o.x, o.y);
        break;
      case 'attack':
        var tg = o.targetId ? TAW.unit(S, o.targetId) : null;
        if (tg && tg.status !== 'broken' && tg.vis[u.side]) { o.x = tg.x; o.y = tg.y; u.goal = { x: tg.x, y: tg.y }; }
        else {
          u.goal = { x: o.x, y: o.y };
          if (arrived(u, o) || (tg && tg.status === 'broken')) {
            near = nearestVisibleEnemy(S, u, 5);
            if (near && near.status === 'ok') { o.targetId = near.id; o.x = near.x; o.y = near.y; }
            else done(S, u, u.x, u.y);
          }
        }
        break;
      case 'probe':
        if (o.phase === 'go') {
          u.goal = { x: o.x, y: o.y };
          if (u.engaged) { o.phase = 'fight'; o.t0 = S.time; probeReveal(S, u); }
          else if (arrived(u, o)) { probeReveal(S, u); o.phase = 'back'; }
        } else if (o.phase === 'fight') {
          u.goal = null;
          if (S.time - o.t0 > 8 || u.morale < 45) { o.phase = 'back'; }
        } else {
          u.goal = { x: o.sx, y: o.sy }; u.wantFight = false;
          if (arrived(u, u.goal)) done(S, u, o.sx, o.sy);
        }
        break;
      case 'feint':
        u.goal = { x: o.x, y: o.y }; u.wantFight = false;
        if (arrived(u, o)) { done(S, u, o.x, o.y); u.morale = Math.max(0, u.morale - 3); }
        break;
      case 'ambush':
        if (!arrived(u, o)) { u.goal = { x: o.x, y: o.y }; u.hidden = false; break; }
        u.goal = null;
        u.hidden = TAW.tileAt(TAW.map, u.x, u.y) === T.FOREST;
        var prey = null, pd = 2.7;
        S.units.forEach(function (v) {
          if (v.side === u.side || v.fake || v.status === 'broken') return;
          var d = dist(u, v); if (d < pd) { pd = d; prey = v; }
        });
        if (prey) springAmbush(S, u, prey);
        break;
      case 'raid':
        if (o.phase === 'back') {
          u.goal = { x: o.sx, y: o.sy }; u.wantFight = false;
          if (arrived(u, u.goal)) done(S, u, o.sx, o.sy);
          break;
        }
        u.goal = arrived(u, o) ? null : { x: o.x, y: o.y };
        if (u.trait !== 'bold') {
          var threat = 0;
          S.units.forEach(function (v) {
            if (v.side !== u.side && v.status === 'ok' && v.vis[u.side] && dist(u, v) < 4.5) threat += v.fake ? v.maxStr : v.str;
          });
          if (threat > u.str * 1.3) {
            o.phase = 'back';
            if (u.side === 0) TAW.log(S, 'Your ' + u.name + ' breaks off the raid before a stronger force.', 'info');
          }
        }
        break;
      default:
        u.goal = null;
    }
  }

  function springAmbush(S, u, prey) {
    u.hidden = false; u.surpriseT = 6;
    applyOrder(S, u, { type: 'attack', targetId: prey.id, x: prey.x, y: prey.y });
    prey.morale = Math.max(0, prey.morale - 15);
    if (u.side === 0) {
      var wasBaited = prey.pursuing;
      TAW.addEvent(S, { type: 'ambush', good: true, impact: wasBaited ? 6 : 5, principle: wasBaited ? 'bait' : 'energy', x: u.x, y: u.y,
        text: 'Your ' + u.name + ' sprang an ambush ' + TAW.placeName(u.x, u.y) + ' on the enemy ' + prey.name + (wasBaited ? ', which was chasing what it took for a fleeing enemy.' : '.') });
      if (wasBaited && S.ai.fault === 'reckless') S.ai.exploited.reckless = true;
    } else {
      TAW.addEvent(S, { type: 'ambushed', good: false, impact: 4, principle: 'march', x: u.x, y: u.y,
        text: 'Your ' + prey.name + ' marched into an enemy ambush ' + TAW.placeName(u.x, u.y) + '.' });
    }
  }

  function probeReveal(S, u) {
    if (u.side !== 0) return;
    var fakes = 0, seen = 0;
    S.units.forEach(function (v) {
      if (v.side === 0 || v.status === 'broken' || dist(u, v) > 5.5) return;
      if (v.fake) { exposeFake(S, v, true); fakes++; return; }
      seen++;
      S.ghosts[v.id] = { x: v.x, y: v.y, t: S.time, type: v.type, apparent: v.str, status: v.status, probed: true };
    });
    S.reports.forEach(function (r) {
      if (r.verified === null && r.x !== undefined && dist(r, u) < 6) verifyReport(S, r);
    });
    if (once(S, 'probe_' + Math.round(u.x / 6) + '_' + Math.round(u.y / 6))) {
      TAW.addEvent(S, { type: 'probe', good: true, impact: fakes ? 4 : 2, principle: 'probe', x: u.x, y: u.y,
        text: 'Your ' + u.name + ' probed ' + TAW.placeName(u.x, u.y) + ' and forced the enemy to show himself: ' + seen + ' real regiment' + (seen === 1 ? '' : 's') + (fakes ? ', and ' + fakes + ' made of straw.' : '.') });
    }
  }

  function exposeFake(S, v, byPlayer) {
    v.exposed = true; v.status = 'broken';
    if (v.side === 1) {
      delete S.ghosts[v.id];
      TAW.log(S, 'The "' + v.name + '" ' + TAW.placeName(v.x, v.y) + ' was straw men and banners. A dummy regiment.', 'good');
      if (once(S, 'fake_exposed')) {
        TAW.addEvent(S, { type: 'fake_exposed', good: true, impact: 3, principle: 'deception', x: v.x, y: v.y, logText: false,
          text: 'You found that the enemy regiment ' + TAW.placeName(v.x, v.y) + ' was a dummy. His real strength was smaller than it looked.' });
      }
    } else {
      delete S.ai.beliefs[v.id];
      TAW.log(S, 'The enemy discovered your straw-men regiment ' + TAW.placeName(v.x, v.y) + '.', 'bad');
    }
  }

  // ---------------- Movement ----------------
  function speedOf(S, u) {
    var ut = TAW.UNIT_TYPES[u.type], tile = TAW.tileAt(TAW.map, u.x, u.y), tr = TAW.TERRAIN[tile];
    var m = Math.max(tr.move, 0.35);
    if (u.status === 'routing') return ut.speed * Math.max(m, 0.5) * 1.15;
    var s = ut.speed * m;
    if (u.type === 'cavalry' && (tile === T.FOREST || tile === T.MARSH)) s *= 0.7;
    if (u.order.forced) s *= 1.5;
    if (u.fatigue > 80) s *= 0.7;
    if (u.feigning) s *= 1.1;
    return s;
  }
  TAW.speedOf = speedOf;

  function move(S, u, dt) {
    u.moving = false;
    if (u.fake || u.status === 'broken' || !u.goal) return;
    if (u.engaged && u.wantFight && u.status === 'ok') return;
    var g = u.goal;
    if (!u.path || !u.pathGoal || dist(u.pathGoal, g) > 1.0 || (S.time - u.pathT > 4 && dist(u, g) > 1.5)) {
      var slow = u.type === 'cavalry' ? 0.7 : 1;
      u.path = TAW.findPath(TAW.map, u.x, u.y, g.x, g.y, slow) || [{ x: g.x, y: g.y }];
      u.pathIdx = 0; u.pathGoal = { x: g.x, y: g.y }; u.pathT = S.time;
    }
    var step = speedOf(S, u) * dt;
    while (step > 0 && u.pathIdx < u.path.length) {
      var p = u.path[u.pathIdx], dx = p.x - u.x, dy = p.y - u.y, d = Math.sqrt(dx * dx + dy * dy);
      if (d < 1e-4) { u.pathIdx++; continue; }
      if (d <= step) { u.x = p.x; u.y = p.y; step -= d; u.pathIdx++; }
      else { u.x += dx / d * step; u.y += dy / d * step; step = 0; }
      u.facing = Math.atan2(dy, dx);
      u.moving = true;
    }
  }

  function separate(S) {
    var us = S.units;
    for (var i = 0; i < us.length; i++) {
      var a = us[i]; if (a.status === 'broken') continue;
      for (var j = i + 1; j < us.length; j++) {
        var b = us[j]; if (b.status === 'broken') continue;
        if (a.fake !== b.fake && a.side === b.side) continue;
        var min = a.side === b.side ? 0.8 : 0.95;
        var dx = b.x - a.x, dy = b.y - a.y, d = Math.sqrt(dx * dx + dy * dy);
        if (d < min && d > 1e-4) {
          var push = (min - d) / 2, nx = dx / d, ny = dy / d;
          if (!a.fake) { a.x -= nx * push; a.y -= ny * push; }
          if (!b.fake) { b.x += nx * push; b.y += ny * push; }
        } else if (d <= 1e-4) { a.x += 0.05; }
      }
    }
    us.forEach(function (u) {
      if (u.status === 'broken') return;
      if (!TAW.passable(TAW.map, u.x, u.y)) { u.x = u.px; u.y = u.py; }
    });
  }

  // ---------------- Combat ----------------
  function atkPower(S, u) {
    var ut = TAW.UNIT_TYPES[u.type];
    var f = 0.0042 * u.str;
    f *= 0.55 + 0.45 * u.morale / 100;
    if (u.fatigue > 60) f *= 1 - (u.fatigue - 60) / 110;
    if (u.food < 15) f *= 0.7;
    if (u.chargeT > 0) f *= (ut.charge || 1) * (S.sides[u.side].objective === 'decisive' ? 1.2 : 1);
    if (u.surpriseT > 0) f *= 2;
    if (u.surrounded === 2) f *= 1.3;
    var tile = TAW.tileAt(TAW.map, u.x, u.y);
    if (u.type === 'cavalry' && (tile === T.FOREST || tile === T.MARSH)) f *= 0.6;
    return f;
  }
  function defPower(S, v, a) {
    var ut = TAW.UNIT_TYPES[v.type], vt = TAW.tileAt(TAW.map, v.x, v.y);
    var d = ut.def * TAW.TERRAIN[vt].def * (1 + 0.5 * v.fort);
    if (TAW.tileAt(TAW.map, a.x, a.y) === T.HILLS && vt !== T.HILLS) d *= 0.87;
    if (v.flanked) d /= 1.5;
    if (v.status === 'routing') d /= 2;
    return d;
  }

  function combat(S, dt) {
    var us = S.units, i, j, u, v;
    us.forEach(function (x) { x.contacts = []; x.engaged = false; x.flanked = false; });
    for (i = 0; i < us.length; i++) {
      u = us[i]; if (u.status === 'broken') continue;
      for (j = i + 1; j < us.length; j++) {
        v = us[j]; if (v.status === 'broken' || v.side === u.side) continue;
        if (dist(u, v) > 1.15) continue;
        if (u.fake || v.fake) {
          var fk = u.fake ? u : v, real = u.fake ? v : u;
          if (!real.fake) exposeFake(S, fk, real.side === 0);
          continue;
        }
        u.contacts.push(v.id); v.contacts.push(u.id);
      }
    }
    us.forEach(function (x) {
      if (x.status !== 'ok' || x.fake) return;
      var foes = x.contacts.map(function (id) { return TAW.unit(S, id); }).filter(function (f) { return f && f.status === 'ok'; });
      x.engaged = foes.length > 0;
      if (foes.length) {
        // facing: toward the first foe if just engaged
        if (!x.wasEngaged) x.facing = Math.atan2(foes[0].y - x.y, foes[0].x - x.x);
        var angs = foes.map(function (f) { return Math.atan2(f.y - x.y, f.x - x.x); });
        for (var a = 0; a < angs.length; a++) {
          var rel = Math.abs(normAng(angs[a] - x.facing));
          if (rel > 2.0) x.flanked = true;
          for (var b = a + 1; b < angs.length; b++) if (Math.abs(normAng(angs[a] - angs[b])) > 1.75) x.flanked = true;
        }
      }
      // cavalry charge momentum on first contact after moving
      if (x.engaged && !x.wasEngaged && x.type === 'cavalry' && x.wasMoving) {
        x.chargeT = 3;
        foes.forEach(function (f) { f.morale = Math.max(0, f.morale - 6); });
      }
    });

    var hits = [];
    us.forEach(function (x) {
      if (x.status !== 'ok' || x.fake) return;
      if (x.feigning || (x.order.phase === 'back' && (x.order.type === 'probe' || x.order.type === 'raid'))) return;
      var targets = x.contacts.map(function (id) { return TAW.unit(S, id); }).filter(Boolean);
      if (targets.length) {
        var p = atkPower(S, x) * TAW.UNIT_TYPES[x.type].atk / targets.length;
        targets.forEach(function (t) { hits.push([x, t, p / defPower(S, t, x) * dt]); });
      } else if (TAW.UNIT_TYPES[x.type].range) {
        var ut = TAW.UNIT_TYPES[x.type], best = null, bd = ut.range;
        us.forEach(function (t) {
          if (t.side === x.side || t.fake || t.status === 'broken' || !t.vis[x.side]) return;
          var d = dist(x, t); if (d < bd) { bd = d; best = t; }
        });
        if (best) {
          var rp = atkPower(S, x) * ut.ranged * (TAW.tileAt(TAW.map, best.x, best.y) === T.FOREST ? 0.6 : 1);
          hits.push([x, best, rp / defPower(S, best, x) * dt]);
          x.firing = best.id;
        } else x.firing = 0;
      }
    });
    hits.forEach(function (h) { applyHit(S, h[0], h[1], h[2]); });
    us.forEach(function (x) { x.wasEngaged = x.engaged; x.wasMoving = x.moving; });
  }
  function normAng(a) { while (a > Math.PI) a -= 2 * Math.PI; while (a < -Math.PI) a += 2 * Math.PI; return a; }

  function applyHit(S, a, v, cas) {
    if (cas <= 0 || v.status === 'broken') return;
    cas = Math.min(cas, v.str);
    v.str -= cas; a.kills += cas;
    S.sides[v.side].cas += cas; S.dayCas[v.side] += cas;
    S.combatDays[TAW.day(S)] = true;
    v.lastCombat = S.time; a.lastCombat = S.time;
    v.lastHitBy = a.id;
    var deep = deepGround(S, v) ? 0.7 : 1;
    v.morale -= cas / v.maxStr * 230 * deep;
    if (v.status === 'routing') v.morale -= cas / v.maxStr * 100;
    if (v.hidden) v.hidden = false;
    // caught on the bridge
    if (TAW.tileAt(TAW.map, v.x, v.y) === T.BRIDGE) {
      var key = 'bridgecas_' + v.side;
      S.flags[key] = (S.flags[key] || 0) + cas;
      if (S.flags[key] > 120 && once(S, 'bridge_ev_' + v.side)) {
        TAW.addEvent(S, v.side === 1
          ? { type: 'river', good: true, impact: 4, principle: 'river', x: v.x, y: v.y, text: 'The enemy ' + v.name + ' was caught crowded on the bridge and cut up before it could form.' }
          : { type: 'river', good: false, impact: 4, principle: 'river', x: v.x, y: v.y, text: 'Your ' + v.name + ' was caught on the narrow bridge and cut up before it could form.' });
      }
    }
  }

  function deepGround(S, u) {
    var farSide = u.side === 0 ? u.x > 32 : u.x < 29;
    return farSide && u.supplyLen > 30;
  }

  function encirclement(S, u) {
    var sectors = [0, 0, 0, 0, 0, 0, 0, 0], enemySec = 0;
    var any = false;
    S.units.forEach(function (v) {
      if (v.side === u.side || !TAW.isFighting(v) || dist(u, v) > 3.2) return;
      any = true;
      var a = Math.atan2(v.y - u.y, v.x - u.x);
      var k = ((Math.round(a / (Math.PI / 4)) % 8) + 8) % 8;
      if (!sectors[k]) { sectors[k] = 2; enemySec++; }
    });
    if (!any) { u.surrounded = 0; return; }
    for (var k = 0; k < 8; k++) {
      if (sectors[k]) continue;
      var a = k * Math.PI / 4;
      if (!TAW.passable(TAW.map, u.x + Math.cos(a) * 1.5, u.y + Math.sin(a) * 1.5)) sectors[k] = 1;
    }
    var blocked = sectors.filter(function (s) { return s > 0; }).length;
    var prev = u.surrounded;
    u.surrounded = (blocked >= 7 && enemySec >= 3) ? 2 : (blocked >= 5 && enemySec >= 2) ? 1 : 0;
    if (u.surrounded === 2 && prev !== 2 && u.engaged) {
      if (u.side === 1 && once(S, 'surr_' + u.id)) {
        TAW.addEvent(S, { type: 'surrounded', good: false, impact: 4, principle: 'outlet', x: u.x, y: u.y,
          text: 'You closed every way out around the enemy ' + u.name + '. With nowhere to run, it fought like cornered men instead of breaking.' });
      } else if (u.side === 0 && once(S, 'surr_' + u.id)) {
        TAW.addEvent(S, { type: 'desperate', good: true, impact: 2, principle: 'situations', x: u.x, y: u.y,
          text: 'Your ' + u.name + ', trapped with no way out, fought with the fury of desperate men.' });
      }
    }
  }

  // ---------------- Morale and routing ----------------
  function moraleStep(S, u, dt) {
    if (u.fake || u.status === 'broken') return;
    var gen = TAW.general(S, u.side), nearGen = gen && gen !== u && dist(gen, u) < 5;
    var bonus = S.sides[u.side].moraleBonus || 0;
    if (u.status === 'ok') {
      encirclement(S, u);
      if (!u.engaged && S.time - u.lastCombat > 3) {
        var rec = 0;
        if (u.supplied && u.food > 30) rec = 0.12 + (nearGen ? 0.06 : 0) + (nearGen && u.trait === 'loyal' ? 0.06 : 0);
        var cap = 80 + bonus;
        if (u.morale < cap) u.morale = Math.min(cap, u.morale + rec * dt);
      }
      if (u.food < 30) u.morale -= 0.12 * dt;
      if (u.food <= 0) u.morale -= 0.25 * dt;
      if (u.fatigue > 70) u.morale -= 0.1 * dt;
      if (u.flanked) u.morale -= 1.0 * dt;
      if (u.surrounded === 2) u.morale = Math.min(95, u.morale + 0.6 * dt);
      var thr = u.trait === 'bold' ? 18 : u.trait === 'cautious' ? 32 : 25;
      if (u.surrounded === 1) thr += 15;
      if (u.surrounded === 2) thr = 3;
      u.morale = clamp(u.morale, 0, 100);
      if (u.str < u.maxStr * 0.08) { breakUnit(S, u); return; }
      if (u.morale < thr && u.type !== 'general') rout(S, u);
      else if (u.type === 'general' && u.morale < 15) rout(S, u);
    } else if (u.status === 'routing') {
      var close = S.units.some(function (v) { return v.side !== u.side && TAW.isFighting(v) && dist(u, v) < 5; });
      var rp = retreatPoint(S, u);
      if (!close) u.morale += 0.35 * dt * (dist(u, rp) < 3 ? 2 : 1);
      u.morale = clamp(u.morale, 0, 100);
      if (u.str < u.maxStr * 0.15 || (u.morale <= 0 && u.str < u.maxStr * 0.3)) { breakUnit(S, u); return; }
      if (u.morale >= 45 && !close) rally(S, u);
    }
  }

  function routCause(S, u) {
    var attacker = u.lastHitBy ? TAW.unit(S, u.lastHitBy) : null;
    if (u.food < 30) return 'maneuvering';
    if (u.surrounded === 1) return 'outlet';
    if (u.fatigue > 80) return 'maneuvering';
    if (TAW.tileAt(TAW.map, u.x, u.y) === T.BRIDGE) return 'river';
    if (attacker && TAW.tileAt(TAW.map, attacker.x, attacker.y) === T.HILLS && TAW.tileAt(TAW.map, u.x, u.y) !== T.HILLS) return 'terrain';
    if (u.flanked) return 'energy';
    return u.side === 1 ? 'energy' : 'dispositions';
  }
  var CAUSE_TEXT = {
    maneuvering: 'hungry and worn out', outlet: 'with an escape route open behind it', river: 'caught on the bridge',
    terrain: 'attacking uphill', energy: 'struck from more than one side', dispositions: 'in a fight it could not win'
  };

  function rout(S, u) {
    var cause = routCause(S, u);
    if (u.flanked && cause === 'dispositions') cause = 'energy';
    u.status = 'routing'; u.routedAt = S.time; u.feigning = false; u.hidden = false; u.pursuing = false;
    u.path = null; u.fort = 0;
    S.dayRouts[u.side]++;
    S.units.forEach(function (v) {
      if (v !== u && v.side === u.side && v.status === 'ok' && !v.fake && dist(v, u) < 4) v.morale -= 8;
    });
    var recent = S.events.filter(function (e) { return e.type === (u.side === 1 ? 'rout' : 'own_rout') && S.time - e.t < DAY; }).length;
    var why = CAUSE_TEXT[cause];
    if (u.side === 1) {
      TAW.addEvent(S, { type: 'rout', good: true, impact: 3 + recent * 1.5, principle: cause === 'dispositions' ? 'energy' : cause, x: u.x, y: u.y,
        text: 'The enemy ' + u.name + ' broke and ran ' + TAW.placeName(u.x, u.y) + ', ' + why + (recent ? ', and the panic spread.' : '.'),
        short: 'The enemy ' + u.name + ' breaks and runs!' });
      // prisoners
      if (u.contacts && u.contacts.length && TAW.rand(S) < 0.6) prisonerReport(S);
    } else {
      TAW.addEvent(S, { type: 'own_rout', good: false, impact: 3 + recent * 1.5, principle: cause, x: u.x, y: u.y,
        text: 'Your ' + u.name + ' broke and ran ' + TAW.placeName(u.x, u.y) + ', ' + why + '.',
        short: 'Your ' + u.name + ' breaks and runs!' });
    }
    if (u.surrounded === 1 && u.side === 1 && once(S, 'outlet_' + u.id)) {
      TAW.addEvent(S, { type: 'outlet', good: true, impact: 3, principle: 'outlet', x: u.x, y: u.y, logText: false,
        text: 'You left the enemy ' + u.name + ' one way out. It took the escape and broke instead of fighting to the end.' });
    }
  }

  function rally(S, u) {
    u.status = 'ok';
    toHold(S, u, u.x, u.y);
    TAW.log(S, (u.side === 0 ? 'Your ' : 'Enemy ') + u.name + ' has rallied.', u.side === 0 ? 'good' : 'info');
    if (u.pendingOrder) { var o = u.pendingOrder; u.pendingOrder = null; applyOrder(S, u, o); }
  }

  function breakUnit(S, u) {
    if (u.status === 'broken') return;
    u.status = 'broken'; u.dispersed = Math.round(u.str);
    TAW.log(S, (u.side === 0 ? 'Your ' : 'The enemy ') + u.name + ' has scattered and is gone from the field.', u.side === 0 ? 'bad' : 'good');
  }

  function prisonerReport(S) {
    var enemies = S.units.filter(function (v) { return v.side === 1 && TAW.isReal(v); });
    var avgFood = enemies.reduce(function (a, v) { return a + v.food; }, 0) / Math.max(1, enemies.length);
    if (TAW.rand(S) < 0.5) {
      TAW.addReport(S, { src: 'Prisoner', rel: 3, truth: true,
        text: avgFood < 50 ? 'Prisoners say rations are short and the men grumble.' : 'Prisoners say their granaries are full and the men eat well.' });
    } else {
      var trueHint = TAW.rand(S) < 0.7;
      var f = trueHint ? S.ai.fault : TAW.pick(S, Object.keys(TAW.FAULTS).filter(function (k) { return k !== S.ai.fault; }));
      TAW.addReport(S, { src: 'Prisoner', rel: 3, truth: trueHint, text: TAW.FAULTS[f].prisoner, faultHint: f });
    }
  }

  // ---------------- Upkeep: food, fatigue, fortification ----------------
  function upkeep(S, u, dt) {
    if (u.fake || u.status === 'broken') return;
    var side = S.sides[u.side];
    u.food -= 10 / DAY * dt;
    if (u.supplied) {
      var dep = null;
      for (var i = 0; i < S.depots.length; i++) if (S.depots[i].id === u.supplyDepot) dep = S.depots[i];
      if (dep && (dep.kind === 'home' || dep.stock > 0)) {
        var gain = 25 * u.supplyEff / DAY * dt;
        if (u.food < 100) { u.food += gain; if (dep.kind !== 'home') dep.stock -= gain; }
      }
    }
    u.food = clamp(u.food, 0, 100);
    var loss = 0;
    if (u.food <= 0) loss += u.maxStr * 0.02 / DAY * dt;
    if (side.desert) loss += u.maxStr * 0.015 / DAY * dt;
    if (loss > 0) { u.str -= loss; side.deserted = (side.deserted || 0) + loss; }
    if (u.moving && u.status === 'ok') u.fatigue += (u.order.forced ? 14 : 3) / DAY * dt;
    else if (u.engaged) u.fatigue += 15 / DAY * dt;
    else u.fatigue -= 20 / DAY * dt;
    u.fatigue = clamp(u.fatigue, 0, 100);
    if (u.fatigue > 90 && u.engaged && u.side === 0 && once(S, 'tired_' + u.id)) {
      TAW.addEvent(S, { type: 'exhausted', good: false, impact: 3, principle: 'maneuvering', x: u.x, y: u.y,
        text: 'Your ' + u.name + ' reached the fight exhausted from forced marching.' });
    }
    if (u.order.type === 'hold' && !u.moving && !u.engaged && u.status === 'ok') u.fort = Math.min(1, u.fort + dt / (DAY * 1.5));
    if (u.chargeT > 0) u.chargeT -= dt;
    if (u.surpriseT > 0) u.surpriseT -= dt;
  }

  // ---------------- Supply lines ----------------
  function supplyStep(S) {
    S.units.forEach(function (u) {
      if (u.fake || u.status === 'broken') { delete TAW.supplyPaths[u.id]; return; }
      var idx = Math.floor(u.y) * TAW.MAP_W + Math.floor(u.x), best = null, bv = 1e9;
      S.depots.forEach(function (d) {
        if (d.side !== u.side || (d.kind !== 'home' && d.stock <= 0)) return;
        var f = TAW.fields[d.id]; if (!f) return;
        if (f[idx] < bv) { bv = f[idx]; best = d; }
      });
      var wasSupplied = u.supplied;
      if (!best) { u.supplied = false; u.supplyEff = 0; TAW.supplyPaths[u.id] = null; return; }
      var path = TAW.traceField(TAW.map, TAW.fields[best.id], u.x, u.y) || [];
      TAW.supplyPaths[u.id] = path;
      u.supplyLen = bv; u.supplyDepot = best.id; u.supplyEff = clamp(1.15 - bv / 45, 0.25, 1);
      var cutter = null;
      for (var k = 2; k < path.length && !cutter; k++) {
        for (var e = 0; e < S.units.length; e++) {
          var v = S.units[e];
          if (v.side === u.side || !TAW.isFighting(v) || v.type === 'general') continue;
          var r = 1.5;
          if (v.order.type === 'raid') r = S.sides[v.side].objective === 'starve' ? 3 : 2.5;
          if (dist(v, path[k]) < r) { cutter = v; break; }
        }
      }
      u.supplied = !cutter; u.cutBy = cutter ? cutter.id : -1;
      if (cutter && wasSupplied) u.cutSince = S.time;
      if (!cutter) { u.cutSince = -1; u.cutReported = false; }
      if (cutter && u.cutSince >= 0 && S.time - u.cutSince > DAY * 0.4 && !u.cutReported) {
        u.cutReported = true;
        var where = TAW.placeName(cutter.x, cutter.y);
        if (u.side === 0) {
          if (once(S, 'cut0_' + TAW.day(S))) {
            TAW.addEvent(S, { type: 'supply_cut', good: false, impact: 3, principle: 'maneuvering', x: cutter.x, y: cutter.y,
              text: 'The supply line to your ' + u.name + ' was cut ' + where + '.' });
          }
        } else {
          S.ai.raidSeen = { t: S.time, x: cutter.x, y: cutter.y, id: cutter.id };
          if (once(S, 'cut1_' + TAW.day(S))) {
            TAW.addEvent(S, { type: 'enemy_supply_cut', good: true, impact: 3, principle: 'maneuvering', x: cutter.x, y: cutter.y,
              text: 'Your ' + cutter.name + ' cut the enemy supply line ' + where + '. His ' + u.name + ' began to go hungry.',
              short: 'Your ' + cutter.name + ' has cut an enemy supply line ' + where + '.' });
          }
        }
      }
    });
    // forward depots refill from their parent depot (or the home base) while the road is open
    S.depots.forEach(function (d) {
      if (d.kind === 'home') return;
      var home = null;
      if (d.parent) { home = S.depots.filter(function (h) { return h.id === d.parent; })[0]; if (home && home.side !== d.side) home = null; }
      else home = S.depots.filter(function (h) { return h.kind === 'home' && h.side === d.side; })[0];
      if (d.parent && d.side !== d.origSide) home = S.depots.filter(function (h) { return h.kind === 'home' && h.side === d.side; })[0];
      if (!home) { d.linked = false; return; }
      var path = TAW.traceField(TAW.map, TAW.fields[home.id], d.x, d.y) || [];
      var cut = path.some(function (p) {
        return S.units.some(function (v) { return v.side !== d.side && TAW.isFighting(v) && dist(v, p) < 1.5; });
      });
      d.linked = !cut;
      if (!cut && d.stock < 400) d.stock += 60 / DAY * 0.5;
    });
  }

  // ---------------- Visibility and intelligence ----------------
  function visibility(S) {
    var grid = TAW.visGrid; grid.fill(0);
    var W = TAW.MAP_W, H = TAW.MAP_H;
    [0, 1].forEach(function (s) {
      var obs = S.units.filter(function (o) { return o.side === s && !o.fake && o.status !== 'broken'; });
      var sights = obs.map(sightOf);
      S.units.forEach(function (v) {
        if (v.side === s || v.status === 'broken') return;
        var hr = v.hidden ? 1.5 : (TAW.tileAt(TAW.map, v.x, v.y) === T.FOREST ? 2.3 : 1e9);
        var seen = false, closest = 1e9;
        for (var i = 0; i < obs.length; i++) {
          var d = dist(obs[i], v);
          if (d < closest) closest = d;
          if (d < Math.min(sights[i], hr)) seen = true;
        }
        v.vis[s] = seen;
        if (v.fake && seen && closest < 2.5) exposeFake(S, v, s === 0);
      });
      if (s === 0) {
        obs.forEach(function (o, i) {
          var r = sights[i], r2 = r * r;
          for (var y = Math.max(0, Math.floor(o.y - r)); y <= Math.min(H - 1, Math.ceil(o.y + r)); y++)
            for (var x = Math.max(0, Math.floor(o.x - r)); x <= Math.min(W - 1, Math.ceil(o.x + r)); x++) {
              var dx = x + 0.5 - o.x, dy = y + 0.5 - o.y;
              if (dx * dx + dy * dy <= r2) grid[y * W + x] = 1;
            }
        });
      }
      // decoy camps of the other side
      S.decoys.forEach(function (dc) {
        if (dc.side === s || dc.exposed) return;
        var closest = 1e9, seen = false;
        obs.forEach(function (o, i) { var d = dist(o, dc); if (d < closest) closest = d; if (d < sights[i]) seen = true; });
        dc.seenBy = dc.seenBy || [false, false]; dc.seenBy[s] = seen;
        if (closest < 3) {
          dc.exposed = true;
          if (s === 0) {
            TAW.log(S, 'The "camp" ' + TAW.placeName(dc.x, dc.y) + ' is empty: a few men tending extra fires.', 'good');
            TAW.addEvent(S, { type: 'decoy_exposed', good: true, impact: 3, principle: 'deception', x: dc.x, y: dc.y, logText: false,
              text: 'You found the enemy camp ' + TAW.placeName(dc.x, dc.y) + ' was a decoy: empty tents and extra campfires.' });
          } else {
            delete S.ai.decoyBeliefs[dc.id];
            TAW.log(S, 'Enemy scouts have found your decoy camp ' + TAW.placeName(dc.x, dc.y) + ' is empty.', 'bad');
          }
        } else if (seen && s === 1) {
          S.ai.decoyBeliefs[dc.id] = { x: dc.x, y: dc.y, str: dc.apparent, t: S.time };
        }
      });
    });

    // Player's last-known positions of enemy regiments
    S.units.forEach(function (v) {
      if (v.side !== 1) return;
      if (v.status === 'broken') { delete S.ghosts[v.id]; return; }
      if (v.vis[0]) {
        S.ghosts[v.id] = { x: v.x, y: v.y, t: S.time, type: v.type, apparent: v.fake ? v.maxStr : v.str, status: v.status, feigning: v.feigning };
      } else if (S.ghosts[v.id]) {
        var g = S.ghosts[v.id];
        if (grid[Math.floor(g.y) * W + Math.floor(g.x)] && TAW.tileAt(TAW.map, g.x, g.y) !== T.FOREST) delete S.ghosts[v.id];
      }
    });
    // Enemy beliefs about the player's regiments
    var ai = S.ai;
    S.units.forEach(function (v) {
      if (v.side !== 0) return;
      if (v.status === 'broken') { delete ai.beliefs[v.id]; return; }
      if (v.vis[1]) {
        ai.beliefs[v.id] = { id: v.id, x: v.x, y: v.y, t: S.time, type: v.type, str: (v.fake ? v.maxStr : v.str) * (v.campfires ? 2 : 1),
          routing: v.status === 'routing' || v.feigning, fake: v.fake, campfires: v.campfires };
      }
    });
    // A belief is dropped only when his own troops look at the spot and find it empty.
    var aiObs = S.units.filter(function (o) { return o.side === 1 && !o.fake && o.status !== 'broken'; });
    Object.keys(ai.beliefs).forEach(function (k) {
      var b = ai.beliefs[k], u = TAW.unit(S, +k);
      if (u && u.vis[1]) return;
      if (TAW.tileAt(TAW.map, b.x, b.y) === T.FOREST) return;
      if (aiObs.some(function (o) { return dist(o, b) < sightOf(o) - 1; })) delete ai.beliefs[k];
    });

    // Check reports against what our own eyes see
    S.reports.forEach(function (r) {
      if (r.verified !== null || r.x === undefined || r.src === 'Intercept') return;
      if (grid[Math.floor(r.y) * W + Math.floor(r.x)]) {
        var seenBy = S.units.some(function (o) { return o.side === 0 && !o.fake && o.status !== 'broken' && dist(o, r) < sightOf(o) - 1; });
        if (seenBy) verifyReport(S, r);
      }
    });
  }

  function verifyReport(S, r) {
    r.verified = r.truth ? 'confirmed' : 'false';
    if (!r.truth) {
      TAW.log(S, 'The ' + r.src.toLowerCase() + ' report from day ' + r.day + ' (' + TAW.placeName(r.x, r.y) + ') proved false.', 'good');
      if (once(S, 'false_report')) {
        TAW.addEvent(S, { type: 'false_report', good: true, impact: 2, principle: 'spies', x: r.x, y: r.y, logText: false,
          text: 'You checked a ' + r.src.toLowerCase() + '\'s report of enemy troops ' + TAW.placeName(r.x, r.y) + ' with your own eyes and found it was false.' });
      }
    }
  }

  function reportStep(S) {
    var obs = S.units.filter(function (o) { return o.side === 0 && !o.fake && o.status !== 'broken'; });
    var recent = S.reports.filter(function (r) { return S.time - r.t < DAY * 1.2 && r.x !== undefined; });
    function dup(x, y) { return recent.some(function (r) { return dist(r, { x: x, y: y }) < 4.5; }); }
    function jitter() { return (TAW.rand(S) - 0.5) * 2; }

    S.units.forEach(function (v) {
      if (v.side !== 1 || !TAW.isReal(v) || v.vis[0]) return;
      var spotted = obs.some(function (o) { return dist(o, v) < sightOf(o) * (o.type === 'scout' ? 2.1 : 1.7); });
      if (!spotted || dup(v.x, v.y)) return;
      var x = v.x + jitter(), y = v.y + jitter(), where = TAW.placeName(x, y), text;
      var local = strNear(S, 1, v, 3);
      if (v.moving) text = v.type === 'cavalry' ? 'Dust rising in a high, narrow column ' + where + '.' : 'Dust hanging low and spread wide ' + where + '.';
      else if (TAW.tileAt(TAW.map, v.x, v.y) === T.FOREST) text = 'Birds rose suddenly from the trees ' + where + '.';
      else text = (local > 2000 ? 'Many campfires burn ' : 'A few campfires flicker ') + where + '.';
      var r = TAW.addReport(S, { src: 'Scout', rel: 4, text: text, x: x, y: y, truth: true, claim: local, sign: true });
      recent.push(r);
    });
    S.decoys.forEach(function (dc) {
      if (dc.side !== 1 || dc.exposed || dup(dc.x, dc.y)) return;
      var spotted = obs.some(function (o) { return dist(o, dc) < sightOf(o) * 2.1; });
      if (!spotted) return;
      recent.push(TAW.addReport(S, { src: 'Scout', rel: 4, text: 'Many campfires burn ' + TAW.placeName(dc.x, dc.y) + '. A large camp.', x: dc.x, y: dc.y, truth: false, claim: dc.apparent, sign: true }));
    });
    // signs of hunger in visible enemy troops
    S.units.forEach(function (v) {
      if (v.side !== 1 || !TAW.isReal(v) || !v.vis[0] || v.food > 30) return;
      if (!once(S, 'hunger_' + v.id + '_' + Math.floor(TAW.day(S) / 3))) return;
      TAW.addReport(S, { src: 'Scout', rel: 5, text: 'Enemy soldiers ' + TAW.placeName(v.x, v.y) + ' stand leaning on their spears, and the water-carriers drink first.', x: v.x, y: v.y, truth: true, sign: true });
    });
    // local informants, every couple of days
    var d = TAW.day(S);
    if (d - S.lastInformantDay >= 2 && TAW.rand(S) < 0.6) {
      S.lastInformantDay = d;
      var real = S.units.filter(function (v) { return v.side === 1 && TAW.isFighting(v); });
      if (TAW.rand(S) < 0.62 && real.length) {
        var v = TAW.pick(S, real), n = Math.round(strNear(S, 1, v, 3.5) * (0.7 + TAW.rand(S) * 0.6) / 100) * 100;
        TAW.addReport(S, { src: 'Informant', rel: 2, text: 'Villagers say about ' + n + ' men are camped ' + TAW.placeName(v.x, v.y) + '.', x: v.x, y: v.y, truth: true, claim: n });
      } else {
        var spots = [{ x: 42.5, y: 26 }, { x: 47, y: 5 }, { x: 52, y: 25 }, { x: 40.5, y: 6 }];
        var sp = TAW.pick(S, spots), n2 = 1500 + Math.round(TAW.rand(S) * 15) * 100;
        var occupied = S.units.some(function (v) { return v.side === 1 && TAW.isFighting(v) && dist(v, sp) < 4; });
        TAW.addReport(S, { src: 'Informant', rel: 2, text: 'Villagers say a fresh force of ' + n2 + ' men has arrived ' + TAW.placeName(sp.x, sp.y) + '.', x: sp.x, y: sp.y, truth: occupied, claim: n2, planted: !occupied });
      }
    }
  }

  // ---------------- Depots and siege ----------------
  function depotStep(S, dt) {
    S.depots.forEach(function (d) {
      var att = S.units.filter(function (v) { return v.side !== d.side && TAW.isFighting(v) && v.type !== 'scout' && dist(v, d) < 1.6; });
      var def = S.units.some(function (v) { return v.side === d.side && TAW.isFighting(v) && dist(v, d) < (d.kind === 'home' ? 4 : 3); });
      if (att.length && !def) {
        if (d.kind === 'home' && d.side === 1) return; // the capital needs a siege
        var rate = att.some(function (v) { return v.order.type === 'raid'; }) ? 1.5 : 1;
        if (d.kind === 'home') rate = 0.4; // a base holds out for about a day
        d.capture += dt / (DAY * 0.4) * rate;
        if (d.capture >= 1) {
          if (d.kind === 'home') { finish(S, 'base'); return; }
          captureDepot(S, d, att[0]);
        }
      } else d.capture = Math.max(0, d.capture - dt / DAY);
    });
    var cap = S.depots.filter(function (d) { return d.kind === 'home' && d.side === 1; })[0];
    var besiegers = S.units.filter(function (v) { return v.side === 0 && TAW.isFighting(v) && COMBAT_TYPES[v.type] && dist(v, cap) < 3; });
    var defenders = S.units.some(function (v) { return v.side === 1 && TAW.isFighting(v) && dist(v, cap) < 4; });
    if (besiegers.length && !defenders) {
      if (!S.siege.active) {
        S.siege.active = true;
        if (once(S, 'siege')) {
          S.siege.startedAt = S.time;
          TAW.addEvent(S, { type: 'siege', good: false, impact: 4, principle: 'siege', x: cap.x, y: cap.y,
            text: 'You laid siege to Kessa, the enemy capital: the slowest and most costly way to win.', short: 'Your army lays siege to Kessa. Sieges cost dearly every day.' });
        }
      }
      var men = besiegers.reduce(function (a, v) { return a + v.str; }, 0);
      S.siege.progress += dt / DAY * (men / 1500) * (S.sides[0].objective === 'capital' ? 1.5 : 1);
      if (S.siege.progress >= 6) finish(S, 'siege');
    } else S.siege.active = false;
  }

  function captureDepot(S, d, by) {
    var old = d.side, nw = by.side;
    d.side = nw; d.capture = 0;
    var loot = Math.max(150, d.stock);
    S.sides[nw].treasury += 250 + Math.round(loot * 0.5);
    S.sides[nw].support = Math.min(100, S.sides[nw].support + 6);
    S.sides[old].support -= 12;
    d.stock = loot;
    S.units.forEach(function (v) { if (v.side === nw && !v.fake && dist(v, d) < 8) v.food = 100; });
    if (nw === 0) {
      TAW.addEvent(S, { type: 'depot_captured', good: true, impact: 6, principle: 'forage', x: d.x, y: d.y,
        text: 'Your ' + by.name + ' captured the ' + d.name + '. Its stores now feed your army, and the enemy\'s do not.',
        short: 'You have captured the ' + d.name + '! Its stores are yours.' });
      S.ai.depotLost = true;
    } else {
      TAW.addEvent(S, { type: 'depot_lost', good: false, impact: 6, principle: 'dispositions', x: d.x, y: d.y,
        text: 'The enemy captured your ' + d.name + ' and its stores.' });
    }
  }

  // Player tools that cost treasury
  TAW.buildForwardDepot = function (S, x, y) {
    if (S.sides[0].treasury < 150) return 'Not enough treasury (150 needed).';
    if (!TAW.passable(TAW.map, x, y)) return 'Choose open ground.';
    var near = S.units.some(function (v) { return v.side === 0 && TAW.isFighting(v) && dist(v, { x: x, y: y }) < 3; });
    if (!near) return 'A regiment must be within 3 tiles to build a depot.';
    var foe = S.units.some(function (v) { return v.side === 1 && TAW.isFighting(v) && dist(v, { x: x, y: y }) < 5; });
    if (foe) return 'Too close to the enemy.';
    S.sides[0].treasury -= 150;
    var d = { id: S.nextId++, side: 0, x: Math.floor(x) + 0.5, y: Math.floor(y) + 0.5, kind: 'forward', stock: 200, name: 'Forward depot ' + TAW.placeName(x, y).replace('near ', ''), capture: 0, origSide: 0 };
    S.depots.push(d); TAW.refreshFields(S);
    TAW.log(S, 'A forward depot is set up ' + TAW.placeName(x, y) + '.', 'good');
    return null;
  };
  TAW.buildDecoyCamp = function (S, x, y) {
    if (S.sides[0].treasury < 100) return 'Not enough treasury (100 needed).';
    if (!TAW.passable(TAW.map, x, y)) return 'Choose open ground.';
    S.sides[0].treasury -= 100;
    S.decoys.push({ id: S.nextId++, side: 0, x: x, y: y, kind: 'camp', apparent: 2400, exposed: false, name: 'Decoy camp' });
    TAW.log(S, 'Men set out empty tents and extra fires ' + TAW.placeName(x, y) + '.', 'info');
    return null;
  };
  TAW.buildDummy = function (S, x, y) {
    if (S.sides[0].treasury < 60) return 'Not enough treasury (60 needed).';
    if (!TAW.passable(TAW.map, x, y)) return 'Choose open ground.';
    var u = JSON.parse(JSON.stringify(S.units.filter(function (v) { return v.side === 0 && v.type === 'spear'; })[0]));
    u.id = S.nextId++; u.fake = true; u.x = x; u.y = y; u.str = 1200; u.maxStr = 1200; u.name = 'Straw regiment';
    u.status = 'ok'; u.order = { type: 'hold', x: x, y: y }; u.vis = [true, false]; u.role = 'dummy';
    S.units.push(u); S.sides[0].treasury -= 60;
    TAW.log(S, 'Straw soldiers and banners raised ' + TAW.placeName(x, y) + '.', 'info');
    return null;
  };

  // ---------------- Cost of war: daily ----------------
  function newDay(S) {
    var d = TAW.day(S);
    [0, 1].forEach(function (s) {
      var side = S.sides[s];
      var units = S.units.filter(function (u) { return u.side === s && TAW.isReal(u); });
      // the invader pays far more than an army fed from its own fields
      var cost = units.length * (s === 0 ? 4 : 2) + units.filter(function (u) { return u.campfires; }).length * 15;
      if (s === 0 && S.siege.active) cost += 60;
      side.treasury -= cost;
      var wasBroke = side.desert;
      side.desert = side.treasury <= 0;
      if (side.treasury < 0) side.treasury = 0;
      if (s === 0 && side.desert && !wasBroke) {
        TAW.addEvent(S, { type: 'treasury_empty', good: false, impact: 5, principle: 'waging', text: 'Your treasury ran dry. Unpaid soldiers began to desert.' });
      }
    });
    var unsupplied = function (s) { return S.units.filter(function (u) { return u.side === s && TAW.isReal(u) && (!u.supplied || u.food < 40); }).length; };
    var P = S.sides[0], E = S.sides[1];
    P.support += -0.7 - S.dayCas[0] * 0.004 + S.dayRouts[1] * 1.5 - unsupplied(0) * 0.3 - (S.siege.active ? 1.5 : 0) - (P.desert ? 2 : 0);
    var pressure = 0;
    TAW.map.villages.forEach(function (vl) {
      if (vl.side !== 1) return;
      if (S.units.some(function (v) { return v.side === 0 && TAW.isFighting(v) && dist(v, vl) < 5; })) pressure += 1;
    });
    if (S.units.some(function (v) { return v.side === 0 && TAW.isFighting(v) && dist(v, TAW.map.shrine) < 3.5; })) pressure += S.ai.fault === 'honour' ? 3 : 1.5;
    var mult = P.objective === 'stratagem' ? 1.25 : 1;
    E.support += -0.25 - S.dayCas[1] * 0.005 + S.dayRouts[0] * 1.2 - pressure * mult - unsupplied(1) * 0.6 * mult - (E.desert ? 2 : 0);
    P.support = clamp(P.support, 0, 100); E.support = clamp(E.support, 0, 100);
    S.dayCas = [0, 0]; S.dayRouts = [0, 0];
    TAW.takeSnapshot(S);

    if (P.support <= 0) return finish(S, 'support');
    var enemies = S.units.filter(function (u) { return u.side === 1 && TAW.isReal(u); });
    var avgFood = enemies.reduce(function (a, u) { return a + u.food; }, 0) / Math.max(1, enemies.length);
    var thr = S.ai.fault === 'cowardice' ? 32 : S.ai.fault === 'overconcern' ? 27 : 20;
    var squeezed = avgFood < 35 || S.ai.depotLost || unsupplied(1) >= enemies.length / 2;
    if (E.support <= 0 || (E.support < thr && squeezed)) return finish(S, 'surrender');
    if (d > TAW.MAX_DAYS) return finish(S, 'time');
  }

  function checkArmies(S) {
    var alive = function (s) { return S.units.filter(function (u) { return u.side === s && !u.fake && COMBAT_TYPES[u.type]; }); };
    var e = alive(1), p = alive(0);
    if (p.every(function (u) { return u.status !== 'ok'; })) return finish(S, 'army');
    if (e.every(function (u) { return u.status !== 'ok'; })) return finish(S, e.every(function (u) { return u.status === 'broken'; }) ? 'destroyed' : 'rout');
  }

  // ---------------- End of match ----------------
  function finish(S, how) {
    if (S.phase === 'over') return;
    S.phase = 'over';
    var win = ['surrender', 'rout', 'destroyed', 'siege'].indexOf(how) >= 0;
    var days = TAW.day(S), P = S.sides[0], E = S.sides[1];
    var pLoss = P.cas / P.startStr, eLoss = E.cas / E.startStr;
    var combatDays = Object.keys(S.combatDays).length;
    var rank = 0, title, how2;
    if (win) {
      if (how === 'surrender') {
        rank = (P.cas + E.cas) / (P.startStr + E.startStr) < 0.08 ? 1 : combatDays <= 8 ? 2 : 3;
        title = rank === 1 ? 'The enemy surrendered without a battle' : rank === 2 ? 'The enemy surrendered after a short fight' : 'The enemy surrendered after long, costly fighting';
      } else if (how === 'rout') { rank = combatDays <= 6 ? 2 : 3; title = rank === 2 ? 'The enemy army routed after a short, decisive fight' : 'The enemy army routed after long fighting'; }
      else if (how === 'destroyed') { rank = 3; title = 'The enemy army was destroyed'; }
      else { rank = 4; title = 'Kessa fell to your siege'; }
      if (P.treasury < P.treasury0 * 0.1 || P.support < 15) { rank = 5; title = 'Pyrrhic victory: ' + title.charAt(0).toLowerCase() + title.slice(1) + ', but the war has ruined your state'; }
    } else {
      title = { support: 'Defeat: public support collapsed and the war was called off', army: 'Defeat: your army broke and fled',
        base: 'Defeat: the enemy took your base', time: 'Defeat: the war dragged on until the state could bear no more' }[how];
    }
    var parts = [];
    var base = win ? [0, 1000, 800, 600, 400, 200][rank] : 0;
    parts.push(['Outcome', base]);
    parts.push(['Enemy lives spared', Math.round(250 * (1 - eLoss))]);
    parts.push(['Your losses kept low', Math.round(300 * (1 - pLoss))]);
    parts.push(['Short war', Math.round(Math.max(0, 250 * (1 - days / 40)))]);
    parts.push(['Public support left', Math.round(P.support * 2)]);
    parts.push(['Treasury left', Math.round(150 * P.treasury / P.treasury0)]);
    var score = parts.reduce(function (a, p) { return a + p[1]; }, 0);
    if (!win) { parts.forEach(function (p) { if (p[0] !== 'Outcome') p[1] = Math.round(p[1] * 0.3); }); score = parts.reduce(function (a, p) { return a + p[1]; }, 0); }
    S.result = { win: win, how: how, rank: rank, title: title, days: days, score: score, parts: parts, pLoss: pLoss, eLoss: eLoss, combatDays: combatDays };
    if (win && rank <= 2 && how === 'surrender') {
      TAW.addEvent(S, { type: 'surrender', good: true, impact: rank === 1 ? 8 : 5, principle: 'stratagem', logText: false,
        text: rank === 1 ? 'The enemy surrendered with his army still in the field. You won without a pitched battle.' : 'The enemy, squeezed and hungry, surrendered.' });
    }
    if (TAW.onFinish) TAW.onFinish(S);
  }
  TAW.finish = finish;

  // ---------------- Main step ----------------
  TAW.step = function (S, dt) {
    if (S.phase !== 'play') return;
    S.timers = S.timers || { supply: 0, vis: 0, report: TAW.DAY_SECONDS / 2 };
    var d0 = TAW.day(S);
    S.time += dt;
    updateMessengers(S, dt);
    if (TAW.aiThink) TAW.aiThink(S, dt);
    S.units.forEach(function (u) { u.px = u.x; u.py = u.y; });
    S.units.forEach(function (u) { behave(S, u); });
    S.units.forEach(function (u) { move(S, u, dt); });
    separate(S);
    combat(S, dt);
    S.units.forEach(function (u) { moraleStep(S, u, dt); });
    S.units.forEach(function (u) { upkeep(S, u, dt); });
    if ((S.timers.supply -= dt) <= 0) { S.timers.supply = 0.5; supplyStep(S); }
    if ((S.timers.vis -= dt) <= 0) { S.timers.vis = 0.25; visibility(S); }
    if ((S.timers.report -= dt) <= 0) { S.timers.report = DAY / 2; reportStep(S); }
    depotStep(S, dt);
    if (S.phase !== 'play') return;
    if (TAW.day(S) > d0) newDay(S);
    if (S.phase !== 'play') return;
    checkArmies(S);
  };

  // Called once when the planning phase ends.
  TAW.startBattle = function (S) {
    var pl = S.planning, c = 0;
    if (pl.readIntel) c++;
    if (pl.readRecord) c++;
    if (pl.objective) c++;
    if (S.fallback) c++;
    if (S.units.some(function (u) { return u.side === 0 && u.reserve; })) c++;
    if (pl.orders >= 3) c++;
    var good = S.units.filter(function (u) {
      if (u.side !== 0 || u.type === 'general') return false;
      var t = TAW.tileAt(TAW.map, u.x, u.y); return t === T.HILLS || t === T.FOREST;
    }).length;
    if (good >= 2) c++;
    pl.calc = c;
    S.sides[0].objective = pl.objective || 'decisive';
    S.sides[0].moraleBonus = c * 2;
    S.units.forEach(function (u) {
      if (u.side !== 0 || u.fake) return;
      u.morale = 70 + c * 2 + (u.reserve ? 8 : 0);
      u.homeX = u.x; u.homeY = u.y;
      var t = TAW.tileAt(TAW.map, u.x, u.y);
      if (c >= 5 && (t === T.HILLS || t === T.FOREST) && u.order.type === 'hold') u.fort = 0.6;
    });
    S.phase = 'play';
    // the enemy has watched your deployment
    S.units.forEach(function (v) {
      if (v.side === 0) S.ai.beliefs[v.id] = { id: v.id, x: v.x, y: v.y, t: 0, type: v.type, str: (v.fake ? v.maxStr : v.str) * (v.campfires ? 2 : 1), routing: false, fake: v.fake };
    });
    S.decoys.forEach(function (dc) { if (dc.side === 0) S.ai.decoyBeliefs[dc.id] = { x: dc.x, y: dc.y, str: dc.apparent, t: 0 }; });
    TAW.addEvent(S, c >= 5
      ? { type: 'plans', good: true, impact: 2 + c * 0.5, principle: 'plans', logText: false, text: 'You made ' + c + ' of 7 calculations before battle. Your troops started better prepared, with higher morale and faster riders.' }
      : { type: 'plans', good: false, impact: c <= 2 ? 4 : 2, principle: 'plans', logText: false, text: 'You made only ' + c + ' of 7 calculations before battle, and went to war less prepared than you could have.' });
    TAW.log(S, 'The campaign begins. Orders now travel by rider from your headquarters.', 'info');
    visibility(S); supplyStep(S);
    TAW.takeSnapshot(S);
  };
  TAW.visibilityNow = visibility;
  TAW.supplyNow = supplyStep;
})();
