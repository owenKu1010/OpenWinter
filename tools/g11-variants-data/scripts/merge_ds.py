"""合并我的正式 2da 与审过的 DS 草稿 -> merged/ 。只读输入。python -X utf8 -I -B merge_ds.py"""
import os, re, sys
HERE = os.path.dirname(os.path.abspath(__file__))
DS = os.path.join(HERE, 'ds_out'); OUT = os.path.join(HERE, 'merged')
os.makedirs(OUT, exist_ok=True)
FIX = {
  ('ArmorOfGod', 'Desc'): '神之铠甲：战士8级起偶数级失去奖励专长。直觉动作：基础意志豁免降为+0，其数值换成防护等级加值，持续到下一轮开始前。超自然能力。',
  ('Resolute', 'Desc'): '坚定：战士偶数级失去奖励专长。直觉动作：基本攻击加值减半，减去的数值加到意志豁免上，持续到下一轮开始前。超自然能力。',
  ('FavouredSoulSensePrey', 'Desc'): '感知之祷：天佑者不获得5、10、15级的闪电抗力。每日3次，标准动作获得5尺颤动感知，持续每职业等级1轮；10级20尺，15级30尺。超自然能力。',
  ('ViewSpiritWorld', 'Desc'): '看见灵魂世界：野蛮人5级失去精通直觉闪避。每日1次迅捷动作，持续野蛮人等级一半的轮数：黑暗视觉、看见隐形生物、搜索与侦察+2。超自然能力。',
  ('TotemManifestLion', 'Desc'): '图腾显现：狮。野蛮人7级失去伤害减免，改得咆哮：30尺内生物意志豁免(DC_10+野蛮人等级一半+力量调整值)，失败则战栗；每日1次，10/13/16/19级各多1次(须与灵魂图腾同一种)。',
  ('StandFast', 'Desc'): '坚守：放弃特殊坐骑。直觉动作，两种用法各每日1次（11级2次，18级3次）：20尺内盟友一种豁免加你的魅力调整值1轮；或你抵抗冲撞、卸武、擒抱、破武、绊摔时加魅力调整值1轮。',
  ('SunMoonWizard', 'SunMoon'): '1', ('TransmuterSpellSwap', 'TransmuteMemory'): '1',
  ('PoolOfHealing', 'Desc'): '医疗之池：牧师7级永久失去一个4环法术格；每日可治疗5x(1+神术施法等级)点生命，标准动作接触使用。',
  ('FiendishFlamewreath', 'Desc'): '放弃炼狱活力。8级起每日1次，自由动作点燃火环2分钟，近战击中你的生物受1d6火焰伤害(13级2d6，18级5d6)，再用一次可熄灭。(尚未实作：长武器攻击者不受伤害的例外)',
  ('AlignedStrike', 'Desc'): '战士变体：放弃一个奖励专长。自由动作让武器在穿透伤害减免时视为你的一种阵营(守序/混乱或善良/邪恶)，可随时更换或停止。',
  ('ElusiveAttack', 'Desc'): '放弃6级的战士奖励专长。整轮动作以最高攻击加值攻击一次，到下一轮前闪避AC+2(11级+4，16级+6)。',
  ('OverpoweringAttack', 'Desc'): '放弃16级的战士奖励专长。整轮动作以最高攻击加值攻击一次，这一击与下一轮前的其他攻击伤害加倍。',
  ('DecisiveStrike', 'Desc'): '乾坤一击：放弃疾风连击。整轮动作徒手或短柄镰攻击一次（-2，5级-1，9级0），命中伤害加倍直到下个回合前；到下个回合前震慑拳DC+2；11级起可再攻击另一个目标。',
  ('AdrenalineBoost', 'Desc'): '放弃授意即动。4级起每日1次(8/12/16/20级各多1次)，标准动作给30尺内盟友等于元戎等级的临时生命(生命不到一半者加倍)，持续每级1分钟。(尚未实作：不检查盟友能否听懂语言)',
  ('VariantPaladin', 'Desc'): '变体圣武士（无施法）：不能施展神术。11级神圣力量（每日一次，力量、感知或魅力+4，每级1分钟）；16级每日一次圣剑术（施法者等级为一半）。（祝福武器、护理坐骑尚未实作）',
  ('VariantRanger', 'Desc'): '变体游侠（无施法）：不能施展神术。11级自然祝福（每日一次，体质、敏捷或感知+4，每级1分钟）；13级医疗之触（每日一次中和毒素或移除疾病）；16级每日一次行动自如。（健步如飞尚未实作）',
  ('AbjurerEnergyWard', 'Desc'): '抵抗能量：防护师放弃魔宠。每日一次，标准动作接触：选强酸、寒冷、电击、火焰或音波，1小时内抗力5＋防护师等级×1.5，不与法术叠加。',
  ('TransmuterAugmentAttribute', 'Desc'): '提升属性：变化师放弃魔宠。迅捷动作，任一属性+2增强加值，每级1分钟；每日1次，每5级再加1次。',
  ('DivinerForeknowledge', 'Desc'): '预知：预言师放弃额外法术位。自由动作（掷骰前决定），下一次攻击、豁免、技能或属性检定加智力调整值；每日1次，每5级再加1次。（等级检定尚未涵盖）',
  ('Ferocity', 'Desc'): '凶暴：取代狂暴与不屈意志。直觉动作发动：力量与敏捷+4（11级+6，20级+8），30尺内远程攻击-2，持续4～6＋体质调整值轮，结束后恶心到遭遇结束（17级起不会）；14级起+1闪避AC与反射（17级+2）。每日次数同狂暴。（14级迅捷起身尚未实作）',
  ('Counterattack', 'Desc'): '反击：战士放弃12级奖励专长。整轮动作近战攻击一次，到下个回合前可对近战攻击你的敌人免费反击一次。',
  ('SpontaneousRejuvenation', 'Desc'): '自发回春：放弃自发召唤自然盟友。标准动作放弃一个已准备的法术，30尺内盟友3轮快速回复，每轮等于法术环数，不叠加。',
  ('DeitysFavor', 'Desc'): '神之惠：放弃神明武器的专精与特异。3级起施放天佑者法术时，法术目标（没有就一名受影响的盟友）获得环数×3临时生命，每环1分钟；12级起所有受影响的盟友都得到。',
  ('MetamagicSpecialist', 'Desc'): '超魔专家：术士放弃魔宠。每日3＋智力调整值次，自发施法加超魔专长不延长施法时间（环位照旧）。',
  ('ArcaneStunt', 'PickTable'): 'ow_pick_swb_stunt',
  ('ArcaneStunt', 'PickGroup'): 'ArcaneStunt',
  ('ArcaneStunt', 'PickCount'): '1@1;2@11;3@20',
  ('ArcaneStunt', 'Desc'): '奥术特技：游荡剑客放弃优雅。1级从朦胧术、脚底抹油、羽落术、跳跃术、蛛行术中选一个，11级、20级再各选一个；迅捷动作施放，持续1轮（11级2轮，20级3轮），合计每日1＋智力调整值次。',
  ('InspireAwe', 'Desc'): '四面楚歌：吟游诗人放弃提振士气。吟唱使30尺（8级60尺）内听得到的敌人战栗（意志DC＝表演检定），听不到后再1轮（14级5轮），一天内每个生物只掷一次；20级豁免失败另惊惧1轮。需表演3级。',
  ('MimicrySong', 'Desc'): '拟声歌曲：放弃破咒曲。消耗一次吟唱，30尺内盟友潜行+2（每5级再+2，20级+10），演唱期间有效。需表演3级。',
  ('HymnOfFortification', 'Desc'): '壁垒赞歌：放弃提振技能。3级、表演6级起，消耗一次吟唱，自己与30尺内盟友如受防护邪恶，专注至多2分钟。',
  ('EvokerEnergySubstitution', 'Name'): '塑能师变体：能量转化',
  ('EvokerEnergySubstitution', 'Desc'): '能量转化：塑能专精法师放弃法师奖励专长。5级起施法前以自由动作把下一个能量法术的能量改为强酸、寒冷、电击、火焰或音波，每5级每日1次。',
  ('ConjurerSpontaneousSummoning', 'Desc'): '可失去一个已准备的法术，施放任何低一环的召唤怪物术（例：4环法术换一至三环召唤怪物术）；取代专精法师的额外专精法术位。',
  ('ArcaneDomainAbjuration', 'Name'): '领域法师：防护领域',
  ('ArcaneDomainAbjuration', 'Desc'): '领域法师（防护领域）：领域法术在能施展该环时自动进法术书；每个环阶多一个只能准备领域法术的法术位；施展领域法术时施法者等级+1。不能同时是专精法师。',
  ('ArcaneDomainAbjuration', 'NoSpecialist'): '1',
  ('ArcaneDomainAntimagic', 'Name'): '领域法师：破魔领域',
  ('ArcaneDomainAntimagic', 'Desc'): '领域法师（破魔领域）：领域法术在能施展该环时自动进法术书；每个环阶多一个只能准备领域法术的法术位；施展领域法术时施法者等级+1。不能同时是专精法师。',
  ('ArcaneDomainAntimagic', 'NoSpecialist'): '1',
  ('ArcaneDomainBattle', 'Name'): '领域法师：战斗领域',
  ('ArcaneDomainBattle', 'Desc'): '领域法师（战斗领域）：领域法术在能施展该环时自动进法术书；每个环阶多一个只能准备领域法术的法术位；施展领域法术时施法者等级+1。不能同时是专精法师。',
  ('ArcaneDomainBattle', 'NoSpecialist'): '1',
  ('ArcaneDomainCold', 'Name'): '领域法师：冻寒领域',
  ('ArcaneDomainCold', 'Desc'): '领域法师（冻寒领域）：领域法术在能施展该环时自动进法术书；每个环阶多一个只能准备领域法术的法术位；施展领域法术时施法者等级+1。不能同时是专精法师。',
  ('ArcaneDomainCold', 'NoSpecialist'): '1',
  ('ArcaneDomainConjuration', 'Name'): '领域法师：咒法领域',
  ('ArcaneDomainConjuration', 'Desc'): '领域法师（咒法领域）：领域法术在能施展该环时自动进法术书；每个环阶多一个只能准备领域法术的法术位；施展领域法术时施法者等级+1。不能同时是专精法师。',
  ('ArcaneDomainConjuration', 'NoSpecialist'): '1',
  ('ArcaneDomainDivination', 'Name'): '领域法师：预言领域',
  ('ArcaneDomainDivination', 'Desc'): '领域法师（预言领域）：领域法术在能施展该环时自动进法术书；每个环阶多一个只能准备领域法术的法术位；施展领域法术时施法者等级+1。不能同时是专精法师。',
  ('ArcaneDomainDivination', 'NoSpecialist'): '1',
  ('ArcaneDomainEnchantment', 'Name'): '领域法师：惑控领域',
  ('ArcaneDomainEnchantment', 'Desc'): '领域法师（惑控领域）：领域法术在能施展该环时自动进法术书；每个环阶多一个只能准备领域法术的法术位；施展领域法术时施法者等级+1。不能同时是专精法师。',
  ('ArcaneDomainEnchantment', 'NoSpecialist'): '1',
  ('ArcaneDomainEvocation', 'Name'): '领域法师：塑能领域',
  ('ArcaneDomainEvocation', 'Desc'): '领域法师（塑能领域）：领域法术在能施展该环时自动进法术书；每个环阶多一个只能准备领域法术的法术位；施展领域法术时施法者等级+1。不能同时是专精法师。',
  ('ArcaneDomainEvocation', 'NoSpecialist'): '1',
  ('ArcaneDomainFire', 'Name'): '领域法师：火焰领域',
  ('ArcaneDomainFire', 'Desc'): '领域法师（火焰领域）：领域法术在能施展该环时自动进法术书；每个环阶多一个只能准备领域法术的法术位；施展领域法术时施法者等级+1。不能同时是专精法师。',
  ('ArcaneDomainFire', 'NoSpecialist'): '1',
  ('ArcaneDomainIllusion', 'Name'): '领域法师：幻术领域',
  ('ArcaneDomainIllusion', 'Desc'): '领域法师（幻术领域）：领域法术在能施展该环时自动进法术书；每个环阶多一个只能准备领域法术的法术位；施展领域法术时施法者等级+1。不能同时是专精法师。',
  ('ArcaneDomainIllusion', 'NoSpecialist'): '1',
  ('ArcaneDomainNecromancy', 'Name'): '领域法师：死灵领域',
  ('ArcaneDomainNecromancy', 'Desc'): '领域法师（死灵领域）：领域法术在能施展该环时自动进法术书；每个环阶多一个只能准备领域法术的法术位；施展领域法术时施法者等级+1。不能同时是专精法师。',
  ('ArcaneDomainNecromancy', 'NoSpecialist'): '1',
  ('ArcaneDomainStorm', 'Name'): '领域法师：风暴领域',
  ('ArcaneDomainStorm', 'Desc'): '领域法师（风暴领域）：领域法术在能施展该环时自动进法术书；每个环阶多一个只能准备领域法术的法术位；施展领域法术时施法者等级+1。不能同时是专精法师。',
  ('ArcaneDomainStorm', 'NoSpecialist'): '1',
  ('ArcaneDomainTransmutation', 'Name'): '领域法师：变化领域',
  ('ArcaneDomainTransmutation', 'Desc'): '领域法师（变化领域）：领域法术在能施展该环时自动进法术书；每个环阶多一个只能准备领域法术的法术位；施展领域法术时施法者等级+1。不能同时是专精法师。',
  ('ArcaneDomainTransmutation', 'NoSpecialist'): '1',
  ('SoulwarpStrike', 'Name'): '扭魂打击',
  ('DraconicFist', 'Name'): '龙拳',
  ('DraconicFist', 'Desc'): '龙拳：取代1级武僧额外专长。迅捷动作，选强酸、寒冷、电击或火焰：本轮下一次徒手攻击命中时额外造成1d6该能量伤害（5级2d6，之后每5级+1d6），打空就浪费。每日次数＝武僧等级。',
  ('SpellbreakSong', 'Name'): '破法曲',
  ('SpellbreakSong', 'Desc'): '破法曲：吟游诗人放弃破咒曲。标准动作吟唱（耗一次吟游诗人歌曲），至多3轮：30尺内听得到的敌人施展有语言成分的法术有20%失败率。需奥秘知识1级。',
  ('AbjurerProtectiveAura', 'Name'): '防护师变体：保护灵光',
  ('AbjurerProtectiveAura', 'Desc'): '保护灵光：防护专精法师放弃法师奖励专长。5级起，标准动作：智力调整值的偏斜AC与同值的抗力豁免加值，持续1分钟，直到第一次被攻击或第一次掷豁免为止（那一次仍有加值）。每日1次，每高5级多1次。',
  ('EnchanterSocialProficiency', 'Desc'): '唬骗、交涉、威吓、察言观色成为本职技能、收集情报；5/10/15/20级各选一项技能+2(每项只能选一次)；失去法师奖励专长。（尚未实作：收集情报+2的选项）',
  ('DungeonSpecialist', 'Desc'): '放弃快速移动与反射闪避。3_级起获得攀爬速度（陆地速度的一半），11_级起等于陆地速度；攀爬检定_+8（种族加值）；5_级起脚踏实地并紧贴墙壁时_AC_+2、不被夹击。（尚未实作，待接口_613：攀爬时的轻武器攻击与贴墙时_+2_AC（攀爬速度已按陆地速度的一半／全速实作，穿中甲、重甲或中载以上失去））（尚未实作：穿中甲、重甲时失去攀爬速度的限制）',
  ('AquaticFastMovementBarbarian', 'Desc'): '放弃健步如飞，速度加值改加在游泳速度上：游泳速度_+10_尺（须有种族游泳速度）。（须种族本来就有游泳速度。三个职业共用第一档专长，所以武僧、斥候穿中甲时第一档_+10_尺仍然有效；野蛮人重负才失效的限制没有单列。）（尚未实作：护甲限制对游泳速度无效）',
  ('UrbanTracker', 'Desc'): '放弃追踪与快速追踪，改得城市追踪专长。（尚未实作：追踪改用收集情报，目前仍掷生存）',
  ('SubAasimarIncarnateL1', 'Desc'): '任意军用武器擅长与专攻（部分尚未实作，待接口_616）（尚未实作：本职技能的增减）',
  ('SubAasimarIncarnateL3', 'Desc'): '武器视为善良（部分尚未实作，待接口_616）（尚未实作：本职技能的增减）',
  ('SubAasimarIncarnateL7', 'Desc'): '可共享给非邪恶盟友（部分尚未实作，待接口_616）（尚未实作：本职技能的增减）',
  ('PlanarRanger', 'Desc'): '巡林客变体：加入知识(位面)为本职技能（位面语言尚未实作）；非邪恶可选天界版动物伙伴，非善良可选炼狱版动物伙伴；对动物野性认同_-4，对天界或炼狱魔法兽无惩罚。（尚未实作，待接口_605：位面语言本职技能、天界与炼狱动物伙伴、改变后的野性认同惩罚，以及对天界与炼狱动物起作用的法术）（尚未实作：本职技能的增减）',
  ('CityDwellerBarbarian', 'Desc'): '本职技能四换四：失去驯服动物、知识（自然）、生存与骑术，改以收集情报、知识（本地）、察言观色与翻滚为本职技能。（尚未实作：本职技能的增减）',
  ('CityDwellerDruid', 'Desc'): '本职技能四换四：失去驯服动物、知识（自然）、生存与骑术，改以收集情报、知识（本地）、察言观色与翻滚为本职技能。（尚未实作：本职技能的增减）',
  ('CityDwellerFighter', 'Desc'): '本职技能四换四：失去驯服动物、知识（自然）、生存与骑术，改以收集情报、知识（本地）、察言观色与翻滚为本职技能。（尚未实作：本职技能的增减）',
  ('CityDwellerPaladin', 'Desc'): '本职技能四换四：失去驯服动物、知识（自然）、生存与骑术，改以收集情报、知识（本地）、察言观色与翻滚为本职技能。（尚未实作：本职技能的增减）',
  ('CityDwellerRanger', 'Desc'): '本职技能四换四：失去驯服动物、知识（自然）、生存与骑术，改以收集情报、知识（本地）、察言观色与翻滚为本职技能。（尚未实作：本职技能的增减）',
  ('TrapSpecialist', 'Desc'): '放弃追踪与快速追踪。获得游荡者的寻找陷阱能力（可找出并解除高于_20_的陷阱，也能解除魔法陷阱），解除装置成为本职技能。（尚未实作：本职技能的增减）',
  ('SubElfWizardL3', 'Desc'): '魔寵技能/豁免/HP加值加倍(觸及內)（部分尚未实作，待接口_603）（尚未实作：本职技能的增减）',
  ('SubElfWizardL5', 'Desc'): '從弓箭相關專長清單選一（部分尚未实作，待接口_617）（尚未实作：本职技能的增减）',
  ('SubHalflingDruidL1', 'Desc'): '可轉換為跳躍術/蛛行術等,只對自己或夥伴（部分尚未实作，待接口_604）（尚未实作：本职技能的增减）',
  ('SubHalflingDruidL1_2', 'Desc'): '騎夥伴騎術+4,夥伴分享穿林/無蹤步（部分尚未实作，待接口_603）（尚未实作：本职技能的增减）',
  ('SubHalflingDruidL5', 'Desc'): '體型限制減一級,每日次數+1（部分尚未实作，待接口_612）（尚未实作：本职技能的增减）',
  ('SubHalflingDruidL13', 'Desc'): '可在任何自然環境躲藏（尚未实作：本职技能的增减）',
  ('SpiritualConnection', 'Desc'): '智灵连结：游侠失去野性认同。每日3次可与动物和植物交谈，持续每游侠等级1分钟。',
  ('Breathstealer', 'Desc'): '喷吐小偷：放弃游荡者特殊能力。偷袭龙时可牺牲两个以上偷袭骰，把它下次喷吐推迟(牺牲骰数的一半)轮；用专长设定牺牲几个。',
  ('SunMoonWizard', 'Desc'): '放弃魔宠。每级一个法术位可准备两个法术，分日、月：月法术只能在地下或夜间地表施放，日法术只能在地表昼间施放。用专长设置。',
  ('TransmuterSpellSwap', 'Desc'): '变化专精：每日1次放弃一部分已准备的法术，换成总环级不超过它们的其他法术(上限为职业等级的一半)；取代额外的专精法术位。战斗中不能用。(尚未实作：转换要花几分钟专注)',
  ('CurseBreaker', 'Desc'): '诅咒破除者：圣武士6级失去移除疾病及之后的相关强化。6级获得移除诅咒类法术能力，每周1次，9/12/15/18级各多1次(施法者等级=圣武士等级)。(尚未实作：12级起消耗两次使用次数产生解除结界效果；知识(奥秘)先决)',
  # UA 偏好自然环境：收走宿敌的奖励专长名额（FE_BONUS），1／5／10／15／20 级各自选一种环境
  ('RangerFavoredEnvironment', 'Replaces'): 'FAVORED_ENEMY;FE_BONUS',
  ('RangerFavoredEnvironment', 'Excludes'): 'GnomeFoe;ElfFoe;KoboldFoe;ArcaneHunter;WastelandHunter',
  ('RangerFavoredEnvironment', 'PickTable'): 'ow_pick_ran_env', ('RangerFavoredEnvironment', 'PickGroup'): '偏好自然环境', ('RangerFavoredEnvironment', 'PickCount'): '1@1;2@5', ('RangerFavoredEnvironment', 'Repeat'): 'BOOST', ('RangerFavoredEnvironment', 'PickFree'): '1',
  ('RangerFavoredEnvironment', 'Desc'): '取代宿敌：1级选一种自然环境(水生、寒带沙漠、温带与热带沙漠、森林、丘陵、湿地、山地、平原、地下)；5/10/15/20级各再选一种新环境，并把一种偏好环境(可以是刚选的)的加值再提高2。身处所选环境时，躲藏、聆听、潜行、侦察、生存与知识(自然)检定获得该环境的加值，起始+2(地下改为知识(地城))。',
  # UA 复仇者德鲁伊：不给 293（PRC 的 BarbarianRage() 会按野蛮人等级盖掉次数）。标记专长 28936 本身做成狂暴专长（feat_cols：SPELLID 307），每天 1 次，fork_featlevel 6/11/16 级各加 1
  ('DruidAvenger', 'Gives'): '28936@1;28937@1;28938@17;28939@1',
  ('DruidAvenger', 'Desc'): '德鲁伊变体：获得狂暴(同野蛮人，每天1次，6/11/16级各多1次；没有高等狂暴)与健步如飞，失去动物伙伴与法术转换(自发召唤)，威吓取代交涉为本职技能，野性认同_-4。（尚未实作，待接口_607：17级不疲狂暴、野性认同_-4_的惩罚）（尚未实作：健步如飞的负重限制）',
  # 巧指（Dungeonscape）：原书按解除 DC 是移动动作至 1d4 轮，引擎只有单一秒数，取移动动作 3 秒（原本 4.5 秒）
  ('NimbleFingers', 'DisarmSeconds'): '3',
  ('NimbleFingers', 'Desc'): '游荡者变体：解除装置每次只需3秒(原本4.5秒)。原书代价是陷阱感知改为6级起每四级+1。（尚未实作：陷阱感知的延后，目前仍照原本进度）',
  ('SpiritTotemWolf', 'SetLocal'): 'int:OW_FLANK_EXTRA=2',   # 需求 617：狼图腾夹击时命中再 +2（失去快速移动还没做，需求 607）
  ('PoolOfHealing', 'SlotLoss'): '4:1@7',   # 需求 617：牧师 7 级永久失去一个 4 环法术位（格式 环:个@级）
  ('RebukeDragonsCleric', 'Replaces'): '****', ('RebukeDragonsPaladin', 'Replaces'): '****',   # J6 490：保留 Turn Undead 专长 294，不取代；fork_turnkind 已有 28808 对龙（Only 1）
  ('StalwartSorcerer', 'KnownLoss'): 'H:1@1',   # 需求 604（J2 966a3649）：H＝该等级最高环，每升到新环自动跟着动
  ('DrowRoguePoisonUse', 'SetLocal'): 'int:OW_POISON_USE=1', ('DrowBardDeadlyKnowledge', 'SetLocal'): 'int:OW_POISON_USE=1',   # 需求 617（J6 4ebd3f2c）：用毒不毒自己
  ('SwiftAndDeadly', 'SetLocal'): 'int:OW_SWIFT_DEADLY=1',   # 需求 617（J3 zh-api-combat 593c7de6）：主副手命中同目标得一次迅捷 5 尺步
  # 需求 604 第二批（J2，zh-rel 文件行 348）
  ('FocusedSpecialist', 'SpecialistSlots'): '2', ('FocusedSpecialist', 'ExtraOpposed'): '1', ('FocusedSpecialist', 'SlotLoss'): '0:1@1;1:1@1;2:1@1;3:1@1;4:1@1;5:1@1;6:1@1;7:1@1;8:1@1;9:1@1',
  ('FocusedSpecialist', 'Desc'): '专攻专精法师：只对学派专精法师有用。每个法术环失去一个法术位，并多选一门对立学派；每环每天可多准备两个专精学派法术(与专精法师本来的一个额外法术叠加)。',
  ('DrowWizardSpecialization', 'SpecialtyDescriptor'): '0x314', ('DrowWizardSpecialization', 'SpecialtySubschool'): '0x4', ('DrowWizardSpecialization', 'ExtraOpposed'): '1', ('DrowWizardSpecialization', 'NoSpecialist'): '1',
  ('DrowWizardSpecialization', 'Desc'): '卓尔专精：卓尔法师1级不能做学派专精法师，须选一个禁止学派；被视为专精法师，专精的不是某一学派，而是带混乱、黑暗、邪恶、恐惧描述符或属于胁迫子学派的法术。',
  ('SubElfWizardL1', 'TopSlots'): '1', ('SubElfWizardL1', 'NoSpecialist'): '1',
  ('SubElfWizardL1', 'Desc'): '通才魔法：不能做学派专精法师。法术书多一个1级法术，之后每升一级多一个法术；每天可在最高环多准备一个任意学派的法术。（尚未实作：本职技能的增减）',
  ('TransmuterSpellVersatility', 'Desc'): '5级起每5级选一个能施放的法术(可来自禁学学派)，之后永远视为变化系法术；失去法师奖励专长。',
  ('EclecticLearning', 'Desc'): '战法师变体：3级时可将一个术士／法师法术(视为高一环)加入已知法术。原书代价是放弃该级的进阶学习。（尚未实作：进阶学习的取消）',
  ('SubRilkanRogueL1', 'SetLocal'): 'int:OW_FLANK_EXTRA=2;int:OW_FLANK_ALLY_EXTRA=2',
  ('CityDwellerBarbarian', 'SkillAdd'): '21;40;55;30',   # 技能 id：0 驯服动物、21 翻滚、27 骑术、30 察言观色、39 生存、40 收集情报、51 知识自然、52 知识地城、55 知识本地、56 知识地理、58 知识位面（需求 605，J6 470）
  ('CityDwellerBarbarian', 'SkillDrop'): '27;0;51;39',
  ('CityDwellerDruid', 'SkillAdd'): '21;40;55;30',   # 技能 id：0 驯服动物、21 翻滚、27 骑术、30 察言观色、39 生存、40 收集情报、51 知识自然、52 知识地城、55 知识本地、56 知识地理、58 知识位面（需求 605，J6 470）
  ('CityDwellerDruid', 'SkillDrop'): '27;0;51;39',
  ('CityDwellerFighter', 'SkillAdd'): '21;40;55;30',   # 技能 id：0 驯服动物、21 翻滚、27 骑术、30 察言观色、39 生存、40 收集情报、51 知识自然、52 知识地城、55 知识本地、56 知识地理、58 知识位面（需求 605，J6 470）
  ('CityDwellerFighter', 'SkillDrop'): '27;0;51;39',
  ('CityDwellerPaladin', 'SkillAdd'): '21;40;55;30',   # 技能 id：0 驯服动物、21 翻滚、27 骑术、30 察言观色、39 生存、40 收集情报、51 知识自然、52 知识地城、55 知识本地、56 知识地理、58 知识位面（需求 605，J6 470）
  ('CityDwellerPaladin', 'SkillDrop'): '27;0;51;39',
  ('CityDwellerRanger', 'SkillAdd'): '21;40;55;30',   # 技能 id：0 驯服动物、21 翻滚、27 骑术、30 察言观色、39 生存、40 收集情报、51 知识自然、52 知识地城、55 知识本地、56 知识地理、58 知识位面（需求 605，J6 470）
  ('CityDwellerRanger', 'SkillDrop'): '27;0;51;39',
  ('UrbanRanger', 'SkillAdd'): '30;55',   # 技能 id：0 驯服动物、21 翻滚、27 骑术、30 察言观色、39 生存、40 收集情报、51 知识自然、52 知识地城、55 知识本地、56 知识地理、58 知识位面（需求 605，J6 470）
  ('UrbanRanger', 'SkillDrop'): '51;52;39',
  ('Thug', 'SkillAdd'): '23;13;40;55',   # 技能 id：0 驯服动物、21 翻滚、27 骑术、30 察言观色、39 生存、40 收集情报、51 知识自然、52 知识地城、55 知识本地、56 知识地理、58 知识位面（需求 605，J6 470）
  ('WildernessRogue', 'SkillAdd'): '0;27;56;51;39',   # 技能 id：0 驯服动物、21 翻滚、27 骑术、30 察言观色、39 生存、40 收集情报、51 知识自然、52 知识地城、55 知识本地、56 知识地理、58 知识位面（需求 605，J6 470）
  ('WildernessRogue', 'SkillDrop'): '20;12;46;45;40',
  ('EnchanterSocialProficiency', 'SkillAdd'): '23;12;24;30;40',   # 技能 id：0 驯服动物、21 翻滚、27 骑术、30 察言观色、39 生存、40 收集情报、51 知识自然、52 知识地城、55 知识本地、56 知识地理、58 知识位面（需求 605，J6 470）
  ('PlanarRanger', 'SkillAdd'): '58',   # 技能 id：0 驯服动物、21 翻滚、27 骑术、30 察言观色、39 生存、40 收集情报、51 知识自然、52 知识地城、55 知识本地、56 知识地理、58 知识位面（需求 605，J6 470）
  ('Thug', 'SkillPoints'): '4',
       ('SubElfRangerL4', 'CompanionAdd'): '63',   # 需求 507（J4 ApiLevel 252）：精灵猎犬（RotW 精灵巡林客 4 级「可以选」，多一个选项；fork_companion 63）
       ('PhynxkinCompanionDruid', 'CompanionRow'): '64', ('PhynxkinCompanionRanger', 'CompanionRow'): '64',   # 猫龙（DrM）取代动物伙伴：固定 fork_companion 第 64 行（A5 的 companions.py）
       # 种族替换等级「取代」的职业特性（原书逐条查过；有对应 fork_vslot 槽的才填）：歌利亚、半兽人、暮精野蛮人，半精灵战士
       ('SubGoliathBarbarianL5', 'Replaces'): 'UNCANNY_DODGE2', ('SubGoliathBarbarianL7', 'Replaces'): 'DAMAGE_REDUCTION',
       ('SubGoliathRogueL8', 'Replaces'): 'UNCANNY_DODGE2',
       ('SubHalfOrcBarbarianL5', 'Replaces'): 'UNCANNY_DODGE2', ('SubHalfOrcBarbarianL7', 'Replaces'): 'DAMAGE_REDUCTION',
       ('SubDusklingBarbarianL1', 'Replaces'): 'FAST_MOVEMENT', ('SubDusklingBarbarianL7', 'Replaces'): 'DAMAGE_REDUCTION',
       ('SubDusklingBarbarianL11', 'Replaces'): 'BARB_GREATER_RAGE', ('SubHalfElfFighterL6', 'Replaces'): 'BONUS_6',
       # 2026-12-05 替换等级一次查完（sub_review/ 的逐条判断，抽查过）：书明写「取代」且整个槽被取代的
       ('SubHalfElfBardL1', 'Replaces'): 'COUNTERSONG',
       ('SubHalfElfFighterL2', 'Replaces'): 'BONUS_2',
       ('SubHalfOrcBarbarianL2', 'Replaces'): 'UNCANNY_DODGE',
       ('SubHalfOrcDruidL4', 'Replaces'): 'RESIST_NATURE',
       ('SubGnomeBardL1_2', 'Replaces'): 'COUNTERSONG',
       ('SubGnomeBardL3', 'Replaces'): 'INSPIRE_COMPETENCE',
       ('KoboldRangerUnderfoot', 'Replaces'): 'WOODLAND_STRIDE',
       ('SubSpellscaleBardL3', 'Replaces'): 'INSPIRE_COMPETENCE',
       ('SubDragonbloodClericL1', 'Replaces'): 'TURN_UNDEAD',
       ('SubDwarfClericL1', 'Replaces'): 'TURN_UNDEAD',
       ('SubGoliathRogueL3', 'Replaces'): 'TRAP_SENSE',
       ('SubHalflingRogueL3', 'Replaces'): 'TRAP_SENSE;TRAP_SENSE_3',
       ('SubRilkanRogueL3', 'Replaces'): 'TRAP_SENSE;TRAP_SENSE_3',
       ('SubHalfOrcPaladinL1', 'Replaces'): 'SMITE_EVIL',
       ('SubHalfOrcPaladinL3', 'Replaces'): 'AURA_COURAGE',
       ('SubHalfOrcPaladinL6', 'Replaces'): 'REMOVE_DISEASE',
       ('SubElfPaladinL5', 'Replaces'): 'SPECIAL_MOUNT',
       ('KoboldRogue8', 'Replaces'): 'UNCANNY_DODGE2',
       ('DraconicHeritage', 'Replaces'): 'FAMILIAR',
       ('SubDwarfSorcererL1', 'Replaces'): 'FAMILIAR',
       ('SubRaptoranClericL1', 'Replaces'): 'CLERIC_HEAVY_ARMOR',
       ('SubRaptoranFighterL1', 'Replaces'): 'HEAVY_ARMOR',
       ('SubRaptoranFighterL4', 'Replaces'): 'BONUS_4',
       ('SubRaptoranFighterL8', 'Replaces'): 'BONUS_8',
       ('SubElfWizardL5', 'Replaces'): 'BONUS_5',
       ('SubGnomeWizardL5', 'Replaces'): 'BONUS_5',
       ('SubGnomeWizardL10', 'Replaces'): 'BONUS_10',
       ('SubHalfElfBardL6', 'Replaces'): 'SUGGESTION',
       ('SubGnomeBardL6', 'Replaces'): 'SUGGESTION',
       ('SubDragonbornPaladinL1', 'Replaces'): 'DETECT_EVIL',
       # 2026-12-05 (2b) 收尾：资料侧能修的（整槽取代，或槽拆开）
       ('SubHalflingDruidL1', 'Replaces'): 'SPONT_SUMMON;DRU_SPONT_SUMMON',
       ('SubHalflingRogueL10', 'Replaces'): 'BONUS_10',
       ('SubRilkanRogueL10', 'Replaces'): 'BONUS_10;IMPROVED_EVASION',
       ('SubElfWizardL1', 'Replaces'): 'WIZ_SPEC_SLOT',
       ('SubRaptoranSorcererL1_2', 'Replaces'): 'FAMILIAR',
       ('SubHalflingMonkL1', 'Replaces'): 'FLURRY',
       ('SubSkarnMonkL10', 'Replaces'): 'KI_STRIKE',
       ('SubSkarnMonkL10', 'Desc'): '塑魂：从天魂者的灵魂融合表选一个（选定后不能改），塑魂者等级＝武僧等级的一半，豁免 DC 用感知，需要体质 11 以上；这个灵魂融合可以链接到手臂脉轮。',   # A12 850b7722 SHAPE、7bad309e 手臂脉轮 OPEN
       ('SubHalfElfRangerL1', 'Replaces'): 'TRACK_1',
       ('SubHalflingMonkL2', 'Replaces'): 'MONK_DEF_ARROW',
       ('SubElfWizardL3', 'Replaces'): 'WIZ_FAMILIAR',
       ('SubElfPaladinL1', 'Replaces'): 'SMITE_EVIL',
       ('SubElfRangerL10', 'Replaces'): 'FOE_10',
       ('SubRilkanRogueL1', 'Replaces'): 'ROG_SNEAK_1;ROG_SNEAK_3;ROG_SNEAK_5;ROG_SNEAK_7;ROG_SNEAK_9;ROG_SNEAK_11;ROG_SNEAK_13;ROG_SNEAK_15;ROG_SNEAK_17;ROG_SNEAK_19',
       ('SubRilkanRogueL1', 'Gives'): '28559@1;221@3;345@5;346@7;347@9;348@11;349@13;350@15;351@17;352@19',   # 书：偷袭从 3 级开始，之后照标准游荡者「1d6、再每两级加 1d6」往后推两级
       ('SubRilkanRogueL1', 'Desc'): '夹击时攻击+4（原为+2），其他鳞族盟友与你夹击同一目标也+4。取代1级偷袭：偷袭从3级才开始，3级为1d6，之后照标准游荡者进度顺延两级（5级2d6，依此类推）。',
       ('SubRilkanRogueL3', 'Desc'): '逸闻知识：可做逸闻知识检定，加值为游荡者等级加智力调整值，得知本地要人、传奇物品或重要地点的信息。取代3级陷阱感知，之后游荡者也不再获得陷阱感知。（逸闻知识检定本身尚未实装，目前只拿掉陷阱感知。）',
       # 全面排查 12-06：书上写了取代、资料 Replaces 空的补上；同效果重复的互斥
       ('ConjurerRapidSummoning', 'Replaces'): 'FAMILIAR;WIZ_FAMILIAR',
       ('EnchanterCohort', 'Replaces'): 'FAMILIAR;WIZ_FAMILIAR',
       ('EvokerEnergyAffinity', 'Replaces'): 'FAMILIAR;WIZ_FAMILIAR',
       ('IllusionistChainsOfDisbelief', 'Replaces'): 'FAMILIAR;WIZ_FAMILIAR',
       ('NecromancerSkeletalMinion', 'Replaces'): 'FAMILIAR;WIZ_FAMILIAR',
       ('DiviningEnhancedAwareness', 'Replaces'): 'FAMILIAR;WIZ_FAMILIAR;WIZ_SK_SENSE',
       ('AbjurerEnergyWard', 'Replaces'): 'FAMILIAR;WIZ_FAMILIAR',
       ('TransmuterAugmentAttribute', 'Replaces'): 'FAMILIAR;WIZ_FAMILIAR',
       ('IntuitiveMagic', 'Replaces'): 'FAMILIAR;WIZ_FAMILIAR',
       ('WizardAnimalCompanion', 'Replaces'): 'FAMILIAR;WIZ_FAMILIAR',
       ('SunMoonWizard', 'Replaces'): 'FAMILIAR;WIZ_FAMILIAR',
       ('DrakkenFamiliarWizard', 'Replaces'): 'FAMILIAR;WIZ_FAMILIAR',
       ('ArcaneEarthbond', 'Replaces'): 'FAMILIAR',
       ('DivineCompanion', 'Replaces'): 'FAMILIAR',
       ('MetamagicSpecialist', 'Replaces'): 'FAMILIAR',
       ('SorcererAnimalCompanion', 'Replaces'): 'FAMILIAR',
       ('DivinerForeknowledge', 'Replaces'): 'WIZ_SPEC_SLOT',
       ('EnchanterLastingCharm', 'Replaces'): 'WIZ_SPEC_SLOT',
       ('EvokerOvercomeResistance', 'Replaces'): 'WIZ_SPEC_SLOT',
       ('TransmuterSpellSwap', 'Replaces'): 'WIZ_SPEC_SLOT',
       ('LoreSong', 'Replaces'): 'BARDIC_KNOWLEDGE',
       ('SenseDragonblood', 'Replaces'): 'DETECT_EVIL',
       ('PenetratingAttack', 'Replaces'): 'TRAP_SENSE',
       ('WindAffinity', 'Excludes'): 'SubRaptoranClericL1_2',
       ('SubRaptoranClericL1_2', 'Excludes'): 'WindAffinity',
       ('KoboldRogue1', 'Excludes'): 'SubKoboldRogueL1',
       ('SubKoboldRogueL1', 'Excludes'): 'KoboldRogue1',
       ('EarthCompanion', 'Excludes'): 'SubGoliathDruidL6',
       ('SubGoliathDruidL6', 'Excludes'): 'EarthCompanion',
       ('WastelandFamiliar', 'Excludes'): 'AquaticFamiliar;PolarFamiliar',
       ('AquaticFamiliar', 'Excludes'): 'WastelandFamiliar;PolarFamiliar',
       ('PolarFamiliar', 'Excludes'): 'WastelandFamiliar;AquaticFamiliar',
       # 需求 453 的资料端（原书损失）
       ('SubDwarfClericL4', 'SlotLoss'): '2:1@4',
       ('SubDwarfClericL8', 'SlotLoss'): '4:1@8',
       ('SubDragonbloodClericL5', 'SlotLoss'): '3:1@5',
       ('SubDragonbloodClericL9', 'SlotLoss'): '5:1@9',
       ('SubSpellscaleBardL6', 'SlotLoss'): '2:1@6',
       ('SubAzurinClericL4', 'SlotLoss'): '2:1@4',
       ('SubDwarfSorcererL5', 'KnownLoss'): '2:1@5',
       ('SubDwarfSorcererL9', 'KnownLoss'): '4:1@9',
       ('SubDragonbloodSorcererL7', 'KnownLoss'): '1:1@7;2:1@7;3:1@7',
       ('SubRaptoranSorcererL5', 'KnownLoss'): '2:1@5',
       ('SubRaptoranSorcererL11', 'KnownLoss'): '5:1@11',
       ('SubGnomeBardL1', 'KnownLoss'): '0:2@1',
       ('SubGnomeBardL11', 'KnownLoss'): '4:1@11',
       ('SubHalfElfBardL8', 'KnownLoss'): '4:1@8',
       ('SubDragonbornPaladinL5', 'Bab'): '-1',
       ('SubDragonbornPaladinL5', 'Desc'): '无畏特殊坐骑：特殊坐骑免疫龙之气势（龙族的恐慌光环）。此替换等级的基本攻击加值比标准圣武士少 1。',
       ('SubHalfOrcDruidL6', 'UsesAdj'): '305:-1',
       ('SubAzurinClericL1', 'Counts'): '294',            # J4 ApiLevel 206：算有驱散不死的先决条件
       ('SubAzurinClericL9', 'SpontCureLevel'): '5',      # 5环以上不能换成治疗
       ('SubSkarnMonkL5', 'MonkAcLoss'): '1',            # 鳞族（Skarn）武僧5级：去掉随武僧等级增长的AC加值（感知部分留）
       ('SubHalflingDruidL5', 'WildSize'): '-1',          # 野性变身体型限制 -1 级
       ('SubHalflingDruidL5', 'UsesAdj'): '305:1',
       ('LuckyRogue', 'Replaces'): 'TRAP_SENSE',   # 书：取代标准游荡者的陷阱感知（RotW，查书 12-06）
       ('DraconicLore', 'Replaces'): 'BARDIC_KNOWLEDGE',   # 书：RotD 表 6-12 1 级用龙之逸闻知识取代逸闻知识
       ('NatureBard', 'Replaces'): 'BARDIC_KNOWLEDGE;INSPIRE_COURAGE;INSPIRE_COMPETENCE',   # UA 无名变体吟游诗人：失去逸闻知识、提振士气、提振技能（提振战力／英勇无槽）
       ('SubHalfElfRangerL4', 'ReplaceSpells'): '53>;17000>;3711>;17010>;17020>;3398>;17030>;>2081@2;>2347@3;>2890@4',   # 453③：RoD 街头魔法（查书，部分法术 spells.2da 无对应行，略）
       ('SubGnomeRangerL8', 'ReplaceSpells'): '3>;3711>;>3208@2;>90@2;>88@4;>127@4',   # 453③：RoS 侏儒巡林客 8 级（书只说三换三，不配对；风墙术／误导术／问道自然／树行术无行）
       ('RavenloftTurnCleric', 'Desc'): '鸦阁驱散：被驱散本会被摧毁的不死改为逃离（10轮，速度加倍），只有被困住才被摧毁。驱散一个不死生物都没影响时，立刻改用相反的方式重掷一次（善良或中立改斥喝，邪恶改驱散）；不论成败都要做一次 10% 的黑暗力量检定。',
       ('SubDragonbloodClericL9', 'Desc'): '能量支持：支付当天一次驱散能量（或驱散亡灵）次数，作为直觉动作，在受到所选能量类型的攻击伤害时，每3点伤害治疗1点；超出最大生命值的部分变成临时生命值，至多1小时；此时对该能量效果的豁免自愿失败。目前使用时不扣驱散次数（尚未实装）。',
       ('SpellSenseBarbarian', 'Desc'): '法术感知：对法术的闪避AC加值+1，之后每3级再+1（随野蛮人等级成长），算闪避加值；与游荡者的法术感知相加。需奥秘知识1级。',
       ('SpellSenseRogue', 'Desc'): '法术感知：对法术的闪避AC加值+1，之后每3级再+1（随游荡者等级成长），算闪避加值；与野蛮人的法术感知相加。需奥秘知识1级。',
  ('SoulwarpStrike', 'Desc'): '扭魂打击：取代1级武僧额外专长。超自然能力，攻击前宣告（自由动作，每轮一次）：本轮下一次徒手攻击命中时，活物强韧豁免（DC 10＋角色等级一半＋感知调整值），失败恶心1轮，成功反胃1轮；打空就浪费。构装与不死不受影响。每日次数＝武僧等级。需奥秘知识1级。',
       ('DomainAccess', 'DomainGive'): '*',   # 463：玩家自选一个牧师域（J4 ApiLevel 81）
       ('DomainAccess', 'Pick'): 'DOMAIN',
       ('SubDragonbloodSorcererL4', 'Pick'): 'SPELL:3',   # 453：玩家选一个已知非最高环法术变每日3次类法术能力，引擎算损失
       ('DomainAccess', 'Desc'): '领域使用：术士5级取代新学已知法术。玩家选一个牧师域（须是所信神的领域），获得该域神授能力，并获得该域法术。选域与神授能力已实装。尚未实作：每个能施展的法术环位少一个已知法术（目前不扣）；术士没有领域位，「每个能施展的法术环位每天可施展一次该域法术」的次数是否照书生效还没确认。需奥秘知识。',
       ('SubDragonbloodSorcererL4', 'Desc'): '类法术能力：玩家从已知法术中选一个非最高环的法术，变成每天3次的类法术能力（施法者等级＝术士等级）；该环已知法术少一个，该环与高一环各少一个法术位；每次能用新法术环位时可改选。需昂贵材料、经验值或器材的法术不能选。',
       ('SubAzurinClericL1', 'Replaces'): 'TURN_UNDEAD',
       ('SubAzurinClericL1', 'Desc'): '引导魂能：自由动作，每轮一次，得到魅力调整值与牧师等级一半中较小者（至少1）点临时魂能素，持续1轮；每天3＋魅力调整值次。取代驱散不死（原书仍算驱散不死的前提与次数，本作目前不再有驱散不死专长）。需开启魂能。',
       ('SubAzurinClericL4', 'Desc'): '魂触武器：移动动作，武器算作与自己阵营相同的阵营武器（中立者不能用），持续3＋牧师等级一半轮，投入的魂能素对反阵营生物加伤；每天3＋魅力调整值次。取代4级额外的2环法术位（从牧师 4 级起每天少一个 2 环法术位）。需开启魂能。',
       ('SubAzurinClericL9', 'Desc'): '分配魂能：标准动作，牺牲一个5环以上法术位，自己与30尺内盟友得到等于环数的魂能素至你下回合结束；没有魂能池的盟友每点恢复1生命值。取代5环以上自发施放治疗（尚未去掉：目前没有取代任何位，仍可自发施放治疗）。需开启魂能。',
       ('DeathsRuin', 'Desc'): '死亡崩坏：游荡者3级失去陷阱感知及其后续优势（不是寻找陷阱）。可对不死生物偷袭，但偷袭骰数减半（向下取整，至少1骰）。超自然能力。',
       ('HolyStalker', 'Desc'): '神圣潜行者：非邪恶游荡者10/13/16/19级之一失去削弱攻击。符合偷袭条件时攻击不死生物，每个偷袭骰改对其造成2点正能量伤害（致命攻击骰仍照掷）。超自然能力。',
       ('PenetratingAttack', 'Desc'): '穿透攻击：游荡者替换等级。偷袭对免疫偷袭的生物（不死、构装、软泥）仍然有效，但偷袭骰数减半（向下取整，至少1骰）。取代陷阱感知。',
       ('SubHalflingRogueL1', 'Desc'): '远程偷袭：远程偷袭多1d6，近战偷袭少1d6（至少还剩1骰）。取代1级偷袭的近战部分。',
       ('SubAzurinClericL1', 'SpellAlign'): '1',   # 魂裔牧师：失去使用与自身阵营不符法术的能力
       ('ElementalCompanion', 'CompanionList'): '66;67;68;69',   # A11：fork_companion 风66 土67 水68 火69
       ('BoarTotemRage', 'Excludes'): 'TotemApe;TotemBear;TotemDragon;TotemEagle;TotemHorse;TotemLion;TotemSerpent;TotemWolf;SpiritTotemBear;SpiritTotemEagle;SpiritTotemFox;SpiritTotemLion;SpiritTotemWolf',
       ('BoarTotemRage', 'Replaces'): 'FAST_MOVEMENT;UNCANNY_DODGE;UNCANNY_DODGE2;TRAP_SENSE',
       ('BoarTotemRage', 'Gives'): '28861@1;28517@7;28862@10;28863@13;28864@16;28865@19',
       ('BoarTotemRage', 'Desc'): '野猪图腾：3级起狂暴多持续2轮；7级起伤害减免比一般野蛮人高1（7级2/-，之后每3级+1）。放弃快速移动、直觉闪避、陷阱感知与精通直觉闪避。（尚未实作：狂暴时视为有死硬）',
       ('BerserkerStrength', 'Gives'): '28519@1',
       ('DungeonCrasher', 'TrapGuard'): '2:2;6:4', ('DungeonCrasher', 'BreakStr'): '2:5;6:10', ('DungeonCrasher', 'WallSlam'): '2:4d6x2;6:8d6x3',   # 606（J3）
       ('ShieldOfBlades', 'Desc'): '剑刃之盾：放弃闪避加值。5级起，两手各持一把轻型武器时 AC 盾牌加值+2，10、15、20级各再+1。（尚未实作：原书要在本回合用至少两把轻型武器攻击过才生效，目前持着就算）',
       ('TotemManifestWolf', 'Gives'): '2569@7;29058@7',   # 614：追踪专长＋生存 +2
       ('HunterDruid', 'Gives'): '2569@1;28940@1;28941@1;28942@1',
       ('BerserkerStrength', 'Desc'): '狂战士之力：失去狂暴。现有生命值低于5×野蛮人等级时自动生效：力量+4、豁免+2、AC-2；11级力量+6、豁免+3，20级力量+8、豁免+4。没有次数限制。（尚未实作：伤害减免2/-（11级3/-、20级4/-）与生效期间等同狂暴的行动限制）',
       ('SubHalflingTotemistL8', 'Desc'): '快速移动：穿轻甲或不穿甲且轻载时，陆地速度+10尺。（尚未实作：图腾脉轮重新链接延到12级）',
       ('SubHalfOrcBarbarianL2', 'Desc'): '冲锋命中+4，防御等级 -4。',
       ('SubHalfOrcBarbarianL2', 'Name'): '鲁莽重复_(Su) 冲锋命中',   # A：繁体「衝」字型表没有，试建缺字检查停下
       ('DraconicHeritage', 'SkillAdd'): '19',   # 书上：加使用魔法装置为本职技能（奥术洞悉的加值是知识（奥秘）＝Lore 7，见 manual11 fork_feat_skill）
  ('DraconicHeritage', 'Desc'): '替换等级（取代魔宠）：得到专长「龙之血脉」；奥术洞悉：知识（奥秘）+2_洞察加值（每取一个龙血术士替换等级再叠_+2，4_级共_+4、7_级共_+6）；使用魔法装置成为本职技能。（尚未实作：本职技能的增减）',
       ('SubDragonbloodSorcererL4', 'Desc'): '类法术能力：玩家从已知法术中选一个非最高环的法术，变成每天3次的类法术能力（施法者等级＝术士等级）；该环已知法术少一个，该环与高一环各少一个法术位；每次能用新法术环位时可改选。需昂贵材料、经验值或器材的法术不能选。奥术洞悉：知识（奥秘）洞察加值再 +2。',
       ('SubDragonbloodSorcererL7', 'Desc'): '额外已知法术：按善恶选4个法术（每个 1～3 环，已知法术少 1 个对应环）。奥术洞悉：知识（奥秘）洞察加值再 +2。',
       # F8 转群友回报（2026-12-06）：战斗术士／健壮术士 1 级选一种军用武器擅长（PickTable，PickFree＝跳过专长先决）
       ('CombatSorcerer', 'PickTable'): 'ow_pick_sor_battle', ('CombatSorcerer', 'PickGroup'): '战斗术士的军用武器擅长', ('CombatSorcerer', 'PickCount'): '1', ('CombatSorcerer', 'PickFree'): '1',
       ('CombatSorcerer', 'Desc'): '术士变体：生命骰 d8，基本攻击加值取牧师（3/4），威吓取代唬骗为本职技能，1级获得轻甲擅长与一件所选军用轻武器或单手武器的擅长（升级时从清单选），穿轻甲施术士法术无奥术失败率；每日法术每环 -1，已知法术每环 -1（至少1）。尚未实作：链甲衫（穿轻甲施法）的奥术失败率处理。',
       ('StalwartSorcerer', 'PickTable'): 'ow_pick_sor_stalwart', ('StalwartSorcerer', 'PickGroup'): '健壮术士的武器擅长与武器专攻', ('StalwartSorcerer', 'PickCount'): '2', ('StalwartSorcerer', 'PickFree'): '1',
       ('StalwartSorcerer', 'Desc'): '健壮术士：术士 1 级最高环可知法术数量减 1（至少为 1），每术士等级额外 +2 生命。另选一种近战军用武器：得到该武器的军用武器擅长与武器专攻（共选 2 项，请选同一种武器的擅长与专攻）。需知识（奥秘）1 级。尚未实作：该武器本身不会发给你；擅长与专攻是否同一种武器、最高环已知法术 -1，都不检查（接口需求 479）。',
       # 种族替换等级的生命骰以种族书为准（清点-B 第 8 栏），DS 填成了职业骰
       # DS 第五輪留空的种族行（空＝任何种族都能选，错）：法鳞、歌利亚、龙血
       ('DraconicLore', 'Races'): '265', ('MountainStoutness', 'Races'): '55', ('DraconicHeritage', 'Races'): '266',
       ('GnomeFoe', 'Hd'): '8', ('ElfFoe', 'Hd'): '6', ('KoboldFoe', 'Hd'): '8',
       ('HeavyArmorTrainingDeep', 'Hd'): '12', ('MountainStoutness', 'Hd'): '8', ('SmallStature', 'Hd'): '6'}   # 19 是 UseMagicDevice，法术学是 16

