# OpenWinter-ZH 脚本与数据接口

这里登记中文分叉自己加的接口：NWNX 函数、`OW_*` 变量与标签、`fork_*.2da`。标准 NWScript 见 [SCRIPTING.md](SCRIPTING.md)，NWNX 兼容情况见 [NWNX_DIAGNOSTICS.md](NWNX_DIAGNOSTICS.md)。

`ForkApiTests` 会扫描源码：代码里用到、这里没登记的函数、变量和表会让测试失败；同一个名字登记两次也会失败。新增时在对应小节加一行即可。（加在原版表里的 `Fork*` 栏位也列在下面，但测试不检查。）

## 约定

- **0 永远表示“引擎没有这个函数”**（`JumpArc` 的 0 也表示拒绝）。回答“否”用 2，错误原因用负数。
- 函数名**不以 Set、Get 开头**：旧引擎遇到不认识的 `SetX` 会存起来，再由 `GetX` 原样交回，脚本会误以为成功。
- 已发布的名字不改、不删、不换意思；要变就加新名字。新名字先搜这份文件，避免撞名。
- 没有表、没有变量就等于没有这项功能；引擎不因缺表报错，**但栏名打错也会静静当成没填**。
- 变量只认“公开”一节。“内部”一节随时会变，脚本不要读写。
- 加了脚本可以依赖的东西就把 `OpenWinterPlugin.ApiLevel` 加 1，并在“版本”写一行。

脚本请用 `tools/nwscript/ow_inc.nss`，里面已包好旧引擎的退回（得到 0）。

## 版本

| ApiLevel | 内容 |
|---|---|
| 1 | `ApiLevel`、`Supports`；在此之前就有的 `JumpArc`、`HearsVoice` |

变量和表没有单独的查询：要求某个变量或表的脚本比较 `OW_ApiLevel()`，或查同一批加入的函数。ApiLevel 1 之前的版本（zh.6 及更早）回 0，但可能已经有 `JumpArc`、`HearsVoice`，直接调用看结果。

## 函数

用 `NWNXCall("NWNX_OpenWinter", 名字)`。

| 函数 | 参数（先压的在前） | 取回 |
|---|---|---|
| `OpenWinter.ApiLevel` | 无 | 整数，至少 1；0＝旧引擎 |
| `OpenWinter.Supports` | 字符串：`HearsVoice` 或 `NWNX_Creature.SetBaseAC` | 1 有，2 没有（含只占位、没有实际效果的），0 旧引擎 |
| `OpenWinter.JumpArc` | 目的地、生物 | 飞行秒数；0＝拒绝（不在同一区域）或旧引擎 |
| `OpenWinter.HearsVoice` | 声源、听者 | 1 听得到，2 听不到，0 旧引擎 |

## 变量：公开

没写位置的是生物变量；没写类型的是整数。`OW_RULES_CLASSIC` 为 1 时多数不生效。

