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
| `OpenWinter.CombatManeuver` | 动作、攻击者、目标、加值、选项 | 0 旧引擎或经典规则（照旧走 PRC 老函式），1 成功，2 失败，−1 没有这个动作，−2 不是生物，−3 现在做不了，−4 没有这个选项（见下） |
| `OpenWinter.GrappleState` | 生物 | 0 擒抱不归引擎管（经典规则、`OW_PRC_MANEUVERS`、`fork_maneuver` 没有 Grapple 列），1 没在擒抱，2 擒抱中，3 压制着别人，4 被压制 |
| `OpenWinter.ProvokeAoO` | 生物 | 打借机的数量（0 没人或旧引擎），−1 经典规则，−2 不是生物（见下） |
| `OpenWinter.FeatLevel` | 生物、专长 | `fork_featlevel` 算给这个专长的职业等级合计（见下） |
| `OpenWinter.SkillRankFor` | 生物、技能、用途 | 为这个用途做检定时的技能级数（见下「技能检定的用途」），−1 不能用这个技能 |
| `OpenWinter.Bury` | 生物、种类、磅数 | 把生物埋进雪（0）或碎石（1）下（见下「埋住」），1 成功，0 不能埋 |
| `OpenWinter.DigOut` | 挖的人、被埋的、有没有工具 | 挖一分钟，回还压着的磅数，0 已挖出，−1 没被埋或挖不了 |
| `OpenWinter.Carry` | 带者、被带者、秒数（0＝直到放下） | 把生物卷起带着走（见下「卷起带走」），1 成功，0 不能 |
| `OpenWinter.CarryDrop` | 被带者 | 把它放下（挣脱了），1 成功，0 没人带它 |
| `OpenWinter.Mount` | 骑手、坐骑 | 骑上坐骑（见下「坐骑」），1 骑上，0 经典规则，-1 不能，-2 坐骑不够大，-3 太远，-4 这区域不准骑，-5 脚本拦下 |
| `OpenWinter.Dismount` | 骑手 | 下坐骑，1 下了，0 本来没骑 |
| `OpenWinter.MountOf` | 骑手 | 它骑的生物，没有就 OBJECT_INVALID |
| `OpenWinter.RiderOf` | 坐骑 | 骑它的生物，没有就 OBJECT_INVALID |
| `OpenWinter.NegativeLevel` | 目标、等级数、强韧 DC、来源 | 给负向等级，24 游戏小时后每级强韧豁免，失败就永久失去一级（见下「负向等级 24 小时后的豁免」）；回给了几级，免疫或已死回 0 |
| `OpenWinter.Swallow` | 吞的生物、被吞的生物 | 立刻吞下（不检定，见下「吞噬」），1 成功，0 不能 |
| `OpenWinter.SwallowExpel` | 被吞的生物 | 放出来，1 成功，0 本来就不在肚里 |
| `OpenWinter.Encase` | 生物、硬度、壳的生命值、秒数（0＝直到打破） | 把生物包进壳里（见下「包进壳里」），1 成功，0 不能 |
| `OpenWinter.EncaseBreak` | 生物 | 把壳打开，1 成功，0 本来就没壳 |
| `OpenWinter.GrappleAction` | 抓的人、fork_grappleaction 的 Label | 对正抓着的人做一个特殊擒抱动作（先找压制住的那个）：1 做了，2 事件订阅者拦下，0 用的是旧引擎擒抱；负数做不到：−1 没有这列，−2 没在擒抱，−3 缺专长，−4 要先压制，−5 附着的肢体不够 |
| `OpenWinter.SuppressItem` | 物品、秒数 | 压制物品的所有属性这么久（0＝马上恢复），1 成功，0 不是物品 |
| `OpenWinter.Volley` | 射手、目标 1–4、箭数、1＝分开掷骰 | 多重射击（只在 PnP）：回命中的箭数；0 经典规则，−1 手上不是射击武器，−2 目标超过 30 尺，−3 没目标 |
| `OpenWinter.MoveAttack` | 攻击者、目标、先去的位置、之后去的位置（区域无效＝略过那段） | 跳跃攻击／游走射击（只在 PnP）：排进一个整轮动作，1 已排入，0 经典规则，−1 没目标，−2 不能攻击 |
| `OpenWinter.ThrowMelee` | 投掷者、目标 | 把主手的近战武器丢出去（只在 PnP）：1 命中，2 没中，0 经典规则，−1 手上不是近战武器，−2 超过 50 尺，−3 没目标 |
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

`Rule` 的名称：Classic（经典规则，看模块变量）；Rules30（PnP 侧用 3.0 版，经典规则下永远 0）；其余是玩家选项，目前整个程序共用一份：TurnActions、ArmorBonus、PowerAttack、Expertise、CritNoStack、LooseManeuverRecovery；Familiars 是主人的 PnP 子规则「魔宠」（新魔宠用 3.5 的）。其他 PnP 子规则单独关掉的状态还没开放给脚本。 另外，PnP 子规则（PnpRule）的每个名字都能问（需求 173）：Tumble、Spellcraft、Vision、FiveFootStep、WaterDependency、Languages、Grapple、Metamagic、RaceSpeed、ClassSpeed、ArmourSpeed、DomainSlot、Conversion、AdamantineFists、Swimming、Familiars、RestHours、CampaignTime——回这一项现在算不算（经典规则下永远 0；OW_PNP_OFF 关掉的回 0）。以后 PnpRule 新增的名字（例如位面线的 PlaneTraits）自动能问，不用再改这里；引擎还没有那个名字时 OW_Rule(名字, 默认) 回默认值。Familiars 这个名字沿用原来的回答（新魔宠用不用 PnP 表）。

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

### 倒地与起身

桌面规则（PHB p.142、p.154、p.311）：倒地＝身上有击倒效果的期间。最后一个击倒效果结束时生物起身：花一个移动动作（记进本轮的动作经济），威胁它的敌人各打一次借机。生物变量 OW_STANDUP_COST 改花费、OW_STANDUP_NO_AOO 免借机。倒地时自己的近战攻击 −4，近战打它的 +4、远程打它的 −4；OW_PRONE_NO_PENALTY 免掉前两项。冲锋原本不能穿过困难地形（地形区域）与任何站着的生物，OW_CHARGE_THROUGH 可放行。经典规则照原版（倒地只有原版的 +4／−4，没有起身动作）。C#：`ForkProne`。

攀爬、平衡检定：引擎没有这两项技能，也还没有攀爬／平衡的检定流程；要做时用下面的「用途」接口让效果只加在这类检定上。

### 技能检定的用途

技能加减效果（EffectSkillIncrease／EffectSkillDecrease，含全部技能）用 TagEffect 标成 OW_VS:用途 后，平常的技能级数（GetSkillRank、引擎的一般检定）不算它；只有呼叫端带同一个用途时才算。`ow_inc` 的 OW_SkillRankFor(生物, 技能, 用途) 取这种级数；旧引擎回 0，脚本要改用 GetSkillRank。引擎目前带用途的地方：佯攻用「sense_motive」（佯攻者的唬骗、被佯攻者那边的察言观色都算标了这个用途的效果；察言观色那边看 skills.2da 标签 SenseMotive 那列（编号 206），没有那列就看全部技能或 OW_SENSE_MOTIVE_SKILL 指的那列）。例：思维隐匿＝唬骗 +10 标 OW_VS:sense_motive；分神术的察言观色 −4＝全部技能 −4 标 OW_VS:sense_motive。C#：`CreatureRules.SkillRank(w, c, skill, purpose)`、`CreatureRules.PurposeSkillBonus`。

