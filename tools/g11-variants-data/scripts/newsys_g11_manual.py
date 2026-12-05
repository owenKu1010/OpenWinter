"""G11 手写的第二批变体（图腾野蛮人、旋风狂暴、神圣吟游诗人、呵斥龙类）。专长号 28800–28899 留给本脚本。
输出到 g11_variants/manual/，由 merge_ds.py 一起合并。python -X utf8 -I -B newsys_g11_manual.py"""
import os
HERE = os.path.dirname(os.path.abspath(__file__)); OUT = os.path.join(HERE, 'g11_variants', 'manual'); os.makedirs(OUT, exist_ok=True)
BARB, BARD, CLERIC, PAL = 0, 1, 2, 6
UD = 'UNCANNY_DODGE;UNCANNY_DODGE2'
# (号, 英文, 简中, 先决, Kind)
FEATS = [(28834, 'Ravenloft Turning', '鸦阁驱散', '鸦阁牧师／圣武士：被驱散的不死先逃离，被困才摧毁', 'TURN'),
         (28830, 'Totem Improved Grapple', '图腾精通擒抱', '熊或巨蛇图腾野蛮人（不受先决条件限制）', 'GRAPPLE'),
         (28831, 'Totem Run', '图腾奔跑', '马或狮图腾野蛮人', 'SPEED'),
         (28832, 'Ape Totem Climb Speed', '猿图腾攀爬速度', '猿图腾野蛮人：攀爬速度等于一半地面速度', 'SPEED'),
         (28833, 'Ape Totem Climb Speed (full)', '猿图腾攀爬速度（5 级）', '猿图腾野蛮人：攀爬速度等于地面速度', 'SPEED'),
         (28800, 'Ape Totem Intimidation', '猿图腾威吓', '猿图腾野蛮人', 'SKILL'),
         (28801, 'Eagle Totem Keen Sight', '鹰图腾锐目', '鹰图腾野蛮人', 'SKILL'),
         (28802, 'Eagle Totem Lightning Reflexes', '鹰图腾闪电反射', '鹰图腾野蛮人', 'SAVE'),
         (28803, 'Lion Totem Stealth', '狮图腾潜藏', '狮图腾野蛮人', 'SKILL'),
         (28804, 'Serpent Totem Poison Resistance', '巨蛇图腾抗毒', '巨蛇图腾野蛮人', 'SAVE'),
         (28805, 'Serpent Totem Stealth', '巨蛇图腾潜行', '巨蛇图腾野蛮人', 'SKILL'),
         (28806, 'Whirlwind Rage', '旋风狂暴', '旋风狂暴野蛮人', 'RAGE'),
         (28807, 'Divine Bard', '神圣吟游诗人', '神圣吟游诗人', 'SPELLS'),
         (28808, 'Rebuke Dragons', '呵斥龙类', '龙之魔力 牧师或圣武士', 'TURN'),
         (28809, 'Monastic Cleric', '修道牧师', '修道牧师', 'SPELLS'),
         (29123, 'Bear Totem Rage Grapple', '熊图腾狂暴擒抱', '熊图腾野蛮人 5 级：狂暴中擒抱检定 +4', 'GRAPPLE'),
         (29124, 'Dragon Totem Paralysis and Sleep Saves', '龙图腾抗麻痹睡眠', '龙图腾野蛮人 2 级：对麻痹与睡眠效果的豁免 +2', 'SAVE'),
         (29125, 'Totem Frightful Presence', '图腾气势凶猛', '龙或鹰图腾野蛮人 5 级：气势凶猛（DC＝10＋野蛮人等级一半＋魅力调整值）', 'FEAR'),
         (29126, 'Wolf Totem Track', '狼图腾追踪', '狼图腾野蛮人 5 级：追踪', 'MARKER'),
         (29127, 'Horse Totem Handle Animal', '马图腾驯养动物', '马图腾野蛮人 3 级：照料马的驯养动物 +2', 'SKILL'),
         (29128, 'Horse Totem Ride', '马图腾骑术', '马图腾野蛮人 3 级：骑马的骑术 +2', 'SKILL'),
         (29129, 'Lion Totem Charge', '狮图腾冲锋', '狮图腾野蛮人 5 级：冲锋伤害 +2', 'DAMAGE')]
