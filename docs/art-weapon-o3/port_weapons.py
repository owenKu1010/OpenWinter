# 新武器：勾式战锤（侏儒）、矛斧（Urgrosh，矮人）、刺链、捕网。接在种族专长与法术之后分配编号（见 port_races.feats）。
# 做法：baseitems.2da 用空白列 213–216，数值取原书、外观是自制模型（weapons_art\，自己的 ItemClass，见 ART），熟练专长另做一个
# （ReqFeat0；ReqFeat1 为通用的异种武器熟练 44），武器专攻等专长从相近武器的复制成自己的一套（FEAT_KINDS），接在熟练之后。
# 物品蓝图从现成的蓝图改。另外：PRC8 擒抱的回合动作按钮（GRAPPLE_CHOICES）与改过的两支 PRC8 脚本（b4_work 的 make_nss.py 产生）。
import glob, os, sys
sys.path.insert(0, os.environ.get('ZH_CLASSGEN', 'classgen'))     # 资料脚本所在文件夹
sys.path.insert(0, os.environ.get('ZH_KEYBIF_TOOLS', 'tools'))    # keybif / gff2 所在文件夹
import keybif        # noqa: E402
import gff2          # noqa: E402

EXOTIC_PROFICIENCY = 44
PROF_TEMPLATE = 7933          # 矮人战斧熟练（任何职业都能选）
RULES = '\n\n规则开关（模块变量 OW_RULES_CLASSIC：1＝经典规则，没设＝PnP）\n'
SAME = RULES + '两种规则相同。'

# baseitems 栏位 → （键, 专长名, 说明）
FEAT_KINDS = {
    'WeaponFocusFeat': ('WF', '武器专攻', '使用{w}时攻击加值 +1。\n先决条件：能熟练使用{w}，基本攻击加值 +1。'),
    'WeaponSpecializationFeat': ('WS', '武器专精', '使用{w}时伤害 +2。\n先决条件：武器专攻（{w}），四级战士，基本攻击加值 +4。'),
    'WeaponImprovedCriticalFeat': ('IC', '精通重击', '使用{w}时重击的威胁范围加倍。\n先决条件：能熟练使用{w}，基本攻击加值 +8。'),
    'EpicWeaponFocusFeat': ('EWF', '传奇武器专攻', '使用{w}时攻击加值再 +2。\n先决条件：21 级，武器专攻（{w}）。'),
    'EpicWeaponSpecializationFeat': ('EWS', '传奇武器专精', '使用{w}时伤害再 +4。\n先决条件：21 级，武器专精与传奇武器专攻（{w}）。'),
    'EpicWeaponOverwhelmingCriticalFeat': ('OC', '毁灭性重击', '使用{w}重击时多造成 1d6 伤害（重击 ×3 的武器 2d6）。\n先决条件：21 级，力量 23，强力顺势斩，精通重击（{w}）。'),
    'EpicWeaponDevastatingCriticalFeat': ('DC', '致命一击', '使用{w}重击时，目标要通过强韧豁免，否则立即死亡；免疫重击的不受影响。\n先决条件：21 级，力量 25，强力顺势斩，毁灭性重击（{w}）。'),
    'WeaponOfChoiceFeat': ('WC', '武器专注', '武器大师选{w}作为专选武器，他的能力都用在这种武器上。\n先决条件：武器大师，武器专攻（{w}）。'),
}
NET_KINDS = ('WeaponFocusFeat', 'EpicWeaponFocusFeat')     # 捕网不造成伤害也没有重击

# PRC8 擒抱中每轮的动作：挂在战技选单 3496（停止擒抱那一圈）空着的子项。引擎 GrappleSystem.Choose 当场执行脚本
GRAPPLE_MASTER, GRAPPLE_END = 3496, 3481
_G = RULES + 'PnP：擒抱中每轮可以选，压制会一直做到改选，拖动只做一轮。\n经典规则：没有这个选择，由系统自动挑动作。'
GRAPPLE_CHOICES = [
    ('zh_grap_pin', '擒抱：压制', '0x01', 'P', '赢了擒抱检定就把对方压制住：对方要先挣脱压制，下一次才能挣脱擒抱。' + _G),
    ('zh_grap_drag', '擒抱：拖动', '0x04', 'L', '赢了擒抱检定就带着对方往指定的地点移动，最远是你速度的一半；直线上有墙或关着的门就拖不过去。' + _G),
    ('zh_grap_auto', '擒抱：自动', '0x01', 'P', '取消压制或拖动，改回由系统自动挑动作（伤害、轻武器攻击等）。' + _G),
]
# 自制武器的模型（2002）、贴图与图示（3）：原样放进 hak。刺链的父模型是原版 wwhip_m_011，只引用不拷
ART = os.path.join(os.path.dirname(os.path.abspath(__file__)), 'weapons_art')
ART_TYPES = {'.mdl': 2002, '.tga': 3}

