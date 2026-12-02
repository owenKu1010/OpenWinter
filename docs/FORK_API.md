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
| `OpenWinter.CombatManeuver` | 动作、攻击者、目标、加值、选项 | 0 旧引擎或经典规则（照旧走 PRC 老函式），1 成功，2 失败，−1 没有这个动作，−2 不是生物，−3 现在做不了，−4 没有这个选项（见下） |
| `OpenWinter.GrappleState` | 生物 | 0 擒抱不归引擎管（经典规则、`OW_PRC_MANEUVERS`、`fork_maneuver` 没有 Grapple 列），1 没在擒抱，2 擒抱中，3 压制着别人，4 被压制 |
| `OpenWinter.ProvokeAoO` | 生物 | 打借机的数量（0 没人或旧引擎），−1 经典规则，−2 不是生物（见下） |
| `OpenWinter.FeatLevel` | 生物、专长 | `fork_featlevel` 算给这个专长的职业等级合计（见下） |
| `OpenWinter.GrapplePartner` | 生物、序号（从 0） | 跟它擒抱的生物；压制它的或被它压制的排第一；超过个数回 OBJECT_INVALID |

`CreatureInfo` 的名称（不分大小写）：

| 名称 | 数值 |
|---|---|
| BaseFortitude、BaseReflex、BaseWill | 职业等级给的基本豁免，不含属性、专长、效果 |
| LandSpeed | 现在的陆地速度（尺）：种族或自身的，加上武僧、野蛮人，扣掉中甲重甲（照 PnP 子规则）；经典规则一律 30 |
| SwimSpeed、BurrowSpeed | 游泳、掘地速度（尺），0＝没有 |
| Darkvision、Blindsight | 尺；0＝没有，−1＝不限距离（经典规则） |
| FlyHeight | 现在离地的高度（分米） |
| Swimming、Burrowing、SpiderClimb、BreathesWater | 1 是，0 否 |
| Nonlethal | 累计的非致命伤害 |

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

### 战斗动作（CombatManeuver）

`ow_inc` 的 OW_CombatManeuver(动作, 攻击者, 目标, 加值 = 0, 选项 = "")：照 3.5（PHB p.154–158）当场做一次，不看也不扣攻击者的动作。

- 动作（不分大小写）：`trip` 绊摔、`disarm` 卸除、`bullrush` 冲撞、`overrun` 冲越、`grapple` 擒抱、`sunder` 击破武器、`sundershield` 击破盾牌。
- 加值：加在这个动作自己的检定上（绊摔、冲撞、冲越的对抗检定；卸除、击破的对抗攻击骰；擒抱开始那一次检定）。
- 选项用分号隔开：`no-aoo` 不引发借机；`no-touch` 免接触攻击（`hit` 同义：这一击已经命中）；`no-counter` 失败时对方不反绊、不反卸除，冲撞与冲越失败也不退后、不倒地；`follow` 冲撞者跟着推（没有就只推 5 尺、自己不动）；`not-grappled` 擒抱只用一个肢体抓：检定 −20，自己不算被擒抱。
- 回 0 时什么都没发生：脚本照旧走 PRC 的 `DoTrip`／`DoGrapple` 等。擒抱另要 fork_maneuver 有 Grapple 列。
- 精通绊摔、精通卸除等专长照常算（免借机、+4、绊倒后补一击）。

擒抱事件（`NWNX_Events_SubscribeEvent`；都带 `HOLDER`、`HELD` 两个对象，脚本的 OBJECT_SELF 是 HOLDER）：见「变量：公开」的 OW_ON_GRAPPLE_*。

### 引发借机（ProvokeAoO）

`ow_inc` 的 OW_ProvokeAoO(目标)：周围威胁目标的每个敌人照引擎的借机规则各打一次（奥图迷舞术之类）；每轮借机次数、隐匿、招架照常算。回打借机的数量（0 没人，或旧引擎）、−1 经典规则（什么都不做）、−2 不是生物。C#：`CombatSystem.ProvokeByScript`。

### 专长等级（FeatLevel）

`ow_inc` 的 OW_FeatLevel(生物, 专长)：fork_featlevel 里 Level 为 1 的各职业等级相加（没列回 0，旧引擎也回 0）。C#：`ForkFeatLevels.Level`、`ForkFeatLevels.ExtraUses`。

### 重击时武器能力的额外骰不乘倍

