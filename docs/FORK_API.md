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
| 8 | `ItemSpellInfo`、`ItemSpellCaster`、`ItemSpellRemove`；`DetectBlocked`、`DetectBlockedAt`；`CastAdvance`；升级换已知法术与进阶职业选施法职业（`classes` 的 ForkSpellSwap、ForkCastAdvance）；PRC 认不得的职业的豁免难度 |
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
| `OpenWinter.ItemSpellInfo` | 物品、第几个法术（0 起）、名称 | 状态，再取数值（见“物品上的法术”） |
| `OpenWinter.ItemSpellCaster` | 物品、第几个法术 | 状态，再取施法者名字、施法者对象（已不在则无效对象） |
| `OpenWinter.ItemSpellRemove` | 物品、第几个法术 | 1 已结束（等同被驱散），2 没有这个法术 |
| `OpenWinter.DetectBlocked` | 施法者、要侦测的对象 | 1 被挡住，2 侦测得到（见“侦测类法术”） |
| `OpenWinter.DetectBlockedAt` | 区域、起点向量、终点向量 | 1 被挡住，2 侦测得到 |
| `OpenWinter.CastAdvance` | 生物、进阶职业、施法职业 | 状态，再取这个进阶职业照玩家的选择加给该施法职业几级（见“进阶职业加施法等级”） |
| `OpenWinter.SpellTurning` | 生物、法术等级数、施法者等级、标签、1＝只挡一个法术、持续秒数（0＝用完为止） | 1。给生物法术反转（见“法术反转”），取代原有的；等级数 0＝清掉 |
| `OpenWinter.SpellTurningLeft` | 生物 | 状态，再取还能反转的法术等级数（没有＝0） |
| `OpenWinter.SpellTurningEnd` | 生物、标签（""＝不论） | 1＝清掉了，2＝没有（或标签不符） |
| `OpenWinter.SpellEmitter` | 施法者、发出者（生物或可放置物）、法术个数、持续秒数（0＝不限）、1＝用发出者自己的感官、标签 | 1＝设好，2＝不行。之后施法者的法术改由发出者发出（见“法术由别处发出”），取代原有的 |
| `OpenWinter.SpellEmitterOf` | 施法者 | 状态（2＝没有），再取剩余个数、标签、发出者 |
| `OpenWinter.SpellEmitterEnd` | 施法者、标签（""＝不论） | 1＝清掉了，2＝没有 |
| `OpenWinter.HeldCharge` | 持有者 | 状态（2＝没有），再取法术号、标签、施法者：持有者握着的接触法术 |
| `OpenWinter.HeldChargeEnd` | 持有者、被碰的生物（无效物件＝丢掉） | 1＝放出（或丢掉）了，2＝没有、或被脚本拦下 |
| `OpenWinter.LongCastLeft` | 施法者 | 状态，再取长施法还剩几秒（没有＝0） |
| `OpenWinter.LongCastSkip` | 施法者、1＝不管表与人数（主持人用） | 1＝时间已快转、法术随即放出，2＝不行 |
| `OpenWinter.PowerPointsOf` | 生物、要什么（0 剩余、1 上限、2 不靠显能职业的那部分） | 点数；没有生物＝2 |
| `OpenWinter.PowerPointsSpend` | 生物、点数（负数＝把花掉的还回去） | 1＝已扣，2＝不够、一点没扣 |
| `OpenWinter.PsionicFocus` | 生物、做什么（0 问、1 消耗、2 直接取得、3 专注检定 DC 20 取得、4 失去） | 1＝集中着／已消耗／已取得／已失去，2＝否 |
| `OpenWinter.IsPsionic` | 生物 | 1＝灵能生物，2＝不是 |
| `OpenWinter.PowerChoose` | 生物、灵能的法术号、选项的 Value | 1＝已选，2＝这个灵能没有这个选项 |
| `OpenWinter.ContingencyStore` | 生物、标签、法术、条件、条件数值、保存秒数（0＝不限）、施法者等级（0＝引擎算）、难度（0＝引擎算）、超魔、职业（-1）、法术环数（-1）、目标地点的区域（无效＝自己）、坐标 | 1＝存好，2＝不行。存一个条件成立时由引擎放出的法术（见“触发术”），同标签的被取代 |
| `OpenWinter.ContingencyInfo` | 生物、标签、要问什么（Spell、CasterLevel、SaveDC、MetaMagic、Class、SpellLevel、Condition、Value、Left） | 状态（2＝没有），再取数值 |
| `OpenWinter.ContingencyEnd` | 生物、标签（""＝全部） | 1＝清掉了，2＝没有 |
| `OpenWinter.ContingencyFire` | 生物、标签 | 1＝放出了，2＝没有、生物已死、或被脚本拦下 |
| `OpenWinter.NullField` | 物件、种类（0 取消、1 魔法、2 灵能、3 两者）、半径（尺，0＝10） | 无。物件成为魔法或灵能失效的场（见“失效场”），取代原有的 |
| `OpenWinter.InNullField` | 生物、种类（1 魔法、2 灵能） | 1＝它站的地方该种失效，2＝没有 |
| `OpenWinter.Place` | 生物、做什么（0 个数、1 以名字记下地点、2 删掉第几个、3 选第几个、4 问选了第几个）、第几个（0 起）、名字、地点 | 个数（或第几个）、该地点的名字、地点（区域已不在模块＝无效），再取 1；没有生物＝2（见“记住的地点”） |
| `OpenWinter.SpellRange` | 生物、法术号、施法者等级（−1＝它最高的） | 浮点：它施这个法术的射程（米）（见“法术射程”） |
| `OpenWinter.Concentrate` | 生物、标签、法术号、法术环数（−1＝内在环数）、每轮脚本（""＝无）、结束后再留几轮 | 1＝开始专注维持（见“专注维持”），0＝经典规则或没有标签 |
| `OpenWinter.ConcentrationTag` | 生物 | 字符串：它正专注维持的法术标签，""＝没有 |
| `OpenWinter.ConcentrationSpell` | 生物 | 它正专注维持的法术号，−1＝没有 |
| `OpenWinter.EndConcentration` | 生物 | 1＝停止维持了，0＝本来就没有 |
| `OpenWinter.TakeOverConcentration` | 接手的生物、原来维持的生物 | 1＝接过来了（法术的效果不动），0＝原来的没在维持或接手的已死 |
| `OpenWinter.RemoveTaggedEffects` | 物件、标签、施加者（无效＝不限） | 移除了几个效果（连同链接的）。两套规则都有 |
| `OpenWinter.SpellComponent` | 法术号、要什么（1 昂贵材料成分的金额、2 经验成分） | 金额或经验，0＝没有（读 fork_spellcomp） |
| `OpenWinter.Interfere` | 物件、标签、半径（尺，0＝拿掉；标签 "" 且 0＝全拿掉）、干扰什么（1 施法、2 表演、3 两者）、对谁（0 其他所有生物、1 它的敌人、2 邪恶生物）、被干扰者掷的技能、难度、加不加法术环数、拥有者对抗掷的技能（−1＝无）、只干扰听得见的 | 1＝好了，0＝不行（见“施法干扰”） |
| `OpenWinter.InterferenceCheck` | 生物、种类（1 施法、2 表演）、法术号、法术环数 | 1＝被附近的光环干扰（失败），0＝没事。表演脚本自己问 |
| `OpenWinter.Ward` | 拥有者、标签、半径（尺，0＝拿掉；标签 "" 且 0＝全拿掉）、种族（−1 任何）、生命骰少于几（0 不限）、阵营（0 任何、1 邪恶、2 非善良、3 善良、4 非邪恶）、只挡召唤生物、脚本 | 1＝好了（见“不能自愿进入的范围”） |
| `OpenWinter.WardBars` | 拥有者、标签、生物 | 1＝这个范围挡它 |
| `OpenWinter.SensedDirection` | 生物 | 它最后感知到的法术或跳跃在哪个方向（东、西北……；这＝就在身上） |
| `OpenWinter.MarkCondition` | 效果、状态名、难度、豁免种类 | 1，然后是标好的效果（每个连结的效果都标上这个状态；见“着迷与不适”）。ow_inc 的 `OW_EffectSickened`、`OW_EffectFascinated` 用它 |
| `OpenWinter.HasCondition` | 生物、状态名 | 1＝有，2＝没有 |
| `OpenWinter.EndCondition` | 生物、状态名、谁解除的 | 1＝有拿掉，2＝本来没有。盟友用标准动作把着迷的人摇醒就用这个 |
| `OpenWinter.ShapeAreaOfEffect` | 效果、形状（1 圆、2 长方形、3 一组方格）、尺寸、宽、方格 | 1，然后是标好尺寸的效果；2＝尺寸不对（见“自订大小的区域效果”）。ow_inc 的 `OW_ShapeAreaOfEffect` |
| `OpenWinter.HideAreaOfEffect` | 效果、搜索难度 | 1，然后是标好的效果；2＝难度不对（见“隐藏的区域效果”）。ow_inc 的 `OW_HideAreaOfEffect` |
| `OpenWinter.AreaOfEffectKnown` | 区域效果物件、生物 | 1＝它那一方知道这个区域（没隐藏的也是 1），2＝不知道 |
| `OpenWinter.RevealAreaOfEffect` | 区域效果物件、生物 | 1＝本来不知道，现在它、它的玩家与玩家的随从都知道了，玩家看得到；2＝本来就知道 |
| `OpenWinter.ShieldAreaOfEffect` | 效果、共用吸收量 | 1，然后是标好的效果；2＝吸收量不对（见“共用吸收罩”）。ow_inc 的 `OW_ShieldAreaOfEffect` |
| `OpenWinter.AreaOfEffectAbsorbLeft` | 区域效果物件 | 共用吸收量还剩多少（0＝用完或不是吸收罩）。ow_inc 的 `OW_AreaOfEffectAbsorbLeft` |
| `OpenWinter.CanSpeakWith` | 说话者、对象 | 1＝能交谈（任一方的 OW_SPEAK_KIND 合对方，或一方是另一方的随从），2＝不能。ow_inc 的 `OW_CanSpeakWith`（见“魔宠的联结”） |
| `OpenWinter.AbilityDcBonus` | 生物、特殊能力名 | fork_abilityfocus 的专长与 OW_ABILITY_DC_能力名 加在该能力豁免 DC 上的值。ow_inc 的 `OW_AbilityDcBonus`（见“底栖魔鱼”） |
| `OpenWinter.AbolethSlime` | 目标、来源、DC、快速 | 1＝染上变形黏液，0＝豁免成功，-1＝无效（经典规则、已染上）。ow_inc 的 `OW_AbolethSlime` |
| `OpenWinter.CureAbolethSlime` | 生物、完全 | 1＝治好，2＝没治好。ow_inc 的 `OW_CureAbolethSlime` |
| `OpenWinter.AbolethSlimeStage` | 生物 | 0＝没有，1＝转变中，2＝已转变。ow_inc 的 `OW_AbolethSlimeStage` |
| `OpenWinter.CraftCostPercent` | 生物、制造种类 | 制造该种类要付平常金币与经验的百分之几（100＝照常）。ow_inc 的 `OW_CraftCostPercent` |
| `OpenWinter.AbolethGlyphCost` | 制造者、施法者等级、法术环级、要经验 | 制造底栖魔鱼符印的金币（基价一半）或经验（基价 1/25），乘上制造者的百分比。ow_inc 的 `OW_AbolethGlyphCost` |
| `OpenWinter.QueueCastTarget` | 施法者、目标（无效物件＝清掉） | 无。给它下一次施法多指定一个目标（见“多目标施法”） |
| `OpenWinter.CastTargetCount` | 施法号 | 施法者在第一个目标之外挑了几个；−1＝没给清单（照旧由脚本挑） |
| `OpenWinter.CastTarget` | 施法号、第几个（从 0 起）、彼此距离上限（尺，0＝不限） | 这一道射线或次要目标打谁：挑的那个；清单不够、那个不在或死了、离第一个目标超过上限＝第一个目标；没给清单＝无效物件 |
| `OpenWinter.NextSpellDamage` | 生物、数值（0＝清掉）、轮数（0＝用掉为止） | 无。它下一个造成伤害的法术，对每个目标多这么多伤害（见“下个法术加伤”） |
| `OpenWinter.DetectAlignment` | 看的人、目标、轴（0 守序／混乱，1 善良／邪恶） | 侦测阵营看到的 ALIGNMENT_*（面具等，见“侦测看到的阵营与狡诈魔法”）；不是生物＝−1 |
| `OpenWinter.CanDivine` | 预言的施法者、目标、施法者等级（0＝他正施的法术）、法术的施法者（无效对象＝看目标本身） | 1 预言有效，0 被挡 |
| `OpenWinter.WildEmpathy` | 用的人、目标、是否赶时间（TRUE＝整轮动作，−10） | 3.5 野性共鸣：成功后目标的态度（1 敌对～5 乐于帮忙）；0 不能对它用（或经典规则），−1 今天已对它试过（见“野性共鸣与跟动植物说话”） |
| `OpenWinter.NatureTalk` | 说话的人、动物或植物、问题（1 附近的生物，2 危险，3 水，4 陷阱） | 它的回答（简体中文）；不能说话＝空字串 |
| `OpenWinter.StartSong` | 歌者、歌（fork_song 列） | 1 开始；0 没这首歌；−1 没有次数；−2 不会唱（专长、歌唱等级、表演级数）；−3 被沉默；−4 耳聋失败（次数已花）；−5 已在唱（见“吟唱”） |
| `OpenWinter.StopSong` | 歌者、歌（−1＝全部） | 1 停了，0 没在唱 |
| `OpenWinter.SongRefrain` | 歌者、歌 | 副歌：迅捷动作＋再花一次；结果同 StartSong |
| `OpenWinter.SongList` | 歌者 | 正在唱的歌，旧的在前，“列,列”；没有＝空字串 |
| `OpenWinter.SongHears` | 歌者、听的人、歌 | 1 听得到（范围内、同区域、两边都没被沉默、听的人不聋） |
| `OpenWinter.SongUses` | 歌者、次数池（空＝BARDIC） | 今天剩几次 |
| `OpenWinter.SongLevel` | 歌者、次数池（空＝BARDIC） | 歌唱等级（池里各职业等级相加） |
| `OpenWinter.SpellRite` | 施法者、法术号 | 0 能施放，1 不是这个法术要的天界生物，2 破了节制（读 fork_component，只有 PnP） |
| `OpenWinter.CountsAsCelestial` | 生物、种类（ARCHON、CELESTIAL、ELADRIN、GUARDINAL） | 1＝施法成分上算这种天界生物 |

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

