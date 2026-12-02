# 模组转换工具（玩家用）

把你手上的模组改成我们的版本。有两个可以勾的选项，单独勾或一起勾都行：

| 选项 | 作用 | 对象 |
|---|---|---|
| `--prc8` | 给模组装上 PRC8 | 原版规则的模组（已经是 PRC8 的不受影响） |
| `--pack` | 开启「3版职业和种族拓展包」 | PRC8 模组（和 `--prc8` 一起用，原版模组一步到位） |
| `--no-pack` | 关闭拓展包，改回 PRC8 | 开了拓展包的模组 |

都不勾，就只检查、不改任何文件。

两种用法：游戏主菜单的「模组转换」（点选打勾），或者命令行（上表的写法是命令行的）。做的事完全一样。

## 它做什么、不做什么

**装 PRC8（`--prc8`）**，做的事和 PRC8 自带的安装器（`PRC8.hif`）一样：

- hak 列表最前面加上 PRC8 的 10 个 hak（`prc8_2das`、`prc8_scripts`、`prc8_nsb`、`prc8_spells`、`prc8_epicspells`、`prc8_psionics`、`prc8_race`、`prc8_textures`、`prc8_misc`、`prc8_craft2das`）。
- 文本表设成 `prc8_consortium`。
- 模组事件接上 PRC8 的脚本。事件原来是空的，直接填 PRC8 的；原来有脚本的，生成一个 `hif_…` 小脚本，先跑 PRC8 的、再跑模组原来的（名字和内容都和 PRC8 安装器生成的一样）。
- 把 PRC8 的 14 个区域（`prc8_consortium.erf`）加进模组。
- 模组原有的区域、对话、脚本、物品一个字节都不动。

**开关拓展包（`--pack` / `--no-pack`）**只改 `module.ifo` 里的两个名字：规则 hak `prc8_2das` ↔ `prc8_2d5c`，文本表 `prc8_consortium` ↔ `prc8_cons507cls`。

不管哪一种：不改你原有的 hak、tlk，不改存档；存完会把文件读回来逐个资源核对。

**带 CEP 或 Project Q 的模组**（文本表是 `cep` 开头的，例如 `cep23_v1`、`cep260`、`cep3`，或者 `projectQ`）会多做两件事，见下面「CEP 和 Project Q 模组」。

**不做的**：

- 文本表不是 CEP 或 Project Q 的（模组作者自己做的 tlk）不合并，装不了 PRC8。
- 没有「卸掉 PRC8」的选项。装错了就用备份还原。
- 不设 PRC8 的各种开关变量（要调的话装完用 PRC8 自己的办法设）。

## CEP 和 Project Q 模组

一个模组只能用一个文本表，而且同名的表游戏只认排在最前面的 hak 里那张。CEP 模组两样都和 PRC8 撞，所以工具替你合并出两个新文件，放进你的用户文件夹，模组改成用它们：

| 新文件 | 放在 | 内容 |
|---|---|---|
| `owp_<CEP文本表名>.tlk`（开了拓展包是 `owx_…`） | `tlk` | PRC8（或拓展包）的文本表加上 CEP 的。两边编号几乎不重叠，重叠的 0 号和 30000–30070 号（两边共用的武器说明）用 PRC8 的，其余 CEP 有的用 CEP 的 |
| `owm_<一串字母数字>.hak` | `hak` | 模组自己的 hak 和 PRC8 都有的表，逐张合并后的结果。排在 hak 列表最前面 |

表怎么合并：拿游戏原版的同名表当底，模组改过的格子用模组的，PRC8 改过的格子用 PRC8 的，两边都改了同一格用 PRC8 的。原版没有的新行：只有一边填了就用那一边的；两边都填了同一行，整行用 PRC8 的（模组在这一行加的东西就没了）；只占着行号没有内容的行不算填了。职业专长清单和职业条件（`cls_feat_…`、`cls_pres_…`）的行号没有意义，所以按专长（条件）合并：PRC8 的全留，模组新加的接在后面。原版没有、两边都做了同名的种族或职业清单（例如 CEP3 和 PRC8 各有一套卓尔），整张用 PRC8 的。工具会写出合并了哪几张表、有几格和几行是这样让给 PRC8 的。

要注意：

- **要给游戏安装文件夹**，工具才读得到原版的表。主菜单里自动有；命令行要加 `--game`。没给的话只合并文本表，表撞名照旧算「问题」。
- 模组用 `cep2_top_2_71` 而你装了 PRC8 自带的 `prc8_cep271_mrg.hak` 时，那 11 张表直接照 PRC8 作者手工合并好的版本来。
- 之后开关拓展包，这两个文件会按拓展包的版本重新合并一次（文件名不同，旧的留在原处，不用可以自己删）。
- 把模组给别人玩，要连这两个新文件一起给。
- 合并只管表和文字。CEP 的模型、贴图、脚本原样用模组自己的 hak，不动。