桌面规则（DMG p.224）：物品的伤害加成属性（含对阵营、对种族的）里有骰的（iprp_damagecost NumDice 大于 0，例如火焰 1d6）重击时只掷一次，不乘倍；固定数值的照样乘。经典规则照原版，每倍都再掷。职业放进武器的能力（fork_weaponability 表）也是物品属性，一样适用。

## 原版接口的补充

原版就有、以前在 OpenWinter 没有作用的接口。沿用原版名字，不加 ApiLevel。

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
| `OW_WATERBREATH` | 能在水下呼吸 |
| `OW_DARKVISION` `OW_BLINDSENSE` | 自身的黑暗视觉、盲感（尺） |
| `OW_BAB_FLOOR` | 基本攻击加值至少这么多 |
| `OW_FORM_ADD` `OW_FORM_STR` `OW_FORM_DEX` `OW_FORM_CON` | 变形在自身属性上加值 |
| `OW_MIGHTY` | 额外骰数，用掉即清 |
| `OW_GRAB` | 1＝天生武器命中后自动擒抱较小的生物（PnP 且有擒抱资料时走新的擒抱：免接触、免借机，照 `fork_grab` 的缺省值） |
| `OW_GRAB_OFF` | 1＝这个生物命中后不自动抓（玩家或脚本关掉精通擒拿） |
| `OW_GRAB_HOLD` | 1＝`fork_grab` 里 HoldOnly 为 2 的列改用「只用命中的肢体抓」（检定 −20、自己不算被擒抱）；没设就照一般擒抱 |
| `OW_GRAPPLE_BONUS` `OW_GRAPPLE_ESCAPE` `OW_GRAPPLE_RESIST` | 脚本加的擒抱加值：全部擒抱检定／只加挣脱／只加抵抗别人的检定。脚本自己设、自己清（法术效果、架势、专注状态这类表里写不出的条件用这个） |
| `OW_ONHIT_SCRIPT` | **物品**字符串（武器、弹药；徒手时看手套）：用它打出伤害（大于 0）时跑这个脚本。OBJECT_SELF＝攻击者，`GetSpellTargetObject()`＝目标，`GetSpellCastItem()`＝这件物品。两种规则都有。放在**生物**身上时（可用 ; 分隔几个脚本）：这个生物不管用什么打出伤害都跑，`GetSpellCastItem()`＝武器，徒手为 OBJECT_INVALID；给“下一次武器命中”的异能与法术用 |
| `OW_ONHIT_ONCE` | 生物整数：1＝生物身上的 OW_ONHIT_SCRIPT 只跑在下一次打出伤害的攻击上，跑完两个变量一起清掉 |
| `OW_SHIELD_TAKEN` | **效果标签**（`TagEffect`）：伤害护盾（`EffectDamageShield`）带这个标签时，不按固定值＋骰子，而是把这一击打出的伤害还给攻击者，最多 nDamageAmount（0＝不封顶），类型照 nDamageType（伤痛反馈）。没有标签的伤害护盾：近战打中时攻击者受 nDamageAmount＋nRandomAmount（DAMAGE_BONUS_*）的该类型伤害。只算近战；两种规则都有 |
| `OW_POISON_REDUCE` | 毒素造成的每次伤害减这么多（最少 0）：毒的属性伤害（初次、二次）与毒的脚本（poison.2da Script_1、Script_2）对中毒者造成的生命伤害各自减。与 `fork_poison` 相加。两种规则都有 |
| `OW_AC_INSIGHT` | **效果标签**（`TagEffect` 包 `EffectACIncrease`）：洞察加值的 AC（预知防御）。几个这种效果只算最高的；失去敏捷加值时（措手不及、无助等）不算；接触攻击也算。只在攻击结算里算，角色卡上的 AC 不显示。两种规则都有。只对陷阱的 AC 用原版的 `VersusTrapEffect` 包起来 |
| `OW_NO_FLANK` | 1＝不会被夹击：没有夹击加值，也不能因夹击而偷袭（全域视觉）。脚本自己设、自己清。两种规则都有 |
| `OW_UNCANNY` | 1＝暂时有直觉闪避，2＝暂时有精通直觉闪避（危险感知增幅）。脚本自己设、自己清；精通直觉闪避对盗贼等级的比较照职业等级算 |
| `OW_FLANK_SPOT` | **地点**变量：身边一格当成自己站的格子来算夹击（精通夹击指定的方格）。只在 PnP；要在同一区域、离本人 2.5 米内、在本人对目标的触及内才算，否则当没设。PnP 的夹击照位置算：近战攻击者的对面有威胁目标的生物（或它的指定方格；攻击者自己的指定方格也算）才算夹击，远程不吃夹击；经典照原版（看目标在打谁） |
| `OW_FEINT_BONUS` | 整数：佯攻时加在自己唬骗上的加值（可负）。PnP 佯攻＝唬骗对抗目标的察言观色＋基本攻击加值；对非人形 −4、动物智力（1–2）−8，无智力（智力 0、构装、蠕虫、软泥、或 `OW_MINDLESS`）不能佯攻；成功写 `OW_FEINT_BY` |
| `OW_FEINT_TAKE10` | 整数：1＝佯攻固定取 10 |
| `OW_FEINT_COST` | 整数：佯攻花的动作（`TurnEconomy`：1 标准、2 移动、3 迅捷、5 自由），盖过默认（标准；有 fork_maneuver 的 ImprovedFeint 专长为移动） |
| `OW_SENSE_MOTIVE` | 整数：察言观色加减值。引擎没有察言观色技能：被佯攻者掷 d20＋基本攻击加值＋感知调整值＋这个值（＋模块整数 `OW_SENSE_MOTIVE_SKILL` 指的 skills.2da 列的级数，有设才算） |
| `OW_SENSE_MOTIVE_SKILL` | **模块**整数：哪一列 skills.2da 当察言观色（加它的级数）；没设就不加 |
| `OW_MINDLESS` | 整数：1＝无智力（不能被佯攻） |
| `OW_NEXT_ATTACK` | **效果标签**（`TagEffect`）：`EffectAttackIncrease`／`EffectDamageIncrease` 只给下一次攻击（攻击骰与那一击的伤害），那一击打完（中或不中）就移除；两种规则都有。标成 `OW_NEXT_ATTACK:`＋`ObjectToString(目标)` 时只对那个目标算、也只有打它才用掉（破邪、威力打击） |
| `OW_ONHURT_SCRIPT` | 字符串：这个生物被攻击打出伤害时跑这个脚本。OBJECT_SELF＝受伤者，`GetLastDamager()`＝攻击者。照专长挂的用 `fork_onhurt` |
| `OW_HIT_DAMAGE` `OW_HIT_RANGED` `OW_HIT_CRITICAL` | 上面两种脚本跑的时候，OBJECT_SELF 身上的这一击资料：伤害总量、1＝远程、1＝重击。跑完就清掉 |
| `OW_SHOT_RULES_OFF` | 模块：1＝不算「射进近战 −4」与掩蔽（射程增量照旧） |
| `OW_SHOT_RANGE` | 射手、武器或弹药：射程增量的百分比（200＝距离武器；跟专长的倍数相加：1.5 倍加 2 倍＝2.5 倍） |
| `OW_SHOT_NO_MELEE` `OW_SHOT_NO_COVER` `OW_SHOT_NO_CONCEAL` | 射手、武器或弹药：1＝射进近战不 −4／无视掩蔽（完全掩蔽除外）／无视未达完全的隐蔽 |
| `OW_ON_GRAPPLE_BEGIN` | **事件**（不是变量）：`OW_ON_GRAPPLE_BEGIN_BEFORE` 在擒抱检定赢了、真正抓住之前，`SkipEvent` 就不成立（当作检定失败）；`OW_ON_GRAPPLE_BEGIN_AFTER` 在抓住之后 |
| `OW_ON_GRAPPLE_END` | **事件**：两个生物之间的擒抱结束。`REASON`＝`escape` 挣脱、`release` 放开、`apart` 被分开、`dead` 一方死亡或消失。HOLDER 是离开的那一方 |
| `OW_ON_GRAPPLE_PIN` | **事件**：HOLDER 压制了 HELD |
| `OW_ON_GRAPPLE_ESCAPE` | **事件**：HELD 靠自己的检定挣脱 HOLDER；`PIN_ONLY` 1＝只挣开压制、仍在擒抱中 |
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
| `OW_FLY_SPEED` `OW_FLY_MAN` `OW_GLIDE` | 飞行速度（尺）；机动 1 笨拙至 5 完美（没设为 3）；滑翔速度（尺） |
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
`OW_Barred1` `OW_Barred2` `OW_ENERGY_SWAP`（能量替换中造出的放置物，如守卫刻文：伤害类型与施法者） `OW_COOP_BY` `OW_COOP_META` `OW_COOP_UNTIL` `OW_TRIGGER_META`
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
`OW_FLY_STATE` `OW_FLY_DAY` `OW_FLY_SECS` `OW_DIVE_AC` `OW_ITEM_DAMAGE` `OW_TOTAL_DEFENSE` `OW_FIGHT_DEFENSIVELY` `OW_SHIELD_BASH` `OW_CHARGE_AC`
`OW_GRANTS` `OW_PERF`（环境变量）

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
| `fork_weaponends` | BaseItem Size End NumDice Die CritMult Type | 双头武器两端不同的伤害、重击倍数与类型（PnP；按持用者体型）。不是双头的武器只用 End 0 的列，可以按体型给骰数 |
| `fork_weaponrange` | BaseItem Feet Increments OneHand SizeWeight | 远程武器的射程增量（尺）：每满一个增量攻击 -2，最远 Increments 个增量（PnP）；OneHand 1 = 单手射，另一只手可用，一手一把当轻型武器（两种规则都有）；SizeWeight 1 = 重量按持有者体型，小型减半、大型加倍（PnP）。没列的武器不变。专长与附魔对增量的倍数（远射、距离武器）不要另写，放 `fork_shooting` 或 `OW_SHOT_RANGE` |
| `fork_exotic` | BaseItem Light Double Reach Trip | 异种武器 |
| `fork_blade` | BaseItem | 匕首类武器 |
| `fork_natac` | Feat Bonus | 专长给的天生护甲 |
| `fork_resist` | Feat Class Type MinLevel Amount Companion | 专长给的能量抗力 |
| `fork_party_save` | Feat Bonus | 全队对法术豁免 |
| `fork_knack` | Feat Class | 龙伙伴的法术天赋：看哪个职业的等级 |
| `fork_knacklist` | Color Spell | 各色龙会的奥术 |
| `fork_dragon` | Race HD Age 属性、Natural、DR、SR 等 | 真龙种族的年龄阶段 |
| `fork_language` | Name 等 | 语言 |
| `fork_psionics` | Class Book Powers Ability | 灵能职业 |
| `fork_powers` | Spell Script Augment | 有脚本的灵能 |
| `fork_natural` | Race Name BaseItem Count NumDice Die Secondary Armed | 种族的爪、啮咬等天生武器（PnP）；Armed＝手持武器时还能用几次 |
| `fork_race_pnp` | Race Feat Op | PnP 下种族专长增减 |
| `fork_race_uses` | Race Feat PerHD（选填 Uses） | PnP 下种族专长的每日次数：Uses 取代原次数，PerHD 随生命骰增加 |
| `fork_subtype` | Subtype Appearance | 元素子类 |
| `fork_terrain` | Tileset Terrain | 地砖集当作哪种地形 |
| `fork_itemhp` | BaseItem Hardness HP | 物品的硬度与生命值（击破） |
| `fork_maneuver` | Feat Spell Kind | 哪个专长、或选单专长的哪个选项（Spell）是哪个战斗动作（Kind 含 BullRush Overrun Charge ChargeBullRush ImprovedBullRush ImprovedOverrun ShieldBash ImprovedShieldBash；擒抱：Grapple ImprovedGrapple GrappleDamage GrappleAttack GrappleEscape GrapplePin GrappleBreakPin GrappleMove GrappleUseWeapon GrappleDraw GrappleRelease GrappleAuto；佯攻：Feint ImprovedFeint（PnP，经典没有）。**有 Grapple 这一列，PnP 下擒抱才由引擎接手；没有就照 PRC8**） |
| `fork_grapplemod` | Feat Race Class MinLevel PerLevel ArmorMax FoeSizeMin FoeSize Check Escape Resist HoldOnly | 擒抱检定的额外加值：Feat、Race、Class 有填的都要符合（至少填一个），Check 加在所有擒抱检定，Escape 只加在挣脱，Resist 只加在抵抗别人的检定。MinLevel＝该职业至少几级；PerLevel n＝这一列的数值乘以（职业等级 ÷ n）；ArmorMax 0＝要无甲、1＝最多轻甲（没填不限）；FoeSizeMin＝对手要比自己大几级以上；FoeSize＝对手体型至少是哪一级（4＝大型）；HoldOnly＝「只用一个肢体抓」的 −20 减轻多少（多重擒拿 10、强效多重擒拿 20）。同一专长可写多列（例：2 级 +1、4 级再 +1）。可没有这张表 |
| `fork_grab` | Feat Hit HoldOnly SmallerBy Bonus Constrict ConstrictStr | 精通擒拿（Improved Grab）与缠勒（Constrict）：有 Feat 的生物命中并造成伤害后免接触、免借机直接做擒抱检定。Hit＝哪些命中会触发，相加：1 天生武器、2 徒手、4 轻型武器、8 单手武器（没填＝1；蝎尾擒拿填 14）；HoldOnly 1＝只用那个肢体抓（检定 −20，自己不算被擒抱），2＝生物变量 `OW_GRAB_HOLD` 为 1 时才这样；SmallerBy＝目标至少要小几级（缺省 1；0＝同体型也行；−1＝照一般擒抱的上限，最多大一级）；Bonus＝检定加值；Constrict＝擒抱检定成功时的缠勒伤害骰（如 `2d6`）；ConstrictStr＝加几个「半份」力量调整（2＝1 倍、3＝1.5 倍）。可没有这张表，这时只认 `OW_GRAB` |
| `fork_weaponuse` | BaseItem Trip Disarm Drop TwoHand Bash BashLight | 武器可否绊摔、卸除加值、被反绊时可否丢下；TwoHand 1＝桌面规则下当双手武器（刺链）；Bash＝盾击的中型伤害骰（轻盾 3、重盾 4，没有这一栏的盾不能盾击），BashLight 1＝当轻武器。以下只在 PnP：ReachFeet＝长兵器在中型持有者手上的触及（10；鞭 15），持有者的天生触及照比例放大（大型持长柄刀 20 尺），打不到天生触及以内的敌人；Adjacent 1＝近身也能打（刺链、鞭）；NoThreat 1＝不威胁周围、不做借机攻击（鞭）；Provokes 1＝用它攻击像射击一样引发借机（鞭）；Reload 1＝装填是移动动作、2＝整轮动作（轻弩 1、重弩 2、手弩 1、连弩不填），装填引发借机，每轮最多射一发，整轮装填的隔轮才射；RapidReload 0＝快速装填专长对这把无效（没填＝有效，各便宜一级：移动→自由、整轮→移动） |
| `fork_onhurt` | Feat Script Melee | 有 Feat 的生物被攻击打出伤害（大于 0）时跑 Script：OBJECT_SELF＝受伤者，`GetLastDamager()`＝攻击者，`OW_HIT_DAMAGE` 等变量给这一击的资料。Melee 1＝只算近战。两种规则都有。可没有这张表 |
| `fork_shooting` | Feat Kind Value Thrown | 射击与投掷（只在 PnP）：有 Feat 的射手得到 Kind 的效果。`Range`＝射程增量的百分比，Value 给射的、Thrown 给投掷的（远射 150、200）；`NoMeleePenalty`＝射进近战不 −4（精准射击）；`NoCover`＝无视掩蔽、`NoConcealment`＝无视未达完全的隐蔽（精通精准射击两列都填）。没有这张表时照样算 −4 与掩蔽，只是没人免除 |
| `fork_stable` | Race Feat Bonus Overrun | 特别稳固的种族或专长（抵抗绊摔、冲撞、冲越）；Overrun 0＝对冲越不算（矮人） |
| `fork_defend` | Class MinLevel | 防御式战斗与全力防御加上等级的职业 |
| `fork_poison` | Feat Class Race Amount | 毒素伤害减值（炼狱之血等）：符合的列 Amount 相加，与 `OW_POISON_REDUCE` 一起减每次毒素伤害。Feat 有填＝要有这专长、Class 有填＝要有这职业的等级、Race 有填＝种族要是这个；三栏都空的列不算。可没有这张表 |
| `fork_featlevel` | Feat Class Level MinLevel Uses | 专长的等级与每日次数：Level 1＝这个职业的等级算进专长等级（`OW_FeatLevel`，例如威力打击的伤害；同职业只算一次）；Uses＝该职业等级达 MinLevel（空＝有等级就算）时这个专长每日多几次（专长本来要有每日次数）。多列相加 |
| `fork_weaponability` | Label Cost Kind Align Group Type SubType CostValue Param Flag OnHit＋每个职业一栏（Kensai、Soulbow…） | 各职业放进武器的特殊能力共用一张表。Kind：0 任何、1 近战、2 近战挥砍或穿刺、3 近战挥砍、4 近战钝击、5 远程；Align 1＝邪恶主人不能用、2＝善良主人不能用；同 Group 只能有一个；Type 等四栏＝物品属性；Flag＝引擎自己做的（1 迅捷、2 斩首、3 重创、4 瓦解、5 爆发、6 追踪、7 克敌、8 力场爆发）；OnHit＝这件武器打出伤害时跑的脚本（OBJECT_SELF＝攻击者，`GetSpellTargetObject()`＝目标）。职业栏＝该能力在这个职业遮罩里的位元号，空＝这个职业不能选。存档存的是遮罩，所以加列、换列序不动存档；旧表 `fork_kensai`、`fork_soulbow` 的列号就是职业栏的值。没有这张表或没有该职业栏时照旧读旧表 |