`Rule` 的名称：Classic（经典规则，看模块变量）；Rules30（PnP 侧用 3.0 版，经典规则下永远 0）；其余是玩家选项，目前整个程序共用一份：TurnActions、ArmorBonus、PowerAttack、Expertise、CritNoStack、LooseManeuverRecovery；Familiars 是主人的 PnP 子规则「魔宠」（新魔宠用 3.5 的）。另有 PnP 子规则「法术射程」（SpellRange，第 19 位）。其他 PnP 子规则单独关掉的状态还没开放给脚本。 另外，PnP 子规则（PnpRule）的每个名字都能问（需求 173）：Tumble、Spellcraft、Vision、FiveFootStep、WaterDependency、Languages、Grapple、Metamagic、RaceSpeed、ClassSpeed、ArmourSpeed、DomainSlot、Conversion、AdamantineFists、Swimming、Familiars、RestHours、CampaignTime、SpellRange——回这一项现在算不算（经典规则下永远 0；OW_PNP_OFF 关掉的回 0）。以后 PnpRule 新增的名字（例如位面线的 PlaneTraits）自动能问，不用再改这里；引擎还没有那个名字时 OW_Rule(名字, 默认) 回默认值。Familiars 这个名字沿用原来的回答（新魔宠用不用 PnP 表）。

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

### 物品上的法术（ItemSpellInfo）

法术脚本用 `AddItemProperty` 加到物品上的属性，引擎记下是哪次施放加的：法术、施法者等级、施法者与名字。同一次施放加的几条属性算一个法术；永久属性与没有法术来源的属性不算。存档会保留法术、施法者等级、施法者名字（施法者对象只在本次运行有效）。`ow_inc` 的 OW_ItemSpellInfo、OW_ItemSpellCasterName、OW_ItemSpellCaster、OW_ItemSpellRemove。

| 名称 | 数值 |
|---|---|
| Count | 物品上有几个法术（不看“第几个”） |
| Spell | spells.2da 行号 |
| CasterLevel | 施放时的施法者等级 |
| Remaining | 剩余秒数（取几条属性里最长的），−1＝永久 |
| Properties | 这个法术加了几条属性 |
| ItemCasterLevel | 物品自己的施法者等级（不看“第几个”）：物品变量 `OW_ITEM_CL`；没设就取“施放法术”属性在 iprp_spells 的 CasterLvl 与增强／攻击加值×3 中最高的；法术留下的属性不算 |

- 限制：还没有画面显示；临时属性的剩余时间目前不随存档保存（读档后变永久，是原有的缺口）。
- 驱散物品上的法术：脚本逐个取 CasterLevel 做驱散检定，成功就 `ItemSpellRemove`。

### 侦测类法术（DetectBlocked）

PHB 3.5：侦测魔法、侦测邪恶、侦测死灵之类穿得过薄墙，被 1 尺石头、1 寸普通金属、薄铅或 3 尺木头泥土挡住。`OW_DetectBlocked(施法者, 目标)` 回 TRUE＝被挡住；经典规则下等于没有视线。

- 区域的墙：视线上第一个到最后一个挡视线的面之间，量“没有可走地面”的长度，达到门槛就挡。门槛（米）依序取：区域浮点变量 OW_DETECT_THICK、模块的 OW_DETECT_THICK、`fork_detect.2da`（Tileset、Thickness）里该地块集那一行、0.3（一尺石头）。设 0＝任何墙都挡（铅墙），设很大＝都不挡。木造地块集建议写 0.9。
- 门与可放置物：对象整数变量 OW_DETECT_BLOCK，1＝挡，2＝永不挡；没设时，关着的门看 `doortypes`／`genericdoors` 的 ForkDetectBlock 栏（1＝挡，金属门用），可放置物不挡。开着的门不挡。
- 限制：厚度是在行走网格上量的，不是量模型；两道墙之间隔着水或深坑也算墙，需要时给区域设 OW_DETECT_THICK。

### 法术反转（SpellTurning）

3.5《玩家手册》p.292。两套规则都生效。脚本用 OW_SpellTurning(生物, 等级数, 施法者等级, 标签, 只挡一个, 秒数) 给池；一个生物同时只有一个池，新的取代旧的。

- 反转什么：只以这个生物为目标、施法者不是它自己、射程不是接触也不是自身、而且 spells.2da 的 TargetType 不能点地面（0x04，即范围法术）的法术与类法术（物品与专长放出的也算）。法术等级取这次施放的环数，没有就取 Innate。
- 完全反转：池扣掉法术等级，法术改以施法者为目标，施法者等级、豁免难度、超魔都照施法者的。反转回来的法术在敌我判定上把施法者当成自己的敌人（GetIsReactionTypeFriendly、GetIsEnemy 等对自己会答“敌对”），所以原版脚本不用改。
- 部分反转（池剩的比法术等级少）：穿过的比例＝（法术等级－池）／法术等级。伤害按这个比例两边分；其余效果只落在一方，目标按这个比例的机率中。
- 共鸣（施法者自己也有反转，d%）：01–70 法术消失；71–80 双方都完整生效；81–97 双方的反转失效 1d4 分钟，法术照常命中；98–100 原书是双双被抛到异界，这里改成双方的反转都结束、法术消失。
- 只挡一个：第一个被反转的法术之后池就清掉（心灵反射）。到期时间用游戏时间，随存档保留；休息、死亡不清，要清由脚本用 OW_SpellTurningEnd。
- 反转时发事件 OW_ON_SPELL_TURNED，脚本可跳过。

### 法术由别处发出（SpellEmitter）

《荒野族裔》p.109 动物渠道、植物渠道；《玩家手册》p.53 魔宠传递接触法术。两套规则都生效。脚本用 OW_SpellEmitter(施法者, 发出者, 个数, 秒数, 用发出者的感官, 标签) 指定；一个施法者同时只有一个发出者，新的取代旧的。不进存档；发出者死亡、消失、与施法者不同区域就结束。

- 哪些法术走发出者：施法者施放的法术、类法术与专长法术。射程“自身”的、以施法者自己为目标的、物品放的、假施法不走，也不扣个数。
- 施法者照样付动作、法术位、专注与法术失败率；施法者等级、豁免难度、超魔照施法者。施法者不用走近目标，但要对发出者有无阻挡的直线，否则这次施法被拒（不花法术位）。
- 射程、到目标的直线都从发出者量；超出或被挡就被拒。目标是物件时还要看得见：选“发出者的感官”就由发出者看（动物），否则由施法者看（植物）。
- 投射物从发出者飞出；法术脚本里从施法者位置出发的锥形、线形（GetFirstObjectInShape 的 SHAPE_SPELLCONE，或原点传施法者位置／零向量）改从发出者出发。脚本里其他用 OBJECT_SELF 位置自己算的东西不会变。
- 射程“接触”的法术由发出者握着（握持电荷，PHB p.176）：目标就在发出者 2.5 米内（或就是发出者）当场放出；否则握着，发出者是生物＝它下一次近战命中的生物吃到，是可放置物＝第一个走到 2.5 米内的活生物吃到。一个持有者只握一个，新的取代旧的。OW_HeldCharge 查，OW_HeldChargeEnd 主动放出或丢掉。
- 事件：OW_ON_SPELL_EMITTER（法术要走发出者之前，可跳过＝照常从施法者放、不扣个数）、OW_ON_SPELL_EMITTER_END（用完、到期、消失、清除、被取代）、OW_ON_HELD_CHARGE（握着的法术要放出，可跳过＝继续握着）。
- 限制：握着的电荷没有时限，休息不清；远程接触攻击的检定仍由施法者掷。

### 长施法时间（LongCast）

3.5《玩家手册》第 10 章：施法时间以分钟、小时计的法术。只在 PnP 生效，经典规则照原来的秒数。资料表 fork_casttime（见“资料表”）列出法术或专长与秒数。

- 过程：照常吟唱，吟唱结束后继续施法到表上的时间为止；长施法一开始法术位就花掉，法术脚本到时间才跑。物品放的、假施法、瞬发（迅捷专长、触发术放出）不受影响。
- 中断：这个施法动作被移出动作队列（移动、攻击、下别的指令、ClearAllActions），或受伤后专注检定失败，法术就丢了、法术位不还。
- 快转：表上 Skip＝1、施法者不在战斗中、游戏里只有一名玩家时，OW_LongCastSkip 把剩下的时间一次过完（模块时钟前进、到期的效果与计时器照常到期），法术随即放出。施法者或模块设了 OW_LONGCAST_AUTO 就自动快转。多人时由主持人脚本用 bForce。
- 施法中施法者身上有 OW_LONGCAST_LEFT（剩余秒数，进位）与 OW_LONGCAST_SPELL，界面可读。开始时发事件 OW_ON_LONG_CAST，跳过＝照原来的秒数放。
- 限制：进行中的施法不进存档，读档后施法没了、法术位已花。等待期间没有循环动画，客户端也还没有进度条与“快转”按钮。

### 触发术（Contingency）

3.5《玩家手册》p.213 触发术、《城主指南》p.196 咒法师的触发咒法。两套规则都生效。脚本在法术已经照常付过法术位之后，用 OW_ContingencyStore 把它存在生物身上；同一个标签只有一份，新的取代旧的，不同标签可以并存。

- 存什么：法术号、职业、环数、施法者等级、豁免难度、超魔（都是当时那次施法的）、目标（生物自己，或记住的地点）、保存多久、条件与数值。
- 条件（ow_inc 的 OW_CONTINGENCY_*）：1 生命降到 N% 以下；2 被近战攻击（不论中不中）；3 被别人的法术指定；4 进入战斗；5 倒地、睡着或濒死；6 被擒抱；7 被魅惑、困惑、恐惧、支配、麻痹、晕眩、震慑；8 只能由脚本放。2、3 当下就放，其余每秒看一次。
- 放出：以生物自己为施法者立刻生效，用存的施法者等级、难度、超魔；不花动作、不引发借机攻击、不花法术位，放完就没了。OW_ContingencyFire 可由玩家或脚本主动放。
- 放出前发事件 OW_ON_CONTINGENCY，跳过＝这次不放、继续留着。
- 存在生物的局部变量里，随存档、换区、换服保留；休息、死亡都不清（书上只给持续时间）。死掉的生物不会触发。要清由脚本用 OW_ContingencyEnd。
- 限制：被指定的那个法术照常生效（触发的法术先生效）；记住的地点用区域物件号，读档后区域号变了就改放在自己身上。

### 施法干扰（Interfere）

《完全奥术》乐之追寻者的死咒咏赞、死亡挽歌，《崇善之书》星之歌者的神圣之音一类。只在 PnP 规则下有。

- 脚本用 OW_Interfere 在物件身上登记光环（按标签，同标签取代）：半径、干扰施法还是表演、对谁、被干扰者掷什么技能、难度、加不加法术环数、拥有者掷什么技能来对抗（掷出来的加进难度）、是不是只干扰听得见的（聋或被沉默的不受影响）。
- 施法（含类法术能力、灵能，不含物品、假施法）在引导结束、反制之后、生效之前，引擎对每个够得到的光环问一次；失败就失去法术（照常花掉），施法者收到讯息。
- 表演（吟唱、诗歌）由它自己的脚本调用 OW_InterferenceCheck(生物, OW_INTERFERE_PERFORM)。
- 检定前发事件 OW_ON_INTERFERE，跳过＝这次不干扰。
- 存在拥有者的局部变量里（OW_INTERF_TAGS、OW_INTERF_ 接标签），随存档保留；拥有者要活着、在同一区域的半径内。

