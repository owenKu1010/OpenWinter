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
| 6 | 位面：`AreaPlane`、`PlaneTrait`、`PlaneTraitOf`、`HomePlane`、`MakeHomePlane`、`IsExtraplanar`、`PlaneEntryCount`、`PlaneEntry`、`PlaneTravel`、`PlaneDestinationCount`、`PlaneDestination` |
| 7 | 地形区域：`TerrainArea`、`PaintTerrain`；区域的圆形可走界线 `AreaBounds`；没有空气的区域 `OW_NO_AIR` |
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
| `OpenWinter.AreaPlane` | 区域（或区域里的任何物件） | 位面名；没标＝`material`；不在区域里＝空字符串 |
| `OpenWinter.PlaneTrait` | 区域或生物、特性编号 | 状态，再取特性的值（编号由位面系统定；没有位面系统时一律状态 2） |
| `OpenWinter.PlaneTraitOf` | 位面名、特性编号 | 同上，直接按位面名问 |
| `OpenWinter.HomePlane` | 生物 | 母位面名；不是生物＝空字符串 |
| `OpenWinter.MakeHomePlane` | 生物、位面名 | 1 已设，2 不是生物或没给名字 |
| `OpenWinter.IsExtraplanar` | 生物 | 1 不在母位面（星界、以太、阴影位面上不算），2 否 |
| `OpenWinter.PlaneEntryCount` | 位面名 | 状态，再取模组里现有的入口数 |
| `OpenWinter.PlaneEntry` | 位面名、序号（从 0） | 入口物件；超出＝无效物件 |
| `OpenWinter.PlaneTravel` | 带头者、位面名、入口（无效物件＝该位面默认入口，没有区域就先插入）、旗标、半径（米） | 1 成功，-1 没有该位面，-2 被挡，-3 目标不愿意，-4 参数错。旗标：1 精确到位，2 带其他玩家，4 无视次元锚 |
| `OpenWinter.PlaneDestinationCount` | 生物 | 状态，再取“去哪里”清单的行数 |
| `OpenWinter.PlaneDestination` | 生物、序号（从 0） | 状态，再取位面名、入口（无效＝默认入口）、显示名。面板列出后把选择交给 `PlaneTravel` |
| `OpenWinter.TerrainArea` | 地砖集、宽、高（格，1–64；工具组只到 32，超过 32 的没在客户端里看过，很远的点一次寻路走不到）、画法、标签、名字 | 新区域（做不出来＝无效物件）。不靠模组的 .are／.git：整片先是地砖集的默认地形，再照画法改格角，引擎按 .set 的格角挑地砖并转向。画法＝用 `;` 隔开的命令，依序执行：`fill=T`、`rect=x0,y0,x1,y1,T`（格角坐标，含两端）、`circle=cx,cy,r,T`（离圆心 r 以内的格角，可带小数）、`at=x,y,T`。格角坐标 x 向东 0–宽、y 向北 0–高。T＝地砖集自己的地形名，或通用名 `ground`、`hill`（默认地形高一阶）、`water`、`rock`、`sand`、`snow`（取地砖集里最接近的，没有就用默认地形），后面可加 `+n` 表示高 n 阶。地砖集接不起来的组合（两种地形之间没有过渡、相邻高差超过一阶）会把附近格角改成最接近的可接组合。只用纯地形地砖（没有道路、溪流、墙等跨边物，不属于群组）。区域随存档保存，可用 `DestroyArea` 删 |
| `OpenWinter.PaintTerrain` | 区域、画法 | 1 完成；2 不是区域；-1 区域的地砖集读不到；-2 画法读不懂；-3 地砖集接不起来（都没改）。在区域现有地砖显示的格角上再画（同上的命令），重挑地砖、重建行走网格并通知客户端；形状没变的格子保留原地砖。任何区域都能用，不限 `TerrainArea` 建的 |
| `OpenWinter.AreaBounds` | 区域、圆心 x、圆心 y（米）、半径（米；≤0＝取消） | 1；2 不是区域。圆外不能站、不能走、不能飞过、不能落点（所有移动方式），马上生效并重算寻路；存在区域的浮点变量里，随存档。客户端目前不画边界 |
| `OpenWinter.GroundPatch` | 区域、形状（0 圆、1 矩形）、四个数（米；圆：圆心 x、y、半径、0；矩形：两个角的 x、y）、难行等级（1 难行、2 极难行、−1 道路） | 地块编号；0 没划（等级 0 或半径 ≤0）；−1 不是区域。脚本在区域里划一块难行地面（需求 146），算法与带 `OW_DIFFICULT` 的触发区完全一样（重叠取最重，道路只在没有更重的时候算；飞行、掘地、游泳者不受影响；只在桌面规则下）。存进区域字符串变量 `OW_GROUND`，随存档。不改地面高度、不影响视线与掩蔽。包装 `OW_GroundPatch`、`OW_GroundPatchRect`。 |
| `OpenWinter.Age` | 生物、问什么（0 岁数、1 年龄段、2 已套的身体减值段数、3 已套的心智加值段数、4 不老位、5 是否寿终） | 状态，再取数值（需求 157）。年龄段：0 成年或更年轻、1 中年、2 老年、3 古稀；−1＝年龄在这里没有效果（没有年龄系统、经典规则、没有年龄表的种族）。答案来自年龄系统（见下面 `IAgeRules`）。包装 `OW_Age`（常数 `OW_AGE_*`）。 |
| `OpenWinter.AgeBy` | 生物、年数（负数＝回春）、是否魔法（0／1） | 1 完成；2 被挡（魔法催老而对象有 `OW_AGELESS_NO_MAGIC`）；−1 岁数改了但没有任何后果（没有年龄系统）；−2 不是生物。跨年龄段的属性增减、寿终由年龄系统处理。包装 `OW_AgeBy`。 |
| `OpenWinter.MakeAgeless` | 生物、不老位（1 不再受身体减值、已有的保留、心智加值照得；2 不老死；4 魔法催老无效；0＝都没有）、门槛倍数（1＝照种族；≤0＝不改） | 1；2 不是生物。给职业与专长脚本宣告“永恒之躯”之类的能力。记在生物变量 `OW_AGELESS`、`OW_AGE_FACTOR`，随存档（名字不用 Set 开头：旧引擎会把 SetX 当存值）。包装 `OW_SetAgeless`。 |
| `OpenWinter.CampaignHours` | 无 | 战役开始以来的游戏小时数（需求 158）。换模组（`StartNewModule`）时接着算，不管新模组自己的日历从哪天开始，永远不倒退；C# `World.CampaignHours`、`CampaignDays`。起算点记在模组整数变量 `OW_CAMPAIGN_HOUR0`（日历的小时数），随存档；没有这个变量的旧存档从读到的那一刻起算。包装 `OW_CampaignHours`、`OW_CampaignDays`。桌面规则且子规则 `PnpRule.CampaignTime`（第 17 位）开着时，日历本身也延续：新模组的日期时刻比旧模组离开时早，就改成旧模组的日期与时刻（`GameClock.ContinueFrom`；新模组比较晚就照新模组，不倒退）；经典规则或关掉时只有小时数延续、日历照新模组。限制：玩家角色身上的变量换模组仍照原版清掉；读别的模组的存档不算换模组。 |
| `OpenWinter.JoinOrder` | 生物、组织名（空＝退出）、位阶（通常是职业等级） | 1；2 不是生物。需求 164（《完全战士》p.52 剑圣“盟主”）：宣告这个生物属于哪个组织、位阶多少，写生物变量 `OW_ORDER`、`OW_ORDER_RANK`（NPC 也可以在工具集直接放这两个变量）。任何职业、组织共用，组织只是一个名字（不分大小写）。包装 `OW_SetOrder`。 |
| `OpenWinter.OrderOwes` | 请求者、成员 | 1 该成员有义务援助（同组织、位阶比请求者低、活着、不是玩家操控、双方不敌对）；2 不是同门（或经典规则）；3 位阶不比请求者低；4 敌对；−1 不是生物。包装 `OW_OrderOwes`。 |
| `OpenWinter.OrderMember` | 请求者、第几个（从 0，近的在前） | 请求者所在区域里有义务援助它的成员；没有回无效对象。包装 `OW_OrderMember`。 |
| `OpenWinter.OrderAsk` | 请求者、成员、援助种类（调用者自己定的数字） | 1 答应；2–4 同 `OrderOwes`；5 拒绝；6 模组没设援助脚本；−1 不是生物。有义务时在成员身上跑模组变量 `OW_ORDER_AID_SCRIPT` 指的脚本，由脚本给援助（食宿、少量金钱、免费交易等，书上没写数额，引擎不定）；请求违反成员的誓言或阵营时，脚本在成员身上设 `OW_ORDER_ANSWER`＝2 表示拒绝。C#：`ForkOrders.Owed`、`Members`、`Ask`、`Join`。包装 `OW_OrderAsk`。 |
| `OpenWinter.Dominate` | 玩家角色、支配者（无效对象＝结束）、挂靠的效果标签（字符串） | 1 完成；2 经典规则；3 不是玩家角色（其它生物用 `EffectDominated`）；4 支配者是它自己、已死或不存在；5 结束时它本来就没被支配；-1 不是生物。需求 151（《怪物图鉴》p.8 奴役、《玩家手册》支配人类）：见 C# 的 `ForkDomination`。`ow_inc` 的 `OW_Dominate`。 |
| `OpenWinter.DominatedBy` | 生物 | 被支配玩家角色的支配者，没有＝无效对象。`OW_GetDominatedBy`。 |
| `OpenWinter.Fatigue` | 生物、等级（0 治好休息能消的那部分；1 累一次：没事变疲乏、已疲乏变力竭；2 直接力竭） | 之后的等级 0–2；−1 经典规则（什么都没做，脚本自己套 PRC 的效果）；−2 不是生物；−3 不会累（不死、构装）或已死。需求 178：走 `ForkFatigue`（疲乏 −2 力量敏捷、不能跑不能冲锋；力竭 −6、半速），用来换掉 PRC 的 `EffectFatigue`／`EffectExhausted`。环境造成的疲乏（冷热、口渴、高处）治不掉，原因没了才消。包装 `OW_Fatigue`。 |
| `OpenWinter.FatigueLevel` | 生物 | 0 没事、1 疲乏、2 力竭（不管来源，PRC 的 `PRCFatigue`／`PRCExhausted` 效果也算）；−1 经典规则；−2 不是生物。包装 `OW_GetFatigue`（NWNX 名字不用 Get 开头）。 |
| `OpenWinter.GroundPatchRemove` | 区域、地块编号（0＝全部） | 拿掉几块；−1 不是区域。包装 `OW_GroundPatchRemove`。 |
| `OpenWinter.StatusSet` | 生物、列代号、图示代号（可空）、严重度 0–2、标题、值、详情行（用 `\|` 隔开）、持续秒数（0＝到清除为止） | 1；2 不是生物或没给代号。在这名生物的玩家的状态列上报一笔（只送本人；同代号覆盖）。文字是英文键，客户端翻译。不进存档，读档后要重报。`ow_inc`：`OW_StatusSet`。 |
| `OpenWinter.StatusClear` | 生物、列代号（空＝脚本报过的全部） | 1；2 不是生物。`ow_inc`：`OW_StatusClear`。 |
| `OpenWinter.CurrentCast` | 无（看正在跑的脚本） | 施放编号（正整数），−1 没有施放，0 旧引擎（见下） |
| `OpenWinter.CastInfo` | 施放编号、名称 | 状态，再取数值（见下） |
| `OpenWinter.CastDC` | 施放编号、目标 | 状态，再取对这个目标的豁免难度 |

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

