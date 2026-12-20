// Static game data: terrain, units, traits, faults, principles.
// Book passages are from Lionel Giles's 1910 translation (public domain).
// They are shown only in the debrief and the field notebook, never during play.
var TAW = window.TAW || {};
window.TAW = TAW;

TAW.DAY_SECONDS = 20;          // real seconds per in-game day at 1x speed
TAW.MAX_DAYS = 60;
TAW.MAP_W = 60;
TAW.MAP_H = 40;
TAW.TILE = 24;

// Terrain. `sun` is the chapter 10 / 11 name shown in tooltips.
TAW.T = { OPEN: 0, ROAD: 1, FOREST: 2, HILLS: 3, MARSH: 4, RIVER: 5, BRIDGE: 6, MOUNTAIN: 7, TOWN: 8, SHRINE: 9 };
TAW.TERRAIN = [
  { name: 'Open ground',  sun: 'Accessible ground',     move: 1.0,  def: 1.0,  sight: 1.0, pass: true,  color: '#d8cfa8' },
  { name: 'Road',         sun: 'Accessible ground',     move: 1.35, def: 0.9,  sight: 1.0, pass: true,  color: '#c9b48a' },
  { name: 'Forest',       sun: 'Entangling ground',     move: 0.55, def: 1.25, sight: 0.7, pass: true,  color: '#8fa27a', hides: true },
  { name: 'Hills',        sun: 'Precipitous heights',   move: 0.6,  def: 1.5,  sight: 1.4, pass: true,  color: '#bfa87e' },
  { name: 'Marsh',        sun: 'Temporizing ground',    move: 0.4,  def: 0.8,  sight: 1.0, pass: true,  color: '#a9b39a' },
  { name: 'River',        sun: 'Impassable water',      move: 0,    def: 0,    sight: 1.0, pass: false, color: '#7f9fb0' },
  { name: 'Bridge',       sun: 'Narrow pass',           move: 0.75, def: 0.6,  sight: 1.0, pass: true,  color: '#9c7b55' },
  { name: 'Mountain',     sun: 'Impassable heights',    move: 0,    def: 0,    sight: 1.0, pass: false, color: '#8d8578' },
  { name: 'Town',         sun: 'Walled town',           move: 0.9,  def: 1.6,  sight: 1.0, pass: true,  color: '#b9a98e' },
  { name: 'Shrine',       sun: 'Sacred ground',         move: 0.9,  def: 1.2,  sight: 1.0, pass: true,  color: '#c7a37a' }
];

TAW.UNIT_TYPES = {
  general: { label: 'General',  short: 'GEN', str: 200,  atk: 0.6, def: 1.0, speed: 0.9, sight: 6, icon: 'flag' },
  spear:   { label: 'Spearmen', short: 'SPR', str: 1200, atk: 1.0, def: 1.1, speed: 0.6, sight: 5, icon: 'spear' },
  archer:  { label: 'Archers',  short: 'ARC', str: 800,  atk: 0.7, def: 0.7, speed: 0.6, sight: 5, icon: 'bow', range: 3.2, ranged: 0.75 },
  cavalry: { label: 'Cavalry',  short: 'CAV', str: 600,  atk: 1.3, def: 0.8, speed: 1.15, sight: 6, icon: 'horse', charge: 1.8 },
  scout:   { label: 'Scouts',   short: 'SCT', str: 150,  atk: 0.3, def: 0.6, speed: 1.5, sight: 9, icon: 'eye' }
};

TAW.TRAITS = {
  bold:      { label: 'Bold',      desc: 'Engages on contact and holds under pressure. Routs later.' },
  cautious:  { label: 'Cautious',  desc: 'Halts on contact and falls back if outmatched. Routs sooner.' },
  loyal:     { label: 'Loyal',     desc: 'Follows the letter of the order. Steady morale near the general.' },
  ambitious: { label: 'Ambitious', desc: 'Attacks if the enemy looks weaker, even beyond the order.' }
};