### 不能自愿进入的范围（Ward）

《崇善之书》天界秘奥师 10 级的光环（少于 10 生命骰的不死生物不能进入，第 56 页）、PHB 3.5 防护邪恶法阵挡非善良召唤生物（第 249 页）一类。

- 脚本用 OW_Ward 在物件身上登记（按标签，同标签取代）：半径（尺）、挡谁（种族、生命骰少于几、阵营、是否只挡召唤生物）、进入脚本。拥有者自己与它的跟班不挡。范围跟着拥有者走。
- PnP：被挡的生物从范围外走进范围内的那一步不会发生；脚本移动（寻路）就此失败，算被拥有者挡住（OnBlocked），AI 可以改走别处。已经在里面的可以在里面走动、走出去。寻路本身还不把范围当成不可走（会走到边上才停）。
- 两套规则：每秒检查一次，被挡的生物新出现在范围里（拥有者走过去把它包进来、被召唤或传送到里面；经典规则下也包括自己走进来）时，对它发事件 OW_ON_WARD_INSIDE（TAG、OWNER），并以它为 OBJECT_SELF 跑登记的脚本，脚本里它身上的字符串 OW_WARD_TAG 与物件 OW_WARD_OWNER 是哪个范围（例如驱散被带进来的召唤生物）。经典规则不挡路，只有这个事件。
- 存在拥有者的局部变量里（OW_WARD_TAGS、OW_WARD_ 接标签），随存档保留；拥有者要活着。

### 着迷与不适（Condition）

PHB 3.5 词汇表的着迷（fascinated）与不适（sickened），用游戏原有效果组成，引擎认得出来：

- OW_EffectSickened()：攻击、武器伤害、豁免、技能 −2（攻击减值、DAMAGE_TYPE_BASE_WEAPON 伤害减值、全豁免减值、全技能减值连在一起）；PnP 下属性检定也 −2（对抗力量、擒抱、先攻、游泳、溺水）。
- OW_EffectFascinated(难度, 豁免)：不能行动（目眩）、聆听与侦察 −4。PnP 下明显威胁立刻结束：被攻击（命中与否）、受到伤害、被着迷法术以外的敌意法术指向；可能的威胁：每秒检查，敌对生物新进入 30 尺内，给一次新的豁免（有给难度才有；天然 20 必过、1 必失败）。结束时发 OW_ON_FASCINATION_END。盟友摇醒：脚本用 OW_EndCondition。
- 法术、施法者等级、创造者照法术脚本的效果；整个连结一起拿掉。免疫目眩（心灵效果）就免疫着迷。
- 经典规则：只有游戏原有效果（目眩、各项减值），引擎不另外结束着迷、属性检定不另扣。旧引擎上 OW_MarkCondition 原样传回效果。
- 其他状态也可以用 OW_MarkCondition 自己组、OW_HasCondition 查，但引擎只认 FASCINATED、SICKENED 的规则。

### 自订大小的区域效果（ShapeAreaOfEffect）

vfx_persistent.2da 的区域效果大小形状固定；PHB 3.5 各法术的“区域”照原书尺寸时，脚本先把 EffectAreaOfEffect 交给 OW_ShapeAreaOfEffect 再施加：

- 单位是米（原书的尺用 FeetToMeters）。圆：尺寸＝半径。长方形：尺寸＝面向方向的长、宽＝横向的宽。一组方格：尺寸＝方格边长，方格写成 `x,y;x,y`，以方格为单位从中心算起，x 沿面向、y 横向（尖石术 3 级：`0,0;1,0;2,0` 或任意排法，每格 20 尺）。
- 圆照原本以立体距离算；长方形与方格只看平面。方格区域的半径（GetAoEObjectRadius 以外，按距离检查的地方）取能盖住所有方格的圆。
- 尺寸记在效果的第 4 个字符串（OW_SHAPE），建立区域物件时才套用；扩大法术照样再放大两倍。
- 画面仍是该列原本的视觉效果（客户端把方格区域画成盖住它的圆）。
- 经典规则：照旧用表上的固定区域。旧引擎或尺寸为 0：效果原样传回。

### 隐藏的区域效果（HideAreaOfEffect）

PHB 3.5 尖石术之类：地面看不出来，要搜索才发现。脚本先把 EffectAreaOfEffect 交给 OW_HideAreaOfEffect(效果, 难度) 再施加（可以跟 OW_ShapeAreaOfEffect 一起用，先后都行）：

- 施法者与施法者的队伍一开始就知道；其他玩家一方（玩家、随从、玩家队伍）照引擎的陷阱搜索找：每轮一次，范围内（不在侦测模式 5 米、侦测模式 6 米，量到区域边缘），不在侦测模式且没有敏锐感官时技能减半，难度超过 MAX_NON_ROGUE_DETECT_LEVEL 只有游荡者找得到。
- 找到前客户端不会收到这个区域（建立、移动、移除都不发）；找到时玩家与随从一起知道，玩家收到区域画面与一行“发现了一处隐藏的魔法区域。”。
- 区域照样对里面的人起作用（进入、心跳、离开脚本照跑）。
- 侦测魔法等法术要直接让人看见：OW_RevealAreaOfEffect。查：OW_AreaOfEffectKnown。
- 难度记在效果的第 4 个字符串（OW_HIDE，跟 OW_SHAPE 用 ~ 隔开）。放在地点上的随区域存档，读档后放回；谁已经找到不存，施法者一方以外的人要再找一次。
- 经典规则：照旧看得到。旧引擎或难度 0：效果原样传回。

### 共用吸收罩（ShieldAreaOfEffect）

《龙族大全》p.97 神圣守望者“区域神圣盾牌”之类：罩里的人共用一个吸收量，只挡从外面来的伤害。脚本先把 EffectAreaOfEffect 交给 OW_ShieldAreaOfEffect(效果, 吸收量) 再施加（可以跟 OW_ShapeAreaOfEffect、OW_HideAreaOfEffect 一起用）：

- 用 ApplyEffectAtLocation 放在某处就不动；用 ApplyEffectToObject 放在自愿的生物或物件上就跟着走。
- 罩里的目标受到伤害时，伤害来源站在罩外才算：先过目标自己的免疫、抗性、伤害减免，剩下的从共用吸收量扣，扣到 0 为止，多的照常伤害。来源在罩里、或没有来源（无效物件），不吸收。罩里的人往外打不受影响。
- 吸收量用完或时间到，区域就结束（挂在生物上的效果一起移除）。查剩多少：OW_AreaOfEffectAbsorbLeft。
- 吸收量记在效果的第 4 个字符串（OW_ABSORB，跟其他标记用 ~ 隔开）；挂在物件上的会随着扣减更新效果上的数字，存档读回时接着剩下的算。放在地点上的区域随区域存档（区域效果清单里带着它自己的效果与剩下的吸收量），读档后在原地、照剩下的时间与吸收量放回。
- 经典规则：照同一套。旧引擎或吸收量 0：效果原样传回。

### 魔宠的联结（情感联结、与主人交谈、与同类交谈）

PHB 3.5 p.52–53 魔宠特殊能力，《荒野族裔》p.108 奥术大祭司的动物伙伴也用。资料端在得到能力时设局部整数（PnP 规则才有作用）：

- OW_EMPATHIC_LINK＝1（主人身上）：随从（魔宠、动物伙伴等 Master 是主人的生物）血量跌破一半（或死亡）、被魅惑、被支配、恐惧、离开主人所在区域或超过 1 里时，引擎每秒检查一次，新发生的那一项发 NWNX 事件 OW_ON_EMPATHIC_LINK（对象是随从；MASTER＝主人，REASON＝HURT／CHARMED／DOMINATED／FRIGHTENED／FAR），没有订阅者跳过就给主人一行提示。同一项持续中不重复，恢复后再发生才再发。
- OW_SPEAK_MASTER＝1（随从身上）：它说话（脚本的 SpeakString 等，或玩家附身魔宠打字的交谈、耳语、喊叫）时，主人与 DM 看到原文，其他玩家看到“（动物的叫声）”；非玩家的旁听者（对话、聆听脚本）也一样只收到叫声。能跟它的同类交谈的（OW_SPEAK_KIND 对得上）听得懂原文。
- OW_SPEAK_KIND（任何生物）：能跟谁交谈，写 RACIAL_TYPE_* 或 OW_SPEAK_KIND_APPEARANCE（1000）＋外观编号。与动物交谈法术可设 RACIAL_TYPE_ANIMAL。对话、交涉脚本用 OW_CanSpeakWith(说话者, 对象) 判定。
- 经典规则：原版没有这些能力；情感联结与与主人交谈不起作用，OW_CanSpeakWith 只看局部变量（资料端不设就是没有）。

### 底栖魔鱼（能力专攻、变形黏液、符印制造花费）

接口 155（怪物图鉴 3.5 第 8–9、303 页；《黑暗之王》第 22–23 页；异怪之书底栖魔鱼专家）。任何生物都能用，靠数据或脚本给。

- 能力专攻：fork_abilityfocus（Feat Ability Bonus）列出哪个专长给哪个特殊能力（ENSLAVE、SLIME 等，名字自定）加几点 DC；生物身上的 OW_ABILITY_DC_能力名 再加。快速变形黏液也是一行（SLIME＋2）。脚本算 DC 时加上 OW_AbilityDcBonus。
- 变形黏液（只在 PnP）：OW_AbolethSlime(目标, 来源, DC, 快速) 让目标做强韧豁免（DC 自动加上来源的 SLIME 加值），失败就在 1d4+1 分钟（快速变形黏液：1d4+1 轮）后完成转变。转变后天生护甲 −1（不低于 0）；离水（没在游泳，生物或区域也没有 OW_SLIME_MOIST＝1）每 10 分钟受 1d12 伤害。转变完成前施放移除疾病可治好，之后只有医疗术、群体医疗术能治（引擎在法术落地时自己处理）；脚本也可用 OW_CureAbolethSlime。状态存在生物的变量 OW_ABOLETH_SLIME（1 转变中、2 已转变）、OW_ABOLETH_SLIME_LEFT（剩余秒数），随角色存档。NWNX 事件 OW_ON_ABOLETH_SLIME（生物身上；STAGE＝AFFLICTED／TRANSFORMED／DRY／CURED，BY）；跳过 DRY 就不扣血。
- 制造花费：fork_craftcost（Feat Kind Percent）列出哪个专长让哪类制造的金币与经验变成百分之几（精通符印：ABOLETH_GLYPH 75）；生物身上的 OW_CRAFT_COST_种类（百分比）再乘上。底栖魔鱼符印基价＝施法者等级×法术环级×1000 金币（0 环算一半），制造花一半金币、1/25 经验：OW_AbolethGlyphCost。
- 经典规则：没有底栖魔鱼，变形黏液不生效；两张表与价格照样回答。两张表引擎不附，专长行由加专长的线填。

### 多目标施法（CastTarget）

灼热射线的几道射线分给 30 尺内不同目标（PHB 3.5 第 274 页），《完全奥术》分裂射线多出的那道、连锁法术的次要目标，由施法者自己挑。只在 PnP 规则下有。

- 玩家的施法请求（客户端 `cast-spell`）可带 `targets`：第一个目标之外的物件号清单。脚本在下令施法前用 OW_QueueCastTarget 逐个指定，这次施法开始时取走。
- 施法开始时检查：要跟施法者在同一区域、不能是物品，最多 16 个；跟这次施法一起记下（施法号）。
- 法术脚本用 OW_CastTarget(施法号, n, 尺) 取第 n 道射线或次要目标：清单里第 n 个；清单不够（玩家按 Esc＝其余都打第一个）、那个不在或死了、离第一个目标超过给的尺数，就是第一个目标。空清单也算有给。
- 没给清单：OW_CastTarget 回无效物件、OW_CastTargetCount 回 −1，脚本照旧自己挑（首要目标，死了换 30 尺内下一个敌人）。经典规则一律不记清单。
- 还没做：客户端选完第一个目标后继续点选的介面；目前只有请求字段与脚本指定。

### 施法前检查（PreCast）

引擎自己做 3.5 的施法前检查，不 include PRC（x2_inc_spellhook 的 X2PreSpellCastCode）的新法术脚本也照样有。只在 PnP 规则下有；模块整数 OW_PRECAST_OFF = 1 关掉（保留 PRC 那份的模块用）。