`Rule` 的名称：Classic（经典规则，看模块变量）；Rules30（PnP 侧用 3.0 版，经典规则下永远 0）；其余是玩家选项，目前整个程序共用一份：TurnActions、ArmorBonus、PowerAttack、Expertise、CritNoStack、LooseManeuverRecovery；Familiars 是主人的 PnP 子规则「魔宠」（新魔宠用 3.5 的）。其他 PnP 子规则单独关掉的状态还没开放给脚本。 另外，PnP 子规则（PnpRule）的每个名字都能问（需求 173）：Tumble、Spellcraft、Vision、FiveFootStep、WaterDependency、Languages、Grapple、Metamagic、RaceSpeed、ClassSpeed、ArmourSpeed、DomainSlot、Conversion、AdamantineFists、Swimming、Familiars、RestHours、CampaignTime、DamageReduction、SpellSwap（自发施法者 PnP 换法术，第 18 位）、PlaneTraits、Flight、Maneuvers（战斗动作）、Positioning（位置夹击与掩蔽，还没做，永远照总开关回答）、Aging、Environment（地形与天候，第 19 位）、Survival（饥渴与疲乏，第 20 位）——回这一项现在算不算（经典规则下永远 0；OW_PNP_OFF 关掉的回 0）。以后 PnpRule 新增的名字（例如位面线的 PlaneTraits）自动能问，不用再改这里；引擎还没有那个名字时 OW_Rule(名字, 默认) 回默认值。Familiars 这个名字沿用原来的回答（新魔宠用不用 PnP 表）。 Aging 是 PnP 子规则「年龄」（年龄段调整属性）。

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
| `OW_INCARNUM` | 模块：1＝用引擎的魂能（经典规则下无效；新系统还没做，目前没有作用）。主机可在选角画面（规则选择旁）开关；模块自己设了就以模块为准 |
| `OW_FLY` | 离地高度（分米），0＝在地面 |
| `OW_MOTION` | 画面上的动作状态，脚本指定：1 飞行、2 游泳、3 攀爬、4 被擒抱，-1＝一律不显示；没设（0）＝引擎自己算（被擒抱 → 贴天花板算攀爬 → 飞行 → 游泳）。只影响客户端播哪套动作，不改体型（`Phenotype`）、不进存档。经典规则下也生效 |
| `OW_SPEED` `OW_SWIM` `OW_BURROW` | 自身的陆地、游泳、掘地速度（尺） |
| `OW_BURROW_WANT` `OW_BURROWING` | 脚本要求掘地；引擎写：现在是否在地下 |
| `OW_CLIMB` | 大于 0＝蛛行 |
| `OW_WATERBREATH` | 能在水下呼吸 |
| `OW_NO_BREATH` | 不用呼吸（不死、构装、元素本来就不用）：没有空气的区域里不窒息 |
| `OW_DARKVISION` `OW_BLINDSENSE` | 自身的黑暗视觉、盲感（尺） |
| `OW_BAB_FLOOR` | 基本攻击加值至少这么多 |
| `OW_FORM_ADD` `OW_FORM_STR` `OW_FORM_DEX` `OW_FORM_CON` | 变形在自身属性上加值 |
| `OW_MIGHTY` | 额外骰数，用掉即清 |
| `OW_GRAB` | 1＝天生武器命中后自动擒抱较小的生物（PnP 且有擒抱资料时走新的擒抱：免接触、免借机，照 `fork_grab` 的缺省值） |
| `OW_SUNDER` | 生物：每轮第一击改成击破的机率（1–100；-1＝不做）。没设：有精通击破武器 30，其余看模组的 `OW_NPC_SUNDER`（没设 5，-1＝不做）；玩家的同伴、智力 3 以下的没设就不做；最重一击过不了硬度时不尝试。只在 PnP 且 `fork_maneuver` 有 `SunderWeapon` 列时 |
| `OW_NPC_SUNDER` | 模组：没有人操控的生物每轮第一击改成击破的机率（1–100；没设 5；-1＝都不做）。生物自己的 `OW_SUNDER` 优先 |
| `OW_GRAPPLE_REQ` | 物件：要擒抱的目标（PnP 新擒抱时带上要求者自己的 `fork_grab` 列：缠勒、体型限制、加值） |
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
| `OW_NO_AIR` | 区域：非 0＝没有空气。里面要呼吸的活物先憋气（体质×2 轮，`racialtypes.2da` `ForkPnpBreath` 可改倍数），之后每轮体质检定 DC 10、每轮 +1，失败依次 0 生命、−1、死亡；能在水下呼吸也没用 |
| `OW_BOUNDS_X` `OW_BOUNDS_Y` `OW_BOUNDS_R` | 区域（浮点）：圆形可走界线的圆心与半径（米），`AreaBounds` 写；脚本直接改也行，半秒内生效 |
| `OW_GROUND` | 区域（字符串）：脚本划的难行地块，`GroundPatch` 写。用 `;` 隔开，每块 `编号,c,x,y,半径,等级` 或 `编号,r,x0,y0,x1,y1,等级`（米）。读不懂的条目当作没有。 |
| `OW_UI_ARG` | 生物（整数）：面板里选的数值。客户端 `use-feat` 带 `arg` 时引擎写在使用者身上，专长脚本读完自己清掉（需求 50）。 |
| `OW_AFTER_BONUS` `OW_AFTER_KINDS` `OW_AFTER_TEXT` | 生物：留到掷骰之后才用的一次性加值（需求 76，只在桌面规则下）。`OW_AFTER_BONUS` 整数 N；`OW_AFTER_KINDS` 位：1 攻击检定（含接触攻击）、2 豁免、4 先攻；`OW_AFTER_TEXT` 字符串＝用掉时给玩家的一行（没写用通用句）。攻击、豁免**失败、而且再加 N 就成功**时自动用掉并改判成功；加了也不够、或骰出自然 1，不用掉。先攻是掷的时候直接加并用掉（同一次进入战斗的显示与回合顺序拿到同一个数）。用掉后三个变量清掉。引擎不分加值类型：与别的洞察加值不叠加要由脚本自己把关。 |
| `OW_SKILL_ONCE` `OW_SKILL_ONCE_SKILLS` `OW_SKILL_ONCE_TEXT` | 生物：掷骰前宣告、下一次技能检定的一次性加值（需求 76）。`OW_SKILL_ONCE` 整数 N；`OW_SKILL_ONCE_SKILLS` 字符串＝逗号隔开的技能编号（"7,14"；空＝任何技能），不在名单里的检定不动它；`OW_SKILL_ONCE_TEXT` 同上。取 20 的检定与不给反馈的检定不用。 |
| `OW_ONCE_USED` `OW_ONCE_SCRIPT` | 生物：上面两种加值用掉时，引擎把种类（1 攻击、2 豁免、4 先攻、8 技能）写进 `OW_ONCE_USED`，并以该生物为执行者跑 `OW_ONCE_SCRIPT`（字符串，脚本名；用来扣当天次数）。 |
| `OW_EXTRA_SWIFT` `OW_EXTRA_SWIFT_USED` | 生物（整数）：这一轮多几个迅捷动作（需求 76）。本轮迅捷动作已用时再用一个，就扣它并把 `OW_EXTRA_SWIFT_USED` 设 1；轮边界两个都清。引擎不分动作是不是纯心智：限制由给它的脚本自己把关。 |
| `OW_AGELESS` `OW_AGE_FACTOR` | 生物：不老位（整数）与年龄段门槛倍数（浮点），`MakeAgeless` 写（需求 157）。 |
| `OW_AGE_SCRIPT` | 模块（字符串）：生物跨年龄段或寿终时在它身上跑的脚本。 |
| `OW_AGE_EVENT` `OW_AGE_FROM` `OW_AGE_TO` | 生物（整数）：`OW_AGE_SCRIPT` 跑的时候引擎放在该生物身上的事件（1 跨段、2 寿终）与原来、现在的年龄段；跑完清掉。 |
| `OW_REST_HOURS` | 模块（整数）：一次休息代表几个游戏小时（需求 159）。没设＝8；0 或负数＝不推进。桌面规则且子规则 `PnpRule.RestHours`（第 16 位）开着时，玩家角色休息完成后日历往后推这么多小时（`ForkRestTime.Finished`，`RestAction` 完成时叫；被打断的休息不算；NPC、`ForceRest` 不算）。多人：每位活着的玩家角色都休息完成后才推一次，先休息完的人收到一行“等其他玩家”，等 `ForkRestTime.Window`（600 秒）没等到就作废。只推日历（`GetTimeHour`、昼夜、疾病潜伏、`CampaignHours`）；以秒计的效果时限、冷却、口渴累计不跟着走。经典规则不推。 |
| `OW_ORDER` `OW_ORDER_RANK` | 生物：所属组织（字符串）与位阶（整数），见 `OpenWinter.JoinOrder`（需求 164）。随存档。 |
| `OW_ORDER_AID_SCRIPT` | 模块（字符串）：成员被请求援助时在它身上跑的脚本（`OpenWinter.OrderAsk`）。 |
| `OW_ORDER_ASKER` `OW_ORDER_AID` `OW_ORDER_ANSWER` | 生物：援助脚本跑的时候引擎放在成员身上的请求者（对象）、援助种类（整数）；脚本要拒绝就设 `OW_ORDER_ANSWER`＝2（整数）。跑完清掉。 |
| `OW_DOMINATED_BY` `OW_DOMINATED_TAG` | 玩家角色：支配者（对象）与支配挂靠的效果标签（字符串；没设＝到脚本结束为止，`*`＝身上有支配者下的 `EffectDominated` 期间）。由 `ForkDomination` 写，随存档；不要自己改，用 `OpenWinter.Dominate`（需求 151）。 |
| `OW_COMPANION_LOST` | 生物（主人）：整数 1＝它的动物伙伴死了、或被主人用「遣散」指令送走了（需求 172，PHB p.35–36；只在 PnP 下记）。下一只动物伙伴召出来时引擎清掉。休息时游戏自己收走的、伙伴还活着时重召的不算。引擎只记这个记号；「失去后要祈祷 24 小时」由资料端做（`fork_casttime` 加一列＋`OW_ON_LONG_CAST` 的脚本看这个变量）。随存档；旧存档没有＝没失去。脚本用 `SetLocalInt`／`DeleteLocalInt` 改也可以（例如剧情里伙伴被带走）。 |
| `OW_REST_LENGTH` | 生物（整数）：上一次完整休息代表几个游戏小时（需求 177），`CreatureRules.Rest` 在清掉 `OW_UNTIL_REST_*` 之前写（玩家休息、NPC 休息、`ForceRest`、DM 强制休息都算）。桌面规则＝`OW_REST_HOURS`（没设或 ≤0 当 8，不看子规则 `RestHours` 开没开）；经典规则不写并清掉。C#：`ForkRestTime.Length(world)`、`ForkRestTime.LastHours(creature)`。跟着“休息后清掉的标记”做事的系统（例如疲乏）用它决定这次休息够不够长。被打断的休息不算休息，不会写。 |
| `OW_TIRED_TOLD` | 生物（整数）：上次提示“太累跑不动”的游戏秒数（+1），引擎写。疲乏或力竭（`ForkFatigue.Level` > 0，桌面规则）的生物不能跑：`Movement.MaxSpeed` 问 `ForkRunGate.Walks`，是就当成走路（玩家、NPC 都算；跟减速、强制行走同一条路）。玩家按着跑时每 30 秒提示一次。经典规则不受影响。 |
| `OW_REST_WAIT` | 生物（整数）：休息完成、等其他玩家时的游戏秒数（+1），引擎写，推进后清掉。 |
| `OW_CAMPAIGN_HOUR0` | 模块（整数）：战役时间的起算点（见 `OpenWinter.CampaignHours`），引擎写。 |
| `OW_FEATHER_FALL` | 效果标签（`TagEffect`）：生物身上有这个标签的效果时，坠落每轮下降 60 尺（不是立刻坠地），落地不掷伤害（需求 145，羽落术）。只看标签，效果类型不限；效果到期就恢复正常坠落。只管飞行系统（`ForkFlight`）的坠落。 |
| `OW_DUST` | 区域或触发区：沙暴；触发区 −1＝有遮蔽 |
| `OW_ALTITUDE` | 区域或触发区：1 高隘口、2 高峰 |
| `OW_DRY` `OW_BARREN` | 区域或触发区：没有水；没有食物 |
| `OW_PLANE` | 区域，字符串：所在位面的代号（不分大小写；没写查 `fork_plane_area`，再没有就是 `material` 物质位面）。经典规则下一样回答。脚本请用 `OW_AreaPlane` |
| `OW_PLANE_` | 区域，字符串：后接特性栏名的大写（如 `OW_PLANE_GRAVITY`）＝这个区域跟所在位面不同的那一项；同名前缀也是动态插入的位面区域的标签（`OW_PLANE_FIRE`） |
| `OW_HOME_PLANE` | 生物，字符串：母位面代号。没写：元素生物照亚种、非原生的异界生物算 `outer`、其余 `material`。脚本请用 `OW_HomePlane`／`OW_MakeHomePlane` |
| `OW_PLANE_NAME` | 区域，字符串：没有资料表给名字的位面（如游戏中造出的半位面），“去哪里”清单显示的名字 |
| `OW_PLANE_ENTRY` | 路径点：整数非 0（或标签就叫这个）＝所在位面的入口 |
| `OW_PLANE_RETURN` | 生物，位置：离开物质位面时的出发点，回物质位面没指定入口就回这里 |
| `OW_PLANE_SEEN_` | 生物，整数：后接位面代号大写（如 `OW_PLANE_SEEN_BAATOR`）＝玩家去过这个位面（引擎每秒替在场玩家记一次，脚本也可先设）；高等异界传送到去过的位面落点精准。母位面一律算去过 |
| `OW_FORK_` | 物品标签前缀：后接位面代号大写（如 `OW_FORK_BAATOR`）＝该位面的音叉，PnP 的异界传送要身上带着才能选那个位面 |
| `OW_FORK_GIVEN` | 生物，整数：非 0＝已经给过母位面音叉（玩家的法术书或已准备的法术里有异界传送／高等异界传送时，引擎给一次；经典规则不给）。蓝图 `zh_g8_fork00`–`26`，标签 `OW_FORK_<位面>`，见 `Rules/ForkPlaneForks.cs` |
| `OW_FORK_STOCKED` | 商店，整数：非 0＝引擎已经放过音叉（每家店卖未调音的 `zh_g8_forkb`；物质位面以外的店另卖当地与物质位面的音叉，外域的店卖全部；无限量）。设 1 可以不让这家店卖 |
| `OW_FORK_ROLLED` | 生物，整数：非 0＝引擎已经替这个异界生物掷过要不要带母位面音叉（不是玩家、不是谁的跟班召唤物）。设 1 可以不让它带 |
| `OW_PLANE_FORK_DROP` | 模块，整数：异界生物带音叉的机率（百分比），没设＝10 |
| `OW_PLANE_SHELTER` | 触发范围（或区域），整数：1＝里面不受位面的元素与能量主导（气囊、有人住的较温和区块等）。见 `Rules/ForkPlaneEnergy.cs` |
| `OW_PLANE_IMMUNE` | 生物，整数：1＝位面的元素与能量主导伤不到它（治疗照拿）。母位面就是该位面的生物本来就不受伤 |
| `OW_PLANE_BREATH` | 生物，整数：引擎记的憋气轮数（水主导位面上不能水下呼吸的生物；回到有空气处清掉） |
| `OW_PLANE_POSITIVE` | 效果标签：重度正能量主导给的临时生命值（`OW_PLANE_POSITIVE_BLIND`＝进去时的目盲）；离开后 1d20 轮消退 |
| `OW_PLANE_ALLOWED` | 区域，字符串（也是 fork_planes.2da 的 Allowed 栏）：受限魔法的位面上还能用的法术，`;` 分隔：`all`、描述符（fire、light 等，按 PRC8 prc_spells.2da）、子学派（shadow 等）、学派（evocation 等）、`positive`／`negative`、`level-N`（N 级以下）。`OW_PLANE_ENHANCED`／`OW_PLANE_IMPEDED` 用同样写法，`OW_PLANE_ENHANCEDAS` 写超魔（empower、extend、maximize、quicken、silent、still、enlarge、widen）。见 `Rules/ForkPlaneMagic.cs` |
| `OW_WARM` `OW_SCARF` `OW_METAL` | 穿着的物品：冬衣；掩口布；身甲 1 金属、−1 非金属 |
| `OW_WATER` `OW_WATER_MAX` `OW_FOOD` | 携带的物品：饮水份数、装满的份数、食物份数 |
| `OW_COLD_SAVE` `OW_HEAT_SAVE` | 对寒冷、炎热检定的加值 |
| `OW_ACCLIMATED` `OW_DRY_DAYS` | 适应高山；比常人多耐渴几天 |
| `OW_DRINK` `OW_EAT` | 脚本要求：现在喝、吃一份（用掉即清） |
| `OW_COOL` `OW_FUR` `OW_OIL` | 穿着的物品：防热等级加值（亮甲、沙漠装、清凉油 1，补水服 2）；毛皮（防寒 +1）；上了油的护甲（防寒 +1） |
| `OW_SHELTER` `OW_SHADE` | 区域或触发区：简易遮蔽（防寒热 +3）；遮荫（只防热 +3）。触发区里不跑步、标了的区域里站着不动才算 |
| `OW_NATIVE` | 生物（或不属玩家队伍者看区域）：本地生物的防护等级（寒地 1、极寒之地 2） |
| `OW_HEAT_STEADY` `OW_MIST` `OW_STEAM` | 区域：1＝炎热不随昼夜变；热雾（炎热再重一级）；蒸汽（每轮 1d6 火伤，无豁免） |
| `OW_SUN` `OW_SUNSHADE` `OW_DARK_SKIN` | 区域或触发区：有日晒；穿着的物品：遮阳；生物：深色皮肤（晒伤时间加倍） |
| `OW_SUN_HOURS` `OW_SUNBURN` `OW_SUNBURN_NL` | 生物，引擎写：今天晒了几小时；晒伤程度；晒伤造成的非致命伤害 |
| `OW_GLARE` `OW_EYES` | 区域：1 白沙眩光、2 雪地；穿着的物品：护目 |
| `OW_GLARE_HOURS` `OW_SNOW_HOURS` `OW_SNOW_CHECKS` `OW_SNOW_BLIND` | 生物，引擎写：眩目剩余时间；雪地无护目走了几小时；雪盲豁免次数；雪盲效果标签 |
| `OW_LIGHT_SENSITIVE` | 生物：光敏（眩光减值加倍） |
| `OW_HYPOTHERMIA` `OW_FROSTBITE` | 生物，引擎写：失温程度（也是效果标签）；冻伤效果标签 |
| `OW_FIRE` `OW_WARM_WATER` | 区域或触发区：有火（失温、冻伤治疗较易，烘干较快）；温水（冻伤治疗 −5） |
| `OW_WET` | 生物：脚本设了＝湿身（对寒冷豁免 DC +10，出水一小时后干） |
| `OW_ALTITUDE_DAMAGE` `OW_ALTITUDE_HEAL` | 生物，引擎写：高山病造成的属性伤害点数；下次恢复一点的时间 |
| `OW_DEHYDRATED_LETHAL` `OW_DEHYDRATION_CARE` `OW_THIRST_HP` | 生物，引擎写：脱水已伤及生命；脱水照料进度；口渴失去的生命 |
| `OW_REHYDRATE` | 生物：脚本设了＝解除脱水（补水、治疗法术） |
| `OW_CREATE_LEVEL` `OW_MADE_FOOD` `OW_MADE_FOOD_HOURS` | 施法者：造水、造食的施法者等级；剩下的造出食物（半份数）与放了几小时（一天后坏） |
| `OW_UNDERGROWTH` | 区域或触发区：1＝灌木丛（森林地形本来就算，−1＝不算：沼泽、雪、碎石）；有林地行者专长的不减速 |
| `OW_GRAVITY` `OW_PLANE_GRAVITY` `OW_GRAVITY_ON` | 区域或触发区（整数）：重力 1 重、2 轻、3 无、4 客观定向、5 主观定向；区域（字符串）：位面线给的重力字（heavy、light、none、objective、subjective）；都没有时问位面系统该区域所在位面的重力特性（`IPlaneRules.Trait`，第 2 号）；生物，引擎写：已套用的重力 |
| `OW_CREATE_WATER` `OW_CREATE_FOOD` | 施法者造出的水（加仑）、食物（人份），分给身边同伴 |
| `OW_FLY_SPEED` `OW_FLY_MAN` `OW_GLIDE` | 飞行速度（尺）；机动 1 笨拙至 5 完美（没设为 3）；滑翔速度（尺） |
| `OW_FLY_HD` `OW_FLY_FREE_HD` | 能飞所需的生命骰；从多少生命骰起飞行不累（没设＝从不累） |
| `OW_FLY_HEIGHT` | 巡航高度（分米，没设为 45） |
| `OW_FLY_WANT` `OW_FLY_EXERT` | 设了＝要飞，拿掉＝降落；设了＝累了也继续飞 |
| `OW_DIVE` `OW_DIVE_ANY` | 物件：俯冲的目标；1＝任何武器都能俯冲 |
| `OW_HENCH_MANUAL` | 队友：1＝由玩家选升级，`LevelUpHenchman` 不升它，只回答会到的等级 |
| `OW_HENCH_NO_CHOICE` | 模块：1＝玩家不能替队友选升级 |
| `OW_PRCSWITCH_KEEP_` | 模块，前缀：后接 PRC 开关名，非 0＝这个开关照模块自己设的值，不照 `fork_prcsw_pnp` |
| `OW_PLANE` | 区域，字符串：所在位面名；没设＝`material`。脚本请用 `OW_AreaPlane` |
| `OW_HOME_PLANE` | 生物，字符串：母位面名；没设＝`material`。脚本请用 `OW_HomePlane`／`OW_MakeHomePlane` |
| `OW_UNTIL_REST_` | 前缀：这样命名的整数变量在休息时自动清掉 |
| `OW_JumpArcOff` | 模块：1＝跳跃用原版（只有脚本读，引擎不读） |

