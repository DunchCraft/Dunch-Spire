// Plays the ORIGINAL web rules (spire.js, unchanged) on the same seeded dice as SpireRng and records every command with a
// fingerprint of the whole state after it. The EditMode tests replay the commands on the C# engine and compare fingerprints,
// so any difference in any rule, number, dice roll or log line shows up at the exact command that caused it.
// Usage: node Tools/ExtractSpireData/golden.mjs            writes the fixtures
//        node Tools/ExtractSpireData/golden.mjs coverage   the same, and lists the original rules no recording ran
//        node Tools/ExtractSpireData/golden.mjs show <file> <scenario> <step>   prints the full state after one step
import fs from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
import { spawn } from 'node:child_process';
import inspector from 'node:inspector';
import os from 'node:os';
import { loadSpire } from './load_spire.mjs';

const OUT = process.env.SPIRE_FIXTURES || path.resolve(path.dirname(fileURLToPath(import.meta.url)), '../../Assets/_Spire/Tests/EditMode/Fixtures');

// ---------- dice: the same generator as SpireRng ----------
class Dice {
 constructor(seed) { let s = seed >>> 0; const mix = () => { s = (s + 0x9E3779B9) >>> 0; let z = s; z = Math.imul(z ^ (z >>> 16), 0x21F0AAAD); z = Math.imul(z ^ (z >>> 15), 0x735A2D97); return (z ^ (z >>> 15)) | 0; }; this.a = mix(); this.b = mix(); this.c = mix(); this.d = 1; for (let i = 0; i < 12; i++) this.next(); }
 next() { const t = ((this.a + this.b) | 0) + this.d | 0; this.d = (this.d + 1) | 0; this.a = this.b ^ (this.b >>> 9); this.b = (this.c + (this.c << 3)) | 0; this.c = (this.c << 21) | (this.c >>> 11); this.c = (this.c + t) | 0; return (t >>> 0) / 4294967296; }
 get state() { return [this.a, this.b, this.c, this.d]; }
 set state(v) { [this.a, this.b, this.c, this.d] = v; }
}
let dice = new Dice(1);
const watcher = process.env.SPIRE_RAN ? new inspector.Session() : null; // `node golden.mjs coverage` also lists which of the original rules no recording runs (slower)
if (watcher) { watcher.connect(); watcher.post('Profiler.enable'); watcher.post('Profiler.startPreciseCoverage', { callCount: true, detailed: true }); }
const S = loadSpire({ random: () => dice.next() });

// ---------- what a trip through the game's database does to the state ----------
const cmp = (a, b) => (a < b ? -1 : a > b ? 1 : 0);
function fb(v, where = 'state') {
 if (v === undefined) throw new Error('undefined at ' + where + ': the web game could not have saved this');
 if (typeof v === 'number' && !Number.isFinite(v)) throw new Error('not a number at ' + where);
 if (v === null || typeof v !== 'object') return v;
 if (Array.isArray(v)) { const l = v.map((x, i) => fb(x, where + '.' + i)); return l.length ? l : null; }
 const o = {}; for (const k of Object.keys(v).sort(cmp)) { const x = fb(v[k], where + '.' + k); if (x !== null) o[k] = x; }
 return Object.keys(o).length ? o : null;
}

// ---------- the state as text (StateText.cs writes exactly the same) ----------
const dbl = new DataView(new ArrayBuffer(8)), bits = (x) => { dbl.setFloat64(0, x); return (dbl.getUint32(0) >>> 0).toString(16).padStart(8, '0') + dbl.getUint32(4).toString(16).padStart(8, '0'); };
const arr = (v) => (Array.isArray(v) ? v : v ? Object.values(v) : []), b01 = (x) => (x ? 1 : 0), L = (v) => arr(v).join(',');
const nums = (o) => Object.keys(o || {}).sort(cmp).filter(k => typeof o[k] === 'number' && o[k] !== 0).map(k => k + ':' + o[k]).join(',');
const TURN_SPECIAL = ['lastT', 'seq', 'st2', 'sub', 'nA2', 'rEnd'];
const inst = (c) => `${c.k}.${c.c}${c.u ? '+' : ''}/${c.x || 0}${c.z ? 'z' : ''}${c.e ? 'e' : ''}${c.ech ? 'h' : ''}${c.m ? 'm' : ''}${c.dk ? 'd' : ''}`;
const summons = (l) => arr(l).map(t => `${t.k ?? t.id}.${t.t}(${L(t.v)})${t.ss || 0}`).join(' ');

