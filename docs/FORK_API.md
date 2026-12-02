# OpenWinter-ZH 脚本与数据接口

这里登记中文分叉自己加的接口：NWNX 函数、`OW_*` 变量与标签、`fork_*.2da`。标准 NWScript 见 [SCRIPTING.md](SCRIPTING.md)，NWNX 兼容情况见 [NWNX_DIAGNOSTICS.md](NWNX_DIAGNOSTICS.md)。

`ForkApiTests` 会扫描源码：代码里用到、这里没登记的函数、变量和表会让测试失败；同一个名字登记两次也会失败。新增时在对应小节加一行即可。（加在原版表里的 `Fork*` 栏位也列在下面，但测试不检查。）

## 约定

- **0 永远表示“引擎没有这个函数”**（`JumpArc` 的 0 也表示拒绝）。回答“否”用 2，错误原因用负数。任何数都可能是答案的查询，先取回状态（1 有答案、2 没有、0 旧引擎），再取回数值。
- 函数名**不以 Set、Get 开头**：旧引擎遇到不认识的 `SetX` 会存起来，再由 `GetX` 原样交回，脚本会误以为成功。
- 已发布的名字不改、不删、不换意思；要变就加新名字。新名字先搜这份文件，避免撞名。
- 没有表、没有变量就等于没有这项功能；引擎不因缺表报错，**但栏名打错也会静静当成没填**。
- 变量只认“公开”一节。“内部”一节随时会变，脚本不要读写。
- 加了脚本可以依赖的东西就把 `OpenWinterPlugin.ApiLevel` 加 1，并在“版本”写一行。

脚本请用 `tools/nwscript/ow_inc.nss`，里面已包好旧引擎的退回（得到 0）。

## 版本

| ApiLevel | 内容 |
|---|---|
| 5 | `CurrentCast`、`CastInfo`、`CastDC` |
| 4 | `Grant` 的期限可加条件 |
| 3 | `Grant`、`Revoke`、`Granted` |
| 2 | `CreatureInfo`、`Rule` |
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
| `OpenWinter.CreatureInfo` | 生物、名称 | 状态，再取数值（见下） |
| `OpenWinter.Rule` | 名称 | 状态，再取 1 开／0 关（见下） |
| `OpenWinter.Grant` | 生物、来源、项目、类型、数值、期限 | 1 成功，2 不适用（经典规则或不是生物），−1 项目、−2 类型、−3 来源、−4 期限不对，0 旧引擎（见下） |
| `OpenWinter.Revoke` | 生物、来源（`名称/` 表示以它开头的全部） | 1 已撤，2 没有 |
| `OpenWinter.Granted` | 生物、项目 | 状态，再取叠加后的数值 |
| `OpenWinter.CurrentCast` | 无（看正在跑的脚本） | 施放编号（正整数），−1 没有施放，0 旧引擎（见下） |
| `OpenWinter.CastInfo` | 施放编号、名称 | 状态，再取数值（见下） |
| `OpenWinter.CastDC` | 施放编号、目标 | 状态，再取对这个目标的豁免难度 |
| `OpenWinter.NearestTree` | 位置、最远距离（米）、第几棵（1＝最近） | 树（`fork_trees` 列出外观的可放置物），没有＝OBJECT_INVALID。只认可放置物，图块集自带的树不算 |
| `OpenWinter.TreesWithin` | 位置、半径（米） | 状态，再取棵数 |
| `OpenWinter.SkillBonusFor` | 生物、技能、物品 | 状态，再取种族对“关于这件物品”的检定另加的值（`fork_race_skill` 有 Material 的行；`GetSkillRank` 不含）。PnP |
| `OpenWinter.LanguageUnderstands` | 生物、`fork_language` 行号、1＝读写（0＝听） | 状态，再取 1＝懂：会说这种语言（读写还要识字）、巧言术（听）、通晓语言（听与读）。经典规则一律 1 |
| `OpenWinter.LanguageCanTalk` | 说话者、听者 | 状态，再取 1＝说话者能让对方听懂：有一种对方懂的语言、巧言术、心灵感应够得着 |
| `OpenWinter.LanguageForeign` | `fork_language` 行号、原句 | 不懂这种语言的人看到的样子（假话＋口头禅＋语气与肢体，数字与 `<...>` 照原样）；同一句每次一样 |
| `OpenWinter.Bluff` | 说谎者、对象、难信修正（可信 0、有点难信 5、难信 10、离谱 20、对方想相信 −5） | 状态，再取 1＝对方信了。唬骗对察言观色（skills.2da 标签 SenseMotive 那行，没有就用感知调整值）；不论信不信，说谎者都记一轮“说了谎” |
| `OpenWinter.DetectLie` | 目标、施法者等级 | 状态，再取 1＝它这一轮说了谎、而且法术穿过了它的流利（`OW_GLIB`：施法者等级检定 DC 15＋流利的等级）。测知谎言、诚实之域用 |
| `OpenWinter.HasSubtype` | 生物、亚种名（`"Fire"`） | 状态，再取 1＝有这个亚种：`OW_SUBTYPE`、种族的 `racialtypes` ForkSubtype、`fork_subtype` 外观、元素或异界生物外观标签含这个名字 |
| `OpenWinter.Desiccate` | 生物、伤害量、造成者 | 状态，再取实际失去的生命值。干枯伤害（《沙暴》）：致命、不受抗力免疫减免影响，另记在 `OW_DESICCATION` |
| `OpenWinter.CureDesiccation` | 生物、最多治多少 | 状态，再取治回的生命值：只治干枯伤害（补水术） |
| `OpenWinter.HasHead` | 生物 | 状态，再取 1＝有头可砍（斩首、利刃）：`OW_NO_HEAD`、`appearance` 或 `racialtypes` 的 ForkNoHead 填 1＝没头，软泥一律没头。PnP 下剑圣的利刃斩首对没头的无效 |
| `OpenWinter.SawThrough` | 说谎者、听者 | 状态，再取 1＝听者识破过他的唬骗、还没恢复信任（`OpenWinter.Bluff` 输了会自动记） |
| `OpenWinter.MarkSawThrough` | 说谎者、听者、1 记下识破／0 恢复信任 | 状态。佯攻等别处的唬骗由脚本记；恢复信任的条件由脚本定。记的是物件编号，读档后可能对不上 |
| `OpenWinter.Light` | 生物、明亮尺、昏暗尺、颜色（0xRRGGBB，0＝白）、来源字串 | 1 设好，2 不是生物，0 旧引擎。生物自己发的光：尺数照 PHB p.164 照明表的两个半径（火把 20／40，蜡烛 0／5：昏暗那个是外缘）。同一来源再给就取代，两个尺数都 0 就拿掉，所以重复给不会累积；不进存档（给光的脚本读档后再给）。规则与画面都照伸得最远的那个来源：夜里（PnP）看得到光的外缘（乘昏暗视觉倍数），别人照常距离看得到它；侦察／躲藏夜间规则里，躲的人发光算被照到，看的人发光时外缘（乘昏暗视觉倍数）内的人算照到。客户端照着画，和装备的光并存时取伸得远的。两种规则都算。查询 `CreatureInfo` 的 `LightFeet` |
| `OpenWinter.RaceOverlay` | 生物、`racialtypes` 行号 | 1 已盖上，2 不适用（不是生物、经典规则、已经盖过、与本族相同），−1 没有这一行，0 旧引擎。不可逆（见 `OW_RACE_OVERLAY`） |
| `OpenWinter.SizeChange` | 生物、+1（变大）或 −1（缩小）、秒数（选填：再推施放者、施法者等级） | 1 已生效，2 不适用（不是生物、变形中、已是最小／最大体型、效果被免疫），3 身上有相反的那一种、两者抵消都结束，0 旧引擎。时效内体型级别改一级：力量 +2 敏捷 −2（缩小相反），是两个带标签 `OW_SIZE_LARGER`／`OW_SIZE_SMALLER` 的魔法效果，可解除、休息或死亡照一般效果清掉，清掉体型就还原；同向再放＝换成新的不叠加。攻击与防御的体型修正、擒抱等照新体型；手上武器跟着变大小（持法不变，伤害骰照新体型进一级或退一级）；变大到大型触及 10 尺；外观缩放 2 倍（原书高度加倍；缩小为一半）；效果记施放者与施法者等级，解除魔法照这个等级检定（没给施放者＝目标自己、等级 0，解除魔法照 0 级检定；类法术能力的施法者等级由脚本传，例如小巨灵＝生命骰）；速度不变。变形时结束。存档只存本来的体型，读回后效果还在就继续。两侧都可用；目标类型与豁免由脚本判 |

