"""G11 补写 batch 7 因编号用完而没写的 6 行（专长 29117–29122）。输出 g11_variants/manual9/。python -X utf8 -I -B newsys_g11_batch9.py"""
import os
OUT = os.path.join(os.path.dirname(os.path.abspath(__file__)), 'g11_variants', 'manual9')
os.makedirs(OUT, exist_ok=True)
DROW = '163;164'
# (Label, Name, Desc, Class, Replaces, Feat, Level, Races, 英, 中, 前提, 来源行)
R = [
 ('Antiquarian', 'Antiquarian', '古物收藏：游荡者放弃寻找陷阱。估价神圣物品时加感知调整值，可用宗教知识鉴定神圣魔法物品。(Only_the_loss_of_Trapfinding_is_recorded;_the_appraisal_is_not_modelled.)', 8, 'TRAPFINDING', 29117, 1, '****', 'Antiquarian', '古物收藏', 'CC 完美斗士游荡者 1 级：估价神圣物品加感知调整值，宗教知识鉴定神圣魔法物品', 'CC#17'),
 ('SpellbreakSong', 'Spellbreak_Song', '破法曲：吟游诗人放弃破咒曲。标准动作，30 尺内敌人施展有语言成分的法术有 20% 失败率，至多 3 轮。(The_effect_is_not_modelled.)', 1, 'COUNTERSONG', 29118, 1, '****', 'Spellbreak Song (Su)', '破法曲(Su)', 'CM 完美巫师吟游诗人 1 级：30 尺内敌人有语言成分的法术 20% 失败率', 'CM#28'),
 ('ArcaneStunt', 'Arcane_Stunt', '奥术特技：游荡剑客放弃优雅。选择朦胧术、脚底抹油、羽落术、跳跃术或蛛行术之一为迅捷动作施放，11 级、20 级再选，每日 1+智力调整值次。(The_effect_is_not_modelled.)', 60, 'SWASH_GRACE', 29119, 1, '****', 'Arcane Stunt (Sp)', '奥术特技(Sp)', 'CM 完美巫师游荡剑客 1 级：迅捷动作类法术特技', 'CM#39'),
 ('SwiftAndDeadly', 'Swift_and_Deadly', '致命迅捷：卓尔游荡剑客放弃杂技冲锋。双武器各命中一次后，可用迅捷动作五尺快步。(The_effect_is_not_modelled.)', 60, 'SWASH_ACROBATIC_CHARGE', 29120, 7, DROW, 'Swift and Deadly', '致命迅捷', 'DotU 幽域卓尔游荡剑客 7 级：双武器各命中一次后迅捷动作五尺快步', 'DotU#124'),
 ('VenomousBlood', 'Venomous_Blood', '虫族之血：邪术师放弃炼狱活力(8/13/18 级)。毒豁免 +5、血毒、手心淬毒。(The_effect_is_not_modelled.)', 112, 'FIENDISH_RESILIENCE', 29121, 8, '****', 'Venomous Blood (Su)', '虫族之血(Su)', 'DotU 幽域邪术师 8 级：毒豁免 +5、血毒、手心淬毒', 'DotU#125'),
 ('Breathstealer', 'Breathstealer', '喷吐小偷：游荡者在 10/13/16/19 级之一放弃特殊能力。偷袭龙时牺牲偷袭骰以推迟其下次喷吐。(The_effect_is_not_modelled.)', 8, 'BONUS_10', 29122, 10, '****', 'Breathstealer (Ex)', '喷吐小偷(Ex)', 'DrM 龙之魔力游荡者 10 级：偷袭龙时牺牲偷袭骰推迟其喷吐', 'DrM#151'),
]
SLOTS = [(60, 'SWASH_GRACE', 'SCRIPT', '****', '1'), (60, 'SWASH_ACROBATIC_CHARGE', 'SCRIPT', '****', '7')]
def two_da(head, rows):
    out = ['2DA V2.0', '', '  ' + ' '.join(head)]
    for i, r in enumerate(rows):
        out.append('%d %s' % (i, ' '.join(str(c) if str(c) != '' else '****' for c in r)))
    return '\r\n'.join(out) + '\r\n'
def wr(n, t):
    open(os.path.join(OUT, n), 'w', encoding='utf-8', newline='').write(t)
HDR = 'Label Name Desc Class Kind Replaces Gives Races Excludes System Align'.split()
wr('fork_variant.2da', two_da(HDR, [[r[0], r[1], r[2].replace(' ', '_'), r[3], 'ALT', r[4], '%d@%d' % (r[5], r[6]), r[7], '****', '****', '****'] for r in R]))
wr('fork_vslot.2da', two_da('Class Slot Name Kind Feats Levels'.split(), [[c, s, s, k, f, l] for c, s, k, f, l in SLOTS]))
wr('feats.tsv', 'Feat\tEnglish\tChinese\tPrerequisite\tKind\r\n' + ''.join('%d\t%s\t%s\t%s\tMARKER\r\n' % (r[5], r[8], r[9], r[10]) for r in R))
wr('待補.tsv', 'ID\tFeat\tNeedKind\tDescription\r\n' + ''.join('%s\t%d\tSCRIPT\t%s\r\n' % (r[11], r[5], r[2].split('。')[1] if '。' in r[2] else r[2]) for r in R))
print(len(R), 'variants')