function stateText(st) {
 const o = [], C = st.combat, pos = st.pos;
 o.push(`${st.phase};${st.act ?? 1};${pos ? pos.r + ',' + pos.i : '-'};${L(st.trail)};${L(st.bosses)};${nums2(st.votes)};${b01(st.force)};${Object.keys(st.done || {}).filter(k => st.done[k]).sort(cmp)};${L(st.seen)};${L(st.evSeen)};${st.ev ?? ''};${st.lastKind ?? ''};${b01(st.nextAct)}`);
 o.push('dice ' + dice.state.map(x => x >>> 0).join(','));
 if (st.map) o.push('map ' + L(st.map.start) + ' ' + arr(st.map.nodes).map(n => `${n.id}${n.t}:${bits(n.d)}:${bits(n.x)}:${bits(n.y)}:${b01(n.mid)}:${n.roll == null ? '-' : bits(n.roll)}:${L(n.to)}`).join(' '));
 for (const id of Object.keys(st.players || {}).sort(cmp)) {
  const P = st.players[id];
  o.push(`P ${id};${P.name};${P.cls};${P.hp || 0}/${P.maxHp || 0};${P.gold || 0};${arr(P.deck).map(c => c.c + (c.u ? '+' : ''))};${L(P.relics)};${L(P.potions)};${b01(P.wait)};${P.debt ? [P.debt.g, P.debt.n, P.debt.hp] : ''};${P.invest ? [P.invest.g, P.invest.n] : ''};${P.news ?? ''};${P.bandAct || 0};${P.cfAct || 0}`);
 }
 for (const id of Object.keys(st.offer || {}).sort(cmp)) {
  const f = st.offer[id], it = (l) => arr(l).map(x => `${x.id}@${x.p}${x.sold ? 's' : ''}${x.sale ? 'S' : ''}${x.half ? 'H' : ''}`).join(',');
  o.push(`O ${id};${f.gold || 0};${L(f.cards)};${L(f.relics)};${f.pot ?? ''};${b01(f.tookCard)}${b01(f.tookRelic)}${b01(f.used)};${f.did ?? ''};${f.msg ?? ''};${f.shop ? it(f.shop.cards) + '|' + it(f.shop.relics) + '|' + it(f.shop.pots) + '|' + (f.shop.rm || 0) : ''}`);
 }
 if (st.phase === 'map') o.push(`next ${S.spChoices(st)};${S.spBossIn(st)}`);
 if (C) {
  o.push(`C ${C.kind};${C.turn};${C.eid};${C.kid};${C.seq || 0};${C.n};${bits(C.aim)},${bits(C.addHp)},${bits(C.addDm)},${bits(C.thMul)};${L(C.dil)};${b01(C.ep)}${b01(C.wasAtk)};${C.last ? [C.last.by, C.last.c, C.last.q] : ''}`);
  for (const e of arr(C.en)) { const t = e.it; o.push(`E ${e.uid};${e.id};${e.n};${e.hp}/${e.mx};${e.ar || 0};${nums(e.s)};${(e.t && e.t.dmg) || 0};${bits(e.dm)};${e.mi};${t ? [t.k, arr(t.tg).join('+'), t.d ?? '-', t.x ?? 1, t.n || 0, t.s || 0, t.w ?? '', t.id ?? '', t.th || 0, t.left || 0] : ''};${e.pd ?? '-'};${e.pl || 0};${e.wu ?? -1};${b01(e.raged)}${b01(e.rev)}${b01(e.halfDone)};${e.actT || 0};${e.doomB || 0}`); }
  for (const id of Object.keys(C.ps).sort(cmp)) {
   const H = C.ps[id], t = H.t || {};
   for (const k of Object.keys(t)) if (typeof t[k] !== 'number' && !TURN_SPECIAL.includes(k)) throw new Error('turn state ' + k);
   o.push(`H ${id};${H.hp}/${H.mx};${H.ar || 0};${H.en || 0},${H.enNext || 0};${nums(H.s)};${nums(H.b)};${nums(H.bu)};${Object.keys(H.bv || {}).sort(cmp).filter(k => arr(H.bv[k]).length).map(k => k + '=' + L(H.bv[k])).join(' ')};${nums(H.r)};${nums(H.c)};${nums(t)};${t.lastT ?? ''},${t.seq ?? ''},${t.st2 ?? ''},${t.nA2 ? t.nA2.n + 'x' + t.nA2.d : ''},${nums(t.rEnd)};${H.st ?? ''};${b01(H.vf)}${b01(H.sf)}${b01(H.done)};${H.dil ?? ''};${H.wb ?? ''};${H.icpt ?? ''};${summons(H.tot)};${summons(H.pets)}`);
   for (const k of ['draw', 'hand', 'disc', 'exh', 'scry']) o.push(` ${k} ${arr(H[k]).map(inst).join(' ')}`);
   if (st.phase === 'combat') o.push(' now ' + arr(H.hand).map(c => asked(st, id, H, c)).join(' | ') + forecast(C, H));
  }
  o.push('fx ' + arr(C.fx).map(f => `${f.q}${f.k}=${f.x}/${f.c}`).join(' '));
  for (const l of arr(C.log)) o.push('log ' + l);
 }
 return o.join('\n');
}
const nums2 = (o) => Object.keys(o || {}).sort(cmp).map(k => k + ':' + o[k]).join(',');
/** What the screen asks about a card in hand: cost, why it cannot be played, and what buffs do to its damage. */
function asked(st, id, H, c) {
 const def = S.spEff(H, c), C = st.combat, T = def.g === 'e' ? arr(C.en).find(e => e.hp > 0) : def.g === 'a' ? Object.values(C.ps).find(h => h.hp > 0 && h !== H) || H : null, live = S.spDmgLive(st, id, c, def), rc = S.spRc(H, c, def);
 return `${S.spCost(H, c)},${rc ? Object.keys(rc).map(k => k + rc[k]).join('+') : ''},${S.spWhyNot(st, id, c, T || null)},${live ? live.add : 0}*${bits(live ? live.mul : 1)}`;
}
function forecast(C, H) { const keep = dice.state, x = S.spIncoming(C, H); dice.state = keep; return x ? ` >> ${x.tot},${x.net},${x.dot}` : ' >> 0,0,0'; }

export function fingerprint(s) { let a = 0x811C9DC5 | 0, b = 0x1234567 | 0; for (let i = 0; i < s.length; i++) { const c = s.charCodeAt(i); a = Math.imul(a ^ c, 0x01000193); b = Math.imul(b ^ c, 0x5BD1E995); b ^= b >>> 15; } return ((a ^ b) >>> 0).toString(16).padStart(8, '0'); }

/** One byte per character of the evaluated source: 1 where it ran. */
function ranMap() {
 let out; watcher.post('Profiler.takePreciseCoverage', (e, r) => { const f = r.result.find(x => x.url === 'spire.js'), len = Math.max(...f.functions.flatMap(x => x.ranges.map(q => q.endOffset))); out = new Uint8Array(len); for (const fn of f.functions) for (const q of fn.ranges) out.fill(q.count > 0 ? 1 : 0, q.startOffset, q.endOffset); });
 return out;
}