V = []   # Label Name Desc Class Kind Replaces Gives Races Excludes + 选填
def add(lab, en, zh, den, dzh, cls, rep, gives, excl='TOTEM', extra=None):
    V.append((lab, en, zh, den, dzh, cls, rep, gives, excl, extra or {}))
add('TotemApe', 'Totem Barbarian: Ape', '图腾野蛮人：猿图腾', 'Loses Uncanny Dodge and Improved Uncanny Dodge. Gains +2 Intimidate at 2nd level and Power Attack at 3rd, and a climb speed of 15 ft. at 1st and 30 ft. at 5th (small races should only get 10/20 ft.; not distinguished). (The loss of Fast Movement and Trap Sense are not modelled.)',
    '失去直觉闪避与精通直觉闪避。2 级威吓 +2，3 级获得猛力攻击。1 级攀爬速度 15 尺，5 级 30 尺（小型种族本应只有 10／20 尺，此处不分）。（失去健步如飞与陷阱感知未做。）', BARB, 'FAST_MOVEMENT;' + UD + ';TRAP_SENSE', '28832@1;28800@2;28@3;28833@5')
add('TotemBear', 'Totem Barbarian: Bear', '图腾野蛮人：熊图腾', 'Loses Uncanny Dodge and Improved Uncanny Dodge. Gains Toughness at 1st, Improved Grapple (+4 on grapple checks) at 2nd and Great Fortitude at 3rd. (The +4 grapple bonus while raging from 5th is not modelled.)',
    '失去直觉闪避与精通直觉闪避。1 级获得健壮，2 级获得精通擒抱（擒抱检定 +4），3 级获得坚韧加强。（5 级起狂暴中擒抱 +4 未做。）', BARB, 'FAST_MOVEMENT;' + UD + ';TRAP_SENSE', '40@1;28830@2;14@3;29123@5')
add('TotemDragon', 'Totem Barbarian: Dragon', '图腾野蛮人：龙图腾', 'Loses Uncanny Dodge and Improved Uncanny Dodge. Gains Blind-Fight at 1st level. (The +2 saves against paralysis and sleep and Frightful Presence are not modelled.)',
    '失去直觉闪避与精通直觉闪避。1 级获得盲战。（对麻痹睡眠的豁免 +2 与气势凶猛未做。）', BARB, 'FAST_MOVEMENT;' + UD + ';TRAP_SENSE', '408@1;29124@2;29125@5')
add('TotemEagle', 'Totem Barbarian: Eagle', '图腾野蛮人：鹰图腾', 'Loses Fast Movement and Trap Sense (not modelled). Gains +2 Spot at 1st level and +2 to Reflex saves at 3rd (Lightning Reflexes).',
    '失去健步如飞与陷阱感知（未做）。1 级侦察 +2，3 级反射豁免 +2（闪电反射）。', BARB, 'FAST_MOVEMENT;TRAP_SENSE', '28801@1;28802@3;29125@5')
add('TotemHorse', 'Totem Barbarian: Horse', '图腾野蛮人：马图腾', 'Loses Trap Sense (not modelled). Gains Run at 2nd level. (The +2 Handle Animal for horses and +2 Ride on horses at 3rd are conditional and not modelled.)',
    '失去陷阱感知（未做）。2 级获得奔跑。（3 级对马的驯养动物 +2、骑马的骑术 +2 属条件加值，未做。）', BARB, UD + ';TRAP_SENSE', '28831@2;29127@3;29128@3')