### Project Q

做法和 CEP 一样，新文件叫 `owp_projectq.tlk`（开了拓展包是 `owx_projectq.tlk`）和 `owm_….hak`。区别只在文本表重叠的行：只有 0 号和 20400–20412 号（战斗风格名称）用 PRC8 的，20414 号起重叠的行用 Project Q 的（PRC8 自己做的合并表 `prc8_pq31_merge` 也是这样取的）。`projectQ.tlk` 和 `q_…` hak 装在创意工坊的话，命令行要加 `--game`。

## 已经是 PRC8 版的模组开拓展包

别人做好的 PRC8 版模组常带自己合并过的文本表（例如 PRC8 + CEP 的 `prc8_cep271_mrg`），hak 列表里规则 hak 前面也常有它自己的表（`prc8_cep271_mrg.hak`、`…_prc8_top.hak` 等）。开拓展包时工具也替它合并：

| 新文件 | 放在 | 内容 |
|---|---|---|
| `owr_<文本表名去掉 prc8_>.tlk` | `tlk` | 拓展包的文本表打底，模组的文本表和 PRC8 原本的不一样的行用模组的（模组那行是空的不算）。拓展包也改了的行用拓展包的，工具会写出有几行 |
| `owk_<一串字母数字>.hak` | `hak` | 规则 hak 前面那些 hak 带的、拓展包也改了的表：拿 PRC8 的表当底，游戏现在用的那张（排最前的）和拓展包的逐张合并，规则同上一节。排在 hak 列表最前面 |

关拓展包时文本表换回原来那个，`owk_` hak 从列表拿掉。文本表名字去掉 `prc8_` 后超过 12 个字放不下，就不合并，照旧算「问题」。

## 在游戏主菜单里用

主菜单有一项「模组转换」（在「选项」上面），不用开命令行：

1. 左边是你 `modules` 文件夹里的模组（含子文件夹），点一个。
2. 右边写着它现在是哪一种（原版规则 / PRC8 / PRC8 + 拓展包），下面三个勾选：
   - **装 PRC8**：等于 `--prc8`。已经是 PRC8 的模组这一格是勾着的、改不了（没有卸载）。
   - **职业和种族拓展包**：勾上等于 `--pack`；开着拓展包的模组把勾去掉等于 `--no-pack`。
   - **有问题也照转**：等于 `--force`。
3. 勾选一变，下面马上写出会做什么、有什么问题和提示（说法和下面「检查结果怎么看」一样）；这时还没有改任何文件。
4. 能转的时候「转换」按钮才能按。按下去直接改原文件，改之前自动备份（见「备份」），做完写出备份放在哪。

「模组转换」画面只处理 `modules` 文件夹里的 `.mod`，一次一个，都是直接改原文件（官方战役用下面的「开新游戏时直接用拓展包」）。要另存一份、一次转一整个文件夹或转别处的文件，用命令行。

## 开新游戏时直接用拓展包

开新游戏的画面里，「开始游戏」按钮左边有一个勾选：**使用拓展包（3版职业和种族）**。官方本篇、两部资料片、附加内容和自己的模组都能用，要先按「先装好」装齐 PRC8 和拓展包。

1. 选一个模组或战役，勾上，按「开始游戏」。
2. 第一次会生成一份拓展包版（画面写「正在生成拓展包版」），之后直接开。
3. 如果合并表时有东西让给了拓展包，会先把清单显示出来，看完再按一次「开始游戏」。

做法：**原文件不动**，副本放在 `modules/owpack/<名字>/`，保留原来的文件名（所以换章能接到下一章的副本）。

| 选的是 | 一起生成的 | 文件夹 |
|---|---|---|
| 本篇任一章 | 序章和全部章节 | `owpack/oc` |
| 古城阴影 | 它的 3 个模组 | `owpack/xp1` |
| 幽城魔影 | 它的 3 个模组 | `owpack/xp2` |
| 不是 PRC8 的附加内容 | 游戏目录 `data/mod` 或你的 `modules` 里同名的 PRC8 版（文件名带 `PRC8`，有中文版的优先）；没有就拿原模组装 PRC8 | `owpack/<模组名>` |
| 系列模组（文件名是「名字 2 - 标题」「名字 - CH2 - 标题」「名字 Act II - 标题」这类） | 同一系列、方括号标记相同的各章 | `owpack/<系列名>` |
| 已经开了拓展包的模组 | 不生成，直接开 | |

