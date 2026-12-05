# 批次目录自动书码（manual4/5=UA；manual7 按说明前缀；manual6/8 按待補 ID 前缀）。由 restore_tag.py 执行，需 re、os、_FT 以外都在此定义
import re, os
def _rd(p):
    L = [l.rstrip('\r\n') for l in open(p, encoding='utf-8') if l.strip()]
    hh = L[1].split()
    return hh, [dict(zip(hh, re.findall(r'"[^"]*"|\S+', l)[1:])) for l in L[2:]]
_FT = {}
for l in open('merged/feats.tsv', encoding='utf-8'):
    t = l.rstrip('\n').split('\t')
    _FT[t[0]] = t + [''] * 5
_PF = {'PHB2': 'PHB2', 'DS': 'DScape', 'CITY': 'City', 'SAN': 'Sand', 'STORM': 'Storm', 'FROST': 'Frost'}
AUTO = {}
for d, how in (('manual4', 'UA'), ('manual5', 'UA'), ('manual6', 'T'), ('manual8', 'T'), ('manual7', 'D')):
    p = os.path.join(d, 'fork_variant.2da')
    if not os.path.exists(p):
        continue
    fid = {}
    q = os.path.join(d, '待補.tsv')
    if how == 'T' and os.path.exists(q):
        for x in open(q, encoding='utf-8').read().splitlines()[1:]:
            t = x.split('\t')
            if len(t) > 1:
                fid[t[1]] = _PF.get(t[0].split('-')[0], '')
    for v in _rd(p)[1]:
        code = ''
        ids = re.findall(r'\d{5}', v.get('Gives', ''))
        if how == 'UA':
            code = 'UA'
        elif how == 'T':
            for g in ids:
                if fid.get(g):
                    code = fid[g]
                    break
        else:
            ft = v.get('Desc', '')
            if ids:
                ft = _FT.get(ids[0], [''] * 5)[2] + _FT.get(ids[0], [''] * 5)[3] + ft
            for k, c in (('CC ', 'CC'), ('CW ', 'CW'), ('CM ', 'CM'), ('幽域', 'DotU'), ('龙之魔力', 'DrM')):
                if k in ft:
                    code = c
                    break
        if code:
            AUTO[v['Label']] = code
# 其余：manual8 溢出（City；水生／水上行走为 Storm）与个别无专长的变体
for _l in ('CityShape', 'CrowdWalkerDruid', 'CrowdWalkerRanger', 'Ferocity', 'GoToGroundDruid', 'GoToGroundScout', 'HiddenStalkerRanger', 'HiddenStalkerScout', 'Riposte',
           'RivalOrganization', 'RoofDweller', 'StandFast', 'StreetFighter', 'VoiceOfTheCityDruid', 'VoiceOfTheCityRanger', 'IronConstitution',
           'CityDwellerBarbarian', 'CityDwellerDruid', 'CityDwellerFighter', 'CityDwellerPaladin', 'CityDwellerRanger'):
    AUTO.setdefault(_l, 'City')
for _l in ('AquaticFastMovementMonk', 'AquaticWoodlandStrideDruid', 'AquaticWoodlandStrideRanger', 'WaterWalking'):
    AUTO.setdefault(_l, 'Storm')
AUTO.setdefault('WastelandBarbarianFeat', 'Sand')
AUTO.setdefault('TrapSpecialist', 'DScape')
AUTO.setdefault('SpiritTotemBear', 'CC')
for _l, _c in (('Antiquarian', 'CC'), ('SpellbreakSong', 'CM'), ('ArcaneStunt', 'CM'), ('SwiftAndDeadly', 'DotU'), ('VenomousBlood', 'DotU'), ('Breathstealer', 'DrM')):
    AUTO.setdefault(_l, _c)