add('TotemLion', 'Totem Barbarian: Lion', '图腾野蛮人：狮图腾', 'Loses Uncanny Dodge and Improved Uncanny Dodge. Gains Run at 1st level and +2 Hide at 2nd. (The charge damage bonus at 5th is not modelled.)',
    '失去直觉闪避与精通直觉闪避。1 级获得奔跑，2 级隐藏 +2。（5 级冲刺伤害 +2 未做。）', BARB, 'FAST_MOVEMENT;' + UD, '28831@1;28803@2;29129@5')
add('TotemSerpent', 'Totem Barbarian: Serpent', '图腾野蛮人：巨蛇图腾', 'Loses Uncanny Dodge and Improved Uncanny Dodge. Gains +2 Fortitude against poison at 1st, +2 Move Silently at 2nd, Improved Grapple at 3rd and Improved Initiative at 5th.',
    '失去直觉闪避与精通直觉闪避。1 级对毒素的强韧 +2，2 级潜行 +2，3 级精通擒抱（擒抱检定 +4），5 级精通先攻。', BARB, 'FAST_MOVEMENT;' + UD + ';TRAP_SENSE', '28804@1;28805@2;28830@3;377@5')
add('TotemWolf', 'Totem Barbarian: Wolf', '图腾野蛮人：狼图腾', 'Loses Uncanny Dodge and Improved Uncanny Dodge. Gains Improved Knockdown at 2nd level. (The Track feat is not modelled.)',
    '失去直觉闪避与精通直觉闪避。2 级获得精通击倒（精通绊摔）。（追踪未做。）', BARB, UD + ';TRAP_SENSE', '17@2;29126@5')
add('WhirlwindRage', 'Barbarian Rage Variant: Whirlwind Rage', '狂暴变体：旋风狂暴', 'In rage the barbarian loses the Constitution and Will bonuses and the AC penalty, and gains +2 dodge AC (+3 at 11th, +4 at 20th). The extra attack (-2 to all attacks) and +2 Reflex are included. (Evasion at 14th is not modelled.)',
    '狂暴时不获得体质与意志加值、没有 AC 减值，并获得 +2 闪避 AC（11 级 +3，20 级 +4）。含额外攻击（所有攻击 −2）与反射 +2。（14 级的反射闪避未做。）', BARB, 'INDOMITABLE_WILL', '28806@1', excl='WHIRLWIND')
add('DivineBard', 'Bard Variant: Divine Bard', '吟游诗人变体：神圣吟游诗人', 'The bard casts with Wisdom and gains divine spells on the bard list. Casts as divine. (The alignment limits are not modelled.)',
    '吟游诗人改用感知施法，法术表加入神术。改为神术施法。（阵营限制未做。）', BARD, '', '28807@1', excl='****', extra={'CastAbility': 'WIS', 'CastType': 'DIVINE', 'SpellAlign': '1'})
add('RebukeDragonsCleric', 'Rebuke Dragons (Cleric)', '呵斥龙类（牧师）', 'Replaces turning undead with rebuking dragons. (The alignment-based turn resistance and supporting dragons are not modelled.)',
    '取代驱散不死，改为呵斥龙类。（按阵营成分的驱散抗力与支持龙类未做。）', CLERIC, 'TURN_UNDEAD', '28808@1', excl='REBUKE')
add('RebukeDragonsPaladin', 'Rebuke Dragons (Paladin)', '呵斥龙类（圣武士）', 'Replaces turning undead with rebuking dragons from 4th level. (The alignment-based turn resistance and supporting dragons are not modelled.)',
    '4 级起取代驱散不死，改为呵斥龙类。（按阵营成分的驱散抗力与支持龙类未做。）', PAL, 'TURN_UNDEAD', '28808@4', excl='REBUKE')
add('RavenloftTurnCleric', 'Ravenloft Cleric: Turned Undead Flee', '鸦阁牧师：驱散不死', 'Turned undead that would be destroyed flee instead (10 rounds, +100% speed) and are destroyed only if they cannot get away. (Rolling to rebuke after a failed turn, at the price of a 10% powers check, is not modelled.)',
    '本来会被摧毁的被驱散不死改为逃离（10 轮、移动速度 +100%），只有被困住逃不掉才被摧毁。（驱散失败可改驾驭、付 10% 力量检定未做。）', CLERIC, '', '28834@1', excl='RebukeDragonsCleric')