PRC_SCRIPTS = os.path.join(os.path.dirname(os.path.abspath(__file__)), 'b4_work', 'nss')

# key → 设定。art＝自己的 ItemClass（模型档名开头）；template＝借用其余栏位的原武器（baseitems 的 label）；blueprint＝借用的物品蓝图
WEAPONS = {
    'hookhammer': dict(row=213, art='wzhhh', label='zh_hookedhammer', template='doubleaxe', blueprint='nw_wdbax001', resref='zh_wpn_hookhmr',
                       cn='勾式战锤', dice=(1, 6), crit=(1, 3), wtype=5, cost=20, weight=60, size=3,   # 3：小型侏儒才装得上（引擎只准比体型大一级）
                       desc='侏儒的双头武器：一端是锤头，一端是勾尖，可当双头武器使用。需要异种武器熟练；侏儒种族特性相关的种族视为军用武器。'
                            + RULES + 'PnP：锤端钝击 1d8（小型 1d6）、重击 ×3，勾端穿刺 1d6（小型 1d4）、重击 ×4；主手打锤端，副手打勾端。\n经典规则：两端都是 1d6、重击 ×3。',
                       feat='勾式战锤熟练', featdesc='你能熟练使用勾式战锤。不熟练时攻击减 4。'),
    'urgrosh': dict(row=214, art='wzhur', label='zh_urgrosh', template='doubleaxe', blueprint='nw_wdbax001', resref='zh_wpn_urgrosh',
                    cn='矛斧', dice=(1, 8), crit=(1, 3), wtype=4, cost=50, weight=120,
                    desc='矮人的双头武器：一端是斧刃，一端是矛尖，可当双头武器使用。需要异种武器熟练；矮人视为军用武器。'
                         + RULES + 'PnP：斧端挥砍 1d8（小型 1d6），矛端穿刺 1d6（小型 1d4），重击都是 ×3；主手打斧端，副手打矛端。\n经典规则：两端都是 1d8、重击 ×3。',
                    feat='矛斧熟练', featdesc='你能熟练使用矛斧。不熟练时攻击减 4。'),
    'chain': dict(row=215, art='wzhsc', label='zh_spikedchain', template='Whip', blueprint='x2_it_wpwhip', resref='zh_wpn_spkchn',
                  cn='刺链', dice=(2, 4), crit=(1, 2), wtype=1, cost=25, weight=100, reach=2.2,
                  desc='长着尖刺的铁链，2d4 穿刺，重击 ×2，攻击距离比一般近战武器长。需要异种武器熟练。'
                       + RULES + 'PnP：用战技选单卸除武器时检定 +2；用它绊摔，失败后被反绊而又输了，就丢下刺链、不会倒地。\n经典规则：没有这两项。',
                  feat='刺链熟练', featdesc='你能熟练使用刺链。不熟练时攻击减 4。'),
    'net': dict(row=216, art='wzhnt', label='zh_net', template='shuriken', blueprint='nw_wthsh001', resref='zh_wpn_net',
                cn='捕网', dice=(0, 1), crit=(1, 2), wtype=1, cost=20, weight=60, thrown=True, maxrange=30,
                desc='投掷用的网，不造成伤害。命中就把目标缠住（体型不能比你大一级以上）。每个网只能用一次。需要异种武器熟练。'
                     + RULES + 'PnP：最远丢 10 尺，是远程接触攻击（不算护甲、盾牌、天生护甲）；被缠住的人速度减半、攻击 -2、敏捷 -4，'
                       '要用脱逃技艺（难度 20）或力量（难度 25）挣脱，怪物每轮自动试一次。\n'
                       '经典规则：一般远程攻击，射程和其他投掷武器一样；被缠住的人不能移动，十轮后网自己松脱。',
                feat='捕网熟练', featdesc='你能熟练使用捕网。不熟练时攻击减 4。'),
}
# 种族 Label → 武器：该种族视为熟练（原书：侏儒的勾式战锤、矮人的矛斧视为军用武器）
GRANTS = {'Chaos_Gnome': ['hookhammer'], 'Dream_Dwarf': ['urgrosh'], 'Sea_Kin': ['net']}


