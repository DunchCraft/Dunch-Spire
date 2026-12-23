// Turns the effect functions in spire.js into C#. It knows only the vocabulary those functions use, tracks the type of
// every value, and throws on anything it does not recognise: an effect is translated exactly or not at all.

const HERO = { hp: ['Hp', 'int'], mx: ['MaxHp', 'int'], ar: ['Armor', 'int'], en: ['Energy', 'int'], enNext: ['EnergyNext', 'int'], s: ['Status', 'counter'], r: ['Res', 'counter'], b: ['Buffs', 'counter'], bu: ['BuffUp', 'counter'],
 bv: ['BuffValues', 'buffvalues'], c: ['Fight', 'counter'], t: ['Turn', 'turn'], st: ['Stance', 'str'], vf: ['Voidform', 'bool'], sf: ['ShadowForm', 'bool'], tot: ['Totems', 'list:summon'], pets: ['Demons', 'list:summon'],
 id: ['Id', 'str'], wb: ['WardedBy', 'str'], done: ['Done', 'bool'] };
const UNIT = { hp: HERO.hp, mx: HERO.mx, ar: HERO.ar, s: HERO.s, uid: ['IsEnemy', 'bool'] };
const MEMBERS = {
 toolkit: { H: ['H', 'hero'], P: ['P', 'player'], C: ['C', 'combat'], card: ['Card', 'face'], cx: ['Cx', 'cx'] },
 hero: HERO, unit: UNIT,
 enemy: { ...UNIT, doomB: ['DoomBonus', 'int'], actT: ['ActedOnTurn', 'int'] },
 player: { gold: ['Gold', 'int'], hp: ['Hp', 'int'], maxHp: ['MaxHp', 'int'] },
 combat: { turn: ['Turn', 'int'], wasAtk: ['WasAttacked', 'bool'] },
 face: { t: ['Type', 'cardtype'], g: ['Target', 'target'], s: ['Subtype', 'str'], hl: ['HealsOrShields', 'bool'], flow: ['Flow', 'int'], isSh: ['IsShadow', 'bool'], rc: ['ResourceCost', 'rc'] },
 cx: { alt: ['Alternates', 'bool'], crit: ['Crit', 'bool'], up: ['Upgraded', 'bool'], T: ['Target', 'unit'], paid: ['Paid', 'counter'], hits: ['Hits', 'list:enemy'] },
 turn: { lastT: ['LastType', 'cardtype'], seq: ['Sequence', 'str'], sub: ['Subtypes', 'set'], nA2: ['NextAttacks', 'nextattacks'] },
 inst: { x: ['CostDelta', 'int'], u: ['Upgraded', 'bool'], c: ['Id', 'cardid'] },
 summon: { t: ['Turns', 'int'], id: ['Id', 'str'], v: ['V', 'ints'] },
 check: { H: ['H', 'hero'], P: ['P', 'player'], v: ['V', 'ints'] },
};
const CARDTYPE = { A: 'CardType.Attack', S: 'CardType.Spell', K: 'CardType.Skill', P: 'CardType.Buff' };
const TARGET = { a: 'CardTarget.Ally', e: 'CardTarget.Enemy', '': 'CardTarget.None' };