- 时机：引导结束、反制与其他失败之后、花掉法术位之前；物品（卷轴、魔杖自带成分）与假施法不问。
- 擒抱（本引擎的擒抱任一方，或 PRC8 的 IsGrappled；PHB 3.5 第 156 页）：有姿势成分的法术不能施放，除非加了法术定身；其余要专注检定 DC 20＋法术环级。失败＝失去法术。施法时间超过一个标准动作的限制还没做。
- 昂贵成分（fork_spellcomp；PHB 3.5 第 174 页）：要有那么多金币与经验，经验不能扣到掉级；不够＝不施放、法术位留着。施放了就扣掉。
- 《崇善之书》第六章的成分（fork_component）：亚空神族（ARCHON）、天界（CELESTIAL）、爱剌天族（ELADRIN）、盖丁天族（GUARDINAL）成分＝只有这种生物能施放；天界成分四种都算。生物算哪种：外观（fork_subtype 或外观名，同 ForkRaceGaps）、生物整数 OW_COMPONENT_ 加种类＝1、或 fork_compcaster 一列（Component Race Class Level Feat，填了的都要符合；天界秘奥师 2 级“如同亚空神族”、星之歌者“如同爱剌天族”、复活殉道者都这样填）。节制（ABSTINENCE）：身上有属性伤害、属性吸取或负向等级（包括先前圣化法术的牺牲）、或生物整数 OW_ABSTAIN_BROKEN 不为 0（模块脚本在破戒时设、满一周后清）就不能施放。不符合＝不施放、法术位留着。牺牲（SACRIFICE）：法术脚本跑完后，施法者受 Dice 个 Die 面骰的属性伤害（Ability 0～5，超自然、永久，像别的属性伤害一样治）、或生命伤害（Ability 6）；Death＝1 施法者死亡（可复活）。效果标签 OW_SACRIFICE。
- 最后发事件 OW_ON_PRECAST，跳过＝失去法术（模块自己的检查）。
- 通过检查的那次施法，法术脚本跑的时候施法者身上 OW_PRECAST_DONE＝法术号；ow_inc 的 OW_PreCastDone() 回 TRUE。PRC 的 X2PreSpellCastCode 可以据此跳过重复的擒抱专注等（要 PRC 那边改脚本）。

### 下个法术加伤（NextSpellDamage）

炼狱后裔的“打击法术”（《惊骇英雄》第 102–103 页：自由动作，下一个法术多“职业等级＋魅力调整值”伤害）一类。两套规则都有。

- 施法者身上整数 OW_NEXT_SPELL_DAMAGE＝多几点；OW_NEXT_SPELL_DAMAGE_UNTIL（有的话）＝规则时间第几秒后作废。脚本可以直接写前者，或用 OW_NextSpellDamage(生物, 数值, 轮数) 两个一起写。
- 施法者第一个有伤害经过引擎的法术（效果带法术号）把它用掉；之后 12 秒内，这个法术对每个目标的第一笔伤害多这么多，伤害类型跟那一笔一样（火焰就是火焰）。每个目标只加一次。
- 没有法术号的伤害（武器、脚本延后下的命令）与治疗不会用掉它。

### 侦测看到的阵营与狡诈魔法（DetectAlignment、CanDivine）

只在 PnP 生效（经典规则照原版）。

- 侦测阵营看到的阵营：生物整数 OW_SHOWN_LC（ALIGNMENT_LAWFUL、_NEUTRAL、_CHAOTIC）、OW_SHOWN_GE（ALIGNMENT_GOOD、_NEUTRAL、_EVIL）＝侦测阵营类法术看到的阵营；0 或填错轴＝真实阵营。只影响侦测：至圣斩、防护邪恶等照旧看真实阵营。摩登大圣的角色面具（《完美恶徒》第 52 页，戴上时由面具脚本写、拿下时清掉）、隐匿阵营（两轴都写 NEUTRAL）、误导术都用它。脚本用 OW_DetectAlignment(看的人, 目标, 轴) 问。
- 狡诈魔法（《完美恶徒》第 118 页，窃运者）：有 fork_subtlemagic 的专长（Base 空＝15）、或生物整数 OW_SUBTLE_MAGIC（1＝15，大于 1＝该数值）的生物，它施的法术被预言法术作用时，预言的施法者要过 1d20＋施法者等级 对 Base＋那个法术的施法者等级。只保护它施的法术（效果的施法者是它、或它造的效果区），不保护它本人与它的魔法物品；它自己的预言不受影响。
- 预言作用于生物本身（不给法术的施法者）时看防侦测（接口 70）：引擎内 C# `ForkDivination.CreatureDifficulty`。
- 脚本用 OW_CanDivine(预言的施法者, 目标, 施法者等级, 法术的施法者)：目标是效果区＝看造它的人；给了法术的施法者＝看目标身上那人施的效果（可传 GetEffectCreator）；都没有＝看目标本人。同一次施法对同一目标、同一施法者只掷一次。引擎内另有 `ForkDivination.SeesEffect`。
- 限制：侦测类法术脚本要自己改成先问这两个函数（PRC 的侦测邪恶、侦测魔法等还没改）；真知术、识破隐形看穿狡诈魔法者施的隐形还没接；物品施放的效果只认得出效果区的。

### 野性共鸣与跟动植物说话（WildEmpathy、NatureTalk）

只在 PnP 生效（经典规则照原版的动物共鸣技能）。

- 野性共鸣（《玩家手册》德鲁伊、游侠）：1d20＋野性共鸣等级＋魅力调整值，照外交的态度表（《玩家手册》第 72 页）改变动物的态度；智力 1～2 的魔兽、野兽也行但 −4。原书要一分钟；赶时间可用整轮动作，−10。同一个人对同一目标一天只能试一次。等级＝德鲁伊等级＋游侠等级＋fork_wildempathy 每列的职业等级（Feat 空＝该职业都有，填了要有该专长），再加各适用列的 Bonus。德鲁伊、游侠或表中职业用动物共鸣技能时，就改掷这个检定。
- 态度存在目标的整数 OW_ATTITUDE（1 敌对、2 不友善、3 漠不关心、4 友善、5 乐于帮忙）；没写时：敌人＝敌对，朋友＝友善，有 OW_DOMESTIC＝漠不关心，其余＝不友善。成功后目标对用的人的声望跟着态度走（0／30／50／80／90）；原本敌对、现在不敌对就停手不打。
- 跟动植物说话：说话的人有整数 OW_TALK_ANIMALS（与动物交谈）、OW_TALK_PLANTS（与植物交谈），或有 fork_naturetalk 的专长（Kind 1 动物、2 植物、3 都可）。动物＝动物与野兽类生物；植物＝种族标签含 Plant 的生物、或有整数 OW_PLANT 的任何物件（树等可放置物）。
- 回答从世界取：附近 30 米的生物（名字×数量、方向）、危险（附近的敌人）、水（区域有 OW_DRY＝没有水）、陷阱（附近设了陷阱的门、可放置物、触发区的方向）。目标或区域的字串 OW_TALK_ 加问题编号（例如 OW_TALK_3）可改写那个回答。敌对、不友善的不回答（“它不理你。”）。
- 脚本用 OW_WildEmpathy(用的人, 目标, 赶时间)、OW_NatureTalk(说话的人, 目标, 问题)。
- 限制：一分钟的施行时间不由引擎卡（技能照原本动作）；驯养动物的协同加值没加；动植物只知道现在附近的东西，不记得“谁什么时候经过”；没有对话介面，要模组用对话或脚本问。

### 吟唱（StartSong、StopSong、SongRefrain 等）

两种规则都生效（原版吟游诗人的吟唱专长照旧；这里是给新吟唱职业与它们的歌用的共用框架）。依据：《玩家手册》吟唱（第 29–30 页）、《完美奥术》乐之追寻者（第 56–60 页）、《崇善之书》星之歌者（第 78–80 页）。

- fork_song：一列一首歌。Pool 次数池（空＝BARDIC）、Feat 要的专长、Level 要的歌唱等级、Perform 要的表演级数、Concentrate（1＝每轮花标准动作，受伤要过专注检定 DC 10＋伤害）、Rounds 最多几轮（0 不限，−1＝歌唱等级轮）、Linger 停了以后效果再留几轮、Range 英尺（0＝30）、Refrain（1＝有副歌）、Script 脚本。
- fork_songpool：Pool、Class、Feat、Uses。有 Class 的列：该职业等级加进这个池的歌唱等级，每级加 Uses（空＝1）次；只有 Feat 的列：有该专长加 Uses 次（例：额外吟唱）。没有列时 BARDIC＝吟游诗人等级。有原版吟唱专长的生物，BARDIC 池就是那个专长的次数（PnP 下其他职业列的等级也加进去，乐之追寻者、星之歌者的“等级与吟游诗人叠加”就是填这里）；其他池记在整数 OW_UNTIL_REST_SONG_ 加池名，休息清掉。
- fork_songfeat：Feat、Kind、Bonus。Kind 1 乐之结合（同时唱两首，一个标准动作同时维持）；2 快步前奏（没在唱别的时，用迅捷动作起唱）；3 延长余韵（Linger 多 Bonus 轮）。
- 起唱花一次与一个标准动作（快步前奏＝迅捷）；耳聋的歌者五分之一会失败（次数照花）；被沉默不能唱。超过能同时唱的数量时，最旧的那首停。
- 停止：歌者从法术位施法（唱歌时不能施法）、被沉默、失去行动能力或死亡、专注歌受伤检定失败、到了轮数、或脚本 OW_StopSong。停止时发事件 OW_ON_SONG_STOP；余韵过后移除歌者做出、标签 OW_SONG_ 加列号的所有效果与效果区。
- 副歌：那首歌正在唱时，迅捷动作（每轮一次）再花一次次数，跑脚本（事件 4）。
- 脚本以歌者为 OBJECT_SELF 跑，先写生物整数 OW_SONG_EVENT（1 开始、2 每轮、3 停止、4 副歌、5 余韵结束）、OW_SONG_ROW、OW_SONG_LEVEL（起唱时的歌唱等级）、OW_SONG_ROUND（第几轮）。效果加成、伤害、对谁有效都由脚本做；对象要“听得到”就用 OW_SongHears。演奏中才有的加值（例：欢乐之歌）在每轮脚本给、或用 OW_SongList 判断。
- 不存档：读档后没有在唱的歌（余韵效果照原本的存档效果留着，标签相同的下次停止才清）。
- 引擎内 C#：`ForkSongs.Changed` 事件（开始、停止时），给状态显示（接口 38／50，在 zh-api 还没并进来）接；`ForkSongs.Songs(w, c)`。
- 限制：歌声不进聆听／隐匿的声音判定（只有 OW_SongHears 的距离与沉默、耳聋）；“表演检定对抗”（死亡挽歌等）由歌的脚本自己掷；状态列显示要等接口 38 并进来再接。

### 专注维持（Concentration）

3.5《玩家手册》p.69–70「持续时间：专注」、p.170。只在 PnP 规则下有；经典规则下 OW_Concentrate 回 0，法术照脚本给的持续时间。

- 法术脚本施放后用 OW_Concentrate 登记：标签（这个法术做出的效果、效果区都带这个标签）、法术与环数、每轮脚本、结束后再留几轮。同时只能维持一个，新的取代旧的（旧的照常结束）。
- 每轮（6 秒）花掉生物的标准动作，并以它为 OBJECT_SELF 跑每轮脚本；跑之前把生物变量 OW_CONC_ROUND 设成第几轮（开始后第一轮＝1）。
- 每次受伤要过专注检定 DC 10＋伤害＋法术环数，失败就结束；被麻痹、震慑、睡着、石化、死亡也结束；脚本用 OW_EndConcentration 主动结束。
- 结束时发事件 OW_ON_CONCENTRATION_END，再过“再留几轮”后，移除施法者做出、带这个标签的所有效果（所有物件上的，连同链接的），以及施法者带这个标签的效果区。
- OW_TakeOverConcentration：由另一个生物接着维持（夺取专注一类），效果不动、结束时照样移除原施法者做出的。
- 记录存在生物的局部变量 OW_CONC 里，随存档保留；读档后轮数重新算。
- 限制：维持中再施法不另作检定（标准动作已被占掉，PnP 回合规则会拦同一轮的另一个标准动作）；剧烈晃动、天气等其他干扰不检定。

### 灵能点、灵能集中、显现选项（Psionics）

《扩展灵能手册》。灵能点与显现只在 PnP 生效；灵能集中两套规则同一个入口。

