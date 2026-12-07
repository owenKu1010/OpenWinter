# -*- coding: utf-8 -*-
"""G11 NONE／PART 变体缺的引擎能力分组（12-07 主控要求，工作流 §16）。
GROUPS 每组：(key, 标题, 优先级, 现有可沿用的接口, 要什么, 标签…)。每个标签只归第一个出现的组。
build_map() -> {label: 接口号}，由 desc_tail_zh.apply 把说明的「（尚未实作：」改成「（尚未实作，待接口 NNN：」。
接口号写在 IF_BASE 起的连号；真正号码以 接口需求.md 里的编号为准（write_if.py 写入时会回填 IF_BASE）。"""
IF_BASE = 603
GROUPS = [
 ('companion', '夥伴／坐騎／魔寵名單與屬性調整', 'P1', '507（CompanionAdd/NeedVariant）、fork_companion、CompanionRow/CompanionList',
  '變體要換一整批夥伴／坐騎／魔寵名單（廢土、城市、水生、霜落、戰爭大角鹿、類魔寵城市夥伴）、對夥伴／魔寵加屬性或能力（+2力／-2敏／天防+3、掘穴10尺、DR5/魔法、成為土系、健壯專長、免疫恐懼）、夥伴等級-3、德魯伊夥伴給術士／法師（半級）、龍魔寵吐息與龍特質、取代魔寵的靈體夥伴（神聖夥伴儲存法術能量）、部屬（Cohort）。建議：fork_variant 的 CompanionList／CompanionAdd 之外，新表 `fork_companion_mod`（Variant, Row, Stat, Value）給夥伴加屬性／能力，魔寵用 `fork_familiar` 名單加 `NeedVariant` 欄。',
  'WastelandCompanions WastelandMount UrbanCompanionDruid UrbanCompanionRanger AquaticMount AquaticCompanions WarMegalocerosMount PolarCompanionsDruid PolarCompanionsRanger WastelandFamiliar AquaticFamiliar PolarFamiliar ElementalCompanion EarthCompanion DivineCompanion SorcererAnimalCompanion WizardAnimalCompanion DrakkenFamiliarDuskblade DrakkenFamiliarSorcerer DrakkenFamiliarWizard DarkCompanion SpiritPaladin SubGoliathDruidL6 SubHalfOrcDruidL1 SubHalflingDruidL1_2 SubElfWizardL3 SubGnomeRangerL4 SubKoboldRangerL4 PhynxkinCompanionDruid PhynxkinCompanionRanger SubDragonbornPaladinL5 EnchanterCohort SubElfPaladinL5 SubElfRangerL4'),
 ('spells', '法術表增刪、換入換出與法術位轉換（自發施法）', 'P1', '453（SlotLoss/KnownLoss）、fork_spellaction、ReplaceSpells、fork_spont',
  '①把別職業法術加進／移出本職業法術表或已知法術（吟遊詩人加舞光術、遊俠加理解語言、術士加風系法術、聖武士移除標準法術、野蠻人詩人移除安撫情緒等）；②把法術位自發轉換成某類法術（領域、預言、回春、解除、召喚、法術交換），含 10 環位需求；③法師書額外法術、專精學派增減、學派對立；④日月法師位、博學（額外已知法術）。建議：`fork_variant` 新欄 `SpellAdd`／`SpellDrop`（`環:法術行;…`），`fork_spont` 補「變體限定」欄與可超過 9 環的處理；專精學派用 `SpecialistExtra`／`ExtraOpposed`。',
  'SpontaneousDomainCasting SpontaneousDivination SpontaneousRejuvenation AbjurerSpontaneousDispelling DivineRestoration ConjurerSpontaneousSummoning TransmuterSpellSwap TransmuterSpellVersatility SubHalflingDruidL1 SunMoonWizard EclecticLearning FocusedSpecialist DrowWizardSpecialization SubElfWizardL1 SubGnomeWizardL1 SubGnomeBardL1 SubGnomeBardL11 SubHalfElfBardL8 SubHalfElfRangerL4 SubGnomeRangerL8 SubRaptoranSorcererL1 SubRaptoranSorcererL5 SubRaptoranClericL3 PaladinOfTyranny BarbarianBard DivineMagician VariantPaladin VariantRanger DomainGrantedPower IllusionistIllusionMastery'),
 ('skills', '遊戲沒有的技能與技能規則（收集情報、馴服動物、知識〔本地／自然／位面／地理〕、生存、估價）', 'P1', 'fork_skillsub、fork_skillcls、SkillAdd/SkillDrop（G11 資料已用）',
  '原書好幾個變體交換的技能，本作沒有對應技能行：收集情報（Gather Information）、馴服動物（Handle Animal）、知識（本地／自然／位面／地理）、生存（Survival）、估價（Appraise）、逸聞（Bardic Knowledge 的檢定）。要：①決定是新增這些技能行還是映射到現有技能（建議：知識系統用 fork_skillsub 映射到「奧秘知識」之外的新行，收集情報／估價／生存各新增一行）；②技能點／本職技能表加列；③「取 10 不受壓力」「至少 1 級才能訓練」這類技能規則。',
  'CityDwellerBarbarian CityDwellerDruid CityDwellerFighter CityDwellerPaladin CityDwellerRanger UrbanRanger PlanarRanger Thug WildernessRogue TrapKiller UrbanSense Antiquarian SubRilkanRogueL3 SubRilkanRogueL3_2 SubHalfElfRangerL1 SubHalfElfRangerL13 BardicKnack EnchanterSocialProficiency SubHalfElfBardL1 SubHalfElfBardL6 SubGoliathRogueL3 LoreSong'),
 ('combat', '近戰戰鬥特殊規則：反擊、雙倍傷害、閃避攻擊、屬性換 AC、條件傷害', 'P2', 'fork_onattack、fork_sneak、fork_charge、fork_twoweapon、380 已做之欄',
  '一批「宣告式」或「條件觸發」的戰鬥效果：破邪斩未命中保留與額外傷害、閃避攻擊（單次全回合＋閃避加值）、反擊、壓制一擊／決勝一擊（雙倍傷害）、盾牌加值（刃盾）、還擊（Riposte）的傷害與 AC、地城粉碎者加值與猛擊、擾亂攻擊（偷襲骰換目標 −5 AC）、陣營打擊（破 DR）、神聖打擊（善良 DR＋對邪惡 +1d6）、龍拳（徒手能量傷害）、扭曲打擊（恐懼→戰慄）、意志↔AC／基礎攻擊↔意志的換算、神聖／野性冠軍的奖励专长名單與魔法物品禁令、空中高度加成、移動後傷害加成、夾擊。建議：新表 `fork_strike`（Feat, Trigger, Effect, Amount, Uses）一次涵蓋；各列由 G11 填。',
 'ChargingSmite ElusiveAttack Counterattack OverpoweringAttack DecisiveStrike ShieldOfBlades Riposte DungeonCrasher DistractingAttackRanger DisruptingAttack AlignedStrike HolyStrike DraconicFist SoulwarpStrike ArmorOfGod Resolute HolyWarrior ChampionOfTheWild RogueBrawler SubHalfElfFighterL2 SubHalfElfFighterL6 DrowFighterHitAndRun SubHalflingMonkL1 SubRaptoranFighterL4 SubHalfOrcBarbarianL2 SubHalfOrcBarbarianL7 StreetFighter SubDwarfClericL1 SubDwarfClericL4 SubElfPaladinL1 MonkStyleSnake MonkStyleWuji MonkStyleFistFoot MonkStyleHiddenEye MonkStyleDestroying MonkStylePassive MonkStyleTiger MonkStyleEternal'),
 ('rage', '狂暴相關改動：次數、不疲勞、自動狂暴、體型變大、失去快速移動', 'P2', 'fork_rage（J3 已做）、450/447',
  '狂暴次數增減、狂暴結束不疲勞、燃燒狂暴／野豬圖騰狂暴（回合加成與 DR）、狂戰士之力（5×等級HP 自動得力量／豁免／DR／−2 AC，無次數）、凶性（Ferocity：狂暴結束時噁心、之後強化）、哥利亞狂暴時變大型（力量+2、AC 命中 −1）、25% 免偷襲重擊（Fortification）、失去快速移動、失去不屈意志。建議：`fork_rage` 補欄 `FatigueFree`、`AutoRage`、`GrowSize`；Fortification 單獨走 615。',
 'WhirlwindRage HunterBarbarian DruidAvenger WastelandBarbarianFeat BoarTotemRage BerserkerStrength Ferocity SubGoliathBarbarianL1 SubHalfOrcBarbarianL5 SpiritTotemBear SpiritTotemEagle SpiritTotemFox SpiritTotemLion SpiritTotemWolf TotemManifestLion TotemManifestEagle'),
 ('resist', '傷害減免、抗性、吸收、免疫與臨時生命', 'P2', 'fork_reduction、fork_feat_save、fork_feat_hp、fork_featbonus',
  '變體專屬的 DR（精金／魔法／依等級增長）、能量抗性、傷害吸收（法術盾）、免疫某能量（龍血牧師 3+Cha 次／日，超過最大生命轉臨時生命）、對睡眠／震慑／變形／屬性傷害／吸取的免疫（亡者昇華）、龍鱗殼（護甲加值＋能量抗性）、臨時生命值與每日次數（腎上腺素、神恩）、25% 免偷襲重擊、對廢土／霜落危害的豁免與 AC 加值。建議：`fork_reduction` 加變體欄；新表 `fork_feat_absorb`（Feat, Type, Amount, UsesPerDay）；臨時 HP 走既有效果。',
 'RockSkin WastelandDamageReduction SubGoliathBarbarianL7 DurableMonk SpellShield DragonscaleHusk NecromancerUndeadApotheosis SubDragonbloodClericL1 SubDragonbloodClericL9 SubDragonbloodClericL5 DeitysFavor AdrenalineBoost ArcaneEarthbond SubDwarfSorcererL1 VenomousBlood SubElfRangerL10 SubGoliathBarbarianL5 SubGoliathRogueL8 WastelandTrapSense FrostfellHazardSense NecromancerEnhancedUndead'),
 ('stealth', '躲藏、感知、視覺與陷阱', 'P2', 'fork_skillsub、fork_feat_skill、TrapFind/DisarmSeconds（J6 已做）',
  '任意地形的躲藏規則（Hide in Plain Sight、躲藏在自然環境、遠程躲藏 −10）、昏暗視覺／黑暗視覺／震動感知、偵測龍血生物、感知範圍（心靈感應 100 尺）、非明亮區域隱蔽 20%、縮短解除裝置時間（巧手）、用生存找陷阱。建議：新表 `fork_hide_rule`（Feat, Terrain, Penalty, Range）；視覺走 `fork_feat_gift`；偵測類走 spellaction。',
 'GoToGroundDruid GoToGroundScout HiddenStalkerRanger HiddenStalkerScout IllusionistShadowShaper SubHalflingDruidL13 SubHalflingRogueL10 SenseDragonblood SubDragonbornPaladinL1 UnderdarkWalker UnderdarkKnight FavouredSoulSensePrey NimbleFingers SubTieflingIncarnateL1 SubTieflingIncarnateL7 SubElfSoulbornL7 SubHalflingTotemistL1 SpiritGuide'),
 ('aura', '光環與鄰近盟友效果（與 588 共用 fork_aura）', 'P2', '588（K3 fork_aura）、fork_feat_ward',
  '聖武士／牧師的光環替換（敬畏、決心、自由、邪惡光環）、對盟友士氣加值（對魅惑／強制 +4）、驅散疲勞、共享優雅（Stand Fast）、共享閃避（Friend’s Evasion）、吟遊詩人的歌曲效果（法術破除歌、模仿歌、學識之歌、激發敬畏、治療／防護聖歌、表演檢定代替豁免）、恐懼效果與戰慄。建議：直接併進 588 的 `fork_aura`，加欄 `Source=Variant`；歌曲類走 `fork_song`。',
 'AuraOfAwe PaladinOfSlaughter PaladinOfFreedom PaladinOfLiberty HymnOfFortification HealingHymn SubHalfOrcPaladinL3 SubHalfOrcPaladinL6 SubGnomeBardL1_2 SubGnomeBardL3 SubGnomeBardL6 StandFast FriendsEvasion InspireAwe SpellbreakSong MimicrySong SubHalfElfBardL1 PrayerfulMeditation UncannyBravery SubSpellscaleBardL3 BardScholar ClericWarrior SubRaptoranClericL1'),
 ('castmod', '施法等級、DC、射程、持續時間與超魔加值', 'P3', 'fork_magic（現有）、fork_metamagic',
  '變體專屬的施法者等級加值（接地施土系 +1、盟友 +1）、DC 加值（暗示 +2、鑑定、解除）、射程 +50%、持續時間加長（幻術）、自動延長（持久魅惑）、無視 10 點能量抗性、能量描述語替換、免費施用超魔、類法術能力作即時動作、鑑定研究時間、結界（法術抗力、抗能量 5+1.5×等級）、屬性提升法術、預知（洞察加值）、質疑規則、骷髏僕從。建議：`fork_magic` 加欄 `Variant`，一列一項加值；結界／預知另交 616 的每日次數資源。',
 'SubDwarfClericL8 SubDwarfSorcererL5 SubDwarfSorcererL9 SubGnomeWizardL5 SubGnomeWizardL10 ConjurerRapidSummoning ConjurerEnhancedSummoning DiviningEnhancedAwareness SubSpellscaleBardL6 SubHalfOrcDruidL6 EnchanterLastingCharm EvokerOvercomeResistance EvokerEnergySubstitution MetamagicSpecialist IntuitiveMagic AbjurerEnergyWard AbjurerProtectiveAura DivinerForeknowledge TransmuterAugmentAttribute SubRaptoranSorcererL11 SubRaptoranClericL7 IllusionistChainsOfDisbelief NecromancerSkeletalMinion DrowClericMasterOfSpiders LuckyRogue SubHalflingRogueL3'),
 ('shape', '變身形態：新形態、昆蟲／蟲群／物件／龍部位', 'P3', 'WildSize（453）、fork_wildshape（現有）',
  '野性變形換成別的形態表：五種形態（自然變形）、蟲類／昆蟲／蟲群形態、蜘蛛形態、物件變形（動物之魂：控制物品）、遊俠變小型／中型動物、自然特徵疊加、龍的身體部位、同體型限制土元素。建議：fork_wildshape 加 `Variant` 欄＋新形態行。',
 'Shapeshift WastelandWildShape CityShape DrowDruidSpiderShape AnimateObject RangerShapechanger DruidNaturalFeatures DragonAspect SubGoliathDruidL12 SubGoliathDruidL1 SubHalflingDruidL5 SubHalfOrcDruidL4'),
 ('move', '移動：飛檐走壁、水上行走、游泳速度、困難地形、跳躍', 'P3', '590（K3 速度欄）、fork_terrain（已併）、fork_feat_terrain',
  '種族／變體游泳速度與護甲負重限制、水上行走、水中困難地形、拥挤與瓦礫規則（資料已併，規則待讀）、飛檐走壁（牆上跑）、立定跳遠與延遲快速移動、屋頂跳躍、攀爬速度與貼牆 +2 AC、滑翔／飛行、中載條件。建議：併進 590 的速度欄補齊，加 `Armor/Load` 限制欄與 `Terrain` 規則。',
 'WallRunner StandingLeap WaterWalking AquaticFastMovementBarbarian AquaticFastMovementMonk AquaticFastMovementScout AquaticWoodlandStrideDruid AquaticWoodlandStrideRanger CrowdWalkerDruid CrowdWalkerRanger RoofDweller DungeonSpecialist SubRaptoranFighterL1 FrostfellTerrainMastery'),
 ('track', '宿敵／追蹤與組織', 'P3', '416（追蹤 ForkTrack）、378（宿敵種類加值）',
  '宿敵的選擇與加值（德魯伊獵人、野蠻人獵人、聖武士獵人、奧術施法者宿敵、廢土獵手）、偏好環境（地形加值）、城市追蹤規則（迅捷追蹤者、半等級野性認同）、對手組織、狼圖騰追蹤與生存加值、電擊抗性。建議：沿用 378 宿敵欄，加 `Environment` 欄；追蹤規則等 416 第 4 項。',
 'HunterDruid PaladinHunter ArcaneHunter WastelandHunter RangerFavoredEnvironment UrbanTracker RivalOrganization TotemManifestWolf'),
 ('reflect', '法術反射／反制／閃避與奧術失敗率', 'P3', 'fork_asf、fork_feat_ward',
  '法術反射（含用精通閃避重新取得閃避）、神聖反制（以反制取代驅散）、法術感知（對法術的閃避 AC 加值，隨等級增長）、鏈甲衫穿輕甲施法的奧術失敗率處理（戰鬥術士）、奧術失敗率豁免（甲冑法師）、重擲反射豁免。建議：新表 `fork_reflect`（Feat, Trigger, Chance, Uses）；ASF 沿用 `fork_asf` 加變體欄。',
 'SpellReflectionMonk SpellReflectionRanger SpellReflectionRogue SpellReflectionScout DivineCounterspellCleric DivineCounterspellPaladin SpellSenseBarbarian SpellSenseRogue ArmoredMage CombatSorcerer SubRilkanRogueL10'),
 ('incarnum', '魂能系列（Incarnum）變體：魂能防護、脈輪、共享魂能、魂能點', 'P4', '428（魂裔牧師引導魂能）、魂能系統（若有）',
  '魂能 Soulmeld／Essentia 相關效果：魂能防護、共享魂能防護／光輝給盟友、頭冠脈輪每日次數、魂能點提高速度／DR、狂暴時得魂能、魂融合、非邪惡盟友共享、昏暗視覺與洞察。依賴整個魂能系統；請 J 判斷是否併入魂能接口或單獨做。',
 'SubAasimarIncarnateL1 SubAasimarIncarnateL3 SubAasimarIncarnateL7 SubDwarfSoulbornL1 SubDwarfSoulbornL3 SubDwarfSoulbornL9 SubElfSoulbornL1 SubElfSoulbornL2 SubGnomeIncarnateL1 SubGnomeIncarnateL2 SubGnomeIncarnateL7 SubHalflingTotemistL3 SubHalflingTotemistL8 SubDusklingBarbarianL1 SubDusklingBarbarianL7 SubDusklingBarbarianL11 SubSkarnMonkL1 SubSkarnMonkL5 SubSkarnMonkL10 ViewSpiritWorld'),
 ('classrep', '整個職業替換（classes.2da 新增一行）與其餘單一能力', 'P4', '—',
  '整個職業替換需要新職業行（珍貴聖武士、珍貴遊俠、珍貴吟遊詩人），與互斥規則；另有零散單一能力：每日類法術／每週一次（移除詛咒、治療池、靈魂交談）、龍之萨满放弃光環學邪術、火焰灵光、龙神宠爱、吐息偷取、奧術特技、迅捷致命、毒之使用、毒血、治療灵光等。建議：分開寫，每項走 `fork_spelllike`（587 的 Template 欄可用）。',
 'CurseBreaker PoolOfHealing SpiritualConnection ShamanicInvocation FiendishFlamewreath FavoredOfDragonGod Breathstealer SwiftAndDeadly ArcaneStunt DrowBardDeadlyKnowledge DrowRoguePoisonUse PaladinOfTyranny DraconicLore HeavyArmorTrainingDeep KoboldRogue1 BardicKnack SubRaptoranClericL1_2 SubRaptoranFighterL4 SubRaptoranSorcererL1_2 SubSpellscaleBardL6 SubHalfElfRangerL13 DomainAccess SubRilkanRogueL1 SubGnomeBardL1_2'),
]

