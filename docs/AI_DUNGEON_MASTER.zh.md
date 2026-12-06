# AI 城主（分叉新增）

一个语言模型当单人游戏的地下城主：描述场景、回答城主频道、替没有对话档的角色与同伴说话、请玩家掷检定、记住这一团的事。玩家怎么用见说明书的「AI 城主：单人跑团」一节；这里写给主机与模组作者。

- 代码：`src/OpenWinter.Game/AiDm/`（`AiDmSystem` 是世界系统，默认关闭）。能力卡契约：`src/OpenWinter.Game/Capabilities/`。
- 测试：`AiDmTests`、`AiDmModuleToolsTests`、`AiDmCoverageTests`。

## 开启

两种方式，选项页优先：

1. 选项 → 游戏玩法 → AI 城主（存在这台电脑的设置里）。
2. `config/local.json` 的 `aiDm` 对象（选项页没开时才读）：

```json
"aiDm": {
  "enabled": true,
  "provider": "local",
  "model": "qwen2.5:14b",
  "endpoint": "http://localhost:11434/v1",
  "levels": [1, 2]
}
```

| 键 | 说明 | 默认 |
|---|---|---|
| `provider` | `anthropic`、`deepseek`、`commandcode`、`local`（或 `openai`：任何 OpenAI 聊天格式的服务器） | `anthropic` |
| `model` | 模型 id。`deepseek` 默认 `deepseek-flash`，`commandcode` 默认 `deepseek/deepseek-v4-flash` | 视供应商 |
| `endpoint` | 只有 `local`／`openai` 需要；`deepseek`、`commandcode` 自动带入 | `http://localhost:11434/v1` |
| `apiKey` | 密钥。留空时读环境变量 `apiKeyEnv` | 空 |
| `apiKeyEnv` | 放密钥的环境变量名 | `OPENWINTER_AIDM_KEY` |
| `levels` | 允许的权限等级：1 旁白与问答、2 替角色说话与行动、3 遭遇与环境、4 任务与奖励 | `[1, 2]` |
| `maxCallsPerMinute` | 每分钟最多调用几次 | 6 |
| `proactiveCooldownSeconds` | 城主主动开口（进区、战斗结束等）之间至少隔几秒 | 60 |
| `idleMinutes` | 多久没动静后问城主要不要推一把（真实分钟，0 关闭） | 10 |
| `dailyTokenBudget` | 每日 token 上限，0 不限 | 500000 |
| `timeoutSeconds` | 一次调用最久等多久 | `anthropic` 30，`deepseek`／`commandcode` 60，`local` 120 |
| `plan` | 第二个模型，给规划类调用（前情提要、时钟、开场）用；字段同上，开关与权限沿用外层 | 无 |

Command Code 只支持它走 `/chat/completions` 的模型（OpenAI 与开源模型）；它的 Claude 模型走 `/messages`，要用 Claude 请把 `provider` 设成 `anthropic`。

## 密钥与隐私

- 密钥不进 git（`config/local.json` 已忽略）、**不进存档**（主机状态不放在世界系统的字段里；`AiDmTests.A_saved_game_holds_the_campaign_and_never_the_key` 守着）、不进记录档。
- 每次调用会把场景文字（区域、在场角色名、最近的对话、玩家说的话）发给所选的供应商。本机模型不出电脑。
- 记录：游戏数据的 `logs/aidm-日期.jsonl`，每次调用一行（原因、模型、token、做了哪些动作、被拒绝的原因）。

## 安全边界

- 模型只能通过能力卡的工具改动世界；每个调用先过引擎检查（参数、权限等级、世界状态），不合就拒绝并记录。
- 有对话档的 NPC 不会被代言；玩家角色不会被操控。
- 遭遇不超过《城主指南》的遭遇预算（表 3-1），独行或同伴少时再降一级。金币每次最多是该等级单场财宝（表 3-3）的四分之一，每级累计三份；经验每次最多 75×等级，每级累计不超过升到下一级所需的一半。后两个比例是本分叉定的，不是原书规定。
- 标成 `Irreversible` 的工具要玩家在城主频道回「同意」才执行；玩家说「撤销」可收回最近一个可复原的动作。
- 模型把工具调用或物件编号写进台词时，那一句不会显示给玩家。

## 模组作者：加自己的工具

在模组里放 `fork_ai_tools.2da`（列 `Name Label Description Params Level Script`），每一行是城主可用的一个工具，执行时跑你的脚本。脚本从 `OW_AI_ARG_<参数名>` 读参数，用 `OW_AI_RESULT` 回报、`OW_AI_REFUSE` 拒绝。表里的工具等级最低当 3，而且一律要玩家同意。细节见 `FORK_API.md` 需求 494。

## 给其他系统写能力卡

每个新系统要告诉城主它能看什么、能做什么：实现 `IAiDmCapability`（`Summary`、`Guide`、`Covers`、`Scene`、`Tools`），放在游戏程序集里即可被自动收集。范本是 `AiDm/AiDmCards.cs`。没有卡、也没在 `tests/OpenWinter.Tests/AiDmExempt.tsv` 写理由的系统，`AiDmCoverageTests` 会报告（目前只报告，不挡）。

## 城主面板

HUD 右下角菜单的「AI 城主」按钮（眼睛图标）打开 `client/UI/AiDmWindow.cs`：城主在不在场、今日用量、等你回答的请求（羊皮便条，按「同意」或「拒绝」）、城主做过的事（每条可撤销的有「撤销」按钮）、你的要求（开团问答记下的）、前情提要、对城主说话的输入栏，以及主机的「暂停城主」。

- 请求 `aidm-panel` `{action?, id?}`：`action` 为空只问状态；`yes`／`no` 回答等待中的请求；`undo` 带 `id` 撤销那一条、不带则撤销最近可撤销的一条；`pause`／`resume` 只有单人游戏的主机或 DM 能用。
- 回覆是同名通知（`AiDmSystem.PanelState`）：`on paused canPause busy model tokens budget calls problem consent{text} history[{id,tool,canUndo,undone,at}] pact{done,style,tone,difficulty,background,avoid[]} recap`。
- 面板只给玩家可以知道的东西：动作只给工具名，不给参数与结果（里面可能有还没揭晓的事）；城主的笔记、密钥、服务器地址、供应商的错误原文都不给。`problem` 只有 `budget`、`rate`、`error` 三种。
- 暂停期间不调用模型，背景时钟到期后留到继续时再触发；等待中的请求仍可回答。暂停记在主机这一侧，读档后仍然是暂停，不写进存档。

## 旁白横幅

城主的 `narrate` 与 `whisper_player` 除了聊天栏那一行（记录，带「【城主】」前缀），还各发一个 `narrate` 通知 `{text, style, from}`（需求 488 的格式；style 0 旁白、1 场景标题、2 私语）。客户端 `client/UI/NarrationBanner.cs` 把它显示在画面上方中间：两条细线之间的一段文字，一次一段，后来的排队（最多 6 段），按长度停留 4～16 秒，点一下收起。私语用城主频道的紫色并注明「只有你听得见」。模组脚本用 `world.Narrate`／NWNX 发的旁白同样会显示。

城主的工具没有直接调 `world.Narrate`，因为它写进聊天栏的那一行不带名字；等它能选择聊天行的写法后可以改回去。

## 没做

多人；自由团（无模组剧情）；招募与离队；Command Code 的 `/messages`、`/responses` 路径。云端三家尚未用真密钥实测。