def rd(p):
    if not os.path.exists(p): return None, []
    L = [l.rstrip('\r\n') for l in open(p, encoding='utf-8') if l.strip()]
    h = L[1].split(); rows = []
    for l in L[2:]:
        t = re.findall(r'"[^"]*"|\S+', l)
        rows.append(t[1:])
    return h, rows

def wr(name, h, rows):
    out = ['2DA V2.0', '', '  ' + ' '.join(h)]
    for i, r in enumerate(rows):
        out.append(' '.join([str(i)] + [x if x else '****' for x in r]))
    open(os.path.join(OUT, name), 'w', encoding='utf-8', newline='\n').write('\n'.join(out) + '\n')

def merge(name, key):
    h1, r1 = rd(os.path.join(HERE, name + '.2da'))
    h2, r2 = rd(os.path.join(DS, name + '.draft.2da'))
    h3, r3 = rd(os.path.join(HERE, 'manual', name + '.2da'))
    h4, r4 = rd(os.path.join(HERE, 'manual2', name + '.2da'))
    h5, r5 = rd(os.path.join(HERE, 'manual3', name + '.2da'))
    EX = [rd(os.path.join(HERE, 'manual%d' % i, name + '.2da')) for i in range(4, 14)]
    h = list(h1 or h2 or h3 or h4)
    for c in (h2 or []) + (h3 or []) + (h4 or []) + (h5 or []) + [c for hx, _ in EX for c in (hx or [])]:
        if c not in h: h.append(c)
    rows, seen = [], {}
    for hh, rr in ((h1, r1), (h3, r3), (h4, r4), (h5, r5)) + tuple(EX) + ((h2, r2),):
        for r in rr:
            d = dict(zip(hh, r)); k = tuple(d.get(c) for c in key)
            if k in seen:
                if seen[k] != d: print('冲突', name, k)
                continue
            seen[k] = d
            rows.append([d.get(c, '****') for c in h])
    return h, rows