add('RavenloftTurnPaladin', 'Ravenloft Paladin: Turned Undead Flee', '鸦阁圣武士：驱散不死', 'From 3rd level, turned undead that would be destroyed flee instead (10 rounds, +100% speed) and are destroyed only if they cannot get away.',
    '3 级起，本来会被摧毁的被驱散不死改为逃离（10 轮、移动速度 +100%），只有被困住逃不掉才被摧毁。', PAL, '', '28834@3', excl='RebukeDragonsPaladin')
TOT = [v[0] for v in V if v[8] == 'TOTEM']; BOAR = 'BoarTotemRage'   # 野猪图腾在 DS 草稿里
V = [v[:8] + (';'.join([t for t in TOT if t != v[0]] + [BOAR]) if v[8] == 'TOTEM' else ({'RebukeDragonsCleric': 'RavenloftTurnCleric', 'RebukeDragonsPaladin': 'RavenloftTurnPaladin'}.get(v[0], '****') if v[8] in ('WHIRLWIND', '****', 'REBUKE') else v[8]),) + v[9:] for v in V]
add('MonasticCleric', 'Cleric Variant: Monastic Cleric', '牧师变体：修道牧师', 'Gives up medium and heavy armor for the Knowledge domain as an extra domain (domain power) and extra spells on the cleric list. (Hit die d6 and half base attack bonus are included; class skills and Lore are not modelled; the Knowledge domain spell list needs ForkDomainList.)',
    '放弃中甲与重甲，换得知识领域（神赋力量）与牧师法术表加入的法术。（含生命骰 d6、半基本攻击加值；职业技能与学问未做；知识领域法术表需要 ForkDomainList。）', CLERIC, 'CLERIC_MED_ARMOR;CLERIC_HEAVY_ARMOR', '319@1;28809@1', excl='****', extra={'Hd': '6', 'BabProg': 'LOW', 'SkillPoints': '6', 'DomainGive': '10'})
