// Boot and main loop.
(function () {
  TAW.map = TAW.buildMap();
  TAW.buildTerrainCanvas();

  TAW.newMatch = function (seed) {
    TAW.snapshots = [];
    TAW.supplyPaths = {};
    TAW.S = TAW.newGame(seed || (Date.now() & 0x7fffffff));
    var ui = TAW.ui;
    ui.selected = []; ui.mode = null; ui.planTimer = 240; ui.planTab = 'factors'; ui.tab = 'orders';
    ui.paused = true; ui.speed = 1; ui.guessed = null; ui.newReports = 0;
    document.getElementById('log').innerHTML = '';
    TAW.visibilityNow(TAW.S);
    TAW.supplyNow(TAW.S);
    TAW.fitCamera(document.getElementById('cv').width, document.getElementById('cv').height);
    ui.renderSide(true); ui.updateTop();
  };

  TAW.ui.init();
  TAW.newMatch(); // a match sits behind the menu so the map is visible

  var last = performance.now(), acc = 0, sideT = 0, STEP = 0.1;
  function loop(now) {
    var dt = Math.min(0.1, (now - last) / 1000); last = now;
    var S = TAW.S, ui = TAW.ui;
    var menuOpen = !!document.querySelector('.overlay.show');
    if (S && S.phase === 'play' && !ui.paused && !menuOpen) {
      acc += dt * ui.speed;
      var n = 0;
      while (acc >= STEP && n++ < 40) { TAW.step(S, STEP); acc -= STEP; if (S.phase !== 'play') break; }
    } else acc = 0;
    ui.frame(dt);
    sideT -= dt;
    if (sideT <= 0) { sideT = 0.4; ui.renderSide(false); ui.updateTop(); }
    requestAnimationFrame(loop);
  }
  requestAnimationFrame(loop);
})();
