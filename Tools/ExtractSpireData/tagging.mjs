// Gives every card face its body animation (AnimVerb) and impact element (VfxElement), from its id, type, subtype,
// costs and what its effect actually does. src is the source text of the face's effect.
const CLASS_ELEMENT = { warrior: 'Physical', mage: 'Arcane', rogue: 'Physical', shaman: 'Lightning', cleric: 'Holy', barbarian: 'Physical', warlock: 'Shadow', monk: 'Chi', dk: 'Death', spellblade: 'Arcane', paladin: 'Holy', neutral: 'Physical' };
const SUBTYPE_ELEMENT = { frost: 'Frost', fire: 'Fire', arcane: 'Arcane', nature: 'Lightning', earth: 'Earth', poison: 'Poison', shadow: 'Shadow', holy: 'Holy', knife: 'Physical', blood: 'Blood', death: 'Death', demon: 'Fel', curse: 'Shadow',
 cantrip: 'Arcane', seal: 'Holy', chi: 'Chi', bleed: 'Bleed', totem: 'Earth', scry: 'Arcane', ward: 'Holy' };

export function elementOf(f, src) {
 const has = (s) => src.includes(`'${s}'`);
 if ((has('burn') || f.s === 'fire') && (has('chill') || f.s === 'frost') && f.t !== 'P') return 'Frostfire';
 if (SUBTYPE_ELEMENT[f.s]) return SUBTYPE_ELEMENT[f.s];
 for (const [k, e] of [['burn', 'Fire'], ['chill', 'Frost'], ['icebar', 'Frost'], ['poison', 'Poison'], ['bleed', 'Bleed'], ['pain', 'Shadow'], ['c_doom', 'Shadow'], ['c_leech', 'Shadow'], ['c_soul', 'Shadow']]) if (has(k) && ['A', 'S'].includes(f.t)) return e;
 if (f.cls === 'dk') { const rc = f.rc || {}; if (rc.rb || /rb'|heal\(/.test(src)) return 'Blood'; if (rc.rf || /'rf'/.test(src)) return 'Frost'; if (f.t === 'A' && !rc.rd) return 'Physical'; return 'Death'; }
 if (f.cls === 'cleric') return f.shadow ? 'Shadow' : 'Holy';
 if (f.cls === 'barbarian' && (f.rc && f.rc.fury || /self\(|heal\(|'fury'/.test(src)) && f.t !== 'A') return 'Blood';
 if (f.cls === 'spellblade' && f.t === 'A' && !(f.rc && f.rc.charges)) return 'Physical';
 if (f.cls === 'shaman' && f.t === 'A') return /'maelstrom'/.test(src) ? 'Lightning' : 'Physical';
 if (f.cls === 'shaman' && (f.t === 'K' || f.t === 'P') && !/maelstrom/.test(src)) return 'Earth';
 if (f.cls === 'warlock' && /demon|sac\(|tyrant|command/.test(src)) return 'Fel';
 return CLASS_ELEMENT[f.cls];
}

export function animOf(f, src) {
 const name = `${f.n} ${f.id}`.toLowerCase(), says = (re) => re.test(name), does = (re) => re.test(src);
 const hits = does(/\b(hit|hitR|multi|rnd|raw|rawR|all)\(/) || does(/spKnifeF/), aoe = does(/\ball\(/) || does(/E\(\)\.forEach\(e => \{? ?G\.hit/) || (!f.g && hits && does(/\b(all|rnd)\(/));
 if (f.id === 'c_flip') return 'VoidFlip';
 if (does(/spSacF|\bsac\(/) && f.t !== 'P') return 'SacrificeDemon';
 if (does(/\bdemon(Act)?\(/) && f.t !== 'P') return 'SummonDemon';
 if (does(/\b(totem|pulseTotems)\(/) || f.t === 'K' && f.s === 'totem') return 'SummonTotem';
 if (f.t === 'P') return 'RoarBuff';
 if (does(/spKnifeF|'r_knife'/) || f.s === 'knife') return 'KnifeThrow';
 if (f.t === 'A') {
  if (f.cls === 'monk') { if (says(/kick|crescent/) && !aoe) return 'FlyingKick'; return aoe || says(/whirl|spin/) ? 'SpinKata' : 'MartialJab'; }
  if (says(/shield (slam|bash)|\bbash\b|bulwark|aegis|shove/)) return 'ShieldBash';
  if (aoe) return says(/slam|quake|crash|clap|stomp|avalanche|shockwave|sunder/) ? 'HeavySlam' : 'Whirlwind';
  if (says(/stab|thrust|lunge|impale|pierc|fang|spear|assassinat|ambush|eviscer|gouge|skewer/)) return 'Thrust';
  if (says(/slam|crush|hammer|smash|colossus|execut|decap|mortal|chop|cleav|maul|obliterat|verdict|titan|overpower|reaper|axe|skull|bash|pummel|judg/)) return 'HeavySlam';
  return 'Slash';
 }
 const heals = does(/\bheal\(|'regen'|'gspirit'/) || f.hl;
 if (f.t === 'S') {
  if (hits) { if (aoe) return 'CastAoESky'; return says(/ray|beam|disintegrat|drain|flay|lance|siphon|melt/) ? 'CastBeam' : 'CastProjectile'; }
  if (f.g === 'e' || does(/\b(apAll|apR|dotNow)\(/)) return 'CastCurse';
  if (heals || f.g === 'a' || f.cls === 'cleric') return 'CastHeal';
  return does(/\barm\(/) ? 'GuardBrace' : 'CastHeal';
 }
 if (does(/\bstance\(|spCycle/) || f.s === 'stance') return 'StanceShift';
 if (f.g === 'e') return hits ? (says(/bolt|blast/) ? 'CastProjectile' : 'Slash') : 'CastCurse';
 if (hits && aoe) return 'CastAoESky';
 if (f.g === 'a') return does(/intercept\(/) || f.cls === 'warrior' ? 'GuardBrace' : 'CastHeal';
 if (does(/\b(arm|ward)\(/)) return 'GuardBrace';
 if (heals) return 'CastHeal';
 return 'RoarBuff';
}