h, rows = merge('fork_vslot', ('Class', 'Slot'))
wr('fork_vslot.2da', h, rows)
h, rows = merge('fork_variant', ('Label',))
# 需求 453（J4 zh-api-cast，ApiLevel 66）：法术位／已知法术损失与每日次数加减的选填栏
for _c in ('SlotLoss', 'KnownLoss', 'UsesAdj', 'Pick', 'Counts', 'MonkAcLoss', 'WildSize', 'SpontCureLevel', 'CompanionAdd', 'TrapGuard', 'BreakStr', 'WallSlam', 'DisarmSeconds', 'SpecialistSlots', 'ExtraOpposed', 'TopSlots', 'SpecialtyDescriptor', 'SpecialtySubschool', 'NoSpecialist', 'Repeat', 'SunMoon', 'TransmuteMemory'):
    if _c not in h:
        h.append(_c); [r.append('****') for r in rows]
# 需求 418：龙裔圣武士 5 级龙驹坐骑选了就设字符串变量（Q 的 zh_dk_summon）
if 'SetLocal' not in h:
    h.append('SetLocal'); [r.append('****') for r in rows]
for r in rows:
    if r[0] == 'SubDragonbornPaladinL5': r[h.index('SetLocal')] = 'string:X3_PALMOUNT_SUMMONOVR=zh_dk_summon'