`CreatureInfo` 的名称（不分大小写）：

| 名称 | 数值 |
|---|---|
| BaseFortitude、BaseReflex、BaseWill | 职业等级给的基本豁免，不含属性、专长、效果 |
| LandSpeed | 现在的陆地速度（尺）：种族或自身的，加上武僧、野蛮人，扣掉中甲重甲（照 PnP 子规则）；经典规则一律 30 |
| SwimSpeed、BurrowSpeed | 游泳、掘地速度（尺），0＝没有 |
| Darkvision、Blindsight | 尺；0＝没有，−1＝不限距离（经典规则） |
| LightFeet | 生物自己发的光伸多远（尺，`OpenWinter.Light`），0＝没有 |
| NoHands | 1＝没有手（`OW_NO_HANDS` 或种族栏） |
| FlySpeed FlyManeuver FlyHover | 飞行速度（尺，含穿甲减慢）；机动 1–5；1＝能悬停。都照 `OW_FLY_SPEED`／`OW_FLY_MAN`／`OW_FLY_HOVER` 变量；不会飞全回 0 |
| FlyHeight | 现在离地的高度（分米） |
| Swimming、Burrowing、SpiderClimb、BreathesWater | 1 是，0 否 |
| Nonlethal | 累计的非致命伤害 |
| ClimbSpeed | 攀爬速度（尺），0＝没有 |
| Climbing | 1＝正站在只有攀爬者上得去的岩壁、岩架上 |
| Reach | 近战触及（尺），一般 5 |
| LowLight | 昏暗视觉的倍数：1 没有，2 昏暗视觉，4 更好的那种（ForkPnpLowLight 2） |
| ColdProtection、HeatProtection | 天生的防寒、防热等级，0＝没有 |
| NeedsBreath、SeesEthereal、Humanoid | 1 是，0 否：要不要呼吸、看不看得见虚体、是不是类人生物 |
| CreatureType | 生物类型编号：0 类人、1 异怪、2 动物、3 构装、4 龙、5 元素、6 精类、7 巨人、8 魔兽、9 怪物类人、10 泥怪、11 异界、12 植物、13 亡灵、14 虫类 |
| TypeRace | 职业／专长把生物类型改掉后，它算作哪个 `racialtypes` 行（`fork_creaturetype`、`OW_CREATURE_TYPE`）；没改＝-1。`GetRacialType` 仍回原种族 |
| RaceOverlay | 盖在身上的种族（`racialtypes` 行号），−1＝没有 |
| SizeChange | 暂时的体型改变：1 变大、−1 缩小、0 没有 |
| OwnSize | 本来的体型级别（不算暂时改变） |
| HitDice | 生命骰数：角色等级减去怪物职业里不给生命骰的级（`fork_monclass`）。`GetHitDice` 仍回角色等级 |
| CharacterLevel | 角色等级（各职业等级之和） |
| MonsterClass | 怪物职业的职业行号，−1＝没有（PnP 下一次给满种族生命骰的旧角色也算） |
| MonsterClassLevel | 算作有几级怪物职业（旧角色＝满级） |
| Nondetection | 防侦测的难度（11 或 15＋等级），0＝没有 |
| Endurance | 坚忍给相关检定的加值：4 或 0 |
| LanguageClassSkill | 1＝语言技能对这个生物永远是本职（种族 ForkLangClassSkill） |
| LanguageCount | `fork_language` 的语言数（最多 31）；脚本用它代替写死的 18 |
| LanguagesKnown | 会说的语言（位元，`fork_language` 行号）。玩家是自己的；别的生物见 `OW_LANGS`。经典规则全 1 |
| LanguageSpeaking | 平常说的语言：`OW_SPEAK_LANG` 指定的，不然通用语，不然第一种；−1 没有语言 |
| Literate | 1＝识字（只当过野蛮人且没设 `ZH_LANG_LITERATE` 的是文盲） |
| LiedThisRound | 1＝这一轮说过谎（`OpenWinter.Bluff` 或聊天时勾“当谎话说”） |
| Desiccation | 现在身上的干枯伤害（普通治疗也会治掉，记的量不超过少掉的生命值） |

`Rule` 的名称：Classic（经典规则，看模块变量）；Rules30（PnP 侧用 3.0 版，经典规则下永远 0）；其余是玩家选项，目前整个程序共用一份：TurnActions、ArmorBonus、PowerAttack、Expertise、CritNoStack、LooseManeuverRecovery；Familiars 是主人的 PnP 子规则「魔宠」（新魔宠用 3.5 的）。其他 PnP 子规则单独关掉的状态还没开放给脚本。

### 施放（CurrentCast）

法术每生效一次就有一个编号，当时的资料存成不变的一份。`GetCasterLevel`、`GetSpellSaveDC` 读的是施法者最后一个法术，连放两个法术时，前一个的 `DelayCommand` 会读到后一个；拿着编号就不会。原生函数照旧，经典与 PnP 都能用，只回引擎算好的数字。

- 在生效脚本**开头**取编号、**先存进变量**再传给延迟的函数。`DelayCommand` 的参数到时间才算，写成 `DelayCommand(6.0, Burn(OW_CurrentCast()))` 会得到 −1；`AssignCommand` 也一样。
- 区域效果的进入、离开、心跳脚本，以及区域效果自己的延迟命令，取到的是做出它的那次施放。
- 双生、连锁、重复等每跑一次生效脚本算一次，编号不同。武器命中施法也算。
- 每个施法者留最近 64 次，超过约 2 小时（现实时间）的也可能清掉；还在的区域效果用到的不清。存档会保留。过期回 2。
- `CastDC` 目前等于 BaseDC：引擎还没有只对某个目标的难度调整。以后加了，脚本不用改。

| 名称 | 数值 |
|---|---|
| Spell | spells.2da 列号 |
| CasterLevel | 施法者等级 |
| SpellLevel | 施放时的环位，−1＝不知道 |
| Class | classes.2da 列号，255＝没有（物品、类法术能力） |
| MetaMagic | 施放时选的超魔，含本分叉的高位元（`GetMetaMagicFeat` 可能少几个） |
| BaseDC | 不看目标的豁免难度 |
| FromItem、Spontaneous | 1 是，0 否 |
| Feat | 来自哪个专长，−1＝不是 |
| DomainLevel | 领域位的环位，0＝不是 |
| PowerPoints | 灵能花的点数 |

### 加值（Grant）

引擎记住每个加值的来源，直接算进规则，用来代替皮肤物品上的加值。只在 PnP 生效。