原版表里加的栏：`racialtypes` 的 ForkRaceKin、ForkSource、ForkSpeed、ForkSwim、ForkPnpSwim、ForkWaterDays、ForkSeaDays、ForkDarkvision、ForkLowLight、ForkPnpLowLight、ForkBlindsight、ForkPnpBlindWater、ForkPnpBreath、ForkPnpDry、ForkPnpDryDays、ForkPnpAltitude、ForkPnpColdSave、ForkPnpHeatSave、ForkTorchLight、ForkClassSkills、ForkPnpFavored、ForkPnp＋属性＋Adjust；`feat` 的 ForkAllFeats；来源书 ForkBook。

## 引擎代码接口（C#）

不是脚本接口，给引擎内别的工程（编辑器、工具）用；测试不检查这一节。

| 接口 | 用途 |
|---|---|
| `Text.Encode(string, TextMode)` | 字符串写成字节。`Auto`（默认）：读得出是译文的整串写 UTF-8，否则同 `Mixed`；`Mixed`：能放进 Windows-1252 的字符写单字节、其余写 UTF-8（旧写法）；`Utf8`、`Gbk`、`Big5`、`Windows1252`：整串按该编码，编码里没有的字符写成 `?`。颜色码 `<cRGB>` 的三个字节在各模式下都照原样。GFF 的 `ExoString`、`LocString` 用 `Auto` 写。 |
| `CombatSystem.GrappleReplaced` | PnP 且 `fork_maneuver` 有 Grapple 列：擒抱由引擎的新系统处理 |
| `CombatSystem.GrappleAttempt(c, target, penalty, swing, grab)`、`ImprovedGrab(attacker, target, weapon)`、`GrabOptions` | 发起擒抱（接触、借机、对抗检定、伤害）；怪物命中后的抓取。`GrabOptions`：NoTouch、NoAoo、HoldOnly、Bonus、SmallerBy、Weapon、Constrict 三栏 |
| `CombatSystem.InGrapple` `IsGrappling` `GrapplingWith` `GrapplePartners` `IsPinned` `PinnedBy` `Pinning` `GrappleBonus` `GrappleRefusal` | 查询：是否在擒抱中、跟谁、被谁压制、擒抱加值、为什么不能抓 |
| `CombatSystem.ChooseGrapple(c, GrappleOption, spot, target)`、`GrappleChoice`、`GrappleAct`、`GrappleEscape`、`EndGrapple`、`ReleaseGrapple` | 选这一轮各次攻击要做的事（伤害、武器攻击、挣脱、压制、解压制、移动、用对方武器、拔武器、放开、自动）；立刻做一次；结束擒抱 |
| `CombatSystem.GrappleBegan` `GrapplePinned` `GrappleEnded` | C# 事件；对应的脚本事件在 `接口需求.md` 第 14 项，由 J 线做 |
| `CombatSystem.GrappleBeginning`（回 true＝不让抓）、`GrappleEscaped(holder, escaper, pinOnly)` | C# 事件：擒抱成立前可挡、靠检定挣脱 |
| `CombatSystem.Maneuver(action, c, target, bonus, options)`、`GrappleStateOf(c)` | `OpenWinter.CombatManeuver`、`GrappleState` 的本体；回传常数 `ManeuverOldEngine` 等 |
| `CombatSystem.GrappleBonus(c, escaping, resisting, foe)`、`ImprovedGrab(attacker, target, weapon, hit)`、`GrabHitKind` | 擒抱加值多看对手（体型条件）；命中种类 `HitNatural`／`HitUnarmed`／`HitLight`／`HitOneHanded` |
| `ForkWeapons.ReachFeet` `ExtraReach` `ReachOnly` `NoThreat` `ProvokesLikeAShot` `MeleeInHand` `ReloadCost` | `fork_weaponuse` 新栏位的读法：长兵器触及、鞭、手上可用来威胁的近战武器（一手手弩一手剑时是剑）、装填动作 |
| `CombatSystem.NeedsReload(c, weapon)`、`MarkLoaded(c)` | 手上的弩是否要先装填；脚本或别的系统替它装好 |
| `WeaponAbilities.Of(world, 职业栏, 旧表)`、`WeaponAbilities.Set`（`HasFlag` `Cost` `HitScripts` `Plan` `Row`）、`WeaponAbilities.Fits` `Property` | 读 `fork_weaponability` 的共用层：剑圣已改用它；魂弓并进来后只要把读表改成 `WeaponAbilities.Of(w, "Soulbow", "fork_soulbow")` |
| `CreatureCombatRules.Critical` | PnP：射击时弹药上的锐锋（物品属性 Keen）也让重击范围加倍（灵能锐锋术对箭矢）；与武器的锐锋、精通重击不叠加照旧 |
| `CreatureCombatRules.FlanksByPosition(攻击者, 目标)`、`ForkFlanking.Flanks` | PnP 夹击的位置判断；`OW_FLANK_SPOT`、`OW_NO_FLANK`、精通直觉闪避之后再看 |
| `CombatSystem.Feint(佯攻者, 目标, 取10?)`、`FeintPenalty`、`SenseMotive`、`FeintCost` | PnP 佯攻：掷检定、告诉双方、成功写 `OW_FEINT_BY`；不能佯攻时 `FeintPenalty` 回 null |
| `ForkNextAttack.Fits`、`ForkNextAttack.Spend` | 只给下一次攻击的加值（`OW_NEXT_ATTACK`）：算不算、打完移除 |
| `ForkShooting.RangeMultiplier` `IgnoresMeleePenalty` `IgnoresCover` `IgnoresConcealment` `IntoMeleePenalty` `CoverOf` `CoverArmor` | 射击的共用规则：增量倍数、射进近战、掩蔽（墙角 +4、中间隔着生物 +4 软掩蔽）。职业自己的规则接在这里，不另写一套 |
| `SkillSystem.SpotSizeBetween`、`GrappleSystem.SizeModifier` | 体型修正含超巨型（6）、巨像型（7）：擒抱 +12／+16，侦察每差一级 4 |
| `Text.Detect(bytes)` | 判定字节的写法：`Ascii`、`Utf8`（整串合法 UTF-8）、`Mixed`（UTF-8 字符夹着零散字节：旧的混合写法，或双字节编码）、`SingleByte`（没有 UTF-8 字符）。分不出 GBK 与 Big5。 |