_EXTRA = {'spells': 'StalwartSorcerer', 'classrep': 'RebukeDragonsCleric RebukeDragonsPaladin SubElfWizardL5',
          'skills': 'MonasticCleric VoiceOfTheCityDruid VoiceOfTheCityRanger',
          'move': 'DruidSandwalker DruidHeatEndurance RangerSandwalker RangerHeatEndurance',
          'combat': 'SubHalfOrcPaladinL1 SubHalflingMonkL2'}
GROUPS = [g[:5] + (g[5] + ' ' + _EXTRA.get(g[0], ''),) for g in GROUPS]


# 接口已做完、资料已填的变体（不再标「待接口」）：12-07 夜 603／609／610／613
FILLED = set('''AbjurerProtectiveAura SpellbreakSong DraconicFist SoulwarpStrike ConjurerSpontaneousSummoning EvokerEnergySubstitution MetamagicSpecialist Ferocity Counterattack SpontaneousRejuvenation DeitysFavor TransmuterAugmentAttribute DivinerForeknowledge VariantPaladin VariantRanger AbjurerEnergyWard Shapeshift ArmorOfGod Resolute FavouredSoulSensePrey ViewSpiritWorld TotemManifestLion StandFast PoolOfHealing FiendishFlamewreath AlignedStrike ElusiveAttack OverpoweringAttack DecisiveStrike AdrenalineBoost SpiritualConnection Breathstealer SunMoonWizard TransmuterSpellSwap CurseBreaker FocusedSpecialist DrowWizardSpecialization SubElfWizardL1 TransmuterSpellVersatility EclecticLearning DruidAvenger NimbleFingers RangerFavoredEnvironment AquaticFastMovementBarbarian AquaticFastMovementMonk AquaticFastMovementScout SubTieflingIncarnateL1   SubTieflingIncarnateL7 SubHalflingTotemistL1 SubHalflingDruidL13 EarthCompanion SubGoliathDruidL6 SubHalfOrcDruidL1 PaladinOfFreedom PaladinOfLiberty SwiftAndDeadly FriendsEvasion DivineRestoration SubHalfElfRangerL13 SpontaneousDivination DrowRoguePoisonUse SpiritTotemBear SpiritTotemEagle SpiritTotemFox SpiritTotemWolf BoarTotemRage BerserkerStrength SubHalflingTotemistL8 TotemManifestWolf DungeonCrasher ShieldOfBlades UrbanTracker SubSkarnMonkL10'''.split())


def build_map(base=IF_BASE):
    m = {}
    for i, g in enumerate(GROUPS):
        for l in g[5].split():
            if l not in FILLED: m.setdefault(l, base + i)
    return m


def group_of(label):
    for g in GROUPS:
        if label in g[5].split():
            return g