- 项目：Str Dex Con Int Wis Cha、Fortitude Reflex Will AllSaves、`Skill:<skills.2da 列号>`、AllSkills。AC、攻击还没做。
- 类型：alchemical armor circumstance competence deflection dodge enhancement inherent insight luck morale natural profane racial resistance sacred shield size untyped。
- 期限：Session（角色离开游戏为止，存档会保留；登入时再给一次）、Rest（休息也清掉）、Keep（跟着角色存）。
- 条件（ApiLevel 4，接在期限后面，分号隔开，最多 4 个）：`Feat:专长列`、`Class:职业列`、`Class:职业列:最少等级`。全部符合时才算，例如 `Session;Feat:3235`；不符合时自动不算，不必等脚本收回，再符合又算。较旧的引擎对带条件的期限回 −4，脚本照旧办法给。
- 来源：1–64 字，不以 `/` 结尾，例如 `dervish/ac`。同一来源对同一项目再给＝替换，给 0＝收回，所以脚本重跑几次都一样。
- 叠加照 3.5：同类型取最高；dodge、circumstance、untyped 不同来源相加；减值不同来源相加；同一来源对同一件事只算一次。
- 不受原版属性、豁免、技能加值上限限制（那些上限管装备与效果）。
- 属性的 enhancement 与穿戴物品的属性加值取高；皮肤不算穿戴。**法术等效果没有类型，直接相加**（例如士气加值的法术与 morale 会相加）。
- 不是 1 就表示角色身上没有这个加值：照旧办法给；是 1 就把旧办法给的清掉，免得算两次。

## 原版接口的补充

原版就有、以前在 OpenWinter 没有作用的接口。沿用原版名字，不加 ApiLevel。

### 奔跑模式：SetActionMode／GetActionMode 的模式 100

PnP 才有（经典规则拒绝）。玩家在模式列切换「Run」（开了一直跑、再按一次停，不另占按键）；脚本用 `SetActionMode(oCreature, 100, TRUE/FALSE)`、`GetActionMode(oCreature, 100)`。开着时在陆地上移动＝奔跑：速度为平常移动（视为双倍移动）的 倍数÷2，倍数 4，穿重甲或重负载 3，再加 `fork_feat_gift` 的 Run（飞跑专长填 1）。奔跑中失去对 AC 的敏捷加值（有 Run 的不失去）；攻击或施法（物品除外）会停止奔跑。可连续跑体质值那么多轮，之后每轮体质检定 DC 10（每做过一次 +1，加 `fork_feat_gift` 的 RunCheck，耐力专长填 4），失败就停下、休息 1 分钟才能再跑；站着不动满一轮就重新计算。疲惫（力竭）时不能跑。尚未还原（等引擎）：原书奔跑须直线、助跑跳跃 +4（飞跑）；目前路线照寻路、没有跳跃系统。

### GetPlayerDeviceProperty

客户端登入时报一次下列属性（现代、经典界面都报）；之后改窗口大小或设置，要重新登入才更新。其余属性、没报的旧客户端一律得到 −1。脚本算版面前先防 −1 与 0。

| 属性 | 数值 |
|---|---|
| gui_width、gui_height | 窗口宽、高（像素） |
| gui_scale、ui.scale | 界面缩放，百分比（100＝原大）；两个相同 |
| ui.large-font | 1＝开了高分辨率字体，0＝没开 |

### 调试指令（聊天框）

只在单机生效；多人服务器当成普通聊天。指令名不分大小写。

| 指令 | 作用 |
|---|---|
| `##DebugMode 1`、`##DebugMode 0` | 开、关调试模式；不带数字＝切换。不存档 |
| `##dm_runscript 脚本名` | 调试模式开着时执行这个脚本，`OBJECT_SELF` 是玩家角色 |

其他 `##` 开头的文字照常当聊天。

## 变量：公开

没写位置的是生物变量；没写类型的是整数。`OW_RULES_CLASSIC` 为 1 时多数不生效。

