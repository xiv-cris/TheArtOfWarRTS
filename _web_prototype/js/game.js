// Game state creation, RNG, helpers and snapshots.
// The whole match lives in one plain JSON-serialisable object (S) so it can be
// snapshotted each day and restored for "replay from a moment".
(function () {
  TAW.rand = function (S) {
    // mulberry32, state kept in S so replays are deterministic
    var t = (S.rng = (S.rng + 0x6D2B79F5) | 0);
    t = Math.imul(t ^ (t >>> 15), t | 1);
    t ^= t + Math.imul(t ^ (t >>> 7), t | 61);
    return ((t ^ (t >>> 14)) >>> 0) / 4294967296;
  };
  TAW.pick = function (S, arr) { return arr[Math.floor(TAW.rand(S) * arr.length)]; };
  TAW.dist = function (a, b) { var dx = a.x - b.x, dy = a.y - b.y; return Math.sqrt(dx * dx + dy * dy); };
  TAW.clamp = function (v, a, b) { return v < a ? a : v > b ? b : v; };
  TAW.day = function (S) { return 1 + Math.floor(S.time / TAW.DAY_SECONDS); };
  TAW.unit = function (S, id) { for (var i = 0; i < S.units.length; i++) if (S.units[i].id === id) return S.units[i]; return null; };
  TAW.isReal = function (u) { return !u.fake && u.status !== 'broken'; };
  TAW.isFighting = function (u) { return !u.fake && u.status === 'ok'; };

  var ORD = ['1st', '2nd', '3rd', '4th', '5th'];

  function makeUnit(S, side, type, x, y, idx, trait) {
    var ut = TAW.UNIT_TYPES[type];
    var name = type === 'general' ? (side === 0 ? 'Headquarters' : TAW.ENEMY_GENERAL) : ORD[idx] + ' ' + ut.label;
    var captain = TAW.CAPTAIN_NAMES[(S.nextId * 7 + side * 3) % TAW.CAPTAIN_NAMES.length];
    return {
      id: S.nextId++, side: side, type: type, name: name, captain: captain,
      trait: trait || TAW.pick(S, ['bold', 'cautious', 'loyal', 'ambitious']),
      x: x, y: y, str: ut.str, maxStr: ut.str, morale: 70, fatigue: 0, food: 100, fort: 0,
      facing: side === 0 ? 0 : Math.PI, status: 'ok',
      order: { type: 'hold', x: x, y: y }, path: null, pathIdx: 0,
      reserve: false, fake: false, campfires: false, exposed: false, hidden: false,
      vis: [side === 0, side === 1], engaged: false, flanked: false, surrounded: 0,
      supplied: true, supplyLen: 0, supplyDepot: -1, cutBy: -1, cutSince: -1,
      chargeT: 0, surpriseT: 0, moving: false, pursuing: false, feigning: false,
      routedAt: -1, lastCombat: -100, kills: 0, homeX: x, homeY: y, role: 'line'
    };
  }

  TAW.newGame = function (seed) {
    var S = {
      version: 1, seed: seed, rng: seed | 0, time: 0, phase: 'plan', nextId: 1,
      units: [], depots: [], decoys: [], messengers: [], reports: [], events: [],
      ghosts: {}, sides: [], fallback: null, result: null, siege: { progress: 0, active: false, startedAt: -1 },
      enemySiegeOnBase: 0, orderSlowUntil: -1, combatDays: {}, dayCas: [0, 0], dayRouts: [0, 0],
      planning: { readIntel: false, readRecord: false, objective: null, fallback: false, reserve: false, orders: 0, terrain: false, calc: 0 },
      flags: {}, lastReportT: 0, lastInformantDay: 0, matchNo: 1
    };
    var map = TAW.map;
    S.sides = [
      { name: 'Your army', treasury: 1500, treasury0: 1500, support: 70, cas: 0, startStr: 0, objective: null, desert: false },
      { name: 'Enemy', treasury: 1500, treasury0: 1500, support: 65, cas: 0, startStr: 0, objective: 'defend', desert: false }
    ];

    // Player army in the deployment zone (x < 14)
    var P = [
      ['general', 7, 12.5], ['spear', 11, 11], ['spear', 11, 13.5], ['spear', 9, 15],
      ['archer', 9, 10], ['archer', 9, 12.5], ['cavalry', 7, 9], ['cavalry', 7, 16],
      ['scout', 12, 8], ['scout', 12, 17]
    ];
    var counts = {};
    P.forEach(function (p) {
      counts[p[0]] = (counts[p[0]] || 0);
      S.units.push(makeUnit(S, 0, p[0], p[1], p[2], counts[p[0]]++));
    });

    // Enemy army: holds the heights over the bridge, reserve at the forward camp
    var E = [
      ['general', 43, 12.5, 'reserve'],
      ['spear', 34.5, 10, 'line'], ['spear', 34.5, 14, 'line'], ['spear', 37, 12, 'line'], ['spear', 44, 15, 'reserve'],
      ['archer', 36, 11, 'line'], ['archer', 36, 15, 'line'],
      ['cavalry', 42, 17, 'mobile'], ['cavalry', 49, 20, 'mobile'],
      ['scout', 39, 30, 'scout']
    ];
    counts = {};
    E.forEach(function (p) {
      counts[p[0]] = (counts[p[0]] || 0);
      var u = makeUnit(S, 1, p[0], p[1], p[2], counts[p[0]]++);
      u.role = p[3];
      S.units.push(u);
    });
    // Enemy deception: straw-man regiments that look like spearmen from afar
    [[33.5, 16.5], [37, 7.5]].forEach(function (p, i) {
      var u = makeUnit(S, 1, 'spear', p[0], p[1], 4 - i);
      u.name = ['6th Spearmen', '5th Spearmen'][i];
      u.fake = true; u.role = 'dummy'; u.str = 1200; u.maxStr = 1200;
      S.units.push(u);
    });
    S.decoys.push({ id: S.nextId++, side: 1, x: 40.5, y: 6, kind: 'camp', apparent: 2400, exposed: false, name: 'North camp' });

    S.units.forEach(function (u) { if (!u.fake) S.sides[u.side].startStr += u.maxStr; });

    // Depots
    S.depots.push({ id: S.nextId++, side: 0, x: map.playerBase.x, y: map.playerBase.y, kind: 'home', stock: 99999, name: 'Your base', capture: 0, origSide: 0 });
    S.depots.push({ id: S.nextId++, side: 1, x: map.capital.x, y: map.capital.y, kind: 'home', stock: 99999, name: 'Enemy capital (Kessa)', capture: 0, origSide: 1 });
    var ashId = S.nextId + 1;
    S.depots.push({ id: S.nextId++, side: 1, x: 42.5, y: 13.5, kind: 'forward', stock: 250, name: 'Bridge camp', capture: 0, origSide: 1, parent: ashId });
    S.depots.push({ id: S.nextId++, side: 1, x: 50.5, y: 21.5, kind: 'forward', stock: 400, name: 'Ash Hollow granary', capture: 0, origSide: 1 });

    // AI general with one hidden fault
    var faults = Object.keys(TAW.FAULTS);
    var fault = faults[Math.floor(TAW.rand(S) * faults.length)];
    var decoyFault = faults.filter(function (f) { return f !== fault; })[Math.floor(TAW.rand(S) * 4)];
    S.ai = {
      fault: fault, recordFaults: TAW.rand(S) < 0.5 ? [fault, decoyFault] : [decoyFault, fault],
      posture: 'defend', thinkT: 0, last: {}, beliefs: {}, decoyBeliefs: {}, leaked: [],
      triggered: {}, exploited: {}, counterUntil: -1, shrineUntil: -1, villageUntil: -1, raidSeen: null, decoyDeterred: false
    };

    // Opening intelligence (one of these is false)
    TAW.addReport(S, { src: 'Informant', rel: 2, text: 'Villagers say a large army, perhaps 4,000 men, holds the heights east of the bridge.', x: 35.5, y: 12, truth: true, claim: 4000 });
    TAW.addReport(S, { src: 'Scout', rel: 3, text: 'Many campfires seen at night north of the bridge heights. A second camp?', x: 40.5, y: 6, truth: false, claim: 2400 });
    TAW.addReport(S, { src: 'Informant', rel: 2, text: 'A woodcutter swears a strong force is hidden in the southern forest.', x: 42.5, y: 26, truth: false, claim: 2500 });
    TAW.addReport(S, { src: 'Merchant', rel: 3, text: 'The granary at Ash Hollow feeds the enemy\'s bridge camp. It is lightly guarded.', x: 50.5, y: 21.5, truth: true, claim: 600 });
    S.reports.forEach(function (r) { r.t = 0; r.day = 0; r.seen = true; });

    TAW.refreshFields(S);
    return S;
  };

  TAW.addReport = function (S, r) {
    r.id = S.nextId++; r.t = S.time; r.day = TAW.day(S); r.verified = null; r.seen = false;
    S.reports.push(r);
    if (TAW.onReport) TAW.onReport(r);
    return r;
  };

  // Distance fields are derived data, cached outside S.
  TAW.fields = {};
  TAW.refreshFields = function (S) {
    TAW.fieldPos = TAW.fieldPos || {};
    S.depots.forEach(function (d) {
      var key = d.x + ',' + d.y;
      if (!TAW.fields[d.id] || TAW.fieldPos[d.id] !== key) {
        TAW.fields[d.id] = TAW.distanceField(TAW.map, d.x, d.y);
        TAW.fieldPos[d.id] = key;
      }
    });
  };

  // Snapshots for replay-from-a-moment
  TAW.snapshots = [];
  TAW.takeSnapshot = function (S) {
    TAW.snapshots.push({ t: S.time, day: TAW.day(S), data: JSON.stringify(S) });
  };
  TAW.restoreSnapshot = function (snap) {
    var S = JSON.parse(snap.data);
    TAW.snapshots = TAW.snapshots.filter(function (s) { return s.t <= snap.t; });
    TAW.refreshFields(S);
    return S;
  };
})();