## 变量：内部

引擎自己记账，或给客户端、诊断用。

`OW_PNP_OFF`（模块：关掉的 PnP 子规则，World.PnpRules.cs） `OW_SPK_F_`（生物：自发施法者换掉的法术 `OW_SPK_F_<职业>_<法术>`=1，Rules/SpontaneousLearning.cs） `OW_MANEUVERS_MOVED` `OW_DEATH_PANEL` `OW_DEATH_PANEL_HELP`
`OW_Barred1` `OW_Barred2` `OW_AgePhys` `OW_AgeMent` `OW_AgeVer`（角色档：年龄已带来的身体、心智阶段 0–3，与年龄是否已按年龄规则选定；ForkAging.cs） `OW_ENERGY_SWAP`（能量替换中造出的放置物，如守卫刻文：伤害类型与施法者） `OW_GreatAbility`（升级记录条目：该级的超凡属性专长已计入属性） `OW_COOP_BY` `OW_COOP_META` `OW_COOP_UNTIL` `OW_TRIGGER_META`
`OW_DECIPHER_RANKS_` `OW_DISG_APP` `OW_DISG_BODY` `OW_DISG_CHECK` `OW_DISG_COLORS` `OW_DISG_GENDER` `OW_DISG_MODEL`
`OW_DISG_ON` `OW_DISG_PHENO` `OW_DISG_TAIL` `OW_DISG_WINGS`
`OW_DRY_CHECK` `OW_DRY_COUNT` `OW_DRY_ROUND` `OW_SEA_AT` `OW_SOAK_AT` `OW_WET_AT` `OW_NATURAL_STR`
`OW_AIR_COUNT` `OW_AIR_ROUND` `OW_SWIM_BREATH` `OW_SWIM_DROWN` `OW_SWIM_OK` `OW_SWIM_ROUND` `OW_SWIM_UNDER`
`OW_ExpertiseStep` `OW_PowerAttackStep` `OW_FullRoundActionUsed` `OW_ImmediateActionUsed` `OW_MoveActionUsed`
`OW_StandardActionUsed` `OW_SwiftActionUsed`
`OW_GOSSIP_` `OW_KNOW_` `OW_TRACK_AGAIN` `OW_WAGE_DAY` `OW_KNACK` `OW_SHARE_OFF` `OW_SHARED_BY` `OW_SHARED_SPELLS`
`OW_GRAPPLE` `OW_GRAPPLE_MARK` `OW_NET` `OW_ROPE` `OW_NL_DOWN` `OW_NL_STAGGER` `OW_NL_TICKING`
`OW_PLANE_PICK_ENTRY` `OW_PLANE_PICK_NAME` `OW_PSI_ADV_` `OW_PSI_SPENT` `OW_SANCTUM_AREA` `OW_SANCTUM_DAY` `OW_SANCTUM_X` `OW_SANCTUM_Y`
`OW_FATIGUE`（也是效果标签） `OW_FATIGUE_APPLIED` `OW_FATIGUE_WEATHER` `OW_UNTIL_REST_FATIGUE` `OW_UNTIL_REST_DRY`
`OW_DRY_HOURS` `OW_HUNGER_HOURS` `OW_THIRST_NL` `OW_HUNGER_NL` `OW_WEATHER_NL`
`OW_FLY_STATE` `OW_FLY_DAY` `OW_FLY_SECS` `OW_DIVE_AC` `OW_ITEM_DAMAGE` `OW_TOTAL_DEFENSE` `OW_FIGHT_DEFENSIVELY` `OW_SHIELD_BASH` `OW_CHARGE_AC`
`OW_GRANTS` `OW_PERF`（环境变量）