| 名字 | 意思 |
|---|---|
| `OW_RULES_CLASSIC` | 模块：1＝经典规则，没设＝PnP |
| `OW_RULES_30` | 模块：1＝已做好 3.0 版的规则用 3.0，没设＝3.5（默认）；`OW_RULES_CLASSIC` 为 1 时不看。目前读它的：法术专攻系列专长的 DC（3.5＝+1／+2／+3，3.0＝+2／+4／+6） |
| `OW_TURN_BASED` | 模块：1＝允许回合制战斗（经典规则下无效；只有核心，还没接上战斗）。主机可在选角画面（规则选择旁）开关；模块自己设了就以模块为准 |
| `OW_PRC_MANEUVERS` | 模块：1＝PRC8 原有的战斗动作照跑 PRC 脚本，没设＝用引擎的 |
| `OW_FLY` | 离地高度（分米），0＝在地面 |
| `OW_SPEED` `OW_SWIM` `OW_BURROW` | 自身的陆地、游泳、掘地速度（尺） |
| `OW_BURROW_WANT` `OW_BURROWING` | 脚本要求掘地；引擎写：现在是否在地下 |
| `OW_CLIMB` | 大于 0＝蛛行 |
| `OW_CLIMB_SPEED` | 生物：攀爬速度（尺），能走岩壁、岩架（不含天花板），在上面按这个速度对 30 尺折算。种族用 `racialtypes` 的 ForkPnpClimb。PnP |
| `OW_CLIMB_DC` `OW_CLIMB_FAST` `OW_CLIMB_ROUND` `OW_CLIMB_OK` | 没有攀爬速度的玩家也能爬岩壁、岩架（PnP，《玩家手册》p.69 攀爬）：在上面每轮（6 秒）攀爬检定。DC＝所在触发范围的整数 `OW_CLIMB_DC`，没有看区域的，再没有看模块的，都没有＝15（粗糙天然岩壁）；触发范围或区域设 −1＝没有抓手，一上去就掉下来；重力（G1 编号 168）以后加在这个 DC 上。加值＝攀爬技能（没有就力量调整值减防具检定减值），再减负重减值。成功该轮四分之一速度前进（生物设 `OW_CLIMB_FAST`＝1 是加速攀爬：检定 −5、半速），差 4 以内原地不动，差 5 以上掉到最近的地面，每 10 尺 1d6（至少 1d6、最多 20d6）；攀爬中受伤马上再检定，没过就掉下来。攀爬中失去对 AC 的敏捷加值与盾牌加值。`OW_CLIMB_ROUND`／`OW_CLIMB_OK` 是生物身上记这一轮检定的内部变数。深水里算游泳不算攀爬。只在走网格本来标为可攀的陡面生效，标了 DC 的地方不会因此变成能爬。尚未还原：抓住坠落的同伴 |
| `OW_REACH` | 生物：近战触及（尺），大于 5 的部分加在近战距离上。种族用 ForkPnpReach。PnP |
| `OW_SEE_ETHEREAL` | 生物：非 0＝看得见虚体生物。种族用 ForkPnpSeeEthereal。PnP |
| `OW_NO_BREATH` | 生物：非 0＝不呼吸：不怕稀薄空气、呛咳、溺水。种族用 ForkPnpNoBreath；亡灵、构装、元素（含 ForkRaceKin 指向它们的）本来就不呼吸。PnP |
| `OW_COLD_PROT` `OW_HEAT_PROT` | 生物：天生的防寒、防热等级；`OW_COLD`、`OW_HEAT` 不超过这个等级时不检定、不受伤。种族用 ForkPnpColdProt、ForkPnpHeatProt。PnP |
| `OW_TYPE` | 生物（字符串）：生物类型，Humanoid、Aberration、Animal、Construct、Dragon、Elemental、Fey、Giant、MagicalBeast、MonstrousHumanoid、Ooze、Outsider、Plant、Undead、Vermin 之一。种族用 ForkPnpType；都没写就照种族行（或 ForkRaceKin）推。PnP |
| `OW_CREATURE_TYPE` | 生物：非 0＝它的生物类型改成这个 `racialtypes` 行（16 元素、24 亡灵…；不能是 0）。职业／专长给的用 `fork_creaturetype`。两种规则都认 |
| `OW_PACT` `OW_PACT_` | 引擎自己用：`fork_race_pact` 的惩罚记成标签 `OW_PACT_<行>` 的超自然临时效果（到期自动收回，脚本可按标签移除来提前解除）；生物区域变量 `OW_PACT`＝受过罚的记号。PnP |
| `OW_NONDETECT` `OW_NONDETECT_SELF` | 生物：身上防侦测的施法者等级；`OW_NONDETECT_SELF` 非 0＝自己施的（难度 15＋等级，否则 11＋等级）。专长给的用 `fork_nondetect`。PnP |
| `OW_RACE_OVERLAY` | 生物：盖在身上的种族，值＝`racialtypes` 行号＋1，0＝没有；由 `OpenWinter.RaceOverlay` 写，脚本只读。盖上时：本族的种族专长拿掉、换上那一行的；那一行的属性调整加在本族的上面；天赋职业、亲族（`IsRace`、针对种族的效果）两边都算；每级额外技能点改照那一行；那一行的自动语言加进会的语言（原本会的不拿掉，例：龙语）；亚种保留本族的、再加那一行的（例：龙血）；种族领域（`fork_race_domain`）两边都认，选的领域合本族或那一行任一边即可；其余种族特性栏一律改读那一行，那一行没写就等于没有：没有头、天生武器（`fork_natural` 的 Race 列）、稳固（`fork_stable` 的 Race 列）、黑暗视觉、昏暗视觉、盲视、带光倍数、闭气、离水窒息、水分依赖、渴、寒热豁免、高原适应、遗言、看见以太、种族法术与豁免（fork_magic）、种族本职技能、矮人穿甲不减速、每日次数。照本族不变（《龙族种族》p.10）：体型与触及、正常专长节奏、外观、行走／游泳／攀爬速度、类型、种族生命骰与等级调整。进存档，换模组也带着。种族外皮脚本自己用 `CreatureInfo` 的 RaceOverlay 判断该给哪一族的效果。PnP |
| `OW_SIZE_LARGER` `OW_SIZE_SMALLER` | 效果标签：`OpenWinter.SizeChange` 放的两个属性效果。脚本可用标签查或移除（移掉一个另一个跟着走，体型还原），不要自己造同标签的效果 |
| `OW_OVERLAY_FEAT_DEBT` `OW_OVERLAY_SKILL_DEBT` | 生物：盖上种族时本族多给、还没退的专长数（首级额外专长）与技能点数（每级额外技能点，先扣未用的点，扣不完的记在这里）。退哪个专长、哪些技能由脚本让玩家选（`NWNX_Creature` 的移除专长、设技能等级），退完脚本把数减掉。换模组也带着 |
| `OW_MATERIAL` | 物品（字符串）：材质名，给 `fork_race_skill` 的 Material 比对。没设就看物品的材质属性（85，`iprp_matcost` 的 Label），再没有看 `baseitems` 的 ForkMaterial 栏 |
| `OW_WATERBREATH` | 能在水下呼吸 |
| `OW_DARKVISION` `OW_BLINDSENSE` | 自身的黑暗视觉、盲感（尺）。盲感也认效果标签 `OW_BLINDSENSE_<尺>`，效果没了就收回 |
| `OW_DIM_SIGHT_PCT` | 模块：昏暗光下的视距（PnP）。户外夜晚（照时钟，或区域设成永远夜晚）看得见、察觉得到的距离＝平常视距×这个百分比（不填＝25）×昏暗视觉倍数（`CreatureInfo` 的 LowLight：2，更好的 4），不超过平常视距；自己带光（`VFX_DUR_LIGHT_*`）至少 40 尺×种族 ForkTorchLight×昏暗视觉倍数；黑暗视觉看到它的距离；带光的目标照平常视距看见。室内照原本光照、经典规则不缩 |
| `OW_LOWLIGHT` `OW_AUTOSEARCH` `OW_BLINDSIGHT` | 生物：效果形式的感官，区域变数非 0，或身上有效果的标签等于这个名字（盲视带尺数：标签 `OW_BLINDSIGHT_60` 或变数填尺数），效果到期、被解除就收回。`OW_LOWLIGHT` 昏暗视觉；`OW_AUTOSEARCH` 不开侦测模式也当成主动搜索（陷阱、躲藏者）；`OW_BLINDSIGHT` 该距离内无视隐蔽与隐形、不用检定就发现。PnP |
| `OW_LANGS` | 非玩家生物会说的语言：字串 `"0;18"`（`fork_language` 行号）或整数位元，模组作者指定；没设就看 `fork_creature_lang`，再看种族 ForkLangAuto，再不然智力 3 以上会通用语、1–2 没有语言。PnP |
| `OW_LANG_ALL` `OW_LANG_HEAR` | 生物：区域变数非 0 或效果标签同名。`OW_LANG_ALL` 巧言术（听懂、会说所有口语）；`OW_LANG_HEAR` 通晓语言（听懂读懂所有语言、不会说）。效果到期就收回。PnP |
| `OW_TELEPATHY` | 生物：心灵感应的尺数（变数或效果标签 `OW_TELEPATHY_100`），范围内与任何有语言的生物互通，说话不过滤。PnP |
| `OW_SPEAK_LANG` | 生物或物件：现在说哪种语言，`fork_language` 行号＋1（0＝平常的）。生物要会说才算；物件（告示、喇叭）没设就说通用语。PnP |
| `OW_GLIB` | 生物：流利（区域变数或效果标签 `OW_GLIB_<施法者等级>`），侦测谎言的法术要过施法者等级检定 DC 15＋这个等级 |
| `OW_SUBTYPE` | 生物：自己的亚种，字串 `"Fire"` 或 `"Fire;Cold"`（`OpenWinter.HasSubtype` 认） |
| `OW_NO_HEAD` | 生物：1＝没有头（斩首无效），−1＝不管种类一律有头 |
| `OW_BAB_FLOOR` | 基本攻击加值至少这么多 |
| `OW_FORM_ADD` `OW_FORM_STR` `OW_FORM_DEX` `OW_FORM_CON` | 变形在自身属性上加值 |
| `OW_MIGHTY` | 额外骰数，用掉即清 |
| `OW_GRAB` | 1＝天生武器命中后自动擒抱较小的生物 |
| `OW_GRAPPLE_REQ` | 物件：要擒抱的目标 |
| `OW_GRAPPLE_DRAG` `OW_GRAPPLE_TO` | 物件：拖动的对象；选好的地点 |
| `OW_DROP_WEAPON` | 立刻放下手中武器 |
| `OW_TRIP_DROP` | 1＝绊摔失败时可丢下武器 |
| `OW_OVERRUN_AVOID` | 玩家生物：1＝被冲越时闪开而不是挡（有精通冲越则无效） |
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
| `OW_FLY_SPEED` `OW_FLY_MAN` `OW_GLIDE` | 飞行速度（尺）；机动 1 笨拙至 5 完美（没设为 3）；滑翔速度（尺）。0 或没设＝不会飞。职业能力、法术给飞行都设这组；怪物的飞行由 `fork_monster.2da`（编号 200）进世界时写进这组变量 |
| `OW_SEES_WITH` | 玩家角色的物件变量＝一个生物：设着时，那个生物察觉到（看见或听见）的生物也给这个玩家显示，就像自己的角色察觉到。只是显示：偷袭、隐匿、借机攻击和角色自己的察觉都不变。那个生物要和角色在同一张地图（客户端只显示一张）；不在、死了、没了就什么都不加。不进存档，删掉变量就结束。两种规则都算 |
| `OW_NO_HANDS` | 1＝没有手（眼魔），-1＝有手（不论种族）；没设照 `racialtypes` 的 ForkNoHands（叠加种族看叠加那行）。不能装头、身、手套、双手、披风、戒指；只能用穿在其他栏的物品和卷轴。`ForkNoHands.HandItem` 是奥术之手的钩子。两种规则都算 |
| `OW_FLY_HOVER` | 1＝不论机动都能悬停（盘旋专长）；没设照机动（良好以上才能）。PnP |
| `OW_FLY_HD` `OW_FLY_FREE_HD` | 能飞所需的生命骰；从多少生命骰起飞行不累（没设＝从不累） |
| `OW_FLY_HEIGHT` | 巡航高度（分米，没设为 45） |
| `OW_FLY_WANT` `OW_FLY_EXERT` | 设了＝要飞，拿掉＝降落；设了＝累了也继续飞 |
| `OW_DIVE` `OW_DIVE_ANY` | 物件：俯冲的目标；1＝任何武器都能俯冲 |
| `OW_HENCH_MANUAL` | 队友：1＝由玩家选升级，`LevelUpHenchman` 不升它，只回答会到的等级 |
| `OW_HENCH_NO_CHOICE` | 模块：1＝玩家不能替队友选升级 |
| `OW_UNTIL_REST_` | 前缀：这样命名的整数变量在休息时自动清掉 |
| `OW_JumpArcOff` | 模块：1＝跳跃用原版（只有脚本读，引擎不读） |

