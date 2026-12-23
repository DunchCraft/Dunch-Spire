// Loads the web game's spire.js headlessly (read-only) and hands back its rules and data tables.
// The file is an ES module that imports browser helpers from ../engine.js, so the import/export lines are swapped for
// small stand-ins and the source is evaluated in memory. Nothing is ever written to the web game's folder.
import fs from 'node:fs';
import vm from 'node:vm';
import crypto from 'node:crypto';

export const DEFAULT_SOURCE = 'G:/My Drive/Dunch Website/Games/spire/spire.js';

const EXPORTS = ['SP_ART', 'SP_ARENAS', 'SP_MAP_ICONS', 'SP_ACTS', 'SP_ROWS', 'SP_HAND', 'SP_PW_CAP', 'SP_STAT_CAP', 'SP_THORNS_HIT',
 'SP_RES', 'SP_SUB', 'SP_TYPE', 'SP_STATUS', 'SP_DIL', 'SP_STANCE', 'SP_TOTEM', 'SP_PET', 'SP_DEBUFFS', 'SP_CANTRIPS', 'SP_PW', 'SP_CARDS', 'SP_MAN',
 'SP_CLS', 'SP_REL', 'SP_POT', 'SP_EN', 'SP_POOL', 'SP_EVENTS', 'SP_SHOPKEEP', 'SP_KEEP_LINES', 'SP_NODE', 'SP_SCALE', 'SP_LEFT_PADS', 'SP_BOSS_PAD', 'SP_RIGHT_PADS',
 'spNorm', 'spHeroes', 'spNewPlayer', 'spG', 'spEff', 'spCost', 'spRc', 'spWhyNot', 'spPlay', 'spScryDone', 'spUsePotion', 'spEnemyPhase', 'spStartCombat', 'spSpawn',
 'spNewMap', 'spMapStats', 'spBossIn', 'spChoices', 'spNewRun', 'spEnter', 'spAdvance', 'spRoomAct', 'spTickDeals', 'spDmgLive', 'spDmgIdx', 'spIncoming', 'spHas', 'spPotCap',
 'spClassPool', 'spIsStarter', 'spDebtDue'];

export function readSource(file = DEFAULT_SOURCE) {
 const text = fs.readFileSync(file, 'utf8');
 return { text, sha256: crypto.createHash('sha256').update(text).digest('hex') };
}

/** Evaluates spire.js with `random` standing in for Math.random. */
export function loadSpire({ file = DEFAULT_SOURCE, random = Math.random } = {}) {
 const { text, sha256 } = readSource(file);
 const body = text
  .replace(/^import \{[\s\S]*?\} from '\.\.\/engine\.js';/m, '')
  .replace(/^export \{[^}]*\};?\s*$/m, '')
  .replace(/import\.meta\.url/g, '"file:///spire/spire.js"');
 const asArr = (v) => Array.isArray(v) ? v.filter(x => x !== undefined && x !== null) : (v && typeof v === 'object' ? Object.values(v) : []);
 const math = Object.create(Math, { random: { value: random } });
 Object.getOwnPropertyNames(Math).forEach(k => { if (k !== 'random') Object.defineProperty(math, k, { value: Math[k] }); });
 let ids = 0;
 const store = { getItem: () => null, setItem() {} };
 const ctx = vm.createContext({ console, URL, Math: math, asArr, newId: (p) => `${p}_${++ids}`, escapeHtml: String, localStorage: store, encodeURI, window: { addEventListener() {} }, document: { getElementById: () => null, querySelector: () => null, addEventListener() {} }, setTimeout: () => 0, clearTimeout() {},
  fetch: () => new Promise(() => {}), // the page's version check: never touch the network
  activeMinigame: null, audioCtx: null, deepClone: structuredClone, myId: 'me', myName: 'me', isPresent: () => true, isLeader: () => true });
 vm.runInContext(`${body}\n;globalThis.__spire = { ${EXPORTS.join(', ')} };`, ctx, { filename: 'spire.js' });
 return Object.assign(ctx.__spire, { sha256, sourceText: text, body });
}