for r in rows:
    for (lab, c), v in FIX.items():
        if r[0] == lab: r[h.index(c)] = v.replace(' ', '_')   # 2da 按空白切栏：空格写成 _（建置转回空格）
DESC_ADD = [
    ('选域已实装，域法术次数与已知法术损失的细节未逐项验证。', '选域已实装。尚未实作：每个法术环位少一个已知法术（目前不扣）；域法术每环每天一次的施放方式也还没确认。'),
    ('（该法术位的损失尚未实装）', '（从牧师 4 级起每天少一个 2 环法术位）'),
    ('（驱散失败后花 10% 力量检定代价再试斥喝，未建模。）', '驱散一个不死生物都没影响时，立刻改用相反的方式重掷一次（善良或中立改斥喝，邪恶改驱散）；不论成败都要做一次 10% 的黑暗力量检定。'),
    ('选域已实装，域法术次数与已知法术损失的细节未逐项验证。', '选域已实装。尚未实作：每个法术环位少一个已知法术（目前不扣）；域法术每环每天一次的施放方式也还没确认。'),
    ('军用武器擅长(战锤)且伤害+2;须信战锤神(如摩拉丁)', '军用武器擅长(战锤)且伤害+2;须信战锤神(如摩拉丁)（代价：从本职业 4 级起每天少 1 个 2 环法术位。）'),
    ('接地施土描述符法术CL+1', '接地施土描述符法术CL+1（代价：从本职业 8 级起每天少 1 个 4 环法术位。）'),
    ('接地且目标接地:法术射程+50%、豁免DC+1', '接地且目标接地:法术射程+50%、豁免DC+1（代价：从本职业 5 级起 2 环已知法术少 1 个。）'),
    ('接地休息则Con调整可加到Cha决定额外法术位', '接地休息则Con调整可加到Cha决定额外法术位（代价：从本职业 9 级起 4 环已知法术少 1 个。）'),
    ('加入舞光术/幻音术/魔法伎俩', '加入舞光术/幻音术/魔法伎俩（代价：从本职业 1 级起戏法少 2 个。）'),
    ('加入七彩喷射/愚者之触/魅影杀手', '加入七彩喷射/愚者之触/魅影杀手（代价：从本职业 11 级起 4 环已知法术少 1 个。）'),
    ('加入命令术/诚实之域/传讯术', '加入命令术/诚实之域/传讯术（代价：从本职业 8 级起 4 环已知法术少 1 个。）'),
    ('召唤自然盟友之动物力量体质+4', '召唤自然盟友之动物力量体质+4（代价：野性变身每日次数少 1。）'),
    ('造风术/风讯术/风墙术入表', '造风术/风讯术/风墙术入表（代价：从本职业 5 级起 2 环已知法术少 1 个。）'),
    ('空中可在施法前後移动', '空中可在施法前後移动（代价：从本职业 11 级起 5 环已知法术少 1 个。）'),
    ('暗示DC+2', '暗示DC+2（代价：从本职业 6 级起每天少 1 个 2 环法术位。）'),
    ('按善恶选4个法术', '按善恶选4个法术（代价：从本职业 7 级起 1 环已知法术少 1 个；从本职业 7 级起 2 环已知法术少 1 个；从本职业 7 级起 3 环已知法术少 1 个。）'),
    ('能量墙', '能量墙（代价：从本职业 5 级起每天少 1 个 3 环法术位。）'),
    ('能量支持：支付当天一次驱散能量（或驱散亡灵）次数，作为直觉动作，在受到所选能量类型的攻击伤害时，每3点伤害治疗1点；超出最大生命值的部分变成临时生命值，至多1小时；此时对该能量效果的豁免自愿失败。目前使用时不扣驱散次数（尚未实装）。', '能量支持：支付当天一次驱散能量（或驱散亡灵）次数，作为直觉动作，在受到所选能量类型的攻击伤害时，每3点伤害治疗1点；超出最大生命值的部分变成临时生命值，至多1小时；此时对该能量效果的豁免自愿失败。目前使用时不扣驱散次数（尚未实装）。（代价：从本职业 9 级起每天少 1 个 5 环法术位。）'),
    ('（该法术位的损失尚未实装）', '（从牧师 4 级起每天少一个 2 环法术位）'),
]
for r in rows:   # T 的说明改字（A类改字-逐段.tsv，源檔写 G11 的）：整句相同才换
    d = r[h.index('Desc')]
    for a, b in DESC_ADD:
        if d == a.replace(' ', '_'): r[h.index('Desc')] = b.replace(' ', '_')