### 困惑

桌面规则（PHB p.212）：困惑的生物（玩家也一样）每次心跳（约一轮）由引擎掷 d%，不跑 statescripts.2da 的脚本：01–10 攻击让它困惑的人（效果的创造者），11–20 照常行动（引擎不插手），21–50 胡言乱语（清掉动作、什么都不做），51–70 跑离让它困惑的人，71–100 攻击最近的生物。创造者不在同区域或已死时，01–10 与 51–70 改成攻击最近的生物。掷出的数留在 OW_CONFUSION_ROLL。没做的：被攻击时自动回打攻击者。经典规则照原版脚本（NW_G0_confuse）。C#：`ForkConfusion`。

### 埋住

桌面规则（SRD 雪崩、塌方；《霜烬》冰山术）：ow_inc 的 OW_Bury(生物, 种类, 磅数) 把生物埋住，它不能移动；每分钟（十轮）受 1d6 非致命伤害，昏迷后每分钟做 DC 15 体质检定，失败受 1d6 致命伤害；醒着时每分钟自动试一次 DC 25 力量检定爬出来。别人用 OW_DigOut(挖的人, 被埋的, 有没有工具) 挖：每次算挖一分钟，徒手清掉挖的人重载量（encumbrance.2da 的 Heavy，按力量）的五倍，有工具加倍，压着的磅数归零就放出来；时间由呼叫的脚本自己排。死亡、离开区域时解除。同一生物再埋一次取较重的磅数。经典规则：倒地一轮、减速一分钟，不算磅数。C#：`ForkBury`。

### 卷起带走

旋风、漩涡这类（MM 3.5 气元素、水元素）：ow_inc 的 OW_Carry(带者, 被带者, 秒数) 让被带者每帧都待在带者身旁（几个就围一圈），自己不能移动，但照样能被攻击。带者每轮为每个被带者跑一次 OW_CARRY_SCRIPT（伤害、反射豁免挣脱都写在脚本里，挣脱就调 OW_CarryDrop）。带者死亡、换区域、时间到、定身效果被拿掉时放下；被带者不能再带别人。存档不保留：读档后各自站在原地。两种规则都一样。C#：`ForkCarrySystem`（`Carry`、`Drop`、`CarrierOf`、`CarriedBy`）。

### 气势凶猛这类自动发动

桌面规则（MM p.309「气势凶猛」：龙攻击、冲锋或从敌人头上飞过时自动生效）：fork_onattack.2da 的列，或生物自己的本地字符串 OW_ONATTACK_SCRIPT（配 OW_ONATTACK_WHEN 位元，0＝全部；OW_ONATTACK_COOLDOWN 秒，0＝一轮），在它对敌人挥出每一击（含借机攻击）、开始冲锋、或飞行高度 1 米以上时身体正下方有敌人（每半秒查一次）时，以它为 OBJECT_SELF 跑脚本。同一列冷却内不再发动（默认一轮一次，三种情况共用）。脚本跑的时候它的本地物件 OW_ONATTACK_TARGET＝那个敌人，本地整数 OW_ONATTACK_EVENT＝1 攻击／2 冲锋／4 飞越。范围、意志豁免、24 小时免疫、对同类无效都由脚本自己做。经典规则不自动发动（照旧主动使用）。C#：`ForkOnAttackSystem`（`Trigger`）。

### 坐骑

坐骑是独立的生物（第一阶段：只做规则，外观先不变）。桌面规则（PHB p.80「骑术」、p.157「骑乘战斗」）：ow_inc 的 OW_Mount(骑手, 坐骑) 让骑手骑上体型至少大一级、就在身旁（5 尺内）的生物，花一个移动动作。骑着时坐骑每帧都站在骑手脚下、朝同一方向，过区域转换也跟着走；骑手的陆地速度换成坐骑的。坐骑保有自己的生命值、攻击和回合。OW_Dismount 下来时骑手站到坐骑旁边；骑手或坐骑死亡、被摧毁也会下来。两边用本地字符串 OW_MOUNT／OW_RIDER 记着对方的 UUID，存档读档后照样骑着。事件 OW_ON_MOUNT_BEFORE（可拦）／_AFTER、OW_ON_DISMOUNT_BEFORE／_AFTER，都带 MOUNT；下马的 REASON：0 脚本、1 有人死了、2 被摧毁或不见了。区域本地整数 OW_NO_MOUNTING＝1 时不准骑（室内、洞穴）。经典规则（x3_inc_horse）这一阶段先回 0。C#：`ForkMountSystem`（`Mount`、`Dismount`、`MountOf`、`RiderOf`）。

### 一次性斩击

异能、法术给的一次斩击（《Complete Psionic》位面化身、至高荣耀；编号 211）：攻击者的本地整数 OW_SMITE_ONCE＝加的伤害，OW_SMITE_ALIGN＝对哪种阵营（ALIGNMENT_GOOD 4、ALIGNMENT_EVIL 5、ALIGNMENT_LAWFUL 2、ALIGNMENT_CHAOTIC 3、ALIGNMENT_NEUTRAL 1；0＝不限）。它的下一击（近战、远程都算）就用掉，中不中都一样；对象阵营不对也白白用掉（PHB p.44 斩击的规矩）。打中阵营相符的对象时，伤害加进武器那种伤害，重击照倍数乘，战斗讯息多一条「Smite」。只在桌面规则；经典规则不加也不清。异能结束时脚本自己删这两个变量。C#：`CombatSystem.SmiteOnceLocal`、`CombatSystem.OfAlignment`。

### 被攻击前的守护

桌面规则下，攻击骰之前先看目标身上的守护（编号 213）：
- 目标本地整数 OW_WARD_SUMMONED＝阵营（ALIGNMENT_EVIL 5 等）：那种阵营的召唤生物碰不到它，用天生武器或空手的近战攻击直接失败（PHB p.266 防护邪恶第三项）。拿武器、远程攻击不受影响。
- 目标本地整数 OW_WARD_NAUSEA_DC＞0：阵营符合 OW_WARD_NAUSEA_ALIGN（0＝邪恶）的攻击者先做强韧豁免，失败就反胃 1d4 轮，这一击也落空（《Complete Psionic》至高荣耀）。反胃是带标签 OW_NAUSEATED 的 EFFECT_TYPE_DAZED；反胃期间不再重复豁免。
- 事件 OW_ON_ATTACKED_BEFORE／_AFTER：OBJECT_SELF＝被攻击的目标，带 ATTACKER；在 _BEFORE 用 `SkipEvent` 就让这一击失败。

被挡下的攻击战斗讯息是「Warded」或「Nauseated」。给守护的脚本自己设、到期自己删这些变量。经典规则都不管。C#：`CombatSystem.Warded`（私有，在 `Resolve` 里）。