- 灵能点：显能职业的点数之外，种族栏 ForkPnpPowerPoints、专长表（有该专长就加 Points）、生物变量加点，全部进同一个池，休息回满。没有显能职业也可以有点数。脚本用 OW_PowerPointsOf 查、OW_PowerPointsSpend 扣（不够就不扣、回 FALSE）。
- 灵能集中（第 37 页）：OW_PsionicFocus 问、消耗、取得、失去。状态仍放在 PRC8 的生物变量 PRC_PsionicFocus，经典规则下 PRC8 自己的脚本照常读写；PnP 下休息会失去。睡着、昏迷、死亡时不算集中。取得（3）只有灵能生物能做，整轮动作由脚本自己扣。
- 每次变化发事件：跳过「取得」＝不给；跳过「消耗」＝算已付、集中留着（一次集中付两样的专长用这个）。
- 灵能生物（第 166 页灵能克星等）：种族栏 ForkPsionic＝1、生物变量标记，或 PnP 下有显能职业、有灵能点。
- 显现选项：灵能表的 Choices 指向一张小表（Label 字符串号、Value）；玩家在法术书里选（请求 psi-choice，{spell, value}），没选＝第一行。Augment2＝第二种强化每档点数（请求 psi-augment 的 second）；两种强化连同基本花费不超过显能者等级，第二种用第一种剩下的。
- 迅捷、即时灵能：灵能表 Action 填 Swift 或 Immediate。不排队、不引发借机攻击、不做专注检定，扣动作与点数后当场跑脚本；这一轮没有该动作就拒绝、不扣点。即时的可以在别人的回合用。
- 专长给本职技能：有表上专长的角色，升该职业（Class 空＝任何职业）时把 Skill 当本职技能。只在 PnP。
- 法术书回应：顶层 powerPoints（points、maxPoints、innate；没有点数＝null）与 psionicFocus；灵能条目多 choices、choice、augment2、action。
- 视为某显能职业（宝石龙等）：生物变量 OW_PSI_AS_CLASS（classes.2da 行号＋1）、OW_PSI_AS_LEVEL（视为几级）、OW_PSI_AS_POWERS（字符串，`法术号[:位阶],…`）。没有该职业也照它的表算点数与显能者等级（有职业等级时取高的），清单上的灵能可以显现，NPC 的 AI 也会挑。
- 职业直接给的灵能：资料表 fork_psigrant（Class、Level、Spell、PowerLevel），该职业（或它加显能等级的职业）到这一级就会，不占已知名额；法术书照位阶列出。
- 灵能自己的花费与时间：灵能表 Cost 栏＝基本点数（空＝2×位阶−1）；Action 可填 Swift、Immediate、Move、Free、FullRound（Round 同 FullRound）。整轮的照整轮施法排队，其余不排队当场显现。

### 失效场（NullField）

反魔场、反灵能场之类：OW_NullField(物件, 种类, 半径尺) 让物件（生物、可放置物、地点物件）带一个圆形的场，跟着它移动；区域变量 OW_NULLFIELD 则整个区域都是。只在 PnP 生效。

- 种类：1 魔法、2 灵能、3 两者。模块变量 OW_NULLFIELD_SEPARATE 没设＝魔法与灵能互通（《扩展灵能手册》第 65 页默认），魔法场也挡灵能、灵能场也挡魔法；设 1＝各挡各的。
- 场里施法（不含物品）会被拒绝：「这里魔法无效」；显现灵能同理。已有的效果、召唤生物这里还没处理，由脚本看 OW_ON_NULL_FIELD 自己做。
- 生物进出时发事件 OW_ON_NULL_FIELD（KIND、WAS、ENTERED）。查询用 OW_InNullField。

### 记住的地点（Place）

传送、次元门、位面转移这类“去去过的地方”的法术与异能用：每个生物有一张地点清单，玩家在法术书里挑（请求 place-pick：{pick}＝选第几个、{forget}＝删掉第几个；引擎回 places：picked、places 列表的 index、name、area、here）。

- 记在生物变量：OW_PLACES（个数）、OW_PLACE_ 接序号（字符串 `区域标签|x|y|z|朝向|名字`）、OW_PLACE_PICK（选中的序号＋1）。同名＝取代，最多 200 个。
- 模块变量 OW_PLACES_AUTO 设 1：玩家角色进入区域时自动记下（以区域名字为名）。
- 脚本：OW_PlaceAdd、OW_PlaceRemove、OW_PlacePick、OW_PlacePicked、OW_PlaceCount、OW_PlaceName、OW_PlaceLocation。引擎自己不传送，由法术脚本读出地点再跳。

### 法术射程（fork_spellrange）

PnP 子规则「法术射程」开着时（PHB 第 148 页）：近距＝25 尺＋每两个施法者等级 5 尺，中距＝100 尺＋每级 10 尺，远距＝400 尺＋每级 40 尺。走近目标、延后的超魔、迅捷灵能都用它。经典规则或子规则关掉：照 `ranges.2da`。

- 资料表 fork_spellrange（Spell、Base、PerLevel、Div、Class）给某个法术自己的射程：Base＋PerLevel×（等级÷Div，舍去）尺；Class 有填＝看该职业的等级，空＝施法者等级。例：圣力之矢 400 尺＋每级 40 尺。
- 脚本查射程：OW_SpellRange(生物, 法术, 施法者等级)。

### 升级时换已知法术（ForkSpellSwap）

PHB 3.5 术士 4 级起每逢偶数级、吟游诗人 5 级起每 3 级，可把一个已知法术换成同环的另一个，被换的法术要比能施展的最高环低两环以上。`classes.2da` 的 ForkSpellSwap 栏写 `起始级:每几级:低几环`（例：窃法者 `12:3:2`；“每几级”0＝只有起始级一次，“低几环”省略＝2）。写了栏的职业两套规则都生效；没写时术士（`4:2:2`）、吟游诗人（`5:3:2`）只在 PnP 生效。只对有已知法术表的职业有效。

- 升级请求多两个字段：`spellSwapForget`、`spellSwapLearn`（spells.2da 行号，都不给＝不换）。升级计划回 `spellSwap.known`（各环可放弃的）、`spellSwap.choices`（各环可改学的）；这一级新学的法术不能当场换掉。
- 等级记录（LvlStatList）多 `OwSwapLevel`、`OwSwapOut`、`OwSwapIn`；降级时换回来，合法角色检查认得。
- 限制：客户端升级画面还没有这一页，要等界面做了玩家才选得到；NPC 自动升级不换。

### 进阶职业加施法等级（ForkCastAdvance、CastAdvance）

3.5 的“既有施法职业 +1 级”每级只加**一个**职业，由玩家选。`classes.2da` 的 ForkCastAdvance 栏写 `1` 的进阶职业在 PnP 下照此办；写 `1:N` 还要求被加的职业已能施展 N 环法术。哪几级有加、限奥术或神术，照旧看 ArcSpellLvlMod／DivSpellLvlMod（或 ArcCastProg／DivCastProg）：两栏都有＝奥术神术都可选。没写这一栏、或经典规则：照旧，第一个奥术职业与第一个神术职业两边都加。

- 升级请求多一个字段 `castAdvance`（classes.2da 行号）。不给时引擎自己选：只有一个符合就选它，多个就选施法者等级最高的。升级计划回 `castAdvance.choices`（可选的职业，施法者等级高的在前）与 `castAdvance.chosen`。
- 被选的职业：施法者等级、法术位随之增加；有已知法术表的（术士、吟游诗人等）当场照它的表多学法术，学进该职业；之后它自己升级也从加过的那一行往下算。法术书职业不因此多抄法术。
- 等级记录多 `OwCastAdvance`（被加的职业）；降级时收回等级与当级学的法术。旧角色没有这一栏的级数照旧算（加给第一个同类职业，不补学法术），合法角色检查不会因此判不合法。
- `OW_CastAdvance(生物, 进阶职业, 施法职业)`＝照选择加了几级。引擎内另有 `CreatureRules.LastCastAdvance`（该进阶职业最近一级加给谁，额外法术位之类跟着它）、`CastAdvanceTargets`、`CasterLevelSources`。
- 奥术、神术各加一个（秘术神使、奥法圣职者）：栏写 `2`，两套规则都照此办。升级请求另有 `castAdvanceDivine`（神术那一个），计划回 `castAdvanceDivine.choices`、`castAdvanceDivine.chosen`；等级记录多 `OwCastAdvanceDiv`。没给就各选施法者等级最高的。
- 限制：客户端升级画面还没有选项，目前都是引擎自动选；“要先会某个法术”的条件没有做。

### 职业自己表以外的法术、额外已知法术与额外法术位（fork_spelllist、fork_spellpick、fork_extraslot）

两套规则都生效。一个法术在某职业的哪一环：先看职业自己的表（SpellTableColumn），再看 fork_spellaccess，最后看下面这些；施法、学法术、准备法术都认。

- 加进法术表：fork_spelllist 一行＝有 Feat（可空）且 Class 到 MinLevel 级（可空）时，Spell 以 SpellLevel 环进到 ToClass 的表。ToClass＝classes.2da 行号、`ARCANE`、`DIVINE`、`ADVANCED`（Class 那一行加施法等级的职业）或空（任何施法职业，显能职业除外）。同一法术有多行取最低环。
- 领域当法术表：classes.2da 的 ForkDomainList 写 `1` 或 `2`＝这职业的法术表就是所选领域的法术（domains.2da 的 Level_1～Level_9，按领域里的环），PickDomains 只选这么多个领域（写 `1` 时 Domain2＝−1）。神圣十字军一类。
- 额外已知法术：fork_spellpick 一行＝升 Class 到 Level 级（Level 空＝每级），有 Feat（可空）时，多学 Count 个法术。学进 ToClass（写法同上；空＝这一级 CastAdvance 选的，否则 Class 加施法等级的，否则施法者等级最高的）。从 Lists 里挑：spells.2da 的栏名用空格或逗号隔开，`OWN` 或空＝学的职业自己的表，`*`＝所有职业的表；不超过 MaxLevel（可空）与能施展的最高环。School（学派字母，可多个）、Descriptor（prc_spells.2da 描述子，十六进制位）写了就只能挑符合其一的。职业表外的法术按它在各表里最低的环学，之后一直算在这个职业的表里（生物字符串变量 OW_SPELLPICK_ 接职业行号，`法术号:环 …`）。地狱裔、崇高秘法师一类。
- 额外法术位：fork_extraslot 一行＝升 Class 到 Level 级时，给一个能施展 MinSpellLevel 环的施法职业 Count 个额外法术位（奥术职业有填 CountArcane 就用它），每个位放哪一环由玩家选，不超过能施展的最高环；HighestOnce＝`1` 时最高环只能放一个。第一次选定哪个职业之后就固定（整数变量 OW_EXTRASLOT_FOR_ 接 Class 行号）；选的环记在字符串变量 OW_EXTRASLOT_ 接职业行号（`环 环 …`）。法术位明细（Breakdown）多一个 `chosen`。奇术师一类。
- 法术书职业的自发施法：classes.2da 的 ForkSpellbookSpont＝`1`、没有已知法术表、MemorizesSpells＝0 的职业像法师一样有法术书、升级抄法术，但像术士一样不用准备、用法术位直接施展。ForkBookFirst 填了＝1 级时法术书里的 1 环法术数（不填＝3＋属性调整值）。眼魔法师一类；施法者等级加倍照旧用 CLMultiplier。
- 加上其他职业的施法者等级：classes.2da 的 ForkCasterOthers＝N（大于 0）时，这职业的施法者等级（已有等级时）再加上其他施法职业施法者等级总和÷N。和平使徒一类（写 `2`）。
- 升级请求多 `extraSpells`（每个 fork_spellpick 选项一组法术号，依计划顺序）、`extraSlotClass`（拿额外法术位的职业）、`extraSlots`（每个位的环）。升级计划回 `extraSpells`（learnInto、count、maxLevel、choices＝各环可选）、`extraSlots`（target、targets、fixed、count、maxLevel、highestOnce）、`domainCount`。错误代码 `extra-spells`、`extra-slots`。
- 限制：降级时不收回额外已知法术与额外法术位，等级记录（LvlStatList）也不记；奇术师的额外灵能点、崇高秘法师 5 级“视为已知”的圣化法术没有做；客户端升级画面还没有这几页，NPC 自动升级不选。

### PRC 脚本的豁免难度（PRC_DC_BASE_OVERRIDE）

PRC 的 `PRCGetSaveDC` 自己查法术环数：脚本里写死的几个 spells.2da 栏，其余查 `cls_spell_*` 表。用自己的 spells.2da 栏（classes.2da 的 SpellTableColumn）又没有 `cls_spell_*` 表的职业，PRC 会算成 0 环。这类职业的法术跑冲击脚本时，引擎把自己算的难度放进施法者的 `PRC_DC_BASE_OVERRIDE`（PRC 留给模块的变量，PRC 仍会再加它自己的专长与目标修正），脚本跑完拿掉；两套规则都做。模块自己设了 `PRC_DC_BASE_OVERRIDE` 或 `PRC_DC_TOTAL_OVERRIDE`、或是物品施放，引擎不动。