| 名字 | 意思 |
|---|---|
| `OW_RULES_CLASSIC` | 模块：1＝经典规则，没设＝PnP |
| `OW_FLY` | 离地高度（分米），0＝在地面 |
| `OW_SPEED` `OW_SWIM` `OW_BURROW` | 自身的陆地、游泳、掘地速度（尺） |
| `OW_BURROW_WANT` `OW_BURROWING` | 脚本要求掘地；引擎写：现在是否在地下 |
| `OW_CLIMB` | 大于 0＝蛛行 |
| `OW_WATERBREATH` | 能在水下呼吸 |
| `OW_DARKVISION` `OW_BLINDSENSE` | 自身的黑暗视觉、盲感（尺） |
| `OW_BAB_FLOOR` | 基本攻击加值至少这么多 |
| `OW_FORM_ADD` `OW_FORM_STR` `OW_FORM_DEX` `OW_FORM_CON` | 变形在自身属性上加值 |
| `OW_MIGHTY` | 额外骰数，用掉即清 |
| `OW_GRAB` | 1＝天生武器命中后自动擒抱较小的生物 |
| `OW_GRAPPLE_REQ` | 物件：要擒抱的目标 |
| `OW_GRAPPLE_DRAG` `OW_GRAPPLE_TO` | 物件：拖动的对象；选好的地点 |
| `OW_DROP_WEAPON` | 立刻放下手中武器 |
| `OW_TRIP_DROP` | 1＝绊摔失败时可丢下武器 |
| `OW_END` | 1＝额外攻击与投掷用双头武器的另一端 |
| `OW_BLEED` `OW_FEINT_BY` | 流血伤口模式；物件：谁对它佯攻成功 |
| `OW_DSTUDY_TARGET` `OW_DSTUDY_DC` `OW_DSTUDY_READY` | 研究目标的致死攻击（目标是物件） |
| `OW_REROLL` | 下一次失败的豁免或技能重掷 |
| `OW_SMITE` `OW_SMITE_EVIL` | 次数；1 对邪恶、−1 对善良的法术加 2d6 |
| `OW_ITEM_SPELLS` | 字符串：法术标签以它开头的施法物品不受职业限制 |
| `OW_EVIL_ITEMS` `OW_HELLBOUND` `OW_FEARPROOF_DRAGON` | 可用邪恶限定物品；复活术无效；免疫龙威 |
| `OW_FORCE_RESIST` | 对力场法术的豁免加值 |
| `OW_RECHARGE_AT` | 浮点，伙伴龙：吐息恢复的世界时间 |
| `OW_CON_DMG` | 引擎写：离水造成的体质损失 |
| `OW_NONLETHAL` | 累计的非致命伤害；同名**效果标签**＝这份伤害算非致命 |
| `OW_NONLETHAL_SUB` | 非致命替换开关 |
| `OW_SUDDEN_META` `OW_INSTANT_META` | 等着套到下一个法术的超魔 |
| `OW_PSI_AUGMENT` | 每次灵能多花的点数 |
| `OW_PSI_ML` `OW_PSI_LEVEL` `OW_PSI_AUGMENT_USED` | 引擎写给灵能脚本：显能者等级、位阶、实际强化 |
| `OW_FOREIGN_DC` `OW_DOC` | 物品：异文难度；可伪造的文件 |
| `OW_FORGED` `OW_FORGERY_CHECK` `OW_DECIPHERED_` | 物品：伪造品与伪造检定；生物：后接物品标签＝已解读 |
| `OW_TERRAIN` | 区域或触发区，字符串：地形种类（`none` 也算回答） |
| `OW_DIFFICULT` | 区域或触发区：1 困难地形、2 极难；触发区 −1＝困难地形里的小路 |
| `OW_COLD` `OW_HEAT` | 区域或触发区：1–3 寒冷、炎热的程度；触发区 −1＝有遮蔽 |
| `OW_DUST` | 区域或触发区：沙暴；触发区 −1＝有遮蔽 |
| `OW_ALTITUDE` | 区域或触发区：1 高隘口、2 高峰 |
| `OW_DRY` `OW_BARREN` | 区域或触发区：没有水；没有食物 |
| `OW_WARM` `OW_SCARF` `OW_METAL` | 穿着的物品：冬衣；掩口布；身甲 1 金属、−1 非金属 |
| `OW_WATER` `OW_WATER_MAX` `OW_FOOD` | 携带的物品：饮水份数、装满的份数、食物份数 |
| `OW_COLD_SAVE` `OW_HEAT_SAVE` | 对寒冷、炎热检定的加值 |
| `OW_ACCLIMATED` `OW_DRY_DAYS` | 适应高山；比常人多耐渴几天 |
| `OW_DRINK` `OW_EAT` | 脚本要求：现在喝、吃一份（用掉即清） |
| `OW_CREATE_WATER` `OW_CREATE_FOOD` | 施法者造出的水（加仑）、食物（人份），分给身边同伴 |
| `OW_FLY_SPEED` `OW_FLY_MAN` `OW_GLIDE` | 飞行速度（尺）；机动 1 笨拙至 5 完美（没设为 3）；滑翔速度（尺） |
| `OW_FLY_HD` `OW_FLY_FREE_HD` | 能飞所需的生命骰；从多少生命骰起飞行不累（没设＝从不累） |
| `OW_FLY_HEIGHT` | 巡航高度（分米，没设为 45） |
| `OW_FLY_WANT` `OW_FLY_EXERT` | 设了＝要飞，拿掉＝降落；设了＝累了也继续飞 |
| `OW_DIVE` `OW_DIVE_ANY` | 物件：俯冲的目标；1＝任何武器都能俯冲 |
| `OW_UNTIL_REST_` | 前缀：这样命名的整数变量在休息时自动清掉 |
| `OW_JumpArcOff` | 模块：1＝跳跃用原版（只有脚本读，引擎不读） |