### 负向等级 24 小时后的豁免

ow_inc 的 OW_NegativeLevel(目标, 等级数, 强韧 DC, 来源)（编号 216；DMG p.293「能量吸取与负向等级」，XPH p.167 碎魂）给目标超自然的 EFFECT_TYPE_NEGATIVELEVEL，标签 `OW_NEGLEVEL:<到期游戏小时>:<DC>`，存档读档都留着。24 个游戏小时后（每 3 秒查一次，休息跳时间也算），每一级各做一次强韧豁免：负向等级都会消失，每失败一次就永久失去一级。有经验值和升级纪录的角色：经验值降到下一级的中间（掉下的那一级照常降级）；没有升级纪录的生物：最后一个职业降一级，减掉一个生命骰份量的生命值。只有 1 级、降不了的，那一级留成永久负向等级（不带标签）。DC 0＝时间到就消失，不用豁免。到期前被复原术移除就全没了。负向等级达到总等级时照旧死亡。两种规则都有。回实际给了几级（免疫、已死回 0）。C#：`ForkNegativeLevelSystem`（`Give`、`Pending`、`SaveDue`）。


### 借机攻击只打一个对象

生物的本地物件 OW_AOO_ONLY 设了，它就只对那个生物作借机攻击，别人引发的一律不打（编号 220；《Complete Psionic》粉碎心智：只对正在攻击的生物作借机攻击）。没设或设成无效物件＝照常。在 NWNX_ON_COMBAT_ATTACK_OF_OPPORTUNITY 事件之前判断，所以被挡下的不跑事件。两种规则都有。脚本负责设定和删除（例如每轮改成它正在攻击的对象）。C#：`CombatSystem.AooOnlyLocal`。

### 不能攻击但能防卫（平和）

身上有标签 OW_PACIFIED 的效果期间（ow_inc 的 OW_EffectPacified() 给的，或任何用 TagEffect 打上这个标签的效果；编号 221，《Complete Psionic》消除敌意）：不能攻击、不能施放敌对的法术、异能或能力（spells.2da HostileSetting＝1，讯息「You cannot do that while pacified.」）；照常移动、防卫，保有敏捷对 AC 的加值。期间恐惧与困惑被压住：那些效果还在身上（平和结束后照常生效），但不会逃跑、不掷困惑表、不跑 statescripts，恐惧的豁免 -2 也不算。士气加值**没有压制**（引擎不知道效果的加值类型），要压的话脚本自己处理。受到伤害、专注结束时由脚本移除。两种规则都有。C#：`ForkPacified`（`Tag`、`Is`）。

### 猛扑：冲锋结尾全回合攻击

桌面规则的冲锋（fork_maneuver 的 Charge）结尾：生物的本地整数 OW_POUNCE_ROUND≠0（只管这一次冲锋）或 OW_POUNCE≠0（怪物的猛扑，每次冲锋都算），就改成全回合攻击：这一轮计划的每一下近战攻击（照迭代减值、副手照算，远程的跳过）都 +2，目标倒下就停（编号 223；MM p.313 猛扑，XPH 狮之冲锋）。OW_POUNCE_DMG＝这次冲锋每一下攻击的伤害环境加值（重击照倍数乘；没有猛扑时加在那一下冲锋攻击上）。冲锋结束就清掉 OW_POUNCE_ROUND 和 OW_POUNCE_DMG，有没有打中都一样；OW_POUNCE 不清。C#：`CombatSystem.PounceRoundLocal`、`PounceLocal`、`PounceDamageLocal`、`ChargeAttack`（回实际攻击几下）、`AttackContext.ExtraDamage`（每次伤害骰另加的伤害）。

### 生物武器栏的天生武器：主要、次要、一件打几次

生物武器栏（左右爪、啮咬）里的生物武器，只要有一件带物品本地整数 OW_NATURAL_SECONDARY 或 OW_NATURAL_COUNT，桌面规则下整轮就照 3.5 天生武器打（编号 230；MM p.312 天生武器）：每件打 OW_NATURAL_COUNT 下（不设＝1，0＝不打；一件物品当三只爪就设 3），跟基本攻击加值无关、没有迭代减值；主要的先打、用全攻击加值，OW_NATURAL_SECONDARY＝1 的是次要攻击：−5、只加一半力量（OW_NATURAL_STR 另有设定就照那个）。生物本地整数 OW_MULTIATTACK≠0（多重攻击专长，MM p.304）：次要天生攻击改 −2，fork_natural 的次要攻击也一样。加速多一下用第一件；减速、只能做一个动作时只打第一下。都没设就照旧（一件一下、照基本攻击的迭代轮流）；经典规则照旧。C#：`NaturalWeapons.SecondaryLocal`、`CountLocal`、`MultiattackLocal`、`Slots`、`SecondaryOf`。

### 吞噬

生物本地整数 OW_SWALLOW＝n（≥1）：能吞比自己小 n 级以上、被它擒住的生物（编号 231；MM p.313 吞噬、p.211 紫虫）。桌面规则的擒抱里，它主动抓住对方、这轮第一个选择是自动时，先做一次擒抱检定去吞，赢了就吞下、输了这轮就没了；脚本可以用 OW_Swallow(吞的, 被吞的) 直接吞（不检定）、OW_SwallowExpel(被吞的) 放出来。被吞的生物（本地物件 OW_SWALLOWED_BY＝吞它的生物，引擎设、引擎清）：
- 离开所有擒抱，一直跟着吞它的生物的位置；
- 每轮受 OW_SWALLOW_DAMAGE（钝击）加 OW_SWALLOW_DAMAGE2（类型 OW_SWALLOW_TYPE2，不设＝强酸）的伤害，都是骰子字串，如 2d8+12；
- 外面打不到它，它也只能近战打吞它的生物（远程不行），打的 AC 是 OW_SWALLOW_AC（不设＝10）；用轻型的挥砍或穿刺武器（天生武器也算）打中的伤害累计起来（被吞者本地整数 OW_SWALLOW_CUT_DONE），到 OW_SWALLOW_CUT（不设＝吞的生物最大生命值的十分之一）就割开肚子出来（回馈「Cut Free」）；洞会合上，下一个从 0 算起；
- 施法照常（被吞要不要专注检定由模组决定）。
肚子能装 OW_SWALLOW_HOLD 个中型（四个小型当一个中型，一个大型当四个中型；不设＝比自己小一级的两个）。吞的生物死了或不见了，里面的全吐出来；读档后找不到吞它的生物也放出来。打不到时回馈「Swallowed」。两种规则都一样。C#：`CombatSystem.Swallow`、`SwallowRefusal`、`SwallowedBy`、`Swallowed`、`Expel`、`ForkSwallowSystem`。

### 包进壳里

星质茧（XPH p.94）这类：ow_inc 的 OW_Encase(生物, 硬度, 生命值, 秒数) 把生物包进壳里。壳在的时候，打这个生物的所有伤害（武器、法术、脚本的 ApplyEffect 伤害都算）都打在壳上：每次先减硬度，剩下的扣壳的生命值，扣到 0 壳就破、生物出来，那一下多出来的伤害不算。里面的生物不能移动，只能做纯精神的动作：灵能异能、类法术能力、没有语言和姿势成分的法术（无声法术＋静止法术可以），不能用物品；不行时玩家收到「你被包在茧里，做不到这件事。」。没做的：伤害以外的效果（定身、状态）照样落在生物身上；攻击掷骰仍对生物的 AC。两种规则都一样。C#：`ForkEncase`。