## 变量：内部

引擎自己记账，或给客户端、诊断用。

`OW_PNP_OFF`（模块：关掉的 PnP 子规则，World.PnpRules.cs） `OW_MANEUVERS_MOVED` `OW_DEATH_PANEL` `OW_DEATH_PANEL_HELP`
`OW_Barred1` `OW_Barred2` `OW_COOP_BY` `OW_COOP_META` `OW_COOP_UNTIL` `OW_TRIGGER_META`
`OW_DECIPHER_RANKS_` `OW_DISG_APP` `OW_DISG_BODY` `OW_DISG_CHECK` `OW_DISG_COLORS` `OW_DISG_GENDER` `OW_DISG_MODEL`
`OW_DISG_ON` `OW_DISG_PHENO` `OW_DISG_TAIL` `OW_DISG_WINGS`
`OW_DRY_CHECK` `OW_DRY_COUNT` `OW_DRY_ROUND` `OW_SEA_AT` `OW_SOAK_AT` `OW_WET_AT` `OW_NATURAL_STR`
`OW_SWIM_BREATH` `OW_SWIM_DROWN` `OW_SWIM_OK` `OW_SWIM_ROUND` `OW_SWIM_UNDER`
`OW_ExpertiseStep` `OW_PowerAttackStep` `OW_FullRoundActionUsed` `OW_ImmediateActionUsed` `OW_MoveActionUsed`
`OW_StandardActionUsed` `OW_SwiftActionUsed`
`OW_GOSSIP_` `OW_KNOW_` `OW_TRACK_AGAIN` `OW_WAGE_DAY` `OW_KNACK` `OW_SHARE_OFF` `OW_SHARED_BY` `OW_SHARED_SPELLS`
`OW_GRAPPLE` `OW_GRAPPLE_MARK` `OW_NET` `OW_ROPE` `OW_NL_DOWN` `OW_NL_STAGGER` `OW_NL_TICKING`
`OW_PSI_ADV_` `OW_PSI_SPENT` `OW_SANCTUM_AREA` `OW_SANCTUM_DAY` `OW_SANCTUM_X` `OW_SANCTUM_Y`
`OW_FATIGUE`（也是效果标签） `OW_FATIGUE_APPLIED` `OW_FATIGUE_WEATHER` `OW_UNTIL_REST_FATIGUE` `OW_UNTIL_REST_DRY`
`OW_DRY_HOURS` `OW_HUNGER_HOURS` `OW_THIRST_NL` `OW_HUNGER_NL` `OW_WEATHER_NL`
`OW_RUN_SECS` `OW_RUN_CHECKS` `OW_RUN_LAST` `OW_RUN_REST` `OW_FLY_STATE` `OW_FLY_DAY` `OW_FLY_SECS` `OW_DIVE_AC` `OW_ITEM_DAMAGE` `OW_TOTAL_DEFENSE` `OW_FIGHT_DEFENSIVELY` `OW_CHARGE_AC`
`OW_GRANTS` `OW_PERF`（环境变量）
`OW_LIED`（生物上次说谎的时间，一轮内算“这一轮说了谎”） `OW_DESICCATION`（生物身上的干枯伤害） `OW_SEEN_THROUGH`（说谎者身上：识破过他唬骗的生物编号）

## 资料表