注意：

- 请开**新游戏**。没勾时存的档读出来还是原来的版本。
- 有一章转不了，就一份副本都不写，画面写出是哪一章、为什么。
- 原模组或拓展包文件更新后，下次开始时会重新生成。要强制重做，删掉 `owpack` 里对应的文件夹。
- 有些附加内容自己加过的外观、物品、陷阱等和拓展包改了同样的表格行，这些行用拓展包的，模组加的那部分可能不见（生成时会列出）。
- `owpack` 里的副本也会出现在你的模组列表里，直接开就行。
- 系列模组是靠文件名认的，名字不是上面几种写法的要一章章勾着开，或者用命令行整个文件夹一起转。

命令行做同样的事（`--edition` 单独用，要给 `--game`）：

    openwinter-editor-tool convert <模组> --edition --game <游戏安装文件夹>

## 命令行工具在哪

发行包里不带命令行工具（用主菜单的「模组转换」就行）。要用命令行（另存、整个文件夹一起转）得有源码和 .NET 10 SDK，在仓库根目录：

    dotnet run --project src/OpenWinter.Editor.Tool -- convert <模组>...

下面「用法」里的 `openwinter-editor-tool` 就是指它。

## 先装好

1. PRC8：10 个 `prc8_*.hak` 放在 `hak`，`prc8_consortium.tlk` 放在 `tlk`，`prc8_consortium.erf` 放在 `erf`。
2. 要开拓展包的话：`prc8_2d5c.hak` 放进 `hak`，`prc8_cons507cls.tlk` 放进 `tlk`。

## 用法

    openwinter-editor-tool convert <模组>...                             只检查，不改任何文件
    openwinter-editor-tool convert <模组>... --prc8 --pack --in-place    装 PRC8 并开启拓展包，直接改原文件（先自动备份）
    openwinter-editor-tool convert <模组>... --prc8 --out <文件夹>        只装 PRC8，另存一份，原文件不动
    openwinter-editor-tool convert <模组>... --pack --in-place           PRC8 模组开启拓展包
    openwinter-editor-tool convert <模组>... --no-pack --in-place        关闭拓展包，改回 PRC8
    openwinter-editor-tool convert <模组>... --edition --game <文件夹>   生成拓展包版副本（整套章节），原文件不动

- `<模组>` 可以是模组文件的路径、`modules` 文件夹里的模组名（不用写 `.mod`），或者一个文件夹（处理里面全部 `.mod`）。可以一次给很多个。
- `--in-place` 和 `--out` 二选一；勾了转换选项就一定要给其中一个。
- `--user <文件夹>`：用户数据文件夹，默认是「文档\Neverwinter Nights」。
- `--game <文件夹>`：游戏安装文件夹。给了它，工具才找得到装在游戏目录和 Steam 创意工坊里的 hak（例如 CEP、Project Q），也才读得到原版的表去合并 CEP 模组的表。
- `--force`：有「问题」也照转，见下。

建议先什么都不勾跑一次：它会按「两个都勾」的情况告诉你每个模组能不能转。

一个模组要么整个转好，要么完全不动：两个选项一起勾时，只要有一步过不了，就什么都不写。

### 系列模组

一章接一章的系列（Swordflight、Shadowlords 这类）是靠**文件名**接下一章的，所以：

- 用 `--in-place`，或者 `--out` 另存后自己把同名文件换回 `modules`；不要改文件名。
- 整个系列一起转，否则换章时规则会变。

### 备份