### 特殊擒抱动作

夺心魔吸脑（MM p.187）这类只在擒抱里才能做的动作：模组在 fork_grappleaction.2da 列出来，脚本（AI、玩家的选单）用 ow_inc 的 OW_GrappleAction(抓的人, Label) 叫。引擎检查：在擒抱里、专长、要不要先压制、附着的肢体数（OW_GRAPPLE_LIMBS，几根触手黏上由生物自己的脚本记），然后发 OW_ON_GRAPPLE_ACTION_BEFORE 事件（订阅者可拦：心灵屏障之类），记下花掉的动作，跑那一列的脚本（伤害、死亡由脚本自己做），最后发 _AFTER。经典规则没有桌面擒抱，回 0。C#：`CombatSystem.GrappleAction`。

### 压制物品属性

解除魔法、解除灵能对物品（PHB p.223、XPH p.92：1d4 轮）：ow_inc 的 OW_SuppressItem(物品, 秒数)。期间这件物品的属性全部不算：穿戴者的加值、免疫、武器的强化、命中效果、伤害属性、护甲的命中施法都停；时间到自动恢复，存档保留。0 秒＝马上恢复；重复压制取较长的。没做的：物品价值、鉴定显示仍照原属性；脱下再穿上到下一次检查（最多一秒）之间属性会短暂生效。两种规则都一样。C#：`ForkItemSuppression`。

### 多重射击

多重射击（PHB p.97）：ow_inc 的 OW_Volley(射手, 目标1, 箭数, 分开, 目标2–4)。一个标准动作射 2 支箭（基本攻击 +11 三支、+16 四支，箭数超过就压到上限），目标都要在 30 尺内；一次攻击检定 −4，每多一支再 −2；精准伤害（偷袭、死亡攻击）和重击只算第一支。分开＝强化多重射击（XPH p.47）：箭轮流射给各目标，每支自己掷骰、都算精准伤害。每支箭照样耗弹药。谁能用（专长、fork_maneuver）由叫的脚本决定，引擎只照上面算。经典规则不发这些专长，回 0。C#：`CombatSystem.Volley`。

### 跳跃攻击与游走射击

跳跃攻击、游走射击（PHB p.100）：ow_inc 的 OW_MoveAttack(攻击者, 目标, 先去的位置, 之后去的位置)，不要的那段给 GetLocation(OBJECT_INVALID)。排进一个整轮动作：先走到第一个位置，近战武器再走到目标身边，打一下（这一轮的其他攻击作废），再走到第二个位置；全程不超过速度，走满就停在原地。近战时，打完离开目标触及范围不引它的借机攻击（OW_SPRING_FROM）；射击武器只是让「移动—射击—移动」合法，离开别人的触及照样引借机。谁能用由叫的脚本决定。经典规则的跳跃攻击仍是原本的专长，回 0。C#：`CombatSystem.MoveAttack`、`ForkMoveAttackAction`。

### 被破坏物品的残骸

破坏武器（PHB p.158）把物品打到 0 生命值时原本直接消失。物品设了 OW_KEEP_REMAINS＝1 就留下残骸（完美战力 p.50：剑圣的独门兵器可以从残骸修复、重新浸透不用再付经验）：同一件物品、属性与 UUID 都在，标 OW_ITEM_RUINED＝1，从身上卸下、不能装备；用原本的修理（工艺检定、价格五分之一）修好后恢复。每次破坏前先跑模组字串 OW_ON_ITEM_DESTROYED 指的脚本（OBJECT_SELF＝物品），职业脚本可以在这里记下要接回的力量。一叠里的一件照旧只少一件。经典规则没有破坏武器，不受影响。C#：`ForkSunder.Damage`、`ForkSunder.Ruined`。

### 虚体、幽冥、投掷与返回

虚体生物（MM p.310）：生物整数 OW_INCORPOREAL＝1，或外观表 `appearance` 的 ForkIncorporeal 栏＝1。不是虚体的攻击者用武器打它：非魔法武器（没有强化加值；射击时弓或箭有强化都算魔法）直接穿过，魔法武器一半机会落空（命中后掷 d100，50 以下算穿过）；幽冥武器（物品整数 OW_GHOST_TOUCH＝1）照常命中。虚体打虚体照常。没做的：法术与其他伤害来源的 50%、虚体无视护甲与天生护甲、穿墙。

投掷近战武器（PHB p.113 临时武器）：ow_inc 的 OW_ThrowMelee(投掷者, 目标)，一个标准动作，射程增量 10 尺、最远五个，−4；武器有投掷能力（OW_THROWING＝1，DMG p.226）就不扣。用敏捷算攻击、力量算伤害，照一般投掷。丢出去的武器落在目标脚边，有返回能力（OW_RETURNING＝1）就回到手上。返回的一般投掷武器（匕首、飞斧）也不会用掉；简化处理：直接留在手上，没照书上「下一轮开始前才回来」。