## 资料表

| 表 | 栏位 | 用途 |
|---|---|---|
| `fork_optional` | ModelHak TableHak Table From To | 有装别的包时借用它的模型 |
| `fork_magic` `fork_class_magic` | Race Feat Local Kind Descriptor Subschool School Caster CasterRace CapToLevel Bonus | 按描述子加减施法者等级与豁免 |
| `fork_rays` | Spell Count From Every Max Touch Script Interval | 射线法术：几道射线、谁掷触碰攻击、打一道的脚本（F1） |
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
| `fork_weaponrange` | BaseItem Feet Increments OneHand SizeWeight | 远程武器的射程增量（尺）：每满一个增量攻击 -2，最远 Increments 个增量（PnP）；OneHand 1 = 单手射，另一只手可用，一手一把当轻型武器（两种规则都有）；SizeWeight 1 = 重量按持有者体型，小型减半、大型加倍（PnP）。没列的武器不变 |
| `fork_exotic` | BaseItem Light Double Reach Trip | 异种武器 |
| `fork_blade` | BaseItem | 匕首类武器 |
| `fork_natac` | Feat Bonus | 专长给的天生护甲 |
| `fork_resist` | Feat Class Type MinLevel Amount Companion | 专长给的能量抗力 |
| `fork_motion` | Label Model1 Model2 Model3 Model4 | **客户端读**。动作状态借哪个动作模型的片段：行号＝状态（1 飞行、2 游泳、3 攀爬、4 被擒抱），`Model1`–`Model4` 依次找，用第一个装了的（社区包只写名字，不随模块发）。没有这张表时：飞行找 `a_flying`（Project Q）再找 `wg_succubus2`（CEP），其余状态没有。有表就只照表 |
| `fork_party_save` | Feat Bonus | 全队对法术豁免 |
| `fork_knack` | Feat Class | 龙伙伴的法术天赋：看哪个职业的等级 |
| `fork_knacklist` | Color Spell | 各色龙会的奥术 |
| `fork_reduction` | Kind Id Amount Bypass Check | 伤害减免照 3.5 原书改成条件式（只在 PnP）。**引擎自带一份**（`ForkReductionTable.cs`），不用放进 hak；放了同名 2da 就整张取代自带的。Kind 为 `spell`（Id 是 spells.2da 行）、`appearance`（Id 是 appearance.2da 行）或 `race`（Id 是 racialtypes.2da 行：种族天生的减免，游戏放在角色皮肤上；Amount 用来认出皮肤上哪一条是种族的，其余的不动；外观有对应行时外观优先）或 `feat`（Id 是 feat.2da 行：该专长本身给的减免，游戏资料没给的，Amount 与 Bypass 就是全部）；Bypass 用 `magic` `epic` `good` `evil` `lawful` `chaotic` `silver` `coldiron` `adamantine` `bludgeoning` `piercing` `slashing`，`+` 表示同时要、`\|` 表示任一、`-` 表示什么都穿不过；Amount 填了就取代游戏原本的数值，`****` 保留；Check 是该行的标签（spells.2da 的 Label、appearance.2da 的 LABEL、racialtypes.2da 的 Label、feat.2da 的 LABEL）必须含有的字（`+` 全部、`\|` 任一），对不上就不套用，防别的 hak 在同一行放了别的东西。表里没有的，+1～+5 当魔法、+6 以上当传奇 整套照原书的伤害减免可在 PnP 子规则里单独关掉（`PnpRule.DamageReduction`＝25，`OW_PNP_OFF` 第 25 位）：关掉后同经典，按武器 +N 判定，本表不作用。 `race` 列有数值时，该种族即使皮肤上没有这条减免也照给（外形列优先）。 |
| `fork_dragon` | Race HD Age 属性、Natural、DR、SR 等 | 真龙种族的年龄阶段 |
| `fork_age` | Race Adult Dice1 Dice2 Dice3 Middle Old Venerable MaxDice | 种族的成年年龄、三组职业的起始年龄骰、中年／老年／古稀门槛、最大寿命骰（PnP 子规则「年龄」）；没有列的种族不受年龄影响 |
| `fork_age_class` | Class Group | 职业算哪一组起始年龄骰（1–3）；没有列的算 2 |
| `fork_ageless` | Class Level Mode | 职业到该等级起不老：位 1 不再受年龄身体减值（已有的保留）、2 不老死、4 魔法催老无效（永恒之躯＝5） |
| `fork_language` | Name 等 | 语言 |
| `fork_psionics` | Class Book Powers Ability | 灵能职业 |
| `fork_powers` | Spell Script Augment | 有脚本的灵能 |
| `fork_natural` | Race Name BaseItem Count NumDice Die Secondary Armed | 种族的爪、啮咬等天生武器（PnP）；Armed＝手持武器时还能用几次 |
| `fork_race_pnp` | Race Feat Op | PnP 下种族专长增减 |
| `fork_race_uses` | Race Feat PerHD（选填 Uses） | PnP 下种族专长的每日次数：Uses 取代原次数，PerHD 随生命骰增加 |
| `fork_subtype` | Subtype Appearance | 元素子类 |
| `fork_terrain` | Tileset Terrain | 地砖集当作哪种地形 |
| `fork_planes` | Plane Kind Name Gravity Time Morphic Element Energy GoodEvil LawChaos Magic Enhanced EnhancedAs Impeded Special Subtype Area | 位面定义；同名的列取代内建的：《城主指南》3.5 第 151–167 页巨轮的 27 个位面（material；ethereal、shadow、astral；air、earth、fire、water、positive、negative；ysgard、limbo、pandemonium、abyss、carceri、hades、gehenna、baator、acheron、mechanus、arcadia、celestia、bytopia、elysium、beastlands、arborea、outlands）。Name＝显示名（英文，cn.tsv 翻译）。Kind：Material／Transitive／Inner／Outer／Demiplane。Special＝各位面页其余规则，“;”分隔：class+10（能量主导位面：用该能量的职业能力如驱散不死生物按 +10 级）、trap（诱陷：每周意志检定 DC 10+待的周数，失败就离不开）、revive（战死者次日黎明复生）、no-material（法术除力场外碰不到物质位面）；目前只记资料，效果后续分期做。Area＝模组没有这个位面的区域时插入的地图 |
| `fork_plane_area` | Area Plane | 区域 ResRef 属于哪个位面（给不能改的模组） |
| `fork_itemhp` | BaseItem Hardness HP | 物品的硬度与生命值（击破） |
| `fork_maneuver` | Feat Spell Kind | 哪个专长、或选单专长的哪个选项（Spell）是哪个战斗动作（Kind 含 BullRush Overrun Charge ChargeBullRush ImprovedBullRush ImprovedOverrun ShieldBash ImprovedShieldBash；擒抱：Grapple ImprovedGrapple GrappleDamage GrappleAttack GrappleEscape GrapplePin GrappleBreakPin GrappleMove GrappleUseWeapon GrappleDraw GrappleRelease GrappleAuto。**有 Grapple 这一列，PnP 下擒抱才由引擎接手；没有就照 PRC8**） |
| `fork_grapplemod` | Feat Race Check Escape Resist Dice SmallDice DamageType | 擒抱检定的额外加值：有该专长或属于该种族时，Check 加在所有擒抱检定，Escape 只加在挣脱，Resist 只加在抵抗别人的检定。可没有这张表；Dice（如 `1d6`，比中型小时用 SmallDice）＝擒抱中造成伤害时另加的伤害骰，DamageType 缺省 2 穿刺（盔甲尖刺、刺修罗的天生利刺） |
| `fork_grab` | Feat Race Class Level Appearance HoldOnly SmallerBy Bonus Constrict ConstrictStr Trip | 精通擒拿（Improved Grab）与缠勒（Constrict）：有 Feat 的生物天生武器命中后免接触、免借机直接做擒抱检定。HoldOnly 1＝只用那个肢体抓（检定 −20，自己不算被擒抱）；SmallerBy＝目标至少要小几级（缺省 1；0＝同体型也行）；Bonus＝检定加值；Constrict＝擒抱检定成功时的缠勒伤害骰（如 `2d6`）；ConstrictStr＝加几个「半份」力量调整（2＝1 倍、3＝1.5 倍）。可没有这张表，这时只认 `OW_GRAB`。谁有：Feat、Race、Class＋Level、Appearance（填了的都要符合；熊、大猫、灰色撕裂兽、双足飞龙、软泥用外形）。Trip 1 的列不是擒抱，是狼的咬：天生武器命中后免接触、免借机直接比绊摔，输了不会被反绊 |
| `fork_weaponuse` | BaseItem Trip Disarm Drop TwoHand Bash BashLight | 武器可否绊摔、卸除加值、被反绊时可否丢下；TwoHand 1＝桌面规则下当双手武器（刺链）；Bash＝盾击的中型伤害骰（轻盾 3、重盾 4，没有这一栏的盾不能盾击），BashLight 1＝当轻武器 |
| `fork_stable` | Race Feat Appearance Bonus Overrun | 特别稳固的种族或专长（抵抗绊摔、冲撞、冲越）；Overrun 0＝对冲越不算（矮人）；Appearance＝四足的外形（熊、猫、狼、马、蜘蛛、龙等），四足种族（半人马、狮人、蛛化精灵、半羊人）用 Race |
| `fork_bodymod` | Feat Race Class Level Appearance Spell Local Moves Side Bonus Ability Size Each EachLocal | 种族、专长、职业等级、外形、法术、局部变数给对抗检定的加值（PnP）。Feat／Race／Class＋Level／Appearance／Spell 填了的都要符合；Local＝生物身上不为 0 的局部整数。Moves＝字母 g 擒抱 b 冲撞 o 冲越 t 绊摔 d 卸除；Side 0 双方、1 发动、2 抵抗；Bonus（有 Local 而 Bonus 空＝用变数的值）；Ability 0–5＝再加该属性调整值；Size＝体型当成大几级（强壮体格），也算进「对手太大」的上限 Each × 生物变量 EachLocal 的值再加上去（塑魂每点精魄的加值）。 |
| `fork_charge` | Feat Race Class Level Appearance Spell Local Attack AC Dice Flat Powerful Pounce Need Npc Group EachAttack EachFlat EachLocal | 冲锋的额外内容（PnP）。Attack＝+2 之外再加的攻击；AC＝−2 之外再扣的 AC；Dice（如 2d6）与 Flat＝冲锋第一击的额外伤害；Powerful＝强力冲锋（按体型 中 1d8／大 2d6／超大 3d6／巨 4d6／超巨 6d6，每多一列算大一级）；Pounce 1＝冲锋后整轮攻击、2＝两手各一击且没有 +2；Need 1＝目标失去敏捷加值、2＝只拿轻型武器、3＝轻型武器且副手没武器、4＝徒手；Npc 1＝没人操控的生物开打先冲锋；Group 相同的列只算第一列 EachAttack、EachFlat × 生物变量 EachLocal 的值加到攻击与伤害（钴蓝冲锋）。 |
| `fork_defend` | Class MinLevel | 防御式战斗与全力防御加上等级的职业 |
| `fork_splvl_pnp` `fork_splvl_30` | SpellID Class Level | 桌面规则下法术在各职业的环级与 spells.2da 不同的地方（Class＝classes.2da 行号、Label 或 spells.2da 栏名；Level `****`＝该职业没有）；3.0 表在 `OW_RULES_30` 时先看 |
| `fork_dom_pnp` `fork_dom_30` | Domain Level SpellID | 桌面规则下领域在各环给的法术与 domains.2da 不同的地方（Domain＝domains.2da 行号或 Label；Level 1–9；SpellID `****`＝该环没有领域法术）；3.0 表在 `OW_RULES_30` 时先看 |
| `fork_prcsw_pnp` | Switch PnP Rules30 | 桌面规则下 PRC 模组开关读成的值（Rules30 `****`＝同 PnP；PnP `****`＝不管） |