- 限制：只有冲击脚本本身看得到；延迟指令、区域效果的心跳请用 OW_CastDC。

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
| `OW_COMPANION_RACE` | 引擎写在动物伙伴身上：兼魔宠（魔法兽）之前的种族（racialtypes 列号），供无害法术判定，脚本只读 |
| `OW_DRUIDARMOR_UNTIL` | 引擎写在生物身上：PnP 受 `fork_stack` DRUIDARMOR 限制的人脱下金属甲或金属盾时设为 `GameClock.TotalHours`＋24；到那个游戏小时前仍失去神术与自然能力（PHB p.35）。脚本可读，设 0 立刻恢复 |
| `OW_DELIVER_TOUCH` | 主人身上（脚本设）：1＝COMPFAMILIAR 的动物伙伴代送接触法术（PHB p.53）。主人对别的生物施射程 T 的法术、伙伴在 2.5 米内时，伙伴成为发出者（标签 `OW_DELIVER_TOUCH`）握住电荷：敌对法术就去攻击目标，其他走到目标身边送出；送出前主人再施任何法术电荷消失。两套规则相同 |
| `OW_NONLETHAL` | 累计的非致命伤害；同名**效果标签**＝这份伤害算非致命 |
| `OW_NONLETHAL_SUB` | 非致命替换开关 |
| `OW_SUDDEN_META` `OW_INSTANT_META` | 等着套到下一个法术的超魔 |
| `OW_PSI_AUGMENT` | 每次灵能多花的点数 |
| `OW_PSI_ML` `OW_PSI_LEVEL` `OW_PSI_AUGMENT_USED` | 引擎写给灵能脚本：显能者等级、位阶、实际强化 |
| `OW_PSI_AUGMENT2` | 每次灵能第二种强化多花的点数 |
| `OW_PSI_AUGMENT2_USED` | 引擎写给灵能脚本：第二种强化实际用的点数 |
| `OW_PSI_CHOICE` | 引擎写给灵能脚本：这次显现选的 Value（没有选项＝0） |
| `OW_PSI_PICK_` | 后接灵能的法术号：该灵能选定的 Value |
| `OW_PSI_BONUS` | 生物变量：额外的灵能点上限 |
| `OW_PSIONIC` | 生物变量：非 0＝算灵能生物 |
| `OW_PSI_AS_CLASS` | 生物变量：视为哪个显能职业（classes.2da 行号＋1） |
| `OW_PSI_AS_LEVEL` | 生物变量：视为该职业几级 |
| `OW_PSI_AS_POWERS` | 生物变量，字符串：视为该职业时会的灵能，`法术号[:位阶]` 用逗号隔开 |
| `OW_SPELLPICK_` | 生物，字符串：后接职业行号＝从表外学到、算进这个职业表的法术，`法术号:环` 用空格隔开（引擎写） |
| `OW_EXTRASLOT_` | 生物，字符串：后接职业行号＝选给这个职业的额外法术位的环，用空格隔开（引擎写） |
| `OW_EXTRASLOT_FOR_` | 生物：后接给额外法术位的职业行号＝固定给哪个职业（引擎写） |
| `OW_NULLFIELD` | 物件或区域：1 魔法、2 灵能、3 两者失效的场。由 `NullField` 写；区域上设＝整个区域 |
| `OW_NULLFIELD_FEET` | 物件，浮点：场的半径（尺，没设为 10） |
| `OW_NULLFIELD_SEPARATE` | 模块：1＝魔法场只挡魔法、灵能场只挡灵能 |
| `OW_ON_NULL_FIELD` | NWNX 事件，对象＝生物：KIND（1 魔法、2 灵能）、WAS（之前在不在）、ENTERED（1 进入、0 离开） |
| `OW_PLACES` | 生物：记住的地点个数 |
| `OW_PLACE_` | 生物，字符串：后接序号（0 起）＝一个地点 `区域标签\|x\|y\|z\|朝向\|名字` |
| `OW_PLACE_PICK` | 生物：选中的地点序号＋1，0＝没选 |
| `OW_PLACES_AUTO` | 模块：1＝玩家角色进区域时自动记下 |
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
| `OW_ITEM_CL` | 物品：物品自己的施法者等级（`ItemSpellInfo` 的 ItemCasterLevel） |
| `OW_DETECT_THICK` | 区域或模块，浮点：多厚的墙（米）挡住侦测类法术；0＝任何墙都挡 |
| `OW_DETECT_BLOCK` | 门或可放置物：1＝挡住侦测类法术，2＝永不挡 |
| `OW_TURN_LEVELS` `OW_TURN_CL` `OW_TURN_ONE` `OW_TURN_UNTIL` `OW_TURN_TAG` `OW_TURN_OFF` | 生物：法术反转的池（剩余法术等级、施法者等级、只挡一个、到期的游戏秒、标签字符串、共鸣后失效到何时）。由 `SpellTurning` 写，随存档保留；脚本只读 |
| `OW_ON_SPELL_TURNED` | NWNX 事件（无 BEFORE／AFTER），对象＝有反转的生物：SPELL_ID、CASTER、SPELL_LEVEL、LEVELS_TURNED、PARTIAL、TAG。跳过＝这个法术不反转、不扣池 |
| `OW_ON_SPELL_EMITTER` | NWNX 事件（无 BEFORE／AFTER），对象＝施法者：EMITTER、SPELL_ID、TARGET、TOUCH、TAG。跳过＝这次照常从施法者放 |
| `OW_ON_SPELL_EMITTER_END` | NWNX 事件，对象＝施法者：EMITTER、TAG、REASON（used、expired、gone、cleared、replaced） |
| `OW_ON_HELD_CHARGE` | NWNX 事件，对象＝持有者：CASTER、SPELL_ID、TARGET、TAG。跳过＝电荷继续握着 |
| `OW_LONGCAST_LEFT` `OW_LONGCAST_SPELL` | 生物：长施法还剩几秒（进位）、是哪个法术。引擎写，结束或中断就清；脚本只读 |
| `OW_LONGCAST_AUTO` | 生物或模块：1＝长施法能快转时自动快转 |
| `OW_ON_LONG_CAST` | NWNX 事件（无 BEFORE／AFTER），对象＝施法者：SPELL_ID、FEAT_ID、SECONDS、CAN_SKIP。跳过＝照原来的秒数放 |
| `OW_CONT_TAGS` `OW_CONT_` | 生物，字符串：身上存着的触发法术的标签（用 `\|` 隔开）。每个标签另有一个字符串存内容，名字是 OW_CONT_ 接上标签。引擎写，脚本只读，用 `ContingencyInfo` 查 |
| `OW_ON_CONTINGENCY` | NWNX 事件（无 BEFORE／AFTER），对象＝身上存着法术的生物：TAG、SPELL_ID、CONDITION（脚本主动放＝0）。跳过＝不放、继续留着 |
| `OW_CONC` | 生物，字符串：正专注维持的法术（引擎写，脚本只读，用 `ConcentrationTag`、`ConcentrationSpell` 查） |
| `OW_CONC_ROUND` | 生物：专注维持到第几轮，每轮脚本跑之前由引擎写 |
| `OW_ON_CONCENTRATION_END` | NWNX 事件（无 BEFORE／AFTER），对象＝维持的生物：TAG、SPELL_ID、REASON（1 脚本结束、2 专注检定失败、3 失去行动能力、4 被新的取代、5 死亡）。不能跳过 |
| `OW_INTERF_TAGS` `OW_INTERF_` | 物件，字符串：身上的施法干扰光环标签（用 `\|` 隔开），每个标签另有一个字符串存内容。引擎写，脚本只读 |
| `OW_WARD_TAGS` `OW_WARD_` | 物件，字符串：身上的不能进入范围标签（用 `\|` 隔开），每个标签另有一个字符串存内容。引擎写，脚本只读 |
| `OW_WARD_TAG` `OW_WARD_OWNER` | 生物：范围的进入脚本跑的时候，引擎写的范围标签（字符串）与拥有者（物件） |
| `OW_ON_WARD_INSIDE` | NWNX 事件（无 BEFORE／AFTER），对象＝被挡的生物新出现在范围里：TAG、OWNER。不能跳过 |
| `OW_SENSE_SPELLS` | 生物，整数：感知范围（尺）。范围内有人用了它那组法术（fork_sensespell）或被跳跃移动时它会感知到，不需视线（蓝宝石龙“感知传送”）。两套规则都有 |
| `OW_SENSE_GROUP` | 生物，字符串：感知 fork_sensespell 的哪一组；空＝TELEPORT |
| `OW_SENSE_EVENT` | 生物，整数：感知到时跑它 OnUserDefined 的事件号；没设＝7310 |
| `OW_SENSE_JUMP_FT` | 模块，整数：同区域跳跃超过几尺才算（没设＝10） |
| `OW_SENSED_BY` `OW_SENSED_SPELL` `OW_SENSED_AT` | 生物：引擎写，最后感知到的施法者或被移动者（物件）、法术号（−1＝跳跃）、地点 |
| `OW_ON_SENSE_SPELL` | NWNX 事件（无 BEFORE／AFTER），对象＝感知到的生物：CASTER、SPELL_ID（−1 跳跃）。不能跳过 |
| `OW_COND` | 效果的第 4 个字符串：`OW_COND:状态名\|难度\|豁免`，引擎标的状态（着迷、不适）。脚本不要改 |
| `OW_ON_FASCINATION_END` | NWNX 事件（无 BEFORE／AFTER），对象＝着迷结束的生物：REASON（DAMAGE、ATTACK、SPELL、THREAT、SCRIPT）、BY。不能跳过 |
| `OW_SHAPE` | 区域效果的第 4 个字符串（跟 `OW_HIDE` 等标记用 `~` 隔开）：`OW_SHAPE:C\|半径`、`OW_SHAPE:R\|长\|宽`、`OW_SHAPE:G\|边长\|方格`（米），OW_ShapeAreaOfEffect 写。脚本不要自己拼 |
| `OW_HIDE` | 区域效果的第 4 个字符串：`OW_HIDE:搜索难度`（跟 `OW_SHAPE` 等标记用 `~` 隔开），OW_HideAreaOfEffect 写。脚本不要自己拼 |
| `OW_ABSORB` | 区域效果的第 4 个字符串：`OW_ABSORB:剩下的吸收量`（跟 `OW_SHAPE` 等标记用 `~` 隔开），OW_ShieldAreaOfEffect 写。脚本不要自己拼 |
| `OW_Effect` | 存档 GIT 区域效果清单（AreaEffectList）里放在地点上的区域：放它的那个效果（引擎写，读档时用来放回） |
| `OW_AbsorbLeft` | 同上：共用吸收罩剩下的吸收量（引擎写） |
| `OW_EMPATHIC_LINK` | 主人身上局部整数：1＝有情感联结（见“魔宠的联结”） |
| `OW_SPEAK_MASTER` | 随从身上局部整数：1＝说话只有主人听得懂 |
| `OW_SPEAK_KIND` | 生物局部整数：能交谈的种族类型，或 1000＋外观编号 |
| `OW_SPEAK_KIND_APPEARANCE` | ow_inc 常数 1000：OW_SPEAK_KIND 写外观时加上的数 |
| `OW_ON_EMPATHIC_LINK` | NWNX 事件（随从身上）：MASTER、REASON（HURT、CHARMED、DOMINATED、FRIGHTENED、FAR）；跳过就不给主人提示 |
| `OW_ABILITY_DC_` | 生物变量前缀（int）：后接特殊能力名，加在该能力的豁免 DC 上 |
| `OW_ABOLETH_SLIME` | 生物变量（int）：变形黏液，1＝转变中，2＝已转变（引擎写） |
| `OW_ABOLETH_SLIME_LEFT` | 生物变量（float）：转变完成或下次离水伤害还剩几秒（引擎写） |
| `OW_SLIME_MOIST` | 生物或区域变量（int）：1＝保持湿润，已转变者不受离水伤害 |
| `OW_ON_ABOLETH_SLIME` | NWNX 事件（染上的生物身上）：STAGE（AFFLICTED、TRANSFORMED、DRY、CURED）、BY；跳过 DRY 就不扣血 |
| `OW_CRAFT_COST_` | 生物变量前缀（int）：后接制造种类，制造花费的百分比 |
| `OW_ABILITY_SLIME` | ow_inc 常数 "SLIME"：变形黏液的能力名 |
| `OW_CRAFT_ABOLETH_GLYPH` | ow_inc 常数 "ABOLETH_GLYPH"：底栖魔鱼符印的制造种类 |
| `OW_SLIME_NONE` | ow_inc 常数 0：没有变形黏液 |
| `OW_SLIME_TRANSFORMING` | ow_inc 常数 1：转变中 |
| `OW_SLIME_TRANSFORMED` | ow_inc 常数 2：已转变 |
| `OW_ON_INTERFERE` | NWNX 事件（无 BEFORE／AFTER），对象＝被干扰的生物：TAG、SOURCE、KIND（1 施法、2 表演）、SPELL_ID、DC。跳过＝这次不干扰 |
| `OW_CAST_TARGETS` | 施法者，字符串：脚本给下一次施法指定的目标（物件号用 `\|` 隔开），施法开始时引擎取走。用 `QueueCastTarget` 写 |
| `OW_PRECAST_OFF` | 模块：1＝关掉引擎自己的施法前检查（见“施法前检查”） |
| `OW_PRECAST_DONE` | 施法者：通过引擎施法前检查的那次施法，法术脚本跑的时候＝法术号，跑完拿掉。用 `OW_PreCastDone()` 问 |
| `OW_ON_PRECAST` | NWNX 事件（无 BEFORE／AFTER），对象＝施法者：SPELL_ID、CLASS、LEVEL、TARGET。跳过＝失去法术 |
| `OW_NEXT_SPELL_DAMAGE` `OW_NEXT_SPELL_DAMAGE_UNTIL` | 施法者，整数：下一个造成伤害的法术对每个目标多几点；到期的规则时间（秒，0 或没有＝用掉为止）。第一个造成伤害的法术用掉。用 `NextSpellDamage` 写（见“下个法术加伤”） |
| `OW_SHOWN_LC` `OW_SHOWN_GE` | 生物：侦测阵营看到的阵营（ALIGNMENT_* 常数；0＝真实阵营）。只在 PnP（见“侦测看到的阵营与狡诈魔法”） |
| `OW_SUBTLE_MAGIC` | 生物：狡诈魔法，1＝难度 15＋法术的施法者等级，大于 1＝以该数值代替 15 |
| `OW_ATTITUDE` | 生物：对野性共鸣的态度，1 敌对～5 乐于帮忙（见“野性共鸣与跟动植物说话”） |
| `OW_DOMESTIC` | 生物：家养动物，没写态度时算漠不关心 |
| `OW_TALK_ANIMALS` `OW_TALK_PLANTS` | 生物：能跟动物、植物说话（与动物交谈、与植物交谈） |
| `OW_PLANT` | 任何物件：算植物，能被与植物交谈问话 |
| `OW_TALK_` | 动植物或区域：字串 OW_TALK_ 加问题编号（1～4），改写跟动植物说话的那个回答 |
| `OW_EMPATHY_` | 生物：OW_EMPATHY_ 加用的人的物件编号，那人最后一次对它野性共鸣的游戏日＋1（内部用，一天一次） |
| `OW_SONG_EVENT` `OW_SONG_ROW` `OW_SONG_LEVEL` `OW_SONG_ROUND` | 生物：歌的脚本跑之前由引擎写（见“吟唱”） |
| `OW_SONG_` | 效果标签前缀：OW_SONG_ 加歌的列号，余韵结束时移除 |
| `OW_UNTIL_REST_SONG_` | 生物：OW_UNTIL_REST_SONG_ 加次数池名，今天用掉几次（休息清掉） |
| `OW_ON_SONG_STOP` | NWNX 事件（无 BEFORE／AFTER），对象＝歌者：ROW、REASON（1 脚本、2 被新的取代、3 施法、4 被沉默、5 失去行动能力、6 专注检定失败、7 到了轮数、8 死亡）。不能跳过 |
| `OW_COMPONENT_` | 生物：OW_COMPONENT_ 加种类（ARCHON、CELESTIAL、ELADRIN、GUARDINAL）＝1，施法成分上算这种天界生物（见“施法前检查”） |
| `OW_ABSTAIN_BROKEN` | 生物：不为 0＝破了节制，带节制成分的法术不能施放（模块脚本设、清） |
| `OW_SACRIFICE` | 效果标签：圣化法术牺牲造成的属性伤害 |
| `OW_HEALABLE` | 效果标签（TagEffect）：治疗法术（spells.2da 标签 Cure_*、Heal、Mass_Heal，以及 fork_healspells 列的）落在物件上（EventSpellCastAt 送到）时，引擎移除它身上带这个标签的效果。两套规则都有（尖石术、刺藤术的减速一类） |
| `OW_ON_PSIONIC_FOCUS` | NWNX 事件（无 BEFORE／AFTER），对象＝该生物：CHANGE（gain、expend、lose）。跳过 gain＝不给；跳过 expend＝算已付、集中留着 |