// ---------- commands: the same text drives both games ----------
const list = (s) => (!s || s === '-' ? [] : s.split(',')), card = (s) => ({ c: s.replace('+', ''), u: s.endsWith('+') ? 1 : 0 });
const unit = (st, key) => (key.startsWith('e:') ? st.combat.en.find(e => 'e:' + e.uid === key) : st.combat.ps[key.slice(2)]);
/** Runs one command the way the web page's buttons do: on a fresh copy of the saved state, saved only when it did something. */
function run(st, text) {
 const cur = S.spNorm(fb(st)), [kind, ...a] = text.split(' '), H = cur.combat && cur.combat.ps[a[0]]; let msg = null, next = cur;
 const ok = (() => {
  switch (kind) {
   case 'class': {
    const [id, cls] = a, name = 'Hero ' + id;
    if (cur.phase === 'lobby') { cur.players[id] = { name, cls }; return true; }
    if (cur.players[id] && cur.players[id].deck.length) return false;
    cur.players[id] = S.spNewPlayer(name, cls, cur.act); if (cur.phase !== 'map') cur.players[id].wait = true; return true;
   }
   case 'kick': if (!cur.players[a[0]] || cur.phase !== 'lobby') return false; delete cur.players[a[0]]; return true;
   case 'start': { if (cur.phase !== 'lobby') return false; const keep = {}; for (const id in cur.players) if (list(a[0]).includes(id)) keep[id] = cur.players[id]; if (!Object.keys(keep).length) return false; next = S.spNewRun(null, keep); return true; }
   case 'new': { const players = {}; for (const id in cur.players) players[id] = { name: cur.players[id].name, cls: cur.players[id].cls }; next = { v: 6, phase: 'lobby', players }; return true; }
   case 'vote': if (cur.phase !== 'map' || !cur.players[a[0]] || cur.players[a[0]].wait) return false; cur.votes[a[0]] = +a[1]; return true;
   case 'force': if (cur.phase !== 'map' || !Object.keys(cur.votes).length) return false; cur.force = 1; return true;
   case 'play': return S.spPlay(cur, a[0], +a[1], a[2] || null);
   case 'end': if (!H || H.done) return false; if (cur.combat.dil && !H.dil) H.dil = cur.combat.dil[0]; H.done = true; return true;
   case 'unend': if (!H || !H.done || H.hp <= 0) return false; H.done = false; return true;
   case 'curse': if (!H || !cur.combat.dil || H.dil) return false; H.dil = cur.combat.dil[+a[1]]; return true;
   case 'scry': return S.spScryDone(cur, a[0], list(a[1]).map(Number));
   case 'potion': return S.spUsePotion(cur, a[0], +a[1]);
   case 'room': msg = S.spRoomAct(cur, a[0], a[1], ['card', 'relic'].includes(a[1]) ? a[2] : a[1] === 'opt' ? a[2] : +a[2]); return msg !== null;
   case 'advance': return S.spAdvance(cur, list(a[0]));
   // set-ups for the tests: no button does these
   case '!deck': cur.players[a[0]].deck = a.slice(1).map(card); return true;
   case '!relics': cur.players[a[0]].relics = a.slice(1); return true;
   case '!potions': cur.players[a[0]].potions = a.slice(1); return true;
   case '!hp': cur.players[a[0]].hp = +a[1]; cur.players[a[0]].maxHp = +a[2]; return true;
   case '!gold': cur.players[a[0]].gold = +a[1]; return true;
   case '!act': cur.act = +a[0]; cur.pos = { r: +a[1], i: 0 }; cur.bosses = list(a[2]); cur.seen = list(a[3]); return true;
   case '!fight': S.spStartCombat(cur, a[0]); return true;
   case '!spawn': S.spSpawn(cur, a[0], +a[1]); return true;
   case '!energy': H.en = +a[1]; return true;
   case '!gain': S.spG(cur, a[0]).res(a[1], +a[2]); return true;
   case '!hand': H.hand.push({ ...card(a[1]), k: ++cur.combat.kid }); return true;
   case '!status': unit(cur, a[0]).s[a[1]] = +a[2]; return true;
   case '!armor': unit(cur, a[0]).ar = +a[1]; return true;
   case '!life': unit(cur, a[0]).hp = +a[1]; return true;
   case '!buff': { const d = S.SP_CARDS[a[1].replace('$s', '')], f = a[1].includes('$s') ? d.sh : d; S.spG(cur, a[0]).pw(f.pw, 1, a[2] === '+' ? 1 : 0, a[2] === '+' ? f.v2 : f.v); return true; }
   case '!stance': S.spG(cur, a[0]).stance(a[1]); return true;
   case '!map': cur.map.nodes.forEach(n => { n.t = a[0]; if (a[0] === 'event') n.roll = 0.9; else delete n.roll; }); return true;
   case '!met': cur.evSeen = list(a[0]); return true;
   case '!event': cur.phase = 'event'; cur.ev = a[0]; cur.offer = {}; cur.done = {}; for (const id of S.spHeroes(cur)) cur.offer[id] = { cards: [], relics: [] }; return true;
   default: throw new Error('Unknown command ' + text);
  }
 })();
 return ok ? { st: S.spNorm(fb(next)), ok: 1, msg } : { st, ok: 0, msg: null };
}

class Game {
 constructor(name, seed) { this.name = name; this.seed = seed; dice = this.dice = new Dice(seed); this.st = { v: 6, phase: 'lobby', players: {} }; this.steps = []; }
 do(text) {
  dice = this.dice; let r; const before = dice.state;
  try { r = run(this.st, text); } catch (e) { e.message = `${this.name} step ${this.steps.length} "${text}": ${e.message}`; throw e; }
  if (!r.ok && String(before) !== String(dice.state)) throw new Error(`${this.name} step ${this.steps.length} "${text}": rolled dice for nothing`);
  this.st = r.st; this.steps.push(`${text}\t${r.ok}\t${fingerprint(this.text(r))}`); return !!r.ok;
 }
 text(r) { return stateText(S.spNorm(fb(this.st))) + '\nsaid ' + (r.msg ?? '-'); }
 get C() { return this.st.combat; }
 get text0() { return `== ${this.name} seed ${this.seed}\n${this.steps.join('\n')}\n`; }
}

// ---------- the players: they use their own dice, so they never disturb the game's ----------
const botDice = (seed) => { const d = new Dice(seed); return { n: (k) => Math.floor(d.next() * k), p: (x) => d.next() < x, one: (l) => l[Math.floor(d.next() * l.length)], mix: (l) => { const r = l.slice(); for (let i = r.length - 1; i > 0; i--) { const j = Math.floor(d.next() * (i + 1)); [r[i], r[j]] = [r[j], r[i]]; } return r; } }; };
const covered = { faces: new Set(), relics: new Set(), enemies: new Set(), potions: new Set(), events: new Set(), rooms: new Set(), phases: new Set() };
const CLASSES = Object.keys(S.SP_CLS), CARDS = Object.values(S.SP_CARDS), ENEMIES = Object.keys(S.SP_EN), SHARED = Object.keys(S.SP_REL).filter(r => !S.SP_REL[r].cls);
const faceKey = (H, c) => { const d = S.spEff(H, c); return c.c + (d.isSh ? '$s' : '') + (c.u ? '+' : ''); };

function targetFor(g, bot, id, c) {
 const H = g.C.ps[id], def = S.spEff(H, c);
 if (def.g === 'e') { const l = arr(g.C.en).filter(e => e.hp > 0); return l.length ? 'e:' + bot.one(l).uid : null; }
 if (def.g === 'a') return 'h:' + (H.vf ? id : bot.one(Object.values(g.C.ps).filter(h => h.hp > 0)).id);
 return '-';
}
function play(g, bot, id, c) { const t = targetFor(g, bot, id, c); if (!t) return false; const key = faceKey(g.C.ps[id], c), ok = g.do(`play ${id} ${c.k} ${t}`); if (ok) covered.faces.add(key); return ok; }
const finishScry = (g, bot, id) => { const H = g.C && g.C.ps[id]; if (H && arr(H.scry).length) g.do(`scry ${id} ${arr(H.scry).filter(() => bot.p(0.4)).map(c => c.k).join(',') || '-'}`); };
const inFight = (g) => g.st.phase === 'combat';

