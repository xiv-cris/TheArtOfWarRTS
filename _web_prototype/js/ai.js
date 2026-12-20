// The enemy general. Competent, but carries one hidden fault from chapter 8.
// He acts only on what his own troops have seen (beliefs), so he can be deceived,
// and his orders also travel by rider, so they can be intercepted.
(function () {
  var DAY = TAW.DAY_SECONDS, dist = TAW.dist;

  var FAULT_TEXT = {
    reckless: 'The enemy general rushed to attack and chased what looked like a beaten enemy, with no scouting.',
    cowardice: 'The enemy general gave ground rather than risk a fair fight.',
    hasty: 'Provoked by your raid, the enemy general threw much of his army off good ground in an angry counterattack.',
    honour: 'To protect the Ancestral Shrine, the enemy general pinned a large part of his army far from the bridge.',
    overconcern: 'To spare his men and villages, the enemy general pulled regiments out of the line.'
  };

  function trigger(S, f, x, y, visibleUnit) {
    var ai = S.ai;
    if (ai.fault !== f) return;
    if (!ai.triggered[f]) {
      ai.triggered[f] = S.time;
      TAW.addEvent(S, { type: 'fault', good: true, impact: 4, principle: 'variation', x: x, y: y, logText: false, text: FAULT_TEXT[f] });
    }
    if (visibleUnit) {
      var tells = {
        reckless: 'Enemy regiments are advancing fast, without scouts ahead.',
        cowardice: 'The enemy regiment pulls back before your troops.',
        hasty: 'Enemy regiments are pouring off the heights toward your raiders!',
        honour: 'Enemy troops are marching hard toward the Ancestral Shrine.',
        overconcern: 'An enemy regiment withdraws, carrying its wounded.'
      };
      if (!ai.toldAt || S.time - ai.toldAt > DAY) { ai.toldAt = S.time; TAW.log(S, tells[f], 'info'); }
    }
  }

  TAW.aiThink = function (S, dt) {
    var ai = S.ai;
    ai.thinkT -= dt;
    if (ai.thinkT > 0) return;
    ai.thinkT = 1.5;
    var map = TAW.map, f = ai.fault, now = S.time, day = TAW.day(S);
    var mine = S.units.filter(function (u) { return u.side === 1 && !u.fake && u.status === 'ok'; });
    var fighters = mine.filter(function (u) { return u.type !== 'general' && u.type !== 'scout'; });
    var beliefs = Object.keys(ai.beliefs).map(function (k) { return ai.beliefs[k]; });
    var decoys = Object.keys(ai.decoyBeliefs).map(function (k) { return ai.decoyBeliefs[k]; });
    var camp = S.depots.filter(function (d) { return d.name === 'Bridge camp'; })[0];
    var capital = S.depots.filter(function (d) { return d.kind === 'home' && d.side === 1; })[0];
    var fallback = camp.side === 1 ? camp : capital;
    var assigned = {};

    function order(u, o) {
      if (assigned[u.id]) return;
      assigned[u.id] = true;
      var last = ai.last[u.id];
      if (last && last.type === o.type && dist(last, o) < 1.5 && last.targetId === o.targetId && now - last.t < 25) return;
      ai.last[u.id] = { type: o.type, x: o.x, y: o.y, targetId: o.targetId, t: now };
      TAW.issueOrder(S, 1, [u.id], o);
    }
    function sumStr(list) { return list.reduce(function (a, b) { return a + b.str; }, 0); }
    function nearestBelief(p, maxD, filter) {
      var best = null, bd = maxD;
      beliefs.forEach(function (b) { if (filter && !filter(b)) return; var d = dist(b, p); if (d < bd) { bd = d; best = b; } });
      return best;
    }
    function attackBelief(u, b, pursue) {
      if (b.id && TAW.unit(S, b.id)) order(u, { type: 'attack', targetId: b.id, x: b.x, y: b.y, pursue: !!pursue });
      else order(u, { type: 'attack', x: b.x, y: b.y });
    }

    var myStr = sumStr(fighters);
    var theirStr = sumStr(beliefs.filter(function (b) { return !b.routing; })) + sumStr(decoys);
    var leaked = ai.leaked.filter(function (l) { return now - l.t < DAY * 2; });
    var threats = beliefs.filter(function (b) { return !b.routing && b.x > 32 && now - b.t < DAY * 1.5; });
    leaked.forEach(function (l) { if (l.order.x > 31) threats.push({ x: l.order.x, y: l.order.y, str: l.str, leaked: true }); });
    var raid = ai.raidSeen && now - ai.raidSeen.t < DAY ? ai.raidSeen : null;

    // --- Fault: over-concern for his men ---
    if (f === 'overconcern') {
      fighters.forEach(function (u) {
        if (u.str < u.maxStr * 0.72 || (u.engaged && u.morale < 50)) {
          order(u, { type: 'move', x: capital.x - 1.5, y: capital.y + 1 });
          trigger(S, 'overconcern', u.x, u.y, u.vis[0]);
        }
      });
      map.villages.forEach(function (vl) {
        if (vl.side !== 1) return;
        var b = nearestBelief(vl, 5.5);
        if (b) {
          ai.villageUntil = now + DAY * 2;
          var guards = fighters.filter(function (u) { return !assigned[u.id]; }).sort(function (a, b2) { return dist(a, vl) - dist(b2, vl); }).slice(0, 2);
          guards.forEach(function (g) { attackBelief(g, b); });
          if (guards.length) trigger(S, 'overconcern', vl.x, vl.y, guards.some(function (g) { return g.vis[0]; }));
        }
      });
    }

    // --- Fault: cowardice ---
    if (f === 'cowardice') {
      fighters.forEach(function (u) {
        if (!u.engaged) return;
        var foe = TAW.strNear(S, 0, u, 3), own = TAW.strNear(S, 1, u, 3);
        if (foe > own * 0.75) {
          order(u, { type: 'move', x: fallback.x, y: fallback.y });
          trigger(S, 'cowardice', u.x, u.y, u.vis[0]);
        }
      });
      var hungry = mine.filter(function (u) { return !u.supplied; }).length;
      if (ai.depotLost || hungry >= 2) {
        if (ai.posture !== 'withdraw') { ai.posture = 'withdraw'; trigger(S, 'cowardice', camp.x, camp.y, false); }
      }
    }

    // --- Fault: delicacy of honour ---
    if (f === 'honour') {
      var sb = nearestBelief(map.shrine, 6.5);
      if (sb) ai.shrineUntil = now + DAY * 2;
      if (ai.shrineUntil > now) {
        var defenders = fighters.filter(function (u) { return !assigned[u.id] && (u.role === 'reserve' || u.role === 'mobile' || u.homeY > 11.5); });
        defenders.forEach(function (u, i) {
          if (sb && dist(u, sb) < 6) attackBelief(u, sb);
          else order(u, { type: 'hold', x: map.shrine.x - 1.5 + (i % 3) * 1.3, y: map.shrine.y - 1.5 - Math.floor(i / 3) * 1.2 });
        });
        if (defenders.length) trigger(S, 'honour', map.shrine.x, map.shrine.y, defenders.some(function (u) { return u.vis[0]; }));
      }
    }

    // --- Fault: hasty temper ---
    if (f === 'hasty') {
      var provoked = raid;
      if (!provoked) {
        fighters.forEach(function (u) {
          if (u.engaged && u.role !== 'line' && !provoked) provoked = { x: u.x, y: u.y };
        });
        S.depots.forEach(function (d) { if (d.side === 1 && d.capture > 0.1 && !provoked) provoked = { x: d.x, y: d.y }; });
      }
      if (provoked && ai.counterUntil < now && now > (ai.counterCooldown || 0)) {
        ai.counterUntil = now + DAY * 2; ai.counterCooldown = now + DAY * 4;
        ai.counterTarget = { x: provoked.x, y: provoked.y }; ai.counterStart = now;
      }
      if (ai.counterUntil > now) {
        var tgt = ai.counterTarget, nb = nearestBelief(tgt, 8);
        if (nb) { ai.counterTarget = { x: nb.x, y: nb.y }; tgt = ai.counterTarget; }
        var sorted = fighters.filter(function (u) { return !assigned[u.id]; }).sort(function (a, b) { return dist(a, tgt) - dist(b, tgt); });
        var n = Math.ceil(sorted.length * 0.7);
        sorted.slice(0, n).forEach(function (u) { if (nb) attackBelief(u, nb, true); else order(u, { type: 'attack', x: tgt.x, y: tgt.y }); });
        trigger(S, 'hasty', tgt.x, tgt.y, sorted.slice(0, n).some(function (u) { return u.vis[0]; }));
        if (S.events.some(function (e) { return (e.type === 'rout' || e.type === 'depot_captured' || e.type === 'ambush') && e.t > ai.counterStart; })) ai.exploited.hasty = true;
      }
    }

    // --- Defend the capital at all costs ---
    var capThreat = nearestBelief(capital, 7);
    if (capThreat) {
      fighters.filter(function (u) { return !assigned[u.id]; }).sort(function (a, b) { return dist(a, capital) - dist(b, capital); })
        .slice(0, f === 'honour' ? 99 : 3).forEach(function (u) { attackBelief(u, capThreat); });
    }

    // --- Pursuit of (apparently) routing enemies ---
    var routers = beliefs.filter(function (b) { return b.routing && now - b.t < 4; });
    routers.forEach(function (b) {
      var range = f === 'reckless' ? 12 : 3.5, chasers = 0;
      fighters.forEach(function (u) {
        if (assigned[u.id] || chasers >= 2) return;
        if (f !== 'reckless' && (b.x < 31 || u.role === 'line' && dist(u, { x: u.homeX, y: u.homeY }) > 5)) return;
        if (dist(u, b) < range) {
          attackBelief(u, b, true); chasers++;
          if (f === 'reckless') trigger(S, 'reckless', u.x, u.y, u.vis[0]);
        }
      });
    });

    // --- Answer raiders and crossers with the mobile force ---
    var mobile = fighters.filter(function (u) { return !assigned[u.id] && (u.role === 'mobile' || u.role === 'reserve'); });
    var target = raid ? (nearestBelief(raid, 5) || raid) : null;
    if (!target && threats.length) {
      threats.sort(function (a, b) { return dist(a, camp) - dist(b, camp); });
      target = threats[0];
    }
    // retake lost depots when strong enough
    if (!target) {
      S.depots.forEach(function (d) { if (!target && d.origSide === 1 && d.side === 0) target = { x: d.x, y: d.y, str: 600 }; });
    }
    if (target && f !== 'cowardice') {
      var resp = mobile.filter(function (u) { return u.role === 'mobile'; });
      var need = (target.str || 800) * 1.3;
      if (sumStr(resp) < need) resp = resp.concat(mobile.filter(function (u) { return u.role === 'reserve'; }));
      resp.forEach(function (u) { attackBelief(u, target); });
    }

    // --- Posture: attack across the river? ---
    var ratioNeed = { reckless: 0.95, cowardice: 2.6, hasty: 1.5, honour: 1.6, overconcern: 2.0 }[f];
    var ratio = myStr / Math.max(1, theirStr);
    var minDay = f === 'reckless' ? 1 : 4;
    if (ai.posture !== 'withdraw') {
      if (ai.posture === 'defend' && day >= minDay && ratio >= ratioNeed) {
        ai.posture = 'attack';
        TAW.log(S, 'Your scouts sense the enemy is preparing to advance.', 'info');
        if (f === 'reckless') trigger(S, 'reckless', camp.x, camp.y, false);
      } else if (ai.posture === 'attack' && ratio < ratioNeed * 0.7) ai.posture = 'defend';
      // did the player's deception keep him on the defensive?
      if (ai.posture === 'defend' && day >= minDay && ratio < ratioNeed && !ai.decoyDeterred) {
        var trueStr = S.units.filter(function (u) { return u.side === 0 && !u.fake && u.status === 'ok' && u.type !== 'general' && ai.beliefs[u.id]; })
          .reduce(function (a, u) { return a + u.str; }, 0);
        var usedDeception = S.decoys.some(function (d) { return d.side === 0; }) || S.units.some(function (u) { return u.side === 0 && (u.fake || u.campfires); });
        if (usedDeception && trueStr > 0 && myStr / trueStr >= ratioNeed) {
          ai.decoyDeterred = true;
          TAW.addEvent(S, { type: 'decoy_worked', good: true, impact: 4, principle: 'deception', logText: false,
            text: 'Your decoys and extra campfires made the enemy believe you were stronger than you were. He stayed on the defensive when he could have attacked.' });
        }
      }
    }

    if (ai.posture === 'withdraw') {
      fighters.forEach(function (u) { if (!assigned[u.id]) order(u, { type: 'hold', x: capital.x - 2 - (u.id % 3), y: capital.y - 1 + (u.id % 4) }); });
    } else if (ai.posture === 'attack') {
      var aim = null, best = 0;
      beliefs.forEach(function (b) { if (b.routing) return; var s = TAW.strNear(S, 0, b, 4); if (s >= best) { best = s; aim = b; } });
      if (!aim) aim = { x: map.playerBase.x, y: map.playerBase.y };
      fighters.forEach(function (u) {
        if (assigned[u.id]) return;
        if (u.role === 'reserve' && f !== 'reckless') return;
        attackBelief(u, aim);
      });
    }

    // --- Everyone else: hold good ground, defend locally ---
    fighters.forEach(function (u) {
      if (assigned[u.id]) return;
      var home = { x: u.homeX, y: u.homeY };
      var local = nearestBelief(u, 4, function (b) { return !b.routing && b.x > 30; });
      if (local && dist(local, home) < 7) { attackBelief(u, local); return; }
      if (u.status === 'ok' && u.morale < 35) { order(u, { type: 'move', x: fallback.x, y: fallback.y }); return; }
      order(u, { type: 'hold', x: home.x, y: home.y });
    });

    // --- Scouts patrol (a reckless general does not bother) ---
    mine.filter(function (u) { return u.type === 'scout'; }).forEach(function (u) {
      if (f === 'reckless') { order(u, { type: 'hold', x: camp.x + 1, y: camp.y + 2 }); return; }
      var danger = nearestBelief(u, 4, function (b) { return !b.routing; });
      if (danger) { order(u, { type: 'move', x: camp.x, y: camp.y + 3 }); return; }
      var route = [{ x: 39, y: 30 }, { x: 35, y: 37 }, { x: 44, y: 33 }, { x: 37, y: 21 }];
      ai.patrol = ai.patrol || 0;
      var wp = route[ai.patrol % route.length];
      if (dist(u, wp) < 1.2) { ai.patrol++; wp = route[ai.patrol % route.length]; }
      order(u, { type: 'move', x: wp.x, y: wp.y });
    });
  };
})();