## 变量：内部

引擎自己记账，或给客户端、诊断用。

`OW_PNP_OFF`（模块：关掉的 PnP 子规则，World.PnpRules.cs） `OW_MANEUVERS_MOVED` `OW_DEATH_PANEL` `OW_DEATH_PANEL_HELP`
`OW_Barred1` `OW_Barred2` `OW_COOP_BY` `OW_COOP_META` `OW_COOP_UNTIL` `OW_TRIGGER_META`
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
`OW_FLY_STATE` `OW_FLY_DAY` `OW_FLY_SECS` `OW_DIVE_AC` `OW_ITEM_DAMAGE` `OW_TOTAL_DEFENSE` `OW_FIGHT_DEFENSIVELY` `OW_CHARGE_AC`
`OW_GRANTS` `OW_PERF`（环境变量）

## 资料表

| 表 | 栏位 | 用途 |
|---|---|---|
| `fork_optional` | ModelHak TableHak Table From To | 有装别的包时借用它的模型 |
| `fork_magic` `fork_class_magic` | Race Feat Local Kind Descriptor Subschool School Caster CasterRace CapToLevel Bonus | 按描述子加减施法者等级与豁免 |
| `fork_metamagic` | Meta Feat Cost Name | 新增的超魔（Meta 从 64 起） |
| `fork_metacut` | Feat Meta Cut | 专长减少的超魔升阶 |
| `fork_metaquick` | Feat Meta | 有这个专长时，自发施法加上 Meta 里的超魔不再变成整轮动作（PnP 子规则「超魔」开着时；Meta 可多位相加） |
| `fork_autometa` | Feat Meta MaxLevel | 免升阶的超魔 |
| `fork_spellaccess` | Feat Column | 可学另一张法术表的法术 |
| `fork_spelllist` | Feat Class MinLevel Spell SpellLevel ToClass | 把法术以某环加进施法职业的表（见“职业自己表以外的法术”） |
| `fork_spellpick` | Class Level Feat Count ToClass School Descriptor Lists MaxLevel | 升级时多学的已知法术，可从别的表挑 |
| `fork_extraslot` | Class Level Count CountArcane MinSpellLevel HighestOnce | 升级时给一个施法职业的额外法术位，环由玩家选 |
| `fork_banschool` | Feat School NoCast | 专长放弃的学派 |
| `fork_pickone` | Class Level Feat School | 该级必须从中选一个专长 |
| `fork_abiluses` | Feat Base Ability | 每日次数＝Base＋属性调整值 |
| `fork_levelUses` | Feat Class Mult Add Div | 每日次数随职业等级 |
| `fork_stack` | Class What Base Match | 职业等级叠到别的职业给的东西：COMPANION 动物伙伴等级、FAMILIAR 魔宠等级、COMPFAMILIAR 动物伙伴兼魔宠、FEATS（Base 职业按等级给、Label 含 Match 的专长，按两者等级和发放）、DRUIDARMOR（PnP 穿金属甲或拿金属盾失去神术与自然能力；金属盾＝物品 `OW_METAL`＝1，没设时小盾、大盾算（原书的轻钢盾、重钢盾），塔盾与 `OW_METAL`＝-1 不算；脱下后再 24 游戏小时（生物局部整数 `OW_DRUIDARMOR_UNTIL`＝到哪个 `GameClock.TotalHours`）；Base 填职业就只挡那个职业的法术，`****` 挡全部神术；玩家穿上违规的身甲或盾时提示）。COMPFAMILIAR 的动物伙伴算魔法兽，主人对它施无害法术（HostileSetting 不是 1）时 `GetRacialType` 回原本的种类；主人升级时在场的动物伙伴立刻更新，PnP 在场的魔宠离开；主人设 `OW_DELIVER_TOUCH` 时伙伴代送接触法术。另：PnP 动物伙伴等级＝德鲁伊等级＋巡林客等级的一半（PHB p.48），经典取两者较高（原版） |
| `fork_asf` | Feat MaxAC Metal | 专长免除身甲的奥术失败率（AC 至多 MaxAC；Metal 1 才含金属甲） |
| `fork_classfeat` | Feat Class | 专长强度看哪个职业的等级 |
| `fork_commonfeat` | Feat | 有职业等级的生物都有的专长 |
| `fork_domfeat` | Feat Level | 要能施该环法术才可用 |
| `fork_foe` | Feat Group Race Appearance Bonus Skills Damage RangedFeet SpellPen | 天敌类加值；SpellPen＝对这类生物的法术抗力检定加值（两套规则都有，同组取最高、不同组相加） |
| `fork_weaponends` | BaseItem Size End NumDice Die CritMult Type | 双头武器两端不同的伤害、重击倍数与类型（PnP；按持用者体型） |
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
| `fork_powers` | Spell Script Augment Augment2 Choices Action Cost | 有脚本的灵能。Augment2＝第二种强化每档点数；Choices＝选项表名（Label Value）；Action＝Swift、Immediate、Move、Free、FullRound（空＝标准动作）；Cost＝基本点数（空＝2×位阶−1）。后四栏可不填 |
| `fork_psigrant` | Class Level Spell PowerLevel | 职业到这一级直接会的灵能，不占已知名额（PowerLevel 空＝灵能表的位阶；只在 PnP 读） |
| `fork_psifeats` | Feat Points | 有该专长就多这么多灵能点（只在 PnP 读） |
| `fork_featskills` | Feat Class Skill | 有该专长时，升该职业把这项技能当本职（Class 空＝任何职业；只在 PnP 读） |
| `fork_natural` | Race Name BaseItem Count NumDice Die Secondary Armed | 种族的爪、啮咬等天生武器（PnP）；Armed＝手持武器时还能用几次 |
| `fork_race_pnp` | Race Feat Op | PnP 下种族专长增减 |
| `fork_race_uses` | Race Feat PerHD（选填 Uses） | PnP 下种族专长的每日次数：Uses 取代原次数，PerHD 随生命骰增加 |
| `fork_subtype` | Subtype Appearance | 元素子类 |
| `fork_terrain` | Tileset Terrain | 地砖集当作哪种地形 |
| `fork_itemhp` | BaseItem Hardness HP | 物品的硬度与生命值（击破） |
| `fork_maneuver` | Feat Spell Kind | 哪个专长、或选单专长的哪个选项（Spell）是哪个战斗动作（Kind 含 BullRush Overrun Charge ChargeBullRush ImprovedBullRush ImprovedOverrun） |
| `fork_weaponuse` | BaseItem Trip Disarm Drop | 武器可否绊摔、卸除加值、被反绊时可否丢下 |
| `fork_stable` | Race Feat Bonus | 特别稳固的种族或专长（抵抗绊摔等） |
| `fork_defend` | Class MinLevel | 防御式战斗与全力防御加上等级的职业 |
| `fork_detect` | Tileset Thickness | 该地块集多厚的墙（米）挡住侦测类法术；没列＝0.3 |
| `fork_feataction` | Feat Sub Cost Local LocalCost | 使用专长花什么动作（只在 PnP 读）。Sub＝子选项（`****`＝专长本身，或没有自己那一行的子选项）；Cost＝Standard、Move、Swift、Immediate、Free、FullRound；Local、LocalCost 可不填：使用者身上这个整数变量不为 0 时改用 LocalCost（按下去那一刻读，在专长脚本跑之前）。Free、Swift、Immediate 的专长不排队、不打断正在做的事：先记掉本轮的动作再当场生效（附带的法术瞬发、不走近目标），玩家点、快捷栏、`ActionUseFeat` 都一样；本轮那种动作已用掉就拒绝，不扣次数；回合制里别人的回合只有 Immediate 能用。其余消耗照旧排队，开始时记那种动作。近战攻击类专长不受这张表影响。脚本里不要再自己记 OW_SwiftActionUsed 等，否则会算两次 |
| `fork_spellrange` | Spell Base PerLevel Div Class | 法术自己的射程（尺）：Base＋PerLevel×（等级÷Div）；Class 空＝施法者等级（只在 PnP、子规则「法术射程」开着时读） |
| `fork_healspells` | Spell | 另外算作治疗法术的法术号（落地时清掉 OW_HEALABLE 效果）；原有的 Cure_*、Heal、Mass_Heal 不必列 |
| `fork_spellcomp` | Spell Gold XP | 法术的昂贵材料成分（金额，法器不算）与经验成分；打造卷轴、药水、魔杖的价格要加上（C# `SpellTable.ComponentGold`、`ComponentXp`）。没列的法术＝0 |
| `fork_abilityfocus` | Feat Ability Bonus | 能力专攻：有该专长时给特殊能力 Ability（名字自定，如 SLIME、ENSLAVE）的豁免 DC 加 Bonus（空＝2）（C# `ForkAboleth.DcBonus`） |
| `fork_craftcost` | Feat Kind Percent | 有该专长时制造 Kind（如 ABOLETH_GLYPH）的金币与经验变成 Percent%，多个相乘（C# `ForkAboleth.CostPercent`） |
| `fork_castshift` | Feat | 真龙的“神圣转变”专长（《龙族大全》龙族神职 1 级）：有其中一个，fork_dragon 的 Caster 栏（按年龄的术士施法者等级）改加到它第一个神术施法职业。没有转变：有术士等级就加到术士；没有术士等级就用龙族种族职业（classes.2da 第 18 列）施法——模块要给那一列术士的 SpellCaster、SpellGainTable、SpellKnownTable、SpellTableColumn、SpellcastingAbil、MemorizesSpells、Arcane、CanCastSpontaneously。第 18 列自己的等级（龙的生命骰）不算施法者等级，表里没有的龙用它施不了法。第一次升术士时第 18 列已学的法术搬到术士；长龙生命骰到新年龄那一级当场补已知法术（C# `ForkExtraCasterLevels`） |
| `fork_subtlemagic` | Feat Base | 狡诈魔法：有该专长的生物施的法术，预言要过 1d20＋施法者等级 对 Base（空＝15）＋那个法术的施法者等级（只在 PnP 读） |
| `fork_wildempathy` | Feat Class Bonus | 野性共鸣：Class 的职业等级算进野性共鸣等级（Feat 空＝都算，填了要有该专长），Bonus 加到检定（只在 PnP 读） |
| `fork_naturetalk` | Feat Kind | 有该专长就能跟动物（Kind 1）、植物（2）或两者（3）说话 |
| `fork_song` | Label Pool Feat Level Perform Concentrate Rounds Linger Range Refrain Script | 吟唱：一列一首歌（见“吟唱”） |
| `fork_songpool` | Pool Class Feat Uses | 吟唱次数池：职业等级相加成歌唱等级与每日次数，专长加次数 |
| `fork_songfeat` | Feat Kind Bonus | 吟唱专长：1 同时唱两首，2 迅捷起唱，3 余韵多 Bonus 轮 |
| `fork_component` | Spell Component Ability Dice Die Death | 《崇善之书》法术的特殊成分（一个法术可多列）：ARCHON、CELESTIAL、ELADRIN、GUARDINAL＝只有这种生物能施放；ABSTINENCE 节制；SACRIFICE 牺牲（Ability 0～5 属性、6 生命，Dice 个 Die 面骰；Death 1＝死亡）。只有 PnP（C# `ForkSpellRites`） |
| `fork_compcaster` | Component Race Class Level Feat | 谁在施法成分上算哪种天界生物：填了的栏都要符合（Class 的等级至少 Level） |
| `fork_sensespell` | Group Spell | 感知法术的分组：哪些法术（法术脚本生效时，施法者在范围内）算这组；Spell −1＝这组也感知跳跃（JumpToLocation、传送） |
| `fork_casttime` | Spell Feat Seconds Skip Local | 施法时间比一轮长的法术与专长（只在 PnP 读）。Spell＝spells.2da 行号，或 Feat＝专长号（该专长放的法术）；Seconds＝施法时间（秒，10 分钟＝600）；Skip＝1 可在安全处快转；Local（可选，字符串）＝填了的列只在施法者这个整数局部变量不为 0 时才算，否则当没这列（例如召回失去的动物伙伴要 24 小时：`Local` 填 OW_COMPANION_LOST） |
| `fork_splvl_pnp` `fork_splvl_30` | SpellID Class Level | 桌面规则下法术在各职业的环级与 spells.2da 不同的地方（Class＝classes.2da 行号、Label 或 spells.2da 栏名；Level `****`＝该职业没有）；3.0 表在 `OW_RULES_30` 时先看 |
| `fork_dom_pnp` `fork_dom_30` | Domain Level SpellID | 桌面规则下领域在各环给的法术与 domains.2da 不同的地方（Domain＝domains.2da 行号或 Label；Level 1–9；SpellID `****`＝该环没有领域法术）；3.0 表在 `OW_RULES_30` 时先看 |
| `fork_prcsw_pnp` | Switch PnP Rules30 | 桌面规则下 PRC 模组开关读成的值（Rules30 `****`＝同 PnP；PnP `****`＝不管） |