/** Everyone plays what they can, in a mixed order (co-op turns happen at the same time), then the enemies act. */
function fightRound(g, bot, here, extra) {
 for (const e of arr(g.C.en)) covered.enemies.add(e.id);
 let ids = Object.keys(g.C.ps).filter(id => here.includes(id)); const plays = {};
 for (const id of ids) if (g.C.dil && !g.C.ps[id].dil && bot.p(0.9)) g.do(`curse ${id} ${bot.n(2)}`);
 while (inFight(g)) {
  ids = Object.keys(g.C.ps).filter(id => here.includes(id) && g.C.ps[id].hp > 0 && !g.C.ps[id].done); if (!ids.length) break;
  const id = bot.one(ids); plays[id] = (plays[id] || 0) + 1; finishScry(g, bot, id); if (!inFight(g)) break;
  if (extra) { extra(id); if (!inFight(g)) break; }
  const pots = arr(g.st.players[id].potions); if (pots.length && bot.p(0.12)) { covered.potions.add(pots[0]); g.do(`potion ${id} 0`); if (!inFight(g)) break; }
  const H = g.C.ps[id], can = arr(H.hand).filter(c => !S.spWhyNot(g.st, id, c, S.spEff(H, c).g === 'a' ? H : arr(g.C.en).find(e => e.hp > 0)));
  if (can.length && plays[id] < 14 && bot.p(0.93)) { const best = can.filter(c => 'AS'.includes(S.spEff(H, c).t)); play(g, bot, id, bot.one(best.length && bot.p(0.6) ? best : can)); }
  else { if (H.hand.length && bot.p(0.05)) g.do(`play ${id} ${H.hand[0].k} ${targetFor(g, bot, id, H.hand[0])}`); g.do(`end ${id}`); if (bot.p(0.06) && g.C.ps[id].hp > 0) { g.do(`unend ${id}`); plays[id]--; } if (bot.p(0.05)) g.do(`advance ${here}`); if (pots.length && bot.p(0.05) && inFight(g)) g.do(`potion ${id} 0`); }
 }
 if (inFight(g)) g.do(`advance ${here}`);
}

/** Everything a hero may do in a room that is not a fight. */
function useRoom(g, bot, id) {
 const st = () => g.st, P = () => st().players[id], o = () => (st().offer || {})[id]; covered.phases.add(st().phase);
 if (o()) { if (arr(o().cards).length && bot.p(0.75)) g.do(`room ${id} card ${bot.one(o().cards)}`); if (arr(o().relics).length && bot.p(0.95)) g.do(`room ${id} relic ${bot.one(o().relics)}`); if (arr(o().relics).length && bot.p(0.1)) g.do(`room ${id} relic ${o().relics[0]}`); }
 if (st().phase === 'rest') { const i = P().deck.findIndex(c => !c.u); for (const what of bot.mix(['heal', 'upgrade'])) g.do(`room ${id} ${what} ${what === 'heal' ? 0 : Math.max(0, i)}`); }
 if (st().phase === 'event') { covered.events.add(st().ev); const ev = S.SP_EVENTS[st().ev]; for (const i of bot.mix(ev.o.map((_, k) => k)).slice(0, 2)) { covered.rooms.add(st().ev + i); g.do(`room ${id} opt ${i}${ev.o[i][3] === 'starter' && bot.p(0.8) ? ':' + bot.n(P().deck.length) : ''}`); } }
 if (st().phase === 'shop') for (let k = 0; k < 5; k++) { const what = bot.one(['buy-card', 'buy-card', 'buy-relic', 'buy-pot', 'remove']); g.do(`room ${id} ${what} ${bot.n({ 'buy-card': 15, 'buy-relic': 3, 'buy-pot': 4, remove: P().deck.length }[what])}`); }
 g.do(`room ${id} done`);
}

/** A whole run, from hero selection to victory or defeat. tough: more health, so the run sees every act. */
function fullRun(name, seed, classes, { tough = 0, away = 0, relics = 0, maxSteps = 6000, strong = false } = {}) {
 const g = new Game(name, seed), bot = botDice(seed ^ 0x5EED), ids = classes.map((_, i) => 'p' + (i + 1));
 ids.forEach((id, i) => g.do(`class ${id} ${classes[i]}`)); if (bot.p(0.5)) { g.do('class guest mage'); g.do('kick guest'); }
 g.do(`start ${ids}`);
 for (const id of ids) { if (tough) { const h = S.SP_CLS[g.st.players[id].cls].hp * tough; g.do(`!hp ${id} ${h} ${h}`); } if (relics) g.do(`!relics ${id} ${bot.mix(SHARED).slice(0, relics).join(' ')}`); }
 while (!['victory', 'defeat'].includes(g.st.phase) && g.steps.length < maxSteps) {
  const here = away && ids.length > 1 && bot.p(away) ? ids.filter(id => id !== bot.one(ids)) : ids, ph = g.st.phase; if (!here.length) continue;
  const inRoom = S.spHeroes(g.st).filter(id => here.includes(id)); covered.phases.add(ph);
  if (!inRoom.length) { g.do(`advance ${ids}`); if (g.st.phase === ph) { S.spHeroes(g.st).forEach(id => (ph === 'combat' ? g.do(`end ${id}`) : g.do(`room ${id} done`))); g.do(`advance ${ids}`); } continue; }
  if (ph === 'combat') { if (strong) for (const id of here) if (g.C.ps[id] && g.C.ps[id].hp > 0) g.do(`!energy ${id} 9`); fightRound(g, bot, here); }
  else if (ph === 'map') { if (strong) for (const id of inRoom) g.do(`!hp ${id} ${g.st.players[id].maxHp} ${g.st.players[id].maxHp}`); const ch = S.spChoices(g.st); for (const id of inRoom) if (bot.p(0.95)) g.do(`vote ${id} ${bot.p(0.03) ? 39 : bot.one(ch)}`); if (Object.keys(g.st.votes).length < inRoom.length) g.do('force'); if (!g.do(`advance ${here}`)) { inRoom.forEach(id => g.do(`vote ${id} ${ch[0]}`)); g.do(`advance ${here}`); } }
  else { for (const id of inRoom) if (!g.st.done[id]) useRoom(g, bot, id); if (bot.p(0.02) && ids.length < 6) { const id = 'late' + ids.length; if (g.do(`class ${id} ${bot.one(CLASSES)}`)) ids.push(id); } g.do(`advance ${here}`); }
 }
 covered.phases.add(g.st.phase); if (bot.p(0.3)) { g.do('new'); g.do(`start ${ids}`); }
 for (const id in g.st.players) arr(g.st.players[id].relics).forEach(r => covered.relics.add(r));
 return g;
}