# T 的说明改字：种族替换等级的法术位／已知法术／次数代价（SlotLoss／KnownLoss／UsesAdj 已实装），接在说明后面
DESC_SUFFIX = {'SubDwarfClericL4': '（代价：从本职业 4 级起每天少 1 个 2 环法术位。）',
    'SubDwarfClericL8': '（代价：从本职业 8 级起每天少 1 个 4 环法术位。）',
    'SubDwarfSorcererL5': '（代价：从本职业 5 级起 2 环已知法术少 1 个。）',
    'SubDwarfSorcererL9': '（代价：从本职业 9 级起 4 环已知法术少 1 个。）',
    'SubGnomeBardL1': '（代价：从本职业 1 级起戏法少 2 个。）',
    'SubGnomeBardL11': '（代价：从本职业 11 级起 4 环已知法术少 1 个。）',
    'SubHalfElfBardL8': '（代价：从本职业 8 级起 4 环已知法术少 1 个。）',
    'SubHalfOrcDruidL6': '（代价：野性变身每日次数少 1。）',
    'SubRaptoranSorcererL5': '（代价：从本职业 5 级起 2 环已知法术少 1 个。）',
    'SubRaptoranSorcererL11': '（代价：从本职业 11 级起 5 环已知法术少 1 个。）',
    'SubSpellscaleBardL6': '（代价：从本职业 6 级起每天少 1 个 2 环法术位。）',
    'SubDragonbloodSorcererL7': '（代价：从本职业 7 级起 1 环已知法术少 1 个；从本职业 7 级起 2 环已知法术少 1 个；从本职业 7 级起 3 环已知法术少 1 个。）',
    'SubDragonbloodClericL5': '（代价：从本职业 5 级起每天少 1 个 3 环法术位。）',
    'SubDragonbloodClericL9': '（代价：从本职业 9 级起每天少 1 个 5 环法术位。）'}
