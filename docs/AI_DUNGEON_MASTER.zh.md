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

## 没做

城主面板与旁白横幅；多人；自由团（无模组剧情）；招募与离队；Command Code 的 `/messages`、`/responses` 路径。云端三家尚未用真密钥实测。