## 变量：内部

引擎自己记账，或给客户端、诊断用。

`OW_Barred1` `OW_Barred2` `OW_COOP_BY` `OW_COOP_META` `OW_COOP_UNTIL` `OW_TRIGGER_META`
`OW_DECIPHER_RANKS_` `OW_DISG_APP` `OW_DISG_BODY` `OW_DISG_CHECK` `OW_DISG_COLORS` `OW_DISG_GENDER` `OW_DISG_MODEL`
`OW_DISG_ON` `OW_DISG_PHENO` `OW_DISG_TAIL` `OW_DISG_WINGS`
`OW_DRY_CHECK` `OW_DRY_COUNT` `OW_DRY_ROUND` `OW_SOAK_AT` `OW_WET_AT`
`OW_SWIM_BREATH` `OW_SWIM_DROWN` `OW_SWIM_OK` `OW_SWIM_ROUND` `OW_SWIM_UNDER`
`OW_ExpertiseStep` `OW_PowerAttackStep` `OW_FullRoundActionUsed` `OW_ImmediateActionUsed` `OW_MoveActionUsed`
`OW_StandardActionUsed` `OW_SwiftActionUsed`
`OW_GOSSIP_` `OW_KNOW_` `OW_TRACK_AGAIN` `OW_WAGE_DAY` `OW_KNACK` `OW_SHARE_OFF` `OW_SHARED_BY` `OW_SHARED_SPELLS`
`OW_GRAPPLE` `OW_GRAPPLE_MARK` `OW_NET` `OW_ROPE` `OW_NL_DOWN` `OW_NL_STAGGER` `OW_NL_TICKING`
`OW_PSI_ADV_` `OW_PSI_SPENT` `OW_SANCTUM_AREA` `OW_SANCTUM_DAY` `OW_SANCTUM_X` `OW_SANCTUM_Y`
`OW_FATIGUE`（也是效果标签） `OW_FATIGUE_APPLIED` `OW_FATIGUE_WEATHER` `OW_UNTIL_REST_FATIGUE` `OW_UNTIL_REST_DRY`
`OW_DRY_HOURS` `OW_HUNGER_HOURS` `OW_THIRST_NL` `OW_HUNGER_NL` `OW_WEATHER_NL`
`OW_FLY_STATE` `OW_FLY_DAY` `OW_FLY_SECS` `OW_DIVE_AC` `OW_ITEM_DAMAGE` `OW_TOTAL_DEFENSE`
`OW_PERF`（环境变量）

## 资料表