for r in rows:
    sf = DESC_SUFFIX.get(r[0])
    if sf and not r[h.index('Desc')].endswith(sf.replace(' ', '_')): r[h.index('Desc')] += sf.replace(' ', '_')
import desc_tail_zh
sys.path.insert(0, os.path.join(HERE, '..', '..', 'new_classes')); import g11_zh  # A 的 g11_zh.V 已整格覆盖 Desc 的变体不用在这里译
_missing = desc_tail_zh.missing([(r[0], r[h.index('Desc')]) for r in rows if not (g11_zh.V.get(r[0]) and g11_zh.V[r[0]][1])])
assert not _missing, '说明里有英文注释却没有译文（补 desc_tail_zh.py）：%s' % _missing
for r in rows: r[h.index('Desc')] = desc_tail_zh.apply(r[0], r[h.index('Desc')])
# 说明随实作更新（工作流 §21）：子串替换，Desc 里空格是 _
_REPL = {l: [('本职技能四换一：失去骑术，改以翻滚为本职技能。', '本职技能四换四：失去驯服动物、知识（自然）、生存与骑术，改以收集情报、知识（本地）、察言观色与翻滚为本职技能。')] for l in ('CityDwellerBarbarian', 'CityDwellerDruid', 'CityDwellerFighter', 'CityDwellerPaladin', 'CityDwellerRanger')}
_REPL['EnchanterSocialProficiency'] = [('(收集信息无对应技能)', '、收集情报')]
_REPL['UrbanSense'] = [('察言观色检定_+2。', '察言观色与知识（本地）检定_各_+2。')]
_REPL['Thug'] = [('加入唬骗与手上功夫为本职技能。', '加入唬骗、手上功夫、收集情报与知识（本地）为本职技能；每级_4+智力调整值技能点。')]
_REPL['WildernessRogue'] = [('加入驯养动物(动物共鸣)与骑术为本职技能；', '失去破译文字、伪造、收集情报；加入驯养动物(动物共鸣)、骑术、知识（地理、自然）与生存为本职技能；')]
_REPL['UrbanRanger'] = [('加入察言观色为本职技能，', '加入察言观色与知识（本地）为本职技能，失去知识（自然、地城）与生存，')]
_REPL['SubGoliathBarbarianL1'] = [('AC和命中-1', 'AC和命中-1（尚未实作：体型本身不会变成大型，触及与武器尺寸不变）')]
_REPL['HolyStrike'] = [('replaces_ki_strike_(magic).', 'replaces_ki_strike_(magic).（尚未实作：徒手攻击算善良以破伤害减免）')]
_REPL['ArcaneEarthbond'] = [('replaces_the_familiar.', 'replaces_the_familiar.（DR 已实作；警觉专长未给。）')]
_REPL['RockSkin'] = [('replaces_barbarian_damage_reduction.', 'replaces_barbarian_damage_reduction.（尚未实作：10、13、16、19 级各 +2 的增长）')]
_REPL['SubGoliathBarbarianL7'] = [('10/13/16/19級再+2', '10/13/16/19級再+2（尚未实作：随等级增长，目前只有基本 DR2）')]
_REPL['SubDwarfSorcererL1'] = [('DR1/精金', 'DR1/精金（尚未实作：警觉专长）')]
for _l in ('SpellSenseBarbarian', 'SpellSenseRogue'): _REPL[_l] = [('算闪避加值', '算闪避加值（尚未实作：随等级成长，目前只有固定 +1）')]
_REPL['SubTieflingIncarnateL3'] = [('非明亮区域隐蔽_20%', '魂能光辉期间，在非明亮照明区隐蔽_20%')]
_REPL['PlanarRanger'] = [('加入知识(位面)与位面语言为本职技能；', '加入知识(位面)为本职技能（位面语言尚未实作）；')]
_REPL['SubHalfElfRangerL1'] = [('8級收集信息30分鐘無-5', '8級收集信息30分鐘無-5（尚未实作，待接口_605：收集情报30分钟免罚）')]
for _l, _c, _n in (('PrestigePaladin', 572, '进阶圣武士'), ('PrestigeRanger', 573, '进阶巡林客'), ('PrestigeBard', 574, '进阶诗人')):
    for r in rows:
        if r[0] == _l: r[h.index('Desc')] += '（整个职业的替换已做成独立职业「%s」（职业行_%d），本变体只是旧标记，不再起作用）' % (_n, _c)