| 表 | 栏位 | 用途 |
|---|---|---|
| `fork_optional` | ModelHak TableHak Table From To | 有装别的包时借用它的模型 |
| `fork_magic` `fork_class_magic` | Race Feat Local Kind Descriptor Subschool School Caster CasterRace CapToLevel Bonus（选填 Save、PerLevels） | 按描述子加减施法者等级与豁免；Save（只对 SAVE 行）1 强韧、2 反射、3 意志：只加在这一种豁免上，空＝全部（卓尔对法术的意志 +2）。PerLevels：每满这么多角色等级，加值再 +1（元素裔每 5 级 +1） |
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
| `fork_weaponends` | BaseItem Size End NumDice Die CritMult Type | 双头武器两端不同的伤害、重击倍数与类型（PnP；按持用者体型） |
| `fork_exotic` | BaseItem Light Double Reach Trip | 异种武器 |
| `fork_blade` | BaseItem | 匕首类武器 |
| `fork_natac` | Feat Bonus | 专长给的天生护甲 |
| `fork_resist` | Feat Class Type MinLevel Amount Companion | 专长给的能量抗力 |
| `fork_party_save` | Feat Bonus | 全队对法术豁免 |
| `fork_knack` | Feat Class | 龙伙伴的法术天赋：看哪个职业的等级 |
| `fork_knacklist` | Color Spell | 各色龙会的奥术 |
| `fork_dragon` | Race HD Age 属性、Natural、DR、SR 等 | 真龙种族的年龄阶段 |
| `fork_language` | Name 等（选填 Secret Syllables Opener Closer Laugh Gesture） | 语言，最多 31 行；Secret 1＝秘密语言（德鲁伊语），种族的 `*` 选不到，听不懂时也不给语气与肢体。Syllables 假话音节（空格分开）、Opener／Closer／Laugh 口头禅、Gesture 肢体（`;` 分开、照 `fork_lang_mood` 行序；填 strref 时是第一行的，后面依序）；格子可填 strref 或直接写字。PnP 下聊天（说话、耳语、喊叫）、`SpeakString`、对话树 NPC 台词照语言过滤：懂的人看到原句（不是通用语时带〔语言名〕），不懂的人只收到假话，原句不送；对话树台词队伍里同区域有人懂就照常；DM 一律看到原句。聊天协定可带语言与“当谎话说”（旧客户端不带就用平常的语言）。种族自带的语言写在 `racialtypes` 的 ForkLangAuto、ForkLangBonus；已有角色进入游戏时补上 ForkLangAuto，不收回已学的 |
| `fork_creature_lang` | Tag Appearance Race Langs | 哪种生物会说什么语言（Langs `"0;18"`）。三栏只填一栏，先 Tag 再外观再种族，取最先符合的；生物自己的 `OW_LANGS` 优先。PnP |
| `fork_lang_mood` | Label Name Words | 听不懂时判断语气：Words 是关键词（`;` 分开，中英都可），句子含其中一个就是这行；Label 为 Question 的那行给问句，Laugh 的那行改用语言的笑声。Name 是显示的语气名。格子可填 strref 或直接写字（`_` 代空格） |
| `fork_psionics` | Class Book Powers Ability | 灵能职业 |
| `fork_powers` | Spell Script Augment | 有脚本的灵能 |
| `fork_natural` | Race Name BaseItem Count NumDice Die Secondary Armed（选填 Feat Class MinLevel DamageType DamageDice Iterative Classic） | 种族的爪、啮咬等天生武器（PnP）；Armed＝手持武器时还能用几次。选填栏：Feat、Class＋MinLevel＝有这个专长／职业等级才有（Race 可留空；填了的条件都要符合，三个都空的行不算）；DamageType＋DamageDice（`iprp_damagetype`、`iprp_damagecost` 行号）＝每次命中另加的伤害（火元素猛击 1d6 火）；Iterative 1＝空手时当武器用，取代拳头，照基本攻击加值打迭代攻击、全额力量；Classic 1＝经典规则下也给 |
| `fork_race_pnp` | Race Feat Op | PnP 下种族专长增减 |
| `fork_race_uses` | Race Feat PerHD（选填 Uses、Ability、MinScore） | PnP 下种族专长的每日次数：Uses 取代原次数，PerHD 随生命骰增加；Ability（0–5）现值低于 MinScore 时次数为 0（侏儒类法术要魅力 10）。任何种族行都可用 |
| `fork_feat_save` | Feat SaveType Bonus Pnp（选填 Type Cond Spells School） | 选填栏：Type＝加值类型名（sacred、morale…），PnP 下同名只取最高，经典直接相加；Cond＝生物区域整数变数名，非 0 才算；SaveType 留空的行＝对法术的豁免，用 Spells（法术编号 `1;2;3`）或 School（`spells.2da` 学派字母）指定，石化这类没有豁免类型的用 Spells 列法术。专长对某种豁免类型（SAVING_THROW_TYPE_* 编号，如寒冷 12、火焰 7）的加值，多行相加。Pnp 0＝两种规则都给，其他或空＝只在 PnP。天候的寒热检定不算。同一加值若脚本（PRC 的 `PRCMySavingThrow`）也在给，要先把脚本那份关掉再填表，否则重复 |
| `fork_nondetect` | Feat Level Self | 有这个专长的生物恒定防侦测：Level＝防侦测的施法者等级（空或 0＝生命骰），Self 1＝难度 15＋等级（否则 11＋）。对它施放预言系法术、或观察者身上的真知术、识破隐形要看穿它时，施法者掷 1d20＋施法者等级，没过就对它无效（每个效果对每个生物只掷一次）。PnP |
| `fork_darkvision` | Feat Class MinLevel Feet Extra | 专长或职业等级给的黑暗视觉（Feat 与 Class 至少填一个，都填则都要符合）：本来没有的取符合行里最大的 Feet，其余符合的行（或本来就有的）各加 Extra 尺。PnP；经典不分距离，不读 |
| `fork_race_skill` | Race Skill Bonus Terrain Material | 种族附条件的技能加值。Terrain＝地形名（`OW_TERRAIN` 那套：Forest、Frozen、Rock、Underground……），生物站在那种地形才有，算进 `GetSkillRank`；Material＝材质名（`;` 分隔多个，不分大小写），只在“关于一件物品”的检定里有：`GetIsSkillSuccessful` 的对象是物品时引擎自己加，脚本自己掷的用 `OpenWinter.SkillBonusFor`。商店算每件物品的价钱时也加：估价（技能 20）有 Material 的行，每 1 点＝那一件的价钱对玩家有利 1%（买价减、卖价加；同开店时脚本那次估价检定的点数算法）。两栏都填＝都要符合；都空＝无效（无条件加值写在专长或外皮）。多行相加。PnP |
| `fork_trees` | Appearance | 哪些可放置物外观（`placeables` 行号）算树，给 `OpenWinter.NearestTree`、`TreesWithin`。两侧都读 |
| `fork_monclass` | Class Level HD Race RacialClass RacialHD Str Dex Con Int Wis Cha Natural DR DRPower SR Cold Fire PoisonSave（选填 DRBypass） | 怪物职业，每个职业等级一行。HD 0＝这一级不给生命骰：生命值 0、没有技能点、专长与属性点（专长每 3、属性每 4 的节奏照生命骰数算）；攻击、豁免照职业自己的表（空级重复上一行）。其余栏＝到这一级为止的总和：属性、天然护甲、减伤（DRPower＝能破它的增强值，空＝都破不了）、法抗、寒冷／火焰抗力与毒素豁免加值（100＝免疫）。有这个职业等级的角色两侧都照表给；变形时不算。PnP 才有：Race（任一行填）＝只有这个种族能选、这个种族首级只能选它；没升满不能选别的职业；RacialClass＋RacialHD＝旧角色在那个种族职业有这么多生命骰、又没有怪物职业等级的，生命骰满了视为满级，不满给到那么多生命骰对应的那一级。DRBypass＝原书能破减伤的条件（文字，取到这一级为止最后一行），写法照伤害减免表：magic epic good evil lawful chaotic silver coldiron adamantine bludgeoning piercing slashing，`+` 全要、`\|` 任一、`-` 都破不了，例：链魔 `silver\|good`。分辨武器材质与阵营的伤害减免还没进引擎，现在命中仍照 DRPower 算；脚本可读 `OpenWinter.Game.Rules.ForkMonsterClass.DamageReductionBypass`，那套减伤并入后改看这栏 |
| `fork_spell_type` | Spell Type | 只对一种生物类型有效的法术（魅惑人类＝Humanoid；同一法术可列多行）。目标的种族行（ForkPnpType）或自身（`OW_TYPE`）明写了别的类型就免疫；没写类型的目标照旧由法术脚本判断。PnP |
| `fork_creaturetype` | Feat Class MinLevel Race Type Classic | 职业等级或专长把角色的生物类型改掉（元素学者 10 级变元素）：Race＝改成的 `racialtypes` 行，Type＝类型名（同 `OW_TYPE`，空＝照 Race 行推），多行符合取最后一行；Classic 1＝经典也改（空＝只 PnP）。改后看新类型的：对种族的效果与物品属性（vs race 加值、伤害、命中触发）、宿敌、对种族的战斗训练、生物类型（`fork_spell_type`、类人与否）、要不要呼吸。不变的：`GetRacialType`、物品使用限制、专长先决、种族给的一切（查新类型用 `CreatureInfo` 的 TypeRace） |
| `fork_feat_gift` | Feat Land Fly Swim Climb DR（选填 Run RunCheck） | 专长给身体的加值（两种规则都算，同一专长或多个专长相加）：Land／Fly／Swim／Climb＝该速度加几尺（Fly／Swim／Climb 只加在本来就有的速度上，Land 一律加；经典下 Land 按比例加快）；DR＝伤害减免 x/–，叠加在生物其他减免最高的那个之上。《龙族大全》提高速度＝Land 10 Fly 20 Swim 10 Climb 10；忍受打击＝DR 2；Run＝奔跑倍数加几、并保住奔跑时的敏捷加值（飞跑＝1），RunCheck＝继续奔跑的体质检定加值（耐力＝4），见「奔跑模式」 |
| `fork_race_domain` | Race Must Only | 种族限制牧师的领域：Must＝两个领域里必须有一个是它（风元素裔必须选风）；Only＝两个领域都只能从这份清单里选（`;` 分隔，空＝不限）。同一种族可以多行。建角、升级选领域与套装自动补全都照它；建角数据每个种族带 `domainMust`、`domainOnly` 给客户端筛选。已经选好的角色不动（合法性重放不查）。PnP |
| `fork_race_pact` | Race VsRace VsAppearance VsSubtype Hours Attack Save Caster LoseFeats | 种族的誓约：这个种族攻击或试图伤害（攻击、战技、有害法术）某类生物后受罚。VsRace＝对方种族行，VsAppearance＝对方外观行（`;` 分隔），VsSubtype＝对方子类；填了的都要符合。Hours＝持续游戏小时（空＝24），Attack／Save／Caster＝攻击检定、全部豁免、施法者等级各减多少，LoseFeats＝期间不能用的专长（`;` 分隔，GetHasFeat 为假）。再犯重新计时、不叠加。例：林君精灵打绿龙 `107 11 <绿龙外观> **** 24 1 1 1 <树行专长>`。PnP |
| `fork_subtype` | Subtype Appearance | 元素子类 |
| `fork_terrain` | Tileset Terrain | 地砖集当作哪种地形 |
| `fork_itemhp` | BaseItem Hardness HP | 物品的硬度与生命值（击破） |
| `fork_maneuver` | Feat Spell Kind | 哪个专长、或选单专长的哪个选项（Spell）是哪个战斗动作（Kind 含 BullRush Overrun Charge ChargeBullRush ImprovedBullRush ImprovedOverrun） |
| `fork_weaponuse` | BaseItem Trip Disarm Drop | 武器可否绊摔、卸除加值、被反绊时可否丢下 |
| `fork_stable` | Race Feat Bonus | 特别稳固的种族或专长（抵抗绊摔等） |
| `fork_defend` | Class MinLevel | 防御式战斗与全力防御加上等级的职业 |