跳舞（DMG p.225，脱手自己攻击 4 轮）还没做。以上只在 PnP；经典规则原版没有这些，不受影响。C#：`ForkIncorporeal`、`CombatSystem.ThrowMelee`、`CombatSystem.Returns`。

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
| `OW_SENSE_MOTIVE` | 整数：察言观色加减值。被佯攻者掷 d20＋基本攻击加值＋察言观色＋这个值。察言观色＝skills.2da 标签 `SenseMotive` 那列的技能级数（含感知、技能效果；桌面规则，编号 206）；模块没有那列：感知调整值＋模块整数 `OW_SENSE_MOTIVE_SKILL` 指的列的级数（有设才算） |
| `OW_VS` | 效果标签前缀：技能加减效果的标签写成 OW_VS:用途（多个用逗号隔开，不分大小写）时，平常的技能级数不算它，只有带同一用途的检定才算（见下「技能检定的用途」） |
| `OW_STANDUP_COST` | 生物整数：PnP 下倒地后起身花的动作，用 TurnEconomy 的编号（0 或没设＝移动动作，5＝自由动作，3＝迅捷） |
| `OW_STANDUP_NO_AOO` | 生物整数：1＝PnP 下起身不引发借机攻击（速起之类） |
| `OW_PRONE_NO_PENALTY` | 生物整数：1＝PnP 下倒地不受罚：自己的近战攻击不 −4，近战打它的也不 +4（远程打它的 −4 照算） |
| `OW_CHARGE_THROUGH` | 生物整数，可相加：1＝PnP 下冲锋可穿过困难地形，2＝冲锋可穿过盟友 |
| `OW_CONFUSION_ROLL` | 生物整数：PnP 下困惑的生物最近一次掷的 d%（1–100），给脚本看（见下「困惑」） |
| `OW_NO_DEX_AC` | 效果标签：效果在身上期间，生物对所有人失去敏捷对 AC 的加值（雪盲、目盲之类）；直觉闪避也保不住。两种规则都算。引擎代码可往 `ForkDeniedDex.Hooks` 加自己的判断（例如按自己的标签） |
| `OW_BURIED` | 效果标签：PnP 下把被埋的生物定在原地的效果；经典下是倒地与减速的效果（见下「埋住」） |
| `OW_BURIED_KIND` | 生物整数：埋住它的东西，0 雪、1 碎石（其他数字由呼叫者自定） |
| `OW_BURIED_LEFT` | 生物整数：还压在它身上的磅数，0 或没有＝没被埋 |
| `OW_CARRIED_BY` | 效果标签：被带者身上定住它的效果（每轮续一次，读档后自然消失；拿掉它就等于放下） |
| `OW_CARRIER` | 生物物件：被带者的带者 |
| `OW_MOUNT` | 生物字符串：它骑着的坐骑的 UUID（引擎写，别自己改） |
| `OW_RIDER` | 生物字符串：骑着它的骑手的 UUID（引擎写，别自己改） |
| `OW_NO_MOUNTING` | 区域整数 1：这里不准骑坐骑 |
| `OW_CARRY_SCRIPT` | 生物字符串：带者每轮为它带着的每个生物跑一次的脚本（OBJECT_SELF＝带者） |
| `OW_CARRYING` | 生物物件：上面那个脚本跑的时候，带者身上记着这次轮到的被带者 |
| `OW_ENCASED` | 效果标签：把被包住的生物定在壳里的效果（时间到就消失，壳也跟着没了） |
| `OW_ENCASE_HP` | 生物整数：壳剩下的生命值 |
| `OW_ENCASE_HARDNESS` | 生物整数：壳的硬度 |
| `OW_GRAPPLE_ACTION_HELD` | 特殊擒抱动作的脚本跑的时候，抓的人身上的本地物件：被抓的那个 |
| `OW_GRAPPLE_LIMBS` | 生物整数：现在附着在对手身上的肢体数（夺心魔的触手），生物自己的脚本记，fork_grappleaction 的 Limbs 看它 |
| `OW_SENSE_MOTIVE_SKILL` | **模块**整数：哪一列 skills.2da 当察言观色（感知调整值＋它的级数）；有设就盖过标签 `SenseMotive` 那列，给旧模块用 |
| `OW_MINDLESS` | 整数：1＝无智力（不能被佯攻） |
| `OW_NEXT_ATTACK` | **效果标签**（`TagEffect`）：`EffectAttackIncrease`／`EffectDamageIncrease` 只给下一次攻击（攻击骰与那一击的伤害），那一击打完（中或不中）就移除；两种规则都有。标成 `OW_NEXT_ATTACK:`＋`ObjectToString(目标)` 时只对那个目标算、也只有打它才用掉（破邪、威力打击） |
| `OW_ONHURT_SCRIPT` | 字符串：这个生物被攻击打出伤害时跑这个脚本。OBJECT_SELF＝受伤者，`GetLastDamager()`＝攻击者。照专长挂的用 `fork_onhurt` |
| `OW_HIT_DAMAGE` `OW_HIT_RANGED` `OW_HIT_CRITICAL` | 上面两种脚本跑的时候，OBJECT_SELF 身上的这一击资料：伤害总量、1＝远程、1＝重击。跑完就清掉 |
| `OW_SHOT_RULES_OFF` | 模块：1＝不算「射进近战 −4」与掩蔽（射程增量照旧） |
| `OW_SHOT_RANGE` | 射手、武器或弹药：射程增量的百分比（200＝距离武器；跟专长的倍数相加：1.5 倍加 2 倍＝2.5 倍） |
| `OW_SHOT_NO_MELEE` `OW_SHOT_NO_COVER` `OW_SHOT_NO_CONCEAL` | 射手、武器或弹药：1＝射进近战不 −4／无视掩蔽（完全掩蔽除外）／无视未达完全的隐蔽 |
| `OW_SHOT_PHASE` | 射手、武器或弹药：1＝相位射击（魂之弓相位箭，CPsi p.37），墙和门不算掩蔽（连完全掩蔽也穿过）；挡在中间的生物照样给软掩蔽。引擎的远程攻击本来就不看视线，所以这只改掩蔽；法术墙（区域效果）目前也不挡一般射击 |
| `OW_SUPPRESSED_UNTIL` | 物品整数：属性被压制到哪个游戏时间（秒）；引擎自己设、到时自己清，存档保留 |
| `OW_SPRING_FROM` | 生物物件：跳跃攻击后移开时，被打的那个；它不对这个生物做借机攻击。引擎在动作中设、结束清 |
| `OW_KEEP_REMAINS` | 物品整数：1＝被破坏（物品生命值归零）时不消失，变成残骸（OW_ITEM_RUINED）。模组或职业脚本自己设（剑圣的独门兵器） |
| `OW_ITEM_RUINED` | 物品整数：引擎设，1＝已成残骸：卸下、不能装备；属性与 UUID 原样留着。照原本的修理流程修好就清掉；脚本删掉这个变数也算修好 |
| `OW_ON_ITEM_DESTROYED` | 模组字串：武器或盾牌被破坏时跑的脚本（OBJECT_SELF＝那件物品），在它消失或变成残骸之前；脚本可以自己处理（例如自己 DestroyObject 或设 OW_KEEP_REMAINS） |
| `OW_INCORPOREAL` | 生物整数：1＝虚体（MM p.310），−1＝一律不是（不管外观表）。没设就看 `appearance` 的 ForkIncorporeal 栏 |
| `OW_GHOST_TOUCH` | 物品整数：1＝幽冥武器（DMG p.225），打虚体照常命中；射击时弓或箭有都算 |
| `OW_THROWING` | 物品整数：1＝投掷能力（DMG p.226），近战武器丢出去不受 −4 |
| `OW_RETURNING` | 物品整数：1＝返回能力（DMG p.226），丢出去会回到手上；一般投掷武器（匕首、飞斧）也不会用掉 |
| `OW_ONATTACK_SCRIPT` | 生物字符串：攻击、冲锋、飞越敌人时自动跑的脚本（见「气势凶猛这类自动发动」） |
| `OW_ONATTACK_WHEN` | 生物整数：OW_ONATTACK_SCRIPT 在哪些情况跑，位元 1 攻击、2 冲锋、4 飞越；0＝全部 |
| `OW_ONATTACK_COOLDOWN` | 生物整数：OW_ONATTACK_SCRIPT 的冷却秒数；0＝一轮 |
| `OW_ONATTACK_TARGET` | 生物物件：自动发动的脚本跑的时候，触发它的那个敌人（引擎设、跑完就清） |
| `OW_ONATTACK_EVENT` | 生物整数：自动发动的脚本跑的时候是哪种情况，1 攻击、2 冲锋、4 飞越（引擎设、跑完就清） |
| `OW_ON_MOUNT` | **事件**（不是变量）：`OW_ON_MOUNT_BEFORE` 在骑上之前（OBJECT_SELF＝骑手，MOUNT），`SkipEvent` 就不骑（回 -5）；`OW_ON_MOUNT_AFTER` 在骑上之后 |
| `OW_ON_DISMOUNT` | **事件**（不是变量）：`OW_ON_DISMOUNT_BEFORE`／`_AFTER` 在下坐骑之后（MOUNT、REASON：0 脚本、1 死亡、2 被摧毁或不见） |
| `OW_SMITE_ONCE` | 生物整数：下一击一次性斩击加的伤害（编号 211，见「一次性斩击」）；打完就清 |
| `OW_SMITE_ALIGN` | 生物整数：一次性斩击对哪种阵营（ALIGNMENT_*；0＝不限） |
| `OW_WARD_SUMMONED` | 生物整数：这个阵营（ALIGNMENT_*）的召唤生物用天生武器碰不到它（防护邪恶第三项，编号 213，见「被攻击前的守护」）；0＝没有 |
| `OW_WARD_NAUSEA_DC` | 生物整数：攻击它的某阵营生物要过的强韧 DC，失败反胃 1d4 轮（至高荣耀）；0＝没有 |
| `OW_WARD_NAUSEA_ALIGN` | 生物整数：哪种阵营的攻击者要做反胃豁免（ALIGNMENT_*；0＝邪恶） |
| `OW_NAUSEATED` | **效果标签**：守护给的反胃（EFFECT_TYPE_DAZED）；带着它就不再做反胃豁免 |
| `OW_ON_ATTACKED` | **事件**（不是变量）：`OW_ON_ATTACKED_BEFORE` 在桌面规则下攻击骰之前（OBJECT_SELF＝被攻击的目标，ATTACKER），`SkipEvent` 就让这一击失败；`OW_ON_ATTACKED_AFTER` 随后 |
| `OW_NEGLEVEL` | **效果标签**：`OW_NEGLEVEL:<到期游戏小时>:<DC>`，OW_NegativeLevel 给的负向等级，24 游戏小时后豁免（编号 216，见「负向等级 24 小时后的豁免」） |
| `OW_AOO_ONLY` | 生物物件：只对这个生物作借机攻击；没设＝照常（编号 220，见「借机攻击只打一个对象」） |
| `OW_PACIFIED` | **效果标签**：平和，不能攻击、不能施放敌对法术，可移动防卫，压住恐惧与困惑（编号 221，见「不能攻击但能防卫（平和）」） |
| `OW_POUNCE_ROUND` | 生物整数：下一次冲锋结尾全回合攻击，冲锋后清掉（编号 223，见「猛扑：冲锋结尾全回合攻击」） |
| `OW_POUNCE` | 生物整数：每次冲锋结尾都全回合攻击（怪物的猛扑），不会清 |
| `OW_POUNCE_DMG` | 生物整数：下一次冲锋每一下攻击的伤害环境加值，冲锋后清掉 |
| `OW_NATURAL_SECONDARY` | 生物武器栏物品整数：1＝次要天生攻击（−5、一半力量）（编号 230，见「生物武器栏的天生武器：主要、次要、一件打几次」） |
| `OW_NATURAL_COUNT` | 生物武器栏物品整数：每轮打几下（不设＝1，0＝不打） |
| `OW_MULTIATTACK` | 生物整数：多重攻击，次要天生攻击 −2 |
| `OW_SWALLOW` | 生物整数：能吞小几级以上的生物（编号 231，见「吞噬」） |
| `OW_SWALLOW_DAMAGE` | 生物字串：肚里每轮的钝击伤害骰，如 2d8+12 |
| `OW_SWALLOW_DAMAGE2` | 生物字串：肚里每轮的第二种伤害骰，如 8d6 |
| `OW_SWALLOW_TYPE2` | 生物整数：第二种伤害的类型（不设＝强酸） |
| `OW_SWALLOW_AC` | 生物整数：从肚里打它的 AC（不设＝10） |
| `OW_SWALLOW_CUT` | 生物整数：割开肚子要累计的伤害（不设＝最大生命值的十分之一） |
| `OW_SWALLOW_HOLD` | 生物整数：肚里装几个中型生物 |
| `OW_SWALLOWED_BY` | 生物物件（引擎设）：吞它的生物 |
| `OW_SWALLOW_CUT_DONE` | 生物整数（引擎设）：已经割了多少 |
| `OW_ON_GRAPPLE_BEGIN` | **事件**（不是变量）：`OW_ON_GRAPPLE_BEGIN_BEFORE` 在擒抱检定赢了、真正抓住之前，`SkipEvent` 就不成立（当作检定失败）；`OW_ON_GRAPPLE_BEGIN_AFTER` 在抓住之后 |
| `OW_ON_GRAPPLE_ACTION` | **事件**（不是变量）：`OW_ON_GRAPPLE_ACTION_BEFORE` 在特殊擒抱动作之前（ACTION、HOLDER、HELD），`SkipEvent` 就不做（心灵屏障、混沌盾的意志豁免）；`OW_ON_GRAPPLE_ACTION_AFTER` 在脚本跑完之后 |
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
| `OW_PRCSWITCH_KEEP_` | 模块，前缀：后接 PRC 开关名，非 0＝这个开关照模块自己设的值，不照 `fork_prcsw_pnp` |
| `OW_PLANE` | 区域，字符串：所在位面名；没设＝`material`。脚本请用 `OW_AreaPlane` |
| `OW_HOME_PLANE` | 生物，字符串：母位面名；没设＝`material`。脚本请用 `OW_HomePlane`／`OW_MakeHomePlane` |
| `OW_UNTIL_REST_` | 前缀：这样命名的整数变量在休息时自动清掉 |
| `OW_JumpArcOff` | 模块：1＝跳跃用原版（只有脚本读，引擎不读） |