ND = {'TotemApe': ('Loses Fast Movement, Uncanny Dodge, Trap Sense and Improved Uncanny Dodge. Gains +2 Intimidate at 2nd level and Power Attack at 3rd, and a climb speed of 15 ft. at 1st and 30 ft. at 5th (small races should only get 10/20 ft.; not distinguished). (The loss of Trap Sense is not modelled.)', '失去健步如飞、直觉闪避、陷阱感知与精通直觉闪避。2 级威吓 +2，3 级获得猛力攻击。1 级攀爬速度 15 尺，5 级 30 尺（小型种族本应只有 10／20 尺，此处不分）。（失去陷阱感知未做。）'), 'TotemBear': ('Loses Fast Movement, Uncanny Dodge, Trap Sense and Improved Uncanny Dodge. Gains Toughness at 1st, Improved Grapple (+4 on grapple checks) at 2nd and Great Fortitude at 3rd, and +4 on grapple checks while raging from 5th. (The loss of Trap Sense is not modelled.)', '失去健步如飞、直觉闪避、陷阱感知与精通直觉闪避。1 级获得健壮，2 级获得精通擒抱（擒抱检定 +4），3 级获得坚韧加强，5 级起狂暴中擒抱检定再 +4。（失去陷阱感知未做。）'), 'TotemDragon': ('Loses Fast Movement, Uncanny Dodge, Trap Sense and Improved Uncanny Dodge. Gains Blind-Fight at 1st level, +2 on saves against paralysis and sleep at 2nd, and Frightful Presence at 5th. (The loss of Trap Sense is not modelled.)', '失去健步如飞、直觉闪避、陷阱感知与精通直觉闪避。1 级获得盲战，2 级对麻痹与睡眠的豁免 +2，5 级获得气势凶猛。（失去陷阱感知未做。）'), 'TotemEagle': ('Loses Fast Movement and Trap Sense. Gains +2 Spot at 1st level, +2 to Reflex saves at 3rd (Lightning Reflexes) and Frightful Presence at 5th. (The loss of Trap Sense is not modelled.)', '失去健步如飞与陷阱感知。1 级侦察 +2，3 级反射豁免 +2（闪电反射），5 级获得气势凶猛。（失去陷阱感知未做。）'), 'TotemHorse': ('Loses Uncanny Dodge, Trap Sense and Improved Uncanny Dodge. Gains Run at 2nd level; at 3rd +2 Handle Animal when caring for horses and +2 Ride while riding a horse. (The loss of Trap Sense is not modelled.)', '失去直觉闪避、陷阱感知与精通直觉闪避。2 级获得奔跑；3 级照料马的驯养动物 +2、骑马的骑术 +2。（失去陷阱感知未做。）'), 'TotemLion': ('Loses Fast Movement, Uncanny Dodge and Improved Uncanny Dodge. Gains Run at 1st level, +2 Hide at 2nd and +2 damage on charges at 5th.', '失去健步如飞、直觉闪避与精通直觉闪避。1 级获得奔跑，2 级隐藏 +2，5 级冲锋伤害 +2。'), 'TotemSerpent': ('Loses Fast Movement, Uncanny Dodge, Trap Sense and Improved Uncanny Dodge. Gains +2 Fortitude against poison at 1st, +2 Move Silently at 2nd, Improved Grapple at 3rd and Improved Initiative at 5th. (The loss of Trap Sense is not modelled.)', '失去健步如飞、直觉闪避、陷阱感知与精通直觉闪避。1 级对毒素的强韧 +2，2 级潜行 +2，3 级精通擒抱（擒抱检定 +4），5 级精通先攻。（失去陷阱感知未做。）'), 'TotemWolf': ('Loses Uncanny Dodge, Trap Sense and Improved Uncanny Dodge. Gains Improved Knockdown at 2nd level and the Track feat at 5th. (The loss of Trap Sense and the effect of Track are not modelled.)', '失去直觉闪避、陷阱感知与精通直觉闪避。2 级获得精通击倒（精通绊摔），5 级获得追踪。（失去陷阱感知、追踪的效果未做。）'), 'WhirlwindRage': ('In rage the barbarian loses the Constitution and Will bonuses and the AC penalty, and gains +2 dodge AC (+3 at 11th, +4 at 20th). The extra attack (-2 to all attacks), +2 Reflex and, from 14th, Improved Evasion while raging (instead of Indomitable Will) are included. (The loss of Indomitable Will is not modelled.)', '狂暴时不获得体质与意志加值、没有 AC 减值，并获得 +2 闪避 AC（11 级 +3，20 级 +4）。含额外攻击（所有攻击 −2）、反射 +2，14 级起狂暴中有反射闪避（取代不屈意志）。（失去不屈意志未做。）'), 'DivineBard': ('The bard casts with Wisdom and gains divine spells on the bard list. Casts as divine and cannot cast spells opposed to the bard alignment.', '吟游诗人改用感知施法，法术表加入神术。改为神术施法，不能施放与自己阵营相反的法术。'), 'MonasticCleric': ('Gives up medium and heavy armor for the Knowledge domain as an extra domain (domain power) and extra spells on the cleric list; 6 + Int skill points per level, hit die d6 and half base attack bonus. (Lore and the Knowledge class skills are not modelled.)', '放弃中甲与重甲，换得知识领域（神赋力量，额外领域）与牧师法术表加入的法术；每级技能点 6＋智力，生命骰 d6，半基本攻击加值。（学问与知识类职业技能未做。）')}
V = [(v[0], v[1], v[2], ND[v[0]][0], ND[v[0]][1]) + v[5:] if v[0] in ND else v for v in V]
HDR = 'Label Name Desc Class Kind Replaces Gives Races Excludes System CastAbility CastType Hd BabProg SpellAlign SkillPoints DomainGive'.split()
def two_da(head, rows):
    out = ['2DA V2.0', '', '  ' + ' '.join(head)]
    out += ['%d %s' % (i, ' '.join(c if c != '' else '****' for c in r)) for i, r in enumerate(rows)]
    return '\r\n'.join(out) + '\r\n'