for r in rows:
    for _o, _n in _REPL.get(r[0], []):
        if _o.replace(' ', '_') in r[h.index('Desc')]: r[h.index('Desc')] = r[h.index('Desc')].replace(_o.replace(' ', '_'), _n.replace(' ', '_'), 1)
import pending_if  # 缺引擎能力的变体：说明里「（尚未实作：」改成「（尚未实作，待接口 NNN：」（工作流 §16、§21）
_pif = pending_if.build_map()
import csv as _csv
_RS = {x[0]: x[3] for x in _csv.reader(open(os.path.join(HERE, '變體還原狀態.tsv'), encoding='utf-8'), delimiter='	') if len(x) > 3}
for r in rows:
    _n = _pif.get(r[0]); _d = r[h.index('Desc')]
    if _n and '（尚未实作：' in _d and '待接口' not in _d: r[h.index('Desc')] = _d.replace('（尚未实作：', '（尚未实作，待接口_%d：' % _n, 1)
    elif _n and '待接口' not in _d and '尚未实作' not in _d and not (g11_zh.V.get(r[0]) and g11_zh.V[r[0]][1]):
        _st = _RS.get(r[0])
        if _st == 'NONE': r[h.index('Desc')] = _d + '（尚未实作，待接口_%d：整项效果）' % _n
        elif _st == 'PART': r[h.index('Desc')] = _d + '（部分尚未实作，待接口_%d）' % _n
wr('fork_variant.2da', h, rows)
for n in ('fork_feat_hit', 'fork_feat_skill', 'fork_foe'):
    h, rows = merge(n, ('Feat', 'BaseItems') if n == 'fork_feat_hit' else ('Feat', 'Race') if n == 'fork_foe' else ('Feat', 'Skill', 'Cond', 'Versus'))
    wr(n + '.2da', h, rows)
for n in ('fork_feat_ability', 'fork_feat_speed', 'fork_feat_terrain'):
    h, r = rd(os.path.join(HERE, n + '.2da')); wr(n + '.2da', h, r)
for f in sorted(os.listdir(os.path.join(HERE, 'manual'))):
    n = f[:-4]
    if f.endswith('.2da') and not os.path.exists(os.path.join(OUT, f)):
        h, r = rd(os.path.join(HERE, 'manual', f)); wr(f, h, r)