原版表里加的栏：`racialtypes` 的 ForkRaceKin、ForkSource、ForkSpeed、ForkSwim、ForkPnpSwim、ForkWaterDays、ForkSeaDays、ForkDarkvision、ForkLowLight、ForkPnpLowLight、ForkBlindsight、ForkPnpBlindWater、ForkPnpBreath、ForkPnpDry、ForkPnpDryDays、ForkPnpAltitude、ForkPnpPowerPoints（天生灵能点）、ForkPsionic（1＝灵能生物）、ForkPnpColdSave、ForkPnpHeatSave、ForkTorchLight、ForkClassSkills、ForkPnpFavored、ForkPnp＋属性＋Adjust；`feat` 的 ForkAllFeats；来源书 ForkBook。`classes` 的 ForkSpellSwap（升级换已知法术）、ForkCastAdvance（`1` 每级只加一个施法职业，`2` 奥术神术各加一个）、ForkDomainList（领域当法术表）、ForkSpellbookSpont（法术书职业自发施法）、ForkBookFirst（1 级法术书的 1 环数）、ForkCasterOthers（加上其他职业的施法者等级÷N）；`doortypes`、`genericdoors` 的 ForkDetectBlock（关着时挡侦测类法术）。

## 引擎代码接口（C#）

不是脚本接口，给引擎内别的工程（编辑器、工具）用；测试不检查这一节。

| 接口 | 用途 |
|---|---|
| `Rules.IAgeRules`、`ForkAgeRules.Of(world)`、`AgeInfo`、`ForkAgeRules.Raise(w, c, 事件, 原段, 新段)` | 年龄脚本函数问的契约（需求 157）。年龄系统写一个实现 `IAgeRules` 的世界系统（`Info`、`AgeBy`、`SetAgeless`），引擎自动找到；没有时 `ForkAgeRules.Bare` 只改岁数、年龄段回 −1、`SetAgeless` 只写变量。年龄系统在生物跨年龄段或寿终时叫 `ForkAgeRules.Raise`：模组字符串变量 `OW_AGE_SCRIPT` 指的脚本在该生物身上跑，期间生物带 `OW_AGE_EVENT`（1 跨段、2 寿终）、`OW_AGE_FROM`、`OW_AGE_TO`，跑完清掉。结果与位常数在 `ForkAgeRules`（`Done`、`Refused`、`NotApplicable`；`NoPenalties`、`NoAgeDeath`、`NoMagicalAgeing`；`CategoryChanged`、`DiedOfAge`）。限制：年龄规则本身（G7 的 `ForkAging`）还没并进来，接上之前函数只有 Bare 的答案。 |
| `Rules.IPlaneRules`、`ForkPlaneRules.Of(world)`、`PlaneDestination` | 位面脚本函数问的契约（需求 147、148）。位面系统写一个实现 `IPlaneRules` 的世界系统（`IWorldSystem`，构造函数收 `World`），引擎自动找到；没有时 `ForkPlaneRules.Bare` 只照 `OW_PLANE`／`OW_HOME_PLANE` 回答：没有特性、没有入口、`Travel` 回 -1。结果与旗标常数在 `ForkPlaneRules`（`Done`、`NoSuchPlane`、`Blocked`、`Unwilling`、`BadArgument`；`Precise`、`WithPlayers`、`IgnoreAnchor`） |
| `Text.Encode(string, TextMode)` | 字符串写成字节。`Auto`（默认）：读得出是译文的整串写 UTF-8，否则同 `Mixed`；`Mixed`：能放进 Windows-1252 的字符写单字节、其余写 UTF-8（旧写法）；`Utf8`、`Gbk`、`Big5`、`Windows1252`：整串按该编码，编码里没有的字符写成 `?`。颜色码 `<cRGB>` 的三个字节在各模式下都照原样。GFF 的 `ExoString`、`LocString` 用 `Auto` 写。 |
| `Text.Detect(bytes)` | 判定字节的写法：`Ascii`、`Utf8`（整串合法 UTF-8）、`Mixed`（UTF-8 字符夹着零散字节：旧的混合写法，或双字节编码）、`SingleByte`（没有 UTF-8 字符）。分不出 GBK 与 Big5。 |
| `Gff.Read(bytes)` | 读 GFF。结构的字段索引有两种写法：标准的字节位移，和部分第三方工具写的“第几项”（Shadowlords 1–5 的 `module.ifo`）；读之前按“每个字段恰好被指到一次”判别，只有“第几项”的读法明确更好时才用它，标准文件的结果不变。短于 56 字节读成空结构、不看版本、不认得的字段类型读成 0。 |
| `Gff.ReadStrict(bytes, out GffInfo)` | 同上，但遇到这些就抛 `InvalidDataException`：短于 56 字节、版本不是 `V3.2`、表头六张表有哪张超出文件、没有根结构、字段类型不认得。`GffInfo`：`FileType`、`Version`、`EntryIndexed`（字段索引是“第几项”那种）。`Gff.Write` 一律写标准格式。 |
| `World.ActGates`（`Add` / `Remove` 一个 `Func<GameObject, ActHold>`） | 行动闸：让单个对象这一步不行动。每个世界步开头对每个对象问一次所有的闸，结果取并集。`ActHold.Hold`：不移动（路径保留）、动作队列不跑（队列保留，`ClearAllActions`、新动作照常能改它）、战斗轮不走也不出手；被打、受伤、死亡照常结算，心跳以外的事件照常。`ActHold.Heartbeat`：心跳不发，放开后那一步补发一次。被 `Hold` 的时间不计入它自己的时限：动作等待用 `World.ActionGameTime`（在它行动时已减去被停的秒数；别处要用 `World.ActionClock(o)`），它的战斗计时（轮起点、施法轮、防御轮、敌对时限、每轮次数）跟着顺延。`ActGates.Held(o)` 是累计被停秒数，`Now(o)` 是这一步的结果。没有登记闸时行为不变。存档只留各对象累计被停的秒数，不留闸本身（闸是代码）：读档后 `Count` 为 0，登记的一方要自己再 `Add` 一次（`Asks(闸)` 查自己的闸还在不在）。`ActHold.Commands`：以它为执行者的延迟命令、指派命令（`DelayCommand`、`AssignCommand`）不跑，被停多久就晚多久到期，先后次序不变，照常留在存档的命令队列里；`ActHold.Requests`：它的玩家发来的会立刻做事的请求（换装、丢弃、拾取、使用物品／专长／技能、施法、交易、休息、升级等，名单 `ClientRequests.ActsAtOnce`）一律拒绝并给一行 `ClientRequests.StoppedMessage`，只查资料的请求照常；`ActHold.Everything` ＝ 四个旗标全开（时间停止）。未涵盖：别的对象的脚本直接对被停者做的事、对话进行中的选项。未涵盖：以“最近 6 秒内”判定的冲锋、冲越、协助他人、五尺步记录仍按世界时间过期。 |
| `CombatSystem.CombatEntered(who, foe)` / `CombatLeft(who)` | 事件：生物进入战斗（`GetIsInCombat` 变真）与脱离战斗。`foe` 是已知的对手：攻击目标、打它的人、有害法术或脚本伤害的另一方；不知道时为 null。已在战斗中的生物换了新对手不会再发（要逐次的用 `AttackResolved`）。 |
| `CombatSystem.RoundDriver`、`BeginRound(c)`、`EndRound(c)` | 轮边界交给外部：`RoundDriver` 是 `Func<Creature, bool>`，回 true 的生物不再由 6 秒时钟结束、重开轮；每轮次数（借机、招架、顺势斩等）与 `TurnEconomy.NewRound` 只在 `BeginRound` 刷新，`OnEndCombatRound` 只在 `EndRound` 执行（同时丢掉没打完的攻击、结束施法轮）。有攻击指令时，进入触及范围仍会排一轮攻击并打完，下一次 `BeginRound` 之前不会再排第二轮；轮间绕步不走。null 或回 false：照原来的计时。 |
| `SpellSystem.SpellLanded`（`event Action<GameObject, uint, int, bool>`：目标、施法者、法术号、有害） | 法术的 EventSpellCastAt 送到目标时发一次（目标的 OnSpellCastAt 脚本之前，`GetLastSpellCastAt` 已设好）；不论有没有脚本。PRC 脚本不用改就能让引擎系统知道某法术落在谁身上（医疗术解脱水等）。 |
| `ForkExtraCasterLevels.Providers`（`List<Func<World, Creature, int, int>>`：世界、生物、职业 → 加几级） | 职业等级与进阶职业之外的施法者等级（真龙按年龄的术士施法由引擎自己加，见 fork_castshift）。算进 `CreatureRules.CasterLevel`（每日法术位、法术的施法者等级）、已知法术表的那一列、法术脚本执行中 PRC 的施法者等级；有这种等级的玩家升级时已知法术补到表上的总数。生物要有那个职业至少 1 级（放法术书；纯龙用第 18 列）。 |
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
| zh-classes-loremaster | `fork_extrafeat` `fork_featbonus` `fork_skillfeat` `fork_slotfeat` |
| zh-newsys-combat | `OpenWinter.CombatManeuver` `OpenWinter.GrappleState` `OpenWinter.GrapplePartner` `OW_ON_GRAPPLE_BEGIN` `OW_ON_GRAPPLE_END` `OW_ON_GRAPPLE_PIN` `OW_ON_GRAPPLE_ESCAPE` |
