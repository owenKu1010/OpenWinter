"""领域法师（UA-41）：13 个奥术领域变体 + 领域法术（fork_spelllist Known=1）。英文名是 Claude 按 3.5 对中文译的，基础 spells.2da 里查得到才写。
输出到 g11_variants/manual2/（merge_ds.py 一起合并）。python -X utf8 -I -B newsys_g11_domains.py"""
import os, re, sys
sys.stdout.reconfigure(encoding='utf-8')
HERE = os.path.dirname(os.path.abspath(__file__)); OUT = os.path.join(HERE, 'g11_variants', 'manual2'); os.makedirs(OUT, exist_ok=True)
BASE = r'E:/Claude/Openwinter/專案資料/prc8-src/nwn/nwnprc/trunk/2das'   # PRC 的 spells.2da（基礎＋PRC 新增）
WIZ = 10; FIRST = 28810
D = [('Abjuration', '防护', 'Resistance|Shield|Resist Energy|Dispel Magic|Remove Curse|Mordenkainens Private Sanctum|Greater Dispelling|Banishment|Mind Blank|Prismatic Sphere'),
 ('Antimagic', '破魔', 'Detect Magic|Protection from Evil|Obscure Object|Dispel Magic|Minor Globe of Invulnerability|Break Enchantment|Antimagic Field|Spell Turning|Protection from Spells|Mordenkainens Disjunction'),
 ('Battle', '战斗', 'Daze|True Strike|Protection from Arrows|Greater Magic Weapon|Fire Shield|Bigbys Interposing Hand|Tensers Transformation|Power Word Blind|Moment of Prescience|Time Stop'),
 ('Cold', '冻寒', 'Ray of Frost|Chill Touch|Chill Metal|Sleet Storm|Wall of Ice|Cone of Cold|Otilukes Freezing Sphere|Delayed Blast Ice Ball|Polar Ray|Comet Swarm'),
 ('Conjuration', '咒法', 'Acid Splash|Mage Armor|Web|Stinking Cloud|Summon Monster IV|Wall of Stone|Acid Fog|Summon Monster VII|Maze|Gate'),
 ('Divination', '预言', 'Detect Magic|Detect Secret Doors|See Invisibility|Arcane Sight|Arcane Eye|Prying Eyes|True Seeing|Greater Arcane Sight|Discern Location|Foresight'),
 ('Enchantment', '惑控', 'Daze|Charm Person|Tashas Hideous Laughter|Suggestion|Confusion|Hold Monster|Greater Heroism|Insanity|Mass Charm Monster|Dominate Monster'),
 ('Evocation', '塑能', 'Light|Magic Missile|Flaming Sphere|Lightning Bolt|Shout|Wall of Force|Bigbys Forceful Hand|Mordenkainens Sword|Otilukes Telekinetic Sphere|Bigbys Crushing Hand'),
 ('Fire', '火焰', 'Flare|Burning Hands|Scorching Ray|Fireball|Wall of Fire|Cone of Fire|Summon Monster VI|Delayed Blast Fireball|Incendiary Cloud|Meteor Swarm'),
 ('Illusion', '幻术', 'Ghost Sound|Disguise Self|Invisibility|Major Image|Phantasmal Killer|Shadow Evocation|Veil|Mass Invisibility|Screen|Shades'),
 ('Necromancy', '死灵', 'Detect Undead|Ray of Enfeeblement|False Life|Vampiric Touch|Fear|Waves of Fatigue|Circle of Death|Control Undead|Horrid Wilting|Energy Drain'),
 ('Storm', '风暴', 'Ray of Frost|Obscuring Mist|Gust of Wind|Lightning Bolt|Ice Storm|Control Winds|Chain Lightning|Control Weather|Whirlwind|Storm of Vengeance'),
 ('Transmutation', '变化', 'Mage Hand|Grease|Levitate|Haste|Polymorph|Baleful Polymorph|Disintegrate|Reverse Gravity|Iron Body|Shapechange')]
def norm(x): return re.sub(r'[^a-z0-9]', '', x.lower())
L = [l for l in open(os.path.join(BASE, 'spells.2da'), encoding='utf-8', errors='replace') if l.strip()][2:]
P = {}
for l in L:
    t = re.findall(r'"[^"]*"|\S+', l); P.setdefault(norm(t[1]), int(t[0]))
