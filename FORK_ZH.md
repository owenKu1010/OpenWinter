# OpenWinter 中文社区维护版

[OpenWinter](https://github.com/Ambitosis/OpenWinter) 的中文社区维护分叉，目标是让简体中文汉化与扩充版 PRC 内容在 OpenWinter 上完整运作。
授权与上游相同：GPL-3.0（见 `LICENSE`）。分发本分叉的二进制时必须同时提供源代码。
想回报问题或提交修改，请看 [CONTRIBUTING.zh.md](CONTRIBUTING.zh.md)。

## 与上游的差异（`zh` 分支）

| 提交 | 内容 |
|---|---|
| Text: read translated (UTF-8) Aurora strings… | 字符串由「只认 Windows-1252」改为「UTF-8 序列按 UTF-8，其余按 Windows-1252」；读 `lang/<语言>/data/ovr` 的翻译字体；经典界面的位图字体遇到中文改用 `fnt_default`；中文无空格时逐字换行；现代界面加系统中文后备字体 |
| Saves: keep class and package row ids above 255 | 职业 / 套组编号超过 255 时存档不再被截断（≤255 仍写 BYTE，与原版文件一致） |
| Config: folders a local.json leaves out are found as without one | `config\local.json` 只写 `language` 时，游戏与用户文件夹仍自动寻找 |
| Class screens: search box | 建角与升级的职业列表旁加搜索框，按中文名或 classes.2da 的 Label 即时筛选（多个关键字须全部命中，忽略大小写、空格、下划线、间隔号） |
| Rules: multiclass limit from ruleset.2da | 兼职上限原本写死 3 个，改读 `ruleset.2da` 的 `MULTICLASS_LIMIT`（1–8，PRC8 为 8）；玩家升级、同伴升级、NWNX 升级函式共用；角色卡职业多于 2 个时两个一行（尚未进游戏实测） |
| Scripts: let dropped worlds be collected | 4 个脚本遍历游标原本放在静态字典里，跑过脚本的旧游戏世界（读档后被换掉的那个）永远回收不掉，PRC8 每个约占数百 MB；改用不阻止回收的弱引用表 |
| Scripts: keep translated text in json | 脚本字串放进 JSON 时原本逐位元组当 Windows-1252 处理，NUI 视窗里脚本组出来的中文全是乱码（PRC8 升级选法术视窗的「戏法」「等级」等）；现在 Windows-1252 放不下的文字保持原样，纯英文／欧洲字元行为不变 |
| UI: load icons from the exported pack | 发行包里只有导入后的图示、没有 SVG 原档，现代界面的字形图示（人物、背包、法术书、存档等四十多个）全部空白；改为先经资源系统载入（修正来自其他维护者提供的补丁） |
| Class screens: pinyin, available-only, reasons | 搜索框支持拼音首字母（`zsls` → 真死灵师）；旁边的「可选」按钮只显示现在能选的职业；升级时点灰色职业会在说明上方用中文列出不能选的原因（建角画面不列原因；尚未进游戏实测） |
| Rules: EpicLevel -1 is a base class | 原本只要有先决条件表就当进阶职业，PRC8 的基础职业（战士、法师等）因此 1 级不能选；现在 `classes.2da` 的 `EpicLevel` 为 -1 的算基础职业，表里的脚本开关照常检查；本分叉新增的列（256 起）只看 `EpicLevel`，没有先决条件表的进阶职业也算进阶职业（依栏位语义与资料推断，未与原版对照） |
| Rules: a class may use the default package it borrows | PRC 有 23 个基础职业（武士、灵能者等）没有自己的套组，`classes.2da` 指向别的职业的套组，原本会被建角检查拒绝；现在接受职业表指定的默认套组，套组画面也会列出它（建角画面尚未进游戏实测） |
| Spells: PRC caster level for classes past 255 | PRC8 脚本按写死的职业名单算施法者等级，认不得第 256 列以后的职业；法术脚本执行期间把这些职业的加级加进 `PRC_CASTERLEVEL_ADJUSTMENT`，跑完扣回（物品、天生能力、作弊施放不加；延迟指令与范围效果心跳看不到） |
| UI: translatable interface text | OpenWinter 写死的英文改由 `localization/cn.tsv` 提供译文（Godot 内建翻译；改译文不用编译）。目前涵盖主菜单、选项、按键、读档、建角、升级、角色卡、物品栏、商店、法术书、轮盘菜单、能力面板、DM 工具等；其他界面拼出来的句子和直接绘制的文字还没接上。参与方法见 `docs/TRANSLATING.md` |
| Modern UI: class search and source tags | 现代界面建角与升级的职业步骤加搜寻框（中文名、拼音首字母、classes.2da Label、来源标签），升级另有「只看可选」；卡片左上角标来源：PRC8（模组带 PRC8 且非原版职业、列号 ≤255）、ZH（列号 ≥256，本分叉新增，暂定代号）、怪物等级（生物类型职业 11–19、21–26 与 PRC8 的植物） |
| Modern UI: build files | 现代界面建角与升级可「导出套组／导入套组」（JSON）：职业、套组、属性、技能、专长、法术、领域、学派、魔宠与伙伴；建角另含起始属性与阵营。按 2DA Label 比对，职业表列号改动仍可用，对不到的项目略过并列出；规则照常检查。经典界面未做 |
| Modern UI: OpenDragonUI skin | 整合 OpenDragonUI（拳白）套件：主菜单居中与 Logo、新游戏三级模组浏览器（右键收藏）、加载画面、选项页「确定」钮与双线框；`ui/icons`、`ui/loading`、`ui/fonts/ui.ttf` 放在程序旁即可换皮（素材不入库）。套件自带的「展开快捷栏」未采用，沿用本分叉的第二、三排 |
| Spells: cast clips by name | 施法动画直接发 castout／castpoint／castup／castself／castarea，不再经 custom3–7 槽：模组 hak 自带同名自定义动作（骑马、攀爬）时不会盖掉施法姿势；脚本的 PlayAnimation 不变。服务器聊天行（伤害、击杀、存档、固定句）与法术书组合字串经翻译表显示，人名物名不改；非生物受 0 伤害也浮出 0 |
| Modern UI: movable interface | 现代界面的视窗拖标题列时吸附到萤幕边缘、中线与其他视窗／HUD（按住 Shift 不吸附）并记住位置；游戏选单「调整界面位置」可拖动 HUD 六块（头像与队伍、目标与提示、右上区域、快捷列、功能按钮、聊天），「全部还原」回预设。存在 user://ui-layout.json。经典界面与模组的 NUI 视窗不在内 |
| Modern UI: room for PRC content | 种族步骤加搜寻；专长步骤「自动获得」超过 8 个时限高可滚动；选职业时收起 3D 预览、选种族时缩小；说明栏加「展开说明」按钮；职业数值改为两行中文 |
| Spells: one animation for PRC spellbook casts | 卷宗等 PRC 法术书从快捷盘施法时，原本动画播两次、队列出现两项（第一步引导并扣法术位，脚本再下一道作弊施法放出真正的法术）；现在脚本名为 `prc_*_sp_gen` 下的作弊施法一律瞬发（2026-12-07 起同样处理：法术书超魔版 `prc_*_ex/em/ma/qu/si/st_gen`、祈唤 `inv_war/dfa/drg_generic`、真言 `true_utr_generic`、暗影秘法 `shd_shd/smt_generic`、领域专长 `prc_domain_cast`、杂学家 `prc_fact_splcast`、暗影大师 `inv_shdwmstrshds`、战地医者 `prc_cbtmed_spnhl`、灵吸法师 `bnd_anim_cast`；魔能之矛、魔能之刃、龙火达人的祈唤原本也播两次。灵能与武技本来就要求瞬发），也不显示在画面队列上。这是针对 PRC 的特例，原版游戏的实际表现未比对（尚未实机看画面） |
| UI: swap the content of a NUI window's root group | `NuiSetGroupLayout` 找不到窗口最外层的元件，指向它时没有任何反应；PRC8 法术书换内容的群组正是最外层（无界面探针修改前后已确认；尚未实机看法术书） |
| Effects: gravity particles follow the creature | 暗杀架势的黑烟（`psi_shadbody`）在角色移动或传送后被拉成横跨画面的长条：重力型点对点粒子留在出生处，又被角色身上的吸引点拉过去。现在标了 `inherit_local` 的这类粒子跟着发射器一起模拟（测试场景截图确认；原版画面未比对） |
| Races: rows past 255 and source tags | 种族编号原本只存 1 个位元组（第 281 列会变成 25）；现在超过 255 时存 WORD。现代介面建角的种族卡片加来源标签与「原版／PRC8／ZH」筛选（`racialtypes.2da` 的 `ForkSource` 栏标 ZH；画面尚未实机确认） |
| Class and race lists: source book tags | 职业与种族卡片在来源标签旁再加书名标签；过滤按钮列的「来源书籍」展开书名按钮。层与层之间逐层缩小（来源、书籍、基础／进阶、施法、搜索须同时符合），同一层多选是任一符合；书名按钮只列其他条件下还点得到结果的书。书名读 `classes.2da`／`racialtypes.2da` 的 `ForkBook` 栏（多本用 `\|` 分隔），由模组提供，仓库不带书目资料；没有这一栏时不显示这一层（画面尚未实机确认） |
| Effects: no white squares; animated chunk models | 没有贴图也没有模型的发射器原本画成白色方块（一百多个特效模型有这种发射器），现在不画；以带动画的小模型当粒子的特效（冰风暴的冰锥、流星雨的流星等）原本不显示，现在逐个生成并播放（不套用发射器的速度与重力；原版画面未对照） |
| Spells: area indicator | 现代界面瞄准范围法术时在地面画出作用范围（圆、环、锥、直线、墙），颜色按 `spells.2da` 的 `TargetFlags`；`spells.2da` 与脚本实际范围不一致的法术用 `AoeScriptShapes.g.cs` 的数值（按行号对应原版与 PRC8，改过法术表行号的模组可能对错）。来自 OpenDragonUI（拳白）补丁 |
| Spells: prestige casting follows the chosen class | 进阶职业让玩家选过 `…_SPELLCASTING_<职业>` 专长时，施法等级加给所选职业；没有这种专长时照旧加给第一个同类施法职业。来自 OpenDragonUI（拳白）补丁 |
| Riding: the rider has a body again | 骑乘／冲锋体型只有骨架，要借 `phenotype.2da` `DefaultPhenoType` 指定体型的身体部件；原本没有借，骑手整个看不见（只剩马、武器、头盔），也就点不到自己叫出下马选单 |
| Wings and tails move with their own animations | 翅膀的蒙皮网格没有换算骨头编号，绑到角色身上同编号的骨头，待机时一片翻立、做动作时撕裂；现在跟着角色播放同名动画（没有同名的播 `pause1`），马（尾巴栏位）因此也会跑步 |
| Seats: stand up where you sat down from | 起身原本固定往北 0.6 公尺（上游依原版量测），长凳北侧是桌子或墙时会卡住；现在回到坐下前的位置，没有纪录（读档后）才照旧 |
| Skins and tints leave particles alone | 石肤、树肤、石化等换贴图（与发光上色）的效果原本连生物身上的粒子系统一起换材质，土元素的火焰与烟变成巨大的石头色／黑色平板；现在只作用在模型表面 |
| Spells: invisibility by the ruleset | 隐形术与高级隐形术改为引擎内实现（`Rules/ForkInvisibility.cs`），不再跑 PRC8 的 `NW_S0_Invisib` / `NW_S0_ImprInvis`，`PRC_BIOWARE_INVISIBILITY` 开关不再显示（Replaced）。经典规则＝无冬原版：隐形术是普通隐形（攻击或敌对施法即破，无隐蔽）；高级隐形术也是普通隐形（攻击即破）＋独立的 50% 隐蔽与隐身光效（攻击后仍在）；两者每级 1 回合。PnP 规则＝书（子规则「隐形术」默认开，关掉则回到无冬原版）：隐形术附带 50% 隐蔽（与隐形链接，一起解除）；高级隐形术攻击不显形（`INVISIBILITY_TYPE_IMPROVED`）、50% 隐蔽，每级 1 轮。延效法术加倍；`NW_S0_ImprInvis` 的别名（608）与 `NW_S0_Invisib` 的别名（346、483、607）同样处理 |
| Skill ranks: Shift+click | 建角与升级分配技能点时，按住 Shift 点加号直接升到上限（或点数用完），点减号直接退回这一级开始时的数值；新旧两套画面都有 |

已在游戏里实测：中文菜单、建角、职业说明、中文角色名与存档名；第 256 号职业的角色建角、存档、关闭程序后读档都正确。

## 规则

- **只写自己的代码**：不要把从原版 `nwmain.exe` 反汇编 / 反编译得到的任何内容（地址、偏移、内部名称、代码）放进这个仓库。
  上游的开发方式是净室（clean-room），保持这一点，我们的修改才有机会合回上游，也避免法律风险。
- 每个修改都要有测试（`tests/OpenWinter.Tests`），且不能让原版英文数据的读写结果改变。
- **经典规则贴近无冬原版，PnP 规则跟随原版书**：同一个法术、专长或规则，玩家选经典规则时按无冬原版的行为，选 PnP 规则时按原版书（含勘误 / FAQ）的行为；用 `ForkClassRules.Pnp(w)` 分支，不要把选择权交给 PRC 开关。
- **PRC 相关内容尽量原生化**：遇到靠 PRC 脚本实现的规则，优先移植进引擎用 C# 重写并按规则改良（参考 `Rules/ForkMagicFang.cs`、`Rules/ForkInvisibility.cs`），对应 PRC 开关标成 `PrcSwitchUse.Replaced`（不再显示、PRC 脚本不再决定），不要再新增依赖 PRC 开关的行为。
- 上游更新时：`git fetch upstream`，把 `zh` 分支 rebase 到新的版本标签上，跑完整测试再发布。

## 编译与打包

需要 .NET 10 SDK。不需要 Godot：只重新编译 .NET 组件，套在上游同版本的发行包上。

```powershell
dotnet test tests\OpenWinter.Tests
powershell -File build\zh\make-release.ps1 -Upstream OpenWinter-0.2.0-windows-x64.zip -Out out\OpenWinter-ZH-0.2.0
```

产物是 `out\OpenWinter-ZH-0.2.0\OpenWinter\`，其中 `config\local.json` 设好 `language: cn`。
玩家需要先装好「无冬之夜 EE 简体汉化完整版」（提供中文 `dialog.tlk` 与 `lang\cn\data\ovr` 的中文字体）。

存档和新角色写在程序旁的 `userdata\`，不会改动 `文档\Neverwinter Nights`。

## 新增种族的归属与幻术抗性

`racialtypes.2da` 的 `ForkRaceKin` 栏写这个种族承自哪个原版种族。引擎里看种族的规则（天敌、对兽人／类地精／爬虫类／巨人的训练、「对某种族」的效果与装备属性、种族限定物品）会同时认母种族；脚本的 GetRacialType 不变。另外补上了对幻术抗性专长（241）的处理：对幻术学派法术的豁免 +2。

## 黑暗视觉与昏暗视觉

有这两个专长（或超视效果）的受控角色，画面上过暗的环境光会提亮到固定下限（黑暗视觉高于昏暗视觉），本来够亮的地方不变；夜间侦察时不再扣「没有光源」的减值。后一点与上游量测的写法不同：那次量测没有涵盖带这两个专长的观察者。

## 游泳（分叉新增，原版没有）

种族在 `racialtypes.2da` 的 `ForkSwim` 栏填游泳速度（尺）后，可以走进过深、原本走不过去的水面（`surfacemat.2da` 里 IsWater 且不可走的面），在水里按该速度对 30 尺的比例移动，模型画在水面下。没有这一栏的角色行为与原来相同。经典与现代界面都可以点水面移动。

## 跳跃弧线（分叉新增，原版没有）

脚本可调用 `NWNXCall("NWNX_OpenWinter", "JumpArc")`（压入目的地，再压入生物；弹出飞行秒数，0 表示拒绝）：客户端画出抛物线，镜头沿地面跟随，飞行结束时生物才移到目的地（须在同一区域，途中死亡则不落地）。没有这个函数的引擎弹出 0，脚本照旧处理。引擎只负责动作，能否跳、跳多远、跳多高由模组脚本决定。

## 开发通道（维护者的更新管线）

「选项 → 更新」里输入更新代码，「检查更新」改为读取 GitHub 的**全部发布（含预发布）**，取最新的一个；点「回到稳定版」恢复。选择记在设置里，主菜单版本号后会多一个 `dev`。
发布开发版的做法：打标签 `v0.2.0-zh.5-dev.3`（版本号 + `-dev.序号`）、勾选「预发布」、附件名 `OpenWinter-ZH-0.2.0-zh.5-dev.3-windows-x64.zip`（顶层文件夹 `OpenWinter\`，和正式版一样靠 GitHub 给的 SHA-256 校验）。同一版本的正式版比它的开发版新（zh.5 > zh.5-dev.9 > zh.4）。
安装方式不变：装在旁边的新文件夹，存档和设置复制过去，旧版保留。

## 已知问题

- 部分界面文字还是英文（多为拼接出来的句子）。实机只确认过现代界面的主菜单、模块列表、选项、按键页、DM 工具列与对生物打开的轮盘菜单。
- 升级选新职业、对话、任务日志、头顶气泡尚未完整实测。
- 修改了界面资源（场景、图片）时，需要用 Godot 4.7 .NET 版重新导出 `.pck`，上面的打包方式不够用。