def us(s): return s.replace(' ', '_')
def w(name, text, enc='utf-8'): open(os.path.join(OUT, name), 'w', encoding=enc, newline='').write(text)
w('fork_variant.2da', two_da(HDR, [[lab, us(en), us(den), str(c), 'ALT', rep or '****', g, '****', ex or '****', '****', x.get('CastAbility', '****'), x.get('CastType', '****'), x.get('Hd', '****'), x.get('BabProg', '****'), x.get('SpellAlign', '****'), x.get('SkillPoints', '****'), x.get('DomainGive', '****')] for lab, en, zh, den, dzh, c, rep, g, ex, x in V]))
HORSE = list(range(496, 550)) + list(range(551, 562))   # appearance.2da 的马（四种毛色及其鞍具、比武用马）
w('fork_feat_skill.2da', two_da(['Feat', 'Skill', 'Amount', 'Cond', 'Versus'], [['28800', '24', '2', '****', '****'], ['28801', '17', '2', '****', '****'], ['28803', '5', '2', '****', '****'], ['28805', '8', '2', '****', '****'], ['29128', '27', '2', 'Mounted', '****']] + [['29127', '0', '2', '****', 'Appearance:%d' % a] for a in HORSE]))
w('fork_grapplemod.2da', two_da('Feat Race Class MinLevel PerLevel ArmorMax FoeSizeMin FoeSize Check Escape Resist HoldOnly Rage'.split(), [['28830'] + ['****'] * 7 + ['4', '0', '0', '0', '****'], ['29123'] + ['****'] * 7 + ['4', '0', '0', '0', '1']]))
w('fork_feat_gift.2da', two_da('Feat Land Fly Swim Climb DR Run RunCheck GrantFly GrantClimb GrantSwim GrantBurrow Regen'.split(), [
    ['28831', '0', '0', '0', '0', '0', '1', '0', '0', '0', '0', '0', '0'], ['28832', '0', '0', '0', '0', '0', '0', '0', '0', '15', '0', '0', '0'], ['28833', '0', '0', '0', '0', '0', '0', '0', '0', '30', '0', '0', '0']]))
w('fork_featbonus.2da', two_da(['Feat', 'Kind', 'Amount'], [['28802', 'REF', '2']]))
w('fork_feat_save.2da', two_da(['Feat', 'SaveType', 'Bonus', 'Pnp', 'Effect'], [['28804', '2', '2', '1', '****'], ['29124', '****', '2', '1', 'PARALYSIS;SLEEP']]))
# 法术的效果型态（需求 416）：spells.2da 行号；Hold 系、食尸鬼之触＝麻痹，睡眠术、深度睡眠＝睡眠
w('fork_spell_effect.2da', two_da(['Spell', 'Effect'], [['64', 'PARALYSIS'], ['81', 'PARALYSIS'], ['82', 'PARALYSIS'], ['83', 'PARALYSIS'], ['165', 'SLEEP'], ['480', 'SLEEP'], ['1802', 'SLEEP'], ['132', 'STUN']]))
w('fork_onattack.2da', two_da('Feat Race Script When Cooldown Fear FearFeet FearClass FearRounds'.split(), [['29125', '****', '****', '****', '****', '1', '30', '0', '****']]))
w('fork_feat_grant.2da', two_da(['Feat', 'Item', 'Type', 'Amount', 'Cond'], [['29129', 'Damage', '****', '2', 'Charge']]))
w('fork_rage.2da', two_da(['Feat', 'Str', 'Con', 'Will', 'AC', 'Fatigue', 'Duration', 'Trigger', 'Ref', 'AttackPenalty', 'ExtraAttack', 'Evasion'], [
    ['28806', '0', '-4', '-2', '4', '0', '0', '****', '2', '-2', '1', '0'], ['28806', '0', '-2', '-1', '1', '0', '0', 'Class:0:11', '0', '0', '0', '0'], ['28806', '0', '-2', '-1', '1', '0', '0', 'Class:0:20', '0', '0', '0', '0'], ['28806', '0', '0', '0', '0', '0', '0', 'Class:0:14', '0', '0', '0', '2']]))