ALT = {'Mordenkainens Private Sanctum': ['mordenkainensprivatesanctum', 'privatesanctum'], 'Greater Dispelling': ['greaterdispelling', 'greaterdispelmagic'], 'Mordenkainens Disjunction': ['mordenkainensdisjunction', 'disjunction']}
def find0(name):
    for k in [norm(name)] + ALT.get(name, []) + [norm(name).replace('mordenkainens', 'mordenkainens').replace('bigbys', 'bigbys')]:
        if k in P: return P[k]
        for key in (k, k.replace('s', '', 1)):
            pass
    return None
# P 法术线 2026-12-04 回报的行号（草稿，未进 507；20252-20274 为空壳）
OVR = {'mordenkainensprivatesanctum': 20252, 'protectionfromarrows': 20253, 'momentofprescience': 20254, 'chillmetal': 20209, 'wallofice': 20255,
       'delayedblasticeball': 20256, 'cometswarm': 20257, 'summonmonsteriv': 177, 'wallofstone': 20258, 'summonmonstervii': 181, 'detectsecretdoors': 20259,
       'arcanesight': 20260, 'prying eyes'.replace(' ', ''): 20261, 'greaterarcanesight': 20262, 'masscharmmonster': 111, 'flamingsphere': 20263, 'wallofforce': 20264,
       'otilukestelekineticsphere': 20265, 'coneoffire': 20266, 'summonmonstervi': 180, 'ghostsound': 20267, 'disguiseself': 2839, 'majorimage': 20268, 'veil': 20269,
       'massinvisibility': 20203, 'screen': 20270, 'controlwinds': 20271, 'levitate': 20272, 'reversegravity': 20273, 'polymorph': 20274}
def find(name):
    k0 = norm(name)
    if k0 in OVR: return OVR[k0]
    return find0(name)
def two_da(head, rows):
    out = ['2DA V2.0', '', '  ' + ' '.join(head)]
    out += ['%d %s' % (i, ' '.join(c if c != '' else '****' for c in r)) for i, r in enumerate(rows)]
    return '\r\n'.join(out) + '\r\n'
labels = ['ArcaneDomain' + d[0] for d in D]
V, SP, FE, miss = [], [], [], []
for i, (en, zh, spells) in enumerate(D):
    feat = FIRST + i; lab = labels[i]; found = 0
    for lvl, nm in enumerate(spells.split('|')):
        row = find(nm)
        if row is None: miss.append('%s lv%d %s' % (en, lvl, nm)); continue
        SP.append([str(feat), str(WIZ), '1', str(row), str(lvl), str(WIZ), '1']); found += 1
    V.append([lab, 'Wizard_Variant:_%s_Domain' % en, 'Arcane_%s_domain:_domain_spells_are_added_to_the_wizard_list_and_spellbook._One_extra_domain-only_slot_per_spell_level_and_+1_caster_level_for_domain_spells.' % en,
              str(WIZ), 'ALT', '****', '%d@1' % feat, '****', ';'.join(l for l in labels if l != lab), '****'])
    FE.append((feat, 'Arcane %s Domain' % en, '%s领域' % zh, '领域法师', 'SPELLS'))
    print(en, found, '/ 10')
open(os.path.join(OUT, 'fork_variant.2da'), 'w', encoding='utf-8', newline='').write(two_da('Label Name Desc Class Kind Replaces Gives Races Excludes System'.split(), V))
open(os.path.join(OUT, 'fork_spelllist.2da'), 'w', encoding='utf-8', newline='').write(two_da('Feat Class MinLevel Spell SpellLevel ToClass Known'.split(), SP))
open(os.path.join(OUT, 'feats.tsv'), 'w', encoding='utf-8', newline='').write('Feat\tEnglish\tChinese\tPrerequisite\tKind\r\n' + ''.join('%d\t%s\t%s\t%s\t%s\r\n' % f for f in FE))
open(os.path.join(OUT, 'missing.txt'), 'w', encoding='utf-8').write('\n'.join(miss))
# 401/402：每环一个领域位（该环可施展的职业等级），领域法术施法者等级+1
XS, CL = [], []
for i in range(len(D)):
    feat = FIRST + i
    for lvl in range(0, 10): XS.append([str(WIZ), str(1 if lvl == 0 else 2 * lvl - 1), '1', '****', str(lvl), '****', str(feat), '1'])
    CL.append([str(feat), '1', '****'])
open(os.path.join(OUT, 'fork_extraslot.2da'), 'w', encoding='utf-8', newline='').write(two_da('Class Level Count CountArcane MinSpellLevel HighestOnce Feat OnlyFeatSpells'.split(), XS))
open(os.path.join(OUT, 'fork_spellcl.2da'), 'w', encoding='utf-8', newline='').write(two_da('Feat Amount Spell'.split(), CL))
print('rows', len(SP), 'missing', len(miss))