`--in-place` 会先把原文件放到 `<模组文件名>.bak\` 文件夹（文件名是时间），最多留 10 份。要还原就把里面的文件拿出来改回原名。
`--no-pack` 也能把拓展包关掉；关掉后内容和原来一样（文件内部排列可能不同）。

### 存档

转换前存的档里带着当时的模组内容，读旧档不会用到新转换的版本。要用新版本请开新游戏。

## 检查结果怎么看

| 结果 | 意思 |
|---|---|
| 可以转换：装 PRC8、开启拓展包 | 直接转就行（列出的是会做的步骤） |
| 已经是要的样子 | 不用转 |
| 模组有自己的文本表 | （装 PRC8）一个模组只能用一个文本表。只有 CEP（名字 `cep` 开头）和 Project Q（`projectQ`）的文本表、并且你也装了，工具才会合并，别的不做。**`--force` 也不行** |
| 模组自己的 hak 带了 PRC8 也有的表 | （装 PRC8）PRC8 的 hak 排最前面，游戏会用 PRC8 的版本，模组在这些表里加的东西（外观、物品、专长等）可能不见或对不上。工具会列出是哪个 hak、哪几张表。CEP 和 Project Q 模组给了游戏文件夹就会合并、不算问题；否则 `--force` 可以照装 |
| 提示：文本表已和 CEP（或 Project Q）的合并 | 写出新文本表的名字，见「CEP 和 Project Q 模组」 |
| 提示：某几张表已合并 | 写出新 hak 的名字、合并了哪几张表、有几格和几行让给了 PRC8，见「CEP 和 Project Q 模组」 |
| 这个模组没有用 PRC8 | 只勾了 `--pack`，而模组是原版规则的。加上 `--prc8` |
| 提示：文本表已垫上拓展包的 | （开拓展包）模组自己合并过的文本表合成了 `owr_…`，见「已经是 PRC8 版的模组开拓展包」 |
| 文本表是模组自己合并过的 | （开拓展包）只在合并不了时出现（名字太长、文本表没装）。`--force` 照转只换 hak、不换文本表：拓展包的职业、种族、专长名称和说明会是空白或错字 |
| 前面的 hak 自带拓展包改过的表 | （开拓展包）模组自己的 hak 排在规则 hak 前面，并且带了同名的表，游戏会用它的版本。通常会合并成 `owk_` hak、不算问题；合并不了时 `--force` 照转的话，拓展包在这些表里加的内容不会生效 |
| 没有找到某个 hak / tlk / erf | PRC8 或拓展包没装好。照转的模组会开不了 |
| 提示：某某 hak 没有找到 | 模组本来就需要的 hak 你没装（和转换无关）。装在游戏目录或创意工坊的要加 `--game` 才找得到 |

命令的结束码：0 全部成功；3 有模组没转（上表的问题）；1 有模组出错；2 用法不对。

## 开发者

- 装 PRC8：`src/OpenWinter.Editor/Conversion/Prc8Install.cs`（`Inspect` 只读检查，`Apply` 在内存里装；`Events` 是事件表，`JoinedSource` / `JoinedCode` 生成 `hif_…` 脚本的源码和编译码）。
- 拓展包开关：`src/OpenWinter.Editor/Conversion/PackSwap.cs`（`Inspect`、`Apply`）。
- 存盘走 `ModuleFile.Save` / `SaveCopy`，见 `MODULE_EDITOR_STORAGE.md`。
- 两个选项的先后与「整个转好或完全不动」：`src/OpenWinter.Editor/Conversion/ModuleConversion.cs`（`ModuleConversion.Run` 只在内存里做，调用方存盘；`ConversionText` 是给玩家看的中文，命令行和主菜单共用）。
- CEP、Project Q 合并：`src/OpenWinter.Editor/Conversion/CepMerge.cs`（`MergeTlk`、`MergeTable`、`BuildHak`；PRC8 版模组开拓展包用 `MergeUnder`、`BuildTopHak`；`ModuleConversion.Run` 把要写的新文件放在 `ConversionOutcome.Files`，调用方用 `ModuleConversion.WriteFiles` 写出去再存模组）。原版的表由调用方经 `InstalledFiles.BaseTable` 给。
- 命令：`src/OpenWinter.Editor.Tool/ConvertModule.cs`。
- 拓展包版副本：`src/OpenWinter.Editor/Conversion/PackEdition.cs`（`Plan` 决定哪些模组一起做，`Build` 生成）；开新游戏的勾选在 `client/UI/FrontEnd/ModuleBrowser.Pack.cs`；换章时引擎先找当前的 `owpack` 子文件夹（`GameServer.Modules.cs` 的 `FindModule`）。开发截图：`--capture-menu <输出文件夹> --pack-module <模组路径>`（会在用户文件夹里真的生成副本）。
- 主菜单画面：`client/UI/FrontEnd/ConvertScreen.cs`，入口在 `client/UI/MainMenu.cs`。开发截图：`--capture-menu <输出文件夹> --convert-folder <放模组副本的文件夹>`（会真的转换那个文件夹里的第一个模组）。
- 测试：`tests/OpenWinter.Editor.Tests/Prc8InstallTests.cs`、`PackSwapTests.cs`、`CepMergeTests.cs`、`PackEditionTests.cs`。
- 和 PRC8 安装器的差别：不写脚本缓存列表（只影响载入速度）；多设了安装器留给人手动设的三个事件（玩家选目标、界面事件、NUI 事件），PRC8 自己的模组里是设了的。