# 双头武器两端（3.5 SRD）→ fork_weaponends.2da：只有 PnP 读，baseitems 的骰数与重击不动，所以经典照旧、也不必两套 baseitems。
# 大小＝持用者的体型（2 小型及以下、3 中型及以上）。每端：骰数、骰面、重击倍数、类型（1 穿刺 2 钝击 3 挥砍）。
# 引擎 Rules/ForkWeaponEnds.cs 读它（zh-race-ends）；引擎与这份资料要一起上。体型依使用者 2026-12-01「照体型分」。
ENDS = {
    'hookhammer': {2: ((1, 6, 3, 2), (1, 4, 4, 1)), 3: ((1, 8, 3, 2), (1, 6, 4, 1))},
    'urgrosh': {2: ((1, 6, 3, 3), (1, 4, 3, 1)), 3: ((1, 8, 3, 3), (1, 6, 3, 1))},
}


def ends_table():
    lines = ['2DA V2.0', '', '    BaseItem    Size    End    NumDice    Die    CritMult    Type']
    rows = [(WEAPONS[k]['row'], size, end, *v) for k, sizes in ENDS.items() for size, pair in sizes.items() for end, v in enumerate(pair)]
    return ('\r\n'.join(lines + [f'{i}    ' + '    '.join(map(str, r)) for i, r in enumerate(rows)]) + '\r\n').encode('ascii')


def texts():
    """每种武器四条（基础物品名、说明、熟练专长名、说明），再来各武器的专攻等专长各两条，最后擒抱动作各两条。"""
    return ([t for w in WEAPONS.values() for t in (w['cn'], w['desc'], w['feat'], w['featdesc'] + SAME)]
            + [t for key, w in WEAPONS.items() for c in kinds(key)
               for t in (f'{FEAT_KINDS[c][1]}（{w["cn"]}）', FEAT_KINDS[c][2].format(w=w['cn']) + SAME)]
            + [t for _, cn, _, _, desc in GRAPPLE_CHOICES for t in (cn, desc)])


def kinds(key):
    return NET_KINDS if key == 'net' else tuple(FEAT_KINDS)


def weapon_feats(feat, baseitems, by_label, prof, next_feat, strref):
    """每种武器自己的武器专攻等专长：复制借用武器的那几列，先决条件改指向自己这一套与自己的熟练。"""
    assert next_feat == 26564, f'武器专长编号位移了：{next_feat}'
    for key, w in WEAPONS.items():
        borrowed = baseitems.cells(by_label[w['template']])
        ids = {borrowed[c]: str(next_feat + k) for k, c in enumerate(kinds(key))}
        row = baseitems.cells(w['row'])
        row.update({c: '****' for c in FEAT_KINDS})
        for c in kinds(key):
            v = feat.cells(int(borrowed[c]))
            kind = FEAT_KINDS[c][0]
            for p in ('PREREQFEAT1', 'PREREQFEAT2'):
                v[p] = ids.get(v[p], v[p])
            if v['OrReqFeat0'] != '****':
                v.update(OrReqFeat0=str(EXOTIC_PROFICIENCY), OrReqFeat1=str(prof[key]), OrReqFeat2='****')
            # 武器专精等在游戏里靠职业专长表才选得到；先决条件自己就挡得住，所以开放一般专长位
            v.update(LABEL=f'ZH_{kind}_{key}', FEAT=str(strref), DESCRIPTION=str(strref + 1), Constant=f'FEAT_ZH_{kind}_{key.upper()}',
                     ALLCLASSESCANUSE='1')
            if kind == 'WS':
                v.update(MinLevel='4', MinLevelClass='4', PREREQFEAT2='****')
            feat.set(next_feat, v)
            row[c] = str(next_feat)
            next_feat += 1
            strref += 2
        baseitems.set(w['row'], row)
    return next_feat, strref


def grapple_choices(spells, strref):
    """擒抱动作的三个法术列，接在最后，挂进 PRC8 的战技选单。"""
    master = spells.cells(GRAPPLE_MASTER)
    n = max(spells.at) + 1
    assert n == 19470, f'擒抱选择的法术编号位移了：{n}'
    for k, (script, _, target, rng, _) in enumerate(GRAPPLE_CHOICES):
        v = spells.cells(GRAPPLE_END)
        v.update(Label=script, Name=str(strref), SpellDesc=str(strref + 1), ImpactScript=script, TargetType=target, Range=rng, Master=str(GRAPPLE_MASTER))
        slot = f'SubRadSpell{k + 3}'
        assert master[slot] == '****', slot
        master[slot] = str(n)
        spells.set(n, v)
        n += 1
        strref += 2
    spells.set(GRAPPLE_MASTER, master)
    return strref