| 表 | 栏位 | 用途 |
|---|---|---|
| `fork_optional` | ModelHak TableHak Table From To | 有装别的包时借用它的模型 |
| `fork_magic` `fork_class_magic` | Race Feat Local Kind Descriptor Subschool School Caster CasterRace CapToLevel Bonus | 按描述子加减施法者等级与豁免 |
| `fork_metamagic` | Meta Feat Cost Name | 新增的超魔（Meta 从 64 起） |
| `fork_metacut` | Feat Meta Cut | 专长减少的超魔升阶 |
| `fork_autometa` | Feat Meta MaxLevel | 免升阶的超魔 |
| `fork_spellaccess` | Feat Column | 可学另一张法术表的法术 |
| `fork_banschool` | Feat School NoCast | 专长放弃的学派 |
| `fork_pickone` | Class Level Feat School | 该级必须从中选一个专长 |
| `fork_abiluses` | Feat Base Ability | 每日次数＝Base＋属性调整值 |
| `fork_levelUses` | Feat Class Mult Add Div | 每日次数随职业等级 |
| `fork_classfeat` | Feat Class | 专长强度看哪个职业的等级 |
| `fork_commonfeat` | Feat | 有职业等级的生物都有的专长 |
| `fork_domfeat` | Feat Level | 要能施该环法术才可用 |
| `fork_foe` | Feat Group Race Appearance Bonus Skills Damage RangedFeet | 天敌类加值 |
| `fork_exotic` | BaseItem Light Double Reach Trip | 异种武器 |
| `fork_blade` | BaseItem | 匕首类武器 |
| `fork_natac` | Feat Bonus | 专长给的天生护甲 |
| `fork_resist` | Feat Class Type MinLevel Amount Companion | 专长给的能量抗力 |
| `fork_party_save` | Feat Bonus | 全队对法术豁免 |
| `fork_knack` | Feat Class | 龙伙伴的法术天赋：看哪个职业的等级 |
| `fork_knacklist` | Color Spell | 各色龙会的奥术 |
| `fork_reduction` | Kind Id Amount Bypass Check | 伤害减免照 3.5 原书改成条件式（只在 PnP）。**引擎自带一份**（`ForkReductionTable.cs`），不用放进 hak；放了同名 2da 就整张取代自带的。Kind 为 `spell`（Id 是 spells.2da 行）、`appearance`（Id 是 appearance.2da 行）或 `race`（Id 是 racialtypes.2da 行：种族天生的减免，游戏放在角色皮肤上；Amount 用来认出皮肤上哪一条是种族的，其余的不动；外观有对应行时外观优先）或 `feat`（Id 是 feat.2da 行：该专长本身给的减免，游戏资料没给的，Amount 与 Bypass 就是全部）；Bypass 用 `magic` `epic` `good` `evil` `lawful` `chaotic` `silver` `coldiron` `adamantine` `bludgeoning` `piercing` `slashing`，`+` 表示同时要、`\|` 表示任一、`-` 表示什么都穿不过；Amount 填了就取代游戏原本的数值，`****` 保留；Check 是该行的标签（spells.2da 的 Label、appearance.2da 的 LABEL、racialtypes.2da 的 Label、feat.2da 的 LABEL）必须含有的字（`+` 全部、`\|` 任一），对不上就不套用，防别的 hak 在同一行放了别的东西。表里没有的，+1～+5 当魔法、+6 以上当传奇 |
| `fork_dragon` | Race HD Age 属性、Natural、DR、SR 等 | 真龙种族的年龄阶段 |
| `fork_language` | Name 等 | 语言 |
| `fork_psionics` | Class Book Powers Ability | 灵能职业 |
| `fork_powers` | Spell Script Augment | 有脚本的灵能 |
| `fork_race_pnp` | Race Feat Op | PnP 下种族专长增减 |
| `fork_race_uses` | Race Feat PerHD | 随生命骰增加次数 |
| `fork_subtype` | Subtype Appearance | 元素子类 |
| `fork_terrain` | Tileset Terrain | 地砖集当作哪种地形 |
| `fork_itemhp` | BaseItem Hardness HP | 物品的硬度与生命值（击破） |
| `fork_maneuver` | Feat Kind | 哪个专长是哪个战斗动作 |

原版表里加的栏：`racialtypes` 的 ForkRaceKin、ForkSource、ForkSpeed、ForkSwim、ForkPnpSwim、ForkWaterDays、ForkDarkvision、ForkLowLight、ForkPnpLowLight、ForkBlindsight、ForkPnpBlindWater、ForkPnpBreath、ForkPnpDry、ForkPnpDryDays、ForkPnpAltitude、ForkPnpColdSave、ForkPnpHeatSave、ForkTorchLight、ForkClassSkills、ForkPnpFavored、ForkPnp＋属性＋Adjust；`feat` 的 ForkAllFeats；来源书 ForkBook。

## 保留

别的分支已经在用、还没并进来的名字（2026-12-01），先占住免得撞名。并进来时移到上面对应的小节。

| 分支 | 名字 |
|---|---|
| zh-rel | `OW_BLINDSIGHT_30` `OW_DEVIL_FAVOR` `OW_FLATFOOTED` `OW_MED_COUNTERS` `OW_MED_COUNTERS_LEFT` `OW_MED_DONE` `OW_MED_LEFT` `OW_MED_META` `OW_MED_USES` `OW_TURN_BONUS` `OW_WORDS` `OW_WORD_ARMED` `OW_WORD_EMPTY` `OW_WORD_KEPT` `OW_WORD_LEVEL` `OW_WORD_META` `OW_WORD_REQ` `OW_WORD_SPENT_` `fork_devil` |
| zh-classes-systems2 | `OW_BURROW_HUNTS` `OW_ODOUR` `OW_TREMOR` |
| zh-classes-kensai | `OpenWinter.KensaiQuote` `OpenWinter.KensaiImbue` `OpenWinter.KensaiBaseSave` `OpenWinter.KensaiLawful` `fork_kensai` |
| zh-classes-loremaster | `fork_extrafeat` `fork_featbonus` `fork_skillfeat` `fork_slotfeat` |
| zh-pr-1b | `OW_DEATH_PANEL` `OW_DEATH_PANEL_HELP` |