原版表里加的栏：`racialtypes` 的 ForkSubtype（亚种 `Fire;Cold`）、ForkNoHead（1＝没头，`appearance` 也有这栏）、ForkNoHands（1＝没有手，见变量 OW_NO_HANDS）、ForkRaceKin、ForkSource、ForkSpeed、ForkSwim、ForkPnpSwim、ForkWaterDays、ForkSeaDays、ForkDarkvision、ForkLowLight、ForkPnpLowLight、ForkBlindsight、ForkPnpBlindWater、ForkPnpBreath、ForkPnpDry、ForkPnpDryDays、ForkPnpAltitude、ForkPnpColdSave、ForkPnpHeatSave、ForkTorchLight、ForkClassSkills、ForkPnpFavored、ForkPnpFavored2（第二个天赋职业，`classes` 行号；两个都不计多职业惩罚）、ForkPnpClimb、ForkPnpReach、ForkPnpSeeEthereal、ForkPnpNoBreath、ForkPnpColdProt、ForkPnpHeatProt、ForkPnpType、ForkLangAuto、ForkLangBonus（`fork_language` 行号如 `0;18`；ForkLangBonus 写 `*`＝非秘密语言任选）、ForkLangClassSkill、ForkPnp＋属性＋Adjust；`feat` 的 ForkAllFeats、ForkCreatureType（专长只给这些生物类型：`Dragon` 或 `Dragon;MagicalBeast`，类型名同 `fork_creaturetype` 的 Type；看职业／专长改过的类型）；职业先决表（`cls_pres_*`）的新 ReqType：ALIGNMENT（ReqParam1＝允许的阵营 `LG;NG`，或九格位元 LG LN LE NG N NE CG CN CE＝1 2 4 … 256；原版 ALIGN 照旧不挡）、DR（ReqParam1＝减免量，ReqParam2＝要挡得住的武器强度，0＝“/魔法”；算真龙、怪物职业、穿戴、永久效果与 `fork_feat_gift` 的 DR）、ABILITY（ReqParam1＝属性 0–5 力敏体智感魅，ReqParam2＝最低原始值）；来源书 ForkBook。`baseitems` 的 ForkMaterial（这类物品预设的材质名，见 OW_MATERIAL）。

## 引擎代码接口（C#）

不是脚本接口，给引擎内别的工程（编辑器、工具）用；测试不检查这一节。