# 神圣吟游诗人：基础 spells.2da 里有的（行号），其余记 待补
import re
_L = [l for l in open(r'E:/Claude/Openwinter/專案資料/prc8-src/nwn/nwnprc/trunk/2das/spells.2da', encoding='utf-8', errors='replace') if l.strip()][2:]
_P = {}
for _l in _L:
    _t = re.findall(r'"[^"]*"|\S+', _l); _P.setdefault(re.sub(r'[^a-z0-9]', '', _t[1].lower()), int(_t[0]))
def sp(items):
    ok, miss = [], []
    for name, lvl in items:
        r = _P.get(re.sub(r'[^a-z0-9]', '', name.lower()))
        (ok if r is not None else miss).append((r, lvl) if r is not None else (name, lvl))
    return ok, miss
SP, MISS_SP = sp([('Create Water', 0), ('Cure Minor Wounds', 0), ('Detect Evil', 1), ('Detect Good', 1), ('Detect Law', 1), ('Protection from Evil', 1), ('Protection from Good', 1), ('Protection from Law', 1),
                  ('Consecrate', 2), ('Desecrate', 2), ('Gentle Repose', 2), ('Magic Circle against Chaos', 3), ('Magic Circle against Evil', 3), ('Magic Circle against Good', 3), ('Prayer', 3),
                  ('Remove Disease', 4), ('Speak with Dead', 4), ('Sending', 4), ('Divination', 5), ('Restoration', 5), ('Commune', 6), ('Hallow', 6), ('Unhallow', 6), ('Raise Dead', 6)])
SPM, MISS_SPM = sp([('Message', 0), ('Erase', 1), ('Identify', 1), ('Unseen Servant', 1), ('Foxs Cunning', 2), ('Illusory Script', 3), ('Secret Page', 3), ('Tongues', 3),
                    ('Detect Scrying', 4), ('Analyze Dweomer', 6), ('Sequester', 7), ('Foresight', 9)])
open(os.path.join(OUT, 'missing_spells.txt'), 'w', encoding='utf-8').write('神圣吟游诗人缺：' + ', '.join(n for n, _ in MISS_SP) + chr(10) + '修道牧师缺：' + ', '.join(n for n, _ in MISS_SPM) + chr(10))
w('fork_spelllist.2da', two_da(['Feat', 'Class', 'MinLevel', 'Spell', 'SpellLevel', 'ToClass'], [['28807', '1', '1', str(s), str(l), '1'] for s, l in SP] + [['28809', '2', '1', str(s), str(l), '2'] for s, l in SPM]))
w('fork_turnkind.2da', two_da(['Feat', 'Race', 'Only', 'Flee'], [['28808', '11', '1', '0'], ['28834', '24', '0', '1']]))
w('fork_turnresist.2da', two_da(['Race', 'Feat', 'Local', 'Bonus', 'Wis'], [['24', '****', '****', '1', '0']]))
w('fork_vslot.2da', two_da('Class Slot Name Kind Feats Levels'.split(), [['2', 'CLERIC_MED_ARMOR', 'CLERIC_MED_ARMOR', 'PROF', '4', '1'], ['2', 'CLERIC_HEAVY_ARMOR', 'CLERIC_HEAVY_ARMOR', 'PROF', '2', '1']]))
w('feats.tsv', 'Feat\tEnglish\tChinese\tPrerequisite\tKind\r\n' + ''.join('%d\t%s\t%s\t%s\t%s\r\n' % f for f in FEATS))
print(len(V), 'variants', len(FEATS), 'feats')
