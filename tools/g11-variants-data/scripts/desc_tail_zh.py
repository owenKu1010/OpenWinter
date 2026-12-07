# -*- coding: utf-8 -*-
"""G11 变体说明末尾的英文「(…not modelled.)」注释译成简体中文（工作流 §21：玩家看得到的英文都要有中文）。
merge_ds.py 在写出 merged/fork_variant.2da 之前调用 apply(label, desc)：把说明里从第一个「(大写英文词_」起到结尾的英文注释换成下面的中文。
写法：每条以「（尚未实作：…）」开头，restore_tag.py 靠这个字样判断「说明写了没做」（与旧的英文 not_modelled 判断并存）。
键是变体标签（一个值可以给多个标签）。"""
import re

N = '（尚未实作：%s）'
_G = {}


def done(labels):
    for l in labels.split():
        _G[l] = ''  # 已实作：英文注释整段删掉


def note(labels, zh):
    """已实作、只补一句说明（不含「尚未实作」字样，不会被算成缺的效果）。"""
    for l in labels.split():
        _G[l] = zh


def g(labels, zh):
    for l in labels.split():
        _G[l] = N % zh


g('PaladinOfTyranny', '邪恶灵光、破善斩、死亡之触、绝望圣光、斥喝不死生物、引发疾病的效果；标准圣武士法术没有移除；守序邪恶戒律与伙伴规则')
g('BarbarianBard', '良好的强韧与意志豁免和较差的反射豁免、本职技能的变动、从法术表移除安抚情绪、理解语言、侦测密门、抹除、魔法之口、阅读魔法、蛇纹符与召唤怪物，以及文盲惩罚')
g('UrbanRanger', '迅捷追踪者、半等级野性认同、组织宿敌、动物伙伴的中型体型限制、失去林地行动与伪装、任意地形的躲藏目光，以及自然法术的移除')
g('PlanarRanger', '位面语言本职技能、天界与炼狱动物伙伴、改变后的野性认同惩罚，以及对天界与炼狱动物起作用的法术')
g('DruidAvenger', '狂暴次数、健步如飞（受护甲与负重限制）、不疲狂暴，以及野性认同 -4 的惩罚')
g('HunterDruid', '无甲防御加值、武僧式快速移动、宿敌、追踪与迅捷追踪')
g('HunterBarbarian', '宿敌、失去不屈意志、不疲狂暴与强力狂暴，以及精通精准射击')
g('Thug', '作为奖励专长的城市追踪')
g('MonkStyleSnake', '6 级奖励能力，以及脱逃大师加值（本游戏没有这个技能）')
g('MonkStyleWuji MonkStyleFistFoot MonkStyleHiddenEye MonkStyleDestroying MonkStylePassive MonkStyleTiger MonkStyleEternal', '6 级奖励能力')
g('WildernessRogue', '额外的特殊能力（穿林、伪装、躲藏目光）')
g('RogueBrawler', '战士奖励专长的等级随失去的偷袭骰数（1、3、5……19）而定，而不是随战士等级')
g('RangerShapechanger', '变为小型与中型动物的野性变形、快速移动，以及失去战斗风格')
g('DruidNaturalFeatures', '自然特征、它们的叠加规则，以及对动物野性变形的取代')
g('AbjurerSpontaneousDispelling', '自发解除；fork_spont 无法累加法术环数')
g('ConjurerRapidSummoning', '与急速法术的原有互动')
g('ConjurerEnhancedSummoning', '解除难度加值')
g('ConjurerSpontaneousSummoning', '召唤生物 IX 需要 10 环法术位，未覆盖')
g('DiviningEnhancedAwareness', '鉴定所需的 10 分钟研究时间（预言法术 DC +1 已实作）')
g('EnchanterCohort', '部属')
done('EnchanterSocialProficiency')
g('IllusionistChainsOfDisbelief', '质疑规则')
g('IllusionistShadowShaper', '躲藏检定的智力加值')
g('IllusionistIllusionMastery', '新幻术法术的法术精通处理')
g('NecromancerSkeletalMinion', '骷髅仆从')
g('NecromancerUndeadApotheosis', '只实作了毒素与疾病豁免；睡眠、震慑、变形、属性伤害与吸取、能量吸取与重击抗性都未实作')
g('NecromancerEnhancedUndead', '每生命骰额外 2 点生命')
g('TransmuterSpellVersatility', '所选法术')
g('RangerFavoredEnvironment', '偏好环境及其与地形相关的加值')
done('PrestigePaladin PrestigeRanger PrestigeBard')
g('PaladinHunter', '宿敌的选择与加值')
g('BardicKnack', '训练技能至少需要 1 点等级，以及禁止 10 点取中')
g('DungeonSpecialist', '攀爬时的轻武器攻击与贴墙时 +2 AC（攀爬速度已按陆地速度的一半／全速实作，穿中甲、重甲或中载以上失去）')
done('UrbanSense')
note('AquaticFastMovementBarbarian AquaticFastMovementScout AquaticFastMovementMonk', '（须种族本来就有游泳速度。三个职业共用第一档专长，所以武僧、斥候穿中甲时第一档 +10 尺仍然有效；野蛮人重负才失效的限制没有单列。）')
g('FrostfellTerrainMastery', '非冻土的霜落区域，以及穿中甲、重甲或负重时失去加值（寒冷地面先攻 +2、陆地速度 +10 尺已实作）。选了它会用掉该级的游荡者特殊能力选择')
g('WastelandBarbarianFeat', '燃烧狂暴、强化耐热、阿瑞索尔的决心、蝎子专攻与自给自足')
done('CityDwellerBarbarian CityDwellerDruid CityDwellerFighter CityDwellerPaladin CityDwellerRanger')
g('UrbanTracker', '城市追踪专长的追踪规则')
g('ChargingSmite', '未命中时保留未用的破邪斩（额外伤害已实作）')
g('DistractingAttackRanger', '夹击效果')
g('SpontaneousRejuvenation', '治疗灵光')
g('Shapeshift', '五种形态')
g('ElusiveAttack', '单次全回合攻击与闪避加值')
g('Counterattack', '反击')
g('OverpoweringAttack', '双倍伤害')
g('AdrenalineBoost', '临时生命值与每日次数')
g('EclecticLearning', '额外的已知法术')
g('DecisiveStrike', '双倍伤害与震慑拳加值')
g('ShieldOfBlades', '盾牌加值')
g('SpontaneousDomainCasting', '法术转换')
g('FiendishFlamewreath', '火焰灵光')
g('DarkCompanion', '幻影伙伴')
g('DeitysFavor', '临时生命值')
g('TrapKiller', '用攻击检定解除陷阱')
g('MimicrySong', '吟游歌曲')
done('DivineRestoration')
g('UnderdarkWalker', '野兽交流、穿土行走，以及对异怪类法术能力的豁免加值')
g('DungeonCrasher', '加值与猛击伤害')
g('StandingLeap', '立定跳远规则，以及延迟的快速移动进度（12 级 +10 尺、18 级 +20 尺）')
g('WallRunner', '6 级起每两级 +10 尺的距离（4 级 20 尺已实作）')
g('SpiritPaladin', '召唤的魂灵')
g('NimbleFingers', '缩短的解除装置时间')
g('SpellShield', '伤害吸收')
g('SunMoonWizard', '日月法术位')
g('WastelandTrapSense FrostfellHazardSense', '对危险环境的豁免与 AC 加值')
g('WastelandDamageReduction', '对废土生物与危害的伤害减免')
g('WastelandWildShape', '虫类形态')
g('WastelandCompanions', '废土伙伴名单')
g('WastelandHunter', '猎手加值')
g('WastelandMount', '特殊坐骑名单')
g('UrbanCompanionDruid UrbanCompanionRanger', '类魔宠的城市伙伴')
g('AquaticMount', '海马与海豚坐骑')
g('AquaticCompanions', '水生伙伴名单')
g('WarMegalocerosMount', '战争大角鹿坐骑')
g('PolarCompanionsDruid PolarCompanionsRanger', '霜落伙伴名单')
g('SpiritTotemBear SpiritTotemEagle SpiritTotemFox', '失去快速移动')
g('SpiritTotemLion', '猛扑，以及失去快速移动')
g('SpiritTotemWolf', '夹击攻击加值，以及失去快速移动')
g('TotemManifestEagle', '提高后的搜索与侦察加值')
g('TotemManifestLion', '咆哮')
g('TotemManifestWolf', '追踪专长与生存加值')
g('ViewSpiritWorld', '每日一次的灵界视野')
g('HealingHymn', '治疗加值与休息效果')
g('HymnOfFortification', '防护邪恶效果')
g('PoolOfHealing', '启动治疗池的法术或脚本（每日点数与永久失去的 4 环位已实作）')
g('ArmorOfGod', '把意志豁免换成 AC')
g('Resolute', '把基本攻击加值换成意志豁免')
g('HolyWarrior', '奖励专长名单与魔法物品禁令')
g('UnderdarkKnight', '平衡、攀爬与跳跃加值、地下低光视觉、塑石、穿土滑行与次元门')
g('ChampionOfTheWild', '奖励专长名单与魔法物品禁令')
g('SpiritualConnection', '每日的交谈类法术')
g('SpiritGuide', '向导技能加值，以及每日的类问道自然法术')
done('FriendsEvasion')
g('SpontaneousDivination', '把法术位转换成预言法术')
g('VariantPaladin', '祝福武器、神圣之力、照料坐骑与神圣之剑')
g('VariantRanger', '捷足、自然祝福、治愈之触与行动自如')
g('DivineCounterspellCleric DivineCounterspellPaladin', '反制法术能力')
g('DivineMagician', '单一领域限制与新增的法师法术')
g('ElementalCompanion', '元素伙伴及其成长')
g('ArmoredMage', '奥术法术失败率豁免')
g('SpellReflectionMonk SpellReflectionRanger SpellReflectionRogue SpellReflectionScout', '法术反射，以及用精通闪避重新获得闪避')
g('CurseBreaker', '每周一次的移除诅咒与解除附魔')
g('ArcaneHunter', '奥术施法者宿敌')
g('FocusedSpecialist', '额外的专精法术与额外的对立学派')
g('DrowBardDeadlyKnowledge', '用毒训练，以及每日少一次音乐使用')
g('DrowRoguePoisonUse', '用毒训练')
g('DrowClericMasterOfSpiders', '对蜘蛛 +4 驱散等级，以及专长先决的替代')
g('DrowDruidSpiderShape', '蜘蛛形态')
g('FavouredSoulSensePrey', '感知震动，以及失去电击抗性')
g('DrowFighterHitAndRun', '对措手不及的敌人的敏捷伤害加值，以及失去塔盾擅长')
g('DrowWizardSpecialization', '以描述语为准的专精，以及禁用学派')
g('DragonAspect', '龙的身体部位')
g('DraconicFist', '徒手打击的能量伤害')
g('DrakkenFamiliarDuskblade DrakkenFamiliarSorcerer DrakkenFamiliarWizard', '龙的特质、吐息武器，以及失去普通魔宠的好处')
g('FavoredOfDragonGod', '爪、术士法术、龙裔专长、翅膀，以及改变后的伤害减免')
g('InspireAwe', '激发敬畏的恐惧效果')
g('PhynxkinCompanionDruid PhynxkinCompanionRanger', '猫龙伙伴的表格行，以及彼此免疫恐惧')
g('CityShape', '昆虫与虫群形态')
g('CrowdWalkerDruid CrowdWalkerRanger', '重度碎片只视为轻度（目前整个无视，拥挤与碎片已实作）')
g('Ferocity', '凶性加值、结束时的恶心状态，以及之后的强化')
g('GoToGroundDruid GoToGroundScout', '躲藏规则')
g('HiddenStalkerRanger HiddenStalkerScout', '移动中躲藏免 −5、对方刚移开注意力再躲藏免 −10、借 5 尺内的人当掩蔽（城市里的视线躲藏已实作）')
g('Riposte', '每四级 +1d6 的伤害增长，以及 AC 加值（基本 1d6 已实作）')
g('RivalOrganization', '对手组织')
g('RoofDweller', '屋顶行者与屋顶跳跃者专长')
g('StandFast', '共享优雅')
g('StreetFighter', '冲锋规则')
g('VoiceOfTheCityDruid VoiceOfTheCityRanger', '沟通检定')
g('AquaticWoodlandStrideDruid AquaticWoodlandStrideRanger', '水中困难地形规则')
g('WaterWalking', '水上行走的距离上限与可分摊两回合（目前能力本身已实作，不限距离）')
g('Antiquarian', '只记录了失去的寻找陷阱；估价未实作')
g('SpellbreakSong ArcaneStunt VenomousBlood Breathstealer', '这项效果')
done('SwiftAndDeadly')

_PAT = re.compile(r"[（(](?=[A-Z][a-z][A-Za-z'\-]*_)")


def apply(label, desc):
    """desc 里英文注释（第一个「(大写英文词_」起到结尾）换成 _G[label]；没有注释或没有译文原样返回。"""
    m = _PAT.search(desc)
    if not m or label not in _G:
        return desc
    return desc[:m.start()] + _G[label].replace(' ', '_')


def missing(rows):
    """rows：[(label, desc)] -> 有英文注释却没译文的标签。"""
    return [l for l, d in rows if _PAT.search(d) and l not in _G]