## 变量：内部

引擎自己记账，或给客户端、诊断用。

`OW_PNP_OFF`（模块：关掉的 PnP 子规则，World.PnpRules.cs） `OW_MANEUVERS_MOVED` `OW_DEATH_PANEL` `OW_DEATH_PANEL_HELP`
`OW_Barred1` `OW_Barred2` `OW_ENERGY_SWAP`（能量替换中造出的放置物，如守卫刻文：伤害类型与施法者） `OW_COOP_BY` `OW_COOP_META` `OW_COOP_UNTIL` `OW_TRIGGER_META`
`OW_DECIPHER_RANKS_` `OW_DISG_APP` `OW_DISG_BODY` `OW_DISG_CHECK` `OW_DISG_COLORS` `OW_DISG_GENDER` `OW_DISG_MODEL`
`OW_DISG_ON` `OW_DISG_PHENO` `OW_DISG_TAIL` `OW_DISG_WINGS` `OW_BURIED_AREA`（被埋时所在区域）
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
| `fork_weaponrange` | BaseItem Feet Increments OneHand SizeWeight | 远程武器的射程增量（尺）：每满一个增量攻击 -2，最远 Increments 个增量（空着＝10 个，投掷武器 5 个；PnP）；增量和最远距离都乘上远射、距离武器的倍数（编号 233，C# `ForkWeaponRange.MaxRange(w, 射手, 武器, 弹药, 投掷)`、`ForkShooting.RangeMultiplier`）；OneHand 1 = 单手射，另一只手可用，一手一把当轻型武器（两种规则都有）；SizeWeight 1 = 重量按持有者体型，小型减半、大型加倍（PnP）。没列的武器不变。专长与附魔对增量的倍数（远射、距离武器）不要另写，放 `fork_shooting` 或 `OW_SHOT_RANGE` |
| `fork_exotic` | BaseItem Light Double Reach Trip | 异种武器 |
| `fork_blade` | BaseItem | 匕首类武器 |
| `fork_natac` | Feat Bonus | 专长给的天生护甲 |
| `fork_resist` | Feat Class Type MinLevel Amount Companion | 专长给的能量抗力 |
| `fork_motion` | Label Model1 Model2 Model3 Model4 | **客户端读**。动作状态借哪个动作模型的片段：行号＝状态（1 飞行、2 游泳、3 攀爬、4 被擒抱），`Model1`–`Model4` 依次找，用第一个装了的（社区包只写名字，不随模块发）。没有这张表时：飞行找 `a_flying`（Project Q）再找 `wg_succubus2`（CEP），其余状态没有。有表就只照表 |
| `fork_party_save` | Feat Bonus | 全队对法术豁免 |
| `fork_knack` | Feat Class | 龙伙伴的法术天赋：看哪个职业的等级 |
| `fork_knacklist` | Color Spell | 各色龙会的奥术 |
| `fork_dragon` | Race HD Age 属性、Natural、DR、SR 等 | 真龙种族的年龄阶段 |
| `fork_language` | Name 等 | 语言 |
| `fork_psionics` | Class Book Powers Ability | 灵能职业 |
| `fork_powers` | Spell Script Augment | 有脚本的灵能 |
| `fork_natural` | Race Name BaseItem Count NumDice Die Secondary Armed | 种族的爪、啮咬等天生武器（PnP）；Armed＝手持武器时还能用几次；生物武器栏里的生物武器另见「生物武器栏的天生武器：主要、次要、一件打几次」 |
| `fork_race_pnp` | Race Feat Op | PnP 下种族专长增减 |
| `fork_race_uses` | Race Feat PerHD（选填 Uses） | PnP 下种族专长的每日次数：Uses 取代原次数，PerHD 随生命骰增加 |
| `fork_subtype` | Subtype Appearance | 元素子类 |
| `fork_terrain` | Tileset Terrain | 地砖集当作哪种地形 |
| `fork_itemhp` | BaseItem Hardness HP | 物品的硬度与生命值（击破） |
| `fork_maneuver` | Feat Spell Kind | 哪个专长、或选单专长的哪个选项（Spell）是哪个战斗动作（Kind 含 BullRush Overrun Charge ChargeBullRush ImprovedBullRush ImprovedOverrun ShieldBash ImprovedShieldBash；擒抱：Grapple ImprovedGrapple GrappleDamage GrappleAttack GrappleEscape GrapplePin GrappleBreakPin GrappleMove GrappleUseWeapon GrappleDraw GrappleRelease GrappleAuto；佯攻：Feint ImprovedFeint（PnP，经典没有）。**有 Grapple 这一列，PnP 下擒抱才由引擎接手；没有就照 PRC8**） |
| `fork_grapplemod` | Feat Race Class MinLevel PerLevel ArmorMax FoeSizeMin FoeSize Check Escape Resist HoldOnly | 擒抱检定的额外加值：Feat、Race、Class 有填的都要符合（至少填一个），Check 加在所有擒抱检定，Escape 只加在挣脱，Resist 只加在抵抗别人的检定。MinLevel＝该职业至少几级；PerLevel n＝这一列的数值乘以（职业等级 ÷ n）；ArmorMax 0＝要无甲、1＝最多轻甲（没填不限）；FoeSizeMin＝对手要比自己大几级以上；FoeSize＝对手体型至少是哪一级（4＝大型）；HoldOnly＝「只用一个肢体抓」的 −20 减轻多少（多重擒拿 10、强效多重擒拿 20）。同一专长可写多列（例：2 级 +1、4 级再 +1）。可没有这张表 |
| `fork_onattack` | Feat Race Script When Cooldown | 攻击、冲锋、飞过敌人头上时自动发动的能力（龙的气势凶猛，MM p.309；编号 207）：Feat／Race＝谁有（空＝不限）；Script＝跑在该生物身上；When＝位元 1 攻击、2 冲锋、4 飞过敌人头上（空＝三种都算）；Cooldown＝同一生物这一列再次发动前的秒数（空＝一轮）。见「气势凶猛这类自动发动」。可没有这张表 |
| `fork_grappleaction` | Label Name Feat Script NeedsPin Limbs Action | 模组列出的特殊擒抱动作（夺心魔的吸脑，MM p.187），脚本用 OW_GrappleAction(抓的人, Label) 叫：Name＝dialog.tlk 字串（给选单用）；Feat＝抓的人要有这个专长（没填谁都行）；Script＝跑在抓的人身上，被抓的在它的本地物件 OW_GRAPPLE_ACTION_HELD；NeedsPin 1＝要先压制住对方；Limbs＝抓的人的 OW_GRAPPLE_LIMBS 至少要这么多；Action＝花掉什么动作（TurnEconomy 编号，没填＝标准动作）。只在桌面擒抱有用。可没有这张表 |
| `fork_grab` | Feat Hit HoldOnly SmallerBy Bonus Constrict ConstrictStr | 精通擒拿（Improved Grab）与缠勒（Constrict）：有 Feat 的生物命中并造成伤害后免接触、免借机直接做擒抱检定。Hit＝哪些命中会触发，相加：1 天生武器、2 徒手、4 轻型武器、8 单手武器（没填＝1；蝎尾擒拿填 14）；HoldOnly 1＝只用那个肢体抓（检定 −20，自己不算被擒抱），2＝生物变量 `OW_GRAB_HOLD` 为 1 时才这样；SmallerBy＝目标至少要小几级（缺省 1；0＝同体型也行；−1＝照一般擒抱的上限，最多大一级）；Bonus＝检定加值；Constrict＝擒抱检定成功时的缠勒伤害骰（如 `2d6`）；ConstrictStr＝加几个「半份」力量调整（2＝1 倍、3＝1.5 倍）。可没有这张表，这时只认 `OW_GRAB` |
| `fork_weaponuse` | BaseItem Trip Disarm Drop TwoHand Bash BashLight | 武器可否绊摔、卸除加值、被反绊时可否丢下；TwoHand 1＝桌面规则下当双手武器（刺链）；Bash＝盾击的中型伤害骰（轻盾 3、重盾 4，没有这一栏的盾不能盾击），BashLight 1＝当轻武器。以下只在 PnP：ReachFeet＝长兵器在中型持有者手上的触及（10；鞭 15），持有者的天生触及照比例放大（大型持长柄刀 20 尺），打不到天生触及以内的敌人；Adjacent 1＝近身也能打（刺链、鞭）；NoThreat 1＝不威胁周围、不做借机攻击（鞭）；Provokes 1＝用它攻击像射击一样引发借机（鞭）；Reload 1＝装填是移动动作、2＝整轮动作（轻弩 1、重弩 2、手弩 1、连弩不填），装填引发借机，每轮最多射一发，整轮装填的隔轮才射；RapidReload 0＝快速装填专长对这把无效（没填＝有效，各便宜一级：移动→自由、整轮→移动） |
| `fork_onhurt` | Feat Script Melee | 有 Feat 的生物被攻击打出伤害（大于 0）时跑 Script：OBJECT_SELF＝受伤者，`GetLastDamager()`＝攻击者，`OW_HIT_DAMAGE` 等变量给这一击的资料。Melee 1＝只算近战。两种规则都有。可没有这张表 |
| `fork_shooting` | Feat Kind Value Thrown | 射击与投掷（只在 PnP）：有 Feat 的射手得到 Kind 的效果。`Range`＝射程增量的百分比，Value 给射的、Thrown 给投掷的（远射 150、200）；`NoMeleePenalty`＝射进近战不 −4（精准射击）；`NoCover`＝无视掩蔽、`NoConcealment`＝无视未达完全的隐蔽（精通精准射击两列都填）。`Phase`＝射穿墙和门（同 OW_SHOT_PHASE）。没有这张表时照样算 −4 与掩蔽，只是没人免除 |
| `fork_stable` | Race Feat Bonus Overrun | 特别稳固的种族或专长（抵抗绊摔、冲撞、冲越）；Overrun 0＝对冲越不算（矮人） |
| `fork_defend` | Class MinLevel | 防御式战斗与全力防御加上等级的职业 |
| `fork_poison` | Feat Class Race Amount | 毒素伤害减值（炼狱之血等）：符合的列 Amount 相加，与 `OW_POISON_REDUCE` 一起减每次毒素伤害。Feat 有填＝要有这专长、Class 有填＝要有这职业的等级、Race 有填＝种族要是这个；三栏都空的列不算。可没有这张表 |
| `fork_featlevel` | Feat Class Level MinLevel Uses | 专长的等级与每日次数：Level 1＝这个职业的等级算进专长等级（`OW_FeatLevel`，例如威力打击的伤害；同职业只算一次）；Uses＝该职业等级达 MinLevel（空＝有等级就算）时这个专长每日多几次（专长本来要有每日次数）。多列相加 |
| `fork_weaponability` | Label Cost Kind Align Group Type SubType CostValue Param Flag OnHit＋每个职业一栏（Kensai、Soulbow…） | 各职业放进武器的特殊能力共用一张表。Kind：0 任何、1 近战、2 近战挥砍或穿刺、3 近战挥砍、4 近战钝击、5 远程；Align 1＝邪恶主人不能用、2＝善良主人不能用；同 Group 只能有一个；Type 等四栏＝物品属性；Flag＝引擎自己做的（1 迅捷、2 斩首、3 重创、4 瓦解、5 爆发、6 追踪、7 克敌、8 力场爆发）；OnHit＝这件武器打出伤害时跑的脚本（OBJECT_SELF＝攻击者，`GetSpellTargetObject()`＝目标）。职业栏＝该能力在这个职业遮罩里的位元号，空＝这个职业不能选。存档存的是遮罩，所以加列、换列序不动存档；旧表 `fork_kensai`、`fork_soulbow` 的列号就是职业栏的值。没有这张表或没有该职业栏时照旧读旧表 |
| `fork_splvl_pnp` `fork_splvl_30` | SpellID Class Level | 桌面规则下法术在各职业的环级与 spells.2da 不同的地方（Class＝classes.2da 行号、Label 或 spells.2da 栏名；Level `****`＝该职业没有）；3.0 表在 `OW_RULES_30` 时先看 |
| `fork_dom_pnp` `fork_dom_30` | Domain Level SpellID | 桌面规则下领域在各环给的法术与 domains.2da 不同的地方（Domain＝domains.2da 行号或 Label；Level 1–9；SpellID `****`＝该环没有领域法术）；3.0 表在 `OW_RULES_30` 时先看 |
| `fork_prcsw_pnp` | Switch PnP Rules30 | 桌面规则下 PRC 模组开关读成的值（Rules30 `****`＝同 PnP；PnP `****`＝不管） |