const FOLLOW = { echoL: c => c.t === 'S' && c.s === 'nature', echoFF: c => c.t === 'S' && ['fire', 'frost'].includes(c.s), echoSh: c => c.t === 'S' && c.s === 'shadow', echoS: c => c.t === 'S', echoA: c => c.t === 'A', nA2: c => c.t === 'A', freeS: c => c.t === 'S' };
const ON_ENEMY = ['bleed', 'poison', 'burn', 'chill', 'weak', 'vuln', 'mark', 'pain', 'c_doom', 'c_leech', 'c_soul', 'str', 'stun', 'plates'], ON_HERO = ['str', 'focus', 'thorns', 'weak', 'vuln', 'poison', 'burn', 'regen', 'ward', 'gspirit', 'undying', 'immune', 'taunt', 'icebar', 'bleed'];
/** Changes the circumstances: a status here, some Armor there, a hero at the edge of death. */
function stir(g, bot, id) {
 const foes = arr(g.C.en).filter(e => e.hp > 0), H = g.C.ps[id];
 for (const e of foes) { if (bot.p(0.35)) g.do(`!status e:${e.uid} ${bot.one(ON_ENEMY)} ${1 + bot.n(5)}`); if (bot.p(0.15)) g.do(`!armor e:${e.uid} ${bot.n(16)}`); }
 if (bot.p(0.35)) g.do(`!status h:${id} ${bot.one(ON_HERO)} ${1 + bot.n(6)}`); if (bot.p(0.2)) g.do(`!armor h:${id} ${bot.n(90)}`);
 if (bot.p(0.3)) { const l = CARDS.filter(c => c.cls === g.st.players[id].cls).flatMap(c => [[c.id, c], [c.id + '$s', c.sh]]).filter(([, f]) => f && f.t === 'P'); g.do(`!buff ${id} ${bot.one(l)[0]} ${bot.p(0.5) ? '+' : '-'}`); }
 if (bot.p(0.05)) for (let i = 0; i < 6; i++) g.do(`!hand ${id} ${bot.one(CARDS.filter(c => c.cls === g.st.players[id].cls)).id}`);
 if (bot.p(0.08)) g.do(`!life h:${id} ${1 + bot.n(Math.floor(H.mx * 0.6))}`);
 if (['warrior', 'monk'].includes(g.st.players[id].cls) && bot.p(0.2)) g.do(`!stance ${id} ${bot.one(g.st.players[id].cls === 'monk' ? ['tiger', 'crane', 'serpent'] : ['defensive', 'battle', 'berserker'])}`);
 if (inFight(g) && bot.p(0.06)) for (const junk of [`play ${id} 9999 -`, `play ${id} ${(H.hand[0] || { k: 0 }).k} e:99`, `play ${id} ${(H.hand[0] || { k: 0 }).k} h:nobody`, `potion ${id} 9`, `scry ${id} -`, `curse ${id} 5`, `room ${id} card w_slam`, `vote ${id} 1`, 'force', `start ${id}`]) g.do(junk);
}

/** Deals, debts, empty relic pools and other corners of the rooms between fights. */
function corners(name, seed) {
 const g = new Game(name, seed), bot = botDice(seed ^ 0xC0), ids = ['p1', 'p2']; g.do('class p1 warrior'); g.do('class p2 dk'); g.do('start p1,p2');
 const room = (type) => { g.do(`!map ${type}`); const ch = S.spChoices(g.st); for (const id of ids) g.do(`vote ${id} ${ch[0]}`); g.do('advance p1,p2'); }, leave = () => { for (const id of ids) g.do(`room ${id} done`); g.do(`room p1 heal 0`); g.do('advance p1,p2'); };
 const deal = (ev, ...what) => { g.do(`!event ${ev}`); what.forEach((o, i) => o != null && g.do(`room ${ids[i]} opt ${o}`)); leave(); }, reset = () => g.do(`!act 1 -1 ${['cinder', 'plague', 'empress']} -`);
 for (let k = 0; k < 3; k++) {
  g.do('!gold p1 400'); g.do('!gold p2 90'); g.do(`!relics p1 ${SHARED.join(' ')}`); g.do(`!relics p2${k ? ' rx_ledger' : ''}`);
  deal('pawn', 1, 1); deal('smuggler', 0, 0); deal('smuggler', 0, 0); deal('broker', 1, 1); deal('alch', 0, 1);
  g.do('!deck p1 w_slam+ w_guard+ w_strike+ w_clap+'); deal('dealer', 2, 1); deal('fence', 0, 0); g.do('!relics p1'); deal('shark', k, k === 1 ? 0 : 1); g.do('!gold p2 300'); deal('shark', 2, k === 2 ? 2 : null); deal('money', 0, 1);
  reset(); g.do(`!hp p1 40 70`); if (k === 1) g.do('!gold p2 0'); for (const t of ['rest', 'rest', 'chest', 'shop', 'rest']) { room(t); for (const id of ids) if (g.st.phase === t && t !== 'rest') useRoom(g, bot, id); if (g.st.phase !== 'map') { g.do('room p1 heal 0'); g.do('room p1 upgrade 0'); leave(); } }
  reset(); g.do(`!met ${Object.keys(S.SP_EVENTS).slice(k ? 0 : 3)}`); g.do('!gold p1 500'); g.do('!gold p2 500'); room('event'); for (const id of ids) useRoom(g, bot, id); g.do('advance p1,p2');
  reset(); g.do(`!relics p1 ${SHARED.filter((_, i) => i > k - 1).join(' ')}`); g.do('!potions p1 p_heal p_heal p_heal'); g.do('!act 1 0 cinder,plague,empress -'); g.do('!fight elite'); for (const e of arr(g.C.en)) g.do(`!life e:${e.uid} 1`);
  g.do('!deck p2 d_strike'); g.do('!energy p1 9'); for (const e of arr(g.C.en)) { if (!inFight(g)) break; for (let i = 0; i < 4 && inFight(g) && arr(g.C.en).find(x => x.uid === e.uid && x.hp > 0); i++) { g.do('!hand p1 w_strike+'); g.do('!energy p1 9'); g.do(`play p1 ${g.C.ps.p1.hand.at(-1).k} e:${e.uid}`); } }
  if (g.st.phase === 'reward') { for (const id of ids) useRoom(g, bot, id); g.do('advance p1,p2'); } else { g.do('new'); g.do('start p1,p2'); }
  g.do('vote p1 77'); g.do('force'); g.do('advance p1,p2'); g.do('vote nobody 1'); g.do('advance -'); g.do('class p3 monk'); g.do('class p1 mage');
  g.do('!fight fight'); g.do('!hand p1 x_madness'); g.do(`!life h:p1 ${k + 1}`); if (k === 2) { g.do('!status h:p1 gspirit 5'); g.do('!spawn cinder 1'); g.do('!life h:p2 1'); for (const e of arr(g.C.en)) g.do(`!status e:${e.uid} stun 1`); } g.do('end p1'); g.do('end p2'); g.do('advance p1,p2'); g.do('new'); g.do('start p1,p2'); g.do('!fight fight'); g.do('class p4 rogue'); g.do('room p4 done'); g.do('!status h:p1 poison 300'); g.do('!status h:p1 gspirit 9'); g.do('!status h:p2 burn 500'); for (const id of ids.concat('p3')) g.do(`end ${id}`); g.do('unend p2'); g.do('end p2'); g.do('advance p1,p2,p3'); if (inFight(g)) { g.do('end p2'); g.do('unend p2'); g.do('end p1'); g.do('end p3'); g.do('!spawn cinder 1'); g.do('advance p1,p2,p3'); } g.do('new'); g.do('kick p3'); g.do('kick p4'); g.do('start p1,p2');
 }
 return g;
}