def add(feat, baseitems, next_feat, strref, spells):
    """feat、baseitems：port_races.Table。回传 (熟练专长编号 {key: id}, 下一个专长编号, 下一个字串编号, {蓝图: bytes})。"""
    by_label = {baseitems.cells(r)['label']: r for r in sorted(baseitems.at)}
    prof, blueprints = {}, {}
    for key, w in WEAPONS.items():
        v = feat.cells(PROF_TEMPLATE)
        v.update(LABEL=f'ZH_WP_{key}', FEAT=str(strref + 2), DESCRIPTION=str(strref + 3), Constant=f'FEAT_ZH_WP_{key.upper()}',
                 ALLCLASSESCANUSE='1', MINATTACKBONUS='1')
        feat.set(next_feat, v)
        prof[key] = next_feat
        b = baseitems.cells(by_label[w['template']])
        b.update(Name=str(strref), label=w['label'], Description=str(strref + 1), NumDice=str(w['dice'][0]), DieToRoll=str(w['dice'][1]),
                 ItemClass=w['art'], CritThreat=str(w['crit'][0]), CritHitMult=str(w['crit'][1]), WeaponType=str(w['wtype']), BaseCost=str(w['cost']),
                 TenthLBS=str(w['weight']), ReqFeat0=str(next_feat), ReqFeat1=str(EXOTIC_PROFICIENCY))
        if w.get('size'): b['WeaponSize'] = str(w['size'])
        if w.get('reach'): b['PrefAttackDist'] = str(w['reach'])
        if w.get('thrown'):    # 投掷武器：弹药就是自己，不能叠放，射程较短，只要异种武器熟练
            b.update(RangedWeapon=str(w['row']), Stacking='1', MaxRange=str(w['maxrange']), PrefAttackDist=str(w['maxrange']), ReqFeat2='****')
        baseitems.set(w['row'], b)
        # 物品蓝图：借现成的，换基础物品、名称、标签；价格、模型部件保持
        g = gff2.Gff(keybif.read(w['blueprint'], 2025))
        root = g.root() if callable(g.root) else g.root
        gff2.setv(root, 'BaseItem', w['row'], gff2.T_INT)
        gff2.setv(root, 'TemplateResRef', w['resref'], gff2.T_RESREF)
        gff2.setv(root, 'Tag', w['resref'].upper(), gff2.T_CSTRING)
        gff2.setv(root, 'LocalizedName', gff2.loc(w['cn'], strref), gff2.T_LOCSTRING)
        gff2.setv(root, 'Description', gff2.loc(w['desc'], strref + 1), gff2.T_LOCSTRING)
        gff2.setv(root, 'DescIdentified', gff2.loc(w['desc'], strref + 1), gff2.T_LOCSTRING)
        gff2.setv(root, 'Cost', w['cost'], gff2.T_DWORD)
        gff2.setv(root, 'PropertiesList', [], gff2.T_LIST)
        blueprints[(w['resref'], 2025)] = gff2.serialize('UTI ', 'V3.2', root)
        next_feat += 1
        strref += 4
    next_feat, strref = weapon_feats(feat, baseitems, by_label, prof, next_feat, strref)
    strref = grapple_choices(spells, strref)
    scripts = sorted(glob.glob(os.path.join(PRC_SCRIPTS, '*.ncs')))
    assert len(scripts) == len(GRAPPLE_CHOICES) + 2, scripts
    for path in scripts:
        blueprints[(os.path.basename(path)[:-4], 2010)] = open(path, 'rb').read()
    blueprints[('fork_weaponends', 2017)] = ends_table()
    art = [f for f in sorted(os.listdir(ART)) if os.path.splitext(f)[1] in ART_TYPES]
    assert len(art) == 21 and all(len(os.path.splitext(f)[0]) <= 16 for f in art), art
    for f in art:
        name, ext = os.path.splitext(f)
        blueprints[(name, ART_TYPES[ext])] = open(os.path.join(ART, f), 'rb').read()
    return prof, next_feat, strref, blueprints