// toolkit method -> [C# name, argument types, result type, names for options passed as an object]
const EXACT = { exact: 'exact' };
const METHODS = {
 hit: ['Hit', ['enemy', 'num', 'opts'], 'int'], raw: ['Raw', ['unit', 'int'], 'int'], rawR: ['RawRandom', ['int'], 'int'], all: ['HitAll', ['num', 'opts'], 'void'], rnd: ['HitRandom', ['num', 'int', 'opts'], 'void'],
 multi: ['Multi', ['enemy', 'num', 'int', 'opts'], 'void'], self: ['HurtSelf', ['int'], 'int'], arm: ['Armor', ['int', 'hero', 'bool'], 'void'], heal: ['Heal', ['hero', 'int', 'bool'], 'int'],
 ap: ['Apply', ['unit', 'str', 'int', EXACT], 'void'], apR: ['ApplyRandom', ['str', 'int', EXACT], 'void'], apAll: ['ApplyAll', ['str', 'int', EXACT], 'void'], stun: ['Stun', ['enemy', 'int'], 'void'],
 strip: ['Strip', ['unit'], 'void'], cleanse: ['Cleanse', ['unit'], 'void'], mark: ['Mark', ['enemy', 'int'], 'void'], dotNow: ['DotNow', ['enemy', 'str'], 'void'], ward: ['Ward', ['hero', 'int'], 'void'], intercept: ['Intercept', ['hero'], 'void'],
 critT: ['CritThisTurn', ['int'], 'void'], en: ['Energy', ['int'], 'void'], draw: ['Draw', ['int', 'hero'], 'list:inst'], add: ['AddCards', ['str', 'int', { free: 'free', temp: 'temp', up: 'up' }], 'void'], cantrip: ['Cantrip', ['int', 'bool', 'bool'], 'void'],
 res: ['Gain', ['str', 'int'], 'void'], scry: ['Scry', ['int'], 'void'], stance: ['EnterStance', ['str'], 'void'], voidExit: ['ExitVoidform', ['bool'], 'void'], demon: ['SummonDemon', ['str', 'int', 'ints', 'int'], 'void'],
 demonAct: ['DemonActs', ['summon', 'enemy', 'int'], 'void'], pulseTotems: ['PulseTotems', [], 'void'], tickTotems: ['TickTotems', [], 'void'], tickDemons: ['TickDemons', [], 'void'], sac: ['Sacrifice', [], 'summon'],
 pick: ['Pick', ['enemy'], 'enemy'], low: ['MostWounded', [], 'hero'], lows: ['Wounded', ['int'], 'list:hero'], E: ['Enemies', [], 'list:enemy'], A: ['Allies', [], 'list:hero'], chance: ['Chance', ['num'], 'bool'],
 fx: ['Fx', ['unit', 'str', 'str'], 'void'],
};
const CYCLE = (a) => `EffectHelpers.${a}`;
// helper functions of spire.js -> [argument types, result type, C#]
const HELPERS = {
 spPrSpell: [['toolkit', 'face', 'str'], 'bool', (G, c, side) => `EffectHelpers.IsSpell(${c}, shadow: ${side === '"shadow"'})`],
 spCycle: [['toolkit'], 'void', G => `${CYCLE('CycleStance')}(${G})`], spMarked: [['enemy'], 'bool', T => `(${T}.Status["mark"] > 0)`], spCursed: [['enemy'], 'bool', T => `EffectHelpers.IsCursed(${T})`],
 spCurseN: [['enemy'], 'int', T => `EffectHelpers.CurseCount(${T})`], spPets: [['hero'], 'list:summon', H => `${H}.Demons.ToList()`], spCap: [['hero', 'str'], 'int', (H, k) => `CombatRules.ResourceCap(${H}, ${k})`],
 spPaidRb: [['toolkit'], 'bool', G => `(${G}.Cx.Paid["rb"] != 0)`], spPaidCh: [['toolkit'], 'int', G => `${G}.Cx.Paid["charges"]`], spRndRune: [['toolkit', 'bool'], 'void', (G, f = 'false') => `EffectHelpers.RandomRune(${G}, fewest: ${f})`],
 spStanceAdd: [['hero'], 'int', H => `CombatRules.StanceBonus(${H})`], spInStance: [['hero', 'str'], 'bool', (H, k) => `${H}.InStance(${k})`], spHas: [['player', 'str'], 'bool', (P, r) => `${P}.Has(${r})`],
 spMainRes: [['hero', 'player'], 'str', (H, P) => `CombatRules.MainResource(${H}, ${P})`], spAimsAt: [['combat', 'enemy', 'hero'], 'bool', (C, E, H) => `CombatRules.AimsAt(${E}, ${H})`], spDebuffN: [['enemy'], 'int', T => `EffectHelpers.DebuffCount(${T})`],
 spTotB: [['toolkit'], 'int', G => `EffectHelpers.TotemDamageBonus(${G})`], spTotH: [['toolkit'], 'int', G => `EffectHelpers.TotemHealBonus(${G})`],
};

