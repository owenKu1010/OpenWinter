# 问题回报包与记录检查

## 玩家：遇到 bug 怎么回报

1. 打开「选项 → 更新」，最下面「问题回报」，点「生成回报包」。
2. 桌面上会多一个 `OpenWinter-report-日期-时间.zip`，游戏会打开它所在的文件夹。
3. 把这个 zip 和「做了什么、看到什么」一起发给我们（群里或 GitHub issue）。

最好在出问题之后、**重开游戏之前**就生成：游戏只保留最近几次的记录。

### 里面有什么

| 文件 | 内容 |
|---|---|
| `info.txt` | 版本、系统、显卡、屏幕，找到游戏文件夹没有，用户文件夹和游戏里装了哪些 hak / tlk / erf（只有文件名），modules 里有几个模组 |
| `logs/` | 最近 5 次的游戏记录 |
| `perf.log` | 性能记录的最后 3000 行（哪里卡） |
| `settings.json` | 你在「选项」里的设置 |
| `说明.txt` | 这张表的简短版 |

**不包含**：存档、模组、hak 本身、玩家密钥（`player_key.txt`）、CD key。

**先遮掉的**：文件夹路径（显示成 `<用户文件夹>`、`<游戏文件夹>`、`<OpenWinter文件夹>`、`<游戏数据文件夹>`、`<用户目录>`）、Windows 用户名、电脑名、邮箱。

游戏不会自己发送任何东西。发之前可以自己打开 zip 看一遍。

## 开发者：读回报包

    python tools/logcheck/logcheck.py <回报包.zip>
    python tools/logcheck/logcheck.py                      读这台电脑自己的记录
    python tools/logcheck/logcheck.py <记录或文件夹>... --md 报告.md --json 报告.json --all

它做的事：

- 读 Godot 记录（`*.log`）、`perf.log`，或直接读回报包（不用解压）；回报包的 `info.txt` 印在最前面。
- 找出问题并按严重程度排：崩溃 → C# 例外 → 引擎错误（`ERROR:`）→ 脚本错误（`[script error]`）→ 缺资源 → 警告；`perf.log` 只列卡顿摘要（默认 200 ms 以上，`--slow-ms` 可改）。
- 只差数字、对象编号、时间的重复记录合成一条，标次数和最先出现的几个位置（`文件:行`）。
- C# 堆栈里我们自己的代码会对到仓库文件：有行号就给 `文件:行`，发行版没有行号时按类名找文件。
- 认得的情况给「可能原因」（表在 `logcheck.py` 的 `HINTS`，查到新原因就往里加）。
- `--md` 另存一份 Markdown，可以直接交给修 bug 的线。

结束码：0 只有缺资源 / 警告 / 卡顿；1 有崩溃、例外、引擎错误或脚本错误；2 什么都读不到。

测试：`python -m unittest discover -s tools/logcheck`（检查器）、`OpenWinter.Tests` 里的 `ProblemReportTests`（回报包）。

### 代码在哪

- 打包与遮盖：`src/OpenWinter.Game/Diagnostics/ProblemReport.cs`（不依赖 Godot）。
- 选项里的按钮：`client/UI/FrontEnd/OptionsView.ProblemReport.cs`；译文在 `localization/cn.tsv`。
- 检查器：`tools/logcheck/logcheck.py`。

### 记录本来在哪

- Godot 记录：`%APPDATA%\Godot\app_userdata\OpenWinter\logs\`（`godot.log` 是最近一次，旧的带时间）。
- 性能记录：`%APPDATA%\OpenWinter\perf.log`（超过 8 MB 会清掉重来；环境变量 `OW_PERF=0` 关闭）。
- 引擎自己的输出前缀：`[script error]` 是 NWScript 执行失败，`[script]` / `[log …]` 是脚本自己印的（PRC 的调试信息很多，不算问题）。
