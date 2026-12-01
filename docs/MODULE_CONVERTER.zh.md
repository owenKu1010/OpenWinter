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

不管哪一种：不改 hak、不改 tlk、不改存档；存完会把文件读回来逐个资源核对。

**不做的**：

- 不替模组合并文本表、不替模组合并 hak（见下面「检查结果」）。带 CEP 这类大型素材包的模组基本都属于这种，要用别人做好的 PRC8 版。
- 没有「卸掉 PRC8」的选项。装错了就用备份还原。
- 不设 PRC8 的各种开关变量（要调的话装完用 PRC8 自己的办法设）。

## 在游戏主菜单里用

主菜单有一项「模组转换」（在「选项」上面），不用开命令行：

1. 左边是你 `modules` 文件夹里的模组（含子文件夹），点一个。
2. 右边写着它现在是哪一种（原版规则 / PRC8 / PRC8 + 拓展包），下面三个勾选：
   - **装 PRC8**：等于 `--prc8`。已经是 PRC8 的模组这一格是勾着的、改不了（没有卸载）。
   - **职业和种族拓展包**：勾上等于 `--pack`；开着拓展包的模组把勾去掉等于 `--no-pack`。
   - **有问题也照转**：等于 `--force`。
3. 勾选一变，下面马上写出会做什么、有什么问题和提示（说法和下面「检查结果怎么看」一样）；这时还没有改任何文件。
4. 能转的时候「转换」按钮才能按。按下去直接改原文件，改之前自动备份（见「备份」），做完写出备份放在哪。

主菜单里只处理 `modules` 文件夹里的 `.mod`，一次一个，都是直接改原文件。要另存一份、一次转一整个文件夹或转别处的文件，用下面的命令行。

## 命令行工具在哪

中文版发行包的根目录（和游戏主程序同一个文件夹）里有 `openwinter-editor-tool.exe`，自带运行环境，不用另外装 .NET。它是命令行程序：在那个文件夹打开「终端」或「命令提示符」，照下面「用法」输入命令；直接双击只会闪一下。

（这个 exe 由 `build\zh\make-release.ps1` 打进包；zh.7 及更早的包里没有。）

## 先装好

1. PRC8：10 个 `prc8_*.hak` 放在 `hak`，`prc8_consortium.tlk` 放在 `tlk`，`prc8_consortium.erf` 放在 `erf`。
2. 要开拓展包的话：`prc8_2d5c.hak` 放进 `hak`，`prc8_cons507cls.tlk` 放进 `tlk`。

## 用法

    openwinter-editor-tool convert <模组>...                             只检查，不改任何文件
    openwinter-editor-tool convert <模组>... --prc8 --pack --in-place    装 PRC8 并开启拓展包，直接改原文件（先自动备份）
    openwinter-editor-tool convert <模组>... --prc8 --out <文件夹>        只装 PRC8，另存一份，原文件不动
    openwinter-editor-tool convert <模组>... --pack --in-place           PRC8 模组开启拓展包
    openwinter-editor-tool convert <模组>... --no-pack --in-place        关闭拓展包，改回 PRC8

- `<模组>` 可以是模组文件的路径、`modules` 文件夹里的模组名（不用写 `.mod`），或者一个文件夹（处理里面全部 `.mod`）。可以一次给很多个。
- `--in-place` 和 `--out` 二选一；勾了转换选项就一定要给其中一个。
- `--user <文件夹>`：用户数据文件夹，默认是「文档\Neverwinter Nights」。
- `--game <文件夹>`：游戏安装文件夹。给了它，工具才找得到装在游戏目录和 Steam 创意工坊里的 hak（例如 CEP）。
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
| 模组有自己的文本表 | （装 PRC8）一个模组只能用一个文本表，要先把它和 PRC8 的合并成一个，本工具不做。**`--force` 也不行** |
| 模组自己的 hak 带了 PRC8 也有的表 | （装 PRC8）PRC8 的 hak 排最前面，游戏会用 PRC8 的版本，模组在这些表里加的东西（外观、物品、专长等）可能不见或对不上。工具会列出是哪个 hak、哪几张表。`--force` 可以照装 |
| 这个模组没有用 PRC8 | 只勾了 `--pack`，而模组是原版规则的。加上 `--prc8` |
| 文本表是模组自己合并过的 | （开拓展包）这个模组的 PRC8 版把自己的文字和 PRC8 的合成了一个 tlk。`--force` 照转只换 hak、不换文本表：拓展包的职业、种族、专长名称和说明会是空白或错字 |
| 前面的 hak 自带拓展包改过的表 | （开拓展包）模组自己的 hak 排在规则 hak 前面，并且带了同名的表，游戏会用它的版本。`--force` 照转的话，拓展包在这些表里加的内容不会生效 |
| 没有找到某个 hak / tlk / erf | PRC8 或拓展包没装好。照转的模组会开不了 |
| 提示：某某 hak 没有找到 | 模组本来就需要的 hak 你没装（和转换无关）。装在游戏目录或创意工坊的要加 `--game` 才找得到 |

命令的结束码：0 全部成功；3 有模组没转（上表的问题）；1 有模组出错；2 用法不对。

## 开发者

- 装 PRC8：`src/OpenWinter.Editor/Conversion/Prc8Install.cs`（`Inspect` 只读检查，`Apply` 在内存里装；`Events` 是事件表，`JoinedSource` / `JoinedCode` 生成 `hif_…` 脚本的源码和编译码）。
- 拓展包开关：`src/OpenWinter.Editor/Conversion/PackSwap.cs`（`Inspect`、`Apply`）。
- 存盘走 `ModuleFile.Save` / `SaveCopy`，见 `MODULE_EDITOR_STORAGE.md`。
- 两个选项的先后与「整个转好或完全不动」：`src/OpenWinter.Editor/Conversion/ModuleConversion.cs`（`ModuleConversion.Run` 只在内存里做，调用方存盘；`ConversionText` 是给玩家看的中文，命令行和主菜单共用）。
- 命令：`src/OpenWinter.Editor.Tool/ConvertModule.cs`。
- 主菜单画面：`client/UI/FrontEnd/ConvertScreen.cs`，入口在 `client/UI/MainMenu.cs`。开发截图：`--capture-menu <输出文件夹> --convert-folder <放模组副本的文件夹>`（会真的转换那个文件夹里的第一个模组）。
- 测试：`tests/OpenWinter.Editor.Tests/Prc8InstallTests.cs`、`PackSwapTests.cs`。
- 和 PRC8 安装器的差别：不写脚本缓存列表（只影响载入速度）；多设了安装器留给人手动设的三个事件（玩家选目标、界面事件、NUI 事件），PRC8 自己的模组里是设了的。