TAW.ORDERS = {
  move:    { label: 'Move',            key: 'M', intent: 'Advance to the point. On contact the captain acts on his character.' },
  attack:  { label: 'Attack',          key: 'A', intent: 'Close with and engage the enemy at the target.' },
  hold:    { label: 'Hold',            key: 'H', intent: 'Defend this ground. Digs in over time. Cautious captains fall back if outmatched.' },
  probe:   { label: 'Probe',           key: 'P', intent: 'Advance until contact, fight briefly, then pull back. Forces the enemy to show his true strength.' },
  feint:   { label: 'Feigned retreat', key: 'F', intent: 'Fall back toward the point in apparent disorder, to draw pursuers.' },
  ambush:  { label: 'Ambush',          key: 'B', intent: 'Hide at the point (forest is best) and strike whatever comes close.' },
  raid:    { label: 'Raid',            key: 'R', intent: 'Strike supply lines or a depot, avoid pitched battle, withdraw if threatened.' }
};

TAW.OBJECTIVES = {
  starve:    { label: 'Starve them out',       desc: 'Cut supply lines and take depots. Raids are 25% more effective.' },
  decisive:  { label: 'Decisive battle',        desc: 'Break the enemy army in one blow. Charges hit 20% harder.' },
  capital:   { label: 'Take the capital',       desc: 'Besiege the enemy town. Siege progress 50% faster.' },
  stratagem: { label: 'Subdue without fighting', desc: 'Pressure, threaten and isolate. Enemy resolve falls 25% faster under pressure.' }
};

TAW.FAULTS = {
  reckless: {
    label: 'Recklessness',
    behaviour: 'Attacks fast and commits reserves early.',
    tells: 'Advances without scouting; chases retreating units.',
    exploit: 'Feigned retreat into an ambush.',
    record: 'Won at Fen Crossing by marching before his scouts returned.',
    prisoner: 'Prisoners grumble that their general marches before the scouts come back.'
  },
  cowardice: {
    label: 'Cowardice',
    behaviour: 'Avoids risk and retreats when threatened.',
    tells: 'Holds back reserves; falls back from probes.',
    exploit: 'Bold advance and pressure on supply until he gives ground.',
    record: 'Lost the Willow Pass after withdrawing from a force half his size.',
    prisoner: 'Prisoners say the general keeps his best men back by the capital.'
  },
  hasty: {
    label: 'Hasty temper',
    behaviour: 'Reacts to provocation with anger.',
    tells: 'Answers raids with large, rushed counterattacks.',
    exploit: 'Insults, raids and taunts to pull him off good ground.',
    record: 'Crushed a raiding party at Red Ford, then lost the ford itself the same night.',
    prisoner: 'Prisoners say the general flew into a rage at the last raid.'
  },
  honour: {
    label: 'Delicacy of honour',
    behaviour: 'Cannot tolerate disgrace.',
    tells: 'Defends symbolic sites far beyond their worth.',
    exploit: 'Threaten a shrine, banner or city to fix his army in place.',
    record: 'Held the old temple at Sanmen for forty days while the province fell around him.',
    prisoner: 'Prisoners speak of the general\'s oath to guard the Ancestral Shrine.'
  },
  overconcern: {
    label: 'Over-concern for his men',
    behaviour: 'Avoids casualties at all costs.',
    tells: 'Abandons positions under heavy pressure; protects villages and wounded.',
    exploit: 'Steady attrition and threats to the villages in his rear make him withdraw.',
    record: 'Gave up the walls of Dun to evacuate his wounded and the townsfolk.',
    prisoner: 'Prisoners say the general weeps over every wounded man.'
  }
};