/** One fight per rare moment: last-breath saves, deaths from every cause, commanded demons, an empty deck. */
function moments(name, seed) {
 const g = new Game(name, seed), last = (id) => g.C.ps[id].hand.at(-1).k; let foe;
 const fight = (cls, kind = 'fight') => { g.do('new'); cls.forEach((c, i) => g.do(`class p${i + 1} ${c}`)); g.do(`start ${cls.map((_, i) => 'p' + (i + 1))}`); g.do('!act 1 0 cinder,plague,empress el_aknight,el_ravager,el_reaver,el_troll,el_hollow,el_dragonkin,el_horror,el_lich,el_gargoyle,el_briar'); g.do(`!fight ${kind}`); foe = 'e:' + g.C.en[0].uid; };
 const give = (id, c, t = '-') => { g.do(`!hand ${id} ${c}`); g.do(`!energy ${id} 9`); g.do(`play ${id} ${last(id)} ${t}`); }, round = (...ids) => { ids.forEach(id => g.do(`end ${id}`)); g.do(`advance ${ids}`); };
 for (const save of ['undying', 'gspirit', 'immune']) { fight(['warrior', 'barbarian']); for (const id of ['p1', 'p2']) { g.do(`!life h:${id} 2`); g.do(`!status h:${id} ${save} 3`); } round('p1', 'p2'); if (inFight(g)) round('p1', 'p2'); }
 fight(['barbarian']); give('p1', 'b_defiance'); g.do('!life h:p1 1'); round('p1'); fight(['dk']); give('p1', 'd_purgatory+'); g.do('!life h:p1 1'); round('p1');
 for (const c of ['wl_darkglare', 'wl_infernal', 'wl_imp', 'wl_plagueimp', 'wl_felburn', 'wl_hound']) { fight(['warlock']); g.do('!gain p1 souls 10'); give('p1', c, foe); if (inFight(g)) give('p1', 'wl_command', foe); if (inFight(g)) { g.do(`!status ${foe} c_doom 2`); give('p1', 'wl_command+', foe); } if (inFight(g)) { g.do('!buff p1 wl_fervor -'); give('p1', 'wl_tyrant'); round('p1'); } }
 fight(['mage']); for (const id of ['p1']) { g.do(`!deck ${id} m_scry0 m_bolt`); g.do('!fight fight'); give(id, 'm_scry0'); g.do(`scry ${id} ${g.C.ps[id].scry.map(c => c.k)}`); give(id, 'm_scry0+'); g.do(`end ${id}`); g.do(`scry ${id} -`); }
 fight(['mage']); give('p1', 'm_scry0'); g.do('!hand p1 x_dazed'); round('p1'); fight(['shaman']); for (const c of ['s_stormkeeper', 's_bolt', 's_primordial', 's_embers']) { g.do('!gain p1 maelstrom 10'); if (inFight(g)) give('p1', c, 's_stormkeeper'.includes(c) || c === 's_embers' ? '-' : foe); }
 fight(['spellblade']); for (let i = 0; i < 9; i++) g.do('!hand p1 sb_slash'); for (const c of ['sb_grandcant', 'sb_grandcant+', 'sb_cantripfeint']) { g.do('!gain p1 charges 10'); give('p1', c); } fight(['rogue']); for (let i = 0; i < 9; i++) g.do('!hand p1 r_stab'); give('p1', 'r_coat', foe);
 fight(['warrior', 'mage'], 'elite'); g.do('curse p1 0'); g.do('curse p2 1'); g.do('!life h:p1 3'); g.do('!armor h:p1 200'); g.do('!armor h:p2 200'); round('p1', 'p2'); if (inFight(g)) round('p1', 'p2');
 fight(['warrior', 'paladin'], 'boss'); for (const e of g.C.en) g.do(`!status e:${e.uid} stun 1`); g.do('!life h:p1 1'); g.do('!life h:p2 1'); round('p1', 'p2');
 return g;
}

/** Numbers exactly at a limit, and one below: prices, the potion belt, half health, the breath's threshold. */
function edges(name, seed) {
 const g = new Game(name, seed); g.do('class p1 warrior'); g.do('class p2 mage'); g.do('start p1,p2');
 const offers = { broker: [[2, 50]], pawn: [[1, 75]], money: [[0, 60], [1, 20]], dealer: [[0, 75], [2, 35]] };
 for (const [ev, l] of Object.entries(offers)) for (const [opt, price] of l) for (const gold of [price - 1, price]) { g.do(`!gold p1 ${gold}`); g.do(`!event ${ev}`); g.do(`room p1 opt ${opt}`); }
 for (const [relics, n] of [['', 2], ['', 3], ['rx_band', 3], ['rx_band', 4]]) { g.do(`!relics p1 ${relics}`); g.do(`!potions p1 ${Array(n).fill('p_heal').join(' ')}`); g.do('!event alch'); g.do('room p1 opt 0'); }
 g.do('!relics p1');
 for (const [act, boss] of [[1, 'sovereign'], [2, 'behemoth'], [1, 'dragonlord'], [3, 'dragonlord']]) for (const less of [1, 0]) {
  const l = ['cinder', 'plague', 'empress']; l[act - 1] = boss; for (const id of ['p1', 'p2']) g.do(`!hp ${id} 900 900`);
  g.do(`!act ${act} 9 ${l} -`); g.do('!fight boss'); const e = () => g.C.en.find(x => x.id === boss), key = 'e:' + e().uid;
  for (let round = 0; round < 5 && inFight(g); round++) {
   if (boss !== 'dragonlord' && round === 1) g.do(`!life ${key} ${Math.floor(e().mx / 2) + less}`);
   if (boss === 'dragonlord' && e().it.k === 'C') { g.do('!buff p1 w_warlord -'); while (inFight(g) && e().hp > 0 && (e().t.dmg || 0) < e().it.th - less * 7) { g.do('!hand p1 w_strike'); g.do('!energy p1 9'); g.do(`play p1 ${g.C.ps.p1.hand.at(-1).k} ${key}`); } }
   if (inFight(g)) { g.do('end p1'); g.do('end p2'); g.do('advance p1,p2'); }
  }
 }
 return g;
}