原版表里加的栏：`racialtypes` 的 ForkRaceKin、ForkSource、ForkSpeed、ForkSwim、ForkPnpSwim、ForkWaterDays、ForkSeaDays、ForkDarkvision、ForkLowLight、ForkPnpLowLight、ForkBlindsight、ForkPnpBlindWater、ForkPnpBreath、ForkPnpDry、ForkPnpDryDays、ForkPnpAltitude、ForkPnpColdSave、ForkPnpHeatSave、ForkTorchLight、ForkClassSkills、ForkPnpFavored、ForkPnp＋属性＋Adjust；`feat` 的 ForkAllFeats；来源书 ForkBook。

## 引擎代码接口（C#）

不是脚本接口，给引擎内别的工程（编辑器、工具）用；测试不检查这一节。

| 接口 | 用途 |
|---|---|
| `Rules.IAgeRules`、`ForkAgeRules.Of(world)`、`AgeInfo`、`ForkAgeRules.Raise(w, c, 事件, 原段, 新段)` | 年龄脚本函数问的契约（需求 157）。年龄系统写一个实现 `IAgeRules` 的世界系统（`Info`、`AgeBy`、`SetAgeless`），引擎自动找到；没有时 `ForkAgeRules.Bare` 只改岁数、年龄段回 −1、`SetAgeless` 只写变量。年龄系统在生物跨年龄段或寿终时叫 `ForkAgeRules.Raise`：模组字符串变量 `OW_AGE_SCRIPT` 指的脚本在该生物身上跑，期间生物带 `OW_AGE_EVENT`（1 跨段、2 寿终）、`OW_AGE_FROM`、`OW_AGE_TO`，跑完清掉。结果与位常数在 `ForkAgeRules`（`Done`、`Refused`、`NotApplicable`；`NoPenalties`、`NoAgeDeath`、`NoMagicalAgeing`；`CategoryChanged`、`DiedOfAge`）。限制：年龄规则本身（G7 的 `ForkAging`）还没并进来，接上之前函数只有 Bare 的答案。 |
| `Rules.IPlaneRules`、`ForkPlaneRules.Of(world)`、`PlaneDestination` | 位面脚本函数问的契约（需求 147、148）。位面系统写一个实现 `IPlaneRules` 的世界系统（`IWorldSystem`，构造函数收 `World`），引擎自动找到；没有时 `ForkPlaneRules.Bare` 只照 `OW_PLANE`／`OW_HOME_PLANE` 回答：没有特性、没有入口、`Travel` 回 -1。结果与旗标常数在 `ForkPlaneRules`（`Done`、`NoSuchPlane`、`Blocked`、`Unwilling`、`BadArgument`；`Precise`、`WithPlayers`、`IgnoreAnchor`） |
| `Rules.ForkPlaneSystem` | 位面系统本身（G8）：随世界自动建立，脚本的位面函数都问它。`OW_PlaneTrait`／`OW_PlaneTraitOf` 的特性编号与值：1 种类（0 物质、1 过渡、2 内层、3 外层、4 半位面）；2 重力（0 正常、1 重、2 轻、3 无、4 客观指向、5 主观指向）；3 时间（0 正常、1 流速不同、2 不稳定、3 静滞）；4 可变性（0 允许变动、1 高度变动、2 魔力变动、3 神力变动、4 静止、5 有知觉）；5 元素主导（0 无、1 气、2 土、3 火、4 水、5 混合、6 散乱）；6 能量主导（0 无、1 弱正、2 强正、3 弱负、4 强负、5 混合）；7 善恶、8 守序混乱（0 无、1 弱善／弱守序、2 强善／强守序、3 弱恶／弱混乱、4 强恶／强混乱、5 弱中立、6 强中立）；9 魔法（0 正常、1 狂乱、2 死魔、3 限制）。资料表写了别的值、或编号不在这里＝不知道。“去哪里”清单＝模组有区域或能插入区域的位面，加上只有区域标着的位面（如游戏中造出的半位面），不含所在位面。引擎代码要一块区域的特性（区域自己的 `OW_PLANE_<特性>` 优先，可写单字或编号，没有才看位面）用 `ForkPlaneSystem.TraitOf(w, area, 编号)`；重力专用 `ForkPlanes.GravityCode(w, area)`，不认得当 0（G1 重力系统用） |
| `Text.Encode(string, TextMode)` | 字符串写成字节。`Auto`（默认）：读得出是译文的整串写 UTF-8，否则同 `Mixed`；`Mixed`：能放进 Windows-1252 的字符写单字节、其余写 UTF-8（旧写法）；`Utf8`、`Gbk`、`Big5`、`Windows1252`：整串按该编码，编码里没有的字符写成 `?`。颜色码 `<cRGB>` 的三个字节在各模式下都照原样。GFF 的 `ExoString`、`LocString` 用 `Auto` 写。 |
| `CombatSystem.GrappleReplaced` | PnP 且 `fork_maneuver` 有 Grapple 列：擒抱由引擎的新系统处理 |
| `CombatSystem.GrappleAttempt(c, target, penalty, swing, grab)`、`ImprovedGrab(attacker, target, weapon)`、`GrabOptions` | 发起擒抱（接触、借机、对抗检定、伤害）；怪物命中后的抓取。`GrabOptions`：NoTouch、NoAoo、HoldOnly、Bonus、SmallerBy、Weapon、Constrict 三栏 |
| `CombatSystem.InGrapple` `IsGrappling` `GrapplingWith` `GrapplePartners` `IsPinned` `PinnedBy` `Pinning` `GrappleBonus` `GrappleRefusal` | 查询：是否在擒抱中、跟谁、被谁压制、擒抱加值、为什么不能抓 |
| `CombatSystem.ChooseGrapple(c, GrappleOption, spot, target)`、`GrappleChoice`、`GrappleAct`、`GrappleEscape`、`EndGrapple`、`ReleaseGrapple` | 选这一轮各次攻击要做的事（伤害、武器攻击、挣脱、压制、解压制、移动、用对方武器、拔武器、放开、自动）；立刻做一次；结束擒抱 |
| `CombatSystem.GrappleBegan` `GrapplePinned` `GrappleEnded` | C# 事件；对应的脚本事件在 `接口需求.md` 第 14 项，由 J 线做 |
| `Text.Detect(bytes)` | 判定字节的写法：`Ascii`、`Utf8`（整串合法 UTF-8）、`Mixed`（UTF-8 字符夹着零散字节：旧的混合写法，或双字节编码）、`SingleByte`（没有 UTF-8 字符）。分不出 GBK 与 Big5。 |
| `Gff.Read(bytes)` | 读 GFF。结构的字段索引有两种写法：标准的字节位移，和部分第三方工具写的“第几项”（Shadowlords 1–5 的 `module.ifo`）；读之前按“每个字段恰好被指到一次”判别，只有“第几项”的读法明确更好时才用它，标准文件的结果不变。短于 56 字节读成空结构、不看版本、不认得的字段类型读成 0。 |
| `Gff.ReadStrict(bytes, out GffInfo)` | 同上，但遇到这些就抛 `InvalidDataException`：短于 56 字节、版本不是 `V3.2`、表头六张表有哪张超出文件、没有根结构、字段类型不认得。`GffInfo`：`FileType`、`Version`、`EntryIndexed`（字段索引是“第几项”那种）。`Gff.Write` 一律写标准格式。 |
| `World.ActGates`（`Add` / `Remove` 一个 `Func<GameObject, ActHold>`） | 行动闸：让单个对象这一步不行动。每个世界步开头对每个对象问一次所有的闸，结果取并集。`ActHold.Hold`：不移动（路径保留）、动作队列不跑（队列保留，`ClearAllActions`、新动作照常能改它）、战斗轮不走也不出手；被打、受伤、死亡照常结算，心跳以外的事件照常。`ActHold.Heartbeat`：心跳不发，放开后那一步补发一次。被 `Hold` 的时间不计入它自己的时限：动作等待用 `World.ActionGameTime`（在它行动时已减去被停的秒数；别处要用 `World.ActionClock(o)`），它的战斗计时（轮起点、施法轮、防御轮、敌对时限、每轮次数）跟着顺延。`ActGates.Held(o)` 是累计被停秒数，`Now(o)` 是这一步的结果。没有登记闸时行为不变。存档只留各对象累计被停的秒数，不留闸本身（闸是代码）：读档后 `Count` 为 0，登记的一方要自己再 `Add` 一次（`Asks(闸)` 查自己的闸还在不在）。`ActHold.Commands`：以它为执行者的延迟命令、指派命令（`DelayCommand`、`AssignCommand`）不跑，被停多久就晚多久到期，先后次序不变，照常留在存档的命令队列里；`ActHold.Requests`：它的玩家发来的会立刻做事的请求（换装、丢弃、拾取、使用物品／专长／技能、施法、交易、休息、升级等，名单 `ClientRequests.ActsAtOnce`）一律拒绝并给一行 `ClientRequests.StoppedMessage`，只查资料的请求照常；`ActHold.Everything` ＝ 四个旗标全开（时间停止）。未涵盖：别的对象的脚本直接对被停者做的事、对话进行中的选项。未涵盖：以“最近 6 秒内”判定的冲锋、冲越、协助他人、五尺步记录仍按世界时间过期。 |
| `CombatSystem.CombatEntered(who, foe)` / `CombatLeft(who)` | 事件：生物进入战斗（`GetIsInCombat` 变真）与脱离战斗。`foe` 是已知的对手：攻击目标、打它的人、有害法术或脚本伤害的另一方；不知道时为 null。已在战斗中的生物换了新对手不会再发（要逐次的用 `AttackResolved`）。 |
| `CombatSystem.RoundDriver`、`BeginRound(c)`、`EndRound(c)` | 轮边界交给外部：`RoundDriver` 是 `Func<Creature, bool>`，回 true 的生物不再由 6 秒时钟结束、重开轮；每轮次数（借机、招架、顺势斩等）与 `TurnEconomy.NewRound` 只在 `BeginRound` 刷新，`OnEndCombatRound` 只在 `EndRound` 执行（同时丢掉没打完的攻击、结束施法轮）。有攻击指令时，进入触及范围仍会排一轮攻击并打完，下一次 `BeginRound` 之前不会再排第二轮；轮间绕步不走。null 或回 false：照原来的计时。 |
| `CombatSystem.SwingGate`（`Func<Creature, int, bool>?`） | 出手前的门（需求 62）：有 `RoundDriver` 的生物在一轮攻击的每一下出手前问一次，第二个参数是这一轮的第几下（从 1 起）。回 false＝这一轮不再出手，攻击指令保留，下一次 `BeginRound` 后重新从第 1 下问起。设了它之后，有驱动者的生物开始一轮攻击时引擎不再自己记标准动作（`TurnEconomy.Note`），由回答的一方记。借机攻击、顺势斩等轮外的出手不经过它。没有驱动者或没设时完全照旧。不进存档，读档后重新挂。 |
| `World.AfterAction(seconds, action, persist)`、`World.ActionTimeNow`、`World.RuleHeld` | 走动作钟的延迟（需求 61）：只是「看得到的等待」用它（挥击到落地、投射物飞行、连锁闪电的跳跃）。`RuleStep` 没设时等同 `After`（同一个队列、同样的先后）；回合制按住规则钟时改在动作钟（`Time`＋跳过的时间）上到期，所以轮到的人这一回合做的事在这一回合落地。引擎里已改用它的：攻击落地、施法投射物、物品施法的飞行、连锁法术。脚本的 `DelayCommand`：规则钟被按住时，延迟大于 0 且小于 6 秒（`ScriptHost.SeenDelayLimit`，一轮）的走动作钟，其余照旧走规则钟；没按住时完全照旧。存档只有一种计时器：存的时候把还剩的等待换算到游戏钟上。 |
| `ForkStatus`（`w.System<ForkStatus>()`）：`Add(source)`、`AddShared(source)`、`Remove`、`Tell(c, row)`、`Clear(c, id)`、`Soon(c)`、`OnAction(act, handler)`、`Rows(pc)`；`StatusRow`、`StatusKind`、`StatusSeverity` | 各新系统报玩家自身状态的唯一通道（需求 38、50、55）。`source` 是 `Func<World, Creature, IEnumerable<StatusRow>>` 的纯函数，没有就回空；客户端送过 `status` 请求后，每秒（或 `Soon` 后 0.1 秒）算一次，有变才用 `status` 通知只送本人。`AddShared` 的列是「相关的人看到同一份」（先攻条），放在通知的 `shared`，里面不能有只该本人知道的东西。`StatusRow` 栏位：`Id`（本人唯一）、`Group`＋`GroupName`（有＝收进该面板，例 `class:dragonkith`；空＝小状态列）、`Kind`（0 文字、1 数值条 `Current`／`Max`、2 倒数 `Until`＝到期的 `World.GameTime`、3 开关 `On`、4 按钮、5 清单 `Lines`）、`Icon`（图示代号）、`Severity`（0 一般、1 警告、2 危险）、`Title`、`Value`、`Detail`（悬停详情行）、`Feat`／`Sub`／`Arg`／`Target`（按下送现有的 `use-feat`；`Target` 0 无、1 生物、2 地点）、`Act`（按下改送 `status-act`，由 `OnAction` 登记的一方处理并自己检查合不合法）、`Disabled`（停用原因键）。所有文字是英文键，走 `cn.tsv`。不进存档；没送过 `status` 的客户端什么都不会收到。通知格式见 `docs/NOTIFY.md`。 |
| `CombatSystem.Initiative(c)` | 先攻加值：敏捷调整、先攻专长、脚本设的修正、fork 规则加的（属性检定减值、Dervish）。玩家进战斗时显示的先攻骰用的就是它。`InitiativeModifier` 是旧名，结果相同。 |
| `NssCompiler.Analyze(source, name, defs, include, mainOnly = false)` → `NssAnalysis`；`NssCompiler.EngineSymbols(defs)` | 只检查脚本、不产生 NCS（给编辑器用）。`Diagnostics`：`NssDiagnostic(File, Line, Column, Severity, Message)`，行列从 1 起、不知道时为 0，`Message` 与 `Compile` 的英文字样相同；**一次回多个错误**，按发现的先后（先读字、再语法、再类型），每条都有列（类型错误的列是出错的那个参数、运算符或语句的位置）。语法出错后从下一条语句或下一个声明接着查；同一行只留第一条；紧跟在出错行后面、只是被它带出来的那一条不报（例如字符串没收尾）。类型一个函数一个函数查，每个函数最多报它的第一条。**语法错误之后声明的东西不做类型检查**（同一个文件里在它之后的函数体与全局初值；`#include` 进来的文件有语法错误或找不到时，其余文件全部不查），免得一个笔误带出一串假错误；改掉语法错误再查就会出来。声明本身错了（结构、函数签名、全局的类型）只在声明处报一次，用到它的函数不再各报一次（那个函数的检查到用到的地方为止）。没有 `main`（或 `StartingConditional`）的文件不算错，只给一条 `Warning`（文件另有错误时这条照给，排在最后；有语法错误时不给，因为 `main` 可能只是没读到），而且文件里每个有函数体的函数都检查（`Compile` 只检查 `main` 用得到的）。`Symbols`：`NssSymbol(Name, Kind, Type, Signature, File, Line, Column, Engine, Container)`，`Kind` 为 `Function`／`Global`／`Constant`／`Struct`／`Field`／`Parameter`／`Local`；含 `#include` 进来的文件里声明的；函数有原型又有实现时位置取实现；`Container` 是参数、局部变量所属的函数或字段所属的结构；出错的语句、声明之外看到的都会回。`Includes`：`NssInclude(Name, FromFile, Line, Found)`，每条 `#include` 一笔，找不到的 `Found = false`（同时是一条错误）。`EngineSymbols` 是 `nwscript.nss` 的函数与常量（`Engine = true`，文件名 `nwscript`，有行无列），每份 `defs` 只建一次，`Analyze` 的 `Symbols` 不重复带。可在任何线程调用。`Compile` 的行为与输出不变。 |
| `Tileset.Load(rm, name)` → `Tileset?`；`Tileset.Parse(bytes, resRef)`；`rm.Tileset(name)`（`OpenWinter.Aurora.Formats`） | 把地块集 `.set` 读成有类型的数据，不依赖 NWNX 与 `Game`。`Load` 每个 `ResMan` 只解析一次（`ClearCaches`、`Dispose`、对 `.set` 设 `SetOverride` 时丢弃），没有这个文件回 `null`。`Tileset`：`ResRef`、`Name`、`Version`、`UnlocalizedName`、`DisplayNameStrRef`（没写为 -1）、`Interior`、`HasHeightTransition`、`Transition`（没写为 5）、`EnvMap`、`Border`、`Default`、`Floor`、`Grass`、`Terrains`／`Crossers`（`TilesetTerrain(Name, StrRef)`）、`PrimaryRules`（`TilesetRule(Placed, Adjacent, Changed)`，各为 `TileCorner(Terrain, Height)`）、`Tiles`（下标就是地块编号，共 `[TILES] Count` 个；`Tile(id)` 越界回 `null`；`ModelOf(id)` 回那块地块的模型名，`[TILEn]` 超出声明的个数也照读，与原版按编号取模型一致，没有回 `""`）、`Groups`（`TilesetGroup(Name, StrRef, Rows, Columns, Tiles)`，空格为 -1）、`TerrainIndex(name)`／`CrosserIndex(name)`、`Raw`（原 `Ini`，模型没带的键从这里取）。`TilesetTile`：`Id`、`Model`、`WalkMesh`、`ImageMap2D`、`Corners`（`TopLeft`／`TopRight`／`BottomLeft`／`BottomRight`）、`Edges`（`Top`／`Right`／`Bottom`／`Left`，没有为 `""`）、`Doors`（`TileDoor(Type, X, Y, Z, Orientation)`，文件算了数却没写的那扇 `Type = -1`）、`MainLight1/2`、`SourceLight1/2`、`AnimLoop1/2/3`、`Sounds`、`PathNode`、`Orientation`、`VisibilityNode`、`VisibilityOrientation`、`DoorVisibilityNode`、`DoorVisibilityOrientation`；`Rotated(orientation)` 回地块按区域的 `Tile_Orientation` 转过之后四角四边的实际位置（逆时针，每次 90°：原来在右边的转到上边，与区域加载器转模型的方向相同；上＝区域 +Y，右＝+X）。地形、过道名在文件里大小写不一致，比较请用 `Tileset.Names` 或 `TileCorner.Matches`／`TileCorners.Matches`／`TileEdges.Matches`（不分大小写）；`TileCorner.Label` 是 NWNX_Tileset 的写法（每级高度一个 `+`）。读法照 `Ini`（节名键名不分大小写、重复时取最后一个）。服务器读 `.set` 的地方已改用它：载入区域与重建行走网格（`AreaLoader`、`WalkmeshBuilder`）取 `Transition` 与 `ModelOf`；`NWNX_Tileset`、`NWNX_Area GetTileModelResRef` 读同一份的 `Raw`（NWNX 照文件原文回答：超出个数的节照读、没写的键回 0 或 `""`），所以 `.set` 被 `Replace` 之后它们也读到新的（以前插件自己另存一份、不会更新）。回答的内容不变。**客户端（小地图、地块、草）与工具程序还是自己读 `Ini`，没改。** |
| `TalkTable.ReadEntries(table, out language)` → `List<TlkEntry>`；`TalkTable.Write(entries, language = 0, mode = TextMode.Auto)` → `byte[]`（`OpenWinter.Aurora.Formats`） | 对话表（TLK V3.0）的整表读出与写入。`TlkEntry(Text, Sound, SoundLength, Flags, VolumeVariance, PitchVariance)`，下标就是 StrRef（不含 `CustomFlag`）。`Flags` 留 `TlkEntry.Auto` 时写入时自动算（有文字 1、有音效 2、有长度 4）；`ReadEntries` 读来的保留文件原有的旗标，所以 PRC、CEP 那种“有字却没设旗标”的表读进再写不会被改。文字用 `Text.Encode(text, mode)` 写：默认 `Auto`（读得出是 UTF-8 译文的整串写 UTF-8，其余写混合编码），要逐字节保留原文用 `TextMode.Mixed`。音效名超过 16 字节截断。不是 TLK 的数据 `ReadEntries` 抛 `InvalidDataException`。字符串区按条目顺序排。读进再写回保证的是每条的文字、音效、长度、旗标相同（本机 30 个表都验过）；原版 `dialog.tlk` 连字节都相同，PRC／CEP／中文表不一定（同一串字节能读成两种文字的地方，留的是文字不是字节）。`TalkTable` 的读取（`Get`、`Sound`）不变。 |
| `TwoDADocument.Load(bytes)`、`Save()`、`ToTable()`；`TwoDARow`（`OpenWinter.Aurora.Formats`） | 给编辑用的 2DA（V2.0 文本）：保留 `DEFAULT:` 行（`Default`，没有这一行为 `null`）、行标签（`TwoDARow.Label`，原样，不是数字、跳号、重复都照写）、行的先后（`Rows` 是“文件里第几行”，**不是**游戏用的行号）。游戏看到的表用 `ToTable()`（等于 `TwoDA.Parse(Save())`），标签跳号或重复时两者行号不同。`Columns`、`Rows[i].Cells`（`""` 为空格）可直接改；另有 `ColumnIndex(name)`、`AddColumn(name, index = -1, fill = "")`、`RemoveColumn(index)`、`RenameColumn(index, name)`。`Save`：各列用空格对齐，空格写 `****`，含空白的加引号，行的格子不够补 `****`，没有标签的行写它的行序号；换行用文件原来的（`NewLine`，新文档为 CR LF）。不保留：原来的空白与 Tab、空格原来写的是 `****` 还是 `""`。格子里不能有双引号（格式本身写不出）。读写都用混合编码，文字的字节不变。二进制表（V2.b）`Load` 抛 `InvalidDataException`。给游戏用的 `TwoDA` 不变。 |
| `ResMan.ForModule(paths, IResourceSource module)`；`rm.Replace(resref, type, bytes)`、`rm.Invalidate(key)`、`rm.Changed`、`rm.Replaced`、`rm.SetTalk(customTlk)`（`OpenWinter.Aurora.Resources`） | 给内置工具集“试玩”和“改了不重开”用。`ForModule` 的新重载接任何来源（内存里的模组、文件夹、压缩档），查找顺序与路径版完全相同（开发文件夹、补丁 hak、模组 hak、模组、原版、自定义 TLK、选配内容）；来源交给 `ResMan` 管，`Dispose` 时一并释放，找不到 `module.ifo` 抛 `FileNotFoundException` 时也会释放。`Replace`：此后这个资源读到 `bytes`，排在所有来源之前（含引擎的 TEMP: 模板）；`bytes` 传 `null` 拿掉替换、回到原来源；可以是原来没有的名字。`Invalidate`：来源自己变了（例如往模组文件夹写了文件）时叫它。两者都丢掉该名字的 2DA／地块集缓存并发 `Changed(ResKey)`。`SetTalk`：换自定义对话表（`.tlk` 的字节，`null` 为没有），`SetTlkOverride` 改过的字串保留。替换之后：2DA、地块集下次 `rm.TwoDA()`／`rm.Tileset()` 读到新的；脚本（NCS）下次执行用新的（`World.EnableScripts` 已订阅 `Changed`）；对话、蓝图下次开对话、下次生成用新的。**不会跟着变**：已经在场上的生物与物品、已经载入的地区、已经由 2DA 算好的规则数据（与 `NWNX_Administration ReloadRules` 一样只清缓存）；要看这些的新内容得重新载入模组。只能在世界的线程上调用，`Changed` 在调用者的线程上发。内存来源用 `OpenWinter.Game.Persistence.MemorySource`（没有搬位置）。 |
| `CreatureRules.Motion(world, c)`；`Appearance.Motion`；`MotionClips.Candidates(rm, motion)`、`Source(models, rm, motion)`、`Clips(models, model, borrowed)`（`OpenWinter.Aurora.Models`） | 飞行等状态的动作来源：骨架不换，只换动作片段。服务器每次发外观时算出状态（`Appearance.MotionNone/Flying/Swimming/Climbing/Grappled`）放进 `Appearance.Motion`，状态一变就照常发 `AppearanceMessage`，客户端重建模型时换动作库；生物本身不记、存档里没有。飞行以 `OW_FLY`／ForkFlight 的高度为准，只有 Scorn Earth 的一尺悬浮不算；死亡不算。滑翔、俯冲不另分，都是飞行。客户端（`CreatureView.Build`）：只对换得了部件的外观（`MODELTYPE` 为 P）生效；`Source` 取清单里第一个装了的模型，`Clips` 把同名片段换成那个模型的，那个模型没有的片段留原来的；清单上的都没装就完全照旧。借来的片段位置轨乘“原骨架到动作链最上层（`a_ba`）的整段比例”（`MotionClips.ScaleToRoot`），手持物的轨、脚步与拔武器事件、武器姿势叠加都照借来的片段走。整模外观不动。**没在游戏里看过**。用本机创意工坊里的 Project Q 实测过数据：`a_flying`（在 `q_race`、`q_race2`、`q_robe`、`q_robe3` 四个 hak 里）找得到，人类男女、矮人的骨架各借到 149 个片段，其余（持盾持剑走跑、`custom*` 等它没有的）留原来的，矮人的比例为 1.03。**只有模块的 hak 清单里带着这些 hak 时客户端才读得到**，没带的模块完全照旧 |
| `FamiliarPossession.ControlCompanion(session, target)`、`Release(session)`、`FamiliarPossession.Companion(session)`；`Creature.IsPC`、`IsControlled`、`HasPlayer`；`PlayerSession.PartyControl` | 队友操作（需求 78）：玩家改去操作一个队友，自己的角色仍是「玩家角色」。`IsPC`＝是不是某位玩家自己的角色（操作队友时本尊仍是，被操作的队友不是；规则、剧情、存档、`GetIsPC` 都看它）；`IsControlled`＝现在有没有连线在操作它（输入、镜头、面板）；`HasPlayer`＝两者任一（发给玩家的提示、玩家式的移动与攻击、视野都看它）。`ControlCompanion` 与魔宠附身不同：本尊受伤不会交还操作、可以从队友 A 直接换到队友 B、被操作的队友能开自己的物品栏、`GetIsPossessedFamiliar` 回 0、目标在别的区域时连线跟过去。谁可以操作谁由调用方判断（引擎只挡：自己、别的玩家角色、已有人操作的、死的、DM、正在附身魔宠时）。`Release` 交还操作。限制：魔宠附身（`Possess`、`PossessCreature`）行为不变；存档读回时不会自动恢复队友操作；本尊没人操作时站着不动，要它跟随、还手就给它 `ForkStandIn`（需求 80，见下一行）；被操作的队友不跑会下动作的 AI 事件（`World.DrivenSkip`：心跳、察觉、被攻击、受伤、回合结束、被挡、被施法、对话、物品栏被动、休息；死亡、生成、自定义事件照跑；需求 79）；每个生物自己的快捷栏还没有（需求 81）。 |
| `FamiliarPossession.CanControl(session, target)`、`ControlGate`（`Func<PlayerSession, Creature, bool>?`） | 队友操作的名单资讯（需求 81）：`CanControl`＝这位玩家现在能不能切过去（`ControlCompanion` 接得下、与她的角色同队、`ControlGate` 同意）；`ControlGate` 由管规则的线挂，null＝同队都行，不进存档、读档后重挂。通知 `party` 的每个成员多三栏：`canControl`、`controlledBy`（正在操作它的玩家名，没有＝空字串；被留下的本尊是空）、`byMe`；换操作对象时会重送。快捷列本来就按生物存（`Creature.QuickbarEdits`）：操作队友时 `quickbar`／`quickbar-set` 读写的是队友自己的，随生物存档（`QBList`），召唤物消失就没了 |
| `ForkStandIn`（`w.System<ForkStandIn>()`）：`Set(c, leader, mode, attack, distance)`、`Clear(c)`、`Has(c)`、`Of(c)`；`StandInMode.Follow`／`Stay` | 没人操作的生物的内建代管（需求 80），不靠模组脚本：`Follow` 跟在 `leader` 后面（`distance` 米，默认 3），`Stay` 原地不动；`attack` 为真时，它自己或 `leader` 进入战斗后，对看得见、离它或 `leader` 15 米内最近的敌人做普通攻击。不放法术、不用物品、不开门开箱。有连线在操作它时什么都不做（所以可以先设好再切走）；它手上别的动作（玩家离开前排的、脚本下的）先做完才跟随，但开打时会清掉队列去攻击。`Clear` 拿掉代管并停掉它开的跟随，已经开始的攻击不打断。写给「玩家去操作队友时的本尊」，但任何生物都能设。限制：不存档；敌人只看阵营与视线，不看威胁高低；目标死了下一次判断（0.5 秒一次）才换；`leader` 在别的区域时等在原地；何时设、何时清由调用方决定（引擎不会在 `ControlCompanion`／`Release` 里自动开关）。 |
| `ForkDomination`（`w.System<ForkDomination>()`）：`Begin(thrall, lord, tag)`、`End(thrall)`、`ForkDomination.Is(c)`、`ForkDomination.Lord(w, c)` | 玩家角色被支配（需求 151，PnP 才有；经典 `Begin` 回 2、什么都不做）。被支配期间：玩家看得到（镜头、面板、查询照常），但移动、点击动作和所有「立刻生效」的请求（`ClientRequests.ActsAtOnce`：攻击、施法、用物品、装备、休息…）都被拒绝并提示；角色自己跟在支配者 3 米内，支配者或它自己进入战斗时，对 15 米内看得见、**支配者的敌人**里最近的一个做普通攻击（支配者是怪物时就是打自己队友）。不放法术、不用物品。结束：支配者死亡或消失、角色死亡、挂靠的效果没了（`tag`＝效果标签：被驱散、被移除、到期都算；`ForkDomination.ByEffect`＝身上有支配者下的 `EffectDominated`；空＝只能由 `End` 结束）、规则切回经典、或 `End`。PnP 下对玩家角色施加 `EffectDominated` 会自动 `Begin(…, ByEffect)`，效果结束就交还。只靠角色身上两个本地变量，所以存档读回后照旧（最多 5 秒后接上）。限制：多人时支配者是玩家也由引擎代管，不是由那位玩家下令（玩家支配者另外照原版成为「被支配的随从」可下随从指令）；不会主动攻击没在战斗中的队友；对话请求不挡；要「移除诅咒能解」就把挂靠效果做成诅咒类或在解咒脚本里叫 `OW_Dominate(oPC, OBJECT_INVALID)`。 |
| `fork_splvl_pnp.2da`、`fork_splvl_30.2da`；`ForkSpellLevels.ClassLevel(w, spell, cls)`、`Override(w, cls, spell)`、`ForClass(w, cls)`、`ColumnLevel(w, spell, column)` | 桌面规则下法术在各职业的环级（需求 134）。表只写与 `spells.2da` 不同的地方，三栏：`SpellID`、`Class`、`Level`。`Class` 可写 `classes.2da` 行号、`classes.2da` 的 Label（只那个职业，如 `Sorcerer`）、或 `spells.2da` 的职业栏名（读那一栏的所有职业，如 `Wiz_Sorc`＝法师与术士）；`Level` 写 `****` 表示从该职业的表上拿掉，原本没有的法术写上环级就是加进去；同一法术同一职业写多行时后面的算。`OW_RULES_CLASSIC` 下完全不读，照 2DA；`OW_RULES_30` 下先看 `fork_splvl_30`，没写的再看 `fork_splvl_pnp`。`CreatureRules.SpellLevelForClass`（`GetSpellLevelByClass`、施法 DC、法术槽、转换施法都问它）与 `ProgressionRules.ClassSpells`（升级选法、可准备的法术）都先读这张表，PRC 的 `cls_spell_*` 职业也一样（加进去的法术不必在 `cls_spell_*` 里有行）。按栏问的规则（是不是奥术表上的、龙裔天赋的 Wiz_Sorc 环、卷宗抄录 DC 的 Cleric 环）走 `ColumnLevel`，只有 `Class` 写栏名的行才算。角色已学会或已准备、但表上被拿掉的法术照原来所在的环继续可用（`CreatureRules.SpellLevelFor`），升级选法不再出现。限制：环级改了的已学法术仍记在旧环的清单里（施放时按新环算）；`Innate`（卷轴、魔杖、类法术能力用的环）不在这张表里；表在世界第一次问时读一次；NWN 原版客户端桥（`OpenWinter.Net.Nwn` 的 `NwnAbilities`）自己读 `spells.2da`，还没跟这张表；卷宗目录（`cls_spell_archv`）的奥术／神术判定照 PRC 原表不变。 |
| `fork_dom_pnp.2da`、`fork_dom_30.2da`；`ForkDomainSpells.Spell(w, domain, level)`、`Grants(w, domain1, domain2, level, spell)` | 桌面规则下领域法术（需求 149）。表只写与 `domains.2da` 不同的地方，三栏：`Domain`（`domains.2da` 行号或 Label）、`Level`（1–9）、`SpellID`（`****`＝该环没有）。写了 `spells.2da` 里还没有的法术的那一行当作没写（资料可以先于法术交）。经典规则不读；`OW_RULES_30` 时先读 3.0 表。已走它的：可准备清单、领域法术位的准备与施放、每日次数计数。限制：NWN 原版客户端桥 `NwnAbilities` 还没跟；已准备在领域位里、后来被表换掉的法术不再能从该位施放。 |
| `fork_prcsw_pnp.2da`；`ForkPrcSwitches.TryRead(w, name, out value)`；模组变量 `OW_PRCSWITCH_KEEP_<开关名>` | PRC 的模组开关在桌面规则下读成照书的值（需求 136）。PRC 脚本用 `GetLocalInt(GetModule(), "PRC_PNP_…")` 读开关，模组多半没设。表三栏：`Switch`（开关名，区分大小写）、`PnP`（3.5 下读到的值）、`Rules30`（`OW_RULES_30` 下读到的值，`****`＝同 `PnP`）；`PnP` 写 `****`＝这个开关不管。只影响脚本对模组物件的 `GetLocalInt`，模组自己的变量不改；`OW_RULES_CLASSIC` 下不读表，照模组原值。模组想让某个开关照自己的值，设模组变量 `OW_PRCSWITCH_KEEP_<开关名>`＝1。限制：只管整数开关；引擎自己直接读模组变量的地方（不经脚本）不受影响；已在身上的效果不变，之后施放才照新值；表在第一次读时读一次；原有的 `PRC_PNP_RACIAL_SPEED`／`PRC_PNP_ARMOR_SPEED` 特例照旧（不必写进表）。 |