## 保留

别的分支已经在用、还没并进来的名字（2026-12-01），先占住免得撞名。并进来时移到上面对应的小节。

| 分支 | 名字 |
|---|---|
| zh-rel | `OW_BLINDSIGHT_30` `OW_DEVIL_FAVOR` `OW_FLATFOOTED` `OW_MED_COUNTERS` `OW_MED_COUNTERS_LEFT` `OW_MED_DONE` `OW_MED_LEFT` `OW_MED_META` `OW_MED_USES` `OW_SIGILS_OUT` `OW_TURN_BONUS` `OW_WORDS` `OW_WORD_ARMED` `OW_WORD_EMPTY` `OW_WORD_KEPT` `OW_WORD_LEVEL` `OW_WORD_META` `OW_WORD_REQ` `OW_WORD_SPENT_` `fork_devil` |
| zh-classes-systems2 | `OW_BURROW_HUNTS` `OW_ODOUR` `OW_TREMOR` `OW_CEILING` `OW_CLINGING` `OW_DRAGON_KIN` |
| zh-classes-kensai | `OpenWinter.KensaiQuote` `OpenWinter.KensaiImbue` `OpenWinter.KensaiBaseSave` `OpenWinter.KensaiLawful` `fork_kensai` |
| zh-classes-occult | `OpenWinter.OccultBondQuote` `OpenWinter.OccultBond` `OpenWinter.OccultReady` `fork_sla` |
| zh-classes-martial2 | `OpenWinter.HunterLingering` |
| zh-classes-loremaster | `fork_extrafeat` `fork_featbonus` `fork_skillfeat` `fork_slotfeat` |