// Principle tags used by the debrief and the field notebook.
TAW.PRINCIPLES = {
  plans: { ch: 1, chapter: 'Laying Plans', name: 'Calculate before battle',
    quote: 'Now the general who wins a battle makes many calculations in his temple ere the battle is fought. The general who loses a battle makes but few calculations beforehand.' },
  deception: { ch: 1, chapter: 'Laying Plans', name: 'All warfare is based on deception',
    quote: 'All warfare is based on deception. Hence, when able to attack, we must seem unable; when using our forces, we must seem inactive.' },
  bait: { ch: 1, chapter: 'Laying Plans', name: 'Hold out baits',
    quote: 'Hold out baits to entice the enemy. Feign disorder, and crush him.' },
  waging: { ch: 2, chapter: 'Waging War', name: 'Long wars ruin the state',
    quote: 'There is no instance of a country having benefited from prolonged warfare.' },
  forage: { ch: 2, chapter: 'Waging War', name: 'Forage on the enemy',
    quote: 'Hence a wise general makes a point of foraging on the enemy. One cartload of the enemy\'s provisions is equivalent to twenty of one\'s own.' },
  stratagem: { ch: 3, chapter: 'Attack by Stratagem', name: 'Win without fighting',
    quote: 'Hence to fight and conquer in all your battles is not supreme excellence; supreme excellence consists in breaking the enemy\'s resistance without fighting.' },
  siege: { ch: 3, chapter: 'Attack by Stratagem', name: 'Sieges are the worst policy',
    quote: 'The highest form of generalship is to balk the enemy\'s plans; the next best is to prevent the junction of the enemy\'s forces; the next in order is to attack the enemy\'s army in the field; and the worst policy of all is to besiege walled cities.' },
  dispositions: { ch: 4, chapter: 'Tactical Dispositions', name: 'First make yourself unbeatable',
    quote: 'The good fighters of old first put themselves beyond the possibility of defeat, and then waited for an opportunity of defeating the enemy.' },
  energy: { ch: 5, chapter: 'Energy', name: 'Direct and indirect forces',
    quote: 'In all fighting, the direct method may be used for joining battle, but indirect methods will be needed in order to secure victory.' },
  weakstrong: { ch: 6, chapter: 'Weak Points and Strong', name: 'Strength here is weakness there',
    quote: 'Appear at points which the enemy must hasten to defend; march swiftly to places where you are not expected.' },
  probe: { ch: 6, chapter: 'Weak Points and Strong', name: 'Make the enemy show himself',
    quote: 'Rouse him, and learn the principle of his activity or inactivity. Force him to reveal himself, so as to find out his vulnerable spots.' },
  maneuvering: { ch: 7, chapter: 'Maneuvering', name: 'An army without supplies is lost',
    quote: 'We may take it then that an army without its baggage-train is lost; without provisions it is lost; without bases of supply it is lost.' },
  outlet: { ch: 7, chapter: 'Maneuvering', name: 'Leave a surrounded enemy a way out',
    quote: 'When you surround an army, leave an outlet free. Do not press a desperate foe too hard.' },
  variation: { ch: 8, chapter: 'Variation in Tactics', name: 'The five faults of a general',
    quote: 'There are five dangerous faults which may affect a general: recklessness, which leads to destruction; cowardice, which leads to capture; a hasty temper, which can be provoked by insults; a delicacy of honor which is sensitive to shame; over-solicitude for his men, which exposes him to worry and trouble.' },
  march: { ch: 9, chapter: 'The Army on the March', name: 'Read the signs',
    quote: 'When there is dust rising in a high column, it is the sign of chariots advancing; when the dust is low, but spread over a wide area, it betokens the approach of infantry.' },
  river: { ch: 9, chapter: 'The Army on the March', name: 'Strike when half has crossed',
    quote: 'When an invading force crosses a river in its onward march, do not advance to meet it in mid-stream. It will be best to let half the army get across, and then deliver your attack.' },
  terrain: { ch: 10, chapter: 'Terrain', name: 'Ground decides what is possible',
    quote: 'The natural formation of the country is the soldier\'s best ally.' },
  situations: { ch: 11, chapter: 'The Nine Situations', name: 'Desperate ground',
    quote: 'Throw your soldiers into positions whence there is no escape, and they will prefer death to flight.' },
  spies: { ch: 13, chapter: 'The Use of Spies', name: 'Foreknowledge comes from people',
    quote: 'Knowledge of the enemy\'s dispositions can only be obtained from other men.' }
};

TAW.CAPTAIN_NAMES = ['Lu Wen', 'Han Bo', 'Shen Ka', 'Mei Lan', 'Tao Ren', 'Jin Yu', 'Kai Sung', 'Ro Fen', 'Yan Ti', 'Bao Lin', 'Qiu Ma', 'Ping Ho', 'Sora Tan', 'Wei Ko', 'Lio Shan', 'Fen Da'];
TAW.ENEMY_GENERAL = 'General Ruo Kessan';
TAW.PLAYER_SIDE = 0;
TAW.ENEMY_SIDE = 1;