## 保留

别的分支已经在用、还没并进来的名字（2026-12-01），先占住免得撞名。并进来时移到上面对应的小节。

| 分支 | 名字 |
|---|---|
| zh-rel | `OW_BLINDSIGHT_30` `OW_DEVIL_FAVOR` `OW_FLATFOOTED` `OW_MED_COUNTERS` `OW_MED_COUNTERS_LEFT` `OW_MED_DONE` `OW_MED_LEFT` `OW_MED_META` `OW_MED_USES` `OW_SIGILS_OUT` `OW_TURN_BONUS` `OW_WORDS` `OW_WORD_ARMED` `OW_WORD_EMPTY` `OW_WORD_KEPT` `OW_WORD_LEVEL` `OW_WORD_META` `OW_WORD_REQ` `OW_WORD_SPENT_` `fork_devil` |
| zh-classes-systems2 | `OW_BURROW_HUNTS` `OW_ODOUR` `OW_TREMOR` `OW_CEILING` `OW_CLINGING` `OW_DRAGON_KIN` |
| zh-classes-kensai | `OpenWinter.KensaiQuote` `OpenWinter.KensaiImbue` `OpenWinter.KensaiBaseSave` `OpenWinter.KensaiLawful` `OpenWinter.KensaiFlag` `fork_kensai` |
| zh-classes-occult | `OpenWinter.OccultBondQuote` `OpenWinter.OccultBond` `OpenWinter.OccultReady` `fork_sla` |
| zh-classes-martial2 | `OpenWinter.HunterLingering` |
| zh-classes-book | `OpenWinter.DimensionSpring` `OW_CEREBRAL_OPEN` `OW_MASTER_SKILL_` `OW_STAND_TOUGH` |
| zh-classes-loremaster | `fork_extrafeat` `fork_featbonus` `fork_skillfeat` `fork_slotfeat` |
| zh-newsys-combat | `OpenWinter.CombatManeuver` `OpenWinter.GrappleState` `OpenWinter.GrapplePartner` `OW_ON_GRAPPLE_BEGIN` `OW_ON_GRAPPLE_END` `OW_ON_GRAPPLE_PIN` `OW_ON_GRAPPLE_ESCAPE` |