| 接口 | 用途 |
|---|---|
| `Text.Encode(string, TextMode)` | 字符串写成字节。`Auto`（默认）：读得出是译文的整串写 UTF-8，否则同 `Mixed`；`Mixed`：能放进 Windows-1252 的字符写单字节、其余写 UTF-8（旧写法）；`Utf8`、`Gbk`、`Big5`、`Windows1252`：整串按该编码，编码里没有的字符写成 `?`。颜色码 `<cRGB>` 的三个字节在各模式下都照原样。GFF 的 `ExoString`、`LocString` 用 `Auto` 写。 |
| `Text.Detect(bytes)` | 判定字节的写法：`Ascii`、`Utf8`（整串合法 UTF-8）、`Mixed`（UTF-8 字符夹着零散字节：旧的混合写法，或双字节编码）、`SingleByte`（没有 UTF-8 字符）。分不出 GBK 与 Big5。 |
| `Gff.Read(bytes)` | 读 GFF。结构的字段索引有两种写法：标准的字节位移，和部分第三方工具写的“第几项”（Shadowlords 1–5 的 `module.ifo`）；读之前按“每个字段恰好被指到一次”判别，只有“第几项”的读法明确更好时才用它，标准文件的结果不变。短于 56 字节读成空结构、不看版本、不认得的字段类型读成 0。 |
| `Gff.ReadStrict(bytes, out GffInfo)` | 同上，但遇到这些就抛 `InvalidDataException`：短于 56 字节、版本不是 `V3.2`、表头六张表有哪张超出文件、没有根结构、字段类型不认得。`GffInfo`：`FileType`、`Version`、`EntryIndexed`（字段索引是“第几项”那种）。`Gff.Write` 一律写标准格式。 |
| `World.ActGates`（`Add` / `Remove` 一个 `Func<GameObject, ActHold>`） | 行动闸：让单个对象这一步不行动。每个世界步开头对每个对象问一次所有的闸，结果取并集。`ActHold.Hold`：不移动（路径保留）、动作队列不跑（队列保留，`ClearAllActions`、新动作照常能改它）、战斗轮不走也不出手；被打、受伤、死亡照常结算，心跳以外的事件照常。`ActHold.Heartbeat`：心跳不发，放开后那一步补发一次。被 `Hold` 的时间不计入它自己的时限：动作等待用 `World.ActionGameTime`（在它行动时已减去被停的秒数；别处要用 `World.ActionClock(o)`），它的战斗计时（轮起点、施法轮、防御轮、敌对时限、每轮次数）跟着顺延。`ActGates.Held(o)` 是累计被停秒数，`Now(o)` 是这一步的结果。没有登记闸时行为不变。存档只留各对象累计被停的秒数，不留闸本身（闸是代码）：读档后 `Count` 为 0，登记的一方要自己再 `Add` 一次。未涵盖：以“最近 6 秒内”判定的冲锋、冲越、协助他人、五尺步记录仍按世界时间过期。 |
| `CombatSystem.CombatEntered(who, foe)` / `CombatLeft(who)` | 事件：生物进入战斗（`GetIsInCombat` 变真）与脱离战斗。`foe` 是已知的对手：攻击目标、打它的人、有害法术或脚本伤害的另一方；不知道时为 null。已在战斗中的生物换了新对手不会再发（要逐次的用 `AttackResolved`）。 |
| `CombatSystem.RoundDriver`、`BeginRound(c)`、`EndRound(c)` | 轮边界交给外部：`RoundDriver` 是 `Func<Creature, bool>`，回 true 的生物不再由 6 秒时钟结束、重开轮；每轮次数（借机、招架、顺势斩等）与 `TurnEconomy.NewRound` 只在 `BeginRound` 刷新，`OnEndCombatRound` 只在 `EndRound` 执行（同时丢掉没打完的攻击、结束施法轮）。有攻击指令时，进入触及范围仍会排一轮攻击并打完，下一次 `BeginRound` 之前不会再排第二轮；轮间绕步不走。null 或回 false：照原来的计时。 |
| `CombatSystem.Initiative(c)` | 先攻加值：敏捷调整、先攻专长、脚本设的修正、fork 规则加的（属性检定减值、Dervish）。玩家进战斗时显示的先攻骰用的就是它。`InitiativeModifier` 是旧名，结果相同。 |
| `NssCompiler.Analyze(source, name, defs, include, mainOnly = false)` → `NssAnalysis`；`NssCompiler.EngineSymbols(defs)` | 只检查脚本、不产生 NCS（给编辑器用）。`Diagnostics`：`NssDiagnostic(File, Line, Column, Severity, Message)`，行列从 1 起、不知道时为 0，`Message` 与 `Compile` 的英文字样相同；**目前只回第一个错误**；词法、语法错误有列，类型检查阶段的错误只有行（列为 0）。没有 `main`（或 `StartingConditional`）的文件不算错，只给一条 `Warning`，而且文件里每个有函数体的函数都检查（`Compile` 只检查 `main` 用得到的）。`Symbols`：`NssSymbol(Name, Kind, Type, Signature, File, Line, Column, Engine, Container)`，`Kind` 为 `Function`／`Global`／`Constant`／`Struct`／`Field`／`Parameter`／`Local`；含 `#include` 进来的文件里声明的；函数有原型又有实现时位置取实现；`Container` 是参数、局部变量所属的函数或字段所属的结构；语法出错之前看到的仍会回。`Includes`：`NssInclude(Name, FromFile, Line, Found)`，每条 `#include` 一笔，找不到的 `Found = false`（同时是一条错误）。`EngineSymbols` 是 `nwscript.nss` 的函数与常量（`Engine = true`，文件名 `nwscript`，有行无列），每份 `defs` 只建一次，`Analyze` 的 `Symbols` 不重复带。可在任何线程调用。`Compile` 的行为与输出不变。 |
| `Tileset.Load(rm, name)` → `Tileset?`；`Tileset.Parse(bytes, resRef)`；`rm.Tileset(name)`（`OpenWinter.Aurora.Formats`） | 把地块集 `.set` 读成有类型的数据，不依赖 NWNX 与 `Game`。`Load` 每个 `ResMan` 只解析一次（`ClearCaches`、`Dispose`、对 `.set` 设 `SetOverride` 时丢弃），没有这个文件回 `null`。`Tileset`：`ResRef`、`Name`、`Version`、`UnlocalizedName`、`DisplayNameStrRef`（没写为 -1）、`Interior`、`HasHeightTransition`、`Transition`（没写为 5）、`EnvMap`、`Border`、`Default`、`Floor`、`Grass`、`Terrains`／`Crossers`（`TilesetTerrain(Name, StrRef)`）、`PrimaryRules`（`TilesetRule(Placed, Adjacent, Changed)`，各为 `TileCorner(Terrain, Height)`）、`Tiles`（下标就是地块编号，共 `[TILES] Count` 个；`Tile(id)` 越界回 `null`）、`Groups`（`TilesetGroup(Name, StrRef, Rows, Columns, Tiles)`，空格为 -1）、`TerrainIndex(name)`／`CrosserIndex(name)`、`Raw`（原 `Ini`，模型没带的键从这里取）。`TilesetTile`：`Id`、`Model`、`WalkMesh`、`ImageMap2D`、`Corners`（`TopLeft`／`TopRight`／`BottomLeft`／`BottomRight`）、`Edges`（`Top`／`Right`／`Bottom`／`Left`，没有为 `""`）、`Doors`（`TileDoor(Type, X, Y, Z, Orientation)`，文件算了数却没写的那扇 `Type = -1`）、`MainLight1/2`、`SourceLight1/2`、`AnimLoop1/2/3`、`Sounds`、`PathNode`、`Orientation`、`VisibilityNode`、`VisibilityOrientation`、`DoorVisibilityNode`、`DoorVisibilityOrientation`；`Rotated(orientation)` 回地块按区域的 `Tile_Orientation` 转过之后四角四边的实际位置（逆时针，每次 90°：原来在右边的转到上边，与区域加载器转模型的方向相同；上＝区域 +Y，右＝+X）。地形、过道名在文件里大小写不一致，比较请用 `Tileset.Names` 或 `TileCorner.Matches`／`TileCorners.Matches`／`TileEdges.Matches`（不分大小写）；`TileCorner.Label` 是 NWNX_Tileset 的写法（每级高度一个 `+`）。读法照 `Ini`（节名键名不分大小写、重复时取最后一个）。**现有读 `.set` 的地方（`TilesetPlugin`、`AreaLoader`、`AreaInstancing`、工具）还没改用它，行为不变。** |

## 保留

别的分支已经在用、还没并进来的名字（2026-12-01），先占住免得撞名。并进来时移到上面对应的小节。

| 分支 | 名字 |
|---|---|
| zh-rel | `OW_BLINDSIGHT_30` `OW_DEVIL_FAVOR` `OW_FLATFOOTED` `OW_MED_COUNTERS` `OW_MED_COUNTERS_LEFT` `OW_MED_DONE` `OW_MED_LEFT` `OW_MED_META` `OW_MED_USES` `OW_SIGILS_OUT` `OW_TURN_BONUS` `OW_WORDS` `OW_WORD_ARMED` `OW_WORD_EMPTY` `OW_WORD_KEPT` `OW_WORD_LEVEL` `OW_WORD_META` `OW_WORD_REQ` `OW_WORD_SPENT_` `fork_devil` |
| zh-classes-systems2 | `OW_BURROW_HUNTS` `OW_ODOUR` `OW_TREMOR` `OW_CEILING` `OW_CLINGING` `OW_DRAGON_KIN` |
| zh-classes-kensai | `OpenWinter.KensaiQuote` `OpenWinter.KensaiImbue` `OpenWinter.KensaiBaseSave` `OpenWinter.KensaiLawful` `fork_kensai` |
| zh-classes-loremaster | `fork_extrafeat` `fork_featbonus` `fork_skillfeat` `fork_slotfeat` |
| zh-newsys-combat | `OpenWinter.CombatManeuver` `OpenWinter.GrappleState` `OpenWinter.GrapplePartner` `OW_ON_GRAPPLE_BEGIN` `OW_ON_GRAPPLE_END` `OW_ON_GRAPPLE_PIN` `OW_ON_GRAPPLE_ESCAPE` |