for n in ('fork_extraslot', 'fork_spellcl'):
    h, r = rd(os.path.join(HERE, 'manual2', n + '.2da')); wr(n + '.2da', h, r)
# 其余 DS 表原样带过来（只有 DS 有）
for f in sorted(os.listdir(DS)):
    m = re.fullmatch(r'(fork_.+|cls_.+)\.draft\.2da', f)
    if m and m.group(1) not in ('fork_vslot', 'fork_variant', 'fork_feat_hit', 'fork_feat_skill', 'fork_foe', 'fork_grapplemod'):
        h, r = rd(os.path.join(DS, f)); wr(m.group(1) + '.2da', h, r)

h, rows = merge('fork_grapplemod', ('Feat', 'Check', 'HoldOnly')); wr('fork_grapplemod.2da', h, rows)
h, rows = merge('fork_spelllist', ('Feat', 'Spell', 'ToClass')); wr('fork_spelllist.2da', h, rows)
h, rows = merge('fork_feat_save', ('Feat', 'SaveType')); wr('fork_feat_save.2da', h, rows)
h, rows = merge('fork_featbonus', ('Feat', 'Kind')); wr('fork_featbonus.2da', h, rows)
# ---- 第二轮抽查后的处理（DS 其他表语义不符，不交付；见 打包需求-G11.md）----
BASEDIR = r'E:\Claude\Openwinter\專案資料\prc8-src\nwn\nwnprc\DocGen\trunk\base_nwn_files'
def norm(x): return re.sub(r'[^a-z0-9]', '', x.lower())
# fork_spelllist 的 Spell 必须是 spells.2da 行号，DS 写了标签：按标签查回行号
hs, rs = rd(os.path.join(BASEDIR, 'spells.2da')); li = hs.index('Label')
lab2row = {}
for i, r in enumerate(rs):
    lab2row.setdefault(norm(r[li]), i)
h, rows = rd(os.path.join(OUT, 'fork_spelllist.2da')); si = h.index('Spell'); out = []; miss = []
for r in rows:
    k = norm(r[si])
    if r[si].isdigit(): out.append(r)
    elif k in lab2row: r[si] = str(lab2row[k]); out.append(r)
    else: miss.append(r[si])
wr('fork_spelllist.2da', h, out)
print('spelllist 行', len(out), '查不到的法术标签', miss)
# 不交付：占位或语义不符（条件性加值被写成无条件、NEED／unsure 占位、类型对不上）
for n in ('fork_aura', 'fork_companion', 'fork_form', 'fork_natac', 'fork_resist'):
    f = os.path.join(OUT, n + '.2da')
    if os.path.exists(f): os.replace(f, os.path.join(OUT, n + '.不交付.2da'))
h, rows = rd(os.path.join(OUT, 'fork_feat_save.2da'))
wr('fork_feat_save.2da', h, [r for r in rows if r[0] not in ('28509', '28510', '28490')])
# 山岭气概：强韧 +4 是 fork_featbonus 的 FORT，不是 fork_feat_save 的豁免类型
hh, rr = rd(os.path.join(OUT, 'fork_featbonus.2da')); wr('fork_featbonus.2da', hh, rr + [['28510', 'FORT', '4']])
# 自发神术：已知法术「像术士一样」→ 直接用本模组术士的已知表
hb, rb = rd(os.path.join(BASEDIR, 'cls_spkn_sorc.2da')); wr('cls_spkn_spontdiv.2da', hb, [r[:len(hb)] for r in rb])

# 专长 tsv
# 有按钮的变体专长：说明照法术行（spells/gen_rows.py）
FEATDESC = {'29095': '迅捷动作，选强酸、寒冷、电击或火焰：本轮下一次徒手攻击命中时额外造成1d6该能量伤害（5级2d6，之后每5级+1d6），打空就浪费。每日次数＝武僧等级。', '29082': '超自然能力，攻击前宣告（自由动作，每轮一次）：本轮下一次徒手攻击命中时，活物强韧豁免（DC 10＋角色等级一半＋感知调整值），失败恶心1轮，成功反胃1轮；打空就浪费。构装与不死不受影响。每日次数＝武僧等级。', '29118': '标准动作吟唱（耗一次吟游诗人歌曲），至多3轮：30尺内听得到的敌人施展有语言成分的法术有20%失败率。', '28534': '标准动作：智力调整值的偏斜AC与同值的抗力豁免加值，持续1分钟，直到第一次被攻击或第一次掷豁免为止（那一次仍有加值）。每日1次，每高5级多1次。', '28537': '超自然能力，施法前的自由动作：下一个带能量描述语的法术改用所选能量。每5级每日1次。', '29062': '类法术能力：接触治疗，从医疗之池扣点（活物只扣缺的生命值；对不死生物是正能量伤害）。', '29031': '超自然能力，自由动作：2分钟内，近战击中你的生物受1d6火焰伤害（13级2d6，18级5d6）。持续中再用一次可熄灭。长触及武器打你的不受伤。', '28520': '超自然能力，自由动作：武器在穿透伤害减免时视为你的一种阵营。每用一次换到下一种，最后一次关闭。', '29023': '整轮动作：以最高攻击加值攻击一次，到下一轮前闪避AC+2（11级+4，16级+6）。', '29025': '整轮动作：以最高攻击加值攻击一次；这一击与下一轮前的其他攻击伤害加倍。', '29028': '整轮动作：徒手或用武僧武器攻击一次，攻击-2（5级-1，9级无减值）；命中则伤害加倍，下一轮前的其他伤害也加倍。震慑拳DC+2与11级的两次攻击尚未实作。', '29026': '标准动作：30尺内智力3以上的盟友获得等于元戎等级的临时生命值（生命不到一半者加倍），持续每级1分钟。', '29068': '每日3次：与动物和植物交谈，持续每游侠等级1分钟；对着动物或植物使用会立刻问到它知道的事。', '29122': '自由动作：设定偷袭龙时牺牲几个偷袭骰来推迟它的喷吐（每用一次多2个，最多10个，再用关闭）。', '29044': '设置日月法术位里的两个法术。', '28540': '每日1次：放弃一部分已准备的法术，换成总环级不超过它们的其他法术。', '29063': '超自然能力，直觉动作：基础意志豁免降为+0，其数值改加到防护等级，到下一轮开始前。', '29064': '超自然能力，直觉动作：基本攻击加值减半，减去的数值加到意志豁免，到下一轮开始前。', '29091': '超自然能力，每日3次：颤动感知5尺（10级20尺，15级30尺），持续每职业等级1轮。', '29059': '超自然能力，每日1次，迅捷动作：持续野蛮人等级一半的轮数，获得黑暗视觉、看见隐形生物、搜索与侦察+2。', '29057': '超自然能力：30尺内生物意志豁免（DC 10+野蛮人等级一半+力量调整值），失败则战栗，持续野蛮人等级轮。', '29108': '直觉动作：20尺内盟友的一种豁免加上你的魅力调整值（神恩），持续1轮。选强韧、反射或意志。'}
def tsv(p): return [l.rstrip('\r\n').split('\t') for l in open(p, encoding='utf-8') if l.strip()] if os.path.exists(p) else [['']]
mine = tsv(os.path.join(HERE, 'g11_feats.tsv')) + tsv(os.path.join(HERE, 'manual', 'feats.tsv'))[1:] + tsv(os.path.join(HERE, 'manual2', 'feats.tsv'))[1:] + tsv(os.path.join(HERE, 'manual3', 'feats.tsv'))[1:] + sum([tsv(os.path.join(HERE, 'manual%d' % i, 'feats.tsv'))[1:] for i in range(4, 14)], []); ds = tsv(os.path.join(DS, 'feats.draft.tsv'))
exec(open(os.path.join(HERE, 'en_names.py'), encoding='utf-8').read())
seen = {}; out = [ds[0]]
for r in mine[1:] + ds[1:]:
    if r[0] in seen: continue
    r = [x.strip() for x in r]
    if r[0].isdigit() and int(r[0]) >= 28560 and len(r) >= 7 and r[6] == 'NEED': r[6] = ''   # 仅标记专长，不需要法术
    if r[0].isdigit() and int(r[0]) in EN and re.fullmatch(r'[A-Za-z0-9]+', r[1]): r[1] = EN[int(r[0])]
    if r[0] in FEATDESC and len(r) > 3: r[3] = FEATDESC[r[0]]
    if r[0] in ('28534', '28537') and len(r) >= 7: r[6] = ''   # 已有法术（feat_cols.tsv）
    seen[r[0]] = 1; out.append(r + [''] * (len(ds[0]) - len(r)))
open(os.path.join(OUT, 'feats.tsv'), 'w', encoding='utf-8', newline='\n').write('\n'.join('\t'.join(r) for r in out) + '\n')
print('merged 完成：专长', len(out) - 1)
# 批次 manual4..9 的其余效果表：并进 merged/（表头取并集，整行相同不重复）
for i in range(4, 14):
    d = os.path.join(HERE, 'manual%d' % i)
    if not os.path.isdir(d): continue
    for f in sorted(os.listdir(d)):
        if not f.endswith('.2da') or f in ('fork_variant.2da', 'fork_vslot.2da'): continue
        h, r = rd(os.path.join(d, f))
        oh, orows = rd(os.path.join(OUT, f))
        H = list(oh or h)
        for c in h:
            if c not in H: H.append(c)
        rows, seen = [], set()
        for hh, rr in ((oh, orows), (h, r)):
            for x in rr:
                d2 = dict(zip(hh or [], x)); row = [d2.get(c, '****') for c in H]
                if tuple(row) in seen: continue
                seen.add(tuple(row)); rows.append(row)
        wr(f, H, rows)
# 合并后接着算还原度标签（Restore 栏），免得每次重新产生都掉
import subprocess
subprocess.run([sys.executable, '-X', 'utf8', '-I', '-B', os.path.join(HERE, 'restore_tag.py')], check=True)

# 成品文字一律简体（草稿里有繁体行）
exec(open(os.path.join(HERE, 't2s.py'), encoding='utf-8').read())
for _f in ('fork_variant.2da', 'feats.tsv'):
    _p = os.path.join(OUT, _f)
    _s = open(_p, 'rb').read().decode('utf-8')
    open(_p, 'wb').write(t2s(_s).encode('utf-8'))