/** Fights set up to try every face of every card, plain and upgraded, with every relic, enemy and party size. */
const wanted = new Set(CARDS.flatMap(c => [c.id, c.id + '+', ...(c.sh ? [c.id + '$s', c.id + '$s+'] : [])]).filter(k => !S.SP_CARDS[k.replace(/\+$/, '').replace('$s', '')].un));
function gauntlet(name, seed, size, fights) {
 const g = new Game(name, seed), bot = botDice(seed ^ 0xF16), ids = Array.from({ length: size }, (_, i) => 'p' + (i + 1)), left = () => [...wanted].filter(k => !covered.faces.has(k));
 const need = {}; left().forEach(k => { const c = S.SP_CARDS[k.replace(/\+$/, '').replace('$s', '')].cls; need[c] = (need[c] || 0) + 1; });
 const order = CLASSES.slice().sort((a, b) => (need[b] || 0) - (need[a] || 0)); ids.forEach((id, i) => g.do(`class ${id} ${i < 3 ? order[i % order.length] : bot.one(CLASSES)}`)); g.do(`start ${ids}`);
 for (let f = 0; f < fights; f++) {
  const act = 1 + bot.n(3), kind = bot.one(['fight', 'fight', 'elite', 'boss']), elite = bot.one(S.SP_POOL.elite), boss = bot.one(S.SP_POOL.boss);
  for (const id of ids) {
   const cls = g.st.players[id].cls, pool = CARDS.filter(c => c.cls === cls), own = Object.keys(S.SP_REL).filter(r => S.SP_REL[r].cls === cls), rel = [...bot.mix(SHARED).slice(0, bot.n(7)), ...own.filter(() => bot.p(0.5))]; rel.forEach(r => covered.relics.add(r));
   g.do(`!deck ${id} ${bot.mix(pool).slice(0, 12 + bot.n(14)).map(c => c.id + (bot.p(0.5) ? '+' : '')).join(' ')}`);
   g.do(`!relics ${id} ${bot.mix(rel).join(' ')}`.trim()); g.do(`!potions ${id} ${bot.mix(Object.keys(S.SP_POT)).slice(0, bot.n(4)).join(' ')}`.trim()); const h = 70 + 90 * act + bot.n(120); g.do(`!hp ${id} ${h} ${h + bot.n(60)}`);
  }
  g.do(`!act ${act} ${bot.n(10)} ${[boss, boss, boss]} ${S.SP_POOL.elite.filter(e => e !== elite)}`); g.do(`!fight ${kind}`);
  if (bot.p(0.7)) { const lack = ENEMIES.filter(e => !covered.enemies.has(e)); g.do(`!spawn ${bot.one(lack.length ? lack : ENEMIES)} ${1 + bot.n(2)}`); }
  const extra = (id) => { // hand the hero a card nobody has tried yet, and what it takes to play it
   if (bot.p(0.5)) stir(g, bot, id); if (!inFight(g)) return;
   const waiting = Object.keys(FOLLOW).find(k => g.C.ps[id].t[k]); // a one-shot bonus is waiting: give it a card it applies to
   if (waiting && g.C.ps[id].hp > 0 && !g.C.ps[id].done && bot.p(0.7)) { const l = CARDS.filter(c => c.cls === g.st.players[id].cls && !c.rc && !c.ok && FOLLOW[waiting](c)); if (l.length) { finishScry(g, bot, id); g.do(`!hand ${id} ${bot.one(l).id}`); g.do(`!energy ${id} 6`); play(g, bot, id, arr(g.C.ps[id].hand).at(-1)); } return; }
   if (!bot.p(0.75)) return; const H = g.C.ps[id], cls = g.st.players[id].cls, todo = left().filter(k => { const c = S.SP_CARDS[k.replace(/\+$/, '').replace('$s', '')]; return c.cls === cls || (c.cls === 'neutral' && bot.p(0.2)); });
   if (!todo.length || arr(H.hand).length >= 14) return; let pick = bot.one(todo); const dark = pick.includes('$s'); pick = pick.replace('$s', '');
   if (cls === 'cleric' && dark !== !!H.vf && S.SP_CARDS[pick.replace('+', '')].cls === cls) { if (dark) g.do(`!gain ${id} insanity 10`); else return; }
   if (!inFight(g)) return; g.do(`!hand ${id} ${pick}`); g.do(`!energy ${id} 6`); for (const r of [S.SP_CLS[cls].res].flat()) if (r !== 'insanity') g.do(`!gain ${id} ${r} 5`); if (!inFight(g)) return;
   finishScry(g, bot, id); if (inFight(g) && g.C.ps[id].hp > 0 && !g.C.ps[id].done) play(g, bot, id, arr(g.C.ps[id].hand).at(-1));
  };
  for (let r = 0; r < 12 && inFight(g); r++) fightRound(g, bot, ids, extra);
  if (inFight(g) || ['defeat', 'victory'].includes(g.st.phase)) { g.do('new'); g.do(`start ${ids}`); }
  else { for (const id of ids) useRoom(g, bot, id); g.do(`advance ${ids}`); }
  if (bot.p(0.4) && g.st.phase === 'map') { const ev = bot.one(Object.keys(S.SP_EVENTS)); for (const id of ids) g.do(`!gold ${id} ${bot.n(160)}`); g.do(`!event ${ev}`); for (const id of ids) useRoom(g, bot, id); g.do(`advance ${ids}`); }
 }
 return g;
}

// ---------- the numbers of every table, straight from the source ----------
function catalogLines() {
 const o = [], face = (id, d) => `card ${id};${d.n};${d.c};${d.cu ?? -1};${d.t}${d.g};${d.s};${d.r};${L(d.v)};${L(d.v2)};${d.rc ? Object.keys(d.rc).map(k => k + d.rc[k]).join('+') : ''};${['echo', 'ret', 'inn', 'x', 'xu', 'tok', 'eth', 'hl', 'stay', 'keepDisc', 'un', 'kn'].filter(k => d[k]).join('+')};${d.flow || 0};${d.endDmg || 0};${d.pw ?? ''};${d.ok ? 'ok' : ''};${d.okWhy ?? ''};${L(S.spDmgIdx(d))};${d.d};${d.du ?? ''}`;
 for (const c of CARDS) { o.push(face(`${c.cls}/${c.id}`, c)); if (c.sh) o.push(face(`${c.cls}/${c.id}$s`, c.sh)); }
 for (const [k, c] of Object.entries(S.SP_CLS)) o.push(`class ${k};${c.n};${c.hp};${c.pas};${[c.res].flat()};${c.deck};${c.role}`);
 for (const [k, r] of Object.entries(S.SP_RES)) o.push(`resource ${k};${r.n};${r.one ?? r.n};${r.cap};${b01(r.rune)}`);
 for (const [k, s] of Object.entries(S.SP_STATUS)) o.push(`status ${k};${s.join(';')}`);
 for (const [k, s] of Object.entries(S.SP_DIL)) o.push(`curse ${k};${s.join(';')}`);
 for (const [k, s] of Object.entries(S.SP_STANCE)) o.push(`stance ${k};${s.n};${s.d};${s.atk || 0};${s.crit || 0}`);
 for (const [t, l] of [['totem', S.SP_TOTEM], ['demon', S.SP_PET]]) for (const [k, s] of Object.entries(l)) o.push(`${t} ${k};${s.n};${s.d([7, 1, 3])}`);
 for (const [k, p] of Object.entries(S.SP_PW)) o.push(`power ${k};${p.n};${p.mx || 0};${Object.keys(p).filter(x => typeof p[x] === 'function').length};${p.d}`);
 for (const [k, r] of Object.entries(S.SP_REL)) o.push(`relic ${k};${r.n};${r.cls ?? ''};${r.tier || 0};${Object.keys(r).filter(x => typeof r[x] === 'function' && x !== 'win').length};${b01(r.win)};${r.d}`);
 for (const [k, p] of Object.entries(S.SP_POT)) o.push(`potion ${k};${p.n};${p.d}`);
 for (const [k, e] of Object.entries(S.SP_EN)) o.push(`enemy ${k};${e.n};${e.a};${e.hp};${b01(e.big)}${b01(e.elite)}${b01(e.boss)};${e.pat.map(m => m.join(',')).join(' ')};${mech(e.m)};${e.tip ?? ''}`);
 for (const [k, e] of Object.entries(S.SP_EVENTS)) o.push(`event ${k};${e.n};${e.a};${e.t};${e.o.map(x => x[0] + (x[3] ? '*' : '')).join('|')}`);
 for (const [k, l] of Object.entries(S.SP_POOL)) o.push(`pool ${k};${l}`);
 o.push('scale ' + ['cardHp', 'cardDm', 'fightDm', 'fightHp', 'bossDm', 'addHp', 'fightTeam', 'bossTeam', 'teamHp'].map(k => bits(S.SP_SCALE[k])).join(',') + ';' + S.SP_SCALE.late.map(bits));
 return o.join('\n') + '\n';
}
const mech = (m = {}) => Object.keys(m).sort(cmp).map(k => k + '=' + (k === 'wu' ? [m.wu.t, m.wu.arm, m.wu.str, m.wu.hp ?? 0] : m[k])).join(' ');

