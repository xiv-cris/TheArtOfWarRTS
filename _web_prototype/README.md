# The Art of War RTS: prototype (vertical slice)

A pausable real-time strategy game where you win by playing the way Sun Tzu describes. This build is phase 2 of the design document's roadmap: one map, supply, morale, and deception with intelligence reports.

## How to play

Double-click `index.html` to open it in Chrome, Edge or Firefox. No install or internet connection is needed.

To serve it over HTTP instead, for example to share it on your network:

```powershell
powershell -ExecutionPolicy Bypass -File serve.ps1 8765
```

Then open http://localhost:8765. In the game, **How to play** explains the controls.

## What is in this build

| Design doc system | In the prototype |
|---|---|
| Planning phase | Timed planning: intel, the enemy general's record, the five factors, an objective, deployment, reserve, fallback position and instant opening orders. Each of the 7 calculations raises starting morale. Five or more also give prepared positions and faster riders. |
| Cost of war | Daily treasury and public support drain. The invader pays more than the defender. An empty treasury makes troops desert. Zero support ends the war in defeat. Sieges are very expensive. |
| Logistics and supply | Supply lines are traced from depots over the terrain. Enemies near a line cut it, and raids cut it over a wider area. Long lines deliver less. You can build forward depots. Captured depots feed you and starve the enemy. Ash Hollow feeds the Bridge camp. |
| Morale and routing | Units break before they die and can rally at the fallback point. Flanking, hunger, fatigue and nearby routs lower morale. A fully surrounded unit fights to the end. With one escape route open, it routs sooner. Troops deep in enemy land hold out longer. |
| Deception and intelligence | Fog of war, and ghost markers where enemies were last seen. Reports carry a source and a reliability rating, and some are planted lies. Scouts report signs (dust, birds, campfires, hunger). Probing exposes the enemy's true strength. Both sides use decoys: camps, straw regiments and extra campfires. The AI only knows what its own troops have seen. |
| Command and orders | Orders travel by rider from your headquarters and can be captured, which leaks your plan. Enemy riders can be caught too. Captains are bold, cautious, loyal or ambitious and act on your intent. Shift queues waypoints. Pause is always allowed. |
| AI general | One of the five chapter 8 faults, hidden and chosen at random. Each fault has its own behaviour and tells. |
| Debrief | Score and outcome rank, the 3 to 5 turning points with principle tags and Giles quotes, a fault guess before the reveal, the enemy's real forces and lies, and "replay from day N". |
| Field notebook | Fills in the first time you use a principle well. Stored in the browser. |

Left out, as the doc specifies: the campaign, factions, fire, weather, spies as agents, multiplayer and the cross-era campaigns.

## Code map

- `js/data.js`: terrain, units, orders, faults, principles and Giles quotes
- `js/map.js`: the hand-built map, A* pathfinding and supply distance fields
- `js/game.js`: match state (one JSON object, snapshotted daily for replays)
- `js/sim.js`: rules for orders, combat, morale, supply, intel, cost of war and victory
- `js/ai.js`: the enemy general
- `js/render.js`, `js/ui.js`, `js/main.js`: drawing, input and panels, and the main loop