export const str = (s) => '"' + String(s).replace(/\\/g, '\\\\').replace(/"/g, '\\"').replace(/\n/g, '\\n') + '"';

export function makeTranspiler(src) {
 const text = (n) => src.slice(n.start, n.end);
 const fail = (n, why) => { throw new Error(`Cannot translate (${why}): ${text(n)}`); };
 const paren = (c) => (/^[\w.]+(\[[^\]]*\]|\([^()]*\))?$/.test(c) || /^\(.*\)$/.test(c) && balanced(c.slice(1, -1)) ? c : `(${c})`);
 function balanced(c) { let d = 0; for (const ch of c) { if (ch === '(') d++; if (ch === ')' && --d < 0) return false; } return d === 0; }

 // a value used as a condition
 function truthy({ c, t }, node) {
  if (t === 'bool') return c;
  if (t === 'int' || t === 'num') return `${paren(c)} != 0`;
  if (t === 'set' || t === 'counter') return 'true'; // always there in C#
  if (t === 'cardtype') return `${c} != CardType.None`;
  if (t === 'str') return `!string.IsNullOrEmpty(${c})`;
  if (['enemy', 'hero', 'unit', 'face', 'rc', 'summon', 'nextattacks', 'inst', 'player'].includes(t) || t.startsWith('list:')) return `${c} != null`;
  fail(node, 'no truth value for ' + t);
 }
 // joins conditions, dropping tests that are always true in C#; op is the loosest operator left in the text, so brackets stay where they matter
 function logic(n, env) {
  if (n.type === 'LogicalExpression' && n.operator !== '??') {
   const op = n.operator, l = logic(n.left, env), r = logic(n.right, env);
   if (op === '&&') { if (l.c === 'true') return r; if (r.c === 'true') return l; }
   const w = (x) => (x.op && x.op !== op ? `(${x.c})` : x.c);
   return { c: `${w(l)} ${op} ${w(r)}`, op };
  }
  if (n.type === 'UnaryExpression' && n.operator === '!') { const a = n.argument; return a.type === 'UnaryExpression' && a.operator === '!' ? logic(a.argument, env) : { c: not(a, env) }; }
  return { c: truthy(expr(n, env), n) };
 }
 const cond = (n, env) => logic(n, env).c;
 const not = (n, env) => {
  if (n.type === 'UnaryExpression' && n.operator === '!') return cond(n.argument, env);
  if (n.type === 'LogicalExpression') return `!(${cond(n, env)})`;
  const e = expr(n, env);
  if (e.t === 'int') return `${paren(e.c)} == 0`;
  if (e.t === 'bool') return `!${paren(e.c)}`;
  const y = truthy(e, n); return y.endsWith(' != null') ? y.replace(/ != null$/, ' == null') : `!(${y})`;
 };

 function member(n, env) {
  const p = n.property, curses = /^\['c_doom', 'c_leech', 'c_soul'\]\.filter\(k => (\w+)\.s\[k\] > 0\)\.length$/.exec(text(n));
  if (curses && env[curses[1]] === 'enemy') return { c: `EffectHelpers.CurseCount(${curses[1]})`, t: 'int' };
  // SP_RES[k].rune, SP_CARDS[c.c].t, (G.H.bv.x || [3])[0]
  if (n.computed && n.object.type === 'Identifier' && n.object.name === 'SP_CARDS') { const k = expr(p, env); if (k.t !== 'cardid') fail(n, 'card id'); return { c: k.c.replace(/\.Id$/, '.Def.Face'), t: 'face' }; }
  if (n.object.type === 'MemberExpression' && text(n.object).startsWith('SP_RES[') && p.name === 'rune') return { c: `SpireCatalog.Resources[${expr(n.object.property, env).c}].IsRune`, t: 'bool' };
  const o = expr(n.object, env);
  if (n.computed) {
   const k = expr(p, env);
   if (o.t === 'ints') return { c: `${o.c}[${k.c}]`, t: 'int' };
   if (o.t === 'counter') return { c: `${o.c}[${k.c}]`, t: 'int' };
   if (o.t.startsWith('list:')) return { c: `${o.c}[${k.c}]`, t: o.t.slice(5) };
   fail(n, 'index into ' + o.t);
  }
  const name = p.name;
  if (name === 'length') { if (o.t.startsWith('list:')) return { c: `${o.c}.Count`, t: 'int' }; fail(n, 'length of ' + o.t); }
  if (o.t === 'counter') return { c: `${o.c}[${str(name)}]`, t: 'int' };
  if (o.t === 'buffvalues') return { c: name, t: 'buffvalue', of: o.c };
  if (o.t === 'rc') return { c: `${o.c.replace(/\.ResourceCost$/, '')}.ResourceCostOf(${str(name)})`, t: 'int' };
  if (o.t === 'set') return { c: `${o.c}.Contains(${str(name)})`, t: 'bool' };
  const m = (MEMBERS[o.t] || {})[name];
  if (m) return { c: `${o.c}.${m[0]}`, t: m[1] };
  if (o.t === 'turn' || o.t === 'cx') return { c: `${o.c}[${str(name)}]`, t: 'int' };
  fail(n, `${o.t} has no ${name}`);
 }

 function opts(n, env) { // options of a hit
  if (n.type === 'ObjectExpression') {
   if (!n.properties.length) return 'default';
   const map = { crit: ['Crit', 'int'], gcrit: ['SureCrit', 'flag'], aoe: ['Aoe', 'flag'], pierce: ['Pierce', 'flag'], proc: ['Proc', 'flag'] };
   return 'new HitOpts { ' + n.properties.map(p => { const m = map[p.key.name] || fail(p, 'hit option'); return `${m[0]} = ${m[1] === 'flag' ? cond(p.value, env).replace(/^1 != 0$/, 'true') : expr(p.value, env).c}`; }).join(', ') + ' }';
  }
  if (n.type === 'ConditionalExpression') { const a = opts(n.consequent, env), b = opts(n.alternate, env); return `${cond(n.test, env)} ? ${a} : ${b}`; }
  if (n.type === 'CallExpression' && text(n.callee) === 'Object.assign') return `HitOpts.Merge(${n.arguments.map(a => opts(a, env)).join(', ')})`;
  const e = expr(n, env); if (e.t !== 'opts') fail(n, 'hit options'); return e.c;
 }

 function convert(e, want, node) {
  if (want === e.t || want === 'num' && e.t === 'int') return e.c;
  if (e.c === 'null') return 'null';
  if (want === 'unit' && ['enemy', 'hero'].includes(e.t)) return e.c;
  if (want === 'enemy' && e.t === 'unit') return `(EnemyInstance)${e.c}`;
  if (want === 'bool' && e.t === 'int') return e.c === '1' ? 'true' : e.c === '0' ? 'false' : truthy(e, node);
  if (want === 'str' && e.t === 'cardid') return e.c;
  if (want === 'int' && e.t === 'bool') return `(${e.c} ? 1 : 0)`;
  fail(node, `${e.t} where ${want} is needed`);
 }

 function args(list, types, env) {
  return list.map((a, i) => {
   const want = types[i]; if (want === undefined) fail(a, 'extra argument');
   if (want === 'opts') return opts(a, env);
   if (typeof want === 'object') { if (a.type !== 'ObjectExpression') fail(a, 'options'); return a.properties.map(p => `${want[p.key.name] || fail(p, 'option')}: ${convert(expr(p.value, env), 'bool', p)}`).join(', '); }
   if (want === 'ints') { if (a.type !== 'ArrayExpression') return convert(expr(a, env), 'ints', a); return `new[] { ${a.elements.map(x => convert(expr(x, env), 'int', x)).join(', ')} }`; }
   return convert(expr(a, env), want, a);
  });
 }

 function call(n, env) {
  const f = n.callee, all = text(n);
  if (all.startsWith('SP_DEBUFFS.includes(')) return { c: `EffectHelpers.IsDebuff(${expr(n.arguments[0], env).c})`, t: 'bool' };
  const roll = /^Math\.floor\(Math\.random\(\) \* (\d+)\)$/.exec(all); if (roll) return { c: `G.Roll(${roll[1]})`, t: 'int' };
  if (f.type === 'Identifier') {
   if (f.name === 'spShuffle') { const l = expr(n.arguments[0], env); return { c: `G.Shuffle(${l.c})`, t: l.t }; }
   if (f.name === 'spFx') return { c: `G.Fx(${args(n.arguments.slice(1), ['unit', 'str', 'str'], env).join(', ')})`, t: 'void' };
   if (f.name === 'asArr') return expr(n.arguments[0], env);
   const h = HELPERS[f.name] || fail(n, 'helper'); return { c: h[2](...args(n.arguments, h[0], env)), t: h[1] };
  }
  const name = f.property.name, on = text(f.object);
  if (on === 'Math') {
   const a = n.arguments.map(x => expr(x, env)), t = a.every(x => x.t === 'int') ? 'int' : 'num';
   if (name === 'min' || name === 'max') return { c: `Math.${name === 'min' ? 'Min' : 'Max'}(${a.map(x => x.c).join(', ')})`, t };
   if (name === 'floor') { if (t === 'int') return a[0]; return { c: `JsMath.Floor(${a[0].c})`, t: 'int' }; }
   if (name === 'round') return { c: `JsMath.Round(${a[0].c})`, t: 'int' };
   fail(n, 'Math.' + name);
  }
  const o = expr(f.object, env);
  if (o.t === 'toolkit') {
   if (name === 'fire') { if (text(n.arguments[0]) !== "'cstrike'") fail(n, 'fire'); return { c: 'G.Fire(HookEvent.ComboStrike)', t: 'int' }; }
   if (name === 'spend') { const all = text(n.arguments[1]) === "'all'"; return { c: all ? `G.SpendAll(${expr(n.arguments[0], env).c})` : `G.Spend(${args(n.arguments, ['str', 'int'], env).join(', ')})`, t: 'int' }; }
   if (name === 'bleedNow') return { c: `G.DotNow(${args(n.arguments, ['enemy'], env)[0]}, "bleed")`, t: 'void' };
   if (name === 'hitR') return { c: `G.HitRandom(${args(n.arguments, ['num'], env)[0]})`, t: 'void' };
   if (name === 'totem') { const [k, t, v] = n.arguments; return { c: `G.SummonTotem(${[...args([k, t], ['str', 'int'], env), ...v.elements.map(x => expr(x, env).c)].join(', ')})`, t: 'void' }; }
   const m = METHODS[name] || fail(n, 'toolkit method'); return { c: `${o.c}.${m[0]}(${args(n.arguments, m[1], env).join(', ')})`, t: m[2] };
  }
  if (o.t.startsWith('list:')) {
   const el = o.t.slice(5), lam = () => { const a = n.arguments[0], p = a.params[0].name; return `${p} => ${cond(a.body, { ...env, [p]: el })}`; };
   if (name === 'some') return { c: n.arguments[0].type === 'Identifier' ? `${o.c}.Exists(${{ spCursed: 'EffectHelpers.IsCursed' }[n.arguments[0].name] || fail(n, 'predicate')})` : `${o.c}.Exists(${lam()})`, t: 'bool' };
   if (name === 'filter') return { c: `${o.c}.FindAll(${lam()})`, t: o.t };
   if (name === 'slice' && text(n.arguments[0]) === '0') return { c: `${o.c}.Take(${expr(n.arguments[1], env).c}).ToList()`, t: o.t };
  }
  if (o.t === 'str' && name === 'slice' && text(n.arguments[0]) === '-3') return { c: `EffectHelpers.Last3(${o.c})`, t: 'str' };
  fail(n, `${name} on ${o.t}`);
 }

 function expr(n, env) {
  switch (n.type) {
   case 'Literal': return typeof n.value === 'number' ? { c: String(n.value), t: Number.isInteger(n.value) ? 'int' : 'num' } : typeof n.value === 'string' ? { c: str(n.value), t: 'str' } : typeof n.value === 'boolean' ? { c: String(n.value), t: 'bool' } : n.value === null ? { c: 'null', t: 'null' } : fail(n, 'literal');
   case 'Identifier': return env[n.name] ? { c: n.name, t: env[n.name] } : fail(n, 'unknown name');
   case 'MemberExpression': return member(n, env);
   case 'CallExpression': return call(n, env);
   case 'UnaryExpression':
    if (n.operator === '!') return { c: not(n.argument, env), t: 'bool' };
    if (n.operator === '-') { const e = expr(n.argument, env); return { c: `-${paren(e.c)}`, t: e.t }; }
    return fail(n, 'unary');
   case 'ConditionalExpression': {
    if (n.consequent.type === 'ArrayExpression' && n.consequent.elements.length === 1) { // [T], or everyone
     const one = expr(n.consequent.elements[0], env), many = expr(n.alternate, env); if (one.t !== 'enemy' || many.t !== 'list:enemy') fail(n, 'list');
     return { c: `(${cond(n.test, env)} ? new List<EnemyInstance> { ${one.c} } : ${many.c})`, t: many.t };
    }
    const a = expr(n.consequent, env), b = expr(n.alternate, env), t = a.t === b.t ? a.t : ['unit', 'enemy'].includes(a.t) && ['unit', 'enemy'].includes(b.t) ? 'unit' : a.t === 'int' && b.t === 'num' || a.t === 'num' && b.t === 'int' ? 'num' : fail(n, `branches ${a.t} and ${b.t}`);
    return { c: `(${cond(n.test, env)} ? ${a.c} : ${b.c})`, t };
   }
   case 'SequenceExpression': { // (G.cx.sef = 1, value): remember, then pass the value through
    const [a, v] = n.expressions; if (n.expressions.length !== 2 || a.type !== 'AssignmentExpression' || !text(a.left).startsWith('G.cx.') || text(a.right) !== '1') fail(n, 'sequence');
    return { c: `G.Cx.Mark(${str(a.left.property.name)}, ${expr(v, env).c})`, t: 'int' };
   }
   case 'LogicalExpression': {
    if (n.operator === '||') {
     const l = expr(n.left, env), r = n.right;
     if (l.t === 'int' && r.type === 'Literal' && r.value === 0) return l;
     if (l.t === 'enemy') { const o = expr(r, env); if (o.t === 'enemy') return { c: `${l.c} ?? ${o.c}`, t: 'enemy' }; }
     if (l.t === 'counter' && r.type === 'ObjectExpression') return l;
     if (l.t === 'str' && r.type === 'Literal' && r.value === '') return l;
     if (l.t.startsWith('list:') && r.type === 'ArrayExpression' && !r.elements.length) return l;
     if (l.t === 'buffvalue' && r.type === 'ArrayExpression') return { c: `${l.of.replace(/\.BuffValues$/, '')}.BuffValuesOr(${str(l.c)}, ${r.elements[0].value})`, t: 'ints' };
     if (l.t === 'int' && expr(r, env).t === 'int' && r.type === 'Literal') return { c: `JsMath.Or(${l.c}, ${expr(r, env).c})`, t: 'int' };
    }
    return { c: `(${cond(n, env)})`, t: 'bool' };
   }
   case 'BinaryExpression': {
    const op = n.operator, l = expr(n.left, env);
    if (['===', '!=='].includes(op)) {
     const o = op === '===' ? '==' : '!=';
     if (l.t === 'cardtype' && n.right.type === 'Literal') return { c: `${l.c} ${o} ${CARDTYPE[n.right.value]}`, t: 'bool' };
     if (l.t === 'target' && n.right.type === 'Literal') return { c: `${l.c} ${o} ${TARGET[n.right.value]}`, t: 'bool' };
     const r = expr(n.right, env); if (l.t !== r.t && !(['unit', 'enemy', 'hero'].includes(l.t) && ['unit', 'enemy', 'hero'].includes(r.t))) fail(n, `compare ${l.t} with ${r.t}`);
     return { c: `${l.c} ${o} ${r.c}`, t: 'bool' };
    }
    const r = expr(n.right, env);
    if (op === '+' && (l.t === 'str' || r.t === 'str')) return { c: `${l.c} + ${r.c}`, t: 'str' };
    if (![l.t, r.t].every(t => t === 'int' || t === 'num')) fail(n, `${l.t} ${op} ${r.t}`);
    if (['<', '>', '<=', '>='].includes(op)) return { c: `${l.c} ${op} ${r.c}`, t: 'bool' };
    const lv = (node, x) => (node.type === 'BinaryExpression' ? `(${x})` : x), bare = (node, x) => (node.type === 'BinaryExpression' && op === '+' && ['+', '*'].includes(node.operator) ? x : lv(node, x));
    if (op === '/') return { c: `${lv(n.left, l.c)} / ${/^\d+$/.test(r.c) ? r.c + '.0' : '(double)' + lv(n.right, r.c)}`, t: 'num' };
    if (['+', '-', '*', '%'].includes(op)) return { c: `${bare(n.left, l.c)} ${op} ${bare(n.right, r.c)}`, t: l.t === 'int' && r.t === 'int' ? 'int' : 'num' };
    return fail(n, 'operator');
   }
   default: return fail(n, n.type);
  }
 }

 const ind = (s) => s.split('\n').map(l => (l ? '    ' + l : l)).join('\n');
 const block = (stmts) => (stmts.length === 1 && !stmts[0].includes('\n') && !/^(var|int) /.test(stmts[0]) ? stmts[0] : `{\n${ind(stmts.join('\n'))}\n}`);

 // ret: what "return" means here ('continue;' inside a forEach)
 function statements(n, env, ret) {
  if (n.type === 'BlockStatement') { const e = { ...env }; return n.body.flatMap(s => statements(s, e, ret)); }
  switch (n.type) {
   case 'ExpressionStatement': return effect(n.expression, env);
   case 'EmptyStatement': return [];
   case 'IfStatement': {
    const test = cond(n.test, env), a = block(statements(n.consequent, env, ret)), out = `if (${test}) ${a}`;
    return [n.alternate ? `${out}\nelse ${otherwise(statements(n.alternate, env, ret))}` : out];
   }
   case 'VariableDeclaration': return n.declarations.map(d => {
    const name = d.id.name;
    if (d.init.type === 'ArrayExpression') { env[name] = 'strings'; return `var ${name} = new[] { ${d.init.elements.map(x => expr(x, env).c).join(', ')} };`; }
    const e = expr(d.init, env); env[name] = e.t; return `${e.t === 'int' ? 'int' : 'var'} ${name} = ${e.c.replace(/^\((.*)\)$/, (m, x) => (balanced(x) ? x : m))};`;
   });
   case 'ForStatement': {
    const e = { ...env }, d = n.init.declarations[0]; e[d.id.name] = 'int';
    return [`for (int ${d.id.name} = ${expr(d.init, env).c}; ${cond(n.test, e)}; ${text(n.update)}) ${block(statements(n.body, e, ret))}`];
   }
   case 'WhileStatement': return [`while (${cond(n.test, env)}) ${block(statements(n.body, env, ret))}`];
   case 'BreakStatement': return ['break;'];
   case 'ReturnStatement': if (n.argument) fail(n, 'value returned'); return [ret];
   default: return fail(n, n.type);
  }
 }

 // an expression run for what it does
 function effect(n, env) {
  if (n.type === 'ConditionalExpression') return [`if (${cond(n.test, env)}) ${block(effect(n.consequent, env))}\nelse ${otherwise(effect(n.alternate, env))}`];
  if (n.type === 'CallExpression' && n.callee.type === 'MemberExpression' && n.callee.property.name === 'forEach') {
   const src0 = n.callee.object, fn = n.arguments[0], p = fn.params[0].name; let list, el;
   if (src0.type === 'ArrayExpression') { list = `new[] { ${src0.elements.map(x => expr(x, env).c).join(', ')} }`; el = 'str'; }
   else { const l = expr(src0, env); if (l.t === 'strings') { list = l.c; el = 'str'; } else if (l.t.startsWith('list:')) { list = /\.(Hits|Totems)$/.test(l.c) ? `${l.c}.ToList()` : l.c; el = l.t.slice(5); } else fail(n, 'forEach on ' + l.t); }
   const e = { ...env, [p]: el }, body = fn.body.type === 'BlockStatement' ? statements(fn.body, e, 'continue;') : effect(fn.body, e);
   return [`foreach (var ${p} in ${list}) ${block(body)}`];
  }
  if (n.type === 'CallExpression') {
   if (n.callee.type === 'MemberExpression' && n.callee.property.name === 'shift') return [`${expr(n.callee.object, env).c}.RemoveAt(0);`];
   return [`${expr(n, env).c};`];
  }
  if (n.type === 'UnaryExpression' && n.operator === 'delete') {
   const m = n.argument, o = expr(m.object, env); if (!['counter', 'turn'].includes(o.t)) fail(n, 'delete from ' + o.t);
   return [`${o.c}.Remove(${m.computed ? expr(m.property, env).c : str(m.property.name)});`];
  }
  if (n.type === 'UpdateExpression') return [`${expr(n.argument, env).c}${n.operator};`];
  if (n.type === 'AssignmentExpression') {
   const l = expr(n.left, env);
   if (l.t === 'nextattacks') { const g = (k) => expr(n.right.properties.find(p => p.key.name === k).value, env).c; return [`${l.c} = new NextAttacks(${g('n')}, ${g('d')});`]; }
   if (l.t === 'list:summon' && n.right.type === 'ArrayExpression' && !n.right.elements.length) return [`${l.c} = new List<Summon>();`];
   return [`${l.c} ${n.operator} ${convert(expr(n.right, env), l.t, n.right)};`];
  }
  if (n.type === 'LogicalExpression' && n.operator === '&&') return [`if (${cond(n.left, env)}) ${block(effect(n.right, env))}`];
  return fail(n, 'not an effect');
 }

 const otherwise = (stmts) => (stmts.length === 1 && stmts[0].startsWith('if (') ? stmts[0] : block(stmts)); // else if, without another level of braces
 const body = (fn, env, ret) => (fn.body.type === 'BlockStatement' ? statements(fn.body, env, ret) : effect(fn.body, env));
 return { text, expr, cond, statements, effect, body, ind, fail };
}