const classesFrom = (i, n) => Array.from({ length: n }, (_, k) => CLASSES[(i + k * 3) % CLASSES.length]);
const PARTS = {
 golden_runs: () => [...CLASSES.map((c, i) => fullRun(`run ${c}`, 1000 + i, [c], { tough: [0, 6, 40][i % 3], relics: i % 4, strong: i % 3 === 2 })),
  ...Array.from({ length: 9 }, (_, i) => fullRun(`party of ${2 + (i % 5)} (${i + 1})`, 2000 + i, classesFrom(i, 2 + (i % 5)), { tough: [1, 7, 30][i % 3], away: 0.12, relics: i % 4, maxSteps: 5000, strong: i % 3 === 2 }))],
};
for (let k = 1; k <= 4; k++) PARTS['golden_fights_' + k] = () => { // each set tries every face at least once, in other circumstances
 const l = k === 1 ? [corners('corners 1', 777), corners('corners 2', 778), moments('moments 1', 881), moments('moments 2', 882), moments('moments 3', 883), edges('edges 1', 991), edges('edges 2', 992), edges('edges 3', 993), edges('edges 4', 994)] : []; let i = 0;
 do l.push(gauntlet(`gauntlet ${k}-${++i}`, k * 5000 + i, 1 + (i % 9), i % 9 > 4 ? 2 : 4)); while (i < 60 && ([...wanted].some(f => !covered.faces.has(f)) || ENEMIES.some(e => !covered.enemies.has(e))));
 return l;
};

/** Lists the parts of the original rules (from the card effects to the end of the room rules) that no recording ran. */
function reportUnrun(maps) {
 const body = S.body, from = body.indexOf('const SP_STANCE'), to = body.indexOf('// ---------- Spire screen'), ran = (i) => maps.some(m => m[i]); let shown = 0, all = 0;
 for (let i = from; i < to; i++) {
  if (ran(i)) { if (body[i] !== '\n') all++; continue; }
  let j = i; while (j < to && !ran(j)) j++;
  const t = body.slice(i, j).trim(); if (t.length > 2 && !/^(\|\| *(0|1|3|''|\[.*\]|\{.*\}|null)|: (0|null)|\(v\) => `.*|\(\) => (1|\{\}))$/.test(t)) { shown++; console.log(`never run, line ${S.sourceText.slice(0, S.sourceText.indexOf(body.slice(i, j + 30))).split('\n').length}: ${t.replace(/\s+/g, ' ').slice(0, 170)}`); }
  i = j;
 }
 console.log(`${shown} parts of the original rules were never run`);
}

if (process.argv[2] === 'show') {
 const [, , , file, name, step] = process.argv, text = fs.readFileSync(path.join(OUT, file), 'utf8'), part = text.split('== ').find(p => p.startsWith(name + ' seed ')), lines = part.trimEnd().split('\n'), g = new Game(name, +lines[0].split(' seed ')[1]); let last;
 for (let i = 1; i <= +step + 1; i++) { const cmd = lines[i].split('\t')[0]; dice = g.dice; last = run(g.st, cmd); g.st = last.st; }
 console.log(g.text(last));
} else if (!process.argv[2] || process.argv[2] === 'coverage') { // each part has its own dice and state, so they run side by side
 fs.mkdirSync(OUT, { recursive: true });
 const tmp = process.argv[2] === 'coverage' ? fs.mkdtempSync(path.join(os.tmpdir(), 'spire-golden-')) : null; if (tmp) process.env.SPIRE_RAN = tmp;
 const codes = await Promise.all([...Object.keys(PARTS), 'tables'].map(p => new Promise(done => spawn(process.execPath, [fileURLToPath(import.meta.url), p], { stdio: 'inherit' }).on('exit', done))));
 if (tmp) reportUnrun(fs.readdirSync(tmp).map(f => fs.readFileSync(path.join(tmp, f))));
 if (tmp) fs.rmSync(tmp, { recursive: true });
 process.exit(Math.max(...codes));
} else if (process.argv[2] === 'tables') {
 fs.writeFileSync(path.join(OUT, 'catalog.txt'), catalogLines());
 const rng = [0, 1, 42, 0xFFFFFFFF].map(seed => { const d = new Dice(seed); return `${seed} ${Array.from({ length: 8 }, () => bits(d.next())).join(' ')} ${d.state.map(x => x >>> 0)}`; }); fs.writeFileSync(path.join(OUT, 'dice.txt'), rng.join('\n') + '\n');
} else {
 const file = process.argv[2], l = PARTS[file](), steps = l.reduce((n, g) => n + g.steps.length, 0), missing = [...wanted].filter(k => !covered.faces.has(k));
 fs.writeFileSync(path.join(OUT, file + '.txt'), l.map(g => g.text0).join(''));
 if (process.env.SPIRE_RAN) fs.writeFileSync(path.join(process.env.SPIRE_RAN, file), ranMap());
 console.log(`${file}: ${l.length} scenarios, ${steps} steps; faces ${wanted.size - missing.length}/${wanted.size}; relics ${covered.relics.size}/${Object.keys(S.SP_REL).length}; enemies ${covered.enemies.size}/${ENEMIES.length}; potions ${covered.potions.size}/${Object.keys(S.SP_POT).length}; event options ${covered.rooms.size}; phases ${[...covered.phases]}`);
 if (file.startsWith('golden_fights')) { if (missing.length) console.log('Not played: ' + missing.join(' ')); const e = ENEMIES.filter(x => !covered.enemies.has(x)); if (e.length) console.log('Not met: ' + e); }
}