原版表里加的栏：`racialtypes` 的 ForkRaceKin、ForkSource、ForkSpeed、ForkSwim、ForkPnpSwim、ForkWaterDays、ForkSeaDays、ForkDarkvision、ForkLowLight、ForkPnpLowLight、ForkBlindsight、ForkPnpBlindWater、ForkPnpBreath、ForkPnpDry、ForkPnpDryDays、ForkPnpAltitude、ForkPnpColdSave、ForkPnpHeatSave、ForkTorchLight、ForkClassSkills、ForkPnpFavored、ForkPnp＋属性＋Adjust；`feat` 的 ForkAllFeats；`appearance` 的 ForkIncorporeal（1＝虚体）；来源书 ForkBook。

## 引擎代码接口（C#）

不是脚本接口，给引擎内别的工程（编辑器、工具）用；测试不检查这一节。

| 接口 | 用途 |
|---|---|
| `Rules.IAgeRules`、`ForkAgeRules.Of(world)`、`AgeInfo`、`ForkAgeRules.Raise(w, c, 事件, 原段, 新段)` | 年龄脚本函数问的契约（需求 157）。年龄系统写一个实现 `IAgeRules` 的世界系统（`Info`、`AgeBy`、`SetAgeless`），引擎自动找到；没有时 `ForkAgeRules.Bare` 只改岁数、年龄段回 −1、`SetAgeless` 只写变量。年龄系统在生物跨年龄段或寿终时叫 `ForkAgeRules.Raise`：模组字符串变量 `OW_AGE_SCRIPT` 指的脚本在该生物身上跑，期间生物带 `OW_AGE_EVENT`（1 跨段、2 寿终）、`OW_AGE_FROM`、`OW_AGE_TO`，跑完清掉。结果与位常数在 `ForkAgeRules`（`Done`、`Refused`、`NotApplicable`；`NoPenalties`、`NoAgeDeath`、`NoMagicalAgeing`；`CategoryChanged`、`DiedOfAge`）。限制：年龄规则本身（G7 的 `ForkAging`）还没并进来，接上之前函数只有 Bare 的答案。 |
| `Rules.IPlaneRules`、`ForkPlaneRules.Of(world)`、`PlaneDestination` | 位面脚本函数问的契约（需求 147、148）。位面系统写一个实现 `IPlaneRules` 的世界系统（`IWorldSystem`，构造函数收 `World`），引擎自动找到；没有时 `ForkPlaneRules.Bare` 只照 `OW_PLANE`／`OW_HOME_PLANE` 回答：没有特性、没有入口、`Travel` 回 -1。结果与旗标常数在 `ForkPlaneRules`（`Done`、`NoSuchPlane`、`Blocked`、`Unwilling`、`BadArgument`；`Precise`、`WithPlayers`、`IgnoreAnchor`） |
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
| zh-classes-kensai | `OpenWinter.KensaiQuote` `OpenWinter.KensaiImbue` `OpenWinter.KensaiBaseSave` `OpenWinter.KensaiLawful` `fork_kensai` |
| zh-classes-occult | `OpenWinter.OccultBondQuote` `OpenWinter.OccultBond` `OpenWinter.OccultReady` `fork_sla` |
| zh-classes-martial2 | `OpenWinter.HunterLingering` |
| zh-classes-loremaster | `fork_extrafeat` `fork_featbonus` `fork_skillfeat` `fork_slotfeat` |
