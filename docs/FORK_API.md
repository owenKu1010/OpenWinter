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
| 721 | 需求 777 第 4、7 点（只 PnP）：`OpenWinter.Grant` 的 `SpellDC` 项多认目标条件 `Type:`／`Race:`／`Subtype:`／`Align:`／`NoDamage`（可跟 `Descriptor:` 混写，全部成立才算；目标对该法术掷豁免时加进 DC，如非暴力誓言 `SpellDC\|Type:Humanoid,NoDamage`）。`NoDamage`＝`fork_spelldesc` 没给该法术写 `Damage`，会造成伤害的法术要数据线标上。`feat.2da` 选填栏 `ForkPerformConcentration`＝1（施法旋律）：施法与维持法术的专注检定可改掷表演，两者取高；灵能冥想等其他专注检定不变 |
| 720 | 需求 778、774 第 4／5 点、777 第 5 点（只 PnP）：`feat.2da` 选填栏 `ForkCountsAs`（持有者在职业先决、专长先决和脚本 GetHasFeat 里算作也有列出的专长）与 `ForkReqPower`（专长先决“知道某异能”）；函数 `FeatCount`（可重复专长选了几次，包装 `OW_FeatCount`）；改善灵晶仆 28055 设 GAINMULTIPLE 后每多选一次灵晶仆的显能者等级再 +1 |
| 692 | 需求 781：①蛮族狂暴的法术行改认 307（原来写成 288，冲撞狂奔、职业面板、熊形都认不到狂暴）；②陷阱的攻击算 AC 时，只对陷阱的 AC 效果（VersusTrapEffect）与洞察 AC（OW_AC_INSIGHT）算在内；③射手、武器或弹药有 `OW_LIVING_ARROW` 时射击不需要视线 |
| 693 | 需求 598 收尾（MIC 圣物武器，只 PnP，写在层的效果代号里）：`KeenHurt`（持用者生命不满时锐锋）、`Retribution:n`（对伤过持用者的目标攻击与伤害 +n 士气；它的重击伤过你就对它锐锋）、`Dominate:DC`（命中后意志豁免失败受支配，一次一个）、`Poison:DC:骰数:每日次数`（`OpenWinter.RelicArm` 备毒，下一次命中强韧豁免失败扣力量，一分钟后再一次，重击改吸取）、`GrappleLight`（擒抱中当轻型武器用）；`stat-breakdown`、`check-odds` 送出的栏位改成小写（与 686 写的一致） |
| 694 | 需求 777 第 1、2、3、6、8 项（虔诚、誓言专长，只 PnP）：OW_Grant `StrikeAs|Good`／`Evil`／`Lawful`／`Chaotic`／`Magic`／`Silver`／`ColdIron`／`Adamantine`（可接 `,Melee`）让持有者的武器与天生武器对伤害减免视为该种；`HardnessIgnore`（可接 `|Melee`）无视硬度；`WeaponShatter` 值＝强韧 DC，打中持有者的打造武器（或弹药）用挥舞者的强韧豁免，失败就毁坏、这一击无效（神器除外）。效果标签 `OW_NATWEAPON_列`（可接 `_多几颗骰`）在效果期间给那一列 fork_natural 天生武器。居高临下：高出目标 0.75 米以上（双方都没在飞）近战攻击 +1，与骑乘的不叠加；加值条件多 `Higher`。`fork_auraeffect` Effect 多 `calm`（留在灵光里就一直如安定心神，离开结束；Period 用 enter） |
| 695 | 需求 598 补（K2：孤注细剑照原书做完整）：圣物效果代号 `SpeedHalf`，持用者生命不到一半时手上这把有速度特性（全力攻击多一次，不与加速术叠加） |
| 696 | 需求 780 第 2 项与第 8 项蛛网木乃伊（只 PnP）：命中类脚本多生物字符串 `OW_ONATTACK_KIND`（天生武器的 Kind 词，或 bite／claw／natural／unarmed／weapon）。`fork_natural` 新栏 `DexAttack`（攻击用敏捷）、`NoStr`（伤害不加力量）、`FlatDamage`（固定加伤）；`fork_natural_energy` 新栏 `Flat`、`SaveHalf`（Will：DC 10＋HD/2＋魅力减半）、`NotKind`。黏着：生物整数 `OW_ADHESIVE`（>1＝DC，1＝10＋HD/2＋力量），近战打中它的武器反射失败就粘在它身上，用天生武器或空手的视为被擒抱；空着主手攻击它或叫 `OpenWinter.PullStuck` 做力量检定拔出；它死了归还。幼虫宿主：生物字符串 `OW_BROOD`＝蓝图，小型以上被毁一轮后放出同阵营的那只 |
| 697 | 需求 780 补项 d、g（只 PnP）：`fork_natural` 新栏 `ReachBonus`（尺）：只有这件天生武器能多打那么远（漠心触须 5）。`OW_ENGULF`＝2 是冰兽的吞没（霜燃之书）：同时只吞一个、里面受压制、每轮吃吞噬伤害（`OW_SWALLOW_DAMAGE2`＋`OW_SWALLOW_TYPE2`＝寒冷），受害者每轮一次擒抱检定（或脱逃技能较高时用它），先脱压制再脱出；吞没方死了就自由。反射豁免与标准动作由能力脚本做（过了再 `OW_Swallow`） |
| 698 | 需求 777 第 6 项补（石之族裔“山脉武士”）：加值条件 `Higher` 远程也成立（`Attack|Higher,Ranged`）；新 OW_Grant `NoHigherGround`：比持有者高的对手拿不到居高临下的近战 +1 |
| 691 | 需求 776 第 1 点（PHB 拔武器，只 PnP）：战斗中下指令换上手持武器花一个移动动作（本轮已移动超过 5 尺且基本攻击加值 +1 以上则并进移动；双武器战斗者第二只手随第一只手；花掉时本轮最多一次攻击）；专长标签 ZH_QuickDraw 的人免费。没有它的人，投掷武器每只手每轮只掷一次（手里剑、心灵之刃不受限） |
| 690 | 需求 775 第 1 点（《传古武器》第一章）：直接删武器的锈蚀类 PRC8 脚本（prc_disp_rust、prc_onhitcast、prc_evnt_strmtl）碰到传古物品时，改为照打坏处理（留残片）；其他脚本的 DestroyObject 照旧 |
| 689 | 需求 774（1、3、7，只 PnP）：①卸除、击破、擒抱的对抗骰吃 `OW_EffectBonusOnce`／`OW_EffectRerollOnce` 的「攻击」种类（擒抱检定同近战攻击掷骰；原来擒抱问的「属性检定」种类不再算）；②`OW_Grant` 新项目 `HardnessCut`（打到的硬度少这么多，先减半再减），`HardnessHalf` 与它现在也算击破手持武器、盾牌；③生物整数 `OW_STAY`＝1 的随从，主人换区时留在原地 |
| 688 | 需求 772（1、2、4）：`stat-breakdown` 多 `grapple`、`ability:0`–`ability:5`（后者 source＝Base、Level、Race、Template、Size、Enhancement、Damage、Drain、Other）；`character-sheet` 多 `grapple`、`conditions[{key, name, value, seconds, source, spell}]`，`abilities[]` 多 `damage`、`drain`。key：negativeLevel、fatigued、exhausted、nauseated、sickened、shaken、frightened、turned、blind、deaf、dazed、stunned、confused、paralyzed、asleep、petrified、entangled、prone、grappled、bleeding、poisoned、diseased、`damage:属性`、`drain:属性` |
| 687 | 需求 748-1：`OpenWinter.ForceGrapple` 选项多 `concentration`（持有者专注结束就松开）；持续专注受伤检定本来就有（OW_Concentrate）。762：引擎结算的吐息吃能量骰效果。765：下一击种类多 `unarmed`、可接 `;spend`；`OW_SPELL_FAIL_VERBAL`。766：`OpenWinter.WindAt`、生物 `OW_CLIMB_HALF`、物品假灵光 `OW_FAKE_AURA`（只 PnP）。767-7：fork_template 的 `StrikeAs` 连手持武器与徒手也算。768-3：效果标签 `OW_UNTIL_ATTACK_OR_SAVE`（和链在一起的效果）在第一次有攻击对上持有者 AC、或它掷第一次豁免时结束，那一击／那次豁免仍算得到 |
| 686 | 需求 744（界面查询，数值都出自结算用的同一套函数）：客户端请求 `stat-breakdown` `{subject, stat, target?}`，stat＝ac、touch、flatfooted、attack、attack-off、fort、reflex、will、`skill:行`、sr、initiative、`spelldc:行`；回同名通知 `{total, pnp, parts:[{source, type, value, counted, overridden, seconds, item, spell}]}`，`counted` 加起来等于总值，同类型被盖掉的 `overridden`，`seconds` -1＝非限时。`check-odds` `{subject, target, action}`：attack（`offHand`、`touch`）、save（`save` 1–3，`dc` 或 `spell`）、opposed（`skill`、`theirs`）；回 `{odds:{action, bonus, against, need, chance, concealment}}`。`load-actions` `{subject}`：回 `{carried, light, medium, heavy（十分之一磅，3.5 表 9-1）, standard, move, swift, aoo, aooMax}`。subject 只能是自己或自己的随从，target 要看得见。通知 `saving-throw` `{creature, versus, save, saveType, roll, bonus, total, dc, success, pnp}`；`attack` 通知（原有字段不变）多 `parts`、`pnp`，技能检定照旧用 `skill-check`。AI 城主能力卡 `combat_numbers`（`stat_breakdown`、`attack_odds`，只读）。需求 745：物品豁免改为 PnP 默认开，模组整数设 -1 关闭。需求 749：`character-sheet` 的 `weapons.main／off` 多 `dice`（如 "2d6"）与 `parts[{source, name, amount, type}]`（source＝strength、enhancement、feat、class、effect、other；amount 为整数或骰子字串；type＝伤害类型位元；合起来是命中时武器骰以外加的实体伤害），另有 `weapons.naturals[]`（本轮每种天生武器一组，格式同 main；每组都有 `primary`）与每组的 `conditional[{source, name, amount, condition}]`（偷袭等精准骰、破邪／破善斩；不计入 flat、min、max）；parts 里 type 不同于武器的是别的类型的额外伤害。`bonuses[]` 每项多 `source`、`name`（其中 source＝enhancement 那行与 parts 的增强是同一笔）。另修：看角色面板不再花掉幸运点 |
| 685 | 需求 743（只 PnP）：濒死每轮 10% 稳定（幸运 `stabilize`）；物品豁免（模组整数 `OW_ITEM_SAVES`＝1 才开）；善业改用原攻击掷骰对守护者 AC；掷骰纪录多种类 4＝武器伤害，可重掷 |
| 684 | 需求 735-4 追加（`OW_EXTRA_NATURAL` 可带 `full` 与伤害类型）；740 第 3–8 点（`OW_UNTIL_ENCOUNTER_END`、伤害护盾 `NOREACH`、`Resist:Grapple`／`Disarm`／`Sunder`、`OpenWinter.StrikeTwo`、`OW_COUNTERATTACK`）；741（法术脚本的低伤害／治疗骰走幸运重掷） |
| 683 | 需求 736（幸运专长，只 PnP）：玩家第一次能用幸运时会问一次（到休息为止），`rankedskill`、`unbelievable`，以及 init、damage、caster、manifester、strengthbreak、sunder、cheatdeath、redirect 的引擎掛点 |
| 682 | 需求 735（只 PnP）：③自己握着接触法术（`OW_HOLD_TOUCH`，或把有害的接触法术放在自己身上），下一次徒手、天生武器或视同天生武器（嫁接武器 `OW_ALSO_NATURAL`）的近战命中放出；④不占格的天生攻击 `OW_EXTRA_NATURAL` |
| 681 | 需求 734：①`OW_Grant` 项目 `SpellDamageFire`（还有 Acid、Cold、Electrical、Sonic）：该类型的法术伤害每个受术者每次施法多这么多；②下一次命中的一次性脚本 `OW_NEXT_HIT_SCRIPT`、`OW_NEXT_HIT_KIND` |
| 680 | 需求 732：3.5 再生（生物 `OW_REGEN`、`OW_REGEN_BYPASS`，只 PnP） |
| 679 | 需求 731-8：活化咒语包卷（`OpenWinter.Engulf`，触及内两个以上敌人时自动做） |
| 678 | 需求 731-1：`fork_spelllike` 选填栏 `Su`＝1：这一项是超自然能力，施放不引发借机攻击（PnP） |
| 677 | 需求 725、730（只 PnP）：`fork_legendloc` 的 Grant 增 `focus_choice_train:技能,…`、`no_luck`、`shop_discount:百分比:单笔上限`、`leadership_cha2[:信物标签]`；Prereq 增 `anyfeat:行,行`、`canspeak` |
| 676 | 需求 728：生物皮肤（creature armour 槽）上的 OnHitCastSpell 被近战命中时照原版触发 |
| 675 | 需求 722-2（只 PnP）：`OW_UNCANNY_MIND`：只对能受心灵影响的攻击者保留敏捷调整 |
| 674 | 需求 718：传古能力 `sentient`（智能物品，DMG）由引擎实现，可在发掘页选取 |
| 673 | 需求 719（只 PnP）：`OW_SOLE_FOE`（单一敌人，神罚化身）、`OW_SHARED_WATCH`（思想链接，纯洁生物）、`OW_EXTRA_LIMBS`（蛛形额外四肢）；需求 721：`OW_CannotTarget`（限时不能以某生物为目标） |
| 672 | 需求 687 补五：`cheat-mark` 也收 `ZH_` 开头的名字（如锁链魔的 `ZH_CHAIN`） |
| 671 | 需求 687 补四（作弊台）：客户端请求 `cheat-mark`（给区域、脚下的圈、物件、模块写 `OW_`／`PRC_` 标记，可列出与清除）；区域脚本圈现在也认 `OW_RUNNING_WATER`、`OW_GROUND_KIND`、攀爬 DC 与其他地形文字标记；`cheat-weather` 的风速上限改 300（英里／时），设风、尘时固定天气 |
| 670 | 需求 714（炼金火，PHB；只 PnP）：`OpenWinter.Ignite` 可再推骰数、骰面、扑灭 DC（`OW_Ignite` 的第 4–6 参数）；DC＞0 的火要整轮动作过反射豁免（打滚 +2）才灭，0 照旧移动动作。没人操控的生物自己扑；玩家与同伴的环形菜单有「扑灭火焰」（请求 `douse`）；着火时有火焰特效、头像状态图标与讯息。酸性火焰：`OW_Ignite(目标, 1, 投掷者, 1, 4, 15)` |
| 632 | Request 773: one of a spell's sub-spells (spells.2da `SubRadSpell1..5` / `Master`) is cast with the master's slot or ability use; the spellbook info gives `subs` and `master`, and the radial menu opens the sub-spells |
| 631 | Request 772 (5): the `character-sheet` payload has `casting`: per class {class, name, casterLevel, ability, dcBase, spontaneous, slots[{level,max,left}], domains[{id,name}], school, prohibited[], powerPoints{max,left} or null, manifesterLevel} |
| 630 | Request 768 (1, 2, 4, 5): creature int `OW_NEXT_IGNORERESIST` (energy resistance the next slot cast passes); creature string `OW_SUDDEN_SCHOOL` (keeps `OW_SUDDEN_META` for those schools); `fork_spont` columns `Total` and `ToDomain`, `OW_SpontPickAsk` (`OpenWinter.SpontPickAsk`). |
| 629 | Request 766 item 3: a long job given to a creature, broken off by anything else it does, its time passable at once, the script told how it ended: `OW_WorkBegin`, `OW_WorkLeft`, `OW_WorkStop`, `OW_WorkSkip` (`OpenWinter.Work*`), creature locals `OW_WORKJOB_*` and `OW_WORK_*`. |
| 628 | Request 764: a script asks the AI Dungeon Master for a ruling on a player's words: `OW_AiDmReady`, `OW_AiDmAsk` (`OpenWinter.AiDmReady`, `OpenWinter.AiDmAsk`), the card `ruling` with the tool `give_ruling`, creature locals `OW_RULING_*`. |
| 627 | Request 761: `World.ActionCostGate` may refuse an action with a turn cost as it starts (turn-based budget for casting, items, skills, feats). |
| 626 | Request 760: a legacy item has +10 hardness, 50 hit points at least and +20 on saves; a broken one of one's own making leaves remains; `OW_LEG_X<slot>` special abilities are put on; the personal cost counts for PRC8's own spellbooks. |
| 625 | Request 759, class prerequisite rows: CASTGRP (ReqParam1 spell, ReqParam2 group, with GRPNEED), SIZE (ReqParam1 least size, 4 large), CASTERLEVEL (ReqParam1 level, ReqParam2 1 arcane, 2 divine, else either), NODEITY, DARKVISION, FLY, NOTTYPE (ReqParam1 a creature type name). |
| 624 | Requests 747 and 748 (2): `OpenWinter.WishEnchantPaid`; `OW_ONCE_DECLARE` and `DeclareBonusOnce`, a kept bonus used only when declared; `QuenchItem`, only an item's fire suppressed. A suppressed property can no longer be activated. |
| 623 | Request 746: each weapon in the `runescar-state` notify carries `resref` besides `item`, `name` and `equipped`. |
| 622 | Request 740 (2, 9): `OpenWinter.SpendPrepared` and `SpendPreparedAsk` use up a prepared spell for a script; after a spell is cast, the scripts of `fork_aftercast` (Feat, Script) and of the local `OW_AFTERCAST` run with the spell, its level and the allies it reached. |
| 621 | Request 717: classes.2da `ForkKnownDomain` 1, a spontaneous caster picks one domain at its first level, gets its granted feat and knows its spell of each level as it comes to cast it, over the table's number. And a player's level-up now gives the sect spells and asks the preferred element (requests 554, 716): only the non-player planner did. |
| 620 | Request 716 (fork_sect, shugenja): a sect spell is on the class's list at the sect's level, off the class list or not; the preferred-element requirement never asks for more than can still be learnt; a spell of the preferred element has +1 save DC. |
| 595 | 776 (2): feat.2da `ForkNotSubtype` bars subtypes from a feat (PnP). 779: past severe taint with both tracks, a humanoid takes TaintedServant (rises a round after dying) or TaintedRaver; ForkReq terms `corruption:N`, `depravity:N` |
| 594 | 766 (1, 2): a wind wall with `OW_WIND_ZONE_BLOCKS` stops Tiny or smaller flyers and gaseous creatures (PnP), `OpenWinter.WindWallBetween`; a ward's script and `OW_ON_WARD_INSIDE` are told `OW_WARD_OWNER_MOVED` / OWNER_MOVED |
| 593 | 737: a special mount (OW_MountCall) shares its master's spells (within 5 ft or ridden) and the higher base saves (PnP) |
| 592 | 735 (5, 7): a scripted wall is drawn as thick as it is (from 0.025 m; it still blocks 0.5 m); trace kind `OW_TRACE_EQUIP` (512) on items |
| 591 | 767 (1, 2, 8): fork_template `Req` (ForkReq terms; new terms `size:2\|3`, `dire`, `wis\|cha:3`; `CanTake` answers -9), `HitDieRacial` (HitDie only on non-player-class Hit Dice); a HitDie row now changes a player's hit points for the dice already taken; FeatsReplace keeps weapon proficiencies |
| 590 | 767 (3): remove curse takes a template off by its RemoveDC (OpenWinter.TemplateRemoveByMagic, `OW_TemplateRemoveByMagic`); fork_template `RemoveKills`, `DownCheck` (curst: falls instead of dying, level check after 1 hour then every 24) |
| 589 | Request 734 items 6, 8: `NWNX_Creature_GetFlatFooted` (`OW_IsFlatFooted`) answers as the attack roll does; a saving throw effect tagged `OW_SAVE_VS_CREATOR` counts only against whoever made it; creature int `OW_NO_HEAL` (simulacrum: no healing, no hit points from rest) and `OW_Repair`. |
| 588 | 734 (1): the Message link carries no whisper past medium range, out of or into silence, or where there is no open way |
| 587 | 748 (3): OpenWinter.SizeChange reaches gargantuan (6) and colossal (7), with their size modifiers (-4, -8) |
| 586 | 731 (3): fork_rebirth column Possess: the dracolich's spirit takes a corpse near its phylactery; proto-dracolich (OW_PROTO_DRACOLICH); OW_ON_REBIRTH data PROTO |
| 585 | 742: fork_form SizeStep and SpeedFeet; OW_HAS_<maneuver>; a spell in fork_form Spell may be used while polymorphed and a form's bars on casting don't stop it |
| 584 | 740 (1): fork_song is one system: songs by Label (SongBegin starts any row), free performances (Pool NONE), Skill/Rank for any row, OW_SONG_LABEL |
| 583 | 731 (5, 6, 7, 10): fork_template AbilityMax, StripFeats, FeatUses; StripKind also takes a race's spell-casting feats and their fork_spelllike rows; fork_form TrackBonus |
| 582 | 738: fork_lore_alias (a script's Lore checks and bonuses become Knowledge skills) |
| 581 | 726: racialtypes.2da ForkRaceCast (a race casts as a class of so many levels, classic rules) |
| 580 | 723: fork_favored_rise NeedPrior (only with a favoured enemy besides the class's own) |
| 579 | 724: a spell taken over with TakeOverConcentration goes back to its first keeper on a caster level check when the taker lets it drop |
| 578 | 723: fork_favored_rise (favoured enemy rises from classes other than the ranger) |
| 577 | 718 become_mount: item int OW_LEG_MOUNTED; OW_MOUNTS records may be Legacy |
| 576 | 720: OpenWinter.MakeSpellVessel, item locals OW_VESSEL_CAPACITY, OW_VESSEL_MAKER |
| 575 | 719 (9): fork_template ClassSkills, LanguagePicks; OpenWinter.TurnOne; effect tag OW_BRAND_EVIL; fork_form SkillMod |
| 574 | 719 (8, 12, 15): fork_template_class; fork_template TrickCap, TrainDC, TrainWeeks, Tricks, TrackBonus and fork_mountshop Template; fork_race_choice Req for template options; ForkReq race:, type:, align:, living, arcane:, divine:, ability terms |
| 573 | 719 (1, 4, 10): fork_template_spread (several spreading rules for a template); OW_ATTACKED_MORALE; fork_template Kin, KinBonus and OW_SPECIES |
| 572 | 需求 705：`mount-owned`／`mount-state` 每匹多 `trickNames`、`taskName`，`training` 多 `name` |
| 571 | 需求 707 补遗：fork_template `SpreadTypes`（生物类型名或种族行号，被害者须属其一；命中传染与吸取致死起身都看） |
| 570 | 需求 705（只 PnP）：购买坐骑（隨从类型 6，不占伙伴／魔宠／雇佣兵名额），寄放（每日 5 银、领回结清）、四格装备与行李负重、指令与工作训练、幼兽饲养、下命令与骑乘战斗检定；表 `fork_mountshop`、`fork_animaltrick`、`fork_animaltask`、`fork_saddle`；客户端请求 `mount-shop/-buy/-owned/-stable/-retrieve/-follow/-train/-train-cancel/-command/-gear/-gear-buy/-bag`，通知 `mount-state`；`OW_MountBuy` 等七个函数；事件 `OW_ON_MOUNT_EVENT`；驯养动物（skills 0）经典规则下仍视为不是人人可学，PnP 下对生物主动使用只给野性共感 |
| 542 | 需求 782：`fork_template` 选填 `Category`（分类名）、`Partial`（1＝有能力未实装）；建角与手册的模版清单按分类筛选并标「未实装」 |
| 541 | 需求 780 第 7 组与第 8 组后半（只 PnP）：`fork_auraeffect` 选填 `SaveImmune`、`Suppress`、`SuppressCost`、`Name`，Target 词 `notkind`、`notimmune`；请求 `aura-suppress`、通知 `aura-state`；冷却改按游戏小时；条件词 `fog`；`BloodDrain` 词 `cap`；标签 `OW_KEEP_REST`；`OW_WATCHED`；`OW_SOUL_DEFENSE` |
| 540 | 需求 772 第 3、6、7 项：`character-sheet` 加 `languages`、`languagePicks`、`levels`、`favoredClass`、`xpPenalty`、`levelAdjustment`、`ecl`、`resources`；请求 `learn-languages` |
| 539 | 需求 771（只 PnP）：凝视攻击（MM 名词解释）：`OW_SetGaze`、范围内对手各自回合开始跑脚本；移开视线／闭眼（`OW_GAZE_GUARD`，请求 `gaze-guard`、通知 `gaze-state`）；`OW_GazeReaches` |
| 538 | 保留（J6 的需求 768 重复实作已撤回，需求 768 见 J4 的列） |
| 537 | 保留（J6 的需求 766 第 3 项重复实作已撤回，见 629） |
| 536 | 需求 767 第 4–6 项（只 PnP）：后天兽化症的治疗（`OW_LycanCure`／`OW_LycanHoursSince`；移除疾病、医疗术、移除诅咒、破除结界直接生效）；兽化诅咒只经啮咬、体型差超过一级不传；`fork_disease` 的 `Dc` 可写 `10+HD/2+Cha`、`Incu` 可写 `1d3d` |
| 535 | 需求 763（只 PnP）：所有模组的传说地点入口：请求 `legend-travel`／`legend-return`／`legend-travel-state`，引擎自带场景与固定试炼（`fork_legendloc` 选填 `Scene`、`Trial`）。见《传说地点通用入口》。 |
| 534 | 需求 731 第 11 项（只 PnP）：污化（惊骇英雄）：肉体腐败与精神堕落两轨、门槛、24 小时后出症状、净化法术；`OW_GainTaint`／`OW_ReduceTaint`／`OW_TaintPoints`／`OW_TaintStage`；专长表 `ForkReqCorruption`／`ForkReqDepravity`。见《污化》。 |
| 533 | 需求 735 第 1、2、6 项：`OW_BelieveHazard`（电脑生物绕开它信以为真的危险）；下一个可变效果取最小扩到脚本自己乘的强效、属性伤害、负向等级、临时生命；场景的火 `OW_LightFire`／`OW_PutOutFire`／`OW_IsFireBurning`，水与燃料会让它熄灭。见《假象、取最小与场景火》。 |
| 532 | 需求 734 第 2、3 项：`OW_BlockArcaneRest(生物, 游戏小时)`／`OW_ArcaneRestBlocked`（梦魇术：休息照休、奥术不回）；联系物 `OW_ScryConnection(观看者, 目标)`、`OW_ItemConnection`、`OW_SetItemConnection`。见《奥术恢复阻止与联系物》。 |
| 531 | 需求 744 第 2 项：客户端请求 `why-not`（`what`＝feat／spell／skill／equip／action，`id`、`item`、`slot`、`cost`＝standard／move／full／swift／immediate、`token`）回同名通知 `{what,id,token,reasons:[{key,args,text}]}`；用引擎自己的检查，不改任何状态；AI 城主能力卡 `why_not`。键见下节 |
| 530 | 需求 733（只 PnP）：`fork_spelllike` 选填 `Rounds`（`1;Swashbuckler:11=2;Swashbuckler:20=3`，最后成立的算），该能力的法术留下的效果最多持续这么多轮；`OW_SUDDEN_META` 免费给的能量替换保留能量种类；新表 `fork_metafast`（Feat、Uses 可写 `3+INT`）：每日这么多次，自发施法加超魔不变成整轮（环位照旧） |
| 529 | 需求 739：feat.2da 先决新栏 `ForkReqSkillAny`（`49;50;51`）与 `ForkReqSkillAnyRanks`：列出的技能任一达到该级数即可（史诗施法的知识任一 24） |
| 528 | 需求 736 第 1 项：feat.2da 先决新栏 `ForkAnyFeats`（`id;id;…`）与选填 `ForkAnyCount`（要其中几个，缺省 1），供超过 OrReqFeat 五栏或「任两个」的专长 |
| 527 | 需求 731 第 4、9 项（只 PnP 模板用）：灵魂毁灭（`OW_SOUL_DESTROYED`）或被灵魂束缚的死者，命匣／返魂复生与转生也一律拒绝（复活效果与重生钮原本就拒绝）；`fork_rebirth` 的 Days 与 `OW_REBIRTH_DAYS` 可在末尾加 `w` 表示按周（`1d6w`），多个物件共用命匣标签时留一个就够（旱巫妖五个卡诺皮克罐）；`fork_template_cond` 新条件字 `wet`（见下节） |
| 526 | 需求 729（只 PnP）：`OW_Grant` 的 `AC` 项可带条件 `AC\|Subtype:Cold,Align:Evil`（`Type:`、`Race:` 同样可用），只对符合条件的攻击者算 |
| 525 | 需求 727：feat.2da 先决新栏 `MinRefSave`、`MinWillSave`（基础反射／意志豁免，读法同 `MinFortSave`） |
| 524 | 需求 722 第 1 点（只 PnP）：`OW_CastAs` 复制的法术若在 `fork_powers` 有 `Script`，跑那支脚本（算异能；不增幅、不套超灵专长，`OW_PSI_*` 照这次复制填） |
| 523 | 需求 718 的透视（`xray`）与长效伙伴（`companion`）两项；客户端通知 `map-sense`；可选表 `fork_legacy_companion`；见「传古能力」 |
| 522 | 需求 719 第 5、6、11、13、14、16 项（模版）：读心反噬、梦育生物、神血生物的数值与反预言、模版死亡脚本列 `OnDeath`、魂能速度、`OW_PP_BONUS` 算灵能生物、活化咒语（`OpenWinter.LivingSpellReady`），见「模版的戒备（需求 719）」 |
| 521 | 需求 718（《传古武器》脚本类能力）：引擎自己做 `never_flatfooted`、`darkvision`、`concealment`、`regeneration_ring`、`feather_fall`、`nondetection`、`shock_charge`、`moment_prescience`、`metamagic*`、`metapsionic*`、`spell_storing`、`creature_insight`、`gust`，见「传古能力」 |
| 520 | 需求 706 第 8、19 项（墙面材质 `OW_WALL_MATERIAL`、`OW_CLIMB_EARTH`、`OW_STONEWORK_SEARCH`；复活清 `OW_SOUL_DESTROYED`）；`cheat-nocost` 另不扣 PRC8 新法术书的次数；需求 712（自制传古物品的增强加值取开启格 `OW_LEG_P<i>` 的最大值）；传古「强化移动」按所选方式（0 陆地、1 游泳、2 飞行、3 攀爬，只加已有的移动方式）加速度（`OW_LEG_SPD<n>`）。 |
| 519 | 需求 687 补三（作弊台零消耗）：请求 `cheat-nocost {target?,on?}`，生物整数 `OW_CHEAT_NOCOST`。开着时法术位、灵能点（含 PRC8 的 `PRC_PowerPoints`）、专长与歌曲等每日次数、招式、传奇法术位、道具充能与次数、施法的材料与金币经验都不扣。 |
| 518 | 需求 697（传古个人代价，《传古武器》第 1、4 章）：自制传古物品的代价永久记在角色身上（`OW_LEGCOST_*`），扣攻击、豁免、技能、生命上限、法术位、施法者等级、显能者等级、灵能点、技能点；到级且做过那一阶仪式就付，付不出则传古能力停在那一级；放弃或物品被毁整笔归还。只给 C# 接口 `ForkLegacyCost`，不加脚本函数和请求。 |
| 517 | 需求 694（传古物品能力，《传古武器》）：引擎知道一件传古物品有哪些能力（表 `fork_legacy_item` 或物品本地 `OW_LEG_*`），类法术能力可启动、常驻能力自动套上、每日次数休息回满；传古斗士的次级／高级仪式免金币、替换能力、额外次数；`legacy-open` 加 `abilities`，新请求 `legacy-use`、`legacy-swap-list`、`legacy-swap`、`legacy-extra`；事件 `OW_ON_LEGACY`；七个传古专长（按专长 LABEL 认）与请求 `legacy-feat-pick`、`legacy-channel`、`legacy-master`、`legacy-transfer`。 |
| 516 | 修正：`cheat-cast`（与 `cheat-know` 的契灵）不再被材料成分、法器、付费、声音、位面魔法特性或干扰施法挡下；`cheat-list` 把 PRC8 灵能异能归回灵能组。需求 687 K、L：请求 `cheat-systems`、`cheat-know`、`cheat-forget`；`cheat-list` 加灵能异能、祈唤、招式、契灵、言灵、秘术、符文疤、传奇法术、语言九种清单；`cheat-restore` 另回满每周次数、PRC8 灵能点与传奇法术位、灵能专注、伙伴与从属。 |
| 515 | 需求 687 第一批（作弊台服务端）：`cheat` 的经验走 SetXP、物品属性记录整份保存（`cheat-swap` 不再把临时属性变永久）；新 key `hp`、`ability:N`、`known:职业:法术`、`flag:noprereq`；新请求 `cheat-restore`、`cheat-clear`、`cheat-cast`、`cheat-learn`、`cheat-give`、`cheat-item`、`cheat-itemtype`、`cheat-prop`、`cheat-list`（见请求表）。 |
| 514 | 需求 681：`fork_feat_save` 选填栏 `HideScript`（1＝PnP 下脚本函数 `GetHasFeat` 对该专长回 FALSE，引擎自己的判定照常）、`Except`（`;` 隔开的脚本名，这些脚本照旧看得到）。给引擎接手 PRC 脚本本来在算的加值用：这样的行必须和引擎一起上，旧引擎会算两次。 |
| 513 | 需求 678（`fork_choice` 收尾）：Options 新来源 `spells:<spells.2da 栏>:<上限表>`（列 Level 职业等级、Max 最高环级、Top 最高环最多选几个；不列要经验成分的法术；窗口按环级分组、可按名字筛）；Count 可写 `class:<职业>:<级 \| 分隔>`（每到一级多一个）；`level:` 末尾加 `:all`＝拿到专长前已到的里程碑也算；选项表可加 `Not` 列（专长号 `\|` 分隔，有任一就不列）；Unless 可多条（`;`），新增 `token:<名>`（PRC8 旧选择有值就不问）与 `token:<名>#`（`<名>1`、`<名>2`…有值的个数算作已选次数）。 |
| 512 | 需求 677 D（CM 蠕行之眼、无形之手，只 PnP）：`OW_SeverPart`：眼或手离体成一个小生物（施法者的复制体，AC 20、生命 2／5、躲藏与潜行＝施法者等级），玩家像操控同伴一样切过去（视角跟着走，本体站着不动）；轮盘「分离部位」里操控／接回（要在 2 米内，移动动作）。离体期间本体最大生命 −2／−5；被毁要 1d4 小时长回（眼：期间目眩）。手带走主手武器、接回时还。C#：`ForkSeveredPart`；客户端请求 `part-control`、`part-rejoin` `{kind}`。 |
| 511 | 需求 677 H（邪术「危险谜罩」，PHB 迷罩用在物件上，只 PnP）：`OW_Veil`／`OW_Unveil`／`OW_SawThrough`：可置放物换外观（placeables.2da 行）、任何物件换名；检视或使用它的生物掷一次意志豁免看穿，看穿者受 Nd6（法术抗力只挡伤害）。外观对所有人都一样，看穿的人另在检视卡上看到真名。C#：`ForkVeil.Apply／Remove`。 |
| 510 | 需求 675（A14 契灵）：`OW_Grant` 新项目 `HP`（最大生命值加减，随来源收回）、`SlipperyMind`（>0 即有，PHB p.51：附魔系法术豁免失败后下一轮同 DC 再掷一次，成功就结束该施法者该法术的效果；只 PnP）；攻击条件 `LowerHD`（目标生命骰比攻击者少）。`fork_auraeffect` 的 ac／save／attack／skill 填负数＝减值（配 Target enemy 与 Local 开关做减值灵光）。`OW_NEXT_ATTACK` 条件加 `ONLY:阵营`、`RACE:racialtypes 行`、`TYPE:生物类型`；能量骰直接用 `EffectDamageIncrease` 的伤害类型。需求 654 补充（C）：`choice-data` 的 options 多 `desc`（说明）、`icon`（图标 resref，可空）、`why`（空＝可选；已选过、已经会、先决条件不满足的也列出来并写原因，anyfeat 除外）；`table:` 来源可另给 Desc、Icon 栏。需求 674：创角／升级／职业规划器的职业列表加「模板职业」筛选按钮与卡片标签（职业数据多一栏 `templateClass`；客户端与服务器都要新版）。 |
| 509 | 需求 654（通用「选一项」）：新表 `fork_choice.2da`（见下方表说明）：职业或专长要求的一次性选择，该选时玩家端自动弹窗（现代与经典界面都有），结果记在角色身上。客户端请求 `choice-open`、`choice-pick`，通知 `choice-data`；脚本 `OW_ChoiceOpen`、`OW_ChoicePicked`。需求 666：脚本问话窗（PromptWindow）过场模式中也看得到。需求 667、670：`fork_choice` 多了异能清单与学会异能、神祇偏好武器（`fork_deity` 选填列 `Weapon`，多把用 `|`）、休息重选、人物等级里程碑、已有专长时另选。需求 665 第 4 项（XPH 心灵术士杀手，只 PnP）：`OW_POWER_IMMUNE` 灵能免疫；`OW_DISPEL_PSIONICS`／`OW_DispelPsionics` 解除灵能爆发。 |
| 508 | 需求 631 更正（O3）：`fork_gunfx` 加 `Weapon` 栏（fork_weapons 行号），枪是借弩的基底物品做的，按 baseitems 分不出来。客户端从装备外观拿到行号（`ItemVisual` 护甲部件后多一格，协议不变）；客户端与服务器都要新版。 |
| 508 | 需求 631 更正（O3）：`fork_gunfx` 加 `Weapon` 栏（fork_weapons 行号），枪是借弩的基底物品做的，按 baseitems 分不出来。客户端从装备外观拿到行号（`ItemVisual` 护甲部件后多一格，协议不变）；客户端与服务器都要新版。 |
| 507 | 需求 650（XPH 灵冠、灵容，只 PnP 灵能系统开着）：物品整数 `OW_PSI_POOL`（现有点数）、`OW_PSI_POOL_MAX`。**灵冠**＝有点池且带异能 CastSpell 属性的物品：要戴着、异能在使用者的异能列表上，从池里扣该异能点数，可用池点增幅（照 `OW_PSI_AUGMENT`，总消耗不超过使用者显能者等级，不能用自己的点）；显能者等级取使用者与物品较高者，豁免 DC 用使用者的；不动充能次数。**灵容**＝只有点池的物品：`OW_PsiPoolSource(生物, 灵容)` 选为来源（要同调 10 分钟），之后自己的异能若灵容够付就全由灵容付，不够就全用自己的点；`OW_PsiPoolCharge(生物, 物品, 点数)` 把自己的点一换一存进去。 |
| 507 | 需求 650（XPH 灵冠、灵容，只 PnP 灵能系统开着）：物品整数 `OW_PSI_POOL`（现有点数）、`OW_PSI_POOL_MAX`。**灵冠**＝有点池且带异能 CastSpell 属性的物品：要戴着、异能在使用者的异能列表上，从池里扣该异能点数，可用池点增幅（照 `OW_PSI_AUGMENT`，总消耗不超过使用者显能者等级，不能用自己的点）；显能者等级取使用者与物品较高者，豁免 DC 用使用者的；不动充能次数。**灵容**＝只有点池的物品：`OW_PsiPoolSource(生物, 灵容)` 选为来源（要同调 10 分钟），之后自己的异能若灵容够付就全由灵容付，不够就全用自己的点；`OW_PsiPoolCharge(生物, 物品, 点数)` 把自己的点一换一存进去。 |
| 506 | 需求 652（C，职业资源窗原生化）：客户端请求 `psi-focus`（无参数）：受控角色花整轮动作进入灵能专注（XPH p.37：专注检定 DC 20，战斗中 PnP 下引发借机攻击）。回 notify `psi-focus` `{result}`：`ok`、`failed`、`focused`（本来就专注）、`notpsionic`、`noaction`。C#：`PsiFocusRequest`。 |
| 506 | 需求 652（C，职业资源窗原生化）：客户端请求 `psi-focus`（无参数）：受控角色花整轮动作进入灵能专注（XPH p.37：专注检定 DC 20，战斗中 PnP 下引发借机攻击）。回 notify `psi-focus` `{result}`：`ok`、`failed`、`focused`（本来就专注）、`notpsionic`、`noaction`。C#：`PsiFocusRequest`。 |
| 505 | 需求 624 简化处照原书补齐（Complete Mage 魔焰信徒、魔焰术师）：不洁之焰与意志之力改成只用一次（目标下一次意志豁免／自己下一次对心灵影响〔含恐惧〕的豁免，不论成败都用掉；效果第四个字符串 `OW_ONCE_FX|next|加值|豁免种类`）；守护灵光改成游戏本身的防护邪恶法阵范围效果（周围盟友也受益、挡心灵控制）；神之眷顾看角色所信神祇在 `fork_deity` 的阵营，查不到才用自己的；狂野之怒的 +2 只算近战武器与魔焰（魔焰伤害也加）；魔焰织法用能量类异变时把该目标受到的法术能量伤害改成那种能量；法术之焰、远射之焰只接施法时间不超过标准动作的法术（超魔化的自发施法与 `fork_casttime` 超过 6 秒的不接）；远射之焰传到的接触法术不再掷接触检定。 |
| 505 | 需求 624 简化处照原书补齐（Complete Mage 魔焰信徒、魔焰术师）：不洁之焰与意志之力改成只用一次（目标下一次意志豁免／自己下一次对心灵影响〔含恐惧〕的豁免，不论成败都用掉；效果第四个字符串 `OW_ONCE_FX|next|加值|豁免种类`）；守护灵光改成游戏本身的防护邪恶法阵范围效果（周围盟友也受益、挡心灵控制）；神之眷顾看角色所信神祇在 `fork_deity` 的阵营，查不到才用自己的；狂野之怒的 +2 只算近战武器与魔焰（魔焰伤害也加）；魔焰织法用能量类异变时把该目标受到的法术能量伤害改成那种能量；法术之焰、远射之焰只接施法时间不超过标准动作的法术（超魔化的自发施法与 `fork_casttime` 超过 6 秒的不接）；远射之焰传到的接触法术不再掷接触检定。 |
| 504 | 需求 642（只 PnP）。`OW_PolymorphAs(生物, 蓝图, 最多生命骰, 秒)`：照生物蓝图的力敏体、天生护甲、外观体型、种类、音色、天生武器变形（一般的变形效果；构装／元素／异界／不死只有同种类能变，虚体不行；变形时回复等于角色等级的生命）。`OW_SilverCordHit(攻击者, 旅者, 伤害)`：银线硬度 10、生命 20，受损要过强韧 DC 13 否则回到身体，砍断即死；之后跑模组字串 `OW_ON_CORD_CUT` 的脚本，旅者字串 `OW_CORD_RESULT`＝returned／severed，累积伤害在整数 `OW_CORD_DAMAGE`。`OW_EffectMuteSounds()`：身上有它的生物没有脚步声与叫声。（掷骰后才决定的加值已有 `OW_EffectBonusOnce`；星界旅团的熟悉度加值用 `OW_AstralBegin` 的 nModifier。） |
| 504 | 需求 642（只 PnP）。`OW_PolymorphAs(生物, 蓝图, 最多生命骰, 秒)`：照生物蓝图的力敏体、天生护甲、外观体型、种类、音色、天生武器变形（一般的变形效果；构装／元素／异界／不死只有同种类能变，虚体不行；变形时回复等于角色等级的生命）。`OW_SilverCordHit(攻击者, 旅者, 伤害)`：银线硬度 10、生命 20，受损要过强韧 DC 13 否则回到身体，砍断即死；之后跑模组字串 `OW_ON_CORD_CUT` 的脚本，旅者字串 `OW_CORD_RESULT`＝returned／severed，累积伤害在整数 `OW_CORD_DAMAGE`。`OW_EffectMuteSounds()`：身上有它的生物没有脚步声与叫声。（掷骰后才决定的加值已有 `OW_EffectBonusOnce`；星界旅团的熟悉度加值用 `OW_AstralBegin` 的 nModifier。） |
| 503 | 需求 641（只 PnP）：玩家检视生物时（右键检视与 ActionExamine），执行被检视者局部字串 `OW_EXAMINE_SCRIPT` 与模组同名字串里的脚本（分号隔），OBJECT_SELF＝检视者，检视者局部物件 `OW_EXAMINEE`＝被检视者；脚本写在检视者局部字串 `OW_EXAMINE_NOTE` 的文字加在检视卡描述前面，只有这个检视者看到。 |
| 503 | 需求 641（只 PnP）：玩家检视生物时（右键检视与 ActionExamine），执行被检视者局部字串 `OW_EXAMINE_SCRIPT` 与模组同名字串里的脚本（分号隔），OBJECT_SELF＝检视者，检视者局部物件 `OW_EXAMINEE`＝被检视者；脚本写在检视者局部字串 `OW_EXAMINE_NOTE` 的文字加在检视卡描述前面，只有这个检视者看到。 |
| 502 | 需求 638：行动模式 102「甲刺副手攻击」（只 PnP，穿带刺护甲时才列出），开关设生物整数 `OW_ARMOR_SPIKES`（需求 632）；客户端走现成的 `action-mode` 请求。 |
| 502 | 需求 638：行动模式 102「甲刺副手攻击」（只 PnP，穿带刺护甲时才列出），开关设生物整数 `OW_ARMOR_SPIKES`（需求 632）；客户端走现成的 `action-mode` 请求。 |
| 501 | 需求 643（只 PnP）。①喷吐瞬发：`spells.2da` 新栏 `ForkBreath`（1＝喷吐攻击）；施法者局部整数 `ZH_QUICKEN_BREATH` 非 0 且 `MaximizeBreath` 为 0 时，这类法术（专长发动或施法）只花迅捷动作。②新表 `fork_natural_energy.2da`（Local、Kind、Dice、Type、TypeLocal、While）：局部整数 `Local` 非 0 时，`Kind`（`fork_natural` 的 Kind，如 bite；natural＝任何天生武器）的命中多 `Dice` 能量伤害，类型 `Type`，或 `TypeLocal` 那个局部整数里的 DAMAGE_TYPE_*；`While`（`rage` 或法术行号，分号隔）都不在身上时局部整数清掉；重击不翻倍。暴怒吸取一行：`ZH_FURIOUS_INHALE bite 2d6 Fire ZH_FURIOUS_TYPE rage`。 |
| 501 | 需求 643（只 PnP）。①喷吐瞬发：`spells.2da` 新栏 `ForkBreath`（1＝喷吐攻击）；施法者局部整数 `ZH_QUICKEN_BREATH` 非 0 且 `MaximizeBreath` 为 0 时，这类法术（专长发动或施法）只花迅捷动作。②新表 `fork_natural_energy.2da`（Local、Kind、Dice、Type、TypeLocal、While）：局部整数 `Local` 非 0 时，`Kind`（`fork_natural` 的 Kind，如 bite；natural＝任何天生武器）的命中多 `Dice` 能量伤害，类型 `Type`，或 `TypeLocal` 那个局部整数里的 DAMAGE_TYPE_*；`While`（`rage` 或法术行号，分号隔）都不在身上时局部整数清掉；重击不翻倍。暴怒吸取一行：`ZH_FURIOUS_INHALE bite 2d6 Fire ZH_FURIOUS_TYPE rage`。 |
| 500 | 需求 637 第 1 项（血脉互斥）：`feat.2da` 新栏 `ForkExclusive`（组名）：同一组的专长一个角色最多有一个；创角、升级、`NWNX_Creature` 的专长先决查询都挡；以它们为先决的专长照常。29346、29351 填 `Heritage`。 |
| 500 | 需求 637 第 1 项（血脉互斥）：`feat.2da` 新栏 `ForkExclusive`（组名）：同一组的专长一个角色最多有一个；创角、升级、`NWNX_Creature` 的专长先决查询都挡；以它们为先决的专长照常。29346、29351 填 `Heritage`。 |
| 499 | 需求 631（枪械外观）：新表 `fork_gunfx.2da`，按 baseitems 行给枪自己的待机／射击动作、走路手臂动作、枪口火光、开火声、弹体模型或光束颜色；只改外观与声音，不动命中伤害；没列的武器照旧。不加脚本函数。 |
| 498 | 魔焰打虚体（MM p.310）：能量型异变（火、冷、酸、电、音，含硫磺／强酸的后续伤害）有 50% 机率无效；普通魔焰、负能量、狱火不受影响；`fork_inv_blast` 加可选列 `Ghost`（1＝照常命中，心灵之焰填 1）。只 PnP。 |
| 497 | 需求 624 第 3、4 项（魔焰信徒、魔焰术师，Complete Mage；次元锚 PHB p.221；原生魔焰 INVOCATIONS 开着才有接魔焰的部分）：①`OW_EffectDimensionalAnchor`：原生次元锚效果，挡 `OW_CanTeleport`、位面旅行与进入以太／影子层；`fork_inv_blast` 的 `Effect` 另认 `anchor`（只对 `VsRace`／`VsEvil` 符合者；`Rounds` 0＝每施法者等级 1 分钟），神圣魔焰用它。②`OW_DivineGift(信徒, 眷顾, 目标)`：8 种神之眷顾，花一次驱散／喝斥不死、迅捷动作；会哪些看 `OW_DIVINE_GIFTS` 位或 `fork_divine_gift`（Gift Feat）。③`OW_EldritchArm(施法者, 方式)`：1 魔焰织法（法术生效后把所选异变的效果加在目标上，每天 3＋魅力次）、2 法术之焰（区域奥术随魔焰命中、以目标为中心）、3 远射之焰（接触奥术随魔焰命中）；都是整轮动作，没打中法术就浪费。心灵之焰打虚体不受失误率：魔焰伤害本来就不走失误率，无须改。 |
| 496 | 需求 624 第 2、5 项（启迪之魂、狱火术师；原生魔焰，系统 INVOCATIONS 开着才有）：①`fork_inv_dice` 表（Class From Every Dice Max）：不加魔焰师等级的职业按自己的等级加魔焰骰（如启迪之魂 2/4/6/8/10 级各＋1d6）。②`fork_inv_blast` 加可选列 `PerDie`（每骰加多少伤害）、`VsRace`（只对这个种族）、`VsEvil`（只对邪恶）、`Native`（1＝不必学会这个异变／塑形，职业给的）：心灵之焰、神圣魔焰可纯用数据写。③狱火魔焰：生物整数 `INV_HELLFIRE`（PRC8 自己的开关）不为 0，魔焰对每个命中目标再加 狱火术师等级×2d6 魔法伤害，每次射出花 1 点体质伤害（没有可给的就当普通魔焰）；`OW_INV_HELLSHIELD` 不为 0（3 级）：近战攻击它的生物挨一发狱火（反射 DC 10＋半角色等级＋魅力调整值减半，每次 1 点体质伤害）。④`OW_HellfireInfuse(生物, 种类)`（2 级，迅捷动作，每天魅力调整值次，至少 1，`OW_UNTIL_REST_HELLINFUSE` 计数）：下一次用物品施法套上强化(1)／扩大(2)／延长(3)／能量替换(10＋1 酸 2 冷 3 电 4 火 5 音)。 |
| 495 | 需求 617（强化夹击的鳞族盟友）：生物整数 `OW_FLANK_ALLY_EXTRA`＝同种族盟友与这个生物夹击同一目标（按位置，只 PnP）时，盟友的夹击加值也再加这么多（设 2＝+4，与自己的 `OW_FLANK_EXTRA` 同数）；取最大，不叠加。 |
| 494 | 需求 617 余下两项（喷吐小偷、卓尔用毒）：①`OW_BreathStealDice(生物, 骰数)`：偷袭龙时牺牲的偷袭骰数（两个以上，奇数多出的一个不牺牲，0＝不用，默认 0）；打中的偷袭伤害就少那么多骰，龙的喷吐推迟骰数一半轮（龙的生物浮点 `OW_BREATH_BLOCKED_UNTIL`＝游戏时间；不累计、取最久；`fork_breath` 的喷吐检查读它，自己写喷吐的龙脚本也可读）。龙免疫偷袭则本来就不是偷袭，也就免疫这个。只 PnP。②`OW_PoisonMishap(使用者, 毒行, 当时)`：DMG 3.5「使用毒物的危险」：当时 0＝抹毒（5%）、1＝抹毒武器攻击掷出自然 1（反射 DC 15）才不会毒到自己，毒到了就把这个毒作为非凡效果加在使用者身上，回 1；生物整数 `OW_POISON_USE`＞0（卓尔用毒训练）或 `fork_poison` 新栏 `Use` 为 1 的行符合（专长、职业、种族同毒抗）就永不中招。只 PnP。强化夹击里「其他鳞族盟友也 +4」要等 zh-api-combat 的 `OW_FLANK_EXTRA`（593c7de6）进 zh-rel 后接着做。 |
| 493 | 需求 597 第 2–6、8、17、22、24 项（豁免来源、种类标记、死亡来源、吸入、稳固、禁类动作、造物、变形保留灵能、能量操控即时触发）：①`OW_EffectSaveVersus` 的种类另认来源名 `SRC_POWER`（灵能，类灵能也算）、`SRC_SPELL`（既非灵能也非类法术的法术）、`SRC_SPELLLIKE`（类法术或类灵能；超自然在 `fork_spell_effect` 给 `SRC_SUPERNATURAL`）：防护灵能＝`OW_EffectSaveVersus(SAVING_THROW_ALL, 2, "SRC_POWER")`。②`OW_CreatureKind／OW_CreatureKindSet`：新表 `fork_creaturekind`（Kind Race Appearance Feat）或生物整数 `OW_KIND_<种类>`；`SUNLIGHT` 怕阳光、`UNDEADLIKE` 当不死看（软泥、霉菌）；`OW_DispelDarkness(位置, 半径, 等级)` 驱散范围内黑暗描述的法术区域。③`OW_DeathRaiseOnly／OW_SpellRaises`：生物整数 `OW_RAISE_ONLY`＝尸体只能用复生类法术救回（表 `fork_raiseclass`）。④吸入：`fork_spell_effect` 的种类 `INHALED`、`OW_SpellInhaled`、生物整数 `OW_NO_INHALE`（屏住呼吸，不受这类法术）。⑤`OW_Stability(生物, 冲越)`＝绊摔、冲撞抵抗用的稳固加值（`fork_stable`，早就在引擎里用，现在脚本能问）。⑥`OW_EffectForbidActions(位元)`／`OW_ForbiddenActions`：禁类法术能力、类灵能能力、要启动的物品、超魔、超能专长。⑦`OW_CreateCreation`／`OW_CreationCode`：造物（体积、材质、原料物品、精制品、放在近处地上）；新表 `fork_creation`。⑧`OW_PolymorphKeepsPowers`：生物整数 `OW_POLY_KEEPS`＝变形后仍能用自己的法术与灵能。⑨`OW_EffectEnergyDice` 加 `bWaiting`、`OW_EnergyDiceArm`：先不生效，即时动作脚本再启动。 |
| 492 | 需求 596 第 2、5 项（对抗读心类的豁免加值；认出灵能物品与显能者等级）：①`OW_EffectSaveVersus(豁免, 加值, 种类)`：一个只对某些「种类」的法术／异能才算的豁免加值（豁免 SAVING_THROW_ALL／FORT／REFLEX／WILL；种类＝`fork_spell_effect` 的效果型态名，`;` 隔开，例如 `MINDREADING`）；对「有其中一种型态的法术」掷豁免时才加（同类取最高），别的豁免不加；思维隐匿（XPH）：`OW_EffectSaveVersus(SAVING_THROW_ALL, 4, "MINDREADING")`，读心法术在 `fork_spell_effect` 标 MINDREADING。②`OW_ItemPsionicLevel(物品)`＝灵能物品的显能者等级，0＝不是：物品整数 `OW_ITEM_PSIONIC`（灵能制作专长做出来的物品自动带），或新表 `fork_psiitem.2da`（Resref、Level）列的蓝图；解除灵能的难度＝11＋它。 |
| 491 | 需求 565 第 11 项（附身者用标准动作离开）：请求 `possession-leave`（无参数，对玩家当前控制的宿主）：宿主的附身者生物整数 `OW_POSSESSION_LEAVE` 不为 0 才受理（由那个异能的脚本设，如晦暗掌控），花一个标准动作（`TurnEconomy.Spend`，PnP 下本轮没有标准动作就不行），然后 `ForkPossession.End(宿主, 0)`；检视事实 `canLeavePossession` 给客户端，放射菜单自身圈（第 5 格，排在魔宠放手之后）多一项「Leave Body」。结束时仍发原来的附身结束事件。 |
| 490 | 需求 617（G11：医疗之池、呵斥龙类）：①医疗之池＝新表 `fork_healpool.2da`（Feat、Mult 默认 5、Plus 默认 1、Classes 职业行 `;` 分隔其等级相加＝施法者等级，空＝总等级）每日点数 ＝ Mult×(Plus＋等级)；`OW_HealPoolLeft(生物, 专长)` 看今天还剩几点，`OW_HealPoolHeal(施治者, 专长, 目标, 点数)` 花点数治疗并回传花掉的点数：活的生物只治到缺的血量、只花那么多；不死生物当正能量伤害、全花。花掉的点数记在生物整数 `OW_UNTIL_REST_HEALPOOL_<专长号>`，休息归零。触摸、谁能治、怎么启动（专长配法术脚本）归脚本；永久失去一个四环法术位用 `fork_variant` 的 SlotLoss。只 PnP。②呵斥龙类不用新引擎：驱散／震慑本来就能对别的种族用（`fork_turnkind`，需求 393）——保留 Turn Undead 专长（294），变体给标记专长 28808，`fork_turnkind` 写一行 Feat 28808、Race＝龙类的 racialtypes 行、Only 1（不再影响不死）。 |
| 489 | 需求 625（打造物品时用「使用魔法装置」检定代替缺的法术，CAr p.8 邪术师点化物品，只 PnP）：新表 `fork_craftskill.2da`（Feat 持有、Class＋MinLevel 职业等级、两者都写＝都要，Skill 技能行或 Label、DcArcane、DcDivine 基础难度再加法术环级、ForkSystemOnly）；`ItemCreationJobs` 的法术来源（自己的法术、卷轴、魔杖、每日物品、帮手）都没有时最后一个来源。看（能不能做）＝取 20 不掷骰不花东西；真做才掷一次（可取 10）；失败＝这件物品做不成（花费不丢，工作等着），同一法术在升一级之前不能重试（生物整数 `OW_CRAFTSKILL_FAIL_<法术号>`＝失败时的总等级）。奥术（Bard、Wiz_Sorc 列）用 DcArcane＋最低环级，否则神术（Cleric、Druid、Ranger、Paladin）用 DcDivine＋环级；必须在该技能有等级。 |
| 488 | 需求 605（技能精纯：玩家自己挑 3＋智力调整值个技能，这些技能随时可取 10，PHB p.51）：新表 `fork_skillmastery.2da`（Feat、Count 默认 3、AddInt 1＝加智力调整值（至少共 1）、ClassOnly 1＝只能挑本职技能、Prefix 空＝挑选存在生物字串 `OW_MASTERY_<专长号>`，有写＝每挑一个另设整数 Prefix＋技能行＝1，如掘探者的 `OW_MASTER_SKILL_`）；有专长又有欠的挑选时，伺服器每 2 秒自己开选单一次问一个（走现成 `prompt-choice` 窗口；取消＝本次登入不再问），挑完 `ForkSkillIf.TakesTen` 就认；`OW_SkillMasteryAsk(玩家)` 重开、`OW_SkillMasteryOwed(生物)` 看还欠几个。客户端 `prompt-choice` 窗口超过 8 行改成可滚动（578 的清单也用得到）。 |
| 487 | 需求 578 第 2 项（让玩家从脚本临时做的清单里挑一项，如专长吸取／异能盗贼挑目标身上的专长或异能）：`OW_PickFromList(玩家, 标题, 行, 回呼脚本)`，行＝一行一项「键\|文字」（只写文字时键＝行号），至多 200 行，用现成的 `prompt-choice` 窗口（客户端不用改）；回呼以玩家为 OBJECT_SELF，`OW_GetPickedKey`（取消＝""）、`OW_GetPickedIndex`（取消＝-1）、`OW_PromptOk` 读答案。文字原样显示，翻译归脚本。`ForkPrompt.Choose` 多一个选填的取消回呼。 |
| 486 | 需求 564 第 13 项（物件体积，隔离术「每级 2 立方尺」）：`OW_ObjectVolume(物件)`＝立方尺数，先看物件整数 `OW_VOLUME_CUFT`，再看新表 `fork_volume.2da`（`Type` Item／Placeable／Door、`Row` 物品的 baseitems 行或放置物／门的外观行、`Cuft`），都没有＝-1；资料由 A3 等线填。同时回复 564 第 2、3 项不用新接口：话语用模块的 `Mod_OnPlrChat`（`GetPCChatMessage`／`SetPCChatMessage` 改字、`NWNX_Chat` 注册的聊天脚本可跳过，让玩家自己挑那个词用 `OW_PromptText`）；声源用 `SoundObjectStop` 关掉原声再 `SoundObjectPlay` 新声。 |
| 485 | 需求 564 第 12 项（施展者造成可见环境变化的事件）：NWNX 事件 `OW_ON_VISIBLE_CHANGE` 跑在造成变化的人身上（数据 KIND＝`area` 或 `script`、SPELL_ID、AREA、POS_X／Y／Z）。生物做出一个没藏起来的区域效果时引擎自己发（KIND `area`）；脚本自己造成的变化（变出的墙、改变的地形）用 `OW_NotifyVisibleChange(行动者, 位置, 法术)` 发（KIND `script`）。事件不能跳过；谁在看（遮蔽心灵的受术者）由处理器自己找（法术脚本记着）。 |
| 484 | 需求 629（强行军计时，DMG p.164，只 PnP 且「饥渴与疲乏」规则开着）：玩家生物整数 `OW_WALKED_SECONDS`＝自上次休息起在陆地上移动的游戏秒数（飞行、游泳、钻地、攀附时不算；休息后清零，靠清除 `OW_UNTIL_REST_` 变量的老办法，标记是 `OW_UNTIL_REST_WALKED`）；`OW_WalkedSeconds(生物)` 读同一个数。体质检定本身（8 小时后每小时一次、DC 10 起每次 +1、失败 1d6 非致命）是 G1 在 `ForkWeather` 步进里做。 |
| 483 | 需求 624 第 1、6 项（邪术进阶职业加邪术师等级改由资料表，不再写死职业行号 162／184／185）：新表 `fork_invlevels.2da`（`Class` 职业行号、`Feats` 专长行号 `;` 隔开、`Halved` 1＝取一半向上进位）；`Feats` 空＝这个职业的等级永远算进邪术师等级（魔焰信徒、魔焰术师、狱火术师、新职业行 394 等由资料列），有 `Feats`＝要生物整数 `INV_Caster` 为 2（PRC8 的「选哪个进阶职业来升邪术师」）且有其中一个专长才算（植皮者照 A13 的决定保留 PRC 的 FEAT_AOTS_INVOKING_WARLOCK／DFA，写成 `68` 行 `Feats` 18001;18016、`Halved` 1）。没有这张表就用 PRC8 现成的那些行（跟原来一样）。`PrcKnownLearning.InvocationPrestigeLevels`／`Level` 读它。第 5 项的火焰抗力 10 用现成的 `fork_resist`（Feat、Class、Type、MinLevel、Amount）写资料即可，不用新接口。 |
| 482 | 需求 626（A12 魂能，三项）：①天生攻击直接给规格（C#，给 `ForkIncarnum` 这类引擎代码用，不经脚本）：`ForkCombatGrants.GrantNaturalSpec(世界, 生物, 来源, new NaturalSpec(BaseItem, Count, NumDice, Die, Secondary, AttackBonus, DamageBonus, EnergyDice, EnergyDie, EnergyType, Armed, StrHalves))`，不用 `fork_natural` 的行：BaseItem 是 baseitems.2da 的生物武器（咬 70…）、攻击加值等于伤害加值就是增强加值（不等则分开给）、能量骰是某伤害类型（iprp_damagetype 行，−1 无）的 N 个 d 面；规格给 null 或 `Revoke("名字/")` 收回。②骰子型附加能量伤害：`ForkBonuses.Grant` 的 `Damage|条件,As:Fire,Dice:4`、值 2＝每击中加 2d4 火（`Dice:` 只能配 `As:`，面数 2/3/4/6/8/10/12/20/100；条件仍是 Natural、Unarmed、Weapon、Melee 等）；命中时才掷，`TypedDamage` 多一个选填的骰子参数。「一輪一次附到一擊」等次数限制是魂能系统（脚本）的事。③虚体／灵体切换：`OW_IncorporealFor(生物, 秒)`（`ForkIncorporealTimer`）暂时变成虚体（`OW_INCORPOREAL`＝1，到时还原；本来就是或永不是虚体的不变），照 MM p.310 的虚体规则（非魔法武器穿过、可穿墙、力场挡住）；`OW_IncorporealLeft(生物)` 问剩几秒。 |
| 481 | 需求 565 第 9 项（操控火焰：事后移动、缩放已有的区域效果）：`OW_AreaOfEffectMove(区域效果, 位置)`（同一区域内移动，1 成功、-1 不是区域效果、-2 位置在别的区域；里面的人下一步重算进出，并通知客户端挪特效）、`OW_AreaOfEffectResize(区域效果, 半径米, 长, 宽)`（圆用半径、矩形用长宽，0 或更小＝不变；里面的人下一步重算；持续特效的外观大小由脚本重做）。 |
| 480 | 需求 565 第 3 项（混沌裂隙的狂乱魔法区，DMG p.149）：区域效果上设整数 `OW_WILD_ZONE`（非 0）就是狂乱魔法区——站在里面的生物施法／类法术／异能，照狂乱魔法特性判（施法者等级检定 DC 15＋法术环，失败掷 d% 查 DMG 狂乱魔法表，沿用 `ForkPlaneMagic` 的现成实现）；所在位面已有死魔法或限制魔法时以位面的为准。只 PnP 且 `PlaneMagic` 规则开着。脚本在区域效果的进入脚本里对 `OBJECT_SELF`（那个区域效果物件）设变量即可。同时回复 563 第 10 项（范围感知）、565 第 1 项（`OpenWinter.TruthZoneResistance` 已有）、577 第 7 项（水面用 `OW_MarkWaterWalk` 效果，墙面用整数 `OW_CLIMB`，天花板用 `OW_CEILING`；装备／拾取的拦阻用 `NWNX_ON_ITEM_EQUIP`／`NWNX_ON_INVENTORY_ADD_ITEM` 事件跳过）：都不用新接口。 |
| 479 | 需求 577 第 2 项（物件离开时间流）：`OW_OutOfTime(物件, 秒, 磅数上限=300)`——地上的物品或放置物（不含有人拿着的、门、生物）离开这么久：没人看得见（不发给客户端）也碰不到（不能捡、用、打、法术瞄），放置物不再挡路；时间到自己回原处（物件一直在区域里，跟着存档）。放置物自己没重量：脚本设它的整数 `OW_WEIGHT_LB`（磅，里面的物品加上去），没设或静态放置物算太重。返回 1 成功、-1 不是地上物品或放置物、-2 太重或无重量、-3 没有时间。`OW_BackInTime(物件)` 立即放回，`OW_OutOfTimeLeft(物件)` 问还剩几秒。内部用新的平面层 4（`OW_PLANE_LAYER`＝4，只给物件，不受平面特性规则开关影响）。 |
| 478 | 需求 564 第 6 项（旧探知法术触发 OW_ON_SCRY）：新表 `fork_scryspell.2da`（一栏 `Spell`），列在表里的法术（PRC8 的探知／遥视类旧法术，由 A3／数据线填编号）放出时，引擎照 `OW_ViewFrom` 一样发 `OW_ON_SCRY`（SPELL_ID＝法术、KIND＝script、SENSOR 无；被看的是法术目标，只有地点就发在区域上），处理器跳过就整个法术不生效（已耗的法术位不退）。 |
| 477 | 需求 563 第 11 项（强制降落／浮出水面，心智锁）：`OW_ForceGround(生物, 秒)`——飞行者落地且这段时间不能飞（沿用无翼形态的 `OW_NO_FLY`，原本就有的不会被收掉），游泳者留在水面（照样游，不沉下去，憋气重算）；到时引擎自己放开，不必脚本等；0 秒或更少＝立即放开，更长的旧压制不被短的缩短。`OW_GroundHeld(生物)` 问是否还压着。第 10 项（范围感知）不用新接口：效果标签 `OW_BLINDSIGHT_60`／`OW_BLINDSENSE_30` 已有。 |
| 476 | 需求 597 第 13、26 项收尾（只 PnP 的影行术，其余两家规则）：①操控光亮（XPH 操控光亮：增强 200％即三倍亮，只撑一轮）：`OW_LightAreaOfEffect`／`OW_AreaLight` 的亮度上限由 200 改 300（150％以上视距按比例加大，300 就是三倍；超过 200 只撑一轮由脚本结束）；每 5％取整、半径随等级仍由脚本（`OW_ShapeAreaOfEffect`）。②影行术（PHB p.279）：`OW_ShadowWalkReady(生物)`（站在昏暗或更暗处才可用）、`OW_ShadowWalkLand(生物, 目标)`（结束时落点：从目标往随机水平方向 1d10×100 尺；那里不是可走地面就再同向 1d10×1000 尺；仍不行就取离目标最近的可走地面，并把生物整数 `OW_SHADOW_TIRED` 设 1＝全员疲乏，由脚本用 `OW_Fatigue`）、`OW_ShadowWalkStray()`（跟丢领队的人：1 在幽影界漫游、2 掉回物质界，各一半）；每小时 50 里的旅行时间、不愿者的意志豁免是脚本的。③星质墙（XPH 外质墙 p.73）：`OW_CreateWallDome`（脚本，球形或半球：一圈圈 `OW_CreateWallRing` 叠上去，每圈半径按球在该高度的截面，最上面盖一块平板）；墙的方向本来就跟着 `OW_CreateWall` 位置的朝向，A3 的异能脚本把朝向交给显能者调就行；墙最薄仍是 0.5 米的行走网格占位（`ForkWall.MinFootprint`），不改，免得快速移动穿墙，厚度只影响各片自己的生命值。 |
| 475 | 需求 597 第 13 项之星界旅团／星界旅者（XPH 星界旅团，只 PnP）：新类 `ForkAstralJourney` 管旅程状态。`OW_AstralBegin(领队, 旗标, 修正)`：带上周围生物整数 `OW_ASTRAL_TRAVELER`＝1（星界旅者异能给）、彼此手牵手（相邻两人 2 米内，从领队往外最近的先）的成员；旗标 1＝增幅薄膜（不用牵手，速度 40，每 12 小时一次检定）。回 1、−2 已在旅程、−3 经典规则、−4 参数不对。引擎照书管：链断（任一环超过 2 米）连续 2 轮＝旅程终止、队伍滞留；每 24 小时（薄膜 12 小时）领队做一次知识（位面）检定，DC 20（领队整数 `OW_ASTRAL_DC` 可改）减去开始时给的修正（目的地知识、联系的加值由脚本算好给），可取 10 不可取 20；12 天内成功 6 次＝到达，领队整数 `OW_ASTRAL_MILES`＝10 到 1000 里（1d%×10）；成员整数 `OW_ASTRAL_SPEED`（视速度尺数，30 或 40）与 `OW_ASTRAL_CORD`＝1（银线还连着）。结束时（到达、滞留、`OW_AstralEnd` 给的文字如 dismissed／dispelled）清掉这些，领队字符串 `OW_ASTRAL_RESULT` 写结果，并以领队为 OBJECT_SELF 跑模块字符串 `OW_ON_ASTRAL_END` 指的脚本。带全队进星界与到终点都是模块自己用 `OW_PlaneTravel`（到达后半径可用 `OW_ASTRAL_MILES` 乘每里公尺数）。`OW_AstralEnd(领队, 结果)`、`OW_AstralProgress(领队)`（12 天内通过几次，没旅程 −1）、`OW_AstralMemberCount`、`OW_AstralMember(领队, 序号)`。旅程不进存档（读档后就没了）。不做：银线被斩（吉斯洋基银剑）的效果，只留 `OW_ASTRAL_CORD` 给脚本；星界遭遇表。 |
| 474 | 需求 617 第一批（变体给的零散类法术能力，只 PnP）：`fork_spelllike` 增选填栏——Variant（`fork_variant` 标签，取了才有；和 Race、Feat 一样算“至少填一个”）、Req（职业等级要求，`;` 全部成立：`Paladin:6`、`Druid+Ranger:8`、`HD:5`，职业用 classes.2da 的 Label 或行号）、Swift（1＝快速动作使用）、Per（`week`＝用掉的次数一个游戏周后才回来，休息不回；不进存档，读档后算已回）、Pool（同名的几行共用次数：用任何一行都同时用掉同池其他每一行的一次，例如“每日 1＋智力调整值次”的五个小戏法）。Uses 与 CL 可写公式，`+` 连加：整数、`AGE`、属性缩写 `STR` 到 `CHA`（调整值，最少 0）、`HD/3`、`Paladin/3`（生命骰或该职业等级除以几，舍去）、裸职业名（该职业等级）；原有的 `AGE`、`HALF`、`HD/2` 照旧。代码在新类 `ForkReq`（`fork_form` 的 Req 也改用它）。例：医疗之池之外的治疗灵光与诅咒破除者（每周一次再每三级一次）、每日少次数的“毒之使用”都可以这样写；不能这样写的（龙息偷取、迅捷致命、强化夹击、毒血、制作龙息的治疗池点数）见 617 的回复。 |
| 473 | 需求 612（野性变身变体的形态，只 PnP）：`fork_form` 增选填栏——Variant（`;` 隔开，生物须取了其中一个 `fork_variant` 标签才能变这个形态；标签前加 `!` 表示取了就不行，例如 `!SubHalflingDruidL5`；空＝谁都可以）、Req（`;` 隔开，全部要成立：职业等级写 `Druid:8`，几个职业等级相加写 `Druid+Ranger:8`，总生命骰写 `HD:5`，职业用 classes.2da 的 Label 或行号；这样自然变形五形态、城市化身 8／11／12／15 级逐级解锁、遂行者游侠只限中小型都是一列一行的资料）、Type（写 `swarm` 的形态免疫重击与偷袭，并把生物整数 OW_SWARM 设成 1，离开清掉）、Action（原文存进生物字符串 OW_FORM_ACTION 给脚本读，写 `swift` 或 `standard`，离开清掉）。变形时不够资格回 −4（新）；`OW_ShiftForm` 原有回传不变。新函数 `OpenWinter.FormsAvailable`（包装 `OW_FormsAvailable`）：此刻能变的所有形态标签，`;` 隔开（模板 Forms 列表加上每个形态的 Variant、Req）。`fork_variant` 的 WildSize 仍只给脚本问（需求 453），变身体型上限本身请写在各形态的 Req 里。物件形态（城市之魂）、龙的部位用 keep 形态：Appearance、Natural、Specials（`OW_FLY=` 之类）与 Control 本来就能表达；原书没有被拆成单独规则、也没有新增引擎机制的部分不另做。 |
| 472 | 需求 609 第一批（躲藏、感知、视觉，G11，只 PnP）：①新表 `fork_feat_conceal`（Feat Percent Light，选填 MinHD）：有专长在 Light 处有 Percent% 隐蔽（Dim＝昏暗或全黑处，Dark＝全黑处，Any＝到处；光亮等级是 `OW_LIGHT_LEVEL` 那套），和效果的隐蔽取最大；②新表 `fork_hide_rule`（Feat Place，选填 MinHD）：有专长在 Place 处可以在众目下进入潜行，像有「视线躲藏」专长一样（Any＝到处、Natural＝户外地上的自然区域、Urban＝不是自然的区域、Dim＝昏暗处）；③`fork_feat_gift` 加 GrantTremor（震颤感知尺数，写 `OW_TREMOR`）、GrantTelepathy（心灵感应尺数，写 `OW_TELEPATHY`），同其他 Grant 栏；④`OW_TREMOR` 现在也认效果标签 `OW_TREMOR_5`，所以「每日 3 次、每级 1 轮的 5 尺震颤感知」由脚本套一个带标签、有时限的效果即可。昏暗视觉、黑暗视觉、盲感本来就能用 `fork_visionhd`／`fork_darkvision`；解除装置时间短、用生存找陷阱用 `fork_variant` 的 DisarmSeconds、TrapFind。没做：移动中躲藏免 -5、对方刚移开注意力免 -10、借 5 尺内人当掩蔽、远程躲藏 -10、低调立场（城里除魔法外找不出）。 |
| 471 | 需求 618（C，PRC 的符痕刻写窗、缚魂师契约窗从原生界面开）：客户端请求 `prc-window`（`{name}`）：服务器以玩家为 OBJECT_SELF 只跑白名单里的脚本，不收任意脚本名：`runescar`→`prc_nui_rb_view`（先清玩家的整数 PRC_RuneScribe_ActiveSession，和从 PRC 法术书进来一样）；`binder`→`prc_nui_bnd_open`。脚本自己检查职业与专长，没资格只在聊天说一句。已死的玩家不跑。C#：`PrcWindowRequest`。 |
| 470 | 需求 605 第一批（技能规则，G11）：`fork_skillsub` 加选填栏 Adjust（加在这行给的数上，例：陷阱杀手用生存代替搜寻＝-5）、Trained（1＝只在生物自己有这个技能的等级时才帮忙）；Level 模式遇到不能不受训使用的技能（skills.2da Untrained 0）时本来就要有自己的等级才算（百变花招的半级不算受训）。新表 `fork_feat_take10`（Feat Skill，Skill 空＝所有技能）：有该专长就能在这个技能上取 10（照 `OW_TAKE10` 的取法）。城市追踪＝`fork_skillsub` 一行（Feat 城市追踪、Skill 生存、UseSkill 收集情报、Mode Skill）；技能行本来就有：估价 20、驯服动物＝AnimalEmpathy 0、生存 39、收集情报 40、各科知识 49–59。没做：沟通检定（城市之声，游戏没有语言障碍系统）、估价神圣物品加感知、收集情报 30 分钟免罚。 |
| 633 | Request 775 (2): a legacy's lost spell slot is also charged to PRC8 prepared books: after a rest, one cast less of the prepared spell of that level with the most casts |
| 634 | Request 781 (4): `use-feat` takes `targets` (further targets for rays); they wait for the first cast of a spell in `fork_rays` that the feat leads to, and the client asks for them from feat tiles and quickbar feat slots |
| 467 | Request 713: `fork_spellcomp` optional columns `CraftGold` and `CraftXP`, read only when a scroll, potion or wand is made (in place of `Gold` and `XP`; casting never reads them). `CraftXP` -1: the spell can't be put into such an item, and the cast at a blank is stopped before the slot is spent. A wand now pays the XP component fifty times, as it already did the gold. |
| 466 | Request 709: a race's own crafts in the Craft window (`fork_boats`), and `OW_BOAT`: upright at the surface over deep water. |
| 465 | Request 711, reincarnate: `OpenWinter.Reincarnate`, `ReincarnateUndo` and `DiedOfDeathEffect`; locals `OW_REINC_RACE`, `OW_DIED_OF_DEATH_EFFECT`. |
| 464 | 需求 706 的施法与变身部分。⑤`fork_shiftprofile` 新选填栏 `Object`＝1：变成物件，不能移动、不能攻击（言语姿势另填 Cast=nospeech）。⑩新标记 `OW_LANG_MIND`（生物整数或效果标签）：同巧言术但属心灵影响，对免疫者无效；巧言术法术照旧用 `OW_LANG_ALL`。⑪`OpenWinter.SenseAs` 的感官加 4＝味觉。⑮`fork_casttime` 新选填栏 `Per`（施法者整数变量名，Seconds 乘以它，至少 1）。⑯依书材料模式下，要消耗的材料里有造出来的物品（整数 `OW_CREATED` 或暂时物品）时法术失败。⑰`OW_LIVING_ARROW` 也可设在武器或弹药上。需求 706 |
| 463 | 需求 696 G：丹尼尔之歌（WotC 网站文章 Chosen of Deneir，只 PnP）。`fork_template` 新选填栏 `CastMode`＝`SONG:职业行`（`;` 分隔）：该准备型职业不用准备就能施放本职业与领域法术（可套超魔，不能瞬发），至少整轮动作；每日法术量（准备的加颂唱的）仍是上限，超出的每个法术过体质检定 DC 18＋法术环级＋休息以来已超出数，失败晕眩 1 小时且该环级数的周数内不能施 5 环以上法术。生物整数 `OW_SONG_CAST_<职业>_<环>`、`OW_SONG_OVER`、`OW_SONG_BAN`。法术书里以「丹尼尔之歌」列出。需求 696 |
| 462 | 需求 699：职业变体的自选名额按等级给不同数量、可重复挑（只 PnP）。`fork_variant` 的 `PickCount` 可写 `数量@职业等级;…`（如 `1@1;2@5`，纯数字照旧）；新选填栏 `Repeat`：`1`＝已经有的专长可以再挑，`BOOST`＝一级给两个以上时其中正好一个是再挑、其余要新的（UA 偏好自然环境）。再挑次数记在生物整数 `OW_FEATSTACK_<专长>`，`fork_feat_grant` 的 Amount 按次数相乘；脚本 `OW_GetFeatTimes`（NWNX `OpenWinter.FeatTimes`）。需求 699 |
| 461 | 需求 693：进阶职业提升原有职业的职业能力（传古斗士，两套规则）。classes.2da 新列 `ForkClassAdvance`＝本职业哪些等级提升（如 `2,3,4,5,6,8,9,10`）；每级选一个原有职业（`LevelChoice` `classAdvance`，计划里 `classAdvance` {choices, chosen}；NPC 取等级最高的），记在升级纪录里（掉级自动收回）。该职业的专长表、奖励专长、驱散、fork_* 表等按“有效等级”算；生命骰、BAB、豁免、技能点、`GetLevelByClass` 不变；施法仍走 `ForkCastAdvance`，跟同一个选择。脚本 `OW_GetEffectiveClassLevel(生物, 职业)`。先决条件新类型 `CHARLEVEL`（ReqParam1＝最低角色等级）。 |
| 460 | 需求 691：旋风盔甲。`fork_elembound` 选填列 `WhirlRounds`、`WhirlUses`（每日）、`WhirlSize`（空＝4 大型：DC 16、2d6）。脚本 `OW_ElemWhirl(生物)`、客户端请求 `elem-whirl`：穿戴者化为旋风（照 MM 风元素旋风，不占生物自己的 `OW_WHIRLWIND`、不设 10 分钟冷却）；持续中再用一次提前结束，脱下盔甲也结束。返回今天剩余次数，不能用返回 -1。 |
| 459 | 需求 690：祈愿术的附魔模式（PHB p.302）。脚本 `OW_WishEnchant(玩家, 施法者等级=0)` 打开一次附魔页：免制作专长、先决法术、金币和天数，经验＝平常的两倍＋5000（不能掉级），物品施法者等级＝祈愿施法者等级；加值上限等其余限制照旧。页面可“凭空造”一件可附魔的普通物品（武器、盔甲、盾、戒指、穿戴物；一次一件，没用就随祈愿消失）。请求 `wish-conjure` {baseItem}、`wish-close`；通知 `enchant-pick` 多 `wish`、`blanks`:[{baseItem,resref,name}]，`enchant-item` 多 `wish`。 |
| 458 | 需求 688：法术专旨外观改为分三段自选，取代 457 的单一主题与 OW_SPELL_THEME。表 `fork_spellfx`（`Slot`＝CAST／PROJ／IMPACT，`Label Name Head Hand Ground CastHand Model Sound Vfx`）；`fork_spelltheme` 改为预设组（`Label Name Cast Proj Impact`）。CAST 换施法手势特效（释放手势只换 `vca_out*`），PROJ 换飞行物模型与声音（脚本用特效画的飞弹只换模型），IMPACT 在目标或落点多放一次特效；物品、灵能、专长施放不套。请求 `thematic-set` {slot:cast/proj/impact, row} 或 {theme}（-1 原样）；通知 `thematic-state` 的 `parts`:[{slot, chosen, options:[{row,name,head,hand,ground,castHand,model,sound,vfx}]}]、`themes`:[{row,name,cast,proj,impact}]。通知 `vfx` 多一个 `projModel`。 |
| 457 | 需求 686：专长“法术专旨”（费伦玩家指南 44 页），按 feat.2da 的 LABEL `ZH_SpellThematics` 认，两套规则都生效。新先决列 `ForkMinArcaneCasterLevel`（奥术施法者等级）；别人辨识、反制其法术的法术辨识 DC +4；每环一个指定法术（角色整数 `OW_THEME_SPELL_0`–`9`＝spells.2da 行号+1，选定不改）施法者等级 +1（含超魔与子法术，物品施法不算）；外观主题表 `fork_spelltheme`（`Label Name Vfx`，角色整数 `OW_SPELL_THEME`＝行号+1）施法时在身上放该特效。请求 `thematic-list`、`thematic-set` {spell} 或 {theme}（-1 取消），回通知 `thematic-state` {has, levels:[{level, chosen, chosenName, options:[{spell,name}]}], theme, themes:[{row,name}]}。 |
| 456 | 需求 683：`fork_form` 保留装备型形态（keep）的选填列 `SetStr`、`SetDex`、`SetCon`：形态期间基础力敏体就是这个值（装备与法术照常叠加），生命值不变。与需求 657 共用；同时修正 657 换属性时不再叠自己种族的调整（改用蓝图种族的）。 |
| 455 | 需求 658 补：`fork_shiftprofile` 的 `Duration`=day 固定 24 小时；有换生灵化形专长 4561 的角色，PRC8 第 7 号旧形态清单搬进 `changeshape`。 |
| 454 | 需求 657–661 补：规则名可分支（`changeshape_feyri`），同族（下划线前）共用图鉴与记下的形态；同一法术列在几条规则时取角色拥有的那条。 |
| 453 | 需求 669：符文环的主动能力（岩石种族 168–170 页）。`gnomecharm`：侏儒吟游诗人花 1 次吟游诗人音乐（标准动作）施放魅惑怪物，施法者等级＝诗人等级；`goliathword`：整轮动作向另一个话语之环里的生物传一句话（至多 100 字），对方可回一次。请求 `runecircle-list`、`runecircle-use` {id, target, text}，回通知 `runecircle-state`（进出这两种环时服务器主动发）；脚本 `OW_RuneCircleUse`；事件 `OW_ON_RUNEWORD`（`TARGET`、`TEXT`）。 |
| 452 | 需求 661：新版变形开着时，`fork_shiftprofile` 的 `Spells`（打开变形窗）、`QuickSpells`（快捷格 0 起）、`BackSpells`（变回原形）所列法术——专长径向或施放——由引擎处理，不跑原脚本。PRC8 的事件脚本（如 `prc_uni_shift`）要停用就列进 `fork_system` 的 `PrcScripts`。 |
| 451 | 需求 659：变形窗的客户端请求 `shift-list`、`shift-do`、`shift-back`、`shift-learn`、`shift-forget`、`shift-quick`，回通知 `shift-state`（字段见协定文件）。角色有规则的 `Needs`（缺则 `UseFeats`）专长、或法术／被接管的对话临时授予时才能用。`fork_shiftprofile` 再读 `Name`、`Needs`、`Learn`、`Spells`、`QuickSpells`、`BackSpells`。新版开着时 PRC8 的 `prc_shift_convo`、`prc_chngshp_conv` 改开这个窗。 |
| 450 | 需求 660：变身带来的特殊攻击。`fork_shiftprofile` 的 `ExAttacks`（蓝图与 `fork_monster` Vars 里的擒抱、猛扑、绊摔、吞咽等变量，和表 `fork_shiftability`（`Spell` 或 `Feat`、`Type` ex｜su｜sp）标为 ex 的能力）、`SuSp`（蓝图 SpecAbilityList 其余能力，一条一次／日）、`Feats`（蓝图全部专长）。能力进角色的类法术能力列（不限三个），变回收掉；用掉的次数休息前不回。 |
| 449 | 需求 658：变身形态清单与资格。表 `fork_shiftform`（`ResRef`、`Name`、`Profiles`）＋角色记下的生物；表 `fork_shiftlimit`（`Profile`、`Class`、`MinLevel`、`RaceType`、`MinSize`、`MaxSize`）；`fork_shiftprofile` 再读 `Classes`、`HdCap`、`HdMax`、`SizeStep`、`SameType`、`UseFeats`、`AltFeats`、`ExtraFeat`、`ExtraUses`、`FreeLevel`、`Uses`、`Action`、`MoveFeat`、`SwiftFeat`、`Duration`（hour／tenmin／minute／round，每级）。不能变带模板的生物与有专长 2918 的蓝图。PRC8 记过的形态（`PRC_ShiftingResRefs_N`）第一次读清单时搬入。脚本 `OW_ShiftUse`、`OW_ShiftLearn`。 |
| 448 | 需求 657（新版变形，`SHAPECHANGE`＋PnP）：按表 `fork_shiftprofile`（`Label`、`Abilities` replace｜keep、`Gear` meld｜keep｜choose、`Natural`、`NatAC`、`Move`、`SpeedCap`、`FlyCap`、`ExQualities`、`Cast` nospeech｜free、`Heal`、`Rest` end｜stay、`SkillId`、`SkillBonus`）把生物变成任意生物蓝图（整个外观、移动与飞行、天生武器与护甲；生命值与种类不变）。脚本 `OW_ShiftTo`／`OW_ShiftBack`／`OW_ShiftCurrent`；事件 `OW_ON_SHIFT_BEFORE`（可跳过）／`_AFTER`（`FORM`、`PROFILE`，变回时 `FORM` 为空）。存档与复制的生物是原形。 |
| 447 | 需求 636 余下：`OW_DRAGONCRAFT`=`dragonbonebow` 的弓射程增量 +20 尺（巨龙之书 116 页；只在表 `fork_weaponrange` 给了增量、PnP 时有效）。 |
| 446 | 需求 581 余下（`fork_material` 选填列）：`ArmorDr` 可带克服条件（`3/piercing`，苏萨连链甲）；减伤克服新词 `byeshk`、`targath`（`DrBypass` 与生物减伤都认）；`DimSkillBonus`（昏暗中技能加值）、`HideFree`（forest／undergrowth：该护甲盾牌的检定减值不影响躲藏）、`GhostTouch`、`HitWill`＋`HitWis`、`Brittle`、`SoulTrap`、`Reforms`、`DeflectHalf`（各 1 或 DC）。经典规则一概不读。 |
| 445 | 需求 662 追加（A3）：新版灵能开着、角色有显能职业时不开 PRC8 的 `psi_augment_conv`，改发客户端通知 `psi-augment-open`（无内容），客户端打开法术书的增幅。`ForkPrcConvs.Register` 多一个可选参数 `when`（只接管符合条件的角色）。 |
| 444 | 需求 655：`OW_PickAsk(玩家, OW_PICK_PLACE／OW_PICK_CREATURE, 脚本)` 请玩家选已知地点或生物，选完（或取消）运行脚本；客户端收到 `places`／`known-creatures`（`ask` 为真），用 `place-pick`／`creature-pick` 的 `{pick}` 或 `{cancel}` 回答；`place-pick` 另有 `{rename, name}`，`places` 多给 `areaName`、`familiarity`。窥视熟悉度（PHB 274 页）：`OW_ScryKnowledge`、`OW_SetScryKnowledge`、`OW_ScrySaveModifier`。 |
| 443 | 需求 647：`effect OW_EffectNauseated()`（反胃：不能攻击、施法、专注、借机，每轮只一个移动动作，仍可走动；经典规则为恍惚），`OW_EndCondition(目标, OW_CONDITION_NAUSEATED)` 解除。PnP 规则下被震慑的生物掉落双手拿着的东西（盾牌绑在手上不掉；不可丢弃的进背包）。 |
| 442 | 需求 662（C#）：`ForkPrcConvs.Register(系统代码, 对话脚本名, (world, pc) => …)`：开 `dyncov_base` 前看玩家的 `DynConv_Script`，有登记且该系统新版开着就不开对话、改调用函数；关着照旧开 PRC8 对话。 |
| 441 | 需求 656：`OW_TempOnce(生物, 法术行, 秒, 施法者等级=0, 来源="")`：限时的一次性类法术能力，用掉就消失（休息不回复），时间到时该生物用这个法术造成的效果一并结束。龙血药剂的来源名用 `OW_DRAGON_ELIXIR`（再喝一瓶会收走上一瓶没用的）。 |
| 440 | 需求 651（MIC 圣物，只 PnP）：`fork_relic.BaseEffect` 的代号在基础效果生效时（或已建立连接）就有；代号 `Claws_Two_1d6`（`fork_natural` 选填栏 `Relic` 写该代号的列就是爪，视为魔法）、`Claws_GhostTouch`（那对爪有幽冥）、`Coup_Standard`（引擎的慈悲一击本来就是一次攻击，无需加东西）、`Coup_Stack5`、`Fear_Heroism10`、`Blindsense30`、`Belt_FearOff1h`；`fork_relicpower.Props` 解析 `SaveVs <种类> +N 类型`、`Grapple +N 类型`、`<属性> check +N 类型`。 |
| 439 | 需求 581（只 PnP）：`fork_material` 选填栏 `ArmorDr`（`1;2;3`＝轻／中／重甲，按基础 AC 1–3、4–5、6 以上；只写一个数＝都一样）：穿这种材料的甲得 DR n/-，与其他 DR 取高不叠。精金（DMG p.284）填 `1;2;3`。 |
| 438 | 需求 534（RoS p.168 符文环，只 PnP；环＝标签 `OW_RUNECIRCLE` 的放置物，谁受用看 `fork_runecircle.Races`）：`healing` 环内咒法（医疗）法术如同法术极效；`dwarfhome` 环内法术如同瞬发（每轮一次照旧）；`gnomesong` 环内幻术豁免 DC +1；`deepcavern` 环内矮人／侏儒的召唤如同增强召唤；`goliathrage` 环内带 `OW_RAGE_FATIGUE` 标签的狂暴疲劳不上身。脚本函数 `OW_InRuneCircle(生物, Label)` 给吟唱魅惑、短讯、PRC 狂暴等用。需要 295 的符文环本体。 |
| 437 | 需求 592-①（只 PnP）：`fork_template` 选填栏 `StripKind`（`SU;SP`，或 `NATURAL`＝EX、SU、SP 全部）：带这模版的生物失去 `fork_featkind.2da`（Feat, Kind＝`EX`／`SU`／`SP`）里这些种类的专长（`GetHasFeat` 为假，挂在这些专长上的类法术与天生武器列跟着失效），模版自己 `Feats` 给的除外；剥 SP 时只按种族给的 `fork_spelllike` 列也失效。拿掉模版就还原。 |
| 436 | 需求 577-8（XPH 同化，只 PnP 灵能）：效果标签 `OW_POWER_KEPT:法术行[:环级]`：效果存续期间可用自己的灵能点任意次数显现借来的异能（`OW_POWER_LENT` 是只能一次）。 |
| 435 | 需求 578-7：`OW_PACIFIED` 期间，身上类型为 morale 的效果加值（属性、豁免、技能、攻击、伤害、AC、速度）不计，平和结束后恢复。需求 575 其余：桌面擒抱中，卷轴同法术一样受姿势成分与施法时间限制。 |
| 434 | 需求 642-7（接口 224 能量操控“减弱”）：被减弱的能力在造成能量伤害之后，同一能力的属性伤害也按同一比例少（强效乘上的值本来就按比例）。 |
| 433 | 需求 639（MM p.116 元素耐力，只 PnP）：racialtypes 选填栏 `ForkPnpElementHours`（小巨灵 48）：在气土火水元素主导的位面上这么多游戏小时内不受元素伤害与溺水，之后每游戏小时 1 点，离开元素位面重新计时。需求 640：水分依赖与思海的“浸水”把站在浅水里也算进去（水上行走不算）。 |
| 432 | 需求 636（Dra p.116 龙类手工艺品，特异非魔法，只 PnP；物品字符串 `OW_DRAGONCRAFT`＋`OW_DRAGON_ENERGY`／`OW_DRAGON_KIND`）：`dragoncraftarmor*`、`dragoncraftshield`、`dragonhidemantle` 给该能量抗性 5（取高不叠）；`dragonfangweapon` 命中多 1 点该能量（武器本来就有同能量则不加）；斗篷对龙威吓 +2；`bloodelixir` 取得时引擎给它一个单次使用能力，喝下 10 分钟：彩色龙力量 +2、金属龙魅力 +2，黑龙加黑暗视觉、青铜龙加水中呼吸，其他种类的额外效果由脚本 `zh_elix_<颜色>`（有就跑）。轻一级与检定减值用 `fork_material` 的 `Lighter`、`CheckCut`；引擎没有射程增量，龙骨弓那 +20 尺没做。 |
| 431 | 需求 644（Savage Progressions 兽化人模板职业，只 PnP）：面板与变身脚本 `zh_lyc_shift` 也认阶段模板 `ClWere<Wolf|Bear|Boar|Rat|Tiger><Nat|Acq><1|2>`：第 1 级只有动物形，第 2 级起加混合形；形态 DR 照阶段行的 `FormDR`（引擎本来就读）。阶段行要在 `Feats` 给变身专长 28470–28472 才有按钮（资料侧）。C#：`ClassPanels.LycanKind`。 |
| 430 | 需求 645（只 PnP）：`OW_HarvestDragon` 也认带字符串 `OW_DRAGON_KIND` 的死怪物龙；年龄段取整数 `OW_DRAGON_AGE`（0–11），没有就按 MM 各色真龙的生命骰推（雏龙生命骰起，每段 +3），推不出当 0。只判能不能采、采几件，不套任何年龄能力。 |
| 429 | 需求 582 其余（ECS p.265–267，只 PnP）：`fork_elembound` 选填栏 `DmgAdd`（如 `fire:1d6`，燃烧武器的炽焰）、`Finesse`＝1（持此武器视同武器娴熟）、`Dex`（敏捷增强加值）、`WaterAtk`／`WaterDmg`（穿刺武器，双方都在水里）、`KeepSoul`＝1（监守獠牙：被持用者杀死的生物整数 `OW_SOUL_KEPT`＝1，不能复活，脚本清掉即可救回）、`Dr`（护甲伤害减免 n/-）、`WaterBreath`、`SwimNoPenalty`、`FlareDc`／`FlareDice`／`FlareRounds`／`FlareUses`（燃烧护甲：`OpenWinter.ElemFlare`／`OW_ElemFlare(穿戴者)` 回今天剩余次数，-1 不能用）。融身入石、灭火术、飞行、旋风用普通的「施放法术、每日次数」物品属性；魅力对抗与载具由脚本做。 |
| 428 | 需求 577 第 5 项：效果 Tag `OW_DISPEL_HIGHER`＝只有施法者／显现者等级高于它的解除才能解（解除魔法与定向解除都认）。需求 578 第 6 项（抹除灵能）：生物整数 `OW_POWER_LOST_<spells.2da 行>`＝1 时该异能不能显现（连职业送的也一样；随角色存档）。 |
| 427 | 需求 575 第②点（PHB p.156，只桌面擒抱）：擒抱中不能施放带姿势成分的法术（静默超魔不算，静止超魔可以；异能、物品、专长能力不看姿势），也不能开始施法时间超过 6 秒（`fork_casttime`）的施法。专注检定照 PRC 的 spellhook，引擎不重复。 |
| 426 | 需求 564 第 14 项（星界莳）：生物整数 `OW_SOUL_DESTROYED`＝1 时灵魂已毁灭：任何复活效果与死亡面板的重生都被拒绝（沿用灵魂束缚的拒绝处，DM 仍可复活）。脚本在水晶形态被毁时设它。 |
| 425 | 需求 564 第 15 项（反灵能力场）：被力场压住的变形在力场消失后重新套上时发 NWNX 事件 `OW_ON_SHAPE_RESUMED`（对象＝该生物；SPELL_ID、CREATOR）。重新套上的形体物品是新的，脚本合并上去的属性由订阅脚本再加一次。 |
| 424 | 需求 563 第 13 项（能量适应）：NWNX 事件 `OW_ON_DAMAGE_ABSORBED`（无 BEFORE／AFTER，对象＝抗性挡下伤害的生物）：TYPE（DAMAGE_TYPE_* 位）、AMOUNT（挡下多少）、TAG（起作用的抗性效果 Tag，物品抗性为空）、DAMAGER；一击结算完才发。「与其他能量抗力取高不叠」本来就是：效果与物品抗性只取最高的一个来源。 |
| 423 | 需求 563 第 12 项＝564 第 7 项（只 PnP，机遇再现）：引擎自己掷的属性检定也问 `OW_EffectRerollOnce`／`OW_EffectBonusOnce` 的「属性检定」种类：`OW_Check` 的属性检定、破门、屏气／溺水与口渴窒息的体质检定；绊摔、冲撞、践踏的对抗属性检定，输的一方可用重掷。擒抱检定不算属性检定。脚本自己掷的照旧用 `OW_TakeRerollOnce`。C#：`ForkOnceEffect.CheckPasses`。 |
| 422 | 需求 563 第 3 项（只 PnP）：属性伤害与吸取分开读、只治伤害。`OpenWinter.AbilityPoints`（ow_inc `OW_AbilityPoints(生物, 属性, 种类=0)`，种类 0 伤害、1 吸取、2 两者；伤害＝持久的 EffectAbilityDecrease，吸取＝同一效果带 Tag `OW_DRAIN`）回该属性失去的点数；`OpenWinter.HealAbilityDamage`（`OW_HealAbilityDamage(生物, 属性, 点数)`，属性 -1＝六项各治）按最旧的先治伤害、不动吸取，回治了的点数。C#：`ForkAbilityRecovery.Points／Heal`。身体净化、灵能复原、伤痛转移（先读后治再给别人加）用它。 |
| 421 | 需求 582 第二部分：`fork_elembound` 加选填栏 `IgniteDc`（燃烧武器）：近战命中造成伤害时，目标反射豁免不过此 DC 就着火 1d4 轮（`ForkElemBound.Ignite`，沿用 `ForkBurning`；只 PnP）。K2 的 burning 列填 11。 |
| 420 | 需求 563 第 19 项：`fork_casttime` 的 Skip＝1 快转（`OW_LongCastSkip`／`OW_LONGCAST_AUTO`）改用休息检查（附近没有敌对生物、该处没禁休息）代替“不在战斗”；中途被打断仍算失败、法术耗掉。灵能鉴定（14076）一天的显能时间照此：数据填 Seconds 86400、Skip 1。 |
| 406 | J3 f5e70018（需求 708）：拟像术（OW_CreateSimulacrum、OW_SimulacrumHD）。 |
| 405 | J3 b68d5cd0（需求 706 第 6、7、9、12、14 项）：滞留灵光与略过隐藏的生命、举起物件、抽取等。 |
| 404 | J3 749fde1d（需求 710）：脚本发起的擒抱可从较远处维持（OW_GRAPPLE_REACH_FT）。 |
| 403 | J3 6d46674e（需求 687）：cheat-spawn 接受 STANDARD_FACTION_*（敌对 0、平民 1）。 |
| 402 | J3 8cf96567（需求 706 第 2、3、4、13、18 项）：DC／伤害上保留的加值、同时算作天生武器、天生攻击上的能量、立即行动与倒回回合、豁免减值与凝视。 |
| 401 | J3 b07fb7f6（需求 702 第 3 项）：幸运专长与幸运点，按 fork_luck.2da。 |
| 400 | J3 2d482592（需求 702 第 1、2 项）：快速恢复（OpenWinter.QuickRecovery）与虫友（OW_VERMINFRIEND）。 |
| 399 | J3 71f0613b／110714f1（需求 687 追加二、三）：cheat-areamark 区域水路与车站标记、cheat-effect 测试状态、cheat-unlock 开锁解陷阱。 |
| 398 | J3 26b970a2／ee564dc1（需求 700）：选择类法术接口的补充（ForkChoiceSpells）。 |
| 397 | J3 e1ade64d／ee564dc1（需求 698）：武器擅长相关的战斗接口补充（ForkWeaponProf）。 |
| 396 | J3 1afca8b7（需求 695）：声音模仿——用听过的人的声音说话。 |
| 395 | J3 01e7608a（需求 689）：保留上一轮的攻击、重击与豁免掷骰，脚本可重掷一次（OpenWinter.Roll*）。 |
| 394 | J3 94017168（需求 687 M、N）：作弊台请求（等待、完成制作、免费制作、位面、月相与环境标记）。 |
| 393 | J3 c968d7ec（需求 687 G–J）：作弊台请求（生物、模板、职业、传送、时间、天气、附近有什么）。 |
| 392 | J3 75a12d7b（需求 679）：fork_handbook.2da 的手册卡跑自己的脚本（handbook-card），列在 rules-info。 |
| 391 | J3 24883f39（需求 680）：双手握的单手武器力量×1.5；轻型与单手按武器尺寸判定。 |
| 390 | J3 2c53dd09（需求 677 C、G）：墙体结束与试开门事件、带阻挡物的推撞、转述前缀与拒绝、致死法术。 |
| 389 | J3 b5712209：Request 676: psionic seals on doors and chests; the greater ice heart's cold and winter at dusk |
| 388 | J3 a0797f04：Request 677 B: an effect that lowers every damage reduction (OW_LOWERDR:n) |
| 387 | J3 81af55e6（需求 677 A）：效果带的移动方式（`OW_MOVE:`）与禁飞标记。 |
| 386 | J3 e7afd8ab（需求 564 第 10 项）：挤身者穿过关着的门与栅栏。 |
| 385 | J3 cf2eb3ca（需求 673）：壁行者在墙面、天花板上半速且不能奔跑（`OW_CLIMB_HALF`）。 |
| 384 | J3 bf3aa8cb（需求 632）：甲刺自带增强加值（`OW_SPIKE_ENHANCE`）。 |
| 383 | J3 fd6dafb8（需求 653）：底栖魔鱼符印。 |
| 382 | J3 d70b776f（需求 586 第 6、7、8、10 项）：只在对应地形或身甲上生效的装备、对网的割网尖刺等。 |
| 381 | J3 8da6a877（需求 620）：桌面规则下施放类法术能力与显能会引发借机攻击。 |
| 380 | J3 6d4daf96（需求 642 第 1 项、597 第 7 项之寻死冲动）：`OW_FindHazard`、`OW_DriveIntoHazard`。 |
| 379 | J3 b3e218ea（需求 642 第 8 项）：巨创致死（PHB p.145）作为要选才开的 PnP 规则 `MassiveDamage`（第 69 位）、`OW_MASSIVE_IMMUNE`。 |
| 378 | J3 6d43bcbe（需求 614）：城市追踪（feat.2da `ForkTrack` 2）与组织成员（`fork_organization`、`OW_ORG`）。 |
| 377 | J3 d3b73dbc（需求 637 第 2、3 项）：`fork_feat_stack`（血脉伤害减免／抗力与职业、种族叠加）、`fork_feat_save` 的 `CasterAlign`。 |
| 376 | J3 603e0179（需求 606）：`fork_feat_grant` 新条件 `TwoLight`（剑刃盾）。 |
| 375 | J3 32f0eac7（需求 632，PHB p.123）：尖刺护甲作副手攻击（`OW_ARMOR_SPIKES`）。 |
| 374 | J3 41753d16（需求 597 第 7 项）：`OW_CONFUSION_IGNORE`，混乱者不把它当最近目标。 |
| 373 | J3 07fe24ca（需求 614）：`fork_feat_grant` 新条件 `Terrain:地形名`（擅长环境）。 |
| 372 | J3 66a3b0f0（需求 606）：`OW_DOUBLE_DAMAGE` 效果标签与 `OW_NEXT_ATTACK` 的 `|DOUBLE` 条件，伤害倍数多加一倍。 |
| 371 | J3 5defb86f（需求 607）：`fork_feat_grant` 新条件 `HPBelow:职业:N`（狂战士力量自动开启）。 |
| 370 | 593c7de6（J3）：579 护甲穿脱改成预设关（PnpOptIn，在 PnP 选项里开）；额外移动／标准动作改写 `OW_EXTRA_MOVE_USED`／`OW_EXTRA_STANDARD_USED`；需求 620 PnP 防御施法 DC 15＋环级、战斗施法 +4；需求 626 `OW_CRIT_DOUBLE`、`OW_DEATH_LOWER`、`OpenWinter.RecheckDeath`、`OW_CONCEAL_FAR`、`OW_CONCEAL_NEAR`；需求 617 `OW_SWIFT_DEADLY`、`OW_FLANK_EXTRA`；需求 606 第一批 `fork_precision` 扩充（Cond 多条件、选填 Energy 列）（细节见各登记表） |
| 600 | Request 780 (1), tabletop rules: item `OW_WARD` `stake` and fork_template `Weakness` `stake` (a helpless one is destroyed), `water` also keeps it from walking into running water, `invite` (area int `OW_PRIVATE_HOME`, creature int `OW_INVITED_`+tag); columns `Coffin` (game hours; location local `OW_COFFIN`) and `FamiliarOnly`. |
| 599 | Request 780 (3), tabletop rules: creature int `OW_DIES_AT_ZERO` (destroyed at 0 hit points); fork_template `Immune` entries `name@Race` (only against that race), `SaveMod` words `sleep`, `paralysis` (spells of those kinds), `SkillVs` target may be a subtype name, `SpellImmuneAct` (`daze`/`slow`/`open`/`heal` by spell row, for a creature with `OW_SPELL_IMMUNE`). |
| 598 | Request 780 (6): ForkReq terms `subtype:X` and `dragonage:N` (both with `!`); fork_template `Subtype` entries `X@Race` (only for that race or creature type, e.g. `Extraplanar@Outsider`); a template's Extraplanar subtype counts on the Material Plane. |
| 597 | Request 780 (5), tabletop rules: fork_template columns `SkillPool` (skills sharing (2+Int)x4 points, with `NoSkills`), `NoOldNatural` (blueprint and race natural weapons gone), `SwimSpeed` `none`, `DRSwap` `good:evil`, `NoPsiPool`, `FeatBan` (feat rows or `a-b`), `ItemBan` `psionic`. |
| 596 | Request 780 (4), tabletop rules: fork_template columns `FlyMax` (feet), `SRPerCR`, `GrabBonus` (grapple bonus only in a grab the creature began), `CommandStep` (percent a word over `CommandLimit`), `AbilityNeed` (`Int:3`: that modifier only with that own score), `AbilityEnh` (`Con:10;Str:4`, enhancement bonus), `SpeedAddOne` (SpeedAdd to one way of moving; `OW_SPEEDADD_MODE` 1 land 2 flight); fork_template_cond Kind `check` (ability checks). |
| 369 | 需求 707：fork_race_choice 模版行 `Count`=`HD/4`（`Min` 为下限）；fork_template `ReqClass`（`职业行:等级`，`|` 任一，`ANY:3`；CanTake 回 -8）、`OnHit`（每次近战命中造成伤害时跑的脚本，带 `OW_ONATTACK_TARGET/DAMAGE/CRIT`）、`SaveMod` 收 `spell:行号:值`、`SRMax` 也限制 `SRVsSpells`、`SpreadHit`=`killed_by_drain[:str|…|energy]` 配 `Spread`=模版名或 `bp:蓝图`、`SpreadDelay`=`1d4r`/`1d4d`/小时；fork_template_cond `need:` 的 Penalty 收 `SAVE:fort|ref|will:DC:每次增量:效果[:周期小时]`，`>` 分阶段，效果 `fatigue`/`exhaust`/`Wis=1d6`，喂食解除；fork_spelllike `EveryDays`；fork_grab `Constrict` 收按体型 `1d3/1d4/1d6/1d8/2d6`（超小→超大，行可用 `Feat` 触发）；`OW_GetLastHitWasCritical` |
| 368 | 需求 704：fork_natural 列 `Enh`、`Keen`、`Bypass`（该件天生武器）；fork_template `SkillVs`、`Companion`、`CompanionOffset` |
| 367 | 需求 703：表 `fork_companionfeat`（Feat、Bonus、CapCharLevel、Kind=ANIMAL）提高动物伙伴的有效德鲁伊等级 |
| 366 | 需求 701：规则 `PlayerQuickRebirth`（71，缺省关）；开启时玩家角色复生按 fork_rebirth `PCShortHours` 等待 |
| 365 | 需求 696 第四批：fork_race_choice 模版行 `Count` 可写 `1+HD/4`；生物整数 `OW_TOUCH_REACH`（尺）加长接触法术距离 |
| 364 | 需求 696 第三批：fork_template `Immune` 可写 `spell:行`；生物整数 `OW_PP_BONUS` 额外灵能点；模版 `BloodDrain` 吸到血时算喂过 `need:blood` |
| 363 | 需求 696 第二批：fork_template `SaveMod` 可写 `fort`/`ref`/`will`，`SaveAbility`、`SRAdd`、`SRMin`、`SRVsSpells`、`StrikeAs`，`ClassBan`=`all`；fork_template_cond `near:种族[,尺]` 与 Kind `regen`；fork_onhit Effect `POISON:行`（DC 取本行）；事件 `OW_ON_SR_RESIST` |
| 362 | 需求 696 第一批：模版职业换阶段时，下一阶段同一 Group 沿用已选（fork_race_choice 的模版行）；fork_template `BreathDCAbility`（Str…Cha，吐息 DC 改用该属性）；模版的伤害减免为 /magic 时天生武器破减伤算魔法 |
| 361 | 需求 692 元素载具（ECS 第十章，最小版）：物品字串 `OW_VEHICLE`＝`airship`／`galleon`／`rail`，使用时开已知地点清单旅行；区域标记 `OW_WATER_ROUTE`／`OW_RAIL_STATION`，里程 `OW_MILES_X`／`OW_MILES_Y`（模块 `OW_VEHICLE_MILES` 缺省 100） |\n| 360 | 需求 672 其余：玩家角色也走返魂／棺中复生（`fork_rebirth` 选填 `PCHours`；`OW_SetRebirth`／`OW_SetRevenant` 不再拒绝玩家角色）；`fork_template` 的 `GhostGear`（鬼魂装备随身体虚体）；超过 `SpawnMax` 的衍体照常转化但不受奴役，受奴役的记下造主（模版 `Master`＝`creator`）；物品字串 `OW_WARD` 出示圣徽／大蒜／镜子；触发器或区域的 `OW_RUNNING_WATER` 标记流水 |
| 359 | 需求 685（模版）：`fork_template` 选填栏 `SizeAdd`／`SizeFrom`／`SizeSpeed`／`SizeScale`／`SizeLA`（只在真的长大时加的等级调整）（永久体型增大，按 MM p.291 加力敏体与天生护甲）、`AlsoRace`（兼算种族）、`Vision`（`lowlight`：以昏暗视觉取代特殊视觉）、`Untrained`（可不受训使用的技能），`Immune` 可写 `choice:标签`；`fork_onattack` 的 `When` 位 16（防守方：被天生武器或徒手近战打中）与位 32（防守方：被确认的重击打中，含被免疫掉的）、`fork_template` 的 `UndeadTraits`（不死特性）；`fork_choice` 选项 `spelllevel:环[:法术表栏]` 与触发 `template:标签`；`fork_spelllike` 的 `Spell` 可写 `choice:标签` |
| 358 | 需求 684（焰刃术，PHB；只 PnP）：物品整数 `OW_TOUCH_WEAPON`＝1 的近战武器按接触攻击命中，只造成物品字符串 `OW_TOUCH_DMG` 写的能量伤害（`fire:1d8+5`，`;` 分隔多项；上限由脚本先算好），没有武器基本伤害与力量加值；重击照倍数、偷袭照加。 |
| 357 | 需求 672 补三处（Savage Progressions 吸血鬼分级）：`Weakness` 可写 `sun:3`、`water:5`（几轮毁灭；流水每轮失 1/N）；`BloodDrain` 可写 `1:damage:temp1`（属性伤害而非吸取、改得临时生命）；`SpawnMax` 的 `1HD`／`2HD` 改成衍体生命骰总和不超过自身的几倍。 |
| 356 | 需求 682：客户端请求 `spellbook-reset {class}`（清空一个职业的 PRC 新法术书，-1＝全部；结果 0 成功 1 战斗中 2 没有这本书 3 忙），`action:"offer"`／`"learn"` 不升级重选缺的已知法术与高阶学习；今天剩下的施法次数保留。两套规则都开。 |
| 355 | ①修正：原生法术处理器的 `Burst` 现在是球形、`Cone` 是从施法者指向目标的锥形（之前常数写反，球形抓不到人）。②需求 677 I：原生魔能祈唤开着时，`fork_invocation` 里 `PrcSpell`＝**** 的行（`Class`、`Grade`、`Spell`）列进可学／可换清单，记在职业的已知法术里，不需要 PRC 专长；选填 `Pending`＝1 暂不让学。 |
| 354 | 需求 677 F：暗示／指使框架（只 PnP）。`OW_Command(下令者, 目标, 指令, "suggestion"／"lessergeas"／"geas", 游戏小时, 代价)`、`OW_CommandEnd`、`OW_CommandDefied`；豁免与法术抗力由施法脚本自己过。持续期间目标带 `OW_COMMAND`（指令文字）、`OW_COMMAND_KIND`、`OW_COMMAND_BY` 给脚本和 AI 读。次级指使术违令每天全属性 −2（最多 −8）；指使术违令每天 3d6 伤害并强韧（DC 20），失败反胃一天（PHB p.235）；代价 1＝每天另受 1d4 力量伤害（恶意指使）。事件 `OW_ON_COMMAND`、`OW_ON_COMMAND_END`。AI 城主卡 `commands`（command_creature、end_command、defy_command）。 |
| 353 | 需求 677 E（魂能祈唤，只 PnP）：①可叠加、会到期的临时魂能点：脚本 `OW_TempEssentia(生物, 点数, 秒)`；C# `ForkIncarnum.TempEffect/AddTemp`（每次一个效果，可随存档、到期、解除；消失后超出的投入点自动退）。②魂能投入到祈唤：`fork_invocation` 选填 `Essentia`＝1，学会的这种祈唤列进魂能面板，容器名 `I<法术号>`，像魂能专长一样每天投一次、休息解锁；读投入量 `ForkIncarnum.InvestedInInvocation`，投入时的即时效果登记在 `ForkIncarnum.InvocationInvest`。③`fork_inv_blast` 选填 `VsOpposed`＝1（异变效果只对阵营至少一轴相对的活物；对它们每投入 1 点魂能多 1d6）、`EssentiaLoss`（豁免失败时再失去几点魂能，对有魂能池者）。 |
| 352 | 需求 672 引擎侧（只 PnP、新模板）：`fork_template` 新栏 `HDStep`（种族生命骰升几档，职业骰不动，上限 d12）、`WingsMinSize`（体型达到才有这一行的飞行；半龙填 4＝大型）、`Weakness`（`sun;water;holy;garlic;mirror`：阳光下一轮只剩单一动作、第二轮毁灭；流水中每轮失三分之一生命、第三轮毁灭——区域整数 `OW_RUNNING_WATER`＝1 时踩水面算流水，或触发器给生物设 `OW_IN_RUNNING_WATER`；圣徽／大蒜／镜子用 `OW_WardOff` 逼退一轮，不能攻击出示者）、`BloodDrain`（擒抱压制中每轮吸取体质的骰，自身回 5）、`SpawnMax`（`4` 或 `2HD`：同时最多几个衍体）。`fork_rebirth` 选填 `Hours`（按小时返回：吸血鬼回棺填 1，Anchor 写 `{tag}_coffin`；被阳光或流水毁掉的不回来）。`fork_spelllike` 选填 `MinAbil`（`Int:8;Wis:8`，任一达到）。`fork_natural` 选填 `SaveHalf`＝`Will`（巫妖损伤之触：意志 10＋HD/2＋魅力减半）。阶段列不叠加：模板职业升级时先撤掉上一阶段的行，它给的专长一起撤，所以按专长挂的吐息／类法术／灵光／天生武器自然只剩当前级。 |
| 351 | 需求 671（《龙之书》表 3-21，只 PnP）：新表 `fork_dragonla.2da`（Race、Step、HD、LA、Star、Years），有行的种族用当前步的 LA（`OW_CreatureInfo(o,"LevelAdjustment")`），盖过 `fork_dragon` 的 LA 栏；走完最后一步保持最后值。下一步 Star=1 时升龙类等级只加等级调整：不加生命骰、攻击、豁免、技能、专长，不跑 OnPlayerLevelUp，但照样占掉一级的经验（下一级门槛后移一级）。走过的星号步数记在生物整数 `OW_DRAGON_LASTEPS`。升级资料的职业行多 `laOnly`。 |
| 350 | 需求 665 第 1、2、3、5 项（只 PnP）：蓝图变量即可用——生物字符串 `OW_LINKPOOL`＝同一个词且相距 100 尺内的生物共享生命池（伤害平分，池空一起毁）；`OW_HURL_RESREF`（＋`OW_HURL_COUNT` 默认 6）＝战斗中的怪物以标准动作远程接触（250 尺）把这些生物投到敌人周围（攻击与豁免照投掷者生命骰，24 小时或投掷者毁掉时消失），之后用移动动作再长出，每只自伤 10；`OW_PLANARBURST`＝DC：每 7 轮把 120 尺内的灵体生物拉回并震慑 1d4 轮（意志豁免）。第 5 项疯狂光环不用新接口：`fork_auraeffect` 的 Effect 本来就有 `confusion`（Radius=10、Save=Will、SaveType=mind、DC=10+HD/2+Wis、Param=1、Period=round）。引擎另用 `OW_HURL_SPENT`、`OW_HURL_OWNER`、`OW_HURL_UNTIL`、`OW_PLANARBURST_NEXT`。 |
| 349 | 需求 668（XPH 心智分裂）：生物整数 `OW_SCHISM`＝1 时，本轮标准动作已用掉（攻击过或已展现异能）后，再展现一个标准动作的异能由“次要心智”做：立即生效、不引发借机攻击、不占动作，每轮一次；显能者等级低 6（灵能点上限随之降低），灵能点从同一池扣。整轮的异能不行。原书次要心智从下一轮开始行动：脚本请延后一轮再设 `OW_SCHISM`，到期清掉。两套规则。引擎用 `OW_SCHISM_USED`（本轮已用）、`OW_SCHISM_MIND`（次要心智显能中）。 |
| 348 | 需求 604 第二批（只在 PnP 规则、变体开着时）：`fork_variant` 新选填栏——`SpecialistSlots`（专精法师每环再多几个专精位；专攻专精法师填 2，少的普通位用 SlotLoss）、`ExtraOpposed`（多选几个禁制学派）、`TopSlots`（最高环多几个任意学派的位；精灵通才魔法填 1）、`SpecialtyDescriptor`／`SpecialtySubschool`（十六进制位：不专精学派、改专精带这些描述子或子学派的法术；卓尔专精）、`NoSpecialist`（1＝不能当学派专精师）、`SunMoon`（1＝日月法术位）、`TransmuteMemory`（1＝转换记忆）。变体 Replaces 里写了 `WIZ_SPEC_SLOT` 现在真的拿掉专精额外位。`fork_spellpick` 选填 `LevelAdd`（博学）。脚本：`OW_SunMoonAsk`／`OW_SunMoonSet`、`OW_TransmuteMemory`。日月位的两个法术记在生物字符串 `OW_SUNMOON_`（接职业行号＿环）；转换记忆多出的临时位记在 `OW_TRANSMEM`，休息时收回。 |
| 347 | 需求 664：生物整数 `OW_HARMONIZE`（两套规则）：1＝开始吟游音乐（`OW_StartSong` 的歌曲系统）只花移动动作，2＝开始与专注都只花移动动作。 |
| 346 | 需求 663（模版，只 PnP）：`fork_template` 新栏 `StripKeep`（StripKind 时保留的专长行号）、`NatACMul`（基础天生护甲百分比，向下取整）、`FlyManeuverStep`（-1＝飞行机动差一级）、`BreathDmgPct`（吐息伤害百分比，对 spells.2da `ForkBreath`＝1 的法术）。 |
| 344 | 需求 649（模版的被动效果，只 PnP）：`fork_template` 新栏 `SaveMod`（种类:值;…；poison／disease／fear／mind／spell／trap 或学派名）、`AC`（类型:值;…，值可写数字或 WIS／CHA+5）、`Init`、`Grapple`、`Tremor`（呎）、`Subtype`（;）、`BabProg`（full／3/4／1/2）、`GoodSaves`（Fort;Ref;Will 子集或 none）；`Immune` 加认 `enchantment`、`web`。BabProg／GoodSaves 只重算原有的怪物职业生命骰（classes.2da PlayerClass=0），玩家职业等级和模版自带生命骰照原表。 |
| 343 | 需求 637 第 4、5 项（原生法术，`ForkNativeSpells`）：引擎接手的施法，`fork_magic` 的 Kind CL 加值算进施法者等级（`NativeSpell.CasterLevel` 与 `GetCasterLevel`；物品施法不加；交回原脚本时不加，脚本照旧走 `PRC_CASTERLEVEL_ADJUSTMENT`）。`NativeSpell.Summon(蓝图, 轮数)` 与 `Summon(清单, 轮数)`（清单让玩家选）：同 `EffectSummonCreature`，增强召唤、`fork_summon`、法术延时都算。 |
| 342 | 需求 634：`feat.2da` 新栏 `ForkMinSlaLevel`（两套规则）：生物的类法术能力里最高施法者等级不低于它才能拿；算邪术师／龙火专家／龙萨满的祈唤者等级、`fork_spelllike` 能力、自带特殊能力（类灵能不算）、种族给的施放法术的专长（按生命骰）。类法术能力超魔专长（`fork_slameta`）可多次选取（`feat.2da` 的 `GAINMULTIPLE` 填 1）：每拿一次多一个选择格，各选不同能力、各自每天次数；第一格仍是 `OW_SLAMETA_<专长>`，之后是 `OW_SLAMETA_<专长>_<格号>`。新函数 `OW_SlaMetaSlots`、`OW_SlaMetaChooseSlot`、`OW_SlaMetaChosen`、`OW_SlaMetaCastSlot`、`OW_SlaMetaLeftSlot`。 |
| 341 | 需求 646（额外吐息，《龙之族裔》第 102 页，两套规则）：新表 `fork_featmoreuses`（Feat、Target、Uses）：拥有 Feat 专长的人，Target 列出的专长（多个用 `;` 隔开）每天多用 Uses 次；原本没有每日次数的专长不变；多行相加。 |
| 340 | 需求 633（桌面规则）：`ForkFatigue.TireFor(w, c, 秒)`（引擎内调用）＝一级到时自己消的疲乏，只撤这一份，随角色存档，休息或治好也撤；`OW_Grant`／加值项目 `Immune:Exhaustion`（值 >0）＝会让他力竭的最多让他疲乏（PRC8 自己的力竭效果仍带它自己的减值）。 |
| 339 | 需求 630（要玩家启动的魂能专长，桌面规则）：`fork_meld_act` 里 Meld=`F<专长号>`（有该专长即可，不必是 CONTAINER）可用新 Shape：`SOULTOUCH`（圣力魂抚：耗一次驱散，临时魂能点 +1、各容器容量 +1 一轮；Cooldown 6、Action Free）、`PSIBLADE`（念能之刃：耗灵能集中，下一次念刃攻击多几个 d6＝该专长内魂能点，打不中也用掉）、`AUGMENT`（午夜强效：下一个没用超能专长的增幅灵能耗集中，增幅花费减魂能点数，最少 1、不超过灵能环级；当天只限第一个用上的灵能）、`META`（午夜超魔：`Spell`＝METAMAGIC 位、`Flat`＝要几点、可选列 `Needs`＝超魔专长行；下一个能吃的法术位法术免费套用，之后魂能点回池）、`INFUSE`（念能灌注：耗集中；每个容器列一条，Label 变成 `标签:容器名`，该容器一轮内视为注满）。 |
| 338 | 需求 630（魂能专长的挂点，桌面规则）：`OW_Grant`／`fork_feat_grant` 多了项目。带打击条件：`CritConfirm`（重击确认掷骰）、`CritDamage`（重击的武器伤害，倍增前）；打击条件新增 `Favored`（对宿敌）、`Within30`（30 尺内）。单纯项目：`PrecisionDamage`（偷袭／突袭／散兵等精准伤害骰时一击一次）、`StunDamage`、`StunDC`、`SmiteDamage`、`SmiteUses`（feats.2da LABEL 含 Smite 的每日次数）、`FavoredSkill`、`TurnDamage`（驱散影响到的不死另受几个 d8）、`PowerPoints`（原本就有灵能点才加）、`RunSpeed`（尺）、`RunCheck`、`RunKeepDex`、`RunAooAC`、`DodgeTarget`、`Feint`、`ExpertiseAC`、`PowerAttackDamage`（两者不超过付出的减值）、`Overrun`、`Sunder`、`Dispel`；只给脚本读的 `HealingLevel`（圣疗／混元体加的职业等级）、`MassiveSave`（引擎没有巨创规则）。条件新增 `Rage`、`Mounted`（lasts 如 `Session;Rage`）。`fork_inc_feat` 新增可选列 `Cond`（同上），`Arg` 可用 `;` 写多段：`TEMPHP:n`、`AS:专长行`（先决条件视为有该专长）、`IF:脉轮:项目:数值`（注入≥1 且能链接该脉轮时另给）。 |
| 337 | 需求 615（法术反射）：新表 `fork_reflect`（Feat、Chance，选填，默认 100）：有这个专长、且还有一次可用次数（每日次数照 `fork_feat_uses`，如 1＋敏捷调整值）的生物，被单一目标法术（非触及、非范围，同法术转向）瞄准时，把法术整个反弹给施法者，耗一次次数；Chance 是反弹成功的百分比（失败也耗次数）。两种规则下都有。神圣反制（反制法术）、法术感知（沿用 `fork_spellac`，可随职业等级成长）、战斗术士与着甲法师的奥术失败率（沿用 `fork_asf`）见需求 615 状态。 |
| 336 | 需求 611（施法加值）：`fork_magic` 的 Kind 新增 `RANGE`（Bonus＝百分比，加在这个人施的法术射程上，只 PnP 法术射程规则下，50＝远一半）与 `IGNORERESIST`（Bonus＝点数，这个人正在施的法术的伤害无视目标这么多点抗性，如塑能师「克服抗性」）；条件照 fork_magic 其他列（Feat／Race／Local／School／Descriptor／Subschool）。已有的 CL／DC／SAVE／DURATION 加值、fork_spellrange、fork_metamagic 免费超魔、能量替换沿用。 |
| 335 | 需求 604 第一批：`fork_variant` 的 KnownLoss／SlotLoss 里环阶可写 `H`＝该职业在该等级能施的最高环（健壮术士「最高环已知法术 −1」，新环开出来上一环的损失自动恢复）；`fork_spont` 新选填栏 ToSchool／ToDescriptor／ToList，To 留空时指一组法术。 |
| 334 | 需求 623、627（事迹，`fork_deed`）：Event 新增 `Died`（玩家死亡时记，Param 的条件按死者本人判，如 `align:good`）与 `Craft`（玩家制作完成时记；Param 用 `;` 连起来全要成立：`any`、`magic`、`mundane`、`special:标签1,标签2`（成品的字符串局部变量 `OW_SPECIAL`＝其中之一，标签以 `*` 结尾按开头匹配）、`seal:azure`、`icecore:minor`／`greater`／`any`）。引擎自己在玩家被复活时记固定事迹 `Raised`（表里不用列）。DEED 先决的标签前可加 `!`＝「从没做过」，如 `!Raised`（与 553 的 `甲|乙` 并存：`!Raised|X`）。「无人协助」旗标没有协助机制，忽略。 |
| 333 | 需求 599（多重任务，《完全灵能》第 141 页，只 PnP）：用本轮的额外迅捷动作（`OW_EXTRA_SWIFT`）展现异能后，本轮其他动作不能再展现异能；已用正常动作展现过，额外迅捷动作也不能展现。拒绝时给一行提示（不排队）；轮边界清除。 |
| 332 | 需求 621 第二轮：原生处理器之前先跑模块的施法钩子（模块字符串 `X2_S_UD_SPELLSCRIPT`，施法者当 OBJECT_SELF，脚本里设模块整数 `OW_SPELLHOOK_STOP` = 1 即拦下这次施放，处理器与原脚本都不跑）；`NativeSpell.PreCast()` 可手动再跑一次；`ImpactScript` 为空的法术只要登记了处理器也交给处理器。擒抱中施法的专注检定本来就是引擎原生的（`ForkPreCast`，施放开始前做完），这里不重复。 |
| 332 | 需求 621 第二轮：原生处理器之前先跑模块的施法钩子（模块字符串 `X2_S_UD_SPELLSCRIPT`，施法者当 OBJECT_SELF，脚本里设模块整数 `OW_SPELLHOOK_STOP` = 1 即拦下这次施放，处理器与原脚本都不跑）；`NativeSpell.PreCast()` 可手动再跑一次；`ImpactScript` 为空的法术只要登记了处理器也交给处理器。擒抱中施法的专注检定本来就是引擎原生的（`ForkPreCast`，施放开始前做完），这里不重复。 |
| 331 | 需求 628（类法术能力超魔与奥术掌握，只 PnP）：新表 `fork_slameta`（Feat Meta PerDay LevelCut）：类法术能力强效／极效／瞬发／增强专长，每拿一次选一个类法术能力（`OW_SlaMetaChoose(生物, 专长, 法术)`），`OW_SlaMetaCast(生物, 专长, 目标, 施法者等级, 法术环数)` 用超魔形式施放，用掉的是专长自己的每日次数（PerDay，书上 3 次，每个游戏日重置，`OW_SlaMetaLeft` 查剩余），不扣能力原本的次数；法术环数不得超过施法者等级÷2 减 LevelCut（强效、极效、增强 2，瞬发 4）；Meta 写 `Empower`、`Maximize`、`Quicken`、`Heighten:2` 或超魔数字；瞬发立即完成、每轮最多一次；增强把难度的环数加上去；超魔位交给脚本或原生处理器（`NativeSpell.Meta`）。奥术掌握：`fork_feat_grant` 的 Item 填 `CasterLevelTake10`，拿这个专长的施法者在突破法术抗力和解除魔法的施法者等级检定里骰子固定取 10。 |
| 330 | 需求 603 剩余（坐骑名单、部属、灵体／黑暗夥伴、龙魔宠吐息，只 PnP）：新表 `fork_mount`（Label BASERESREF Class MinLevel Variant）与脚本 `OW_MountCall(主人, 行)`：主人在该职业（classes.2da 行 Class）有 MinLevel 级、拿了变体就召出坐骑；`fork_companion_mod` 的 Assoc 可填 `Mount`、`Cohort`，并加选填列 `Class`、`MinLevel`（主人在该职业的级数够才套这一行：圣武士坐骑随等级的 HD、天防、力量、智力、闪避、法术共享各一行），Variant 可空。新表 `fork_cohort`（Label BASERESREF Level LevelAdj Feat Variant）与 `OW_CohortCall(主人, 行)`、`OW_CohortLimit(主人)`：领导力得分＝等级＋魅力调整值＋生物整数 `OW_LEADER_MOD`（声誉等），按 DMG 领导力表得最高部属等级，且不超过自己等级−2。`fork_companion_mod` 的 Stat 再加 `Conceal`（隐蔽百分比，黑暗夥伴）、`Store`（灵体夥伴可存的法术环数，`OW_SpiritKeep`／`OW_SpiritSpend`）、`Breath`（龙魔宠吐息：Value 个 d6，Param 能量，`OW_BreathBlow(生物, 目标)` 吹 9 米锥，反射减半，间隔 1d4 轮）。 |
| 329 | 需求 610 剩余（歌曲持续表演、共享优雅、共享闪避，只 PnP）：新表 `fork_song`（Label Feat Skill Rank Rounds）：要有该专长、该技能够等级才能唱；靠专注维持（受伤要检定），Rounds 到了或专注断了就停。`OW_SongBegin(生物, 标签)`／`OW_SongEnd(生物)`。`fork_auraeffect` 加选填列 `Song`：施法者正在唱该歌时才有这个光环（效果沿用 588：ac、save、attack、skill、fear…，如法术破除歌、激发敬畏、治疗圣歌）；Effect 加 `feat:专长行号`：光环里的盟友在范围内得到该专长（共享闪避：Radius 5、Target ally、Effect feat:闪避；共享优雅同理）。 |
| 328 | 需求 597 第 12 项剩余（熔岩，DMG 第八章「熔岩」，PnP 且开「环境」规则）：`ForkLava`：接触熔岩每轮 2d6 火焰伤害，浸入每轮 20d6（并且没有空气），离开后再受 1d3 轮一半的伤害；抗火／免火照常；触发区、圈、区域上的整数 `OW_LAVA`（1 接触、2 浸入）标地面（飞行、漂浮的生物不受地面标记影响），或脚本 `OW_LavaTouch(生物, 等级)` 说这一轮碰到了；生物整数 `OW_ENV_HALF` 大于 0（身体适应）则伤害减半。压在石砾下每分钟受伤早已有（需求 125，`ForkBury`）；真空就是没有空气（`OW_NO_AIR`），没有新东西。 |
| 327 | 需求 597 第 10 项（超能共鸣，只 PnP）：`ForkResonance` 与脚本 `OW_ResonanceJoin(领袖, 成员)`、`OW_ResonanceLeave(生物)`（成员随时可主动离开，领袖离开则整组散）、`OW_ResonanceLeader(生物)`、`OW_ResonanceAssign(领袖, 从, 到, 属性, 点数)`（领袖把一个成员受的属性伤害分给另一个）。组内每人速度降到 10 尺（速度下降效果，标签 `RESONANCE_SPEED`），组内任一人得到的经验平均分给全体（`CreatureRules.GiveXP` 里）。 |
| 326 | 需求 597 第 14–16 项（侦测锥框架，只 PnP）：`ForkDetectCone`（C#）＋脚本 `OW_DetectConeBegin(施法者, 种类, 法术, 回合数, 距离米, 锥角度, 旗标)`／`OW_DetectConeTurn`／`OW_DetectConeEnd`。靠专注维持（受伤要检定）；第 1 轮只知有无，第 2 轮知数量与最强，第 3 轮起每个灵光的方位、强弱，通过奥术知识（DC 15＋等级）才知种类；转向重新从第 1 轮算；压倒性灵光（强度 4）要意志豁免否则晕眩一轮；旗标 1 只列重要事件、2 同类合并。种类内置 Magic、Psionic、Hostile、Life，别的法术用 `ForkDetectCone.Register(种类, 提供者)` 登记。侦测魔法、灵光视域、侦测灵能、侦测敌意、解析咒文、心灵占卜都从这里挂。 |
| 325 | 需求 613 剩余（只 PnP）：`fork_feat_move` 的 Kind 再加 `WaterWalk`（水上行走，设 `OW_WATERWALK`，Feet 填 1）、`Leap`／`Rise`／`WallRun`（立定跳远、屋顶跳跃的可上升高度、飞檐走壁一轮可跑的尺数；写进 `OW_LEAP_FEET`、`OW_LEAP_RISE_FEET`、`OW_WALLRUN_FEET`）、`Glide`（滑翔速度，写 `OW_GLIDE`）；Cond 加 `load:medium`（中载以内，encumbrance.2da 的 Heavy）。新脚本函数 `OW_Leap(生物, 东, 北, 种类)`：种类 0 跳跃、1 沿墙跑；返回实际走的米数。穿林、拥挤、碎片地形：沿用 `fork_feat_terrain`（Ignore，Terrain 填 `Rubble` 或 `Crowd` 等地面种类）。 |
| 324 | 需求 626 第 6 项（融合光环给盟友，只 PnP）：`fork_auraeffect` 加选填列 `Local`（生物整数变量名）：该变量大于 0 的生物就带这个光环（可单独用，也可与 Feat／Template／Variant 并用，全部成立才算）。魂能系统塑形并链接融合时设变量、撤回时清零，光环就跟着有无；效果、半径、目标、周期同 588。没有新脚本函数。 |
| 323 | 需求 596 第 3 项（坡度速度，只 PnP）：`ForkTerrain.Slope`（取生物面向前 1.5 米的步行网地面高度与脚下比，上坡为正）；`fork_feat_move` 的 `Cond` 加 `uphill`、`downhill`（坡度约 20° 即 0.35 以上／以下才成立，山地战士上坡加速用）；脚本函数 `OW_GroundSlope(生物)` 返回百分比。 |
| 322 | 需求 622（模板的等级调整依属性分段，只 PnP）：`fork_template` 加选填列 `LAIf`（例 `Cha>18:+1;Str<5:+2`）：套上模板时（模板给的加值算进去之后）属性满足条件，等级调整再加后面的数；比较符 `> >= < <= =`，多项用 `;`。算出的数记在生物上，随模板取消一起去掉，总等级调整（`TemplateLA`、PRC 的 `template_LA`）自动带上。 |
| 321 | 需求 621（原生法术效果）：C# 登记 `ForkNativeSpells.Register(系统代码, 处理器, 法术号…)`；对应的系统新版开着时，`RunImpactScript` 先把这次施放交给处理器，处理器返回 false 才跑原脚本。处理器拿到 `NativeSpell`（施法者、施法信息、超魔、豁免难度、抗性、豁免、接触攻击、伤害、锥／线／爆／连锁选目标）。没有新脚本函数；见「原生法术处理器能用的函数」一节。 |
| 320 | 需求 619（做手艺的工具，PHB 第 70 页）：新 PnP 子规则 `PnpRule.CraftTools`（第 67 位，预设开，经典规则不影响；选项在客户端「Item creation」组）。U 线的 `MundaneCraft.ToolMod` 用 `w.Pnp(PnpRule.CraftTools)` 判断。没有新脚本函数。需求 619 |
| 315 | 需求 613（专长给的移动，只 PnP）：新表 `fork_feat_move`（Feat Kind Feet Cond）：有这个专长的生物，Kind＝Swim／Climb／Burrow 把对应速度（`OW_SWIM`、攀爬、掘地变量）加上 Feet 尺，Kind＝Land 加陆地速度；Feet 写数字、`land`（陆地速度）、`half`；Cond（`;` 全要符合）：`armor:light`／`armor:medium`（胸甲不超过）、`load:light`（负重在 encumbrance 的 Normal 以内）、`swimmer`（本来就有该速度才加，如水生快速移动）、`terrain:Frozen`（站在那种地面）。不符合就收回。每约 3 秒看一次。飞檐走壁、水上行走、立定跳远、屋顶跳跃是新动作，没做。需求 613 |
| 314 | 需求 610（光环并进 588）：`fork_auraeffect` 加选填列 `Variant`（拿了这个职业变体才有，任何职业）；Effect 的 `save:类型`（对心灵、恐惧、毒……的豁免加值，类型名同 SaveType 栏）与 `skill:技能名` 加值（吟游诗人歌曲等）。歌曲的持续表演、驱散疲劳等没做，走 `script:`。需求 610 |
| 313 | 需求 603（职业变体改伙伴、坐骑、魔宠，只 PnP）：新表 `fork_companion_mod`（Variant Assoc Row Stat Value Param）：主人拿了 Variant，召唤的 Companion／Familiar（Assoc 空＝两者）才套：Str～Cha 属性±、NatAC、DR（Param＝magic 等）、Burrow／Swim／Climb 速度、Immune（Param 免疫类型）、Feat（专长行号）、Type（Param 生物类型）、Level（召唤等级再加减，如 -3）。名单本身仍用已有的 fork_variant CompanionList／CompanionAdd／CompanionRow 与 fork_companion NeedVariant（需求 507）。坐骑、灵体夥伴、部属没有现成的名单表，没做。需求 603 |
| 312 | 需求 595（PRC 等玩家在聊天里打字时通知客户端，C）：玩家生物的整数 prc_chat_hook（PRC 的 AddChatEventHook 设、时间到或答完清）由 0 变非 0（或它的字符串 prc_chat_script 换了）时，发通知 `chat-prompt`：`{ script, done: false }`，若表 `fork_chatprompt`（栏 Script、Seconds，选填）有这个脚本就多带 `seconds`（PRC 的钩子自己不告诉时限）；变回 0 时发 `{ done: true }`。每约半秒看一次，同一个钩子只通知一次。客户端要放弃时送请求 `chat-prompt-cancel`（清掉这两个变量）。答案照旧当聊天发，PRC 脚本照收。C#：`ChatPromptFeed`。 |
| 312 | 需求 597（A3 第三輪靈域異能缺口，引擎端）：第 11 项飞行到期缓降：`OpenWinter.SlowFall`（生物、轮数：挂 `OW_FEATHER_FALL` 羽落效果那么多轮，每轮 60 尺不受伤；脚本在飞行效果拿掉的 NWNX_ON_EFFECT_REMOVED 里调）；第 12 项地形名多了 Cliff、River、Lake，Swamp 当 Marsh（`OW_TERRAIN` 与 fork_terrain 的 Terrain 栏）；第 20 项念控移动：`OpenWinter.MoveBody`（东西、向东米、向北米：生物一步步被推，物品与可动的置放物贴地移，走到哪回多少米）。其余项见接口需求 597 的状态行。不影响存档。需求 597 |
| 312 | 需求 597（A3 第三輪靈域異能缺口，引擎端）：第 11 项飞行到期缓降：`OpenWinter.SlowFall`（生物、轮数：挂 `OW_FEATHER_FALL` 羽落效果那么多轮，每轮 60 尺不受伤；脚本在飞行效果拿掉的 NWNX_ON_EFFECT_REMOVED 里调）；第 12 项地形名多了 Cliff、River、Lake，Swamp 当 Marsh（`OW_TERRAIN` 与 fork_terrain 的 Terrain 栏）；第 20 项念控移动：`OpenWinter.MoveBody`（东西、向东米、向北米：生物一步步被推，物品与可动的置放物贴地移，走到哪回多少米）。其余项见接口需求 597 的状态行。不影响存档。需求 597 |
| 311 | 需求 583（高等飞行物品，Sharn，K2）：穿在身上的物品给穿戴者飞行：物品整数 `OW_FLY_SPEED`（尺）、`OW_FLY_MAN`（机动 1–5，空＝用生物自己的）；穿戴者按自己的速度和所穿物品的最好者飞（HasWings、WingSpeed、Maneuver 都算进去）。区域字符串 `OW_MANIFEST_ZONE`（显能区域名，如 Sharn 整个区域）等于物品字符串 `OW_FLY_ZONE` 时，该物品的速度乘 `OW_FLY_ZONE_PCT` 百分比（空＝150）。脱下就没了，不存档。没做：每日次数限制（脚本用物品激活自己管），物品给悬停。 |
| 310 | 需求 573（战斗警觉，PHB2 第 76 页，G2）：在战斗专注中、有战斗警觉专长（26021）、COMBATFORMS 选新版时，看得到相邻（中心 7.5 尺内，斜角格也算）活着的生物的确切目前／最大生命值：目标框（HUD 的 target）直接带数字；脚本问 `OpenWinter.CanSeeExactHitPoints`（`OW_CanSeeExactHitPoints(观看者, 生物)`）。需求 600（种族直接给灵能力量，完全灵能第 149 页螳螂人，B2）：`fork_psigrant` 加选填栏 Race（racialtypes 列号；Class 空时用）、Uses（每日次数，空＝1；没有显能职业就没有灵能点可花）、ManifesterLevel（`HD/2` 或 `HALF`＝生命骰的一半至少 1，数字，空＝生命骰）、DcAbility（0 力量…5 魅力，空＝魅力）；Level 在这种列里是生命骰数。种族列照 `fork_spelllike` 的办法变成类法术能力（进法术书的特殊能力、能施放、`GetHasSpell` 数得到、休息恢复，约每秒对一次，不存档），施放时把显能者等级写进生物整数 `OW_PSI_ML`、位阶写进 `OW_PSI_LEVEL`，灵能脚本照读。旧资料（有 Class 的列）照读不变；只在 PnP。 |
| 309 | 需求 596（A3 灵能缺口第 4、6 项，只 PnP）：门或容器的状态位 `OW_DOOR_STATE`（1 卡住、2 闩住、4 秘门，有任一位就打不开，自己开自己的门例外）：`OpenWinter.DoorState`、`OpenWinter.SetDoorState`、`OpenWinter.ClearDoorState`（灵能敲击、搜到秘门时清）；生物体重 `OpenWinter.CreatureWeight`（磅：`OW_WEIGHT` 整数，否则 appearance.2da 的 `ForkWeight` 栏，否则体型平均 5／40／150／1000／8000）。第 3 项坡度调速游戏里没有坡度，没做（物件滑行可用 MoveBody）。需求 596 |
| 309 | 需求 596（A3 灵能缺口第 4、6 项，只 PnP）：门或容器的状态位 `OW_DOOR_STATE`（1 卡住、2 闩住、4 秘门，有任一位就打不开，自己开自己的门例外）：`OpenWinter.DoorState`、`OpenWinter.PutDoorState`、`OpenWinter.ClearDoorState`（灵能敲击、搜到秘门时清）；生物体重 `OpenWinter.CreatureWeight`（磅：`OW_WEIGHT` 整数，否则 appearance.2da 的 `ForkWeight` 栏，否则体型平均 5／40／150／1000／8000）。第 3 项坡度调速游戏里没有坡度，没做（物件滑行可用 MoveBody）。需求 596 |
| 308 | 需求 594（模板生物的主人，只 PnP，`fork_template` 加选填列 `Master`、`OnMasterDeath`、`CommandLimit`）：`Master` 写 `type:类型名`（本区域里最近的该类型生物）、`tag:标签`、`creator`（套上模板的那个——脚本里的 `OW_ApplyTemplate` 以跑脚本的 OBJECT_SELF 为准）；找到就把它当主人（支配型随从，不敌对、听令），模板拿掉就放开；`OnMasterDeath` 主人死时以该生物为 OBJECT_SELF 跑的脚本，之后服务结束；`CommandLimit` 听得懂的字数，超出每多一字有 10% 听错（最多 90%）、迷惑一轮：`OpenWinter.TemplateCommand`、`OW_TemplateCommand`。需求 594 |
| 307 | 需求 591（模板层级的玩家选择，只 PnP）：`fork_race_choice` 加选填列 `Template`（`fork_template` 的 Label，代替 Race）与 `Row`（选项是 `fork_template` 的哪一列，选到就套上那一列，拿掉模板时一并收回；`Feat` 仍可用）；套上模板时若有没选完的组，通知 `race-picks` 多一块 `templateGroups`，客户端用请求 `template-option-pick { group, option }`（`template-pick { label }` 是手册直接选模板，另一回事）（option 空＝就这样定下）；不是玩家的生物没人指定就自动取前 Count 项。选择存生物字串 `OW_TPICK_<组名大写>`。`OpenWinter.TemplatePick`、`OpenWinter.TemplatePicked`、`OW_TemplatePick`、`OW_TemplatePicked`。需求 591 |
| 306 | 需求 590（模板的速度栏补齐，只 PnP，`fork_template` 加选填列）：`SwimSpeed`、`ClimbSpeed`、`BurrowSpeed`（尺，或 `land`＝陆地速度、`half`＝一半；写进游泳、攀爬、掘地的生物变量，拿掉时还原）、`SpeedMul`（陆地速度百分比，100 不变）、`FlySpeedMul`（飞行速度百分比）、`Amphibious`（1＝水陆两栖，不会溺水）、`Take10`（`Hide;Swim` 这些技能可以选 10）；`FlySpeed` 本来就有。需求 590 |
| 305 | 需求 565 第 8 项：`OW_EffectMinimizeNext(尺)` 加选填参数，同一次施放对带效果者周围这么多尺内所有生物也取最小。 |
| 305 | 需求 589（模板效果附条件，只 PnP）：新表 `fork_template_cond`（Template Cond Kind Param Period Penalty）。Cond 写 `area:变量名`（区域整数不为 0）、`terrain:地形名`、`daylight`、`dark`、`water`、`indoors`，`;` 全要符合，`!` 取反；Kind 是 skill／ability／ac／attack／save／speed／vuln／dmg／cureblock（不能回血）。`need:名字`＋Period（游戏小时）＋Penalty（`Con:1d4`）＝每隔 Period 小时没喂就扣属性。`OpenWinter.TemplateFed`、`OW_TemplateFed` 喂一次、重新计时。需求 589 |
| 304 | 需求 588（常驻光环，只 PnP）：新表 `fork_auraeffect`（Label Feat Template Radius Target Save SaveType DC Effect Param Period；跟 `fork_aura`〔画面用的区域效果那张〕不是同一张）：有专长或模板的生物周围 Radius 尺内的 Target（enemy／ally／all，可加 `;living`、`;undead`）每隔 Period（enter／round／数字秒）受一次 Effect（shaken、fear、ac 等加值、positive／negative 治疗伤害、`script:名字`）；Save＋SaveType＋DC（`10+HD/2+Cha`）。效果标签 `OW_AURAEFF_`。需求 588 |
| 304 | 需求 563 第 2 项：`OpenWinter.CanTeleport`（ow_inc `OW_CanTeleport(生物, 地点)`），次元锚与区域禁传一起判；传送类脚本改调它，不再自己读 PRC 变量。 |
| 303 | 需求 571（模板整数栏）：`fork_template` 加选填列 `Locals`（`OW_RUN=1;OW_X=2`：模板在身上时写这些生物整数，拿掉时还原到原来的值）；571② 强化天生攻击早就有。需求 571 |
| 303 | 需求 565 第 6 项：`OW_EffectUndeadTraits` 加部分 64＝只免力量／敏捷／体质的属性伤害（`OW_UNDEAD_PHYSICAL`）。565 第 2 项、563 第 1 项不用新接口：`OW_NEXT_ROLL_BONUS_SAVE` 设负数＝下一次豁免减值（用掉即清），`OW_NEXT_ROLL_BONUS_SPELLRESISTANCE` 设正数＝下一次穿透检定加值。 |
| 302 | 需求 550（模板额外生命值与属性最低值，只 PnP）：`fork_template` 加选填列 `HPBonus`、`HPPerHD`、`HPBySize`（`1=0;2=10;3=20`）、`HPPerHDCha`（魅力调整值×生命骰，至少 1）、`Vuln`（`fire:50`＝该伤害多受 50%）、`AbilityMin`（`Int:6;Cha:3`：所有加减之后属性不低于这个值）；原计划的类法术能力表由 587 取代。需求 550 |
| 302 | 需求 598 第二批（只 PnP）：圣物效果代号 `Fear:尺:DC:轮`，穿着者攻击／冲锋时对生命骰较少的敌人做光环恐惧（说明见 297 行）。 |
| 301 | 需求 582 第一部分（元素束缚物品，只 PnP）：新表 `fork_elembound`（Label Kind[weapon／armor] Element Price CL，引擎读的栏：`Init` 持握或穿着时先攻加值、`Resist`（`cold:10;fire:5`）穿着时对该伤害的抗性、`GroundAtk`／`GroundDmg` 武器在持握者与目标都没在飞时的攻击与伤害加值）；物品字符串 `OW_ELEMBOUND` 写 Label；函数 `OpenWinter.BindElemental`（脚本包装 `OW_BindElemental(物品, Label, 施法者等级)`）做束缚检查并写它：1 成功、0 没有物品、-1 没这个属性、-2 种类不对（武器与盔甲）、-3 施法者等级不够（表的 CL）、-4 已束缚、-5 经典规则。没做：燃烧武器击中点燃与它继承的炽焰、盔甲每日能力（喷火、融身入石、水中呼吸、飞行、旋风）、娴熟的敏捷加值、水生的水中减值、魅力对抗检定与凯博尔龙晶容器物品、元素载具。K2 填表与容器蓝图；这些要用时再补。需求 582、ApiLevel 301 |
| 300 | 需求 584（龙匠，只 PnP）：①函数 `OpenWinter.HarvestDragon`（脚本包装 `OW_HarvestDragon(龙尸, 采集者)`）：死去的真龙（`ForkDragons.IsTrueDragon`）按表 `fork_dragonpart`（Label ResRef Min Max，选填 MinAge＝龙最低年龄段、Dragon＝只给该种龙，对龙尸的字符串 `OW_DRAGON_KIND`）在采集者身上做出龙部位物品，每具龙尸一次（龙尸整数 `OW_HARVESTED`），部位带龙尸的字符串 `OW_DRAGON_ENERGY`（吐息的能量：fire／cold／acid／electrical／sonic）与 `OW_DRAGON_KIND`；回做出几件，-1 不是死龙、-2 采过了、-3 经典规则或没表。②`fork_material` 选填栏 `DragonImmune`＝1（龙皮甲：穿着时完全免疫该龙的能量，看物品的 `OW_DRAGON_ENERGY`，进物品伤害免疫），`NonMagic`＝1（龙类手工艺品是非魔法的：`ForkItemMagic.AffectedByAntimagic` 不算它受反魔法场影响，物品整数 `OW_NONMAGIC` 也行）。需求 584、ApiLevel 300 |
| 299 | 需求 593 第一部分（模版技能，只 PnP）：`fork_template` 选填栏 `SkillAs`（classes.2da 行号）：带这个模版的生物，那个职业的职业技能表里的技能对它的每个职业都算职业技能（半炼狱生物用外界生物的技能；升级选技能与等级上限读 `ProgressionRules.IsClassSkill`）。玩家也能加种族生命骰：`RacialClass`＋`RacialHD` 对玩家同样有效（`ForkTemplates.GiveRacial` 走 `PackageBuilder.LevelUpNpc`，该级记在升级历史的模版标记里，经验、合法角色检查都认；技能点、基础攻击、豁免、专长都是该怪物职业的），所以需求 593 的 `ExtraHD`、`BabAs`／`SaveAs` 都用「选对 `RacialClass` 再填 `RacialHD`」做，不另开栏。需求 593、ApiLevel 299 |
| 298 | 需求 581 第二批（`fork_material` 再加四栏，只 PnP）：`CritConfirm`（武器材料给重击确认掷骰的加值，现在接上了）、`CritDefense`（穿着物的材料在对穿者重击确认时加 AC，荷叶灵线甲 +2）、`SaveBonus`（`类型:n;…`，类型写 fort／ref／will（该豁免对任何东西）、all，或 spell／disease／sonic／evil／poison／fear／mind／cold／fire／acid／electricity 等豁免类型；同类型不叠加取最高）、`EnergyResist`（穿着时对酸、冷、电、火、音波各抗几点，龙匠 5，取最高，进 ItemDamageResistance）。需求 581、ApiLevel 298 |
| 297 | 需求 598 第一批（圣物程式型能力，只 PnP）：圣物每一层可带效果代号 `代号:参数;代号:参数`，写在物品字符串 `OW_RELIC_EFFECT1`／`OW_RELIC_EFFECT2`／`OW_RELIC_EFFECT3`（各层）或 `fork_relicpower` 的选填栏 `Effect`（Relic、Tier 那一行）；穿着且该层（或更高层）连接开着才有效（C# `ForkRelicEffects.Of`／`Worn`）。第一个代号 `ClassLevel:职业:n`（职业写 classes.2da 行号或 Label，如 `monk`；第三段写 `any` 则没有该职业等级也算 n 级）：该职业能力的等级加 n（`ForkRelicEffects.AbilityLevel`）：武僧的 AC、徒手伤害、斗气击、颤抖掌 DC、移动速度读它。还没做：光环恐惧、致命一击叠加、被击报复、命中后 DC 豁免（支配、毒）、生命不满才有锐锋（接 J3 的 OW_ONATTACK 事件）。需求 598、ApiLevel 297 |
| 297 | 需求 598 第一批（圣物程式型能力，只 PnP）：圣物每一层可带效果代号 `代号:参数;代号:参数`，写在物品字符串 `OW_RELIC_EFFECT1`／`OW_RELIC_EFFECT2`／`OW_RELIC_EFFECT3`（各层）或 `fork_relicpower` 的选填栏 `Effect`（Relic、Tier 那一行）；穿着且该层（或更高层）连接开着才有效（C# `ForkRelicEffects.Of`／`Worn`）。第一个代号 `ClassLevel:职业:n`（职业写 classes.2da 行号或 Label，如 `monk`；第三段写 `any` 则没有该职业等级也算 n 级）：该职业能力的等级加 n（`ForkRelicEffects.AbilityLevel`）：武僧的 AC、徒手伤害、斗气击、颤抖掌 DC、移动速度读它。代号 `Fear:尺:DC:轮`（都可省，默认 30 尺、10＋半等级＋魅力调整、4d6 轮）：穿着者攻击或冲锋时，范围内比它生命骰少的敌人做意志豁免（恐惧），同日不重复，每轮一次（`ForkOnAttackSystem.Trigger`）。还没做：致命一击叠加、被击报复、命中后 DC 豁免（支配、毒）、生命不满才有锐锋（接 J3 的 OW_ONATTACK 事件）。需求 598、ApiLevel 297 |
| 296 | 需求 585（次级法纹的使用限制，MoE 第 122 页，K2）：物品有整数 OW_SCHEMA（该法纹法术的环数，由做它的脚本写）时，只有「它的施放法术在自己某个职业的法术列表上（或职业额外法术列表给的使用权）」且「读得懂」的生物能激活：读懂＝法术辨识检定 DC 20＋环数，过一次就记在物品上（OW_SCHEMA_READ 记生物号），失败后要法术辨识加值比上次失败时更高才能再试（OW_SCHEMA_FAIL_<生物号>）。只在书上规则（PnP）。没有新脚本函数，不影响旧存档。需求 585 |
| 296 | 需求 592 ②③（模版限制，只 PnP）：`fork_template` 选填栏 `ClassBan`（classes.2da 行号，`;` 隔开，或 `arcane`／`divine`＝所有那类施法职业）：带这个模版的生物升级时不能选这些职业（进 `ProgressionRules.Prerequisites` 的 MONSTERCLASS 行，升级选择与合法性检查都挡）；`NoMagicItems`＝1：带这个模版的生物不能装备或使用魔法物品（带材质与品质以外属性的物品，走 `CheckItemLimitations`）。①`StripKind`（拿走超自然／类法术专长）还没做，要先有 `fork_feat_kind` 表。需求 592、ApiLevel 296 |
| 295 | 需求 534（符文环 Craft Rune Circle，石之族裔第 168 页，K2）：脚本在地上刻一个固定的魔法圆：`OpenWinter.RuneCircleCreate`（造者、位置、fork_runecircle 的 Label、半径尺数，回置放物；造者种族不符、没这个环＝无效对象）。圆是标签 OW_RUNECIRCLE 的置放物，随区域存档，有生命值（表的 HP 栏，默认 60），被毁效果就没了，能被看见、攻击。站在圆里的生物（Races 栏指定的种族，空＝人人）每秒得到它的效果，走出去或圆被毁就拿掉，效果打 OW_RUNE_<Label> 标签。表 `fork_runecircle`：Label、Name、Radius（尺）、Races、Maker（谁能刻）、HP、Appearance、Attack（攻击士气加值）、ACDeflect（AC 偏斜加值，原文「对邪恶」暂不分）、SaveAll（全豁免抗力）、SkillMod、Immune。让区内施法带超魔、额外召唤、给类法术能力的环还没做。`OpenWinter.RuneCircleLabel`、`OpenWinter.RuneCircleCount` 查询。不影响旧存档。需求 534 |
| 295 | 需求 587（`fork_spelllike` 加 `Template` 栏，只 PnP）：选填栏 `Template`，写 `fork_template` 的 Label（`;` 隔开可写几个，要全部有），整行是这些模版给的类法术／类灵能能力，不必再放标记专长；Race、Feat、Template 填了几个就要符合几个，三个都没填的行略过；MinHD、CL（HALF、HD/2）照旧，同一法术按生命骰分段就写几行不同 MinHD。模版拿掉时能力每秒重算时收回。取代需求 550 第 4 组，不另开 `fork_template.SpellLike`。需求 587、ApiLevel 295 |
| 294 | 需求 553 第二级客户端：背包窗口（现代界面）在库存视图 fourArms 为真（或槽 20、21 里有东西）时多画两个武器格（右手2＝槽 20、左手2＝槽 21），装备请求照旧送槽号；整模外观里槽 20、21（ItemVisual.Slot＝0x100000／0x200000）的武器挂在 rhand2、lhand2，取代第一级的复制主副手外观，格子空着第二对手就空着。经典界面（--ui classic）的背包还没画这两格。需求 553 |
| 294 | 需求 580、581、584（`fork_material` 全面接线，只 PnP）：选填栏，全部可 `****`。`AtkMod`／`DmgMod`（武器材料的攻击与伤害修正，青铜 −1／−1、骨石 −2／−2；伤害最少仍 1）；`DmgAdd`（`类型:数量;…`，类型 slashing／piercing／bludgeoning 只在武器本来是那种伤害时加，cold／fire／acid／electrical／sonic／divine／magical／negative 是能量伤害；数量是整数或 `NdM`：冰精 `slashing:1`、狱冰 `cold:1d6`）；`DrBypass`（这种材料的武器或弹药算什么去克服伤害减免，`BlowTraits` 名用 `+` 连：`silver`、`coldiron`、`adamantine`、`good`、`earth`、`magic`、`epic`…，星金 `silver`、frystalline `good`、kheferu `earth`、cyrite `magic`）；`AcMod`（护甲 AC 加减，荒木 −1）；`MasterworkMade`＝1（一律精制品：护甲检定减值 −1、武器攻击 +1，物品已带精制品性质或增强加值时不再加）；`Hardness`／`HpInch`（拿来给破坏武器与盾牌用：硬度直接取这栏，生命值按每寸生命值跟钢 30／木 10 的比例缩放）；`ColdSave`＝1（冰精护甲：没有寒冷抗力／免疫（物品给的）也没有忍耐寒冷专长，反射豁免与先攻 −1）；`ColdArcaneFree`＝1（穿着时施放带「寒冷」描述的法术不吃护甲奥术失败）。`CritConfirm` 栏读得到（`ForkMaterial.CritConfirm`）但还没接进重击确认。没做：艾伦诺／异变魔的伤害减免（生物那边没有对应特性）、`SaveBonus`／`CritDefense`／`EnergyResist`／`ArmorDr`、条件式技能加值、每轮命中效果（需求 581 第 4 部分后半、第 6、7 组）、龙屍採集与龙皮甲免疫能量（需求 584 的 a、c）。需求 580、581、584、ApiLevel 294 |
| 293 | 需求 576（专长先决「阵营」，只 PnP）：feat.2da 选填栏 `ForkAlign`，写允许的阵营，`;` 隔开、任一个符合就行：阵营代码 LG LN LE NG N NE CG CN CE，或一侧 GOOD EVIL LAWFUL CHAOTIC，或「不是那一侧」NONGOOD NONEVIL NONLAWFUL NONCHAOTIC（任一善良阵营＝`GOOD`；一栏里的词是「或」，同时要求两条（守序且非邪恶）写不了，要写成具体阵营代码 `LG;LN`）。选专长的当下检查（升级面板、建角都走专长先决检查），已有之后阵营变了不收回；经典规则不管。C# `ForkDeity.AlignmentAllowed`。需求 576、ApiLevel 293（291、292 留给 J6 的客户端行）|
| 293 | 需求 553 第一级（只画面，客户端）：整模外观（appearance.2da MODELTYPE F）的骨架里有 rhand2、lhand2 节点时（四臂种族），主手、副手武器的外观也在那里再挂一份；盾牌挂 lforearm2。没有这些节点的模型、没拿武器的手都不变。不增加攻击次数，规则面不变。第二级（多两个装备格）等 J3 定格式。需求 553 |
| 292 | 需求 549、554 客户端：升级窗口的职业卡（levelup-data 的 classes）多一个 choice：没有该职业等级、也还没选的模板职业（Variants 的种类，kind＝template，options）和元素职业（教团与元素，kind＝element，sects），选好前不出现的就是 null。请求 class-choice-pick {class, kind, option 或 sect＋element} 做选定，服务端回一份新的 levelup-data。客户端点职业卡时弹出选色／选教团元素的小窗。没有新脚本函数，不影响存档。需求 549、554 |
| 291 | 需求 552 客户端：法术书（法术列表数据 spellbook）里有拟似领域的职业多一块 pseudoDomain：每环剩下的领域位、每个领域各环的法术（点一下施放，已知不已知都行）、玩家可选的领域；请求 pseudodomain-choose {class, domains} 写回生物字符串 OW_PSDOM_<职业行号>（只收这职业给得起的领域、不超过 fork_pseudodomain 的 Pick 栏，默认 2，自带的与变体给的不算选）。客户端是法术书里的「领域法术」卡。没有新脚本函数，不影响存档。需求 552 |
| 290 | 需求 546（A4 寻路到别的区域、说出该做的动作，PHB 第 225 页、CAd 第 43 页）：`OpenWinter.PathAction`（下一步是走路、开门、解锁还是攀爬，-1 无路）、`OpenWinter.PathActionObject`（那一步所在的门或触发器）；`OpenWinter.DestinationPanel`（打开「去哪里」清单：角色所在区域与去过的区域里的出口与有地图注记的地标，最近的出口标出来；选了或取消了，对玩家跑指定脚本）、`OpenWinter.DestinationPicked`（选中的位置，取消＝无效位置）、`OpenWinter.NearestExit`（本区域最近的出口，不开清单也能用）。去过的区域沿用 ServerEvents 记在角色身上的那份，不另存。客户端请求 `destination-pick`、通知 `destination-panel` 见 NOTIFY。不影响存档。 |
| 290 | 需求 568（圣物连接核心，只 PnP）：C# `ForkRelic`（`State`、`OpenTier`、`OpenConnection`、`Close`、`Refresh`、`Rest`、`Reservations`）与 `ForkRelicSystem`（每秒重算）。物品本地字符串 `OW_RELIC`（圣物代号，有它才算圣物）、`OW_RELIC_DEITY`（神祇，没有就查 fork_relic 的 Deity）；引擎写的整数 `OW_RELIC_TIER_OPEN`（现在开到第几层）。物品属性的组靠属性标签 `OW_RELIC_BASE`（基础效果：阵营与神差不超过一格才生效）、`OW_RELIC_T1`、`OW_RELIC_T2`（圣物能力：要连接）；没开的组像被压制一样不起作用。连接：`OpenConnection(物品, 层, 职业位置)` 牺牲该层环数的一个神术位（只神术职业；圣武士只 4 环以上），位保留到休息（预备法术不会冲掉，休息清除），清单是生物本地字符串 `OW_RELIC_RESERVE`（`职业位置:环数:物品号` 用 `;` 隔开，随角色存档）；有专长 ZH_TrueBeliever 且角色等级≥层的 MinHD（默认 2×环数−1）则不用牺牲；高层给全部低层。层的环数与等级：物品本地整数 `OW_RELIC_SLOT1`／`OW_RELIC_SLOT2`、`OW_RELIC_MINHD1`／`OW_RELIC_MINHD2`，没有就查 fork_relicpower（Relic、Tier、SlotLevel、MinHD）。状态 `State`：0 关、1 仅基础、2 第一层、3 第二层。状态变了发事件 `OW_ON_RELIC_CHANGE`（ITEM、TIER、STATE；OBJECT_SELF＝持有者）。鉴定：物品本地整数 `OW_LORE_DC`＞0 时，Lore 鉴定改用技能检定（Lore 加值＋d20 不低于 DC）；圣物默认 DC 20，信那位神的减 5。ow_inc：OW_GetRelicState、OW_OpenRelicConnection、OW_CloseRelicConnection；函数 OpenWinter.RelicState、RelicOpen、RelicClose。需求 568、ApiLevel 290 |
| 290 | 需求 568（圣物连接核心，只 PnP）：C# `ForkRelic`（`State`、`OpenTier`、`OpenConnection`、`Close`、`Refresh`、`Rest`、`Reservations`）与 `ForkRelicSystem`（每秒重算）。物品本地字符串 `OW_RELIC`（圣物代号，有它才算圣物）、`OW_RELIC_DEITY`（神祇，没有就查 fork_relic 的 Deity）；引擎写的整数 `OW_RELIC_TIER_OPEN`（现在开到第几层）。物品属性的组靠属性标签 `OW_RELIC_BASE`（基础效果：阵营与神差不超过一格才生效）、`OW_RELIC_T1`、`OW_RELIC_T2`（圣物能力：要连接）；没开的组像被压制一样不起作用。连接：`OpenConnection(物品, 层, 职业位置)` 牺牲该层环数的一个神术位（只神术职业；圣武士只 4 环以上），位保留到休息（预备法术不会冲掉，休息清除），清单是生物本地字符串 `OW_RELIC_RESERVE`（`职业位置:环数:物品号` 用 `;` 隔开，随角色存档）；有专长 ZH_TrueBeliever 且角色等级≥层的 MinHD（默认 2×环数−1）则不用牺牲；高层给全部低层。层的环数与等级：物品本地整数 `OW_RELIC_SLOT1`／`OW_RELIC_SLOT2`、`OW_RELIC_MINHD1`／`OW_RELIC_MINHD2`，没有就查 fork_relicpower（Relic、Tier、SlotLevel、MinHD）。状态 `State`：0 关、1 仅基础、2 第一层、3 第二层。状态变了发事件 `OW_ON_RELIC_CHANGE`（ITEM、TIER、STATE；OBJECT_SELF＝持有者）。鉴定：物品本地整数 `OW_LORE_DC`＞0 时，Lore 鉴定改用技能检定（Lore 加值＋d20 不低于 DC）；圣物默认 DC 20，信那位神的减 5。ow_inc：OW_GetRelicState、OW_OpenRelicConnection、OW_CloseRelicConnection；函数 OpenWinter.RelicState、RelicOpen、RelicClose。真实信者每日一次 +2 洞察豁免：PnP 下有专长 ZH_TrueBeliever 的玩家角色，每个游戏日得到一个一次性豁免加值效果（ForkOnceEffect.SaveOnce(2)，花在第一个它能变成通过的豁免上；昨天没用掉的会收走，不叠）；生物本地整数 OW_TB_DAY 记哪天给过，效果的第三个字符串 OW_TRUE_BELIEVER 作标记；每 6 秒看一次。需求 568、ApiLevel 290 |
| 289 | 需求 569（神祇与阵营，共用）与 553：①新表 `fork_deity`（Deity、Align、Pantheon、Name）：Deity 写法同 `fork_deitydomain`（别名 `\|`，不分大小写），Align＝LG LN LE NG N NE CG CN CE；C# `ForkDeity.Find／AlignmentOf／Distance／Near／All`；`Distance`＝生物阵营与神祇阵营在九宫格上沿格线的步数（斜角不算一步，0 同、1 相邻，不认得的神祇 -1）；先决类型 `DEITY_NEAR`（ReqParam1＝神祇名，空＝角色自己的神祇；差不超过一格才合格，NPC 免）；ow_inc：OW_GetDeityAlignment、OW_GetDeityDistance；函数 OpenWinter.DeityAlignment、DeityDistance。资料由资料线一次补全 PHB／FRCS 全部神祇。②先决类型 `DEED` 的 ReqParam1 支持 `甲\|乙`（任一事迹记了就算，553）。需求 569、553、ApiLevel 289 |
| 288 | 需求 567（模板职业，只 PnP）：`fork_templateclass` 两处：①`Template` 可写 `*` 占位（`Lycan*Bear`、Variants `Nat;Acq`＝LycanNatBear、LycanAcqBear）：选的种类代进 `*`，没有 `*` 时照旧接在后面；②`Variants` 的种类可附上限级数 `Acq:2`：这个种类只能到那一级，那一级（它的最后一级）改套这个种类的完整模板，再往上拿被拒（`Refusal`）。阶段列标签照旧 Stage＋种类＋级数（WerAcq1…）。需求 567、ApiLevel 288 |
| 287 | 需求 566（崇善之书超魔，只 PnP）：两个新超魔位元：`ForkMetaMagic.Consecrate`（神善法术，崇善之书 p.42）＝1073741824＋134217728＝1207959552、`Purify`（纯净法术，p.44）＝1073741824＋268435456＝1342177280（一个标志位 `1<<30`，种类放在 Sculpt 形状用的 27–29 位，所以**不能与塑形法术并用**，`AllowsMeta` 会拒绝）。各多用 1 环法术位（`fork_metamagic` 的 Cost 填 1）；哪个专长能准备、哪些法术接受（spells.2da 的 `MetaMagic` 栏要有 `1<<30`＝1073741824 位）都是数据：F 在 `fork_metamagic.2da` 写 Meta＝上面的数、Feat＝专长行、Cost＝1、Name；再在要接受的法术的 `MetaMagic` 栏加 1073741824。引擎做：①施放时法术多「善良」描述符（0x1000，法术抗力／平面魔法／描述符抗性读得到）；②神善法术：法术伤害一半（舍去）改成神圣伤害，另发一个神圣类型的伤害效果（能量抗性与免疫不挡）；③纯净法术：善良目标不受伤、中立目标受半伤（豁免减半的法术成功就是 1/4）、邪恶外域生物伤害骰升一级（引擎只看得到总伤害，照 d6→d8 的比例 ×9/7 近似）。非伤害法术只得到描述符。需求 566、ApiLevel 287 |
| 286 | 需求 561（怪物职业，只 PnP）：`fork_monclass` 加两个选填栏：①`Feats`（feat.2da 行，`;` 隔开）：这一级为止给的专长（和其它栏一样是累计的），引擎每秒（`ForkFeatGifts.Sync`）照生物现在的职业等级对一次，补上缺的、收回这一级不再列的（只收引擎给的，生物本来就有的不动，记在生物字符串 `OW_MONFEATS`）；②`CastLevel`（数字）：这个怪物职业在自己身上的施法者等级，取不超过职业等级的最后一行有填的数；空＝照职业等级全算。翼蛇人这样做：怪物职业在 classes.2da 里给吟游诗人的施法与已知表，每级的 CastLevel 填一半（1 级空→2 级 1，4 级 2…）。施法位、已知法术、法术的施法者等级都照它走。需求 561、ApiLevel 286 |
| 285 | 需求 557 第 2、3 项（疾病、流血，两种规则都有）：①新表 `fork_disease`（Id、Name、Dc、DcSub、Incu、Interval、Cures、Type_1–3/Dam_1–3/Dice_1–3、Script、ScriptIncu、Zero）：疾病效果的整数 0 是疾病编号，表里有这个 Id 就用这一行，没有就用原版 disease.2da 的行（原版照旧）。照 DMG p.292：先强韧豁免才染上，潜伏期（Incu 小时）后每 Interval 小时（默认 24）豁免一次，失败扣能力（永久、超自然），连续成功 Cures 次痊癒（默认 2；0＝豁免治不好，只能移除疾病或照料），移除疾病法术与医疗技能能治；每次豁免失败时跑 Script，潜伏期结束那次跑 ScriptIncu；伤害让某个能力降到最低（3，视为归零）时疾病结束并跑 Zero 脚本（脚本里转化：温迪哥、化为沙尘）。Dc 0＝用效果带的 DC（攻击给的：10＋生命骰一半＋体质调整值）。医疗照料：`OW_TreatDisease` 做一次医疗检定对疾病 DC，下一次每日豁免病人可用这个结果代替豁免（取高）。②流血：`OW_Wound(目标, 每轮点数, 来源)` 附一个伤口效果（标签 `OW_WOUND`），每轮扣这么多点（无视伤害减免与抗性），可叠加；医疗检定 DC 10（医疗技能对病人）或任何治疗效果（治疗术、药水）止住全部；免疫重击的与死者不流血。ow_inc：OW_Infect、OW_TreatDisease、OW_Wound、OW_GetWoundRate、OW_StopWounds；函数 OpenWinter.Infect、TreatDisease、Wound、WoundRate、StopWounds。没有新的玩家看得到的字串。需求 557、ApiLevel 285 |
| 284 | 需求 554（修验者式已知法术限制，两种规则都有）：新表 `fork_elemcaster`（Class、Elements、Opposed）、`fork_elempref`（Class、Level、P0–P9）、`fork_sect`（Class、Label、Name、Elements、S0–S9）、`fork_spellelem`（Spell、Element）。表里有行的职业，玩家选定教团与偏爱元素后（脚本 OW_ChooseElement；生物字符串 `OW_ELEM_<职业行号>`、`OW_SECT_<职业行号>`）：升级选已知法术时自动学会教团在每一环的固定法术（算在该环已知数里、不占选择）、不得选相对元素的法术、该环必须选够 `fork_elempref` 表里的偏爱元素法术数（教团法术不算）；剩下的选择只剩偏爱元素时只列偏爱元素。没选过的角色、重放升级时都不受限。ow_inc：OW_GetElementChoices、OW_ChooseElement；函数 OpenWinter.ElementChoices、OpenWinter.ElementChoose。选教团与元素的画面是客户端的事，没有时 A7 用脚本写。需求 554、ApiLevel 284 |
| 283 | 需求 547／549 尾巴：①领域奖励法术也依书籍开关：领域在某环的法术若印在已关的书里，不再列在可准备的领域法术里（已准备、已有的照常施放）；②模板职业加 `Variants` 栏（`;` 隔开，半龙十色）：第一级前选定种类（生物字符串 `OW_TCLASS_PICK_<职业行号>`，ow_inc：OW_GetTemplateClassChoices、OW_ChooseTemplateClassKind；函数 OpenWinter.TemplateClassChoices、OpenWinter.TemplateClassChoose），第 N 级套 `Stage`＋种类＋N，最后一级套 `Template`＋种类（HalfDragon＋Black＝HalfDragonBlack）；③贝诺巫妖的空级与命匣阶段改走 fork_templateclass（表里没有 519 一行时引擎内置同一行，行为不变）。需求 547、549、ApiLevel 283 |
| 282 | 需求 552（自发施法者的拟似领域，经典／PnP 都有）：新表 `fork_pseudodomain`（Class、Slots、Domains）。表里有行的、不准备法术的职业（术士式：已知法术）：每个能施放的法术环每天多 Slots 个（默认 1）领域法术位；表里的 Domains（domains.2da 行，`;` 隔开）加上玩家自己选的（生物字符串 `OW_PSDOM_<职业行号>`，`;` 隔开，由脚本或选择画面写）、职业变体给的额外领域，这些领域在某环的法术（domains.2da 的 Level_N，PnP 下 fork_dom_pnp 的）施放时才选，不必已知，用这一环的拟似领域位，用掉记在生物整数 `OW_PSDOM_USED_<职业>_<环>`，休息补满；超魔照常抬高所占的环（要对应环还有位）。准备型职业仍用牧师的领域位。没有新脚本函数；法术书画面的「领域法术」分页和剩余数显示没做（客户端）。需求 552、ApiLevel 282 |
| 282 | 需求 552（自发施法者的拟似领域，经典／PnP 都有）：新表 `fork_pseudodomain`（Class、Slots、Domains）。表里有行的、不准备法术的职业（术士式：已知法术）：每个能施放的法术环每天多 Slots 个（默认 1）领域法术位；表里的 Domains（domains.2da 行，`;` 隔开）加上玩家自己选的（生物字符串 `OW_PSDOM_<职业行号>`，`;` 隔开，由脚本或选择画面写）、职业变体给的额外领域，这些领域在某环的法术（domains.2da 的 Level_N，PnP 下 fork_dom_pnp 的）施放时才选，不必已知，用这一环的拟似领域位，用掉记在生物整数 `OW_PSDOM_USED_<职业>_<环>`，休息补满；超魔照常抬高所占的环（要对应环还有位）。准备型职业仍用牧师的领域位。没有新脚本函数；法术书画面的「领域法术」分页和剩余数显示没做（客户端）。需求 552、ApiLevel 282 |
| 282 | 需求 552（自发施法者的拟似领域，经典／PnP 都有）：新表 `fork_pseudodomain`（Class、Slots、Domains）。表里有行的、不准备法术的职业（术士式：已知法术）：每个能施放的法术环每天多 Slots 个（默认 1）领域法术位；表里的 Domains（domains.2da 行，`;` 隔开）加上玩家自己选的（生物字符串 `OW_PSDOM_<职业行号>`，`;` 隔开，由脚本或选择画面写）、职业变体给的额外领域，这些领域在某环的法术（domains.2da 的 Level_N，PnP 下 fork_dom_pnp 的）施放时才选，不必已知，用这一环的拟似领域位，用掉记在生物整数 `OW_PSDOM_USED_<职业>_<环>`，休息补满；超魔照常抬高所占的环（要对应环还有位）。准备型职业仍用牧师的领域位。没有新脚本函数；法术书画面的「领域法术」分页和剩余数显示没做（客户端）。需求 552、ApiLevel 282 |
| 282 | 需求 552（自发施法者的拟似领域，经典／PnP 都有）：新表 `fork_pseudodomain`（Class、Slots、Domains）。表里有行的、不准备法术的职业（术士式：已知法术）：每个能施放的法术环每天多 Slots 个（默认 1）领域法术位；表里的 Domains（domains.2da 行，`;` 隔开）加上玩家自己选的（生物字符串 `OW_PSDOM_<职业行号>`，`;` 隔开，由脚本或选择画面写）、职业变体给的额外领域，这些领域在某环的法术（domains.2da 的 Level_N，PnP 下 fork_dom_pnp 的）施放时才选，不必已知，用这一环的拟似领域位，用掉记在生物整数 `OW_PSDOM_USED_<职业>_<环>`，休息补满；超魔照常抬高所占的环（要对应环还有位）。准备型职业仍用牧师的领域位。没有新脚本函数；法术书画面的「领域法术」分页和剩余数显示没做（客户端）。需求 552、ApiLevel 282 |
| 282 | 需求 552（自发施法者的拟似领域，经典／PnP 都有）：新表 `fork_pseudodomain`（Class、Slots、Domains）。表里有行的、不准备法术的职业（术士式：已知法术）：每个能施放的法术环每天多 Slots 个（默认 1）领域法术位；表里的 Domains（domains.2da 行，`;` 隔开）加上玩家自己选的（生物字符串 `OW_PSDOM_<职业行号>`，`;` 隔开，由脚本或选择画面写）、职业变体给的额外领域，这些领域在某环的法术（domains.2da 的 Level_N，PnP 下 fork_dom_pnp 的）施放时才选，不必已知，用这一环的拟似领域位，用掉记在生物整数 `OW_PSDOM_USED_<职业>_<环>`，休息补满；超魔照常抬高所占的环（要对应环还有位）。准备型职业仍用牧师的领域位。没有新脚本函数；法术书画面的「领域法术」分页和剩余数显示没做（客户端）。需求 552、ApiLevel 282 |
| 282 | 需求 552（自发施法者的拟似领域，经典／PnP 都有）：新表 `fork_pseudodomain`（Class、Slots、Domains）。表里有行的、不准备法术的职业（术士式：已知法术）：每个能施放的法术环每天多 Slots 个（默认 1）领域法术位；表里的 Domains（domains.2da 行，`;` 隔开）加上玩家自己选的（生物字符串 `OW_PSDOM_<职业行号>`，`;` 隔开，由脚本或选择画面写）、职业变体给的额外领域，这些领域在某环的法术（domains.2da 的 Level_N，PnP 下 fork_dom_pnp 的）施放时才选，不必已知，用这一环的拟似领域位，用掉记在生物整数 `OW_PSDOM_USED_<职业>_<环>`，休息补满；超魔照常抬高所占的环（要对应环还有位）。准备型职业仍用牧师的领域位。没有新脚本函数；法术书画面的「领域法术」分页和剩余数显示没做（客户端）。需求 552、ApiLevel 282 |
| 282 | 需求 552（自发施法者的拟似领域，经典／PnP 都有）：新表 `fork_pseudodomain`（Class、Slots、Domains）。表里有行的、不准备法术的职业（术士式：已知法术）：每个能施放的法术环每天多 Slots 个（默认 1）领域法术位；表里的 Domains（domains.2da 行，`;` 隔开）加上玩家自己选的（生物字符串 `OW_PSDOM_<职业行号>`，`;` 隔开，由脚本或选择画面写）、职业变体给的额外领域，这些领域在某环的法术（domains.2da 的 Level_N，PnP 下 fork_dom_pnp 的）施放时才选，不必已知，用这一环的拟似领域位，用掉记在生物整数 `OW_PSDOM_USED_<职业>_<环>`，休息补满；超魔照常抬高所占的环（要对应环还有位）。准备型职业仍用牧师的领域位。没有新脚本函数；法术书画面的「领域法术」分页和剩余数显示没做（客户端）。需求 552、ApiLevel 282 |
| 281 | 需求 551（事迹记账，职业先决「做过某事」）：新表 `fork_deed`（Deed、Event、Param、Count、Party、Area、Text），先决种类新增 `DEED`（ReqParam1＝Deed 标签），记在角色与外皮的 `ZH_DEED_<标签>`＝1（同 ForkDeeds）。Event：`Script`（脚本调 `OW_DeedDone(oPC,"标签")`）、`KillType`（杀死符合 Param 的生物）、`KillCR`（同，可只写挑战等级）、`FightType`（符合的生物伤到玩家或被玩家伤到）、`SaveFail`（玩家对 Param 的豁免类型豁免失败，如 fear）、`HoardValue`（身上金币加物品价值≥Param gp，吞食由脚本做）。Param 的生物条件用 `;` 连起来全要成立：`type:outsider`、`evil`／`align:evil`、`outsider:evil`、`race:7,8`、`appearance:413,414`、`tag:前缀`、数字或 `cr:10`。Count 次数；Party＞0 时队伍（含随从）不超过这个数，在场（Area＝1 要同区域）的队友也算；0 只算本人。只管玩家角色。新函数 OpenWinter.DeedDone、OpenWinter.DeedHas（ow_inc：OW_DeedDone、OW_HasDeed）。需求 551、ApiLevel 281 |
| 281 | 需求 551（事迹记账，职业先决「做过某事」）：新表 `fork_deed`（Deed、Event、Param、Count、Party、Area、Text），先决种类新增 `DEED`（ReqParam1＝Deed 标签），记在角色与外皮的 `ZH_DEED_<标签>`＝1（同 ForkDeeds）。Event：`Script`（脚本调 `OW_DeedDone(oPC,"标签")`）、`KillType`（杀死符合 Param 的生物）、`KillCR`（同，可只写挑战等级）、`FightType`（符合的生物伤到玩家或被玩家伤到）、`SaveFail`（玩家对 Param 的豁免类型豁免失败，如 fear）、`HoardValue`（身上金币加物品价值≥Param gp，吞食由脚本做）。Param 的生物条件用 `;` 连起来全要成立：`type:outsider`、`evil`／`align:evil`、`outsider:evil`、`race:7,8`、`appearance:413,414`、`tag:前缀`、数字或 `cr:10`。Count 次数；Party＞0 时队伍（含随从）不超过这个数，在场（Area＝1 要同区域）的队友也算；0 只算本人。只管玩家角色。新函数 OpenWinter.DeedDone、OpenWinter.DeedHas（ow_inc：OW_DeedDone、OW_HasDeed）。需求 551、ApiLevel 281 |
| 281 | 需求 551（事迹记账，职业先决「做过某事」）：新表 `fork_deed`（Deed、Event、Param、Count、Party、Area、Text），先决种类新增 `DEED`（ReqParam1＝Deed 标签），记在角色与外皮的 `ZH_DEED_<标签>`＝1（同 ForkDeeds）。Event：`Script`（脚本调 `OW_DeedDone(oPC,"标签")`）、`KillType`（杀死符合 Param 的生物）、`KillCR`（同，可只写挑战等级）、`FightType`（符合的生物伤到玩家或被玩家伤到）、`SaveFail`（玩家对 Param 的豁免类型豁免失败，如 fear）、`HoardValue`（身上金币加物品价值≥Param gp，吞食由脚本做）。Param 的生物条件用 `;` 连起来全要成立：`type:outsider`、`evil`／`align:evil`、`outsider:evil`、`race:7,8`、`appearance:413,414`、`tag:前缀`、数字或 `cr:10`。Count 次数；Party＞0 时队伍（含随从）不超过这个数，在场（Area＝1 要同区域）的队友也算；0 只算本人。只管玩家角色。新函数 OpenWinter.DeedDone、OpenWinter.DeedHas（ow_inc：OW_DeedDone、OW_HasDeed）。需求 551、ApiLevel 281 |
| 281 | 需求 551（事迹记账，职业先决「做过某事」）：新表 `fork_deed`（Deed、Event、Param、Count、Party、Area、Text），先决种类新增 `DEED`（ReqParam1＝Deed 标签），记在角色与外皮的 `ZH_DEED_<标签>`＝1（同 ForkDeeds）。Event：`Script`（脚本调 `OW_DeedDone(oPC,"标签")`）、`KillType`（杀死符合 Param 的生物）、`KillCR`（同，可只写挑战等级）、`FightType`（符合的生物伤到玩家或被玩家伤到）、`SaveFail`（玩家对 Param 的豁免类型豁免失败，如 fear）、`HoardValue`（身上金币加物品价值≥Param gp，吞食由脚本做）。Param 的生物条件用 `;` 连起来全要成立：`type:outsider`、`evil`／`align:evil`、`outsider:evil`、`race:7,8`、`appearance:413,414`、`tag:前缀`、数字或 `cr:10`。Count 次数；Party＞0 时队伍（含随从）不超过这个数，在场（Area＝1 要同区域）的队友也算；0 只算本人。只管玩家角色。新函数 OpenWinter.DeedDone、OpenWinter.DeedHas（ow_inc：OW_DeedDone、OW_HasDeed）。需求 551、ApiLevel 281 |
| 281 | 需求 551（事迹记账，职业先决「做过某事」）：新表 `fork_deed`（Deed、Event、Param、Count、Party、Area、Text），先决种类新增 `DEED`（ReqParam1＝Deed 标签），记在角色与外皮的 `ZH_DEED_<标签>`＝1（同 ForkDeeds）。Event：`Script`（脚本调 `OW_DeedDone(oPC,"标签")`）、`KillType`（杀死符合 Param 的生物）、`KillCR`（同，可只写挑战等级）、`FightType`（符合的生物伤到玩家或被玩家伤到）、`SaveFail`（玩家对 Param 的豁免类型豁免失败，如 fear）、`HoardValue`（身上金币加物品价值≥Param gp，吞食由脚本做）。Param 的生物条件用 `;` 连起来全要成立：`type:outsider`、`evil`／`align:evil`、`outsider:evil`、`race:7,8`、`appearance:413,414`、`tag:前缀`、数字或 `cr:10`。Count 次数；Party＞0 时队伍（含随从）不超过这个数，在场（Area＝1 要同区域）的队友也算；0 只算本人。只管玩家角色。新函数 OpenWinter.DeedDone、OpenWinter.DeedHas（ow_inc：OW_DeedDone、OW_HasDeed）。需求 551、ApiLevel 281 |
| 281 | 需求 551（事迹记账，职业先决「做过某事」）：新表 `fork_deed`（Deed、Event、Param、Count、Party、Area、Text），先决种类新增 `DEED`（ReqParam1＝Deed 标签），记在角色与外皮的 `ZH_DEED_<标签>`＝1（同 ForkDeeds）。Event：`Script`（脚本调 `OW_DeedDone(oPC,"标签")`）、`KillType`（杀死符合 Param 的生物）、`KillCR`（同，可只写挑战等级）、`FightType`（符合的生物伤到玩家或被玩家伤到）、`SaveFail`（玩家对 Param 的豁免类型豁免失败，如 fear）、`HoardValue`（身上金币加物品价值≥Param gp，吞食由脚本做）。Param 的生物条件用 `;` 连起来全要成立：`type:outsider`、`evil`／`align:evil`、`outsider:evil`、`race:7,8`、`appearance:413,414`、`tag:前缀`、数字或 `cr:10`。Count 次数；Party＞0 时队伍（含随从）不超过这个数，在场（Area＝1 要同区域）的队友也算；0 只算本人。只管玩家角色。新函数 OpenWinter.DeedDone、OpenWinter.DeedHas（ow_inc：OW_DeedDone、OW_HasDeed）。需求 551、ApiLevel 281 |
| 281 | 需求 551（事迹记账，职业先决「做过某事」）：新表 `fork_deed`（Deed、Event、Param、Count、Party、Area、Text），先决种类新增 `DEED`（ReqParam1＝Deed 标签），记在角色与外皮的 `ZH_DEED_<标签>`＝1（同 ForkDeeds）。Event：`Script`（脚本调 `OW_DeedDone(oPC,"标签")`）、`KillType`（杀死符合 Param 的生物）、`KillCR`（同，可只写挑战等级）、`FightType`（符合的生物伤到玩家或被玩家伤到）、`SaveFail`（玩家对 Param 的豁免类型豁免失败，如 fear）、`HoardValue`（身上金币加物品价值≥Param gp，吞食由脚本做）。Param 的生物条件用 `;` 连起来全要成立：`type:outsider`、`evil`／`align:evil`、`outsider:evil`、`race:7,8`、`appearance:413,414`、`tag:前缀`、数字或 `cr:10`。Count 次数；Party＞0 时队伍（含随从）不超过这个数，在场（Area＝1 要同区域）的队友也算；0 只算本人。只管玩家角色。新函数 OpenWinter.DeedDone、OpenWinter.DeedHas（ow_inc：OW_DeedDone、OW_HasDeed）。需求 551、ApiLevel 281 |
| 281 | 需求 542（龙卷风漏斗，只 PnP）：`ForkRandomWeather` 的龙卷风（天气本身，或雷暴带来的那一阵）持续期间，区域里有一个标签 `OW_TORNADO` 的置放物（漏斗）：随机位置，顺着风向（`OW_WIND_DIR`）以约 30 英里／时（13.4 米／秒）直线前进，出了区域边界从另一边进来，龙卷风结束就拿掉；吸力、卷入范围、速度、外观由新表 `fork_tornado` 第一行定。吸人、卷人是 `ForkWindSystem` 的事（G3）。 |
| 280 | 需求 549（模板职业：一级一级拿到模板，只 PnP 且用新模板）：新表 `fork_templateclass`（Class、Template、Levels、Stage、Empty、GateLocal、GateFrom）。该职业每升一级：套 fork_template 里标签 `Stage`＋级数 的阶段列并拿掉前一级的，最后一级改套完整模板 `Template`；一级照模板的 CanTake（种族、类型、阵营、互斥），已有这个完整模板的不能拿，后面几级不再问；`Empty`（默认 1）＝这职业的级不给生命骰、生命值、技能点、专长（取代贝诺巫妖寫死的那套，攻击与豁免照 classes.2da 的表）；`GateLocal`／`GateFrom`＝生物整数要先达到已有级数才能拿下一级（巫妖命匣阶段）。职业给的模板不再另算 TemplateLA（级数本身就是调整）。阶段列写 Kind 4：不进手册模板一览、template-pick 也不列出。降级退回上一阶段。没有新脚本函数。需求 549、ApiLevel 280 |
| 280 | 需求 549（模板职业：一级一级拿到模板，只 PnP 且用新模板）：新表 `fork_templateclass`（Class、Template、Levels、Stage、Empty、GateLocal、GateFrom）。该职业每升一级：套 fork_template 里标签 `Stage`＋级数 的阶段列并拿掉前一级的，最后一级改套完整模板 `Template`；一级照模板的 CanTake（种族、类型、阵营、互斥），已有这个完整模板的不能拿，后面几级不再问；`Empty`（默认 1）＝这职业的级不给生命骰、生命值、技能点、专长（取代贝诺巫妖寫死的那套，攻击与豁免照 classes.2da 的表）；`GateLocal`／`GateFrom`＝生物整数要先达到已有级数才能拿下一级（巫妖命匣阶段）。职业给的模板不再另算 TemplateLA（级数本身就是调整）。阶段列写 Kind 4：不进手册模板一览、template-pick 也不列出。降级退回上一阶段。没有新脚本函数。需求 549、ApiLevel 280 |
| 280 | 需求 549（模板职业：一级一级拿到模板，只 PnP 且用新模板）：新表 `fork_templateclass`（Class、Template、Levels、Stage、Empty、GateLocal、GateFrom）。该职业每升一级：套 fork_template 里标签 `Stage`＋级数 的阶段列并拿掉前一级的，最后一级改套完整模板 `Template`；一级照模板的 CanTake（种族、类型、阵营、互斥），已有这个完整模板的不能拿，后面几级不再问；`Empty`（默认 1）＝这职业的级不给生命骰、生命值、技能点、专长（取代贝诺巫妖寫死的那套，攻击与豁免照 classes.2da 的表）；`GateLocal`／`GateFrom`＝生物整数要先达到已有级数才能拿下一级（巫妖命匣阶段）。职业给的模板不再另算 TemplateLA（级数本身就是调整）。阶段列写 Kind 4：不进手册模板一览、template-pick 也不列出。降级退回上一阶段。没有新脚本函数。需求 549、ApiLevel 280 |
| 280 | 需求 549（模板职业：一级一级拿到模板，只 PnP 且用新模板）：新表 `fork_templateclass`（Class、Template、Levels、Stage、Empty、GateLocal、GateFrom）。该职业每升一级：套 fork_template 里标签 `Stage`＋级数 的阶段列并拿掉前一级的，最后一级改套完整模板 `Template`；一级照模板的 CanTake（种族、类型、阵营、互斥），已有这个完整模板的不能拿，后面几级不再问；`Empty`（默认 1）＝这职业的级不给生命骰、生命值、技能点、专长（取代贝诺巫妖寫死的那套，攻击与豁免照 classes.2da 的表）；`GateLocal`／`GateFrom`＝生物整数要先达到已有级数才能拿下一级（巫妖命匣阶段）。职业给的模板不再另算 TemplateLA（级数本身就是调整）。阶段列写 Kind 4：不进手册模板一览、template-pick 也不列出。降级退回上一阶段。没有新脚本函数。需求 549、ApiLevel 280 |
| 280 | 需求 549（模板职业：一级一级拿到模板，只 PnP 且用新模板）：新表 `fork_templateclass`（Class、Template、Levels、Stage、Empty、GateLocal、GateFrom）。该职业每升一级：套 fork_template 里标签 `Stage`＋级数 的阶段列并拿掉前一级的，最后一级改套完整模板 `Template`；一级照模板的 CanTake（种族、类型、阵营、互斥），已有这个完整模板的不能拿，后面几级不再问；`Empty`（默认 1）＝这职业的级不给生命骰、生命值、技能点、专长（取代贝诺巫妖寫死的那套，攻击与豁免照 classes.2da 的表）；`GateLocal`／`GateFrom`＝生物整数要先达到已有级数才能拿下一级（巫妖命匣阶段）。职业给的模板不再另算 TemplateLA（级数本身就是调整）。阶段列写 Kind 4：不进手册模板一览、template-pick 也不列出。降级退回上一阶段。没有新脚本函数。需求 549、ApiLevel 280 |
| 280 | 需求 549（模板职业：一级一级拿到模板，只 PnP 且用新模板）：新表 `fork_templateclass`（Class、Template、Levels、Stage、Empty、GateLocal、GateFrom）。该职业每升一级：套 fork_template 里标签 `Stage`＋级数 的阶段列并拿掉前一级的，最后一级改套完整模板 `Template`；一级照模板的 CanTake（种族、类型、阵营、互斥），已有这个完整模板的不能拿，后面几级不再问；`Empty`（默认 1）＝这职业的级不给生命骰、生命值、技能点、专长（取代贝诺巫妖寫死的那套，攻击与豁免照 classes.2da 的表）；`GateLocal`／`GateFrom`＝生物整数要先达到已有级数才能拿下一级（巫妖命匣阶段）。职业给的模板不再另算 TemplateLA（级数本身就是调整）。阶段列写 Kind 4：不进手册模板一览、template-pick 也不列出。降级退回上一阶段。没有新脚本函数。需求 549、ApiLevel 280 |
| 280 | 需求 549（模板职业：一级一级拿到模板，只 PnP 且用新模板）：新表 `fork_templateclass`（Class、Template、Levels、Stage、Empty、GateLocal、GateFrom）。该职业每升一级：套 fork_template 里标签 `Stage`＋级数 的阶段列并拿掉前一级的，最后一级改套完整模板 `Template`；一级照模板的 CanTake（种族、类型、阵营、互斥），已有这个完整模板的不能拿，后面几级不再问；`Empty`（默认 1）＝这职业的级不给生命骰、生命值、技能点、专长（取代贝诺巫妖寫死的那套，攻击与豁免照 classes.2da 的表）；`GateLocal`／`GateFrom`＝生物整数要先达到已有级数才能拿下一级（巫妖命匣阶段）。职业给的模板不再另算 TemplateLA（级数本身就是调整）。阶段列写 Kind 4：不进手册模板一览、template-pick 也不列出。降级退回上一阶段。没有新脚本函数。需求 549、ApiLevel 280 |
| 280 | 需求 535（原生系统开着时跳过被取代的 PRC 脚本）：`fork_system` 增选填栏 `PrcScripts`（脚本名用 ; 分），那个系统的新版开着（只 PnP）时，引擎按名字跑这些脚本（ExecuteScript、专长与法术脚本都算）一律略过，新版没开或经典规则照跑；`fork_bodymod` 增选填栏 `ForkSystemOnly`（同 classes.2da：`CODE` 只新版、`!CODE` 只 PRC8 版）让某列只在一个版本下算。本轮攻击／伤害加值不需新接口：用 `OW_Grant`（项目 Attack／Damage，可带条件）加上，到时 `OW_Grant` 给 0 或 `Revoke` 收回。 |
| 280 | 需求 539（K3 模板补栏第二轮，只 PnP，`fork_template` 再多八个选填列）：`NatACMin`（天生护甲补到至少这么多）、`NatACClear`＋`DeflectCha`（天生护甲清掉，改取魅力调整值当偏斜加值）、`FlySpeed`（尺，或 `land`＝陆地速度，取较高）＋`FlyManeuver`（clumsy 到 perfect 或 1–5，取较好）、`RegenBelow`（百分比：快速医疗只在生命值低于这个比例时有效）、`Align` 认 lawful／chaotic／balanced（守序混乱轴，同一轴内任一、两轴都要符合）、`TypeUnless`（这些类型的生物套 `Type` 不改类型）。新的生物变量记在变量表。 |
| 279 | 需求 548（灵晶传送，XPH p.22）：新函数 OpenWinter.LinkedCrystal、OpenWinter.JumpToCrystal（ow_inc：`OW_GetLinkedCrystal(主人)` 回主人还连着的灵晶——活着、同一区域、在连结距离内（默认一英里，或灵晶自己设的连结距离），灵晶留在别处也算——否则 OBJECT_INVALID；`OW_JumpToCrystal(主人)` 把主人先清掉动作再传到灵晶所在处，回 1 传了、0 没有连着的灵晶）。能不能传、花不花力量点、一天几次，由脚本自己定、自己查 PnP。需求 548、ApiLevel 279 |
| 279 | 需求 548（灵晶传送，XPH p.22）：新函数 OpenWinter.LinkedCrystal、OpenWinter.JumpToCrystal（ow_inc：`OW_GetLinkedCrystal(主人)` 回主人还连着的灵晶——活着、同一区域、在连结距离内（默认一英里，或灵晶自己设的连结距离），灵晶留在别处也算——否则 OBJECT_INVALID；`OW_JumpToCrystal(主人)` 把主人先清掉动作再传到灵晶所在处，回 1 传了、0 没有连着的灵晶）。能不能传、花不花力量点、一天几次，由脚本自己定、自己查 PnP。需求 548、ApiLevel 279 |
| 279 | 需求 548（灵晶传送，XPH p.22）：新函数 OpenWinter.LinkedCrystal、OpenWinter.JumpToCrystal（ow_inc：`OW_GetLinkedCrystal(主人)` 回主人还连着的灵晶——活着、同一区域、在连结距离内（默认一英里，或灵晶自己设的连结距离），灵晶留在别处也算——否则 OBJECT_INVALID；`OW_JumpToCrystal(主人)` 把主人先清掉动作再传到灵晶所在处，回 1 传了、0 没有连着的灵晶）。能不能传、花不花力量点、一天几次，由脚本自己定、自己查 PnP。需求 548、ApiLevel 279 |
| 279 | 需求 548（灵晶传送，XPH p.22）：新函数 OpenWinter.LinkedCrystal、OpenWinter.JumpToCrystal（ow_inc：`OW_GetLinkedCrystal(主人)` 回主人还连着的灵晶——活着、同一区域、在连结距离内（默认一英里，或灵晶自己设的连结距离），灵晶留在别处也算——否则 OBJECT_INVALID；`OW_JumpToCrystal(主人)` 把主人先清掉动作再传到灵晶所在处，回 1 传了、0 没有连着的灵晶）。能不能传、花不花力量点、一天几次，由脚本自己定、自己查 PnP。需求 548、ApiLevel 279 |
| 279 | 需求 548（灵晶传送，XPH p.22）：新函数 OpenWinter.LinkedCrystal、OpenWinter.JumpToCrystal（ow_inc：`OW_GetLinkedCrystal(主人)` 回主人还连着的灵晶——活着、同一区域、在连结距离内（默认一英里，或灵晶自己设的连结距离），灵晶留在别处也算——否则 OBJECT_INVALID；`OW_JumpToCrystal(主人)` 把主人先清掉动作再传到灵晶所在处，回 1 传了、0 没有连着的灵晶）。能不能传、花不花力量点、一天几次，由脚本自己定、自己查 PnP。需求 548、ApiLevel 279 |
| 279 | 需求 548（灵晶传送，XPH p.22）：新函数 OpenWinter.LinkedCrystal、OpenWinter.JumpToCrystal（ow_inc：`OW_GetLinkedCrystal(主人)` 回主人还连着的灵晶——活着、同一区域、在连结距离内（默认一英里，或灵晶自己设的连结距离），灵晶留在别处也算——否则 OBJECT_INVALID；`OW_JumpToCrystal(主人)` 把主人先清掉动作再传到灵晶所在处，回 1 传了、0 没有连着的灵晶）。能不能传、花不花力量点、一天几次，由脚本自己定、自己查 PnP。需求 548、ApiLevel 279 |
| 279 | 需求 548（灵晶传送，XPH p.22）：新函数 OpenWinter.LinkedCrystal、OpenWinter.JumpToCrystal（ow_inc：`OW_GetLinkedCrystal(主人)` 回主人还连着的灵晶——活着、同一区域、在连结距离内（默认一英里，或灵晶自己设的连结距离），灵晶留在别处也算——否则 OBJECT_INVALID；`OW_JumpToCrystal(主人)` 把主人先清掉动作再传到灵晶所在处，回 1 传了、0 没有连着的灵晶）。能不能传、花不花力量点、一天几次，由脚本自己定、自己查 PnP。需求 548、ApiLevel 279 |
| 279 | 需求 536（K3 第三批模板：半巨魔、圣者、诅咒者、黑暗生物，只 PnP，`fork_template` 再多七个选填列）：`SpeedAdd`（地面与飞行速度加几尺）、`Rend`／`RendStr`（撕扯：按体型 `3=2d4;4=2d6` 写的伤害骰，两爪都中后的力量加值，写进生物的撕扯变量，拿掉模板时收回）、`Immune` 写 `polymorph`／`petrify` 就不会被变形、石化（接龙的保持原形）、`Madness`（`Wis:2:5`：属性这么低以下的生物每轮有百分之几被迷糊一轮）、`RemoveDC`（`10+HD`：魔法只在检定够这个 DC 才能拿掉模板，C# `ForkTemplates.TryRemoveByMagic`）、`RegenPerHD`／`RegenMax`（再生按生命骰：每骰几点，上限），`Regen`、`DRBypass` 也可分段（`magic@4,evil@12`），`ForceAlign` 可写守序混乱轴（`chaotic;neutral`），拿掉时只在没再改过的情况下还回。新的生物变量记在变量表。 |
| 278 | 需求 547（法术与领域依书籍开关）：新表 `fork_books`（Book、NameStrRef、Default：0＝默认关）与 `fork_spellbook`（Kind＝spell／domain、Row、Book、Page，P 填）。关掉的书：其法术不进可学清单（升级／法术书／术士吟游诗人选法术、卷轴抄写），其领域不能选；已会的不受影响，一个法术若有别的开着的书也印着它就照样开。书的开关存在模组字符串 `OW_BOOKS`（`+CODE;-CODE`），宿主用 `World.ChooseBook/ChooseBooks`，换模组与读档沿用。经典、PnP 都生效。没有新脚本函数。需求 547、ApiLevel 278 |
| 278 | 需求 547（法术与领域依书籍开关）：新表 `fork_books`（Book、NameStrRef、Default：0＝默认关）与 `fork_spellbook`（Kind＝spell／domain、Row、Book、Page，P 填）。关掉的书：其法术不进可学清单（升级／法术书／术士吟游诗人选法术、卷轴抄写），其领域不能选；已会的不受影响，一个法术若有别的开着的书也印着它就照样开。书的开关存在模组字符串 `OW_BOOKS`（`+CODE;-CODE`），宿主用 `World.ChooseBook/ChooseBooks`，换模组与读档沿用。经典、PnP 都生效。没有新脚本函数。需求 547、ApiLevel 278 |
| 278 | 需求 547（法术与领域依书籍开关）：新表 `fork_books`（Book、NameStrRef、Default：0＝默认关）与 `fork_spellbook`（Kind＝spell／domain、Row、Book、Page，P 填）。关掉的书：其法术不进可学清单（升级／法术书／术士吟游诗人选法术、卷轴抄写），其领域不能选；已会的不受影响，一个法术若有别的开着的书也印着它就照样开。书的开关存在模组字符串 `OW_BOOKS`（`+CODE;-CODE`），宿主用 `World.ChooseBook/ChooseBooks`，换模组与读档沿用。经典、PnP 都生效。没有新脚本函数。需求 547、ApiLevel 278 |
| 278 | 需求 547（法术与领域依书籍开关）：新表 `fork_books`（Book、NameStrRef、Default：0＝默认关）与 `fork_spellbook`（Kind＝spell／domain、Row、Book、Page，P 填）。关掉的书：其法术不进可学清单（升级／法术书／术士吟游诗人选法术、卷轴抄写），其领域不能选；已会的不受影响，一个法术若有别的开着的书也印着它就照样开。书的开关存在模组字符串 `OW_BOOKS`（`+CODE;-CODE`），宿主用 `World.ChooseBook/ChooseBooks`，换模组与读档沿用。经典、PnP 都生效。没有新脚本函数。需求 547、ApiLevel 278 |
| 278 | 需求 547（法术与领域依书籍开关）：新表 `fork_books`（Book、NameStrRef、Default：0＝默认关）与 `fork_spellbook`（Kind＝spell／domain、Row、Book、Page，P 填）。关掉的书：其法术不进可学清单（升级／法术书／术士吟游诗人选法术、卷轴抄写），其领域不能选；已会的不受影响，一个法术若有别的开着的书也印着它就照样开。书的开关存在模组字符串 `OW_BOOKS`（`+CODE;-CODE`），宿主用 `World.ChooseBook/ChooseBooks`，换模组与读档沿用。经典、PnP 都生效。没有新脚本函数。需求 547、ApiLevel 278 |
| 278 | 需求 547（法术与领域依书籍开关）：新表 `fork_books`（Book、NameStrRef、Default：0＝默认关）与 `fork_spellbook`（Kind＝spell／domain、Row、Book、Page，P 填）。关掉的书：其法术不进可学清单（升级／法术书／术士吟游诗人选法术、卷轴抄写），其领域不能选；已会的不受影响，一个法术若有别的开着的书也印着它就照样开。书的开关存在模组字符串 `OW_BOOKS`（`+CODE;-CODE`），宿主用 `World.ChooseBook/ChooseBooks`，换模组与读档沿用。经典、PnP 都生效。没有新脚本函数。需求 547、ApiLevel 278 |
| 278 | 需求 547（法术与领域依书籍开关）：新表 `fork_books`（Book、NameStrRef、Default：0＝默认关）与 `fork_spellbook`（Kind＝spell／domain、Row、Book、Page，P 填）。关掉的书：其法术不进可学清单（升级／法术书／术士吟游诗人选法术、卷轴抄写），其领域不能选；已会的不受影响，一个法术若有别的开着的书也印着它就照样开。书的开关存在模组字符串 `OW_BOOKS`（`+CODE;-CODE`），宿主用 `World.ChooseBook/ChooseBooks`，换模组与读档沿用。经典、PnP 都生效。没有新脚本函数。需求 547、ApiLevel 278 |
| 277 | 需求 533c（返魂与命匣复活，只 PnP）：ForkRebirth 不靠物件也能复活（幽魂，MM p.147：被杀后 2d4 天，1d20＋生命骰≥16 才回到原处，没过就这么死了）：新函数 OpenWinter.RevenantBind（ow_inc：OW_SetRevenant），生物变量 OW_REBIRTH_FREE／DC／HOME，新表 `fork_rebirth`（模板 Label→天数、检定、命匣标签、复活地点，K3 填，模板携带者自动适用）；巫妖命匣原有（接口 354 的 OW_SetRebirth，死后 1d10 天在命匣处），表里 Anchor 写 `{tag}_phylactery` 就按生物标签找各自的命匣，命匣被毁就不复活。事件 OW_ON_REBIRTH 对没有命匣的幽魂没有 ANCHOR。需求 533c、ApiLevel 277 |
| 277 | 需求 533c（返魂与命匣复活，只 PnP）：ForkRebirth 不靠物件也能复活（幽魂，MM p.147：被杀后 2d4 天，1d20＋生命骰≥16 才回到原处，没过就这么死了）：新函数 OpenWinter.RevenantBind（ow_inc：OW_SetRevenant），生物变量 OW_REBIRTH_FREE／DC／HOME，新表 `fork_rebirth`（模板 Label→天数、检定、命匣标签、复活地点，K3 填，模板携带者自动适用）；巫妖命匣原有（接口 354 的 OW_SetRebirth，死后 1d10 天在命匣处），表里 Anchor 写 `{tag}_phylactery` 就按生物标签找各自的命匣，命匣被毁就不复活。事件 OW_ON_REBIRTH 对没有命匣的幽魂没有 ANCHOR。需求 533c、ApiLevel 277 |
| 277 | 需求 533c（返魂与命匣复活，只 PnP）：ForkRebirth 不靠物件也能复活（幽魂，MM p.147：被杀后 2d4 天，1d20＋生命骰≥16 才回到原处，没过就这么死了）：新函数 OpenWinter.RevenantBind（ow_inc：OW_SetRevenant），生物变量 OW_REBIRTH_FREE／DC／HOME，新表 `fork_rebirth`（模板 Label→天数、检定、命匣标签、复活地点，K3 填，模板携带者自动适用）；巫妖命匣原有（接口 354 的 OW_SetRebirth，死后 1d10 天在命匣处），表里 Anchor 写 `{tag}_phylactery` 就按生物标签找各自的命匣，命匣被毁就不复活。事件 OW_ON_REBIRTH 对没有命匣的幽魂没有 ANCHOR。需求 533c、ApiLevel 277 |
| 277 | 需求 533c（返魂与命匣复活，只 PnP）：ForkRebirth 不靠物件也能复活（幽魂，MM p.147：被杀后 2d4 天，1d20＋生命骰≥16 才回到原处，没过就这么死了）：新函数 OpenWinter.RevenantBind（ow_inc：OW_SetRevenant），生物变量 OW_REBIRTH_FREE／DC／HOME，新表 `fork_rebirth`（模板 Label→天数、检定、命匣标签、复活地点，K3 填，模板携带者自动适用）；巫妖命匣原有（接口 354 的 OW_SetRebirth，死后 1d10 天在命匣处），表里 Anchor 写 `{tag}_phylactery` 就按生物标签找各自的命匣，命匣被毁就不复活。事件 OW_ON_REBIRTH 对没有命匣的幽魂没有 ANCHOR。需求 533c、ApiLevel 277 |
| 277 | 需求 533c（返魂与命匣复活，只 PnP）：ForkRebirth 不靠物件也能复活（幽魂，MM p.147：被杀后 2d4 天，1d20＋生命骰≥16 才回到原处，没过就这么死了）：新函数 OpenWinter.RevenantBind（ow_inc：OW_SetRevenant），生物变量 OW_REBIRTH_FREE／DC／HOME，新表 `fork_rebirth`（模板 Label→天数、检定、命匣标签、复活地点，K3 填，模板携带者自动适用）；巫妖命匣原有（接口 354 的 OW_SetRebirth，死后 1d10 天在命匣处），表里 Anchor 写 `{tag}_phylactery` 就按生物标签找各自的命匣，命匣被毁就不复活。事件 OW_ON_REBIRTH 对没有命匣的幽魂没有 ANCHOR。需求 533c、ApiLevel 277 |
| 277 | 需求 533c（返魂与命匣复活，只 PnP）：ForkRebirth 不靠物件也能复活（幽魂，MM p.147：被杀后 2d4 天，1d20＋生命骰≥16 才回到原处，没过就这么死了）：新函数 OpenWinter.RevenantBind（ow_inc：OW_SetRevenant），生物变量 OW_REBIRTH_FREE／DC／HOME，新表 `fork_rebirth`（模板 Label→天数、检定、命匣标签、复活地点，K3 填，模板携带者自动适用）；巫妖命匣原有（接口 354 的 OW_SetRebirth，死后 1d10 天在命匣处），表里 Anchor 写 `{tag}_phylactery` 就按生物标签找各自的命匣，命匣被毁就不复活。事件 OW_ON_REBIRTH 对没有命匣的幽魂没有 ANCHOR。需求 533c、ApiLevel 277 |
| 277 | 需求 533c（返魂与命匣复活，只 PnP）：ForkRebirth 不靠物件也能复活（幽魂，MM p.147：被杀后 2d4 天，1d20＋生命骰≥16 才回到原处，没过就这么死了）：新函数 OpenWinter.RevenantBind（ow_inc：OW_SetRevenant），生物变量 OW_REBIRTH_FREE／DC／HOME，新表 `fork_rebirth`（模板 Label→天数、检定、命匣标签、复活地点，K3 填，模板携带者自动适用）；巫妖命匣原有（接口 354 的 OW_SetRebirth，死后 1d10 天在命匣处），表里 Anchor 写 `{tag}_phylactery` 就按生物标签找各自的命匣，命匣被毁就不复活。事件 OW_ON_REBIRTH 对没有命匣的幽魂没有 ANCHOR。需求 533c、ApiLevel 277 |
| 276 | 需求 533b 第 6、7 点（不死模版的特殊攻击与虚体）：`fork_onattack` 的 When 加位元 8（一击打中造成伤害才跑，脚本里读生物整数 `OW_ONATTACK_DAMAGE`；空 When 不含它）与选填列 `FearBelow`（气势只吓生命骰少于这个数的，全部恐慌）；`fork_template` 加选填列 `Incorporeal`（1＝带着这个模版就是虚体）。虚体本身（50% 失手、穿墙、只被魔法武器伤）早就有（编号 165，`OW_INCORPOREAL`）。见「巫妖、幽魂的特殊攻击怎么接」。只 PnP。 |
| 275 | 需求 533a（不死、后天模板用的通用栏，只 PnP，`fork_template` 多九个选填列）：`SetAbility`（没有某属性或固定值）、`SkillMod`／`NoSkills`、`NatACBySize`、`HitDie`（玩家只管新升的级；非玩家连同 `HDDrop`、`HDMult` 当场重算生命骰与生命值，拿掉模板时还原）、`FeatsReplace`、`SingleAction`（僵尸：一轮一次攻击、回合制一个移动或标准动作）。新的生物变量记在变量表（`OW_TEMPLATE_ABIL_` 等）。 |
| 275 | 需求 533a（不死、后天模板用的通用栏，只 PnP，`fork_template` 多九个选填列）：`SetAbility`（没有某属性或固定值）、`SkillMod`／`NoSkills`、`NatACBySize`、`HitDie`（玩家只管新升的级；非玩家连同 `HDDrop`、`HDMult` 当场重算生命骰与生命值，拿掉模板时还原）、`FeatsReplace`、`SingleAction`（僵尸：一轮一次攻击、回合制一个移动或标准动作）。新的生物变量记在变量表（`OW_TEMPLATE_ABIL_` 等）。 |
| 274 | 需求 532（煉金銀武器傷害 −1，只 PnP）：`fork_material` 选填栏 `DamageCut`（用这种材料的武器每击伤害少几点，煉金銀 1，`****`＝没有；整击最少 1 点，弹药看弹药）。物品靠 `xMaterial` 写 Label 或带材质物品属性（iprp_matcost 的 Label 跟 fork_material 的 Label 用的词一样，不分顺序与大小写，如 `Silver_Alchemical` 对 `alchemical_silver`）就认；已有的煉金銀物品也扣。经典规则不扣。没有新函数。需求 532、ApiLevel 274 |
| 274 | 需求 532（煉金銀武器傷害 −1，只 PnP）：`fork_material` 选填栏 `DamageCut`（用这种材料的武器每击伤害少几点，煉金銀 1，`****`＝没有；整击最少 1 点，弹药看弹药）。物品靠 `xMaterial` 写 Label 或带材质物品属性（iprp_matcost 的 Label 跟 fork_material 的 Label 用的词一样，不分顺序与大小写，如 `Silver_Alchemical` 对 `alchemical_silver`）就认；已有的煉金銀物品也扣。经典规则不扣。没有新函数。需求 532、ApiLevel 274 |
| 274 | 需求 532（煉金銀武器傷害 −1，只 PnP）：`fork_material` 选填栏 `DamageCut`（用这种材料的武器每击伤害少几点，煉金銀 1，`****`＝没有；整击最少 1 点，弹药看弹药）。物品靠 `xMaterial` 写 Label 或带材质物品属性（iprp_matcost 的 Label 跟 fork_material 的 Label 用的词一样，不分顺序与大小写，如 `Silver_Alchemical` 对 `alchemical_silver`）就认；已有的煉金銀物品也扣。经典规则不扣。没有新函数。需求 532、ApiLevel 274 |
| 274 | 需求 532（煉金銀武器傷害 −1，只 PnP）：`fork_material` 选填栏 `DamageCut`（用这种材料的武器每击伤害少几点，煉金銀 1，`****`＝没有；整击最少 1 点，弹药看弹药）。物品靠 `xMaterial` 写 Label 或带材质物品属性（iprp_matcost 的 Label 跟 fork_material 的 Label 用的词一样，不分顺序与大小写，如 `Silver_Alchemical` 对 `alchemical_silver`）就认；已有的煉金銀物品也扣。经典规则不扣。没有新函数。需求 532、ApiLevel 274 |
| 274 | 需求 532（煉金銀武器傷害 −1，只 PnP）：`fork_material` 选填栏 `DamageCut`（用这种材料的武器每击伤害少几点，煉金銀 1，`****`＝没有；整击最少 1 点，弹药看弹药）。物品靠 `xMaterial` 写 Label 或带材质物品属性（iprp_matcost 的 Label 跟 fork_material 的 Label 用的词一样，不分顺序与大小写，如 `Silver_Alchemical` 对 `alchemical_silver`）就认；已有的煉金銀物品也扣。经典规则不扣。没有新函数。需求 532、ApiLevel 274 |
| 274 | 需求 532（煉金銀武器傷害 −1，只 PnP）：`fork_material` 选填栏 `DamageCut`（用这种材料的武器每击伤害少几点，煉金銀 1，`****`＝没有；整击最少 1 点，弹药看弹药）。物品靠 `xMaterial` 写 Label 或带材质物品属性（iprp_matcost 的 Label 跟 fork_material 的 Label 用的词一样，不分顺序与大小写，如 `Silver_Alchemical` 对 `alchemical_silver`）就认；已有的煉金銀物品也扣。经典规则不扣。没有新函数。需求 532、ApiLevel 274 |
| 274 | 需求 532（煉金銀武器傷害 −1，只 PnP）：`fork_material` 选填栏 `DamageCut`（用这种材料的武器每击伤害少几点，煉金銀 1，`****`＝没有；整击最少 1 点，弹药看弹药）。物品靠 `xMaterial` 写 Label 或带材质物品属性（iprp_matcost 的 Label 跟 fork_material 的 Label 用的词一样，不分顺序与大小写，如 `Silver_Alchemical` 对 `alchemical_silver`）就认；已有的煉金銀物品也扣。经典规则不扣。没有新函数。需求 532、ApiLevel 274 |
| 273 | 需求 524（风墙、反生命护罩，只 PnP 才用得上）：风区可以是一道墙（`OW_WIND_ZONE_LENGTH`：米，沿物件朝向），可只拦普通投射物（`OW_WIND_ZONE_NORMAL`，武器上的 `OW_MASSIVE_MISSILE` 巨石、弩炮箭不受影响）；新增 `OpenWinter.WardTypes`（ow_inc 的 `OW_WardTypes`）：不能进入的范围可以按生物类型挡（`Living`＝除构装、元素、外来者、不死以外的）。 |
| 272 | 需求 523（移除诅咒解除超自然麻痹，贝诺巫妖之触）：ow_inc 加 `OW_EffectCurse(效果)`（给效果打上标签 `OW_CURSE`，效果本身不变：麻痹还是麻痹，移除麻痹、自由行动照样认它）与 `OW_GetIsCurseEffect(效果)`；移除诅咒法术脚本（nw_s0_remeffect）补一行：也拿掉带 `OW_CURSE` 标签的效果。超自然效果驱散不掉、移除诅咒拿得掉（PHB p.272：诅咒不能驱散）。要配合改过的 nw_s0_remeffect。引擎没有新名字。需求 523、ApiLevel 272 |
| 272 | 需求 523（移除诅咒解除超自然麻痹，贝诺巫妖之触）：ow_inc 加 `OW_EffectCurse(效果)`（给效果打上标签 `OW_CURSE`，效果本身不变：麻痹还是麻痹，移除麻痹、自由行动照样认它）与 `OW_GetIsCurseEffect(效果)`；移除诅咒法术脚本（nw_s0_remeffect）补一行：也拿掉带 `OW_CURSE` 标签的效果。超自然效果驱散不掉、移除诅咒拿得掉（PHB p.272：诅咒不能驱散）。要配合改过的 nw_s0_remeffect。引擎没有新名字。需求 523、ApiLevel 272 |
| 272 | 需求 523（移除诅咒解除超自然麻痹，贝诺巫妖之触）：ow_inc 加 `OW_EffectCurse(效果)`（给效果打上标签 `OW_CURSE`，效果本身不变：麻痹还是麻痹，移除麻痹、自由行动照样认它）与 `OW_GetIsCurseEffect(效果)`；移除诅咒法术脚本（nw_s0_remeffect）补一行：也拿掉带 `OW_CURSE` 标签的效果。超自然效果驱散不掉、移除诅咒拿得掉（PHB p.272：诅咒不能驱散）。要配合改过的 nw_s0_remeffect。引擎没有新名字。需求 523、ApiLevel 272 |
| 272 | 需求 523（移除诅咒解除超自然麻痹，贝诺巫妖之触）：ow_inc 加 `OW_EffectCurse(效果)`（给效果打上标签 `OW_CURSE`，效果本身不变：麻痹还是麻痹，移除麻痹、自由行动照样认它）与 `OW_GetIsCurseEffect(效果)`；移除诅咒法术脚本（nw_s0_remeffect）补一行：也拿掉带 `OW_CURSE` 标签的效果。超自然效果驱散不掉、移除诅咒拿得掉（PHB p.272：诅咒不能驱散）。要配合改过的 nw_s0_remeffect。引擎没有新名字。需求 523、ApiLevel 272 |
| 272 | 需求 523（移除诅咒解除超自然麻痹，贝诺巫妖之触）：ow_inc 加 `OW_EffectCurse(效果)`（给效果打上标签 `OW_CURSE`，效果本身不变：麻痹还是麻痹，移除麻痹、自由行动照样认它）与 `OW_GetIsCurseEffect(效果)`；移除诅咒法术脚本（nw_s0_remeffect）补一行：也拿掉带 `OW_CURSE` 标签的效果。超自然效果驱散不掉、移除诅咒拿得掉（PHB p.272：诅咒不能驱散）。要配合改过的 nw_s0_remeffect。引擎没有新名字。需求 523、ApiLevel 272 |
| 272 | 需求 523（移除诅咒解除超自然麻痹，贝诺巫妖之触）：ow_inc 加 `OW_EffectCurse(效果)`（给效果打上标签 `OW_CURSE`，效果本身不变：麻痹还是麻痹，移除麻痹、自由行动照样认它）与 `OW_GetIsCurseEffect(效果)`；移除诅咒法术脚本（nw_s0_remeffect）补一行：也拿掉带 `OW_CURSE` 标签的效果。超自然效果驱散不掉、移除诅咒拿得掉（PHB p.272：诅咒不能驱散）。要配合改过的 nw_s0_remeffect。引擎没有新名字。需求 523、ApiLevel 272 |
| 272 | 需求 523（移除诅咒解除超自然麻痹，贝诺巫妖之触）：ow_inc 加 `OW_EffectCurse(效果)`（给效果打上标签 `OW_CURSE`，效果本身不变：麻痹还是麻痹，移除麻痹、自由行动照样认它）与 `OW_GetIsCurseEffect(效果)`；移除诅咒法术脚本（nw_s0_remeffect）补一行：也拿掉带 `OW_CURSE` 标签的效果。超自然效果驱散不掉、移除诅咒拿得掉（PHB p.272：诅咒不能驱散）。要配合改过的 nw_s0_remeffect。引擎没有新名字。需求 523、ApiLevel 272 |
| 271 | 需求 522（新武器三项）：`fork_weaponuse` 的 `SetAgainstCharge` 由 G2 的 `MeetCharge`（被冲锋时迎击）读，本需求只加「主动准备」：新函数 `OpenWinter.BraceAgainstCharge`（OW_BraceAgainstCharge），准备好的生物即使正在打架也算「待命」，迎击与加倍只算一次（同一面旗 `SetAgainstCharge`）；物品整数 `OW_COMPOSITE_RATING`（复合弓力量评级）；`fork_weaponrange` 有射程的近战武器（矛）可以 `OW_ThrowMelee` 投掷、用自己的射程增量，没有 −4。见「准备对抗冲锋、复合弓、矛可掷」。只 PnP。 |
| 270 | 需求 519（橡木身躯，影响木制品的特殊攻击也能影响它）：生物字串 `OW_BODY_MATERIAL`，新函数 `OpenWinter.BodyMadeOf`（OW_BodyMadeOf），见「怕某种材质的武器」末。两种规则。 |
| 269 | 需求 521（集市卖成品权杖）：`fork_bazaar` 的 ResRef 可写 `@rod`（fork_rod 每一行各一件）或 `@rod:<fork_rod 的 Key>`（一行），引擎照该行生成成品权杖（名称、基础物品、属性、施法者等级与打造出来的一样）；Price 栏 `****`＝照 fork_rod 的 Price，写了数字就用数字。Shelf 沿用现有货架代码（MATERIAL，或客户端认得的 ROD）。没有新名字。需求 521、ApiLevel 269 |
| 269 | 需求 521（集市卖成品权杖）：`fork_bazaar` 的 ResRef 可写 `@rod`（fork_rod 每一行各一件）或 `@rod:<fork_rod 的 Key>`（一行），引擎照该行生成成品权杖（名称、基础物品、属性、施法者等级与打造出来的一样）；Price 栏 `****`＝照 fork_rod 的 Price，写了数字就用数字。Shelf 沿用现有货架代码（MATERIAL，或客户端认得的 ROD）。没有新名字。需求 521、ApiLevel 269 |
| 269 | 需求 521（集市卖成品权杖）：`fork_bazaar` 的 ResRef 可写 `@rod`（fork_rod 每一行各一件）或 `@rod:<fork_rod 的 Key>`（一行），引擎照该行生成成品权杖（名称、基础物品、属性、施法者等级与打造出来的一样）；Price 栏 `****`＝照 fork_rod 的 Price，写了数字就用数字。Shelf 沿用现有货架代码（MATERIAL，或客户端认得的 ROD）。没有新名字。需求 521、ApiLevel 269 |
| 269 | 需求 521（集市卖成品权杖）：`fork_bazaar` 的 ResRef 可写 `@rod`（fork_rod 每一行各一件）或 `@rod:<fork_rod 的 Key>`（一行），引擎照该行生成成品权杖（名称、基础物品、属性、施法者等级与打造出来的一样）；Price 栏 `****`＝照 fork_rod 的 Price，写了数字就用数字。Shelf 沿用现有货架代码（MATERIAL，或客户端认得的 ROD）。没有新名字。需求 521、ApiLevel 269 |
| 269 | 需求 521（集市卖成品权杖）：`fork_bazaar` 的 ResRef 可写 `@rod`（fork_rod 每一行各一件）或 `@rod:<fork_rod 的 Key>`（一行），引擎照该行生成成品权杖（名称、基础物品、属性、施法者等级与打造出来的一样）；Price 栏 `****`＝照 fork_rod 的 Price，写了数字就用数字。Shelf 沿用现有货架代码（MATERIAL，或客户端认得的 ROD）。没有新名字。需求 521、ApiLevel 269 |
| 269 | 需求 521（集市卖成品权杖）：`fork_bazaar` 的 ResRef 可写 `@rod`（fork_rod 每一行各一件）或 `@rod:<fork_rod 的 Key>`（一行），引擎照该行生成成品权杖（名称、基础物品、属性、施法者等级与打造出来的一样）；Price 栏 `****`＝照 fork_rod 的 Price，写了数字就用数字。Shelf 沿用现有货架代码（MATERIAL，或客户端认得的 ROD）。没有新名字。需求 521、ApiLevel 269 |
| 269 | 需求 521（集市卖成品权杖）：`fork_bazaar` 的 ResRef 可写 `@rod`（fork_rod 每一行各一件）或 `@rod:<fork_rod 的 Key>`（一行），引擎照该行生成成品权杖（名称、基础物品、属性、施法者等级与打造出来的一样）；Price 栏 `****`＝照 fork_rod 的 Price，写了数字就用数字。Shelf 沿用现有货架代码（MATERIAL，或客户端认得的 ROD）。没有新名字。需求 521、ApiLevel 269 |
| 268 | 需求 518（灵晶留在别处，只 PnP 的灵能用）：生物整数 `OW_STAY`＝1 时它的跟随命令（ActionForceFollowObject）原地等着不动（仍是主人的灵晶／魔宠，主人的异能仍可经它施放，设回 0 又跟着走）；发出者（OW_SpellEmitter）是生物时，主人与它超过 `OW_LINK_RANGE`（生物整数，米）就结束这个发出者，REASON `far`；灵晶没设就取 1 英里（1609 米，XPH p.22）。别的发出者没有距离限制。没有新名字。限制：脚本的随从 AI 若自己重新下命令移动，要它别动就得自己查 OW_STAY；遥视的视点距离不在这里管。需求 518、ApiLevel 268 |
| 268 | 需求 518（灵晶留在别处，只 PnP 的灵能用）：生物整数 `OW_STAY`＝1 时它的跟随命令（ActionForceFollowObject）原地等着不动（仍是主人的灵晶／魔宠，主人的异能仍可经它施放，设回 0 又跟着走）；发出者（OW_SpellEmitter）是生物时，主人与它超过 `OW_LINK_RANGE`（生物整数，米）就结束这个发出者，REASON `far`；灵晶没设就取 1 英里（1609 米，XPH p.22）。别的发出者没有距离限制。没有新名字。限制：脚本的随从 AI 若自己重新下命令移动，要它别动就得自己查 OW_STAY；遥视的视点距离不在这里管。需求 518、ApiLevel 268 |
| 268 | 需求 518（灵晶留在别处，只 PnP 的灵能用）：生物整数 `OW_STAY`＝1 时它的跟随命令（ActionForceFollowObject）原地等着不动（仍是主人的灵晶／魔宠，主人的异能仍可经它施放，设回 0 又跟着走）；发出者（OW_SpellEmitter）是生物时，主人与它超过 `OW_LINK_RANGE`（生物整数，米）就结束这个发出者，REASON `far`；灵晶没设就取 1 英里（1609 米，XPH p.22）。别的发出者没有距离限制。没有新名字。限制：脚本的随从 AI 若自己重新下命令移动，要它别动就得自己查 OW_STAY；遥视的视点距离不在这里管。需求 518、ApiLevel 268 |
| 268 | 需求 518（灵晶留在别处，只 PnP 的灵能用）：生物整数 `OW_STAY`＝1 时它的跟随命令（ActionForceFollowObject）原地等着不动（仍是主人的灵晶／魔宠，主人的异能仍可经它施放，设回 0 又跟着走）；发出者（OW_SpellEmitter）是生物时，主人与它超过 `OW_LINK_RANGE`（生物整数，米）就结束这个发出者，REASON `far`；灵晶没设就取 1 英里（1609 米，XPH p.22）。别的发出者没有距离限制。没有新名字。限制：脚本的随从 AI 若自己重新下命令移动，要它别动就得自己查 OW_STAY；遥视的视点距离不在这里管。需求 518、ApiLevel 268 |
| 268 | 需求 518（灵晶留在别处，只 PnP 的灵能用）：生物整数 `OW_STAY`＝1 时它的跟随命令（ActionForceFollowObject）原地等着不动（仍是主人的灵晶／魔宠，主人的异能仍可经它施放，设回 0 又跟着走）；发出者（OW_SpellEmitter）是生物时，主人与它超过 `OW_LINK_RANGE`（生物整数，米）就结束这个发出者，REASON `far`；灵晶没设就取 1 英里（1609 米，XPH p.22）。别的发出者没有距离限制。没有新名字。限制：脚本的随从 AI 若自己重新下命令移动，要它别动就得自己查 OW_STAY；遥视的视点距离不在这里管。需求 518、ApiLevel 268 |
| 268 | 需求 518（灵晶留在别处，只 PnP 的灵能用）：生物整数 `OW_STAY`＝1 时它的跟随命令（ActionForceFollowObject）原地等着不动（仍是主人的灵晶／魔宠，主人的异能仍可经它施放，设回 0 又跟着走）；发出者（OW_SpellEmitter）是生物时，主人与它超过 `OW_LINK_RANGE`（生物整数，米）就结束这个发出者，REASON `far`；灵晶没设就取 1 英里（1609 米，XPH p.22）。别的发出者没有距离限制。没有新名字。限制：脚本的随从 AI 若自己重新下命令移动，要它别动就得自己查 OW_STAY；遥视的视点距离不在这里管。需求 518、ApiLevel 268 |
| 268 | 需求 518（灵晶留在别处，只 PnP 的灵能用）：生物整数 `OW_STAY`＝1 时它的跟随命令（ActionForceFollowObject）原地等着不动（仍是主人的灵晶／魔宠，主人的异能仍可经它施放，设回 0 又跟着走）；发出者（OW_SpellEmitter）是生物时，主人与它超过 `OW_LINK_RANGE`（生物整数，米）就结束这个发出者，REASON `far`；灵晶没设就取 1 英里（1609 米，XPH p.22）。别的发出者没有距离限制。没有新名字。限制：脚本的随从 AI 若自己重新下命令移动，要它别动就得自己查 OW_STAY；遥视的视点距离不在这里管。需求 518、ApiLevel 268 |
| 267 | 需求 520（遥视感应器按偵察对抗躲藏被发现，只 PnP 才用得上）：新增 `OpenWinter.ViewSensorSpot`（ow_inc 的 `OW_ViewSensorSpot`）：120 尺内的生物各掷一次偵察（d20＋偵察，每 10 尺减 1），对抗感应器的躲藏（d20＋它的躲藏，静止加一个值、移动加另一个值），过了的像智力检定那样发现感应器；与 `OpenWinter.ViewSensorSet` 的智力检定二选一。 |
| 266 | 需求 517（遥感术：别的感官不能透过感应器，只 PnP 才用得上，经典不影响）：新增 `OpenWinter.ViewSightOnly`（ow_inc 的 `OW_ViewSightOnly`）：开着时这次观看的视点只有视觉与听觉，身体的盲视、盲感、颤动感知、真视范围和别的特殊感官经感应器得不到资讯。 |
| 265 | 需求 516 第二段（藏刃类）：`fork_gear` 加列 `Blade`、`BladePenalty`、`Over`、`Carried`；新函数 `OpenWinter.BladeOut`、`OpenWinter.BladeAway`（OW_BladeOut、OW_BladeAway），见「藏刃」。只 PnP。 |
| 264 | 需求 512（区域气氛的公开 C# 入口，V 线 AI 城主）：`DMActions` 新增 `SetSky(world, actor, area, skybox)`（skyboxes.2da 的行，0＝无）、`SetLightDirection(world, actor, area, type, direction, fadeSeconds)`（type 0 月、1 日；向量不必是单位长，存成单位向量；零向量、NaN 不收）、`SetMusic(world, actor, area, day, night, battle)`（ambientmusic.2da 的行，-1＝不动，三个都 -1 回 false）、`SetAmbientSound(world, actor, area, day, night)`（ambientsound.2da 的行；音量与开关用本来就有的 `SetSound`）。已经有的：`SetWeather`（天气）、`SetFog(type, amount, color)`（雾量与雾色）、`SetAmbient(type, color)`（注意：这个是光的颜色，不是环境音）、`SetSound`。都吃 `DmActor`、回 bool、行不在 2da 里或不合理的值回 false；各发 NWNX 事件 `NWNX_ON_DM_<动作>_BEFORE`／`_AFTER`（SET_SKY、SET_LIGHT_DIRECTION、SET_MUSIC；环境音沿用 SET_SOUND，AREA 与各值；跳过就取消），改的是区域脚本函数读写的同一份设定（GetSkyBox、GetAreaLightDirection、MusicBackgroundGetDayTrack 等读得到），客户端即时更新。不新增脚本函数与变量，经典与 PnP 一样，不进存档以外的东西。 |
| 263 | 需求 511（执行时布景的公开 C# 入口，V 线 AI 城主）：`DMCreator.SpawnDoor(world, actor, resref, area, pos, facing)` 与 `DMCreator.Spawn(…, "door", …)`（UTD 蓝图，行走网格一并建好，facing 弧度同 `Spawn`；门不在客户端的调色板里，`Palettes.Kind("door")` 仍无）；`DMCreator.Spawn` 放可放置物时自己补碰撞（同 CreateObject 的 `WalkmeshBuilder.Refresh`）；`DMActions.LinkTransition(world, actor, from, to)`（from 门或触发器，to 门或路点且在某个区域里，任何区域；触发器同时变成转场触发器；发 `NWNX_ON_DM_LINK_TRANSITION_BEFORE`／`_AFTER`，FROM、TO）与 `DMCreator.SpawnTransition(world, actor, area, pos, halfSize, target, tag)`（边长两倍 halfSize 米的方形转场触发器，默认标签 AreaTransition，发 SPAWN_OBJECT 事件，OBJECT_TYPE 4）。都吃 `DmActor`，不是城主的连线回 null／false。实例区域与里面的物件本来就进存档，没有新栏位；不新增脚本函数与变量，经典与 PnP 一样。 |
| 262 | 需求 516（fork_gear 配件效果，只 PnP）：`fork_gear` 选填五栏，**全部可 `****`**：`AcCheck`（护甲检定减值加几点，正数＝更差，浮力辅助 1、蓟毛内衬 1）、`ArcaneFail`（奥术失败加几个百分点，配重 10、蓟毛 −5）、`MaxDex`（最大敏捷加减几点，配重 −1；护甲没有敏捷上限时不动）、`Spikes`（1＝穿着时擒抱当甲刺，1d6、小型 1d4：甲刃、破网刺）、`SkillBonus`（`技能:加值;…`，写法同 fork_material，穿着就有的无名加值：骑乘束带 `ride:1`、迷彩 `hide:2`、消音衬里 `movesilently:2`、龙骨 `swim:2`）。物品用 `xGear` 写配件行标签（原有）。限制：藏刃类（甲刃当武器出刀、弓刃、手弩刃、脚刃等）的“视作某武器、攻击 −2、移动动作启动”还没做；其余没有引擎规则的配件留作说明。没有新名字。需求 516、ApiLevel 262 |
| 261 | 需求 514（泥形怪强酸溶掉防具与武器，只 PnP）：生物整数 `OW_ACID_DISSOLVE`（反射 DC；灰泥怪 16、黑布丁 21；没设＝没有这个特性）、`OW_ACID_MATERIALS`（吃什么，1 金属、2 木、4 有机物（皮革、兽皮、布），加起来；没设＝全吃；灰泥怪 7、橄榄胶冻只吃肉就不设 DC、胶质方块不吃铁＝6）。它打伤了人，或每轮对抓住的人缠绕伤害时，受害者豁免反射，失败则穿着的胸甲（衣服）与盾里它吃得动的材质被溶掉（和被破坏一样，走 OW_ON_ITEM_DESTROYED、留残骸的照留残骸；抓住时 DC 再 +4＝书上装备豁免 −4）；用它吃得动的材质的武器打它，持武器的人豁免反射 DC，失败武器被溶掉；天生武器与拳头不算。材质看物品的 fork_material／材质属性／基础物品，没写就按种类（AC 4 以上的甲、刀剑、金属头的武器是金属，AC 3 以下的甲是有机物，盾、木柄武器、弓是木），石、玻璃、水晶、冰永远不吃。没有新名字；数据由开需求的 G2 在泥形怪蓝图设这两个整数。限制：只处理胸甲与盾，不处理背包里的东西；一击一次豁免。需求 514、ApiLevel 261 |
| 260 | 需求 515（攫取专长 Snatch，MM p.304）：`fork_grab` 加列 `Snatch`、`SnatchDice`、`SnatchType`，抓住的小得多的目标每轮自动受伤、不用检定；新函数 `OpenWinter.Fling`（ow_inc 的 OW_Fling）抛出去，见「攫取」。只 PnP。 |
| 259 | 需求 513（夺心魔夺脑，MM p.187）：生物整数 `OW_EXTRACT`（触手数）、`OW_HEADS`（目标的头数），新函数 `OpenWinter.Extract`、`OpenWinter.ExtractCount`（OW_Extract、OW_ExtractCount），自动逐轮攀附触手，见「夺脑」。只 PnP。 |
| 258 | 需求 510（新武器各用自己的图示）：`fork_weapons.2da` 多一个选填列 `Icon`。物品有 `xWeaponType`、指到的那一行 `Icon` 填了、这个图示资源（tga、dds、plt）在，就用它当这件物品的图示（`InventorySystem.Icon` 一处，背包、商店、装备栏、提示、容器、交易、地上、快捷栏都走它）；否则照原来。只 PnP，经典与没有 `xWeaponType` 的物品完全不变。原版客户端协议那一路（`NwnItems`）的物品数据里没有 `xWeaponType`，不改；鍛造预览按 base item 列表画，也不改。不新增脚本函数与变量，见 `fork_weapons` 一行。 |
| 257 | 需求 509（武器熟练类别）：新表 `fork_weaponprof`，`fork_weapons` 的 Prof 列也生效；PnP 下没有简易／军用／异种熟练的人攻击 −4。 |
| 256 | 需求 508（影绸甲，只 PnP）：`fork_material` 选填三栏 `DimAsfCut`（穿者站在昏暗或黑暗里，奥术失败再减几点，最低 0；护甲与盾都算）、`SkillBonus`（`技能:加值;…`，技能写 skills.2da 的 Label（不分大小写与空格，如 `hide;MoveSilently`）或行号，穿着就有的无名加值）、`DimRegen`（站在昏暗或黑暗里每轮回复几点生命）。亮度新问法 `OW_CreatureInfo(生物, "LightLevel", 2)`：0 黑、1 昏暗、2 明亮。数据由 W 填影绸行（15／hide:2;movesilently:2／1）。需求 508、ApiLevel 256 |
| 255 | 需求 506（随机天气与风，DMG 第三章「天气」表 3-23、3-24；只 PnP，跟「环境」那一项走，经典不做）：新系统 `ForkRandomWeather`。每个露天区域（不是室内、不是地下）每游戏小时（模块整数 `OW_WEATHER_HOURS`：没设＝1，别的数＝隔那么多小时，-1＝不做）照它的气候（区域整数 `OW_CLIMATE`：1 寒带、2 温带＝没设、3 沙漠）掷一次随机天气表，把结果写进区域整数：`OW_WIND`（英里／时）、`OW_WIND_DIR`（1–360，每次掷都转一点，最多 45 度）、`OW_WAVES`（1 平静到 20 英里、2 有浪 21–50、3 风暴浪 51 以上）、沙尘暴时 `OW_DUST`＝1（暴风过去就收掉；设计者自己设的不动），另有给脚本看的 `OW_WEATHER`（哪一种天气，见下）与 `OW_WEATHER_PRECIP`（降水哪一种）。区域整数 `OW_WEATHER_FIXED` 非 0＝设计者自己管，不动。风暴持续的小时数照书，期间不会被新掷出的天气换掉（风速与风向每次掷仍会变）。不新增脚本函数。见「随机天气与风」一节。 |
| 254 | 需求 505（操作队友时存档，读档后接着操作）：存档记下每位玩家正在操作哪个队友（存档里每位玩家那一项多一个 `control`，指向队友；没有这一项的旧存档读出来仍是主角）。读档后所有物件和玩家都就位了，对每位玩家各自调 `ForkPartyControl.Resume(session, creature)`：队友还在、还是她的队友、活着、同一区域、规则没关（`Refusal` 同一套判断），就照平常操作队友接上（她自己的角色挂上代管，回合制的「战斗前操作谁」记录本来就随存档，战斗结束照样交回）；队友已经不见了、死了、不再是她的队友或进不去，就留在主角身上并给她一行提示。多人时各人各自接。魔宠（Familiar）若是用队友操作操作的，读档后接回的也是队友操作，不会变成魔宠附身。不新增变量与脚本函数，经典与 PnP 一样；见「引擎接口」表的 `ForkPartyControl.Resume` 一行。 |
| 253 | 需求 504（轻弩、重弩单手射击，装填要空出一只手）：`fork_weaponrange` 加列 `OneHandPenalty`、`OneHandLight`，见该表。只 PnP；经典规则照旧两手。 |
| 252 | 需求 507（只有拿了某变体才能选的动物伙伴行，如精灵猎犬；只 PnP、变体开着）：`fork_variant` 选填栏 `CompanionAdd`（动物伙伴表的行号，`;` 分隔）＝拿了这个变体才多出来的可选行；`fork_companion` 选填栏 `NeedVariant`（变体标签，`;` 分隔，其中一个拿了就行；空＝人人可选）。这些行没拿变体的人不列、不能选（升级规划报“只随职业变体而来”），拿了的人在原有选项之外多出来（标准伙伴照旧可选，不是取代）；变体同时有 `CompanionList` 时，加的行加进可选名单，`CompanionRow` 固定一只则不变。没有新名字；数据由 G11 填 `CompanionAdd`、A 的 companions.py 产 `NeedVariant` 栏。需求 507、ApiLevel 252 |
| 251 | 需求 503（飞行升降时播起降／滑翔／俯冲片段，接 502）：外观在 `fork_motion_app` 里有飞行（`Motion` 1）的行时，服务器按名字对客户端播片段：离地（飞行高度高于悬停，或 ForkFlight 的状态，坠落也算）播一次 `ow_takeoff`；回到地面（降落、下沉到地、被击落着地）播一次 `ow_land`；滑翔播 `ow_glide` 循环、俯冲播 `ow_dive` 循环（俯冲优先于滑翔），结束时发空名字让客户端停掉循环；循环在起飞片段的 1.5 秒后才开始。模型里没有该片段就什么也不播；表里没有的外观完全不动；第一次看到时已经在空中的生物不补播起飞。经典与 PnP 都送，C# `ForkFlightClips`、`ForkFlight.IsDiving`；客户端 `ow_` 开头的动作移动时不被打断，空名字结束循环。 |
| 250 | 需求 502（龙飞行动画的客户端接口）：新表 `fork_motion_app`（欄 `Appearance Motion Model1`–`Model4`）按外观指定动作模型，先于 `fork_motion` 的行；外观在这张表里有行时，简单模型（龙）也借片段（借来模型动的节点有八成以上是本体骨架的节点才借）；借来的模型里本体没有、名字以 `ow_` 开头的片段（`ow_takeoff`、`ow_land`、`ow_glide`、`ow_dive` 等）也一并带进来，脚本 `PlayCustomAnimation` 找得到。C# `MotionClips.ForAppearance`、`Fits`，`Candidates`／`Source` 多一个外观参数。没有这张表、或外观不在表里时一切照旧。 |
| 249 | 需求 397（惊异权杖「半透明」，不照书清单）：最近的小东西（地上的物品或 30 尺内的放置物）变成半透明一分钟：新通知 `obj-alpha` {id, alpha, seconds}（alpha 0–1，1＝不透明；时间到了再发一次 alpha 1），客户端有物件透明度接口才生效，没有就看不出变化；C# `ForkRods.GhostSeconds`。青草、叶子等 O5 的特效编号到了再接。 |
| 248 | 需求 397（惊异权杖，不照书清单）：「变色」（96–97）真的变色：目标（没有目标就是使用者）的皮肤与头发换成调色盘上的一个随机颜色一小时，所有看得到的人都看到；一小时后复原（`ForkRods.Recolour`，物品之外生物字串 `OW_ROD_DYED` 记原色）。青草、葉子、半透明仍只发一句话（这版没有对应的美术与地形）。 |
| 247 | 需求 384（野牛群受惊狂冲，不照书清单）：①触发：除了受伤、脚本叫 `Stampede`，群里有一只中了恐惧效果（`EFFECT_TYPE_FRIGHTENED`）也会让整群奔逃，逃离施放恐惧的人；②路线：目的地不再是直线上的一点，落在走道网格上（`NearestWalkable`），那里没有路（墙、悬崖、湖）就依次偏转 30、60、90 度左右找，让它绕开障碍而不是撞上去。 |
| 246 | 需求 424（风元素旋风，不照书清单）：旋风补三项：①高度：旋风依体型有高度（小 20、中 30、大 40、巨 50、大型／长者 60 尺，C# `ForkWhirlwind.HeightFeet`），柱子上方的生物也被碰到（原来只算脚下 1.5 米内）；②尘云：旋风在地面（没在飞）时，周围直径＝高度一半的尘云，5 尺内 20%、其余 50% 隐蔽（`ForkWhirlwind.Dust`，进 `Concealment`），在里面施法要专注检定 DC 15＋法术环级；③被卷进旋风的生物（`ForkWhirlwind.Caught`）施法要专注检定 DC 10＋法术环级。 |
| 242 | 需求 167（创世术长到区域边换区）：区域整数 `OW_GROW_NEXT`＝1 时，长到区域最近的一边不再停住，而是在那一边接出一个新区域（`OW_GROW_TERRAIN` 指的地形名，用 `AreaInstancing.CreateTerrain`，最多 3×3 块，取区域名、音乐、环境），边与边用 `OW_LINKS` 连起来，圆形界线的圆心移到新块里算。没设就和以前一样停在区域自己的边。需求 167、ApiLevel 242 |
| 241 | 需求 456-11（萬用法術退級）：选了「当作某学派」的万用法术（`AsSchool`），退掉那一级时学派也一起退回选之前的样子（写在升级记录的 `OwExtraSchools`，内部）；没退级时选的学派照旧留着。不是新函数，脚本查 `SpellTable` 的学派要重新问 |
| 240 | 需求 393（`fork_feat_terrain` 贴墙）：新 Kind＝`WallCover`，Amount＝掩蔽加值（相当于 DC Dungeonscape「隧道战士」：身旁两侧有墙时对近战也有的掩蔽，只 PnP，同一生物取最高）。穿林＝Ignore＋Undergrowth 本来就有；跳跃规则引擎没有 Jump 技能，没做 |
| 239 | 需求 201（水下呼吸物品）：`fork_waterbreath` 新选填栏 `Item`（物品 resref）、`Slot`（INVENTORY_SLOT 序号，空＝任何装备栏）、`Pack`（1＝放在背包里也算，例如珍珠）、`Air`（1＝连空气里也不用呼吸）；物品局部整数 `OW_WB_OFF`＝1 表示暂时失效（例如需要口令的头盔）。已有的 `Spell` 栏不变 |
| 238 | 需求 3 定位规则（Positioning，PHB 第 8 章）：Positioning 开着（预设开，`OW_PNP_OFF` 可关）时，近战隔着矮墙、障碍也算掩蔽（只算墙，软掩蔽不算），有硬掩蔽的对手不构成借机威胁；夹击也受它管。没有新函数 |
| 237 | 需求 146（沟壘影响视线与掩蔽）：`RaiseGround` 升降过的地面（`OW_GROUND_HEIGHT`）现在也进 `ForkHeight` 的视线与掩蔽计算：升高的土垒挡视线、给掩蔽，挖低的沟里的人对平地来的射击有掩蔽。没有新函数 |
| 236 | 需求 483（建角一次带多级）：建角请求（`ChargenRequests`）的角色 JSON 新增 `moreLevels`（一串和 `level` 同形的等级选择，一级一项，依次叠在上一级之后）。服务器一次检查、一次建好，经验设成该等级的经验值；任何一级不合法整个角色都被拒，错误带 `Level`（2 起）。最多 60 级（`CharacterFactory.MaxCreationLevels`）。验证回应多了 `morePlans`（后面每一级的计划）与 `moreErrors`。客户端多级页面归 C 线 |
| 231 | 需求 501（奇珍集市卷轴标出法术来源）：`store-open`（`bazaar:true`）每件物品多 `spell`（第一条施放法术属性的 spells.2da 列号，没有是 −1）和 `spellOrigin`（`nwn` 原版含资料片、`prc8` PRC8 带来的、`ow` 本游戏自己加的；没有法术或表里没有这一列是空字串）。依据是资料：先看模块的表 `fork_spellorigin`，再看基础游戏的 spells.2da 有没有这一列（`nwn`），模块有两层以上的 spells.2da 时看最低一层（PRC8 的）有没有（`prc8`，没有是 `ow`），只有一层时 19500 列以上是 `ow`。`ForkSpellOrigin.Of(world, 列号)`。 |
| 230 | 需求 500（制作陷阱清单，原生窗口用）：请求 `trap-craft-list {}` 和 `trap-craft {id}`，都回通知 `trap-craft {skill, skillName, ranks, modifier, usable, traps:[{id, type, name, power, dc, chance, critFail, kit, components:[{resref, tag, name, need, have}], can, why}], result}`。`trap-craft` 照原版（`x0_skill_ctrap`／`x0_inc_skills`）：制作陷阱（22）检定 GetIsSkillSuccessful，成功给陷阱工具并扣材料，失败 10% 丢材料（`critFail`＝丢了），`result {id, ok, critFail, item, why}`（拒绝时 `why` 是下面的代码，什么都不扣）。种类、材料、数量、DC 在表 `fork_trapcraft`（内置原版 40 行，模块可换）；`why`：`no-skill`（制作陷阱没有等级，也没有 `Trained:` 加成；原版不要等级，这是使用者要的）、`no-kit`（模块没有那个陷阱工具）、`components`（材料不够）。`chance`＝d20＋修正值≥DC 的百分比（够拿 10 就是 100），`critFail`＝整次尝试丢材料的百分比。`trap-craft` 在会动手的请求里（时间停止时被拒）。`SkillSystem.TakesTen` 公开。 |
| 229 | 需求 76／451／461⑧ 修正版本 226（PRC8 的 skills.2da 本来就有 30 `Sense_Motive`、32 `Balance`、37 `Climb`，不用加列）：平衡、攀爬、察言观色按 Label 在**所有列**里找（`SkillSystem.Found`；不分大小写、忽略底线和空白，`Sense_Motive`＝`SenseMotive`），不再要求列号 ≥ 39；`ForkClimb`、佯攻的察言观色、冰面平衡、重力的攀爬 DC 都用它，找不到才走后备。`Grant` 的 `Skill:`／`Trained:` 同样认 `SenseMotive`／`Sense_Motive`。重力对攀爬的 ±2 在技能列上时，攀爬 DC 不再另加（不双算）。没有新名字。 |
| 228 | 需求 100（命运之证豁免，J3 追加八③，选常设答案加强，不做真暂停）：失败的豁免自动重掷时多两道玩家的常设限制：生物整数 `OW_FATE_SAVE_MISS`（只在差 N 点以内才用）、`OW_FATE_SAVE_DC`（只在 DC 不小于 N 才用），请求 `fate-save` 多收 `maxMiss`、`minDc`；`ForkLuck.TakeFate` 多一个选择性参数 miss（豁免差多少）。「停下来问」只有攻击那一半，豁免仍照常设答案。 |
| 227 | 需求 397 安全权杖第二批（只 PnP；J3 追加八）：① **乐园改用引擎自带的样板**：`ow_paradise`（`ForkRodSecurity.EnsureTemplate` 在第一次开乐园时把样板放进资源堆最底层，同家园样板；4×4 田园 ttr01 的平草地、永远白天、一座喷泉、一张长椅、六棵树、入口路点 `OW_PARADISE_ENTRY`），模块自己有叫 `ow_paradise` 的区域就用模块的（可换风景、音乐）；引擎里没有这块样板或地砖资料时才退回原来的 ttr01 画地。② **乐园状态进存档、读档接得上**：乐园的区域、里面的人（`OW_ROD_SAFE_FROM`）本来就随存档；原来的「每分钟疗愈／到期送回」是定时器闭包，现在换成世界系统 `ForkRodSecurity`（每 30 秒看所有乐园），状态只靠区域自己的变量（`OW_ROD_SAFE_ROD`、`OW_ROD_SAFE_UNTIL`、新的 `OW_ROD_SAFE_HEALED`＝上次疗愈的游戏日），所以存档里开着的乐园读回来继续疗愈、到期照样送回原处。没有新名字，只有新区域变量（见变量表）。 |
| 226 | 需求 76／451／461⑧（J3 追加八，不照书清单 ApiLevel 57 那条；只 PnP）：**`OpenWinter.Grant`／`Granted`／`Revoke` 的项目 `Skill:`、`Trained:` 后面可以写 skills.2da 的 Label**（如 `Skill:Balance`、`Skill:Climb`、`Skill:SenseMotive`、`Trained:SenseMotive`），不必知道行号；数字行号照旧可用。Label 不分大小写，找不到时 `Grant` 回 −5（新状态；已有的 −1 仍是「项目写错」，例如 `Skill:99999`）。聖念者的大地灵域等「平衡 +4、攀爬、察言观色」由 P 脚本这样给，**技能列要 A 在 skills.2da 末尾追加**（Balance、Climb、SenseMotive，见《專案資料/說明-技能列-平衡攀爬察言觀色.md》）；列一加上，引擎里本来就按 Label 找这三个技能的检定自动用上：冰面平衡（`ForkIceBalance`，没有 Balance 列时用 Tumble）、徒手攀岩（`ForkClimb`，没有 Climb 列时用力量调整值）、佯攻对方的察言观色（`CombatSystem.SenseMotive`，没有列时用感知调整值）、重力对这几项的 ±2。没有新名字。 |
| 225 | 需求 440（蛛网魔像，不照书清单）：`OW_STICKY` 的魔像粘住攻击者的武器后，武器不再只是掉在脚边：落在魔像身上、锁住（物品 int `OW_STUCK_DC`＝力量检定难度，`OW_STUCK_TO`＝魔像）拿不起来，要有人在 3 米内用新请求 `weapon-pull` {item} 做力量检定（d20＋力量调整值 ≥ DC，书上 20）才扯下来；魔像死了或不在，请求直接放开。C# `ForkGolems.Pull`。 |
| 224 | 需求 446（云上行走，不照书清单）：走在云雾上的生物仍被雾遮蔽：站在雾／薄雾（`vfx_persistent` 行名含 FOG、MIST）上有 20% 隐蔽，固雾（SOLID）50%，恶臭、死亡、酸、毒类云不算；只免移动与伤害，隐蔽照算。C# `ForkCloudWalk.Cover`，进 `Concealment`。 |
| 223 | 需求 184（眼魔主眼，不照书清单）：主眼睁开时，反魔法锥现在也压制锥内已有的魔法与超自然效果、让召唤物暂时消失（离开锥就回来）：睁眼时给眼魔写 `OW_NULLFIELD_SUPPRESS`＝1（接口 298 的机制），闭眼清掉。 |
| 222 | 需求 183（眼魔，不照书清单）：眼柄的射界多了上、下两个：目标比眼魔高出（或低于）水平距离、仰角超过 45° 就算上（4）或下（5），每个射界仍最多三只眼；`ForkBeholder.ArcOf` 回 0–5，`OpenWinter.EyeArcUsed` 收 0–5，通知 `eye-rays` 的 `arcs` 仍是前左后右四项、另加 `above`、`below` 两个数。 |
| 221 | 需求 440（虹光魔像，不照书清单）：①道德印记：蓝图生物整数 `OW_MORAL_IMPRINT`＝1（或用 `ConstructMaking` 造出的虹光魔像 `prismatic`）制造时记下制造者的善恶（`OW_IMPRINT_GE`：好 1，恶 −1，其余 0；善恶分 70 以上为善、30 以下为恶），之后被下令攻击一个不是它敌人、且与印记同向的生物（善印记不打善生物）时，不执行攻击、脱离主人的侍从（回到原阵营）并告诉主人；C# `ForkImprint`，挂在 `ActionAttack` 的下令处。②`fork_immune_fx.2da` 的 HEAL 列多一个选填欄 `Ends`（1）：治疗后把施放它的区域法术（虹光法墙／法球）结束掉。 |
| 220 | 需求 440（虹光魔像治疗，不照书清单）：`fork_immune_fx.2da` 的 HEAL 列 `Dice` 多两种写法：`3d8+CL`（骰子再加每个施法者等级 1 点）与 `3d8+CL:15`（同上，加值最多 15），照书「虹光喷射治疗虹光魔像 3d8+1/施法者等级（最多 3d8+15）」；引擎把施法者等级传给魔法免疫的特殊效果（`SpellDefense.MagicImmune`、`ForkGrisgol.SpellEffect` 多一个 `casterLevel`）。C# `ForkGrisgol.HealAmount` 解析这个格子。表里要给虹光喷射、虹光法墙、虹光法球各一列 HEAL（行号归 P/Q，加上 `Local` 为虹光魔像的生物变数）。法墙／法球「治疗后结束法术」没做。 |
| 219 | 需求 397（不照书清单，只 PnP）：惊异权杖「幻觉」（11–15）：使用者以为权杖做了别的事，那一轮的假景象只给她一个人看（`ForkSeenAs`，别人看到的是真的）：她以为的是「放大」时，目标在她眼里被放大到 150%，六秒后恢复；以为的是其他效果时只发消息。青草／葉子／半透明／变色仍只发一句话（要画地形与外观，下一版）。 |
| 218 | 需求 397（不照书清单，只 PnP）：体型改变（`ForkSizeChange`）做成多级：C# `Change(世界, 生物, 级数, 秒, 施法者, 施法者等级, 缩放)` 的级数可到 ±8（`OpenWinter.SizeChange` 的步数同），体型类别停在最小与最大，模型缩放默认每级两倍／一半、也可自订（`scale`，如 1/12）；同一生物上相反方向的改变互相抵消，同方向的新改变取代旧的；`Creature.SizeVisual` 是当前缩放（0＝没变，不存档）。惊异权杖「缩小」改为降四级、缩成 1/12 高度（体型类别最低到最小级）。 |
| 217 | 需求 397（不照书清单，只 PnP）：惊异权杖「读心」不再只发一句话：C# `ForkRods.SurfaceThoughts(world, 使用者, 目标)` 读出目标表层思想——正要打谁（打你就写「只想着打倒你」）、对使用者的态度（敌意／没什么感觉／善意）、智力低于 3 的只有饥饿与恐惧、死了没有思想；用 `FactionTable.ReputationOf` 与目前攻击目标判断，句子以消息发给使用者。 |
| 216 | 需求 397（不照书清单，只 PnP）：不动权杖承重 8000 磅：新系统 `ForkRodLoad`（`Rules/ForkRodLoad.cs`）每秒加总每根固定的权杖上的重量——脚站在权杖上（水平 1 米内、脚高在权杖下 0.2 米到上 0.34 米）的生物（体型默认体重：微 8、小 60、中 150、大 2000、巨 16000 磅，加上身上携带）加上物品 int `OW_ROD_HANGS`（模块给权杖挂的磅数）；超过 8000 磅权杖放手落到地上、可以被拿起，在场的人收到一句话，`rod-fixed` 通知多带 `overload`（超出时的磅数，平常 0）。C# `ForkRodLoad.Load(world, 权杖)` 取当前重量。 |
| 206 | 需求 396、357、407（不照书清单·追加五，只 PnP）：① 灵域光环的 `VsAttackerOfAlly`：算「最近 6 秒内打过盟友的」（引擎记每个生物最近 6 秒出手的对象），不再只看当下目标或上一击。② 圣念者（心灵类神授职业，`ForkMantles.ByDeity`）没有神祇时算 `Fallen`（`OW_FALLEN_<职业行>` 的效果照旧，不必另设变量；有神祇就恢复）。③ 跟动植物说话多一个问题 5「最近有什么经过这里」（OpenWinter.NatureTalk 的 nTopic＝5；答案来自 `ForkTraces` 这个区域记的进入／离开，约几小时前，保留时数看 OW_TRACE_HOURS，预设 24；OW_TALK_5 可改写）。施行 1 分钟不用新接口：`fork_casttime` 填那个法术行、`Seconds` 60。④ `fork_variant` 新选填栏 `Counts`（见表那一行；魂裔牧师 1 级取代驱散不死但算有驱散不死的先决条件，次数不算）。⑤ `fork_variant` 再加选填栏 `MonkAcLoss`、`WildSize`、`SpontCureLevel`（鳞族武僧、半身人德鲁伊、魂裔牧师 9 级，需求 453 (2b)）与函数 OpenWinter.WildShapeSizeAdjust、OpenWinter.SpontaneousCureLimit（ow_inc 同名 OW_）。⑥ 自然灾害（熔岩、流沙、雪崩）：来源物件设整数 OW_TERRAIN_HAZARD＝1，对它的反射豁免也加陷阱感知（PnP）。⑦ 诚实之域可以先掷法术抗力：OpenWinter.TruthZoneResistance（需求 260）。⑧ 伪造感觉的其他感官：OpenWinter.SenseAs、OpenWinter.SenseAsWhat（需求 263）。⑨ 超能共鸣（需求 244）：两人以上的共鸣里每个成员陆地速度最多 10 尺（只 PnP）；OpenWinter.MetaconcertMember、OpenWinter.MetaconcertSpendXp 给脚本分摊属性伤害与经验成本。⑩ 魔魂壶（需求 98）：附身前在附身者身上设 OW_POSSESS_MIND＝1，附身期间宿主的智力、感知、魅力用附身者的，宿主身上有 OW_SOUL_IN_JAR；基础攻击加值与基础豁免也用附身者的（PHB：宿主只出体能属性与天生能力）。⑪ 传奇外推（需求 226）：引擎里唯一以职业等级算的豁免 DC（fork_onattack 的恐怖气场，FearClass）改用 ForkClassExtend.DCLevel：进阶职业超过 10 级的部分只算一半（只 PnP）；脚本自己算 DC 用 OpenWinter.ClassDCLevel。⑫ 函数 OpenWinter.PowersCheck（ow_inc：OW_PowersCheck）、OpenWinter.PowersChance：鸦阁「其他可疑行为」的力量检定，好／中立的鸦阁牧师（`fork_turnkind` Retry 的行）失败机率加倍，上限 100，结果同样记在 OW_POWERS_CHECKS／OW_POWERS_FAILS。 不照书／没做：吟唱（需求 109）本来就有 OpenWinter.SongHears（范围内、没被沉默、听的人不聋）；火焰扑灭权杖的待命反制（需求 397）引擎没有待命行动，没做；魂裔牧师 9 级只拿掉 5 环以上自发治疗、半身人德鲁伊的体型限制：引擎没有自发治疗与野性变身体型限制，只给了 fork_variant 的栏与问的函数；超能共鸣「用最高显能者等级」原书没有。 |
| 203 | 需求 497 照本机《城主指南》中译核对后改正（版本 202 那行的算式与预设值作废）：①遭遇等级照表 3-1 本身：fork_el 现在是整张表（Level 与 Two Three Four Five Seven Ten 各栏的挑战等级，多个用 | 隔开，分数写 1/2），内置全表；同一挑战等级的一群取「行里写着它」的最高等级，超出表（挑战等级 20 以上、超过 12 个）才用「每加倍 +2」；单个生物就是它的挑战等级；不同挑战等级的组按权重合并（与书上混合栏一致）。②队伍：书上没有队伍人数的调整数字，只说大队伍可面对较难的区域，小队伍较简单；所以 fork_party 内置空（不调整），要调整的模组自己写。Budget 的三档改成表 3-2 的带：简单（低于队伍等级，最高 Easy）、有挑战性（等于，Fair）、非常困难（高 1 至 4 级，最高 Hard＝队伍等级+4）；5 级以上是过度艰难。新增 EncounterBudget.Classify(EL)（EncounterDifficulty）。③财富表 5-1 内置数字与书核对一致；书上没有 1 级这一行，1 级回 0。④新增 ForkEncounterBudget.TreasureCap(world, 遭遇等级)：表 3-3 每场遭遇的宝藏总值（fork_treasure，内置 1–20）。 |
| 202 | 需求 497（V 线 AI 城主，只是查询，PnP、经典都能问）：ForkEncounterBudget——Budget(world, 队伍) 回平均等级（人数不是 4 时照 fork_party 调整：内置 1–3 人 −1、6 人以上 +1）和三档遭遇等级（简单＝调整后−1、公平＝调整后、困难＝调整后+1，Allows(EL) 问不超过困难）；EncounterLevel(world, 挑战等级列表)：同一挑战等级每加倍 +2（2 个 +2、4 个 +4、8 个 +6；中间四舍五入，fork_el 的 Count Plus 可逐行盖过），不同挑战等级的组按权重合并，挑战等级不到 1 的按 1 的个数折算；WealthCap(world, 等级)：《城主指南》表 5-1「角色各等级财富」（fork_wealth，内置 1–20 级，超过表就取最后一行）。**EL 的公式与队伍人数调整是照书的规则写成的算式，我没读到书上的表原文，请有书的人对照 Table 3-1 与队伍人数调整的页，不同处写进 fork_el／fork_party。** |
| 201 | 需求 496（V 线 AI 城主）：神谕 world.Oracle.Ask(可能性, 在场的人, 要不要显示)：引擎用战斗骰掷 d100，按 fork_oracle 的行（可能性＝行号，0 最不可能；内置 9 档）回「是／是但有代价／否／否而且更糟」（OracleResult：答案、掷骰、门槛、可能性、转折词索引与词）；掷到 11、22…99（对子）时再从 fork_oracle_twist（Word，选填 Zh）抽一个转折词（没有表用内置 20 个）。玩家看到「【神谕】掷骰 47（≤50为是）：是，但有代价　转折：…」，不带问题；在场的人给了就只给那个区域的玩家看，不给就全部玩家，要不要显示为 false 暗骰。 |
| 196 | 需求 498（V 线 AI 城主）：`world.Events` 再加：`PlayerRestStarted`／`PlayerRestCancelled`（玩家开始休息／休息被打断；完成是 489 的 `PlayerRested`）、`PlayerDowned(pc, killer)`（玩家掉到 0 血以下但还没死，OnPlayerDying；死了是 `CreatureDied`）、`QuestChanged(pc, 任务标签, 状态, 是否移除)`（日志任务变动：AddJournalQuestEntry／RemoveJournalQuestEntry 与动态任务；module.jrl 里没有的任务标签不触发）、游戏时间到点 `world.Events.At(游戏小时, 回呼)`／`AfterGameHours(小时, 回呼)`（`GameHours`＝日历天数×24＋当天小时，改时间倍率不影响；SetTime 往后跳会把跳过的闹钟都响；不存档，读档后由设闹钟的系统重设）。战斗结束用 489 的 `CombatEnded`。 |
| 187 | 需求 494（V 线 AI 城主，资料表工具）：新表 `fork_ai_tools`（Name Label Description Params Level Script）与脚本约定变量，一张内置的能力卡 `module_tools` 把表的每一行做成一个工具，细节见表那一行；没有表就没有这些工具，表后来才进来也会自动读到；等级实际不低于 3；这些工具一律标成不可逆（脚本撤不回，城主要先让玩家确认）；写错的行跳过并列出原因（`ModuleToolsCard.Skipped`）；名字跟别的卡的工具重复的那一行跳过。收集器新增 `IAiDmDynamicCapability`（工具会变的卡，用 `ToolsVersion` 判断要不要重读）。`ScriptHost.Has(脚本名)` 问脚本能不能跑。不加脚本函数。 |
| 186 | 需求 493、499、495（V 线 AI 城主，能力卡）：服务器端 C# 契约 `IAiDmCapability` 与收集器 `world.AiCapabilities`（`AiDmCapabilities`），不加脚本函数、变量、表。系统（任何类，是 IWorldSystem 就用世界里那个实例）实现一张能力卡：`Name`（小写 snake_case，全局唯一）、`Summary`（英文一两句，≤160 字）、`Guide`（英文规则摘要，≤1200 字，卡打开时才给）、`Covers`（这张卡代表哪些类，至少一个）、`Tools`、`Events`、`Scene(w, party)`（只在相关时回几行英文事实，非空＝这次自动打开这张卡的工具）。工具 `AiDmToolSpec`：`Name`、`Level`（1 旁白 2 NPC 3 遭遇与环境 4 任务与奖励）、`Params`（`AiDmParam`：型别 String／Integer／Number／Boolean／StringArray／ObjectId，必填、范围、选项、字数）、`Check`（碰世界的检查，回 null 或拒绝理由）、`Execute`（回 `AiDmDone`：结果句、可选的撤回动作 `Undo`、`UndoLabel`、`Touches` 动到的对象 id）；`Resident` 常驻、`Irreversible` 不可逆要玩家确认（主机可另加严，只能加不能放宽）。收集器：`Validate`（参数、级别、字数；不碰世界）、`Preview`（验参数＋卡的 Check，不执行）、`Run`（验、查、执行并记历史）、`Catalog`、`ResidentTools`、`ToolsOf`、`OpenCards`、`ToolsFor`、`SceneFacts`（每卡最多 3 行、每行 200 字）、`Describe`、`Properties`／`Required`（给供应端的 JSON schema）、`Refresh`、`Notify`／`Notified`（系统告诉城主发生了什么；没声明的事件被拒）、`History`（最近 10 笔，新的在前，只放内存）、`Undo(id)`（任一笔可撤，但后面有没撤回、动到同一批对象的就拒绝并说明，不连锁；撤回自己检查前提）。卡的结构有错（名字、等级、参数、事件、字数限制、没有 Covers）收集时就抛例外并列出全部问题。测试 `AiDmCoverageTests`（需求 495）：每个 IWorldSystem 与 `Rules/Fork*` 类要么被某张卡的 Covers 盖住，要么在 `AiDmExempt.tsv` 写明理由；现在只报告不失败（`Strict` 改 true 才失败）。新系统的设计检查单见 设计-493-能力卡.md 第 14 节。 |
| 183 | 需求 491（V 线）：城主要求检定。C# `ForkChecks.Request(world, 生物, 种类, 编号, DC, 理由, 回呼)`（`Rules/ForkChecks.cs`）：种类 0 技能（技能列号）、1 豁免（1 强韧 2 反射 3 意志）、2 属性（0–5）；引擎照 3.5 掷骰并带上该生物自己的全部加值：技能检定 d20＋技能值（不会自动成败，走 `SkillSystem.Check`）、豁免 d20＋豁免值（天然 1 必败、20 必成，走 `RollSave`，免疫算成功、没有骰值）、属性检定 d20＋属性调整值＋该属性检定的额外加值（`ForkClassRules.AbilityCheck`）；回传并交给回呼 `CheckResult`（骰值、加值、总和、是否成功、是否免疫、理由）；战斗记录的那一行带理由，玩家另收 notify `check-result`。`dm-action` 加 `check` {target, type skill/save/ability, value 编号, amount DC, text 理由}，发 `NWNX_ON_DM_CHECK_BEFORE/_AFTER`（`TYPE` `ID` `DC` `REASON`）。`CreatureRules.RollSave` 多两个选用参数 `reason`（写进行末括号）和 `rolled`（回报最后的骰值与加值）。不加脚本函式。 |
| 182 | 需求 490（V 线）：动态任务——`JournalService.SetDynamic(pc, 编号, 标题, 正文, 状态, 来源, 整队)`／`RemoveDynamic`／`Dynamic`／`ListDynamic`；脚本 `OW_JournalSetDynamic`／`OW_JournalRemoveDynamic`／`OW_JournalDynamicState`／`OW_JournalDynamicCount`／`OW_JournalDynamicInfo`（引擎函数 `OpenWinter.JournalSetDynamic` 等）。notify `journal` 照一般任务送，`tag` 是 `dyn:`＋编号，多 `dynamic`:true、`source`（来源名）、`failed`（状态 2）；开日志窗口时 `journal-reset` 后一起重送。存在角色局部字串 `OW_DQ_`＋编号，随角色存，旧存档没有就是没有。状态变动发 `QuestChanged`。 |
| 181 | 需求 488（V 线）：旁白。C# `world.Narrate(文字, NarrateScope.Of(玩家)／Of(区域)／All, 样式, 来源名)`（`Narration.cs`），回传收到的玩家数；notify `narrate` {text, style 0 一般／1 场景标题／2 城主私语, from 默认“城主”}，同一段文字也进聊天记录（服务器讯息）。脚本 `OW_Narrate(oTarget, sText, nStyle)`（目标：玩家生物＝他；区域＝区域里的玩家；`GetModule()` 或无效＝全部在线玩家）。`dm-action` 加 `narrate` {text, target? 玩家或区域（省略＝城主所在区域）, value＝样式, name＝来源名}，发 `NWNX_ON_DM_NARRATE_BEFORE/_AFTER`（`TEXT` `STYLE` `FROM`，指定目标时加 `NUM_TARGETS` `TARGET_1`）。客户端显示（横幅）由客户端线做。 |
| 180 | 需求 486（V 线）：无连线的城主身分 `DmActor`（`DungeonMaster/DmActor.cs`）：名字＋可选的身体生物；`PlayerSession` 自动转成它，原有呼叫不用改。`DMActions.*`（含 `Say`／`Emote`／`MoveTo`／`Follow`／`Attack`／`Stop`／`Narrate`）与 `DMCreator.Spawn` 都收它，由服务器端系统在游戏线程呼叫。`NWNX_ON_DM_*` 事件照发，OBJECT_SELF 是它的身体生物、没有身体就是模组，skip 照样能取消。要身体的动作（跳到目标、召唤、拿走物品进它的背包）没有身体就回 false；附身（`Possess`）要连线。`DMActions.Allowed`／`Source` 可查。 |
| 179 | 需求 489 其余事件（V 线）：`world.Events` 再加 `CombatStarted(区域, 玩家们)`／`CombatEnded(区域, 打过的玩家们)`（区域里原本没有玩家在战斗、现在有了；之后连续一轮（6 秒）没有玩家在战斗才算结束；一秒查一次，城主及其化身不算）、`PlayerRested(pc)`（休息完成）、`CreatureDied(死者, 凶手或 null)`（任何生物，玩家也触发）、`ConversationStarted(pc, npc)`（对话第一句通过条件、窗口要开了）。 |
| 178 | 需求 487 其余动词（V 线 AI 城主）：`dm-action` 加 `emote` {target, value 动画编号 ANIMATION_*, amount 秒数（循环动画）}、`move-to` {target, pos, value 1＝跑}、`follow` {target, item＝要跟的物件，2 米，不会自己停}、`attack` {target, item＝攻击对象（同区的生物、门、可放置物）}、`stop` {target}（清动作、停下）。目标限活的非玩家生物（非城主化身、不是 SetCommandable(FALSE)）；命令取代它原来在做的事。各发 `NWNX_ON_DM_<EMOTE|MOVE_TO|FOLLOW|ATTACK|STOP>_BEFORE/_AFTER`（`NUM_TARGETS` `TARGET_1` 加 `ANIMATION` `DURATION`／`POS_X` `POS_Y` `POS_Z` `RUN`／`LEADER`／`VICTIM`），skip 就取消。C# 入口 `DMActions.Emote／MoveTo／Follow／Attack／Stop`（`DMActions.CanCommand`）。 |
| 177 | 需求 489（V 线 AI 城主，第一批）：服务器端 C# 事件 `world.Events`（`ServerEvents`，给 `IWorldSystem` 订阅，游戏线程触发、处理器出错只记日志不影响别人）：`PlayerChatted(Creature pc, ChatChannel channel, string text)`——聊天真的送出之后才触发（被禁言、唱法术沉默、被模组 OnPlayerChat／NWNX 聊天脚本吞掉或清空、`/指令`、传讯术耳语链接的不触发；DM 频道也触发，`pc` 是城主化身，要只看玩家的自己跳过 `ChatChannel.Dm`）；`PlayerEnteredArea(Creature pc, Area area, bool firstTime)`——区域的 OnEnter 跑过之后（换区、登入、传送都算；城主与其化身不算玩家）。`firstTime`＝这个角色从没进过这区，记在角色局部字符串 `OW_AREAS_SEEN`（区域 resref 小写，前后与之间各夹一条竖线，随角色存）。不加脚本函数。 |
| 176 | 需求 487（V 线 AI 城主）：`dm-action` 加 `say` {target, text, volume 0 说话／1 低语／2 喊}——让非玩家生物（活的、不是城主化身）、可放置物、门说话，不必附身；走 `World.Speak` 同一条路（沉默的歌者不出声、NWNX 聊天脚本可吞、语言与偷听、旁人 OnConversation 聆听照旧），一行最长 1000 字；C# 入口 `DMActions.Say(world, session, target, text, volume)`（给 486 的无连线执行者再接）。发 `NWNX_ON_DM_SAY_BEFORE/_AFTER`（`NUM_TARGETS` `TARGET_1` `TEXT` `VOLUME`），BEFORE 被 skip 就不说。emote／move-to／follow／attack／stop 之后的级数再做。 |
| 174 | 需求 485（机关人·活体构装，只 PnP，Eberron 设定集第 20 页、MM3「活体构装」）④生命 0 点：仍站着（disabled）；−1 到 −9：inert（昏迷＋无助，不流血），到死亡门槛才死。玩家的活体构装一濒死就被定住（不流血），世界里的生物套一个标签 OW_INERT 的麻痹效果，治疗到 0 以上、休息就解除。表 `fork_heal` 的 Kind＝INERT 行决定谁。原文：「处于瘫痪状态的活体构装生物的生命值并不会更进一步地下降」；英文 ECS 同。生命正好 0（disabled，MM3、ECS）：站着、能指挥，每轮只能一个移动或标准动作（不能整轮动作、全攻击只打一下），激烈动作原书不扣血，引擎本来也没有这条。 |
| 173 | 需求 485 ③：医疗子学派治疗减半。`fork_heal` 的 Kind＝SPELL 行：治疗效果（EffectHeal）来自匹配的法术（可按 School／Descriptor／Subschool 筛，同 `fork_magic`；都空＝所有法术；没有法术号的治疗只匹配没有筛选的行），数值乘 Percent％（取最低一行；在强力、扩大等调整之后）。机关人填 Race 149、Subschool 医疗的位值、Percent 50。 |
| 172 | 需求 485 ②：活体构装不自然回复生命。`fork_heal` 的 Kind＝NATURAL 行：休息不再把生命补满（法术位、专长次数照恢复，非致命伤害照清）；治疗法术、再生效果照常。 |
| 171 | 需求 485 ①：`fork_fortify` 表（只 PnP）：Race（racialtypes 行）、Feat、Class＋MinLevel（有就都要符合，至少写一项）、Percent：重击与偷袭有这个机率落空变成普通攻击，取最高一行；机关人 25％。贝诺巫妖的等级本来的护命仍有效，两者取大（也可以在这张表写 Class 519 MinLevel 2→25、3→50）。 |
| 163 | 需求 76 第二批（只 PnP）：同类加值不叠加再接上护甲等级、伤害、速度、临时生命。①护甲等级：游戏本来分的五种（护甲、盾牌、天生、偏斜、闪避）照旧；效果或物品属性的加值如果是别的类型（增强、洞察、士气、幸运、神圣…，由标记、`fork_bonus_type` 的 Stat 写 AC，或物品列 ForkBonusType 说了算）进一个池，同类取最大，加到偏斜那一栏；脚本 Grant 给护甲等级的加值与同类型的已有加值取最大（偏斜、护甲、盾牌、天生也算进去）。②伤害：效果的伤害加值（DAMAGE_BONUS 那种）有类型的，按伤害种类分开，同类取最大；没类型的照旧相加。③速度：效果的移动速度加成有类型的，同类取最大百分比，不同类型相加；Grant 的速度（尺）与之取最大（30 尺＝100％）。④临时生命：同一法术（同一法术号）再落到身上，不再相加，取最高那一个取代；不同法术照旧相加（3.5 FAQ）；法术抗力本来就取最好的，不改。 |
| 162 | 需求 76（同类加值不叠加，只 PnP，第一批：能力、豁免、技能、攻击）：同一个数值上，同一种类型（增强、洞察、士气、幸运…）的加值只取最大一个；闪避、情境、无类型各来源相加（同一来源只算一次）；罚值照旧相加。类型的出处：效果上的标记 OW_BT（新函数 `MarkBonusType`、ow_inc 的 `OW_EffectBonusType(效果, 类型)`）；没有标记就看法术在新表 `fork_bonus_type` 里的行；物品属性看 `itempropdef.2da` 的选填列 `ForkBonusType`，没有就是增强（开了装备同类取最高时，与以前一样）。谁都没写类型的加值照旧（同一法术取最大、不同法术相加）；生物皮肤、生物武器栏位上的不动；NWNX NoStack 设了规则的那一类仍由它管。脚本给的 `Grant` 本来就分类型，现在也和同类型的效果、物品取最大（不再各算各的）。经典规则、旧存档不变。AC、伤害、速度、临时生命、法术抗力是第二批。 |
| 161 | 需求 484（冒险者手册改名）：客户端请求 `handbook` 与旧的 `prc-options` 一样（送 `rules-info`、开 PRC8 选项对话），旧名留着给旧客户端；对话标题 prc_switchesc 由 "PRC options" 改为 "Adventurer's handbook"（PRC8 脚本文件名不动）。162–… 之间的号是别的线的。 |
| 145 | 不照书补回（踩踏、陷阱攻击、破门）：①踩踏照原书——比它小一级就算（原来小两级）、反射豁免成功伤害减半（原来无伤）、对手可选借机攻击（−4）或豁免，选择写在对手的生物整数 `OW_TRAMPLE_AOO`（1 借机、0 豁免），没填时玩家豁免、非玩家自己挑好的（豁免过不了七成就还手）。②陷阱攻击掷骰（只 PnP）：traps.2da 选填列 `ForkAttack`（攻击加值）或陷阱物件整数 `OW_TRAP_ATTACK`，有了就在陷阱触发时掷 d20＋加值对受害者 AC（天然 20 必中、1 必失；AC 含陷阱感知与破墙者的陷阱防护加值），结果留在陷阱整数 `OW_TRAP_HIT`；没中就不跑陷阱脚本。函数 `OpenWinter.TrapAttack` 给自己掷的陷阱脚本。③破门（只 PnP）：函数 `OpenWinter.ForceOpen` 用力量检定撞开锁住的门或容器，标准动作，DC 取物件整数 `OW_BREAK_DC`、没有就按硬度（5 以下 16、7 以下 23、更高 28），加力量调整、体型（每大一级 +4）、`BreakStr`；成功门被撞毁、容器只开锁。 |
| 144 | 不照书补回（擒抱中施法）：擒抱中要施放施法时间超过一个标准动作的法术，一开始就拒绝，不再「试了才失败、法术失去」；`ForkPreCast.Check` 回 `grappledslow`，`CastSpellAction` 不扣施法位、提示一句中文。其他擒抱施法限制（姿势成分要定身、专注 DC 20＋法术环级）不变。 |
| 143 | 不照书补回（返回武器）：有返回能力的武器（`OW_RETURNING`、剑圣的返回力）丢出后离手进背包并锁住，一轮（6 秒）后才回到主手，这一轮不能再丢；`ForkItemLock.InFlight`／`SetInFlight`、`CombatSystem.SendBack`／`ComeBack`；`InventorySystem.Equip` 新增选填参数 `force`（不问熟练等条件）。 |
| 142 | 不照书补回（非致命 −4）：PnP 下，物品或生物有 `OW_NONLETHAL_WEAPON` 变量、而武器本身是致命的（不是 `fork_weaponuse` Nonlethal 的天生非致命武器，也不是生物自己的武器和赤手），攻击检定 −4（PHB 3.5 p.146）；经典规则不扣。`ForkWeapons.LethalAsNonlethalPenalty`，接在 `SituationAttackModifier`。 |
| 141 | 不照书补回（战栗做成引擎状态）：状态 `SHAKEN`（`ForkConditions.Shaken`，`OW_CONDITION_SHAKEN`；`OW_EffectShaken()`＝攻击、豁免、技能 −2 加标记）；引擎自己的恐惧（`CombatSystem.Frighten`、专长命中的战栗）做同样的标记效果，旧脚本打 `ZH_Shaken` 标签的效果也算，不会扣两次；PnP 下所有属性检定 −2（`ForkClassRules.AbilityCheckPenalty` 问 `ForkConditions.IsShaken`）。新函数 `OpenWinter.AbilityCheckRoll`（引擎替脚本掷属性检定：d20＋调整值＋`AbilityCheckBonus` 掷骰版，包装 `OW_AbilityCheckRoll`）。 |
| 139 | 需求 397 不动权杖放下的高度改成放下时让玩家选（使用者 2026-12-06 定；`prompt-choice`：贴地／膝盖／腰部／头部／头顶伸手可及，0／0.5／1／1.7／2.2 米），不再固定一米高。 |
| 138 | 需求 397 惊异权杖补回原书（只 PnP）：d% 表 `fork_rod_wonder` 的行 34–36 召唤（犀牛 01–25／象 26–50／老鼠 51–100）`Arg` 现为三个**生物蓝图** `zh_wonder_rhino;zh_wonder_eleph;zh_wonder_rat`（原为三个召唤怪物法术；模组要给这三个蓝图，没有就「权杖叫了，没有东西回应」）；召唤出来的生物是使用者的召唤物，一分钟（10 轮，施法者等级 10）后消失；`Rain`（31–33）除扑灭 60 尺内的生物与非魔法小火外，让该区域（室外）下一轮的天气变成下雨（`weather` 通知，一轮后恢复）；`Blind`：彩虹图案（91–95）改为权杖前方 **40×30 尺**的长方形（不再是 90° 扇形；使用者自己不受影响），强韧 DC 15、致盲 1d6 轮，蝴蝶（47–49）仍是 25 尺内所有生物（含使用者）反射 DC 14、两轮；`Size`：放大＝目标强韧 DC 13 不过则体型加一级（`OpenWinter.SizeChange` 同一套，十分钟，施法者等级 10），缩小＝使用者体型减一级（无豁免；书上是 1/12 高度，引擎只有一级的体型变化）；修了旧版放大的豁免判反了（原来是豁免过了才变大）；`Gems`：10–40 颗宝石（d31+9）化为一堆**金币**（一颗一个金币）掉在 30 尺射程的尽头，5d4 点伤害仍由路径上的生物平分。书上没有、引擎做不到的：幻觉（11–15）只发一句话、读心（21–25）只发一句话、青草／半透明／叶子／变色（Kind `Nothing`）只发一句话。 |
| 137 | 需求 397 灭火权杖补回原书（只 PnP）：持续的魔法火焰**压制六轮、不是驱散**——火焰法术在生物身上的效果、着火的武器、火系生物自己的火（天生武器的火焰伤害 `fork_natural` `DamageType` 火、`fork_aura` 光环）都压制 36 秒，之后恢复（新类 `ForkRodFlame`；`NullField` 的「放开被压制的效果」不会误放）；火系生物（亚种 Fire）多一个选项「压制它的火焰（六轮）」，中型以下 1 发、大型以上 2 发；**待命行动反制**：权杖持有者（权杖在身上、剩 2 发）正在对某施法者做反制法术动作（`CounterSpellAction`）、人在火焰法术落点 20 尺内，那个火焰法术被反制、花 2 发（不花法术栏位、不检定法术学）。 |
| 136 | 需求 397 警觉权杖补回原书（只 PnP）：使用时选项里原来的「警报」（一次性侦测）换成书上两项「把权杖插进地面」——**警示**（每天一次）：权杖落在地上十分钟（`ForkRodAlert`；物品整数 `OW_ROD_PLANT_UNTIL`、`OW_ROD_HOLDER`），120 尺内任何以持有者为攻击目标的敌对生物，持有者收到一句话与 `rod-detect` 通知 `kind:"alert"`（每个生物只通知一次）；同时 20 尺内友善玩家各收到敌人名单（`rod-detect` `kind:"alert"`，`count/nearest/list`），并受「祈祷术」（施法者等级 11，找 spells.2da Label `Prayer`，没有就略过）；有人把权杖捡起或十分钟到就结束。**活化物体**（每天一次）：权杖落地处施「活化物体」（Label `Animate_Objects` 或 `AnimateObjects`，施法者等级 11，法术自带的 11 个小物件／11 轮；模组没这个法术就说「权杖没带动任何东西」）。 |
| 135 | 需求 397 安全权杖补回原书（只 PnP）：进入＝持用者**与碰触权杖或手牵手连成一串的生物**（每个与已在串里的生物相距 ≤ 2 米，最多再带 199 个；`ForkRods.Chain`）；不是持用者的友方（队友、同伴、召唤物）的生物视为不愿意，意志豁免 DC 17 通过就不去（链仍可经过它）；乐园里不老化——进去时记年龄（生物整数 `OW_ROD_SAFE_AGE`），出来时用年龄系统的 `AgeBy` 把乐园里多出来的年数还回去；天生医疗加倍——每天生命值 2×等级仍有，**能力值伤害每天恢复 2 点**（新函式 `ForkAbilityRecovery.Recover(world, creature, 点数)`：长期的 `EffectAbilityDecrease`〔非隐藏、非天生、Tag 不是 `OW_DRAIN`〕每项能力最早的先扣；权杖枯萎的重击吸取现在带 Tag `OW_DRAIN`，不会自己回复）。 |
| 134 | 需求 397 不动权杖补回原书（只 PnP）：`rod-fixed` 通知多带 `load`（8000 磅）与 `pushDc`（30）；推动「每轮最多十尺」——同一轮（6 秒）内第二次推只回一句话（物品整数 `OW_ROD_PUSHED`）。**8000 磅承重引擎做不到**：引擎里没有「谁站在／挂在东西上面」的重量，由客户端／模组决定；要真的承重要改走道网格，请 J 决定。 |
| 133 | 需求 397 蟒蛇权杖补回原书（只 PnP）：用权杖＝把它丢到地上（权杖离开背包、落在前方两米、上锁捡不起来；物品整数 `OW_ROD_HOLDER`、`OW_ROD_SNAKE_AT`），**这一轮结束权杖本身变成巨蟒**（`ForkRodSnakes` 每秒检查，读档也接得上；蛇带权杖的 +1 攻击与 +1 伤害，生物整数不变）；`rod-recall` 请求（无参数，整轮动作 6 秒后）把蛇变回权杖；离持有者超过 100 尺、换区域、被杀也变回权杖，**权杖落在蛇所在的地上**（解锁，需自己捡），被杀的三天不能再用（`OW_ROD_NEXT`）；`OW_ROD_SNAKE`＝蛇的编号、`OW_ROD_RECALL`＝召回完成的世界秒。 |
| 132 | 需求 474 ③ 配合魔法武器补回原书（ECS 专长原文：「在获得加值前必须花费 24 小时研究新武器」）：每把武器各自累计研究时间（物品整数 `OW_ATTUNED_<持有者编号>`）；拿在右手或左手的每个游戏分钟都算（时钟），另外有这个专长的玩家开始休息时会被问（通知 `prompt-choice`）要不要在休息中研究背包里一把还没研究满的魔法武器（有物品属性的武器），休息完整结束就给那把武器一次休息的时数（`ForkRestTime.Length`，缺省 8 小时＝480 分钟），取消的休息不算；研究满 24 小时（1440 分钟）为止。换新武器当然要重新研究（每把各自的计时）。 |
| 131 | 需求 469 岩弹补回原书（DMG 攻城器「重型投石机」与表 3-26、City 攻城魔像，使用者要求照书）：①操作检定改成 d20＋基本攻击加值＋智力调整值（无智力＝0）＋表 3-26 的调整值＋超距罚值（每超一个射程增量 −2，魔像条目写「如常」）对 `AimDC`（15），不再有自然 20／1 的自动成败；表 3-26：目标方格在视线外 −6；失手之后下一次：看得见弹着点每次失手 +2（至多 +10），只有瞭望手（同阵营、看得见目标的生物）看得见则每次 +1（至多 +5）；击中后每次都击中同一方格，直到改瞄准另一个目标（生物整数 `OW_HURL_TARGET_<Label 小写>`、`OW_HURL_MISSES_`、`OW_HURL_HIT_`，引擎自己记）。②方格内的放置物与门也受伤（同样的伤害，没有豁免、没有硬度外的减免；剧情物件、静态物件不受）。③伤害种类缺省钝击。④新选填栏 `Reload`（移动动作数，每个 3 秒）：丢完装填这么久，期间魔像队列里加等待、冷却同长，之后它做别的事就更慢（书：两个移动动作，不做别的才每轮一次）；有 `Reload` 时不看 `Cooldown`。⑤新选填栏 `BigHD`、`BigDice`：生命骰达到 `BigHD` 时改用 `BigDice`（攻城魔像 31 生命骰以上 6d8：`BigHD 31`、`BigDice 6d8`，体型超巨型由 A／Q 另设）。攻城魔像的资料行改成：`rockshot OW_ROCKSHOT Hurl 200 5 6d6 1 Reflex 15 **** 3d4 15 2 31 6d8`（Cooldown 留空、Reload 2）。 |
| 130 | 需求 480（扩展书武器战斗吃 `fork_weapons.2da`，只 PnP）：物品有 `xWeaponType` 时，伤害骰（`DmgS`/`DmgM` 按持武者体型，双头武器两端各一）、暴击威胁范围与倍数（`CritRange`/`CritMult`，强化重击、锐利照原算法叠在表的范围上）、射程增量（`RangeFt`）、伤害类型（`Type`，新增武器类型码 6＝钝击加砍击，`CreatureCombatRules.WeaponDamageBits` 与 `WeaponAbilities.Fits` 认得）用表上的；`****` 或读不懂的格退回 base item；经典规则不变。`WeaponStats.KindRow` 记表的行；新文件 `Rules/ForkWeaponStats.cs`；`ForkWeaponEnds.Of` 对有行的武器改走它（不再查 `fork_weaponends` 借用 base item 的行）。熟练、专攻、武器专精等专长仍算在 `Borrow` 的 base item 上。`Special` 栏不接。物品说明（`InventorySystem.Info`）也显示表的暴击与伤害类型。；写 `或` 的格是持用者择一，物品整数 `OW_WEAPON_MODE`（0 第一个、1 第二个，没设取最后一个） |
| 129 | 需求 482（奇珍集市玩家上架开关，两套规则都有）：表 `fork_bazaar_switch`（Name Label Default）、请求 `bazaar-switch`、bazaar 的 store-open 多送 switches，细节见表那一行。128 是需求 481（fork_material 的价格倍数，见 128 那一行）。 |
| 128 | 需求 481（`fork_material` 价格倍数，只 PnP）：选填栏 `PriceMult`（百分比）、`Masterwork`、`AmmoAdd`、`MagicAdd`，见表那一行；材料固定加价改为照书在基础物品倍数之后才加（原来长剑精金会变 +6000）。ApiLevel 仍是 129（128 在 129 之后才做完，不降号）。 |
| 127 | 需求 469 第 3 项补（吸收肉体改回照原书，使用者指出不该省）：`OpenWinter.AbsorbBody` 多一个选填参数 sLose（先放弃哪些技能，skills.2da 行号或 LABEL，逗号隔开，原书「可以自己选要失去哪些技能等级」；空＝从最高的扣；ow_inc：`OW_AbsorbBody(..., sLose)`）；尸体现在必须是类人生物（种族 0–6、类哥布林、兽人、爬行类人），活的，或死了不超过 `fork_absorb` 那一行的选填栏 `Fresh`（游戏秒，空＝600；原书只写「刚死去不久」没有数字，600 是我们定的）；吸收后魔像占一个整轮动作（队列里加 6 秒等待）。FORK_API 125 列「不照书」里这三条作废，只剩：fork_absorb 的资料列要 A／Q 照原书表填。 |
| 126 | 需求 469 补（A 建表发现的缺口）：`fork_immune_fx` 新选填栏 `Local`（生物整数变量名，同 `fork_charge`）：这一列只对该整数不为 0 的生物算；空白或 `****`＝所有带 `OW_SPELL_IMMUNE` 的生物（旧资料照旧）。同一个法术有通用列和 Local 列时，生物有那个变量就只吃 Local 列，没有就吃通用列；有 Local 的列对没有变量的生物完全无效。龙石魔像（化泥为石治疗、化石为泥缓慢）和泥土魔像（化石为泥治疗）可以对同一个法术各有反应。 |
| 125 | 需求 469 第 3 项（尸体魔像「吸收肉体」，原书：HoH《惊骇英雄》怪物「死尸魔像」，本机 3R `7 扩展全新体系/HoH惊骇英雄/生物/怪物/死尸魔像.txt`，只 PnP）：函数 `OpenWinter.AbsorbBody`（ow_inc：`OW_AbsorbBody`）；新表 `fork_absorb`；生物整数 `OW_ABSORB_FLESH`（1＝这只魔像会吸收）、`OW_ABSORB_FEAT`、`OW_ABSORBED`。**不照书**：「整轮动作」没做（立即完成，要限制就由脚本管）；原书「可以自己选要失去哪些技能等级」改成自动从其他技能里最高的开始扣；引擎不检查「刚死去不久」与「类人生物」（只排除亡灵、构装、自己、已被吸收过的），由调用的脚本挑尸体；新的身体部分只给原书表里的技能与一项能力，表里的列要 A／Q 填（原书表：眼 搜索、侦察，黑暗视觉；耳 聆听，盲感；舌 交涉、表演（歌唱）、语言；手 攀爬、开锁、手上功夫，宿敌／急速连击／破*斩／偷袭；脑 知识；心 狂暴；腿 躲藏、跳跃、潜行，反射闪避／快速移动）。 |
| 124 | 需求 474 第二项（艾伯伦战役设定集专长「额外戒指」，feat.2da 的 `LABEL`＝`ZH_ExtraRings`，找不到那一列就不生效；两种规则都算）：新装备槽 18（`LeftRing2`＝0x40000）、19（`RightRing2`＝0x80000），存档格式不变（`Equip_ItemList` 的 StructType 就是槽位元，旧存档照读；**新存档里有这两格的角色在旧版本上这两枚戒指会读不到**）。只有持专长者能把戒指（基底物品可装左或右戒指的）放进 18、19；没专长或不是戒指一律失败（`InventorySystem.Equip`、`SlotMask`）。双击／`equip` 请求不指定槽时（`InventorySystem.AutoSlot`）：有专长的戒指依次放左、右、18、19 里空的，四枚都满就像原来一样替换左戒指；没专长照旧。`ForkExtraRings` 每 5 秒检查：没专长却戴着 18／19 的戒指（掉专长、读档）就摘到背包，背包满了放在脚下，并提示玩家。脚本：`GetItemInSlot(18／19, 生物)` 可用（槽号范围放宽到 0–19），没有新常数与函数，脚本要判断能不能用就看 ApiLevel≥124。客户端：`inventory-open` 通知顶层多一个布尔 `extraRings`（有专长＝true）；`equipped` 里 `slot` 可能是 18、19；每件物品 `info.slots` 和 `item-info` 的 `equipSlots`、地上物品的装备槽位掩码，对有专长的人，戒指多带 0xC0000。尸体掉落、灵体投影、重生把 18、19 当成普通衣物（`EquipSlot.Worn`）。|
| 123 | 需求 469 第 1、2、5 项（构装的特殊能力，只 PnP，原书：攻城魔像／墓土魔像／龙石与铁龙魔像）：① `fork_breath` 新 Shape=`Hurl`（投掷到一个方格，攻城魔像的岩弹）：LenMin＝射程增量（尺），Width＝落点方格宽，Dice＋新选填栏 `StrMod`（1＝加力量调整值）为伤害，Save／DC 照旧（范围内的生物都吃）；新栏 `AimDC`（缺省 15）：施放者 d20＋基本攻击加值（每多一个射程增量 −2）≥AimDC 才落在目标上，自然 20 必中、自然 1 必失手，失手落点偏 15 尺×（增量数＋1），方向 d8（1＝往后，其余顺时针）；新栏 `Ammo`（`3d4`）：第一次丢时掷出携带的发数，存在生物整数 `OW_AMMO_<Label 小写>`，每丢一发减一，没了回 −9（`BreathNoAmmo`）；Hurl 必须有目标物件，超过十个射程增量回 −4。② 生物字串 `OW_SOILED_WOUND`＝骰子（`2d4`）：这只生物的近战命中造成伤害后，一轮（6 秒）后目标再受这些骰子的负能量伤害（亡灵、构装不受；每一击都算；经典规则无效，墓土魔像的土污创伤）。③ `fork_energyheal` 新选填栏 `CureSlow`（1＝这一列治疗的同时解除身上所有缓慢，铁龙魔像的火焰）。**不照书**：岩弹物体不受伤（只打生物）；「两个移动动作装填」只做成 Cooldown 1（每轮一次）；瞭望手与视线外的调整值没做；墓土魔像「之后深嵌入伤口」原书没有后续规则，没做（出处：《死灵之书》Libris Mortis 第六章怪物「墓土魔像」条目的「土污创伤」，本机 3R 译本 `6 种族书/LM死灵之书/6怪物/墓土魔像.txt`；译本文本没有标原书页码，只有网站页号 313，不是原书页）；岩弹出处：《城市风貌》攻城魔像条目与 DMG 第三章攻城器、表 3-26；龙石、铁龙：《巨龙之书》魔像条目；鏽蝕免疫引擎没有鏽蝕不用写。第 3 项（尸体魔像吸收肉体）只给方案，第 4 项（龙骨魔像）与龙石、铁龙的法术反应用现成接口（`fork_aura`、`fork_natural`、`fork_immune_fx`、`fork_energyheal`），写法见 `專案資料/設計-469-構裝能力資料與方案.md` |
| 122 | 需求 469 第 6–10 项（构装特殊能力，只 PnP；新变量 `OW_NEEDS_RIDER`、`OW_MOTIONLESS_DC`、`OW_ALIGNED_ATTACK`，见变量表）：发条战马响应骑手、植园守卫静止偽装、发条修理匠阵营攻击。另外让已有的 OW_TREMOR（尺）真的生效：PnP 下，不在飞的观察者「知道」范围内站在地面（没在飞、没悬浮）的生物在哪里（同盲感，不看见它，隐形的全隐蔽照旧）；原来对地下掘地生物的感应不变。手下留情不用新接口：脚本按命令切换生物整数 OW_NONLETHAL_WEAPON（天生与徒手攻击全变非致命，引擎本来就没有非致命的 −4）。 |
| 121 | 需求 478（真龙的等级调整随年龄，只 PnP，无新脚本名字）：`fork_dragon` 加选填栏 `LA`（该年龄段的总等级调整，从那一列的 HD 起生效；空或 `****`＝沿用原来的 LA 来源）。PnP 的真龙，OW Info 的 LevelAdjustment／TotalLA、规则信息都用目前年龄段的 LA（脚本用 `OW_CreatureInfo(oPC, "LevelAdjustment")`；`"TotalLA"` 是它加引擎模板的 LA，不含 PRC 自己 templates.2da 的）；`Get2DAString("ecl","LA",种族行)` 不变（PRC 的 Get2DACache 以种族行为键全局共用，不能按龙的年龄答），所以 PRC 的经验与 ECL 要等 `inc_ecl` 的 GetTotalLA 改成在 OW 引擎、ApiLevel ≥ 121 时读 `OW_CreatureInfo(oPC, "LevelAdjustment")` 才会照年龄算。升龄后 LA 变了不扣经验、不降级，只改之后的需求。经典规则照 ecl.2da。 |
| 120 | 需求 474 第一批（艾伯伦战役设定集的两个制作专长，用 feat.2da 的 `LABEL` 认，找不到那一列就不生效；两种规则都算，原书专长没有经典版）：**魔杖熟稔**（`ZH_WandMastery`）：持有此专长的人启动魔杖（物品基底 46 魔杖或 106 附魔魔杖）时，那次施法的豁免 DC +2、施法者等级 +2（`SpellSystem.CastFromItem`；法杖不算）。**配合魔法武器**（`ZH_AttuneMagicWeapon`）：手上拿着带任何物品属性的武器（右手或左手），每把武器各自累计游戏分钟（物品整数 `OW_ATTUNED_<持有者编号>`，满 1440 分钟＝24 游戏小时即研究完成，随物品存档；每 5 秒按时钟前进量记一次，休息、跳过时间也算），完成后有此专长的持有者攻击与伤害各 +1 洞察加值（和机会攻击的洞察加值取较大者，不叠加），完成时发一句提示；没有属性的武器不累计、不给加值；没有专长不累计也不给。**不照书**：原书「换新武器要先研究 24 小时」，这里每把武器各自累计、不会因换武器清掉旧的；累计只在手上拿着（右手或左手）时算，背包里的不算；休息时选「研究武器」没做。第三个专长额外戒指（`ZH_ExtraRings`）还没做（要动装备栏与存档，等 J 定设计）。 |
| 119 | 需求 473（职业专长表逐列分规则）：`cls_feat_*` 新选填栏 `ForkRules`：`CLASSIC`＝只在经典规则算这一列，`PNP`＝只在 PnP 算，空、`****` 或没这栏＝两种都算（大小写不分）。`ProgressionRules.ClassFeats` 读表时就过滤（所以自选名额、推荐、合法性检查、到等级自动给予、墮落职业都当作没有这一列）；快取分两套规则，同一个世界中途切规则拿到对的结果；`ProgressionRules.RowApplies(世界, 表, 行)` 给直接读 cls_feat 表的地方用（不死闪避、反射闪避、推荐标记、龙骑甲判断已改用）。已选了不合法专长的角色：专长不会被删、读档不挡，只是合法性检查把它列成不合法。 |
| 118 | 需求 477（行为修正，没有新脚本名字）：墮落职业（需求 420）不再收走 PRC 放进每个职业专长表的通用专长（骑乘选单 1089、改代码开关 2285、结束魔法效果 2468、跳跃 2884、战斗招式等）：战士（4）和盗贼（8）的专长表都「给」（给予清单或到等级给）的专长算通用，`ProgressionRules.IsUniversalClassFeat(w, feat)` 回 true（快取，资源改了就重算）；`ForkFallen.Lost` 遇通用专长回 false，职业独有专长照旧失去。只 PnP（墮落本来就只 PnP）。 |
| 117 | 需求 476（行为修正，无新名字）：建角时的年龄也照 `fork_age_scale` 的倍率——服务器在角色拿到专长后再夹年龄（龙裔狗头人可到原上限的 5 或 10 倍）；`ForkAging.ScaleOf` 算同一个倍率；建角信息（race 的 `aging`）多一栏 `scales: [{feats:[专长…], mult}]`（Mult 大于 1 的行），客户端选了专长后年龄范围与阶段按选中的最大 mult 放大，旧服务器没有这栏就照旧。只 PnP。 |
| 116 | 需求 472：职业先决 `cls_pres_*` 新 ReqType `POWER`（ReqParam1＝spells.2da 行，一个灵能异能）：任一显能职业会这个异能（学会、给的、借的）就算；只 PnP，说明“Requires the ability to manifest …”。 |
| 115 | 需求 470 第 2、4、6 项：①`fork_spellres.2da`（Feat Race Class MinLevel Value PerLevel，同 `fork_powerres`，取最大列，只 PnP；例纯种蛇人 Race=220 Value=14 PerLevel=1，吉斯 Value=5 PerLevel=1）给法术抗力；②`fork_form` 选填栏 `Spell`（spells.2da 行）：施放这个法术（类法术能力、随意）就变成该形态，已在该形态再施放则变回；**任何 `fork_form` 形态都在生物死亡时变回原本样子**（书上一般规则，只 PnP；不照书：穿不上的装备不会掉在地上）；`fork_natural` 选填栏 `Poison`（poison.2da 行）：这件天生武器每次命中下毒（同命中下毒属性，蝰蛇咬）；③生物整数 `OW_NEXT_ROLL_BONUS_SAVE`：加在下一次豁免上（掷骰前，不论胜负用掉即清，只 PnP）。 |
| 114 | 需求 397 第五批之二（DMG 权杖，只 PnP；`fork_rod` 行 50）：**惊异权杖**（前置法术困惑〔spells.2da 行 26〕、施法者等级 10；打造者须是混乱阵营：`fork_rod` 新栏 **Align**〔选填，C 混乱／L 守序／G 善良／E 邪恶／N 中立，可多个：同一条轴上的字母任一即可，两条轴都问了就都要符合；空或 **** ＝不限；只在 PnP 生效，经典规则不问；打造前检查，不合给提示「Your alignment doesn't suit making this rod.」〕，惊异权杖填 C）。使用时掷 d%，查新表 `fork_rod_wonder`（Min Max Kind Spell DC Arg；引擎自带一张，DMG p.239 的 20 条全在；模组有同名表就用模组的）：Kind＝`Spell`（按 spells.2da Label 找法术，Arg＝`self`／`target`／`ahead:米` 加 `;cl:施法者等级`，DC 空或 0＝法术自己的）、`Delude`（以为发生了别的事，只发一句话）、`Thoughts`（只发一句话）、`Rain`（Arg＝米，扑灭范围内的生物和非魔法小火）、`Summon`（Arg＝三个召唤法术，掷 d% 选一）、`Blind`（Arg＝`米;轮数`，对范围内的生物豁免，不过致盲）、`Size`（Arg＝`enlarge`／`shrink`，+2/-2 力量敏捷十分钟）、`Gems`（Arg＝米，一道线上的生物共受 5d4）、`Petrify`（意志以外的强韧不过变石像，再对石像用一次变回）、`Nothing`（Arg＝grass／gaseous／leaves／colour，只发一句话）。**版本 138 起已照书：蝴蝶（本来就是 25 尺 2 轮）、彩虹图案 40×30 尺、放大／缩小改体型、宝石变金币、召唤犀牛／象／老鼠、下雨，见 138；仍不照书（引擎没有对应的东西，只发一句话）：幻觉、读心、青草、半透明物件、叶子、变色。** |
| 113 | 需求 397 第五批之一（DMG 权杖，只 PnP；`fork_rod` 行 49，「独有能力」随意使用）：**火焰扑灭权杖**（`fork_rod` 的 Uses 栏＝每日次数，这支 10；物品整数 `OW_ROD_USED` 今天用掉的次数、`OW_ROD_USED_DAY` 那是第几个世界日，过了一天重新算；前置法术烟火术〔spells.2da 行 3680〕、施法者等级 12）。使用后列出 10 尺内能扑灭的东西（提示选择 `prompt-choice`，选项后括号是花的次数）：着火的生物、非魔法的中型以下火＝不花；非魔法的大型以上火、魔法的中型以下火〔着火武器的火焰、火焰法术在生物身上〕＝1 次；魔法的大型以上火〔火焰法术的区域，如火球、火焰打击、火墙〕＝2 次；用权杖打火焰亚种的生物（近战接触，命中）＝6d6 点伤害、3 次。区域「是火」看 vfx_persistent 的 LABEL 含 FIRE 或 FLAME、「是魔法」看有没有法术编号（不是法术放的就算非魔法）、「大型」看半径或长宽的一半超过 1.5 米（5 尺）；火焰亚种看生物的亚种（见 `OW_SUBTYPE` 与 fork_subtype）。版本 137 起魔法火焰压制六轮与待命反制照书，见 137。**安全权杖改动（J 核过原书）**：每周一次（原写每日）；**版本 135 起这三项都照书，见 135。** |
| 112 | 需求 397 第四批（DMG 权杖，只 PnP；`fork_rod` 行 46–48，「独有能力」随意使用）：`fork_rod` 新栏 **Summon**（蟒蛇权杖的蛇的蓝图 `zh_rod_python`）。**蟒蛇**（+1 四尺棍；只有善良的生物能用〔善恶值 70 以上〕；使用后变成巨蟒为持有者服务，再用一次变回权杖；蛇离持有者超过 100 尺或换了区域就变回；蛇死了权杖变回、三天不能再用〔物品整数 `OW_ROD_NEXT`〕；物品整数 `OW_ROD_SNAKE` 蛇的编号；**版本 133 起照书：权杖本身变成蛇，见 133**）；**不动权杖**（使用后放在持有者面前一米高处，不管什么托着都不动，捡不起来〔物品整数 `OW_ROD_FIXED`＝1，同时上 `OW_LOCKED`〕；请求 `rod-release` {item}〔4 米内，落到地上、能捡〕与 `rod-push` {item}〔4 米内，力量检定 d20＋力量调整值 ≥ 30 则朝推的人面向移 10 尺〕；通知 `rod-fixed` {item, fixed, x, y, z} 在固定、放开、被推时发给看得到它的玩家；书上可承重 8000 磅，见 134；放下的高度书上没写，定一米）；**安全权杖**（每周一次〔七个世界日，物品整数 `OW_ROD_WEEK` 记到哪天；版本 113 改，原为每日〕，使用后现造一块独立区域「乐园」〔不是半位面，不长大，别人进不来，空了就拆〕，带持有者和 30 尺内的队友及从属，最多另带 199 个；停留 200 天除以人数（整日，至少 1 天）；里面每过一天每个人恢复 2×等级点生命，外面的危险碰不到；时间到、里面没人、或持有者在里面再用一次，所有人回到进来时站的位置；生物字串 `OW_ROD_SAFE_FROM`〔区域编号,x,y,z,朝向〕、区域整数 `OW_ROD_SAFE_ROD`〔权杖编号〕、`OW_ROD_SAFE_UNTIL`〔结束的世界日〕；版本 135 起手牵手进入、不老化、能力伤害恢复，见 135；吃喝不用管，游戏没有饥渴；乐园的地形固定为 ttr01 的 4×4 空地，模组没这套地砖就用不了；存档时人在乐园里的处理没做，读档后乐园不会自己结束）。 |
| 108 | 需求 471（星质导师快速创造，只 PnP）：`fork_spellaction` 加选填栏 Uses（要专长剩余次数，施放时扣）、Local（施法者整数局部变量不为 0 才算）；符合的行取代 `fork_powers` 的 Action（整轮异能可改标准动作）。 |
| 107 | 需求 470①：`fork_spelllike` 的 CL 栏可写 HALF（或 HD/2）＝生命骰一半，无条件舍去，最少 1（吉斯洋基人、吉斯泽莱人）。106 是别线的。 |
| 106 | 需求 397 第三批（DMG 权杖，只 PnP；`fork_rod` 行 42–45，「独有能力」随意使用）：`fork_rod` 新栏 **Base**（打造时的基础物品行；空＝44 空杖，拿不到手上）：凋萎、雷电、警觉、领主之力是轻锤（9）、毒蛇是重锤（122）。**吸收**（只对持有者一人瞄准、不是瞄准地点、不是自己放的法术或类法术能力：权杖吸进去、法术无效；物品整数 `OW_ROD_STORED` 现存环数、`OW_ROD_ABSORBED` 累计环数，最多 50，超过的那发照常生效；使用后一分钟内下一个法术位施法由权杖付：法术位不扣，存量减该环数；生物整数 `OW_ROD_RELEASE` 到期秒数；**不照书**：带在身上就算拿在手上，因为空杖拿不到手上）；**警觉**（+1 轻锤，拿在手上先攻 +1 洞察；使用后选：游戏里有的侦测邪恶／善良／混乱／守序、侦测魔法、识破谎言、光亮术、识破隐形（按 spells.2da Label 找，没有就不列），施法者等级 11 对自己放；或警报＝120 尺内敌意生物（同侦测敌人的通知）；**不照书**：插在地上的其他能力没做）；**连枷**（使用后选：权杖形态、+3 巨型连枷形态＝巨型锤 32〔游戏没有巨型连枷，骰数相同的双头武器〕、防护＝偏斜 AC +4 与豁免抗力 +4 十分钟，每日一次）；**领主之力**（+1 轻锤；每日各一次：接触定身〔近战接触攻击后施放 Hold_Person，施法者等级 19、DC 14〕、恐惧〔10 尺内敌人意志 DC 16，没过惊慌 19 轮；**不照书**：过了的「颤栗」没做〕、接触吸取〔2d4，意志 DC 17 减半，持有者回同样的血〕；形态：轻锤、+1 烈焰长剑、+4 战斧、+3 短矛；**不照书**：攀爬杆、撞锤、指北针没做，游戏没有攀爬与挖掘）。物品整数 `OW_ROD_FORM`（现在的形态）。 |
| 105 | 需求 457（种族级的玩家选择）：表 fork_race_choice（Race Group Feat Count Min NoneLA Name）；脚本函数 OW_RacePick、OW_RacePicked、OW_RacePickFinished（NWNX OpenWinter.RacePick、OpenWinter.RacePicked、OpenWinter.RacePickFinished）；请求 race-pick-list、race-pick 与通知 race-picks；变量 OW_RACEPICK_。见“种族的选择”。 |
| 104 | 需求 416 第 4 项（狼图腾野蛮人 5 级追踪）：`feat.2da` 选填栏 ForkTrack，1＝这个专长算「追踪」（Track，PHB；需求 614：2＝城市追踪，取代追踪——只在 City 地形能追，别处不行，游侠自带的追踪也被它顶掉）：用生存检定找到并跟随足迹，地面、数量、体型、时间、天气定难度，没有追踪只能跟难度 10 以下的；跟踪时半速无减值、全速检定 −5、两倍速 −20（迅捷追踪者全速无减值、两倍速 −10）。原有 PRC 追踪专长 2569 与游侠照旧算。只 PnP（经典没有追踪系统）。 |
| 103 | 需求 397 第二批（DMG 权杖，只 PnP；`fork_rod` 行 38–41，「独有能力」随意使用）：**金属与矿物侦测**（使用后通知 `rod-detect` {kind:"metal", count, nearest, list:[{id, bearing, distance, mass 磅, mineral}]}，30 尺内最大的金属堆先；**不照书**：不能指定要找哪种金属或矿物，因为引擎没有矿物资料；「金属」＝非木制武器、基础 AC 4 以上的盔甲、大盾塔盾、金币；矿物＝放置物上的字串 `OW_MINERAL`（名称）与整数 `OW_MINERAL_MASS`（磅））；**取消**（对物品使用，或对生物使用＝碰它右手、左手、身上盔甲中第一件，要近战接触攻击；DC 23 意志：有人拿着用持有者的意志，没人拿用 d20＋2＋施法者等级/2，等级取物品整数 `OW_ITEM_CL`（没设＝0）；没过就永久抽干所有属性，权杖随即毁掉；神器不受影响）；**统御**（120 尺内对持有者不友善的生物，近者先，合计 300 生命骰，智力 12 以上意志 DC 16 免；被支配直到再用一次放开；总共 500 分钟，物品整数 `OW_ROD_MINUTES` 已用分钟、`OW_ROD_RULING` 开始时间，用完化为尘土；**不照书**：命令违反本性时魔法中断没做，因为引擎分不出哪些命令违反本性）；**雷电**（+2；使用后问玩家选一项，新通知 `prompt-choice` {id, prompt, options:[{index, text}]}，回 `prompt-choice-answer` {id, index, cancel}：雷鸣＝一轮内下一击震慑 1 轮（强韧 DC 16 免）、闪电＝一轮内下一击多 2d6 电、雷鸣爆＝朝目标 30 尺锥 2d6 音波并耳聋 2d6 轮（强韧 DC 16 减半不聋）各每日一次；雷电齐发＝雷鸣爆加 120 尺闪电束 5d6 电（反射 DC 16 减半），每周一次、同时用掉当天的雷鸣爆；**不照书**：闪电「没打中但够接触攻击也有 2d6」没做；雷鸣震慑书上没写多久，定 1 轮）。物品整数 `OW_ROD_THUNDER`／`OW_ROD_SPARK`（已备好到第几秒）、`OW_ROD_DAY_<能力>`（用过的世界日）、`OW_ROD_WEEK`（下次能雷电齐发的世界日）。 |
| 102 | 需求 468（冒险者手册里的移植师）：请求 `graft-shops`（回通知 `graft-shops` {shops:[{shop, name, kinds, count, job:{graft, label, name, removal, hoursLeft, hoursAll, working}或 null}]}）、`graft-shop-open` {shop, bearer}（结束 prc_switchesc 对话，通知 `graft-shop-panel` {grafter, bearer, shop}，之后照 465 的请求用这个 grafter）；每个玩家每个 Shop 一个虚拟移植师（不在区域里），名字取 `fork_graftshop` 新栏 Name；各玩家各自一件委托、互不占用；虚拟移植师的活只要求委托对象还活着、不在战斗、没离开开工的区域；委托写进玩家字串、读档后重建；`rules-info` 多 `graftShops`（有 fork_graftshop 表为真）。 |
| 101 | 需求 397：侦测敌人权杖（`fork_rod` 行 37）：使用后通知 `rod-detect` {count, nearest, list:[{id, bearing 正北顺时针度数, distance 米}]}，60 尺内对持有者有敌意的生物，近者先；一次使用看一次（书上的十分钟没做）。 |
| 100 | 需求 440 补（第二批构装魔像）：`fork_breath` 的 ThenEffect 新值 Petrify（喷吐豁免没过永久石化）、Cooldown 可填纯数字回合；Line 形状本来就有。 |
| 99 | 需求 467（灵能抗力独立于法术抗力，PnP）：生物整数／所穿物品整数 `OW_POWER_RESISTANCE`、表 `fork_powerres`（Feat Race Class MinLevel Value PerLevel）给灵能抗力；灵能力量（`psi_pow_` 脚本或 fork_psionics 的力量表里的）查灵能抗力，法术仍查法术抗力；「穿透灵能抗力」专长降灵能抗力，不再降法术抗力；函数 `OpenWinter.PowerResistance`；角色表多一个 `powerResistance`。经典规则不变 |
| 98 | 需求 419 照原书核对（K2）：秘银护甲的熟练度也按轻一级算（重甲只需中甲熟练，中甲只需轻甲熟练；MIC「移动、擅长及其它限制」）；防具检定减值总共 −3 已含精制品的 −1（引擎本来就不另减，加测试）；重量仍减半；不采 RotW 的秘银表 |
| 97 | 需求 456 第 20、22、30 项：脚本函数 OW_Stabilize(生物)、OW_IsStable(生物)（NWNX OpenWinter.Stabilize、OpenWinter.IsStable，变量 OW_STABLE）；伤害护盾标签可带 BARE、REFLEX=难度、REFLEXNONE=难度（变量 OW_SHIELD）；OW_SendHome(生物, 旗标)（NWNX OpenWinter.SendHome）。 需求 456 第 34 项：feat.2da 栏 ForkRace、ForkMinCasterLevel（专长先决的种族与施法者等级）。 需求 456 第 26 项：fork_song 栏 Spell（原版歌当专长施放时算“正在唱”并问表演干扰）。 |
| 96 | 需求 456 第 47 项：`fork_keepform` 加选填栏 `Spell`（身上有这个法术编号的效果就算符合，契灵哈詹提 19026）；`Revert` 列在 `Petrify` 为 1 时石化也落下、一轮后解除（原来只有变形） |
| 95 | 需求 456 第 48 项：`fork_grafttype` 选填栏 KnowFeat（有该专长＝会做这类移植体，不看种族）。 |
| 94 | 需求 440 补：`fork_immune_fx` 新 Kind PARALYZE（Rounds 轮或 Dice，不豁免；绞杀魔像对魔绳术）。 |
| 93 | 需求 465（NPC 收钱代做移植）：函数 `OpenWinter.GraftShopPanel`／`GraftShopCommission`／`GraftShopPrice`（脚本 `OW_GraftShopPanel` 等）；表 `fork_graftshop`；请求 `graft-shop-offers`、`graft-commission`、`graft-shop-remove`、`graft-shop-cancel`、`graft-shop-resume`、`graft-shop-wait`，通知 `graft-shop-panel`、`graft-shop-offers`，`graft-result` 多 op（commission/remove/cancel/resume/wait/refund）；状态行 `graft/commission`。玩家付全额市价、不付经验；每 1000 gp 一天；取消或放太久（IdleDays）退回没做的部分。 |
| 92 | 需求 466 撤回：Family 与它的三处用法已还原（域法术只给单一法术，不连整组；防护阵营是 G11 资料问题）。另有：需求 456 第 27 项：OW_CastAs 多两个参数——豁免难度、效果持续秒数上限（旧写法不变）。第 24、28 项：掘地结束被推出地面可按距离受伤（变量 OW_BURROW_CRUSH）；脚本函数 OW_EffectSaveDC(效果) 读造出效果的施法的豁免难度（NWNX OpenWinter.EffectSaveDC）。 |
| 91 | （已在 92 撤回：域法术整组学会不符原书，防护陣營是 G11 资料问题。）需求 466：域法术若是主法术（spells.2da `Master`）或是主法术的子法术，整组子法术一起算——自动学会、法术书的域法术位、建角法术页、先决里的「已有法术」、能不能施放都一样（例：防护邪恶 138 带防护善 136、混乱 139、秩序 140；主法术 321）。资料不用改。 |
| 89 | 需求 440 例外法术（描述符）：新变量 `OW_SPELL_IMMUNE_DESC`、新表 `fork_spelldesc`；`fork_immune_fx` 多 Descriptor 列、Kind HASTE、HEAL 的 Dice 可写 LEVEL（影钢魔像：光亮法术加速 2d4 轮，阴影法术每等级治疗 1 点）。 |
| 88 | 需求 397 第 1 批（DMG 权杖）：`fork_rod` 表多 4 行（光辉灿烂＝魅力 +4；抵消＝高等解除魔法一日三次；枯萎、毒蛇，行 33–36）。枯萎：命中且造成伤害时意志以外的强韧（DC 17）不过，力量、体质各 1d4 暂时伤害，重击改永久吸取（书上「不造成生命值伤害」没做）；毒蛇：只有邪恶者能用，使用后十分钟内命中使体质 1d10 伤害、一分钟后再 1d10，强韧 DC 14，每周一次。 |
| 87 | 需求 456 第 11 项（万用法术，UA 变化师）：`fork_spellpick` 加选填栏 `AsSchool`（学派字母）：这一行选的法术对这个角色永远算那个学派（可选禁制学派的、已会的法术），记在生物字符串 `OW_SPELLSCHOOL`（`法术号:字母;…`），施法与专精学派判定读它。数据：法师 5/10/15/20 级各一行（Feat 29001、AsSchool T、Lists OWN） |
| 86 | 需求 146 补：PnP 难行地面（OW_DIFFICULT、地块、tileset 默认）进寻路：走一格难行地面的代价是 2 倍（极难行 4 倍），绕路更省就绕；不再取直线穿过比两端都差的地面。不受难行影响的生物（飞行、林地步法等）照旧 |
| 85 | 需求 456 第 12 项：`fork_specialatk`（403）加选填栏 `Prone`（1＝没过豁免的被撞倒）、`Half`（扫尾，0＝过豁免不受伤，默认 1 减半），409 的 `fork_bigattack` 独有部分并入；新数据写 403 |
| 84 | 需求 459 第 3 批补：隨從行為開關（CCOH 的 hench 面板）：请求 `hench-state` {target, flag, on}、`hench-states` {target}、`hench-mode` {target, mode, on}；通知 `hench-states` {target, flags{ranged,retryLocks,disarmTraps,search,stealth,busy}, distance 2\|4\|6\|0, healAt 75\|50\|25\|0}。flag 用原版 NW_ASC_* 数字（0x8000 远程、0x200 重试开锁、0x4000 拆陷阱、0x80 搜索、0x100 潜行；1/2/4 跟随 2/4/6 米、8/0x10/0x20 在 75/50/25% 治疗，两组各自互斥；0x40000000 忙，只能清除），存在随从的本地整数 `NW_ASSOCIATE_MASTER`（原版 AI 读它）。只准玩家自己的随从。`hench-mode` 同 `action-mode`，对象是随从。`hench-do` {target, action, object}（attack 攻击、openlock 开锁、disarm 拆陷阱、heal 治疗；回通知 `hench-do` {target, action, object, result}，1 已下令、0 拒绝、−1 这个动作还没做）；`hench-feat` {target, feat, sub, object 或 pos}（随从用自己的专长，同 `use-feat`；回通知 `hench-do` {target, action:"feat", object, result}，1 已请求、0 不是自己的随从或现在不能动）；还没做：hench-do 的 pickpocket／taunt／empathy／opendoor／lock／pickup／drop |
| 83 | 需求 456 第 19–34 项盘点：新函数 `OpenWinter.GrappleCheck`（31）、`OpenWinter.InWater`（21）；物品整数 `OW_NATURAL_TOUCH`（33，武器按接触攻击打）；其余项的答复见需求 456 状态 |
| 82 | 需求 96 后半（神祇给领域）：`fork_deitydomain.2da`（Deity＝角色上的神祇名，别名用 `\|` 隔开，不分大小写；Domain＝领域号；一行一个领域）。表里有该神祇就只给这些领域：建角、升级选领域、套装自动补全两个都要在里面，种族的 Must 领域也要在里面（不然报错）；表没列的神祇或没神祇＝不限。PnP。建角静态数据多一个 `deityDomains`（神祇名→领域号数组，给客户端筛选）。 |
| 81 | 需求 463 与 453（龙血术士 4 级）：`fork_variant` 新选填栏 `Pick`（`DOMAIN`＝`DomainGive` 写 `*` 的域由玩家选；`SPELL:每日次数`＝从职业已知的、低于最高环的法术里选一个变成类法术能力，该环已知法术 −1、该环与高一环各少一个法术位，每开新环可重选），客户端请求 `variant-pick-list {class}`、`variant-pick {class,label,value}`，通知 `variant-picks`（见「变体的选择」）。 |
| 80 | 需求 197（心力回馈多项属性）：请求 `psi-split {spell, burn:[力,敏,体,智,感,魅]}`，显现时引擎写 `OW_PSI_SPLIT_0`…`OW_PSI_SPLIT_5` 给灵能脚本（见「灵能点、灵能集中、显现选项」）。 |
| 79 | 需求 462（问玩家一句话／选一个生物）：函数 `OpenWinter.PromptText`、`OpenWinter.PromptAnswer`、`OpenWinter.PickCreature`、`OpenWinter.PickedCreature`、`OpenWinter.PickedLook`、`OpenWinter.PromptOk`（脚本 `OW_PromptText`、`OW_GetPromptText`、`OW_PickCreature`、`OW_GetPicked`、`OW_GetPickedAppearance`、`OW_PromptOk`）。玩家答了就在玩家身上跑回呼脚本；答案存在玩家的局部变量 `OW_PROMPT_TEXT`（文字）、`OW_PICKED`（蓝图 resref）、`OW_PICKED_APPEARANCE`（外观行，没选 -1）、`OW_PROMPT_OK`（1 答了、0 取消）。客户端请求 `prompt-text-answer`、`pick-creature-answer`，通知 `prompt-text`、`pick-creature`。选单默认读表 `fork_pickcreature`（Resref Name HD Appearance），也可传 `fork_plantforms`（Appearance Name MaxHD）。 |
| 78 | 需求 461 第 3 项（魂能进阶职业的先决类型）：`cls_pres_*` 新 ReqType ESSENTIA／MELDS／CHAKRA（见该表列）；`OW_ENGULF` 吞噬（需求 440，ApiLevel 73 同批）；需求 461 第 4 项：符文之语（`ForkRaceWords`）的犧牲法術位支援 PRC `newspellbook` 的**自發**法術書職業（職業不用準備法術、生物上有 PRC 的 `NewSpellbookMem_<職業號>` 陣列；犧牲＝該法術環的剩餘次數減 1，休息時由 PRC 自己補回）。**準備式的 PRC 法術書**（陣列按法術記數）還不支援：留空／額外法術位照舊只對原生法術位。需求 461 第 7 項不用新做：`OpenWinter.AreaOfEffectBetween`／`OW_AreaOfEffectBetween` 早就能列出直線穿過的力場墙、虹光墙等區域效果，腳本自己決定穿過或 DestroyObject。 |
| 77 | 需求 459 第 3 批（骑乘窗）：客户端请求 `mount` {target, mount}（玩家自己或自己的随从骑到身边大一号的生物上）、`dismount` {target}、`mount-info` {target}；回通知 `mount`（主体＝target，数据 {target, mount, result, rider}）。result＝`ForkMountSystem` 的代码：1 上了、0 经典规则（原版马菜单管）、−1 不行、−2 不够大、−3 不在身边、−4 区域不许、−5 被脚本拒；另 10＝target 不是玩家自己的、11＝没有这个坐骑、2＝下来了。只 PnP。看随从背包：已有，`associate-command` 的 `command`＝ASSOCIATE_COMMAND_INVENTORY。 |
| 76 | 需求 461 的 1、2、5、6（选填栏，旧资料照读）：① `fork_monclass` 的 `Regen`（该职业等级给的每轮再生点数，由 `ForkFeatGifts.Sync` 每秒一次维持一个带标签的 REGENERATE 效果；表有行就跑，不用 fork_feat_gift 有行）；② `classes.2da` 的 `ForkClassicBonusFeats`（经典规则下读这张奖励专长表代替 `BonusFeatsTable`，Get2DAString 同；书上规则照 `BonusFeatsTable`／`ForkPnpBonusFeats`）；⑤ 被附身者：宿主有对抗附身的加值（抵抗附身专长、fork_class_magic POSSESSION 行、`OW_POSSESSION_SAVE`）时，每轮对附身当时的 DC（记在宿主的 `OW_POSSESSION_DC`）做一次意志豁免，加上该加值，成功就赶出附身者；⑥ `fork_feataction` 的 `Bands`（`Move@14;Swift@18`：从 `Class` 那个职业的这个等级起改用这个动作，`Class` 空＝总等级）、`fork_casttime` 的 `Class`／`MinLevel`／`MaxLevel`（Feat 行只对该职业等级范围内的施放者算，所以「1 小时」可以只到 13 级）。另：需求 118 的星质茧在 PnP 下被打时 AC＝10＋体型修正−5−2（无生命物体）。 |
| 75 | 需求 456 的第 8、9、10、13、14、16 项（选填栏，旧资料照读）：`fork_metaquick` 的 `Uses`（1＝每次这样快速自发施法扣该专长一次每日次数，没次数这行不算）；`fork_energyheal` 的 `Uses`（每次被该能量打、转成治疗时扣一次）、`Type` 空＝读生物整数 `OW_ENERGY_CHOICE`（所选的 DAMAGE_TYPE_*）；`fork_familiar` MASTERSAVE 带 Param 0x10000（影响心灵）的行现在对所有影响心灵的豁免都算（不只法术），法术自己的心灵豁免只算一次；`fork_grab` 的 `Limbs`（这个擒抱用几只肢体，fork_grappleaction 的 Limbs 条件读它，也仍读生物整数 `OW_GRAPPLE_LIMBS`，取大者）；`fork_darkvision` 的 `Replaces`（专长号，如 228：这行符合时，职业专长表给的 228 不算「已有」，除非种族自己就给；该行的 Feet／Extra 照没有黑暗视觉的算）；`fork_turnlevel` 的 `AllHd`（1＝有该职业的生物按全部生命骰算）；`fork_keepform` 的 `Revert`（1＝别人的变形照样生效、一轮后自动解除，不算免疫）；经典规则下剑圣（Kensai）的 `fork_weapability` Flag 17–19（幽冥、投掷、返回）不再可选（KensaiQuote 回 WrongWeapon），免得白扣经验。 |
| 74 | 需求 456 的第 3–7 项（选填栏，旧资料照读）：`fork_song` 的 `Cost`（起唱一次扣几次吟唱）；`fork_songpool` 的 `Div`（职业等级除以几再算，超凡之弦／翼蛇人的一半等级）和 `Levels`（0＝这行只加每日次数、不加歌唱等级）；`fork_songfeat` 的 `Songs`（Kind 3 余韵只对这些 fork_song 行，逗号或 `|` 分隔）；`fork_synergy` 的 `Situation`（情境：creature 字串 `OW_SYNERGY_SITUATION`，`;` 分隔，由做检定的脚本在检定前设、之后清；或 `grass`／`water`／`terrain:名` 这些 ForkSkillIf 条件）；`fork_onhit` 的 `Uses`（每次触发扣专长一次每日次数）、`Armed`（要先宣告：生物整数，触发后清零）、`DC` 可写算式（`10+HALF+ABILITY:WIS`，项：数字、LEVEL、HALF、CLASS:n、HALFCLASS:n、ABILITY:STR…CHA）、`OnSave`（豁免成功时改挂的状态）；`fork_spellac` 的 `Class`／`Start`／`Every`（按职业等级成长）和 `Dodge`（1＝失去敏捷加值时不算）；`fork_spellpick` 的 `MinLevel`、`Highest`（1＝只挑最高可施放环）。 |
| 73 | 需求 407 第 3 项（鸦阁驱散失败重掷＋力量检定，fork_turnkind 新栏 Retry）；需求 459 第 4 批（作弊台、变形）：请求 cheat、cheat-level、cheat-undo、cheat-log、transform，通知 cheat-result；`Rules/ForkCheat.cs`。只给单人主机（SaveGames）或 DM；每项改动记在玩家字符串局部量 OW_CHEAT_LOG（JSON，最多 200 条）可还原。 |
| 72 | 需求 459 第 1 批（C 的外观工坊，伺服端）：请求 look-open、look-item、look-body、look-name，通知 look 与 look-result；`Rules/ForkLook.cs`。模块整数 OW_LOOK_OFF=1 关掉（DM 不受限）；物品／生物第一次改外观前的原样记在字符串局部量 OW_LOOK_ORIG，描述原样记在 OW_LOOK_DESC_ORIG。 |
| 71 | 需求 438 收尾（卷匣魔像）：表 fork_immune_fx（DAMAGE、INVISIBLE、HEAL、SLOW）、函数 OpenWinter.Madness 与 MadnessCure；需求 440：fork_breath 选填 Ground、GroundSpell、GroundMinutes |
| 70 | 需求 343、363 收尾：疾驰冲锋的助跑真的按倍数跑；fork_form 的 Rest 可填 dawn（休息不变回，到模组的黎明小时才变回） |
| 69 | 需求 459 第二批（C 的 CCOH 原生化，雜項）：客户端请求 `deity-set {target,name}`、`vfx-toggle {target,vfx,supernatural}`、`vfx-clear {target}`、`scabbard-set {target,baseItem,onEquip,onUnequip,noAmmoEquip,noAmmoUnequip,clear}`、`autoident-set {on}`、`ccoh-misc-list {target}`，回传通知 `ccoh-misc`（见下「雜項请求」）。 |
| 68 | 需求 457（传讯术）：脚本函数 `OW_MessageLink(施放者, 目标, 秒数, 上限)`、`OW_MessageLinked(生物)`（NWNX `OpenWinter.MessageLink`、`OpenWinter.MessageLinked`）。链接期间，链内任一方在悄悄话频道说的话只送到链内的人（对方用悄悄话回复同样只给施放者），不再让附近的人听见；仅限桌面规则。链接记在双方生物的字符串局部变量 `OW_MSG_LINK`（"十六进制编号:到期秒;…"），随存档保存。 |
| 67 | 需求 455（灵能零碎三项）与 453③：`OW_Grant` 的项目加 `Immune:<名>`（Mind Poison Disease Fear Trap Paralysis Blindness Deafness Slow Entangle Silence Stun Sleep Charm Dominate Confusion Cursed Dazed 等，对应 IMMUNITY_TYPE_*，值大于 0 就免疫；配条件 `Focus` 即只在灵能集中时免疫），期限条件 `Until:NextTurn:<ObjectToString(施放者)>`（即时制 6 秒、回合制到施放者下回合开始），脚本函数 `OW_SpendFocus`、`OW_Whisper`（NWNX `OpenWinter.SendWhisper`），`fork_variant.ReplaceSpells` 多两种写法：`旧>`（只拿掉）与 `>新@环级`（只加进）。 |
| 66 | 需求 453（替换等级的损失）：`fork_variant` 新选填栏 `SlotLoss`（每日法术位）、`KnownLoss`（已知法术数）、`UsesAdj`（专长每日次数加减），需求 452：`fork_race_pact` 新选填栏 `Manifester`（显能者等级惩罚，空＝跟 Caster 同数）。ApiLevel 56–65 是别的线的。 |
| 65 | 需求 455④（任意变身）：函数 OpenWinter.Shapechange 等四个、表 fork_plantforms |
| 64 | 需求 451①（审判）：反应时刻多一个 AllyAttacked（表 fork_reaction 的 Event，第 9 号）：有人攻击一个友军时，60 尺内有这一行的友军收到模组事件 OW_ON_ALLY_ATTACKED（OBJECT_SELF 是友军，带 ATTACKER、VICTIM）；新函数 OpenWinter.FreeAttack（一次不占动作、不引发借机的近战攻击）
| 63 | 需求 428（魂裔牧师）：新表 fork_inc_act 和函数 OpenWinter.Soulborn（引导魂能、魂触武器、分配魂能），魂能素池多了一份限时的临时魂能素 |
| 62 | 需求 429（法术动作表、反应登记）：表 `fork_spellaction` 的 Feat 栏可以空（****、-1）＝这个法术本来的施放动作，所有施法者都用（迅捷法术、直觉动作的羽落术、整轮法术），比有专长的行排后面；新表 `fork_reaction` 登记「哪个时刻哪个法术或专长能用直觉动作回应」；`ForkTurnBased.Reactions(生物, 时刻)`；脚本函数 `OpenWinter.ReactionCount`、`OpenWinter.Reaction`。只 PnP。 |
| 61 | 需求 449（预设家园样板）：模块没有 `ow_home` 区域时，引擎用自带的样板（tin01 地砖的封闭小屋、入口路点 OW_HOME_ENTRY、一个储物箱 OW_HOME_STORE，`ow_home`／`ow_store` 两个资源）当退回，所以别人的战役模块也进得了家；模块自己有就用它自己的。`ForkHomes.EnsureTemplate` 在第一次问家的时候把样板放进资源堆最底层。没有新名字。 |
| 60 | 需求 450（`fork_sneak` 补栏，只 PnP）：Vs、Per、Ranged、Melee，说明在表列表 `fork_sneak` 那行。 |
| 59 | 需求 456（S 线资料缺口，先做三项）：① 吟唱的快步前奏（`fork_songfeat` Kind 2）改成「已有一首在唱时，第二首才是迅捷动作」（原来相反）；② `fork_songpool` 对 BARDIC 池有职业行时，吟唱次数全由这张表算（含吟游诗人自己、各进阶职业、Extra Music 这类专长行），不再看吟游歌唱专长的次数，PRC8 的 `BardSong()` 在休息、升级、进游戏时重设专长次数也盖不掉它；没有职业行时照旧用专长次数；③ `fork_synergy` 新选填栏 `Group`：同一 Group 的行只算最好的那一行一次（逸闻知识配历史知识，不会叠成 +4）。另改了 `ForkFavoredEnemy.cs` 的注释，表名是 `fork_favored_enemy` |
| 58 | 需求 454（跟着角色换模组的雇佣兵，两套规则一样）：雇佣兵生物整数 `OW_CARRY_ASSOC`＝1（`ConstructMaking` 做出的构装体自动带上；脚本可给玩家做出或招到的任何雇佣兵加）；`StartNewModule` 换模组时把带标记的雇佣兵整个存下（局部变量、物品、效果）随角色走，到新模组在角色身旁重建并重新成为它的雇佣兵，雇佣兵名额满（Mod_MaxHenchmen）就站在旁边并提示；没有标记的（模组自己的同伴）不带。只在换模组时携带，存进角色文件不变，旧存档与旧客户端不受影响。C# `ForkCarryAssociates` |
| 57 | 需求 451②③（圣念者灵域，只 PnP）：`OW_Grant` 新项目 `FallReduce`（尺，坠落少算这么多尺，与慢落术相加）、`SwimSpeed`（游泳速度，尺，与种族的取大）、`PowerPointAbility`（值 2＝主属性当作高 2 点，只用来算额外灵能点，不影响豁免 DC 与可显现的最高环）；`Damage|…` 多一个条件 `As:Fire`（还有 Acid、Cold、Electrical、Sonic、Divine、Magical、Negative、Positive）：这一点伤害是该类型的，吃目标对它的抗性与免疫，不再算普通伤害。冲撞防守 +4（大地）用已有的 `Resist:BullRush`，游戏没有平衡技能，`Check:Balance` 不做 |
| 56 | 盘点补缺（接口 114、32、72，只 PnP）：困惑的生物被攻击后，下一回合不掷表，直接攻击打它的人（生物整数 `OW_CONFUSION_ATTACKER`，用掉就清）；`OpenWinter.SizeChange` 变大或缩小时，生物占的格子（PERSPACE 与 CREPERSPACE）跟着模型一起变（每级 ×2）；接口 122：挡住它的结界（`OW_Ward`，只 PnP）现在也是它寻路要绕开的圆（它已在圈里就不算），不再走到边上才停 |
| 55 | 需求 194 收尾、212 收尾：`cls_pres_*` 先决组再认 `BABGRP`（P1 基本攻击加值）、`SAVEGRP`（P1 豁免 1–3、P3 数值）、`SPELLGRP`（P1 法术环级），P2 都是组号；`OpenWinter.PowerPointsOf` 的 what 多 4（OW_CL_BONUS 效果给的施法者等级加成）、5（OW_PSI_ML_BONUS 的显能者等级加成）。旧引擎对 4、5 回「剩余点数」，用前先看 `OW_GetApiLevel() >= 54`。 |
| 54 | 需求 446 补（云上行走，只 PnP）：生物整数 OW_CLOUD_WALK＝1 的生物不算在云雾类区域效果里面（进、出、心跳三个脚本都看不到它，所以吃不到毒、伤害、减速、遮蔽、睡眠），并站在云上：在云里时离地一脚高，能走过底下的坑、水、岩浆；云散了落回地面。哪些区域效果算云雾：vfx_persistent.2da 选填栏 Cloud（1 是、0 否），没填就看 Label 含 FOG、CLOUD、MIST、SMOKE（VFX_PER_FOGSTINK、AOE_PER_SOLID_FOG、VFX_PER_OBSCURING_MIST、INVOKE_AOE_CHILLFOG 等）。墙、油腻、蛛网这类不算，照旧困住它。可以随时设 0 关掉、设 1 开。银龙：`fork_form` 的 Specials 写 OW_CLOUD_WALK（加冰行走用 OW_ICE_WALK）。没做：云里的视线遮蔽对它自己的影响（遮蔽本来就来自进入脚本，不看它的就没有）；没有“云”地形图块，只认区域效果。 |
| 53 | 需求 448（武器元素外观）：`ItemVisual` 多一栏 `VisualEffects`（物品的 Visual Effect 属性，itempropdef 第 84 行，子类型＝iprp_visualfx.2da 行，含法术加的暂时属性），通知 creature-equipment 的 visual 多 `visualEffects`；属性加上、拿掉、到期时穿戴者重新发外观。网络协议 4→5。51、52 是 J6 的 |
| 52 | 需求 447（图腾野蛮人，只 PnP）：变体换掉职业的 TRAP_SENSE 槽时，该职业的陷阱感知加值（等级除以三）不算。ApiLevel 49、50 是别的线的 |
| 51 | 需求 446（真龙变化形体，只 PnP）：`fork_form` 新栏 Speed；形态的 Specials 里认三个整数 OW_NO_NATURAL、OW_NO_BREATH、OW_NO_FLY。 |
| 50 | 需求 445（神圣转变选职业）：函数 `CastShiftClass`、`ChooseCastShiftClass`，生物整数 `OW_CASTSHIFT_CLASS`，通知与请求 cast-shift（见 NOTIFY.md）；`fork_spelllike` 的 CL 栏可写 AGE（龙年龄段序号与术士等级取高）。49 是 J3 的 |
| 49 | 需求 444：PnP 子规则 ComponentPouch 预设开（PnpOptIn 去掉它）；缺材料施法被拒时（材料包、神术法器、原书模式材料物品价值不够）对玩家发通知 component-lack（spell、name、items［kind pouch／symbol、name、price、canBuy］、short＝还差多少金币的材料物品、tags、matmode、gold）；请求 component-buy {kind: pouch|symbol} 直接买；请求 component-remind {off: true|false}，生物整数 OW_NO_COMP_REMIND 记「不再提醒」（随角色存档），开了就不发通知，施法照样被拒并有战斗讯息 |
| 48 | 需求 440 第二、三批（泥土、深黯、虹光、影钢魔像，只 PnP）：生物字串 OW_HIT_ABILITY、OW_BLIND_AURA，整数 OW_PRISM_TOUCH；`fork_breath` 新栏 ThenEffect（Blind）。 |
| 47 | 需求 440 第一批（炼金术、绞杀、蛛网魔像，只 PnP）：生物变量 OW_GOLEM 等十几个、`fork_breath` 新栏 Local、CooldownPlus、ThenSave、ThenDC、ThenAbility、ThenDamage 与 Shape 的 Burst，`OW_SLA_DC_FIXED`，函数 `Disassemble`。 |
| 46 | 需求 443：`fork_bazaar` 选填 Switch 列（模组整数名，不是 0 才上架）、物品字符串 OW_BAZAAR_SWITCH；材料规则三种（见 OW_MATMODE：原书要材料物品、简化扣钱、旧版交 PRC8），集市请求 bazaar-matmode，rules-info 和 store-open 多送 matmode、canSetMatmode，Switch 可填 matmode:book 之类。无新函数 |
| 45 | 需求 441（P 的三件）、442：火焰伤害落进区域的事件 OW_ON_FIRE_IN_AREA（对区域物件发，网术被烧）；OW_Ward 的阵营加守序／混沌轴（OW_WARD_CHAOTIC 5、LAWFUL 6、NOT_CHAOTIC 7、NOT_LAWFUL 8）；函数 IsArtifact、InAntimagic；生物整数 OW_NATURAL_CRIT、OW_NATURAL_CRITMULT（天生武器与空手的重击范围、倍数）。详见各条 |
| 44 | 需求 438、440（魔像，只 PnP）：生物字串 OW_DR（自带伤害减免）、整数 OW_SPELL_IMMUNE 与字串 OW_SPELL_IMMUNE_EXC（法术免疫与例外）；卷匣魔像：字串 OW_GRISGOL_SPELLS、整数 OW_GRISGOL、OW_SLA_DC_HALF，函数 `Grisgol`。 |
| 43 | 需求 430 选配三项与 Dungeon Scape DS-01、DS-06（只 PnP）：圈的环境光、光向与雾色（圈变量 OW_ZONE_AMBIENT 等六个）、区域的可走界线通知 area-bounds 与区域字符串 OW_BOUNDS_EDGE；破陷阱者与破墙者：生物整数 OW_TRAP_BREAK，函数 `TrapBreak`、`TrapGuard`、`BreakBonus`，fork_variant 新栏 TrapBreak、TrapGuard、BreakStr、WallSlam，traps.2da 新选填栏 ForkSimple。ApiLevel 37–42 是别的线的 |
| 42 | 需求 439 B（持续狂暴、威胁举止两专长，只 PnP）：`fork_rage` 的 Duration 现在按「专长选了几次」累加（生物专长表里同一专长出现几次就乘几次），持续狂暴＝一行 Duration 5，可重复选取、效果累加；威胁举止＝`fork_feat_skill` 一行（威吓 +4）不需引擎。灵活竞技（攀爬、跳跃改用力量与敏捷中较高者）＝fork_skillfeat 新增选填列 KeyAbility（属性位 1 力 2 敏 4 体 8 智 16 感 32 魅，加 64 取小 128 取大 256 平均 512 相加；不填 Class 时才读），两个技能各一行 131；攀爬、跳跃技能与三个专长的编号／标签由资料线查 PRC 后填。无新函数、无新名字 |
| 41 | 需求 439（传奇地点，只 PnP）：PnP 子规则 LegendLocations（第 63 位，预设开）；函数 `LegendLoc`；资料表 `fork_legendloc`；区域或触发器的字串 `OW_LEGEND_LOC`；通知与请求 legend-loc（见 NOTIFY.md）。42 是 J3 的，43 起是 J6 的 |
| 40 | 需求 432 补（云下施法专注）、需求 421 补（PRC8 疲劳的减速也被压）：区域、触发器、圈或区域效果上的整数 `OW_CAST_DC`；`FatigueIgnore` 也不受 PRC8 疲劳效果里的移动减速。法术精通：引擎没有法术书物品，不需新接口。37–39 是 J3 的，41–42 是别的线的 |
| 39 | 需求 431（盾卫与护符，只 PnP）：函数 `GuardianShield`、`GuardianStore`、`GuardianRelease`；盾卫、护符的变量。 |
| 38 | 需求 167 第 4 项（区域连结，两套规则）：函数 `AreaLink`、`AreaUnlink`。 |
| 37 | 需求 432 的复活生命值（只 PnP）：函数 `RaisedHitPoints`。 |
| 36 | 需求 437（只 PnP）：表 `fork_age_scale`（依专长放大年龄表的年数）。 |
| 35 | 需求 435（奇珍集市）：表 `fork_bazaar`；客户端请求 bazaar，store-open 的 bazaar、shelf、source，rules-info 的 bazaar。 |
| 34 | 需求 436（狗头人龙行仪式与高等龙行仪式，只 PnP）：PnP 子规则 KoboldRiteFast（第 62 位，预设关）；生物整数 `OW_KOBOLD_RITE`、`OW_KOBOLD_RITE_GREATER`、`OW_KOBOLD_RITE_SPELL`；资料表 `fork_koboldrite`；通知与请求 kobold-rite（见 NOTIFY.md）。ApiLevel 35 起是别的线的 |
| 33 | 需求 434（多带队友，PnP 子规则 PartyLeadership，预设关）：生物整数 `OW_FOLLOWER`，模块整数 `OW_PARTY_LEADERSHIP_MAX`。ApiLevel 32 是别的线的 |
| 32 | 需求 433（只 PnP）：`fork_ageless` 加 Race、Feat 两栏与模式位 8（年龄身体减值永远算 0）。 |
| 31 | 需求 432 第 6 项（区域内转死灵，只 PnP）：圈整数 `OW_ZONE_TURN`；函数 `ZoneMark`。ApiLevel 29、30 是别的线的 |
| 30 | 需求 432（法术核对 2、3、4 项）：函数 `DivinationWard`、`DivinationWarded`（防占卜：Mind Blank、Sequester、Private Sanctum）、`StripItemMagic`（梅尔法师的失效术去掉物品魔法）；变量 `OW_DIVWARD`；ow_inc 的 `OW_AreaOfEffectRadius`（任意半径的区域效果，用现成的自订大小；复仇风暴 360 尺）。29 是别的线的 |
| 29 | 需求 432 第 1、5 项（只 PnP）：召唤生物接触挡（函数 `CanTouch`、生物变量 `OW_CONJURED`；魔法圈、圣域用现成的圈）与复活代价（函数 `LoseLevel`、`DeadSince`、`SpellLoss`）。 |
| 28 | 需求 430（创世术「原地」版）：区域里的圈 zone：函数 `ZoneCreate`、`ZoneRemove`、`ZoneRadius`、`ZoneGrowth`、`ZoneGrowthExtend`、`ZoneOpen`、`ZoneOf`、`ZoneAt`、`ZoneFind`、`ZoneInfo`、`ZoneSetInt`、`ZoneSetFloat`、`ZoneSetString`、`ZoneGetInt`、`ZoneGetFloat`、`ZoneGetString`；圈的边界是行走网格上的一圈墙；圈变量被现有的 `OW_NO_AIR`、`OW_COLD`、`OW_HEAT`、`OW_DIFFICULT`、`OW_TERRAIN` 等规则读到；`OW_ZONES`、`OW_ZONE_WATER` 与圈的雾、天空、天气、音乐变量；通知 `zones`（25–27 由别的线占用） |
| 27 | 需求 424 补（水元素漩涡，只 PnP）：生物变量 `OW_VORTEX`（能变漩涡）及引擎写的状态；函数 `Vortex`、`VortexRelease`、`VortexHolder`。ApiLevel 23–26 是别的线的 |
| 26 | 需求 424 补（元素生物）：函数 `Whirlwind`（风元素的旋风）；生物变量 `OW_WHIRLWIND`、`OW_WHIRL_ON`、`OW_WHIRL_READY`、`OW_WHIRL_DC`；`OW_DOUSE` 命中时也对带火焰描述的法术做解除魔法 |
| 24 | 需求 426（龙裔龙之相）：函数 `OpenWinter.Breath`；表 `fork_breath`（随生命骰长的喷吐：线形、锥形）、`fork_visionhd`（视觉随生命骰分段）、`fork_feat_immune`（专长给的免疫）；`fork_feat_gift` 新栏 GrantFlyMan、GrantGlide、GrantFlyHD、GrantFlyFreeHD；生物整数 `OW_BREATH_TYPE` |
| 23 | 需求 425（龙裔重生仪式）：生物变量 `OW_DRAGON_ASPECT`（龙之相，进存档、换模组带着）；资料表 `fork_dragonaspect`、`fork_dragonrite`、`fork_dragonblood`；通知 `dragon-rite` 与请求 `dragon-rite`、`dragon-rite-start`、`dragon-rite-abandon`、`dragon-rite-finish`（见 NOTIFY.md） |
| 22 | 需求 424（元素生物）：生物变量 `OW_IMM_SLEEP`、`OW_IMM_STUN`（睡眠、震慑免疫）、`OW_MASTERY`（御风土水）、`OW_BULLRUSH_NO_AOO`、`OW_ONHIT_IGNITE`、`OW_DOUSE`、`OW_BURNING`；函数 `Ignite`、`Extinguish`（著火状态） |
| 21 | 需求 423（元素光环）：`OW_Grant` 新项目 Penetration 的条件 Element（Air、Earth、Fire、Water）：攻击视同带该元素，破除只被该元素破除的伤害减免 |
| 20 | 需求 421 补（力场、交流光环）：`OW_Grant` 新项目 `IgnoreIncorporealMiss`；`MindLink`（多方心灵链接） |
| 19 | 水位与地形幻象（需求 421）：`WaterLevel`、`WaterLevelRevert`、`WaterLevelAt`（控水术：水位升降 N 尺，可还原）；`TerrainIllusion`、`TerrainIllusionDisbelieve`、`TerrainIllusionSees`、`TerrainIllusionEnd`（幻景地形、幻象奥秘：只有没识破的人看到画出来的地形，真实地面与行走网格不变）；通知 `water-level`，`area-tiles` 也会单发给某个玩家；`OW_WATER`、`OW_WATER_DEPTH` |
| 18 | 需求 421（圣念者光环）：`OW_Grant` 新项目 `SpellDC`（可带 `Descriptor:` 条件）与 `FatigueIgnore` |
| 17 | 需求 415 第 6 项：`AnimatePlant`、`PlantRest`、`PlantLeft`、`IsPlantObject`（号令植物第二用法：普通植物与植物生物暂时受施法者指挥） |
| 16 | 需求 420（前圣念者）：`Fallen`、`FallenOf`（某职业“堕落”：职业能力、灵能点失效，不能再升，赎罪恢复） |
| 15 | 需求 417（415 补第 7–13 项）：`WallHidden`、`WallBreakers`、`WallBreakBy`、`WallWeakness`（无形墙、被特定法术破的墙、怕某种伤害的墙）；`EffectMissOnce`（一次未命中）；`Hoist`、`HoistMove`、`HoistDrop`（吊起、搬运、摔下）；`SecretMark`、`SecretFound`、`SecretKnown`（暗门与隐藏物件）；`Illusion`、`IllusionEnd`；通知 `viewpoint`（第二视点）、`illusion`、`illusion-end` |
| 14 | 真龙的碾压与扫尾：`BigAttack`；`fork_bigattack`（需求 409）；`fork_natural` 增 Dice7、StrHalves、Grab 栏；`fork_dragon` 增 Appearance、Scale 栏（真龙外观与缩放随年龄段，需求 410） |
| 13 | 地形记号与异地发声：`TerrainMark`、`TerrainRevert`、`TerrainForget`、`SpeakFrom`（龙法术，需求 415）；通知 `rules-info`、`speech-at`（需求 414、415） |
| 12 | 家園：`HasHome`、`ClaimHome`、`EnterHome`、`SaveHome`、`LeaveHome`、`ForgetHome`、`GiveFurniture`（每人一份住家区域，存整区；家具走物品与置放物的互转，tag 前綴 `OW_FURN_`） |
| 11 | 地面高度：`HeightPatch`、`HeightPatchRemove`、`GroundRise`；`OW_HEIGHT`、`OW_HEIGHTS`（抬高或挖低的地面，影响视线与掩蔽，需求 146） |
| 10 | `ClassExtend`、`ClassExtendOwed`、`ClassExtendPick`、`ClassExtendPaid`；`fork_classextend`（职业超过职业表后照间隔继续成长，需求 226）；`SendAway`、`ComeBack`、`AwayLeft`（把生物暂时送走、到时回来，需求 93） |
| 9 | `ReductionBypass`（伤害减免效果与物品属性的穿透条件，需求 7） |
| 8 | `ItemSpellInfo`、`ItemSpellCaster`、`ItemSpellRemove`；`DetectBlocked`、`DetectBlockedAt`；`CastAdvance`；升级换已知法术与进阶职业选施法职业（`classes` 的 ForkSpellSwap、ForkCastAdvance）；PRC 认不得的职业的豁免难度 |
| 7 | 地形区域：`TerrainArea`、`PaintTerrain`；区域的圆形可走界线 `AreaBounds`；没有空气的区域 `OW_NO_AIR` |
| 6 | 位面：`AreaPlane`、`PlaneTrait`、`PlaneTraitOf`、`HomePlane`、`MakeHomePlane`、`IsExtraplanar`、`PlaneEntryCount`、`PlaneEntry`、`PlaneTravel`、`PlaneDestinationCount`、`PlaneDestination` |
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
| `OpenWinter.ReductionBypass` | 条件文字、伤害减免的效果（`EffectDamageReduction`，可已连结别的效果）或物品属性（`ItemPropertyDamageReduction`） | 结果，再取回效果或物品属性（需求 7）。取回的是改好的复本：PnP「伤害减免」子规则下，什么能穿透照条件文字算，不看威力；连结里每个减免都套。条件文字：特性名用 `+` 连起来＝全部都要，用 `\|` 隔开＝任一组即可，`-`＝什么都穿不过，`""`＝清掉、回到照威力换算；特性名 `magic` `epic` `good` `evil` `lawful` `chaotic` `silver` `coldiron` `adamantine` `bludgeoning` `piercing` `slashing`（不分大小写）。例：`good+silver`、`coldiron\|good`、`bludgeoning+magic`。结果 1＝写好；−1＝不是伤害减免；−2＝条件文字读不懂；不是 1 时取回原本压入的、没改；0＝旧引擎（照威力换算，跟以前一样）。效果的条件在效果字串第 0 格，物品属性的存进物品属性栏位 `OW_Bypass`，都会进存档。经典规则下照样写入，只是不看。正义之力的写法：施法者善良传 `"evil"`、邪恶传 `"good"`。 |
| `OpenWinter.ClassExtend` | 生物、职业列、效果标签 | 状态，再取该效果在生物这个职业等级的数值（`fork_classextend` 各列步数×Amount 相加）；经典规则、没有表、没有该职业与标签的列＝状态 2 |
| `OpenWinter.ClassExtendOwed` | 生物、职业列、效果标签 | 状态，再取还欠几次选择（`BONUS_FEAT` 或 Pick 1 的列）；经典规则或没有表＝状态 2 |
| `OpenWinter.ClassExtendPick` | 生物、职业列、专长列 | 1 拿到一个欠的奖励专长；2 不行（不是该职业的奖励专长、已有、先决不符、本规则不准）；−1 没有欠；−2 不是生物 |
| `OpenWinter.ClassExtendPaid` | 生物、职业列、效果标签 | 1 脚本已给了一次欠的选择（例如新宿敌），欠的减 1；−1 没有欠；−2 不是生物 |
| `OpenWinter.ClassDCLevel` | 生物、职业列 | 状态，然后是算豁免 DC 用的职业等级（需求 249，CAr 传奇进阶职业）：PnP 下进阶职业 10 级以上的部分每 2 级才算 1（14 级算 12，无条件舍去）；基本职业、没超过 10 级、经典规则照实际等级。不需要 `fork_classextend`。状态 2＝不是生物。ow_inc `OW_ClassDCLevel(生物, 职业)`，旧引擎退回 `GetLevelByClass`。PRC 脚本里「DC 10＋职业等级＋属性」的特性改问它；引擎自己目前没有用进阶职业等级算的 DC（法术 DC 用法术环级） |
| `OpenWinter.LanguageOwed` | 生物 | 各职业还欠它几种额外语言（`fork_classextend` 的 `BONUS_LANGUAGE`、Pick 1 的列，需求 251）；经典规则、没有表回 0；−2 不是生物。有欠的时候进游戏、升级都会跑 `zh_lang_pick` |
| `OpenWinter.LanguagePaid` | 生物 | 脚本给了一种欠的额外语言：1 欠的减 1（从第一个有欠的职业扣）；−1 没有欠；−2 不是生物 |
| `OpenWinter.SendAway` | 生物、秒数 | 1 送走，2 不行（死了、DM、不是生物、秒数不是正数）；0 旧引擎。把生物暂时送走（需求 93，移位武器的 1–100 哩外），时间到回原地；离开中再送＝时间重设。玩家、NPC 同一套：生物留在原地，所以玩家的区域与镜头不变，但谁都看不到、感知不到（DM 看得到；玩家看得到自己），不受伤害（暂设 plot，回来时还原），不能行动（每步清掉动作与移动；玩家进过场模式）。剩下的秒数是生物局部浮点 `OW_AWAY_LEFT`，随世界时间倒数，存档与角色档都留着：离开中登出，回来时照剩下的继续（登出时不算时间）。`GetArea` 照样回它站的区域。C#：`World.SendAway(生物, 秒)`（Rules/ForkSendAway.cs） |
| `OpenWinter.ComeBack` | 生物 | 1 立刻回来，2 本来就没离开 |
| `OpenWinter.AwayLeft` | 生物 | 还离开几秒（浮点）；没离开＝0 |
| `OpenWinter.HearsVoice` | 声源、听者 | 1 听得到，2 听不到，0 旧引擎 |
| `OpenWinter.CreatureInfo` | 生物、名称 | 状态，再取数值（见下） |
| `OpenWinter.Rule` | 名称 | 状态，再取 1 开／0 关（见下） |
| `OpenWinter.Grant` | 生物、来源、项目、类型、数值、期限 | 1 成功，2 不适用（经典规则或不是生物），−1 项目、−2 类型、−3 来源、−4 期限不对，−5 项目 `Skill:<名>`／`Trained:<名>` 的名字在 skills.2da 的 Label 栏找不到（版本 226），0 旧引擎（见下） 需求 455：项目 `Immune:<免疫名>`（Confusion、Fear、Sleep 等 IMMUNITY_TYPE_* 的名字，值大于 0 就免疫，配条件 `Focus` 则失去灵能集中立刻失效）；期限的条件 `Until:NextTurn:<ObjectToString(施放者)>`：到施放者下一轮开始（即时制 6 秒，回合制到它下回合开始）。 |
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
| `OpenWinter.CanTeleport` | 生物、地点 | 能不能被传送到那里：没被次元锚（`PRC_DISABLE_CREATURE_TELEPORT`／`PRC_DimAnch`）定住，起点区域没设位 1、落点区域没设位 2（`PRC_DISABLE_TELEPORTATION_IN_AREA`）。先回 OW_YES 再回 1／0。ow_inc 的 `OW_CanTeleport`；旧引擎回 TRUE。需求 563 第 2 项 |
| `OpenWinter.Reincarnate` | push the creature, the racialtypes.2da row, then the Str, Dex and Con adjustments | pops 1 done, 2 not applicable (not a creature, not a playable race, polymorphed), -1 no such row. |
| `OpenWinter.ReincarnateUndo` | push the creature | pops 1 back in the race it was born as, 2 never reincarnated. |
| `OpenWinter.DiedOfDeathEffect` | push the creature | pops 1 when a death effect killed it. |
| `OpenWinter.FeatTimes` | 生物、专长 | 它有这个专长几次：0 没有，1，再挑过则更多（需求 699）。包装 `OW_GetFeatTimes` |
| `OpenWinter.EffectiveClassLevel` | 压入生物、职业行号；弹出职业能力用的有效等级（461） |
| `OpenWinter.ElemWhirl` | 压入生物；弹出剩余次数或 -1（460） |
| `OpenWinter.WishEnchant` | 压入玩家、施法者等级；弹出 1 表示页面已开（459） |
| `OpenWinter.RuneCircleUse` | 压入生物、能力名、目标、文字；弹出空串或原因（453） |
| `OpenWinter.ShiftUse` | 压入生物、蓝图、规则名、是否保留装备；弹出空串（完成）或原因（449） |
| `OpenWinter.ShiftLearn` | 压入生物、目标、规则名；弹出空串或原因（449） |
| `OpenWinter.ShiftTo` | 压入生物、蓝图、规则名、秒数、是否保留装备；弹出 0 完成，1 经典或未开新版，2 无此蓝图，3 无此规则，4 拒绝，5 被事件跳过（448） |
| `OpenWinter.ShiftBack` | 压入生物；弹出 1 已变回（448） |
| `OpenWinter.ShiftCurrent` | 压入生物；弹出「规则|蓝图」或空串（448） |
| `OpenWinter.PickAsk` | 生物、种类、脚本 → 1 问了，2 没有玩家（需求 655） |
| `OpenWinter.ScryKnowledge` | 观察者、目标、要设的程度（-2 只问）、联系物 → 程度、豁免修正、1（需求 655） |
| `OpenWinter.TempOnce` | 生物、法术行、秒、施法者等级、来源 → 1 给了，2 不行（需求 656） |
| `OpenWinter.InRuneCircle` | 生物、Label → 1 站在对它有效的该符文环里（需求 534） |
| `OpenWinter.ElemFlare` | 生物 | 燃烧护甲喷焰；回今天剩余次数，-1 不能用（需求 582） |
| `OpenWinter.AbilityPoints` | 生物、属性 0-5、种类 | 该属性失去的点数：种类 0 伤害（持久的能力值减值）、1 吸取（Tag `OW_DRAIN`）、2 两者（需求 563-3） |
| `OpenWinter.HealAbilityDamage` | 生物、属性 0-5 或 -1、点数 | 治最多这么多点属性伤害（最旧先治，吸取不动），回治了的点数 |
| `OpenWinter.ClassPrereqCount` | 生物、职业号 | 再升一级该职业要满足的条件数（`ProgressionRules.Prerequisites` 的列数），不是生物＝0（需求 199） |
| `OpenWinter.ClassPrereqField` | 生物、职业号、序号（从 0）、字段名 | 该条件的一个字段（文字）：ROW、TYPE、PARAM1～3、NAME、NEED、HAVE、MET、WAIVED、CHECK（ENGINE／SCRIPT／NONE）、GROUP、GROUPNEED、GROUPHAVE、GROUPMET、SOURCE、CODE、TEXT、BLOCKS；超出或未知字段＝空串。ow_inc 的 `OW_ClassPrereqCount`、`OW_ClassPrereqField` |
| `OpenWinter.PlaneLayerSet` | 生物（或物件）、层（0 物质、1 以太、2 阴影、3 力场＝只给物件） | 1＝设好了，0＝没有这一层。ow_inc 的 `OW_PlaneLayerSet`（见“同一区域的位面层”） |
| `OpenWinter.PlaneLayerGet` | 物件 | 所在层；规则没开＝0。ow_inc 的 `OW_PlaneLayerGet` |
| `OpenWinter.PlaneTravel` | 带头者、位面名、入口（无效物件＝该位面默认入口，没有区域就先插入）、旗标、半径（米） | 1 成功，-1 没有该位面，-2 被挡，-3 目标不愿意，-4 参数错。旗标：1 精确到位，2 带其他玩家，4 无视次元锚，8 只限主物质位面与内层位面之间（宝石龙的位面旅行，《怪物图鉴 II》；否则回 -2） |
| `OpenWinter.PlaneDestinationCount` | 生物 | 状态，再取“去哪里”清单的行数 |
| `OpenWinter.PlaneDestination` | 生物、序号（从 0） | 状态，再取位面名、入口（无效＝默认入口）、显示名。面板列出后把选择交给 `PlaneTravel` |
| `OpenWinter.TerrainArea` | 地砖集、宽、高（格，1–64；工具组只到 32，超过 32 的没在客户端里看过，很远的点一次寻路走不到）、画法、标签、名字 | 新区域（做不出来＝无效物件）。不靠模组的 .are／.git：整片先是地砖集的默认地形，再照画法改格角，引擎按 .set 的格角挑地砖并转向。画法＝用 `;` 隔开的命令，依序执行：`fill=T`、`rect=x0,y0,x1,y1,T`（格角坐标，含两端）、`circle=cx,cy,r,T`（离圆心 r 以内的格角，可带小数）、`at=x,y,T`。格角坐标 x 向东 0–宽、y 向北 0–高。T＝地砖集自己的地形名，或通用名 `ground`、`hill`（默认地形高一阶）、`water`、`rock`、`sand`、`snow`（取地砖集里最接近的，没有就用默认地形），后面可加 `+n` 表示高 n 阶。地砖集接不起来的组合（两种地形之间没有过渡、相邻高差超过一阶）会把附近格角改成最接近的可接组合。只用纯地形地砖（没有道路、溪流、墙等跨边物，不属于群组）。区域随存档保存，可用 `DestroyArea` 删 |
| `OpenWinter.PaintTerrain` | 区域、画法 | 1 完成；2 不是区域；-1 区域的地砖集读不到；-2 画法读不懂；-3 地砖集接不起来（都没改）。在区域现有地砖显示的格角上再画（同上的命令），重挑地砖、重建行走网格并通知客户端；形状没变的格子保留原地砖。任何区域都能用，不限 `TerrainArea` 建的 |
| `OpenWinter.AreaGrowth` | 区域、圆心 x、圆心 y（米）、起始半径、每天长几米、长到多大（半径，米）、到顶后每天长几米 | 1；2 不是区域。起始半径 ≤0＝取消。之后 `AreaBounds` 的圆跟日历自己长（创世术：每天 1 尺到 180 尺，再每周 1 尺），长到区域最近的一边就停（区域变量 `OW_GROW_EDGE`＝1），所以不必接第二个区域。ApiLevel 不变，用 `OW_Supports("AreaGrowth")` 查；包装 `OW_AreaGrowth` |
| `OpenWinter.AreaGrowthExtend` | 区域、加几米 | 1；0 这个区域没有设长大；2 不是区域。把“长到多大”加上这么多（再施放创世术 +180 尺），已长的不变，之后又按每天的速度长。包装 `OW_AreaGrowthExtend` |
| `OpenWinter.AreaLink` | 区域、它的边（0 北、1 东、2 南、3 西）、另一个区域、它的边、沿边的位移（米） | 区域连结（需求 167 第 4 项）：把两个区域的边接起来，生物走到这条边就从另一区域对应的边走出来，沿边的位置加上位移（北南边看 x，东西边看 y），往里站 1.4 米；换区不算传送。两端都写进区域的局部变量，随区域存档；两边各只能有一条，再连会换掉旧的。1 连上，0 不行（边不在 0–3、同一个区域、区域没有 tag 或 resref），2 不是区域。ow_inc 的 OW_AreaLink |
| `OpenWinter.AreaUnlink` | 区域、边 | 拆掉那一边的连结（另一端一起）。1 拆了，0 本来没有，2 不是区域。ow_inc 的 OW_AreaUnlink |
| `OpenWinter.GuardianShield` | 盾卫、1 开或 0 关 | 护卫他人（需求 431，只 PnP）：配戴者在盾卫 100 尺内时，配戴者受的每种伤害一半改由盾卫承受（没有 AC、豁免加值）；两边离开 100 尺、不在同一区域或盾卫死了就结束。1 做了，0 不行（没人配戴护符、太远、不是盾卫、已死），−1 经典规则。ow_inc 的 OW_GuardianShield |
| `OpenWinter.GuardianStore` | 盾卫、法术号、施法者等级、豁免 DC | 圈法：存一个 4 环以下的法术。1 存了，0 已经存着一个或环数超过 4，−1 经典规则，−2 不是盾卫。ow_inc 的 OW_GuardianStore |
| `OpenWinter.GuardianRelease` | 盾卫、目标 | 圈法放出：盾卫对目标施放存着的法术（命令或触发条件由脚本判断），之后可再存。1 放了，0 没存或没目标，−1 经典规则，−2 不是盾卫。ow_inc 的 OW_GuardianRelease |
| `OpenWinter.PlaceFamiliar` | 生物、第几个（-1＝选中的）、新熟悉度（-1＝只问） | 熟悉度（0 非常熟悉、1 极有研究、2 偶尔见过、3 见过一次；-1 没有那个地点），再取 1；没有生物＝2。存在地点清单里，旧存档的地点都是 0。包装 `OW_PlaceFamiliar`（需求 117） |
| `OpenWinter.TeleportRoll` | 熟悉度（0–3 同上，4＝查无此地） | 最后结果（0 目标正确、1 目标误差、2 相似地区）、遇难次数、每个人受的伤害，再取 1。PHB p.292 传送术表（百分骰；查无此地用 1d20+80）；遇难＝每人 1d10 伤害并当作查无此地重掷，引擎掷到不是遇难为止，伤害由脚本扣。经典规则一律 0。包装 `OW_TeleportRoll`，遇难次数与伤害放在模块整数 OW_TELEPORT_MISHAPS、OW_TELEPORT_DAMAGE |
| `OpenWinter.TeleportOffset` | 行程（英里，浮点） | 误差的位移（米，向量，八个方向随机）、误差百分比（2d10 两颗相乘），再取 1。包装 `OW_TeleportOffset`，百分比放在模块整数 OW_TELEPORT_PERCENT |
| `OpenWinter.PlaneShiftMiles` | 无 | 异界传送落点离瞄准处的英里数（五颗百分骰相加，5–500；PHB p.262），再取 1；经典规则 0。包装 `OW_PlaneShiftMiles` |
| `OpenWinter.AreaBounds` | 区域、圆心 x、圆心 y（米）、半径（米；≤0＝取消） | 1；2 不是区域。圆外不能站、不能走、不能飞过、不能落点（所有移动方式），马上生效并重算寻路；存在区域的浮点变量里，随存档。客户端目前不画边界 |
| `OpenWinter.ZoneCreate` | 区域、圆心 x、圆心 y（米）、半径（米）、标签 | 区圈编号（1 起）；0 没做成（半径 ≤0）；−1 不是区域。需求 430（创世术、造半位面「原地」版）：在已有区域里造一个圆圈（zone），不切场景。半径至少 1 米，最多到区域最近的一边。圈的边界是行走网格上的一圈薄墙（`Walkmesh.Rings`，宽 0.6 米）：走路、飞行、游泳、落点、寻路都过不去，圈外的人进不来、圈里的人出不去（圈造好时站在墙上的人被推到较近的一侧）；放行用 `ZoneOpen`。圈存在区域字符串变量 `OW_ZONES`，随存档；造出、改动、读档时通知客户端 `zones`（见 notify/world.md）。圈与旧的「真言区」「光区」（接口 260、262）无关。包装 `OW_ZoneCreate` |
| `OpenWinter.ZoneRemove` | 区域、圈编号 | 1；0 没有这个圈；2 不是区域。拿走圈、它的变量、它造的水。包装 `OW_ZoneRemove` |
| `OpenWinter.ZoneRadius` | 区域、圈编号、半径（米） | 1；0 没有这个圈；2 不是区域。把半径定下来，长大停止。包装 `OW_ZoneSetRadius` |
| `OpenWinter.ZoneGrowth` | 区域、圈编号、起始半径、每天长几米、长到多大（半径，米）、到顶后每天长几米 | 1；0 没有这个圈；2 不是区域。同 `AreaGrowth`，只是对一个圈：按日历（游戏小时）长，创世术是每天 1 尺（0.3048 米）到 180 尺，再每周 1 尺；长到区域最近的一边就停。起始半径 ≤0＝停止长大，半径保持。服务器每 5 秒按日历重算；半径变了就通知。包装 `OW_ZoneGrowth` |
| `OpenWinter.ZoneGrowthExtend` | 区域、圈编号、加几米 | 1；0 没有这个圈或它不在长大；2 不是区域。把「长到多大」加上这么多（再施放创世术 +180 尺），已长的不变。包装 `OW_ZoneGrowthExtend` |
| `OpenWinter.ZoneOpen` | 区域、圈编号、1＝打开边界 0＝关上 | 1；0 没有这个圈；2 不是区域。打开时谁都能进出（不挡路）；关上时站在圈两侧的人留在原处。脚本用它放行主人与队友：打开、等他们过去、关上（或自己传送）；引擎没有「只放行某些人」的边界，因为行走网格是整个区域共用的。包装 `OW_ZoneOpen` |
| `OpenWinter.ZoneOf` | 物件 | 物件所在圈的编号，0＝不在任何圈（也不在区域里）。圈套圈取半径最小的。家具摆设用它判断在不在自己的圈里。只看水平位置。包装 `OW_ZoneOf` |
| `OpenWinter.ZoneAt` | 区域、x、y（米） | 那个地点的圈编号，0 没有。包装 `OW_ZoneAt` |
| `OpenWinter.ZoneFind` | 区域、标签（空＝任一）、第几个（0 起） | 圈编号；0 没有。包装 `OW_ZoneFind` |
| `OpenWinter.ZoneInfo` | 区域、圈编号、什么（`radius`、`x`、`y`、`cap`、`rate`、`open`、`growing`、`count`） | 浮点；−1 没有这个圈或这一项，也包括不是区域。`radius` 是现在的半径，`rate` 是现在每天长几米，`count` 是区域有几个圈（圈编号被忽略）。包装 `OW_ZoneInfo` |
| `OpenWinter.ZoneSetInt` | 区域、圈编号、变量名、值 | 1；0 没有这个圈；2 不是区域。圈自己的本地变量：圈内规则读它，就像读触发区或区域上的同名变量。读得到的有 `OW_NO_AIR`（1 没空气；−1＝在没空气的区域里这个圈有空气）、`OW_COLD`、`OW_HEAT`、`OW_DUST`、`OW_ALTITUDE`、`OW_DRY`、`OW_BARREN`、`OW_DIFFICULT`（1、2；−1 小路）、`OW_SHELTER`、`OW_SHADE`、`OW_UNDERGROWTH`，字符串 `OW_TERRAIN`（凡是规则问「这个地点标了什么」的地方，圈比区域优先，同触发区相加取高）。给 0 或空字符串＝拿掉这个变量。圈变量存在区域本地变量 `ZONE编号:名字`，随存档。包装 `OW_ZoneSetInt` |
| `OpenWinter.ZoneMark` | 物件、圈整数变量名 | 物件所站的所有圈里，这个整数变量的最大正值加最小负值（没有、不在圈里＝0）；引擎的圈变量规则也是这样合并。给脚本问圈标记用，例如 P 的造死灵脚本问 `OW_ZONE_NO_UNDEAD`（圣化 Hallow 设 1，引擎不读，只给脚本问）。包装 `OW_ZoneMark` |
| `OpenWinter.ZoneSetFloat` | 区域、圈编号、变量名、值 | 同 `ZoneSetInt`。浮点的圈专用变量 `OW_ZONE_WATER`：圈内水面升高多少尺（负＝降低），引擎在圈的圆上维持一块 `WaterLevel` 水位，圈长大或缩小时跟着重做（半径变化 0.5 米以上才重做）；只在 PnP 环境规则下作用。包装 `OW_ZoneSetFloat` |
| `OpenWinter.ZoneSetString` | 区域、圈编号、变量名、值 | 同 `ZoneSetInt`，字符串，例如 `OW_TERRAIN`。包装 `OW_ZoneSetString` |
| `OpenWinter.ZoneGetInt` | 区域、圈编号、变量名 | 值，没有＝0。包装 `OW_ZoneGetInt` |
| `OpenWinter.ZoneGetFloat` | 区域、圈编号、变量名 | 值，没有＝0。包装 `OW_ZoneGetFloat` |
| `OpenWinter.ZoneGetString` | 区域、圈编号、变量名 | 值，没有＝空字符串。包装 `OW_ZoneGetString` |
| `OpenWinter.GroundPatch` | 区域、形状（0 圆、1 矩形）、四个数（米；圆：圆心 x、y、半径、0；矩形：两个角的 x、y）、难行等级（1 难行、2 极难行、−1 道路） | 地块编号；0 没划（等级 0 或半径 ≤0）；−1 不是区域。脚本在区域里划一块难行地面（需求 146），算法与带 `OW_DIFFICULT` 的触发区完全一样（重叠取最重，道路只在没有更重的时候算；飞行、掘地、游泳者不受影响；只在桌面规则下）。存进区域字符串变量 `OW_GROUND`，随存档。不改地面高度（要高度见 `HeightPatch`）。包装 `OW_GroundPatch`、`OW_GroundPatchRect`。 |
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
| `OpenWinter.Possess` | 附身者、宿主、意志豁免 DC（0＝不掷）、法术（-1＝无）、挂靠的效果标签（字符串）、1＝附身者的身体离场、豁免成功后几小时内不得再附（整数） | 1 完成；2 经典规则；3 不能成对（同一个、已死或不存在、任一方已在附身中、玩家附身玩家角色、DM、玩家附身的宿主不在同一区域）；4 被禁附；5 豁免成功；6 免疫；-1 不是生物。需求 98（《玩家手册》p.250 魔魂壶、《怪物图鉴》幽灵恶意附身）：见 C# 的 `ForkPossession`。`ow_inc` 的 `OW_Possess`。 |
| `OpenWinter.Unpossess` | 宿主或附身者、之后几小时内不得再附 | 1 结束；2 它没在附身中；-1 不是生物。驱邪（《神圣大全》pp.57–58）用这个。`OW_Unpossess`。 |
| `OpenWinter.PossessedBy` | 生物 | 附身它的生物，没有＝无效对象。`OW_GetPossessor`。 |
| `OpenWinter.Possessing` | 生物 | 它附身的生物，没有＝无效对象。`OW_GetPossessed`。 |
| `OpenWinter.PossessionBar` | 宿主、附身者（无效对象＝任何附身者）、小时（0＝解除） | 1；-1 不是生物。按游戏历的小时算。`OW_SetPossessionBar`。 |
| `OpenWinter.Passage` | 起点位置（朝向＝往里的方向）、深度、宽度（米）、秒数（0＝到关掉为止）、唯一能用的生物（无效对象＝谁都能用） | 通道编号（大于 0）；0 尺寸不对；-1 位置不在区域里。需求 92（《玩家手册》p.261 穿墙术、p.259 相位门）：见 C# 的 `ForkPassage`。`OW_Passage`。 |
| `OpenWinter.PassageAllow` | 通道、生物 | 1；2 没有这个通道；-1 不是生物。再多一个能用的。`OW_PassageAllow`。 |
| `OpenWinter.PassageClose` | 通道 | 1 关了；2 没有这个通道。里面的人从较近的一端出来。`OW_PassageClose`。 |
| `OpenWinter.PassageAt` | 位置 | 那里所在的通道，没有＝0。`OW_PassageAt`。 |
| `OpenWinter.PathNext` | 生物、目标位置 | 下一个该去的位置（同区域就是目标，否则是穿过最少区域那条路的第一个门或触发器）；到不了＝无效位置。需求 92（《玩家手册》p.225 寻路）：见 C# 的 `ForkFindPath`。`OW_PathNext`。 |
| `OpenWinter.PathTransitions` | 生物、目标位置 | 中间要过几个门或触发器；-1 到不了。`OW_PathTransitions`。 |
| `OpenWinter.PathDirection` | 生物、目标位置 | 现在该走的朝向（度，路径的第一个转折）；-1.0 到不了。`OW_PathDirection`。 |
| `OpenWinter.PathAction` | 生物、目标位置 | 到目标位置（可在别的区域）这一步要做什么：0 走路、1 开门、2 解锁、3 攀爬（这一段有步行过不去的陡处），-1 无路。需求 546。`OW_PathAction`，常数 `OW_PATH_WALK` 等。 |
| `OpenWinter.PathActionObject` | 生物、目标位置 | 那一步所在的门（开、解锁），或路要穿过的触发器、攀爬要去的地方；没有＝无效对象。`OW_PathActionObject`。 |
| `OpenWinter.DestinationPanel` | 玩家、脚本名 | 在玩家客户端打开「去哪里」清单（所在区域与去过的区域的出口、有地图注记的地标，最近的出口标出）；选了或取消了，对玩家跑那支脚本；1 成功，2 不是玩家或没脚本名。需求 546。`OW_DestinationPanel`。 |
| `OpenWinter.DestinationPicked` | （无） | 清单最后一次选中的位置；取消＝无效位置（区域为无效对象）。交给 `OW_PathNext`／`OW_PathAction`。`OW_DestinationPicked`。 |
| `OpenWinter.NearestExit` | 生物 | 它所在区域里通往别的区域的最近的门或转场，要站的位置；没有＝无效位置。`OW_NearestExit`。 |
| `OpenWinter.RuneCircleCreate` | 造者、位置、Label、半径（尺，0＝表的） | 在位置刻一个符文环（fork_runecircle 的一行），回置放物；没这个环、没这个位置、造者种族不合 Maker＝无效对象。需求 534。`OW_RuneCircleCreate`。 |
| `OpenWinter.RuneCircleLabel` | 对象 | 它是哪个符文环（Label）；不是立着的符文环＝空字符串。`OW_RuneCircleLabel`。 |
| `OpenWinter.CanSeeExactHitPoints` | 观看者、生物（先推观看者） | 1＝观看者因战斗警觉知道这个生物的确切生命值（专注中、有专长、COMBATFORMS 新版、对方相邻且活着）；否则 0。`OW_CanSeeExactHitPoints`（需求 573） |
| `OpenWinter.RuneCircleCount` | 生物 | 它站在几个符文环里、得到几个环的效果。`OW_RuneCircleCount`。 |
| `OpenWinter.PathTrap` | 生物、目标位置、第几个（0＝最近） | 这一段路上已布设的陷阱：路径穿过的陷阱触发器、路旁 1.5 米内有陷阱的门与放置物；不管有没有被发现。没有＝无效对象。`OW_PathTrap`。 |
| `OpenWinter.Fatigue` | 生物、等级（0 治好休息能消的那部分；1 累一次：没事变疲乏、已疲乏变力竭；2 直接力竭） | 之后的等级 0–2；−1 经典规则（什么都没做，脚本自己套 PRC 的效果）；−2 不是生物；−3 不会累（不死、构装）或已死。需求 178：走 `ForkFatigue`（疲乏 −2 力量敏捷、不能跑不能冲锋；力竭 −6、半速），用来换掉 PRC 的 `EffectFatigue`／`EffectExhausted`。环境造成的疲乏（冷热、口渴、高处）治不掉，原因没了才消。包装 `OW_Fatigue`。 |
| `OpenWinter.Fallen` | 生物、classes.2da 行、旗标（非 0 堕落，0 恢复） | 1 做了；2 不行（堕落要求该职业有等级）；−1 经典规则；−2 不是生物。需求 420（《完美灵能》前圣念者）：堕落后该职业的职业能力全部失效（职业专长表给的专长、能施放的灵能、灵能点），不能再升这个职业（升级检查列出原因），武器与护甲熟练专长不受影响；恢复（赎罪）后一切回来。堕落的条件（改信神祇、违背神的要求）由脚本判定，引擎只管状态。状态记在生物的局部整数（见变量 OW_FALLEN_ 前缀），随生物存档。包装 `OW_Fallen`。 |
| `OpenWinter.FallenOf` | 生物、classes.2da 行 | 1 堕落中，2 没有；−1 经典规则；−2 不是生物。包装 `OW_GetFallen`。 |
| `OpenWinter.FatigueLevel` | 生物 | 0 没事、1 疲乏、2 力竭（不管来源，PRC 的 `PRCFatigue`／`PRCExhausted` 效果、狂暴后的 `OW_RAGE_FATIGUE` 标签效果也算＝疲乏，不另加减速）；−1 经典规则；−2 不是生物。包装 `OW_GetFatigue`（NWNX 名字不用 Get 开头）。 |
| `OpenWinter.GroundPatchRemove` | 区域、地块编号（0＝全部） | 拿掉几块；−1 不是区域。包装 `OW_GroundPatchRemove`。 |
| `OpenWinter.RaiseGround` | 区域、形状（0 圆、1 矩形）、四个数（同 GroundPatch）、高度（米，负数＝挖低） | 把那块地升高或降低（需求 146，挖沟、堆土垒；重叠处相加，单块限 ±10 米）：走路、寻路、站的高度都跟着变，存进区域（字符串变量 OW_GROUND_HEIGHT，见变量表）。回编号，0 没做，−1 不是区域。视线与掩蔽不受影响。包装 `OW_RaiseGround`、`OW_RaiseGroundRect` |
| `OpenWinter.LevelGround` | 区域、编号（0＝全部） | 把升降的地面恢复平整；回恢复了几块，−1 不是区域。包装 `OW_LevelGround` |
| `OpenWinter.HeightPatch` | 区域、形状（0 圆、1 矩形）、四个数（同 `GroundPatch`）、抬高的米数（负＝挖低，±50 以内） | 地块编号；0 没划（半径 ≤0 或高度 0）；−1 不是区域。脚本在区域里抬高或挖低一块地面（需求 146）：不改行走网格，只给那一带一个高度差；重叠处后划的算。生物的眼睛（视线的两端）按所站处的高度差抬高或降低；比视线高的土堆挡住视线（掩蔽、侦测、法术瞄准都走视线，一并受影响）；挖得 ≥0.75 米的坑里的目标、或两者之间 ≥0.75 米高（高过两人的脚）而没高过视线的土堆，给掩蔽（+4 AC、+2 反射，同 `ForkCover`）。存进区域字符串变量 `OW_HEIGHTS`，随存档。只在桌面规则下。服务器不改生物的 z，客户端要画出地面并把模型抬起来。客户端拿通知 `ground-heights`（需求 399，见 notify/world.md）：进区域送该玩家（有高度才送），地块增删或 `OW_HEIGHT`、`OW_HEIGHTS`、`OW_GROUND_HEIGHT` 改时送区域里所有玩家，内容 `{patches, triggers, ground}`（米；`ground` 是会真的改走路高度的 `RaiseGround` 那份，客户端只画不再另抬）；经典规则不送。包装 `OW_HeightPatch`、`OW_HeightPatchRect`。 |
| `OpenWinter.HeightPatchRemove` | 区域、地块编号（0＝全部） | 拿掉几块；−1 不是区域。包装 `OW_HeightPatchRemove`。 |
| `OpenWinter.GroundRise` | 区域、x、y（米） | 那里的地面比行走网格高几米（负＝低），浮点；无区域、经典规则＝0。触发区的 `OW_HEIGHT` 与地块都算。包装 `OW_GroundRiseAt`。 |
| `OpenWinter.WaterLevel` | 区域、形状（0 圆、1 矩形）、四个数（同 `GroundPatch`）、升高的尺数（负＝降低，±100 以内） | 变更编号；0 没做（0 尺、半径 ≤0、经典规则）；−1 不是区域。控水术（需求 421）：模块没有水深，只有「地」和「深水」两种三角形，所以这样换算：区域的水面＝区域里水三角形高度的中位数（没有水就取该块下最低的地）；升 N 尺＝新水面盖过 4 尺以上的地变深水（会游泳的游，不会的照 `SwimmingSystem` 的游泳与溺水），降 N 尺＝剩下的水不到 4 尺（水深 − N ≤ 4）的水变地（区域的浮点变量 `OW_WATER_DEPTH` 是水深，尺，没设＝10）。重叠处相加；存进区域字符串变量 `OW_WATER`，随存档，重建行走网格（`SetTile`、`PaintTerrain`）后自动补上。拿走变更时行走网格还原成原本的旗标。客户端拿通知 `water-level`（见 notify/world.md）画水面。包装 `OW_WaterLevel`、`OW_WaterLevelRect`。 |
| `OpenWinter.WaterLevelRevert` | 区域、变更编号（0＝全部） | 拿掉几个；−1 不是区域。水回到原样。包装 `OW_WaterLevelRevert`。 |
| `OpenWinter.WaterLevelAt` | 区域、x、y（米） | 那里的水位升了几尺（负＝降），所有变更相加，浮点；无区域＝0。包装 `OW_WaterLevelAt`。 |
| `OpenWinter.TerrainIllusion` | 区域、画法（同 `PaintTerrain`） | 幻象编号（正整数）；2 不是区域；−1 没有这套地砖；−2 画法读不懂；−3 这套地砖拼不出；−4 经典规则（需求 421，幻景地形、幻象奥秘）。区域里没识破它的玩家看到画出来的地形，之后进区域的也是；真实地砖、行走网格、所有规则和位置都不变（不像 `PaintTerrain` 对所有人改）。可以叠好几个，后做的盖在上面。不跟存档走（读档就没了，大家看到真实地形）。包装 `OW_TerrainIllusion`。 |
| `OpenWinter.TerrainIllusionDisbelieve` | 区域、幻象编号、生物 | 1 这个生物现在看到真实地形了（若是区域里的玩家，立刻单发给他真实地砖）；2 本来就识破了；−1 没有这个幻象；−2 不是生物；3 不是区域。脚本自己掷意志豁免再调。包装 `OW_TerrainIllusionDisbelieve`。 |
| `OpenWinter.TerrainIllusionSees` | 区域、幻象编号、生物 | 1 看到的是幻象，2 看到真实地形（识破了）；−1 没有这个幻象；−2 不是生物；3 不是区域。包装 `OW_TerrainIllusionSees`。 |
| `OpenWinter.TerrainIllusionEnd` | 区域、幻象编号（0＝全部） | 结束了几个，看过它的玩家单发真实地砖；−1 不是区域。包装 `OW_TerrainIllusionEnd`。 |
| `OpenWinter.TerrainMark` | 区域 | 记号编号（正整数）；0＝不是区域。记下区域现在的地砖，之后用 `TerrainRevert` 还原（幻景地形、塑石术这类暂时改地的法术先记再 `PaintTerrain`）。记号不跟存档走。包装 `OW_TerrainMark`。 |
| `OpenWinter.TerrainRevert` | 区域、记号编号 | 1 地砖已照记号还原（重建行走网格、通知客户端，记号用掉）；−1 没有这个记号（没记过、已用过、读档后失效）；2 不是区域。`HeightPatch` 的地块不归它管，用 `HeightPatchRemove`。包装 `OW_TerrainRevert`。 |
| `OpenWinter.TerrainForget` | 区域、记号编号 | 1 丢掉记号、区域不动（改动要永久时用）；−1 没有这个记号；2 不是区域。包装 `OW_TerrainForget`。 |
| `OpenWinter.SpeakFrom` | 说话者、位置、文字、音量（TALKVOLUME_*） | 1 说了；0 文字是空的；2 不是对象或位置不在它的区域（腹语术）。照该对象自己的话发出（名字、聊天脚本、语言都照常），但听得到的是离那个位置够近的人；先发区域通知 `speech-at` 让客户端把气泡放到那个位置。包装 `OW_SpeakFrom`。 |
| `OpenWinter.ReactionCount` | 生物、时刻（0 任何、1 宣告攻击、2 命中、3 伤害前、4 豁免前、5 引发借机、6 对手移动、7 生命降到 0、8 对手施法） | 它有几个能回应这个时刻的法术或专长（fork_reaction）；经典规则、没表回 0。包装 `OW_ReactionCount`。 |
| `OpenWinter.Reaction` | 生物、时刻、第几个（从 0） | 「Kind:Id:Cost:Allowed」，如「Spell:20106:4:1」；Cost 照 TurnEconomy 编号（4＝直觉），Allowed 0＝回合规则现在不让（措手不及、已用过）；超过最后一个回空字串。包装 `OW_Reaction`。 |
| `OpenWinter.Soulborn` | 生物、专长、种类（0 引导、1 魂触、2 分配）、法术（分配用，牺牲哪个法术位） | 「结果:数量」，结果 0 成功、1 没开、2 表里没这行、3 没次数、4 没动作、5 中立（魂触）、6 没法术位、7 这轮用过；数量＝魂能素、轮数或法术位环数（需求 428，表 fork_inc_act） |
| `OpenWinter.Madness` | 读的生物、豁免难度（0＝19）、来源物件 | 1 中了疯狂诅咒，0 豁免过了、已被诅咒或经典规则。卷匣魔像的卷轴（需求 438，煽动疯狂）：不过意志检定就立刻失去 1 点智力，之后每周再 1 点、不会恢复，智力 0 死亡；遗骸上的物品或放置物的脚本来调它|
| `OpenWinter.MadnessCure` | 生物 | 1 解除了疯狂诅咒（有限祈愿术的脚本来调）|
| `OpenWinter.FreeAttack` | 攻击者、目标 | 1 命中、0 没中、−1 没打成（经典规则、够不着、已死）。用主手武器全加值打一次近战，不占动作、不用掉本轮的借机攻击次数、也不引发借机（需求 451，圣念者的审判）
| `OpenWinter.PowerResistance` | 生物 | 灵能抗力（需求 467，PnP；经典规则回 0，没有生物回 −1）。ow_inc 的 `OW_GetPowerResistance` |
| `OpenWinter.GrappleCheck` | 甲、乙、甲的额外加值 | 对抗擒抱检定（需求 456 第 31 项，PnP）：甲掷擒抱加值（基本攻击、力量、体型、专长、fork_grapplemod、OW_GRAPPLE_BONUS）加额外加值，乙掷被攻击一方的加值；平手比加值，再平重掷。1 甲赢、0 乙赢、−1 经典规则或没有生物。ow_inc 的 `OW_GrappleCheck` |
| `OpenWinter.InWater` | 生物 | 1＝在游泳或站在水面（surfacemat 的 IsWater，不含飞行），0 不在，−1 没有生物（需求 456 第 21 项）。ow_inc 的 `OW_InWater` |
| `OpenWinter.Shapechange` | 生物、外观行、生物蓝图 resref（空＝用外观行）、最多生命骰（0＝不限）、秒数（0＝直到结束或休息）、只限植物 | 0 成功、1 经典规则、2 没这个形态、3 生命骰太多、4 不在 fork_plantforms 里、5 在 fork_form 形态中、6 已是这个样子。任意变身（需求 455，只 PnP）：只换外观与体型，属性、生命值、装备、灵能与法术都留着，所以还能显能；fork_form 的形态或休息会结束它|
| `OpenWinter.ShapechangeEnd` | 生物 | 1 还回了自己的样子，0 本来就没变 |
| `OpenWinter.ShapechangePlants` | （无） | fork_plantforms 有几个较小植物形态 |
| `OpenWinter.ShapechangePlant` | 第几个（从 0） | 「外观行:最多生命骰:名字」，过了最后一个是空 |
| `OpenWinter.GraftShopPanel` | 玩家的生物、移植师、身体（无效＝玩家自己） | 1 通知客户端开移植面板的委托模式（需求 465），否则 2 |
| `OpenWinter.GraftShopCommission` | 付钱的人、移植师、身体、移植体行 | 1 移植师开工且收了全额售价（不收经验、不用法术），否则 ForkGraft 的代码（-7 钱不够、-9 在忙、-10 太远…） |
| `OpenWinter.GraftShopPrice` | 移植师、移植体行 | 它要的金币（市价×PriceMult），-1＝它不做这件 |
| `OpenWinter.PromptText` | 玩家、提示、最多字数、回呼脚本 | 1 问了，0 没问（需求 462）。玩家答完在玩家身上跑回呼脚本 |
| `OpenWinter.PromptAnswer` | 玩家 | 玩家输入的一句话，取消是空 |
| `OpenWinter.PickCreature` | 玩家、最多生命骰（0＝不限）、回呼脚本、表名（空＝fork_pickcreature） | 列给玩家挑的生物数，-1 问不了 |
| `OpenWinter.PickedCreature` | 玩家 | 挑中生物的蓝图 resref，没挑是空 |
| `OpenWinter.PickedLook` | 玩家 | 挑中生物的外观行，没挑 -1 |
| `OpenWinter.PromptOk` | 玩家 | 1 答了，0 取消 |
| `OpenWinter.PickFromList` | 玩家、标题、行（一行一项「键\|文字」）、回呼脚本 | 列给玩家挑的行数，-1 问不了（需求 578 第 2 项，版本表 487）。包装 `OW_PickFromList` |
| `OpenWinter.SpendPrepared` | creature, class (-1 any), lowest level, highest (-1 9) | level of the prepared spell used up, -1 none (request 740). Wrapper `OW_SpendPrepared` |
| `OpenWinter.SpendPreparedAsk` | player, class, lowest, highest, title, callback script | spells offered, -1 could not ask. Wrapper `OW_SpendPreparedAsk` |
| `OpenWinter.WishEnchantPaid` | creature, caster level | 1 opened; the wish's 5000 experience already paid. Wrapper `OW_WishEnchant(.., TRUE)` |
| `OpenWinter.DeclareBonusOnce` | creature, 1 declare / 0 take back | the bonus, 0 none held. Wrapper `OW_DeclareBonusOnce` |
| `OpenWinter.QuenchItem` | item, seconds (0 lift) | fire properties, -1 no item. Wrapper `OW_QuenchItem` |
| `OpenWinter.PickedKey` | 玩家 | 挑中那行的键，取消＝"" |
| `OpenWinter.PickedIndex` | 玩家 | 挑中那行的行号（从 0），取消＝-1 |
| `OpenWinter.SkillMasteryAsk` | 玩家 | 开窗问一次技能精纯的挑选，1＝开了，0＝没欠或问不了；忘掉之前的取消（需求 605，版本表 488）。包装 `OW_SkillMasteryAsk` |
| `OpenWinter.SkillMasteryOwed` | 生物 | 还欠几个技能精纯的挑选（所有专长合计）。包装 `OW_SkillMasteryOwed` |
| `OpenWinter.HealPoolLeft` | 生物、专长 | 今天这个专长的治疗池还剩几点，0＝没有（需求 617，版本表 490）。包装 `OW_HealPoolLeft` |
| `OpenWinter.HealPoolHeal` | 施治者、专长、目标、点数 | 花治疗池点数治疗目标，回传花掉的点数（活的只花到缺的血量；不死当正能量伤害全花）。包装 `OW_HealPoolHeal` |
| `OpenWinter.EffectSaveVersus` | 豁免、加值、种类 | 只对有指定型态（`fork_spell_effect`）的法术才算的豁免加值效果，OW_YES 后接效果（需求 596，版本表 492）。包装 `OW_EffectSaveVersus` |
| `OpenWinter.ItemPsionicLevel` | 物品 | 灵能物品的显能者等级，0＝不是（需求 596，版本表 492）。包装 `OW_ItemPsionicLevel` |
| `OpenWinter.DeathRaiseOnly` | 生物、1／0／-1 | 把生物标成只能用复生类法术救回（-1 只问），再取 1／0＝现在有没有标（需求 597 第 4 项，版本表 493）。包装 `OW_DeathRaiseOnly` |
| `OpenWinter.SpellRaises` | 法术 | 1＝这个法术属复生类（`fork_raiseclass`；没表时 Resurrection、True Resurrection、Miracle、Wish）（需求 597，版本表 493）。包装 `OW_SpellRaises` |
| `OpenWinter.CreatureKind` | 生物、种类名 | 1＝生物属这个种类（`fork_creaturekind` 或 `OW_KIND_<种类>`；不死种族算 UNDEADLIKE）（需求 597 第 3 项，版本表 493）。包装 `OW_CreatureKind` |
| `OpenWinter.CreatureKindSet` | 生物、种类名、1／-1／0 | 把生物放进（1）、排除出（-1）或交回表（0）一个种类（需求 597，版本表 493）。包装 `OW_CreatureKindSet` |
| `OpenWinter.DispelDarkness` | 位置、半径（米）、等级 | 驱散范围内带黑暗描述的法术区域，每个先掷 d20＋等级对 11＋施法者等级（等级 0 不掷），再取消掉几个（需求 597 第 3 项，版本表 493）。包装 `OW_DispelDarkness` |
| `OpenWinter.SpellInhaled` | 法术 | 1＝法术有种类 `INHALED`（`fork_spell_effect`）＝吸入的毒气（需求 597 第 5 项，版本表 493）。包装 `OW_SpellInhaled` |
| `OpenWinter.Stability` | 生物、冲越 | 稳固加值（`fork_stable`），飞行中为 0（需求 597 第 6 项，版本表 493）。包装 `OW_Stability` |
| `OpenWinter.EffectForbidActions` | 位元 | 禁类动作的效果（1 类法术、2 类灵能、4 启动物品、8 超魔、16 超能专长），OW_YES 后接效果（需求 597 第 8 项，版本表 493）。包装 `OW_EffectForbidActions` |
| `OpenWinter.ForbiddenActions` | 生物 | 生物现在被禁的位元（需求 597，版本表 493）。包装 `OW_ForbiddenActions` |
| `OpenWinter.CreateCreation` | 造物者、蓝图、秒数、立方尺上限、材质位元、原料物品、精制品 | 造物：OW_YES 后接物品（失败 OBJECT_INVALID），再接代码（0 成功，-1 没这物品，-2 太大，-3 材质不对，-4 原料不对）（需求 597 第 17 项，版本表 493）。包装 `OW_CreateCreation` |
| `OpenWinter.PolymorphKeepsPowers` | 生物、1／0／-1 | 变形后仍能用自己的法术与灵能（-1 只问），再取 1／0（需求 597 第 22 项，版本表 493）。包装 `OW_PolymorphKeepsPowers` |
| `OpenWinter.EnergyDiceArm` | 生物 | 启动生物身上先不生效的能量骰效果，取回启动了几个（需求 597 第 24 项，版本表 493）。包装 `OW_EnergyDiceArm` |
| `OpenWinter.BreathStealDice` | 生物、骰数或 -1 | 偷袭龙时牺牲几个偷袭骰来推迟它的喷吐（-1 只问），再取目前设的数（需求 617，版本表 494）。包装 `OW_BreathStealDice` |
| `OpenWinter.PoisonMishap` | 使用者、毒行、0 抹毒／1 自然 1 | 使用毒物的危险：毒到自己回 1，没有或训练过回 0（需求 617，版本表 494）。包装 `OW_PoisonMishap` |
| `OpenWinter.HellfireInfuse` | 狱火术师、种类 | 狱火灌注（2 级）：迅捷动作，下一次用物品施法套上强化 1／扩大 2／延长 3／能量替换 10＋1～5；成功回 1，没学、没次数或没有迅捷动作回 0（需求 624，版本表 496）。包装 `OW_HellfireInfuse` |
| `OpenWinter.EffectDimensionalAnchor` | 无 | 回 OW_YES 与次元锚效果（需求 624，版本表 497）。包装 `OW_EffectDimensionalAnchor` |
| `OpenWinter.DimensionallyAnchored` | 生物 | 1＝跨次元移动被挡（需求 624）。包装 `OW_DimensionallyAnchored` |
| `OpenWinter.DivineGift` | 信徒、眷顾 1–8、目标 | 用一种神之眷顾，成功回 1（需求 624）。包装 `OW_DivineGift` |
| `OpenWinter.PsiPoolSource` | 生物、灵容或 OBJECT_INVALID | 选灵能点来源；0 可用、1 同调中、2 不行（需求 650）。包装 `OW_PsiPoolSource` |
| `OpenWinter.DispelPsionics` | 来源物件、半径（米）、检定加值 | 解除灵能爆发：只解除异能，d20＋加值对 11＋显能者等级，每个生物最多一个（最高的先试），异能的常驻区域各试一次；回解除个数（需求 665，只 PnP 有意义）。包装 `OW_DispelPsionics` |
| `OpenWinter.ChoiceOpen` | 生物 | 给该玩家弹出待选（或可重选）的 `fork_choice` 窗口；没有则回 0（需求 654）。包装 `OW_ChoiceOpen` |
| `OpenWinter.ChoicePicked` | 生物、Label | 该项已选的值，`"v,v"`，没选回空串（需求 654）。包装 `OW_ChoicePicked` |
| `OpenWinter.Veil` | 物件、施法者、placeables.2da 外观（-1 不换）、名字（空不换）、意志 DC、施法者等级、伤害骰数、秒数（0＝直到解除）、法术号 | 幻象伪装一个可置放物、门或物品，回 1 成功（需求 677，只 PnP）。包装 `OW_Veil` |
| `OpenWinter.Unveil` | 物件 | 解除伪装，回 1 表示本来有。包装 `OW_Unveil` |
| `OpenWinter.SawThrough` | 生物、物件 | 该生物是否已看穿，回 1／0。包装 `OW_SawThrough` |
| `OpenWinter.SeverPart` | 生物、0 眼／1 手、施法者等级、appearance.2da 外观（-1＝本人缩小） | 回分离出的部位生物，或 OBJECT_INVALID（需求 677）。包装 `OW_SeverPart` |
| `OpenWinter.PsiPoolCharge` | 生物、物品、点数 | 存点进物品点池，回实际存入数（需求 650）。包装 `OW_PsiPoolCharge` |
| `OpenWinter.EldritchArm` | 施法者、方式 0–3 | 让下一个合适的法术接魔焰，成功回 1（需求 624）。包装 `OW_EldritchArm` |
| `OpenWinter.TerrainOf` | 对象 | 它所在地方的地形名（`Forest` `Marsh` `Hills` `Mountain` `Desert` `Frozen` `Plains` `Beach` `Rock` `Underground` `Aquatic` `City`）；没有、经典规则、不是对象＝空字符串。给区域就答区域本身（不看触发器）。跟引擎自己用的是同一个答案（需求 124）。包装 `OW_GetTerrain`。 |
| `OpenWinter.TerrainAt` | 区域、x、y（米） | 同上，问一个位置。包装 `OW_GetTerrainAt`。 |
| `OpenWinter.CeilingHeight` | 区域 | 天花板离地几米（浮点；需求 58）。包装 `OW_GetCeilingHeight`。 |
| `OpenWinter.PassiveAgain` | 生物 | 一秒内把它在 fork_passive 表里的列再跑一次（原因 9）；1，2＝不是生物。包装 `OW_PassiveAgain`。 |
| `OpenWinter.PickLocation` | 玩家生物、脚本名、placeables.2da 列（-1＝不预览）、距离米（0＝不限） | 游标选位置或物件，选完（或取消）以该玩家为 OBJECT_SELF 跑那支脚本，不经模组 OnPlayerTarget（需求 190）；1，2＝不是玩家的生物或没给脚本。脚本里用 `GetTargetingModeSelectedObject`／`GetTargetingModeSelectedPosition`（物件无效＝取消）与 `PickFacing`。超过距离当成取消并提示。同一位玩家后叫的盖掉先叫的；之后再叫原版 `EnterTargetingMode` 则回到模组脚本。通知 `targeting-mode` 多两栏 `preview`（外观列）、`facing`（起始朝向，度），客户端回 `target` 请求时可带 `facing`。限制：客户端的半透明预览模型与滚轮转向还没做（引擎只把栏位送出去、收回来），没带 `facing` 时 `PickFacing` 是玩家自己的朝向。包装 `OW_PickLocation`。 |
| `OpenWinter.PickFacing` | 无 | 上一次选取的朝向（度，浮点）。包装 `OW_GetPickFacing`。 |
| `OpenWinter.PlaceableBlocks` | 摆设、1＝挡路 0＝不挡路 | 0＝马上把这个摆设的阻挡面从区域行走网格拿掉，并一直不放回去（摆设上的 OW_NO_WALKMESH，跟着存档）；1＝放回去。给预览用的摆设复本（需求 190）。1，2＝不是摆设。包装 `OW_PlaceableBlocks`。 |
| `OpenWinter.AbilityCheckBonus` | 生物、属性 0–5、现在是否真的掷骰（1／0） | 这只生物做该属性的检定时，属性调整值以外还要加的数（需求 64）：`Grant` 给 `Check:Str`…`Check:Cha`、`Check:All` 的加值（只在 PnP）加上战栗的 −2。第三个参数给 1 时，把「下一次检定用一次」的加值（`OW_CHECK_ONCE`、魔鬼恩宠）也加进来并用掉。不是生物或属性不对回 0。引擎自己的属性检定都问同一个数：先攻（敏捷）、绊摔／冲撞／冲越的对抗力量或敏捷检定、没有游泳技能时的力量游泳、憋气的体质检定。擒抱检定不算属性检定，只吃战栗减值。包装 `OW_AbilityCheckBonus`。C#：`ForkClassRules.AbilityCheck(w, c, ability, rolled)`、`ForkBonuses.ToCheck`、`ForkOnceBonus.TakeCheck`。 |
| `OpenWinter.AbilityCheckRoll` | 生物、属性 0–5 | 引擎替脚本掷一次该属性的检定：d20＋属性调整值＋`AbilityCheckBonus`（掷骰版，一次性加值用掉；战栗、不适的 −2 都在里面）。不是生物或属性不对回 0。要比难度自己比（不照书补回，ApiLevel 141）。包装 `OW_AbilityCheckRoll`；旧引擎回 0，脚本自己掷。 |
| `OpenWinter.FamiliarPick` | 主人、列、开关 | 替主人的魔宠选 `fork_familiar` 的一个可选列（开关 0＝取消），下次召唤起算（需求 108）。1 完成、2 经典规则、3 不是它现在能选的列、4 那一组已选满、-1 不是生物。包装 `OW_FamiliarPick`。 |
| `OpenWinter.FamiliarOption` | 主人、第几个（从 0） | 主人现在能选的第几个可选列的列号，过了最后一个回 -1。包装 `OW_FamiliarOption`。 |
| `OpenWinter.FamiliarPicks` | 主人、组 | 那一组主人能选几个；组填 0＝回魔宠召唤时用的等级（含 `LEVELS` 列算进来的职业）。包装 `OW_FamiliarPicks`。 |
| `OpenWinter.FeatOfKind` | 生物、种类（`fork_featkind` 的 Kind，可用 `\|` 连几种）、第几个（从 0） | 它有的那几种专长里的第几个（专长号由小到大；被 `OW_FEAT_LOSS` 拿走的不算），过了最后一个回 -1（需求 239）。包装 `OW_FeatOfKind`。 |
| `OpenWinter.PowerKnown` | 生物、第几个（从 0） | 它用显能职业学会的第几个异能（环级低的在前），过了最后一个回 -1（需求 239；不含借来的、职业直接给的）。包装 `OW_PowerKnown`。 |
| `OpenWinter.PowerLevelOf` | 生物、异能 | 它学这个异能时算几环，没学回 -1。包装 `OW_PowerLevelOf`。 |
| `OpenWinter.PowerForget` | 生物、环级（0＝任何环）、个数 | **永久**从它学会的异能里随机抹掉那一环的几个（会存档，升级时不会自动补回），回实际抹掉几个（需求 239 抹除灵能）。包装 `OW_PowerForget`。 |
| `OpenWinter.MetaconcertJoin` | 指挥、成员、灵能点、秒数 | 超能共鸣（需求 244，只在 PnP）：成员把那么多灵能点倒进指挥的共用池，持续那么多秒（0＝直到离开）。成员可以就是指挥自己；第一个成员加入时指挥也算进去。再叫一次＝再加点数。1 完成、2 经典规则、3 有一方不是灵能生物或已死、4 相距超过 20 尺、5 已满十人、6 成员点数不够、7 有一方已在别的共鸣里、-1 不是生物。包装 `OW_MetaconcertJoin`。 |
| `OpenWinter.MetaconcertLeave` | 生物 | 提前离开共鸣，拿回「池÷人数」；指挥离开＝整个结束，剩下的均分、除不尽的归指挥。拿回的点数只补回自己已花掉的，不会超过自己的上限。1 离开了、0 本来就不在。包装 `OW_MetaconcertLeave`。 |
| `OpenWinter.MetaconcertPool` | 生物、问什么 | 它所在的共鸣：0 池里剩几点、1 几个成员、2 它是不是指挥；不在任何共鸣回 0。包装 `OW_MetaconcertPool`。 |
| `OpenWinter.MetaconcertMember` | 生物、序号 | 它所在共鸣的第几个成员（0＝指挥，其余照加入顺序），没有＝OBJECT_INVALID。给脚本分配指挥说了算的东西（例如异能的属性伤害）用（需求 244 追加五，ApiLevel 206；ow_inc `OW_MetaconcertMember`） |
| `OpenWinter.MetaconcertSpendXp` | 生物、经验成本 | 把指挥那个异能的经验成本平均分给共鸣的成员（余数归指挥）；任何一个会因此掉级就一点都不扣，回 −1；不在两人以上的共鸣回 0；否则回扣掉的总数。ow_inc `OW_MetaconcertSpendXp`（需求 244 追加五，ApiLevel 206） |
| `OpenWinter.ParasiteAct` | 生物 | 让它身上的人格寄生（`OW_PSI_PARASITE`）现在就显现一次（引擎本来每轮自动做一次），回显现的异能，没有可显现的回 -1（需求 245）。包装 `OW_ParasiteAct`。 |
| `OpenWinter.StatusSet` | 生物、列代号、图示代号（可空）、严重度 0–2、标题、值、详情行（用 `\|` 隔开）、持续秒数（0＝到清除为止） | 1；2 不是生物或没给代号。在这名生物的玩家的状态列上报一笔（只送本人；同代号覆盖）。文字是英文键，客户端翻译。不进存档，读档后要重报。`ow_inc`：`OW_StatusSet`。 |
| `OpenWinter.StatusClear` | 生物、列代号（空＝脚本报过的全部） | 1；2 不是生物。`ow_inc`：`OW_StatusClear`。 |
| `OpenWinter.StatusArgs` | 生物、列代号、标题的参数（用 `\|` 隔开）、值的参数（用 `\|` 隔开） | 1；2 不是生物或没给代号；3 没有这一列（要先 `StatusSet`）。客户端把标题、值的英文键翻好后，用这些填 `{0}`、`{1}`…（需求 247）。参数只放数字和名字，不放还要翻译的键。`ow_inc`：`OW_StatusArgs`。 |
| `OpenWinter.StatusAim` | 生物、列代号、专长、子专长、交给脚本的数（`OW_UI_ARG`）、目标物件（无效＝没有） | 1；2 不是生物或没给代号；3 没有这一列。把这一列变成按钮：按下直接对这个目标用这个专长，不再让玩家选（需求 247）。`ow_inc`：`OW_StatusAim`。 |
| `OpenWinter.FeatCount` | 生物、专长行号 | 整数：它选了这个专长几次。没有＝0；`GAINMULTIPLE` 不是 1 的专长＝1；可重复的专长按升级记录里列出它的级数算（专长清单本身只存一份）。同一级选两次只算一次。包装 `OW_FeatCount`，旧引擎回 0 |
| `OpenWinter.SystemOn` | 系统代号 | 1 在玩这套系统的新版，0 PRC8 版（经典规则永远 0，不认识的代号也是 0）。`ow_inc` 的 `OW_SystemOn`（见“替换系统”，接口 285） |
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
| `OpenWinter.SendWhisper` | 说话者、听者、文字、是否不限距离 | 单向传话（需求 455，短讯术）：只听者的玩家看到，不开链接；1 送到、2 参数不对、3 听者没有玩家、4 太远（不限距离为否时要同一区域）。包装 `OW_Whisper`；`OW_SpendFocus(生物)`＝用灵能集中付费（包装 PsionicFocus 的 1） |
| `OpenWinter.MessageLink` | 施放者、目标、秒数、上限 | 传讯术（需求 457）：把两方连成悄悄话链，期限到了自动解除；施放者最多连上限个（＝施法者等级）。1 连上、4 已连过（重新计时）、2 已满、3 参数不对、5 经典规则（不起作用）。包装 `OW_MessageLink` |
| `OpenWinter.AiDmReady` | （无） | 需求 764：现在能不能请 AI 城主裁定（开着、没暂停、今天额度没用完、叙述权限开着、没设成人工批准）。包装 `OW_AiDmReady` |
| `OpenWinter.AiDmAsk` | 玩家、种类、文字、施法者等级、脚本 | 需求 764：把玩家的话交给 AI 城主裁定（文字最多 600 字），玩家会看到提示；之后对玩家跑脚本，读生物变量 `OW_RULING_KIND`、`OW_RULING_VERDICT`（1 准许、2 部分、3 拒绝、0 没能裁定，要退还花费）、`OW_RULING_ANSWER`。回传 1 已收下、0 现在无法裁定、2 已有一个在等、3 不是玩家或没有文字；只在回传 1 时扣花费。等待中的请求记在角色身上，随存档保存，读档后重新问。包装 `OW_AiDmAsk` |
| `OpenWinter.WorkBegin` | 工作者、名称、秒数、脚本、对象、距离、可否快转 | 需求 766 第 3 点：长时间工作（秒数照施法时间算）。别的指令、移动、战斗、死亡、对象消失或超出距离就中断；做完或中断都对工作者跑脚本，读 `OW_WORK_RESULT`（1 做完、0 中断）、`OW_WORK_LEFT`（没做的秒数）、`OW_WORK_NAME`、对象 `OW_WORK_TARGET`。回传 1 开始、0 参数不对、2 已在做、3 现在不行、4 太远。记在角色身上，读档后接着做。玩家有状态栏进度条与放弃、快转按钮。包装 `OW_WorkBegin` |
| `OpenWinter.WorkLeft` | 工作者 | 还剩几秒，没有工作＝0。包装 `OW_WorkLeft` |
| `OpenWinter.WorkStop` | 工作者 | 放弃工作（脚本以中断回呼）。包装 `OW_WorkStop` |
| `OpenWinter.WorkSkip` | 工作者、是否强制 | 把剩下的时间一次过完并推进时钟（限能休息处、单人）；1 成、2 拒绝。包装 `OW_WorkSkip` |
| `OpenWinter.SpontPickAsk` | 玩家、法术、标题、脚本 | 需求 768：让玩家先选好下次施放该法术（`fork_spont` 的 Total 转换）要放弃哪些已准备法术；现在不扣，取消不记。脚本读整数 `OW_SPONT_PICKED`（1 选好、0 取消）。没选就由引擎放弃最低环的。回传 1 已询问、0 不能问。包装 `OW_SpontPickAsk` |
| `OpenWinter.MessageLinked` | 生物 | 现在连着几个（过期的会被放掉）。包装 `OW_MessageLinked` |
| `OpenWinter.EffectSaveDC` | 效果 | 造出这个效果的那次施法的豁免难度；不是施法来的或不知道就是 −1（需求 456 第 28 项）。包装 `OW_EffectSaveDC` |
| `OpenWinter.Stabilize` | 生物 | 1＝瀕死的生物不再流血、保持稳定到站起来为止（流血效果静默结束，之后不接受会扣血的“瀕死生命变化”），0＝没在瀕死。包装 `OW_Stabilize`（需求 456 第 20 项） |
| `OpenWinter.IsStable` | 生物 | 1＝正瀕死且被稳定着。包装 `OW_IsStable` |
| `OpenWinter.SendHome` | 生物、旗标（同 PlaneTravel） | 同 PlaneTravel 的回传，另 −5＝它在现在的位面不是异界生物。把生物送回原住的位面（玩家回到它离开物质位面的地方）。包装 `OW_SendHome`（需求 456 第 30 项） |
| `OpenWinter.RacePick` | 生物、组（Group）、专长（−1＝就这样定下） | 1 选了；2 没这组或这项；3 这组已定；4 已选满；5 经典规则（全给，不用选）；6 还不到最少数不能定。包装 `OW_RacePick`（需求 457） |
| `OpenWinter.RacePicked` | 生物、组 | 这组选了的专长，"专长,专长"，没有＝""。包装 `OW_RacePicked` |
| `OpenWinter.RacePickFinished` | 生物、组 | 1＝这组已定。包装 `OW_RacePickFinished` |
| `OpenWinter.PowerPointsOf` | 生物、要什么（0 剩余、1 上限、2 不靠显能职业的那部分、3 最高的显能者等级、4 OW_CL_BONUS 效果现在给的施法者等级加成、5 OW_PSI_ML_BONUS 给的显能者等级加成，需求 212） | 点数（或等级，没有显能职业＝0）；没有生物＝2 |
| `OpenWinter.DeadRounds` | 生物 | 死了几个整轮（6 秒一轮；活着或没有死亡时间＝−1），再取 1；没有生物＝2。ow_inc 的 `OW_DeadRounds`（见“灵能点、灵能集中、显现选项”） |
| `OpenWinter.EffectInitiative` | 加值、类型 | 先攻加值效果（负数＝减值），再取 1。ow_inc 的 `OW_EffectInitiative`（见“先攻加值效果”） |
| `OpenWinter.EffectSaveOnce` | 加值 | 持续期间用一次的豁免加值效果，再取 1。ow_inc 的 `OW_EffectSaveOnce`（见“持续期间用一次的加值”） |
| `OpenWinter.EffectConfirmOnce` | （无） | 持续期间用一次的重击自动确认效果，再取 1。ow_inc 的 `OW_EffectConfirmOnce` |
| `OpenWinter.EffectRerollOnce` | 种类位 | 持续期间用一次的重掷效果，再取 1。ow_inc 的 `OW_EffectRerollOnce`（见“持续期间用一次的重掷与加值”） |
| `OpenWinter.EffectBonusOnce` | 加值、种类位 | 持续期间用一次、涵盖几类掷骰的加值效果，再取 1。ow_inc 的 `OW_EffectBonusOnce` |
| `OpenWinter.TakeRerollOnce` | 生物、种类位 | 1＝有涵盖这类的重掷（已用掉），0＝没有。ow_inc 的 `OW_TakeRerollOnce` |
| `OpenWinter.TakeBonusOnce` | 生物、种类位、差多少 | 用掉的加值，0＝没有够用的。ow_inc 的 `OW_TakeBonusOnce` |
| `OpenWinter.AddDamageScript` | 物件、标签、脚本名 | 1＝挂上了，0＝不行。ow_inc 的 `OW_AddDamageScript`（见“一个物件挂多支受伤脚本”） |
| `OpenWinter.AddNearDamageScript` | 生物、标签、脚本名 | 挂「旁人快受伤」脚本（需求 345，灵域守护、审判、消耗）：1＝挂上了，0＝不行。ow_inc 的 `OW_AddNearDamageScript`（见“一个物件挂多支受伤脚本”末尾） |
| `OpenWinter.RemoveNearDamageScript` | 生物、标签 | 拿掉旁人受伤脚本：1／0。包装 `OW_RemoveNearDamageScript` |
| `OpenWinter.RemoveDamageScript` | 物件、标签 | 1＝拿掉了，0＝没有那个标签。ow_inc 的 `OW_RemoveDamageScript` |
| `OpenWinter.LostLevels` | 生物、几游戏小时内（0＝不限） | 永久失去、还没找回的等级数。ow_inc 的 `OW_LostLevels`（见“负向等级 24 小时后的豁免”） |
| `OpenWinter.RestoreLostLevel` | 生物、几游戏小时内（0＝不限） | 还回最近一次失去的经验值，回还了多少（0＝没有）。ow_inc 的 `OW_RestoreLostLevel` |
| `OpenWinter.CanTouch` | 攻击者、防御者 | 防护邪恶／魔法圈／圣域（需求 432，只 PnP）：召唤或 OW_CONJURED 的生物，阵营合 OW_WARD_SUMMONED，或防御者站在挡它的圈里（召唤生物专用的 OW_AddWard），它的天生武器和空手碰不到防御者，回 0；否则 1。法术、远程、手持武器不挡。引擎打近战时自己照这条挡，这个函数给脚本问 |
| `OpenWinter.LoseLevel` | 生物、等级数 | 永久失去等级（需求 432，复活术用）：记进 OW_LOST_LEVELS，OW_RestoreLostLevel 可还回。回失去几级；1 级的生物改失去 2 点体质（永久效果，标签 OW_LEVELLOSS_CON），回 −1 |
| `OpenWinter.DeadSince` | 生物 | 死了几个整游戏日（死时记的 OW_DIED_AT；活着或没记＝−1） |
| `OpenWinter.SpellLoss` | 生物、百分率 | 备妥还没用的法术、自发施法者每环剩下的次数，各以这个百分率失去（休息补回）；回失去几个。经典规则回 0 |
| `OpenWinter.RaisedHitPoints` | 生物 | 复活术的生命值（需求 432，只 PnP）：把活着的生物的生命值设成它的生命骰数（失去一级之后的等级；至少 1，至多上限），回现在的生命值；死着或没有＝0，经典规则＝−1 什么都不动。ow_inc 的 OW_RaisedHitPoints |
| `OpenWinter.EffectEnergyDice` | 骰数、距离（米）、先等启动（1／0；需求 597，版本表 493） | 下一个能量伤害能力多／少几个伤害骰的效果，再取 1。ow_inc 的 `OW_EffectEnergyDice`（见“能量伤害骰增减”） |
| `OpenWinter.VersusCreature` | 效果、生物 | 效果改成只对那个生物算，再取 1。ow_inc 的 `OW_VersusCreature`（见“只对某个生物有效的效果”） |
| `OpenWinter.MarkUnaware` | 效果、要藏起来的生物 | 效果改成身上带着它的生物察觉不到那个生物，再取 1。ow_inc 的 `OW_EffectUnaware`（见“单一观察者察觉不到某生物”） |
| `OpenWinter.MarkWaterWalk` | 效果、1 标记或 0 取消 | 效果改成身上带着它的生物能在水面行走，再取 1。ow_inc 的 `OW_EffectWaterWalk`（见“水面行走”） |
| `OpenWinter.BigAttack` | 生物、字符串 `crush` 或 `sweep` | 碾压或扫尾（需求 409，PnP，标准动作；**已被编号 403 的 `OpenWinter.SpecialAttack`／`fork_specialatk` 取代，新数据请填 403，409 只为旧数据保留**）：生物要在 `fork_bigattack` 有那一类的列。列的范围（Reach7 尺，扫尾只打背后的半圆）内、比它至少小 FoeSmaller 级的敌人各做反射豁免，DC＝10＋½生命骰＋力量调整，失败受 Dice7 里它体型那格的钝击伤害（再加 StrHalves 份力量；Half 1＝豁免成功减半，否则无事；Prone 1＝失败的被撞倒）。回有几个敌人被卷入，0＝没有这个攻击或附近没有敌人，-5＝经典规则。ow_inc 的 `OW_BigAttack` |
| `OpenWinter.Stampede` | 生物、对象 | 让这只生物所在的兽群（OW_STAMPEDE＝1）狂奔；回有几只跑了，0＝不是兽群的或没有谁能跑，-5＝经典规则。ow_inc 的 `OW_Stampede`（需求 384） |
| `OpenWinter.FeatSpeedBonus` | 生物、字符串 | 专长（`fork_feat_speed`）给某种移动动作（Kind：Withdraw、Run、Charge……）的速度加值，单位尺，只 PnP，经典规则回 0。ow_inc 的 `OW_FeatSpeedBonus`（需求 378） |
| `OpenWinter.FavoredEnemyBonus` | 生物、对象 | 对那个对象的宿敌加值（武器伤害；规则书里每种宿敌各自的，经典规则 1＋游侠等级÷5），不是宿敌取 0。ow_inc 的 `OW_FavoredEnemyBonus`（见“对某个对象的数值”） |
| `OpenWinter.SkillRankVersus` | 生物、技能、对象 | 含只对那个对象才算的加值（宿敌、种族对种族、只对某生物的效果等）的技能总值，用不了的技能取 -1。ow_inc 的 `OW_SkillRankVersus` |
| `OpenWinter.BlockArcaneRest` | 生物、游戏小时（-1 只问） | 回剩下的小时。ow_inc 的 `OW_BlockArcaneRest`／`OW_ArcaneRestBlocked`（需求 734） |
| `OpenWinter.ScryConnection` | 观看者、目标 | 观看者身上最强的联系物种类。ow_inc 的 `OW_ScryConnection`（需求 734） |
| `OpenWinter.ItemConnection` | 物品、对象、要设的种类（-1 只问） | 物品对那个对象是什么。ow_inc 的 `OW_ItemConnection`／`OW_SetItemConnection`（需求 734） |
| `OpenWinter.BelieveHazard` | 生物、位置、半径米、秒 | 它信以为真的危险。ow_inc 的 `OW_BelieveHazard`（需求 735） |
| `OpenWinter.SceneFire` | 物件、动作（-1 问、0 灭、1 点）、燃料秒 | 回剩余秒、是否在烧。ow_inc 的 `OW_LightFire`／`OW_PutOutFire`／`OW_IsFireBurning`（需求 735） |
| `OpenWinter.Taint` | 生物、轨道、动作（0 问、1 得、2 减）、点数、豁免 DC 或减法 | 回点数、阶段、变化量。ow_inc 的 `OW_GainTaint` 一组（需求 731） |
| `OpenWinter.GazeReaches` | 凝视者、目标 | 指定凝视时目标现在要不要豁免（需求 771）。ow_inc 的 `OW_GazeReaches`（见“凝视攻击”） |
| `OpenWinter.LycanCure` | 病人、医者、方式（0 问、1 颠茄、2 治疗、3 满月、4 直接解除） | 兽化症治疗（需求 767）。ow_inc 的 `OW_LycanCure`、`OW_LycanHoursSince`（见“后天兽化症的治疗”） |
| `OpenWinter.EffectMinimizeNext` | 尺（选填，0＝只带效果者） | 下一个打到自己的可变数值取最小的效果，再取 1。ow_inc 的 `OW_EffectMinimizeNext`（见“下一个可变效果取最小”） |
| `OpenWinter.CreateTempItem` | 目标、蓝图、期限（秒）、数量、离身秒数 | 在目标身上做出暂时存在的物品，再取物品（或无效物件）；之后 1。ow_inc 的 `OW_CreateTempItem`（见“暂时存在的物品”） |
| `OpenWinter.EffectUndeadTraits` | 部分（相加，0＝全部） | 给非不死生物不死特性的效果，再取 1。ow_inc 的 `OW_EffectUndeadTraits`（见“不死特性效果”） |
| `OpenWinter.UndeadTraits` | 生物、部分（0＝任一） | 生物有没有这部分不死特性（种族是不死生物，或带这效果），再取 1 或 0；之后 1。ow_inc 的 `OW_HasUndeadTraits` |
| `OpenWinter.UndeadCreationBlocked` | 地点 | 这里能不能制造或召唤不死生物：在祝圣术范围里，或 20 尺内有没被亵渎压住的崇圣存在，就是 1；再取 1。ow_inc 的 `OW_UndeadCreationBlocked`（见“祝圣与亵渎”） |
| `OpenWinter.GravityAt` | 地点 | 那里的重力：0 正常、1 重、2 轻、3 无、4 客观定向、5 主观定向；再取 1。ow_inc：OW_GravityAt（见“重力”） |
| `OpenWinter.GrantSwiftStep` | 生物 | 需求 563 第 4 条：本轮多一次 5 尺步伐（迅捷动作，不引发借机攻击、不算本轮的移动）。1 做了，0 不是生物。ow_inc：`OW_GrantSwiftStep` |
| `OpenWinter.FindHazard` | 生物、米数 | 范围内最近的危险点（标了 `OW_CLIFF`／`OW_FIRE`／`OW_LAVA` 的物件；需求 642），没有回无效物件。包装 `OW_FindHazard` |
| `OpenWinter.HiddenBladeDC` | 生物 | 它身上藏刃的搜索 DC（`fork_gear` 选填列 `HiddenDC`；需求 586），没有回 0。包装 `OW_HiddenBladeDC`；搜身脚本自己掷搜索检定 |
| `OpenWinter.AbolethGlyphCreate` | 制作者、位置、法术行、施法者等级 | 底栖魔鱼普通符印（需求 653；LoM p.22）：非底栖魔鱼的敌人进入 5 尺就挨储存的法术，1 分钟后重置；回置放物。包装 `OW_AbolethGlyphCreate` |
| `OpenWinter.AbolethGlyphMaster` | 制作者、位置、`fork_abolethglyph` 的 Label | 大师符印；回置放物。包装 `OW_AbolethGlyphMaster`。表列：Label Name Radius CL Price MakeSpells Effect（DROWN／ENFEEBLE／LAW／GLORY／SLIME／EXTEND）、选填 DC、Appearance |
| `OpenWinter.PsiSealPlace` | 制作者、门或箱子、法术／异能行、显能者等级 | 灵印刻在门或箱子上（需求 676；LoM 制造灵印）：看得见的魔法陷阱，触发者挨封存的异能，之后消失；解除装置 DC 25＋等级。回 1／0。包装 `OW_PsiSealPlace` |
| `OpenWinter.RollCount` | 无 | 需求 689：还留着的 d20 掷骰数（最近 12 秒：攻击、重击确认、豁免；不进存档）。包装 `OW_RollCount` |
| `OpenWinter.RollId` | 序号（0 最新） | 该掷骰的编号，没有为 0。包装 `OW_RollId` |
| `OpenWinter.RollInt` | 编号、栏位 | kind（1 攻击 2 重击确认 3 豁免）／roll／bonus／dc／success／spell／save／age；没有为 -1。包装 `OW_RollInt` |
| `OpenWinter.RollObject` | 编号、0 掷骰者／1 对象 | 对象。包装 `OW_RollObject` |
| `OpenWinter.RollAgain` | 编号 | 重掷，新结果取代旧的：0 没有这次掷骰；1 结果不变；2 变了且已照做（退回或补上伤害、移除豁免掉的法术效果）；3 变了但做不了（目标已死，或失败后没有可补的伤害）。命中附带效果（毒等）不重放；不愿意的目标的法术抗力和意志豁免由祈愿脚本先做。包装 `OW_RollAgain` |
| `OpenWinter.MimicVoice` | 生物, 模仿对象 | 需求 695：用听过的某个生物的嗓音说话（对象无效＝恢复自己的）。1 成功；0 没有能力或没听过。给怪物脚本用，玩家用 `/mimic` |
| `OpenWinter.QuickRecovery` | 生物 | 需求 702 快速恢复（只 PnP）：震慑或晕眩时用移动动作重做豁免（用造成它的那次豁免种类与 DC；没有豁免的效果用意志，DC 10＋施放者½HD＋魅力调整）。0 没有震慑晕眩；1 解除；2 失败；3 移动动作用掉了 |
| `OpenWinter.StrikeTwo` | 生物、目标一、目标二 | 需求 740-6（只 PnP）：整轮动作，对两个不同且在威胁范围内的生物各打一次全加值近战。1 打了，0 不能 |
| `OpenWinter.CannotTarget` | 被禁者, 目标, 秒（`OW_CannotTarget(oWho, oWhom, fSeconds)`） | 需求 721：这段时间 oWho 不能攻击 oWhom、对它施法或用能力、对它做战技（范围效果仍波及）；秒 ≤0 解除。回 1 成功 |
| `OpenWinter.ActNow` | 生物 | 需求 706：这轮还没动过就立刻插队行动（1），否则下一轮最先动（2）；0 没有生物。回合制用 |
| `OpenWinter.TimeRewindTurn` | 生物 | 需求 706：生物所在区域退回到它上一个自己回合开始时（即时制同 `TimeRewind`）。弹出退回的生物数 |
| `OpenWinter.EffectBonusOnceVersus` | 加值, 种类, 种族 | 需求 706：同 `EffectBonusOnce`，种类另有 64＝下一次法术／异能的豁免难度、128＝下一次伤害掷骰；种族（-1 任意）只对这两种有效 |
| `OpenWinter.LuckPoints` | 生物 | 需求 702：今天剩的幸运点（`fork_luck`，只 PnP） |
| `OpenWinter.LuckSpend` | 生物, 掷骰名, 技能 | 花点做某种重掷（脚本自己重掷用，如 damage、init、caster、heal）。1 成功；0 没有专长、点数或次数 |
| `OpenWinter.LuckReroll` | 生物, 掷骰编号 | 花点重掷记下的一次掷骰（编号见 `OpenWinter.RollId`）。-1 没有可用专长，其余同 `RollAgain` |
| `OpenWinter.DriveIntoHazard` | 生物、危险点、秒 | 不管下什么命令，把生物赶进那个危险点：到了之后悬崖按落差坠落（ForkFall）、火 1d6 火伤，熔岩照它自己的接触规则。回 1，不行回 0。包装 `OW_DriveIntoHazard` |
| `OpenWinter.ForceRetreat` | 生物、对象、秒数 | 需求 564 第 1 条：生物在这些秒内无论玩家下什么命令都向远离那个对象的方向跑（每秒清一次动作队列再补一段跑）；死了、离开区域、时间到就结束。生物整数 `OW_RETREAT_UNTIL`（世界秒数）可读。1 做了，0 做不到。ow_inc 的 `OW_ForceRetreat` |
| `OpenWinter.RecheckDeath` | 生物 | 需求 626 第 4 条：低于死亡门槛的生物当场死亡（改小 `OW_DEATH_LOWER` 之后调）。1 死了，0 没有。ow_inc 的 `OW_RecheckDeath` |
| `OpenWinter.Fall` | 生物、浮点数 米、整数 来源 | 统一坠落入口（需求 541，PnP；PHB p.303 每 10 尺 1d6、最多 20d6，骰面照重力）：来源 1 攀爬失手、2 飞行结束、3 推落（击退、陷阱门、悬崖）、4 解除或松手（效果解除、天花板攀附松手、悬吊放下、坐骑甩落）。先减免：羽落（标签 OW_FEATHER_FALL 的效果）、无重力、职业的缓落、FallReduce 加值、OW_FALL_REDUCE 百分比、C# 的 `ForkFall.Absorb` 处理者（接住、水面缓冲）；再扣伤害（钝击，无视减伤）。返回伤害：0 没有或经典规则、−1 没有生物、−2 来源错。ow_inc：OW_Fall、常数 OW_FALL_CLIMB／FLIGHT／PUSH／RELEASED。C#：`ForkFall.Fall(世界, 生物, 米, 来源, minDice, wingsHold, roll)`、`ForkFall.Absorb` 事件（返回 true＝这次摔落被接住、不扣伤害）。攀爬失手、飞行落地、悬吊放下、天花板松手都已走这个入口。 |
| `OpenWinter.FallDie` | 生物 | 它所在处每 10 尺坠落伤害的骰面：6，重力重 10、轻 4、无重力 0（不会掉）；再取 1。ow_inc：OW_FallDie、OW_FallDamage（见“重力”） |
| `OpenWinter.MakeWall` | 放置物、长、高、厚（米）、生命值（0＝用它自己的）、秒数（0＝到被打破或移除为止） | 1；0 尺寸不对；-1 不是放置物。接口 241（XPH 星质墙）：把放置物变成一段直墙，见“脚本造的墙” |
| `OpenWinter.WallBlocks` | 墙、挡移动（0／1）、挡视线（0／1） | 1；0 还不是墙；-1 不是放置物。接口 291（XPH 能量墙），见“脚本造的墙” |
| `OpenWinter.WallHidden` | 墙、画成无形（0／1） | 1；0 还不是墙；-1 不是放置物。需求 417 第 7 项（力场墙）：墙照样挡路，客户端不画方块；要同时看得穿，另用 WallBlocks。ow_inc 的 `OW_WallHidden`，见“脚本造的墙” |
| `OpenWinter.WallBreakers` | 墙、法术号文字（"12,34"，空＝没有） | 1；0 不是墙或文字读不懂；-1 不是放置物。伤害带着这些法术号打到这面墙，墙当场倒（石墙怕开凿、力场墙怕解离术）。存在墙的局部字符串里。见“脚本造的墙” |
| `OpenWinter.WallBreakBy` | 墙、法术号 | 1 墙倒了；0 这个法术不在它的名单里；-1 不是墙。给不走伤害路径的法术脚本（驱散）自己问 |
| `OpenWinter.WallWeakness` | 墙、DAMAGE_TYPE_* 位、百分比 | 1；0 不是墙或数字不对；-1 不是放置物。那些伤害类型打到墙上算百分之几（冰墙怕火：200；100 拿掉这一行）。见“脚本造的墙” |
| `OpenWinter.EffectMissOnce` | 种类位（1 近战、2 远程武器、4 接触，相加；0＝全部） | 一次的「未命中」效果，再取 1。身上有这个效果的生物被打，第一下本来会命中的攻击改判未命中，效果随即移除（预知、预兆这类）。要单独套用。ow_inc 的 `OW_EffectMissOnce`，见“持续期间用一次的未命中” |
| `OpenWinter.Hoist` | 生物、离地尺数（浮点） | 1 吊起了；-1 不是活的生物；-2 它自己会飞。需求 417 第 10 项（反重力、奥提路克念动球）：用它的飞行高度把生物吊在空中（局部整数 OW_FLY），定住它是法术自己的定身效果。0 尺等于放下（同 HoistDrop）。ow_inc 的 `OW_Hoist`，见“吊起与坠落” |
| `OpenWinter.HoistMove` | 生物、位置 | 1 移了，高度不变；-1 不是生物；-2 位置在别的区域；-3 那里没地方站。ow_inc 的 `OW_HoistMove` |
| `OpenWinter.HoistDrop` | 生物 | 它受的坠落伤害（0＝没受伤、羽落术不伤）；-1 没被吊着。照书：每 10 尺 1d6、最多 20d6，重力骰与坠落减免照算。ow_inc 的 `OW_HoistDrop` |
| `OpenWinter.AnimatePlant` | 植物（植物生物或植物形的放置物）、秒数、主人、放置物变成的生物蓝图、拴绳米数（0＝不限）、最多生命骰（0＝不限） | 状态，再取受指挥的生物：1 好了；2 不是植物；-1 对象或主人不对；-3 生命骰超过上限；-4 放置物没给蓝图；-6 植物生物已在别人麾下。需求 415 第 6 项（号令植物第二用法）。ow_inc 的 `OW_AnimatePlant`（受指挥的生物用 `OW_AnimatedPlant` 取）；见“号令植物的第二用法” |
| `OpenWinter.PlantRest` | 受指挥的植物 | 1 立刻变回植物（放置物原样立在生物现在站的地方）；2 本来没被指挥。ow_inc 的 `OW_PlantRest` |
| `OpenWinter.PlantLeft` | 生物 | 还受指挥几秒（浮点）；没有＝0。ow_inc 的 `OW_PlantLeft` |
| `OpenWinter.IsPlantObject` | 物件 | 1 是植物（植物种族的生物、有 OW_PLANT 的物件、或外观标签含 tree／bush／shrub／vine／plant／flower／mushroom／fern／hedge／weed／sapling／stump 的放置物）；2 不是。ow_inc 的 `OW_IsPlantObject` |
| `OpenWinter.SecretMark` | 门或放置物、搜索难度 | 1；-1 不是门或放置物。需求 417 第 11 项（暗门、隐藏物件）：标成暗物件，没人找到前不通知玩家客户端，位置照旧挡路。难度 0＝变回一般。ow_inc 的 `OW_SecretMark`，见“暗门与隐藏物件” |
| `OpenWinter.SecretFound` | 暗物件、找到的生物（可无效） | 1 刚找到；2 早就找到了；-1 不是暗物件。找到后所有玩家都看得到（侦测暗门这类法术用）。ow_inc 的 `OW_SecretFound` |
| `OpenWinter.SecretKnown` | 物件 | 1 已找到或根本不是暗物件；2 还藏着；0＝旧引擎。ow_inc 的 `OW_SecretKnown`（旧引擎当作已知） |
| `OpenWinter.HiddenFromClients` | 物件 | 位掩码，玩家客户端现在不被告知这个物件的原因，0＝看得到（无效物件、旧引擎也是 0）。1 脚本藏了它（NWNX_Visibility 对所有人设成隐藏、仅 DM 或对玩家隐藏）；2 外观是不可见物件（placeables.2da 标签 InvisObj 或 Invisible 开头的行（第 157、479、15105、15106 行等；只有没模型的灯不算），或一般门模型为空）；4 没人找到的暗物件。需求 422（侦测暗门用）：取 &4 只要引擎暗门，&3 是别的藏法（多半是剧情故意藏的）。ow_inc 的 `OW_HiddenFromClients`；不加 ApiLevel，旧引擎回 0 |
| `OpenWinter.Illusion` | 施放者（可无效）、位置、种类（`image` 或 `sound`）、文字、半径（米）、秒数（0＝到 IllusionEnd） | 编号（1 起）；0 文字是空的；-1 种类不对；-2 没这个位置。需求 417 第 13 项（鬼魅音效、幻象影像）：引擎记着、通知客户端，见“幻象与第二视点（通知）”。ow_inc 的 `OW_Illusion` |
| `OpenWinter.IllusionEnd` | 编号 | 1 结束了；0 没在进行。ow_inc 的 `OW_IllusionEnd` |
| `OpenWinter.SoulBind` | 尸体、宝石、效果 | 把尸体的灵魂困进宝石（效果只取它的施法者等级与法术），再取 1 困住或 0；之后 1。ow_inc 的 `OW_SoulBind`（见“困魂”） |
| `OpenWinter.SoulBound` | 尸体 | 灵魂还困着＝1、否则 0（放出时清掉变量），再取 1。ow_inc 的 `OW_SoulBound` |
| `OpenWinter.PsiTempPoints` | 生物、点数、秒数、标签 | 给暂时灵能点，再取 1 给了或 0（同标签留着的不少于它），之后 1。ow_inc 的 `OW_PsiTempPoints`（见“灵能点、灵能集中、显现选项”） |
| `OpenWinter.PsiTempPointsLeft` | 生物 | 剩下的暂时灵能点（桌面规则），再取 1。ow_inc 的 `OW_PsiTempPointsLeft` |
| `OpenWinter.PowerPointsSpend` | 生物、点数（负数＝把花掉的还回去） | 1＝已扣，2＝不够、一点没扣 |
| `OpenWinter.PowerPointsDrain` | 受害者、拿的人（无效物件＝点数只是消失）、点数、暂时点数持续秒数 | 从受害者拿最多这么多灵能点给拿的人（先还它花掉的，多的变暂时灵能点，标签 `OW_PSI_DRAIN`），再取 1，前面是实际拿走的点数；2＝没有受害者。需求 396，见“灵域光环（需求 396）”。ow_inc 的 `OW_PowerPointsDrain` |
| `OpenWinter.PsionicFocus` | 生物、做什么（0 问、1 消耗、2 直接取得、3 专注检定 DC 20 取得、4 失去） | 1＝集中着／已消耗／已取得／已失去，2＝否 |
| `OpenWinter.IsPsionic` | 生物 | 1＝灵能生物，2＝不是 |
| `OpenWinter.PowerChoose` | 生物、灵能的法术号、选项的 Value | 1＝已选，2＝这个灵能没有这个选项 |
| `OpenWinter.ContingencyStore` | 生物、标签、法术、条件、条件数值、保存秒数（0＝不限）、施法者等级（0＝引擎算）、难度（0＝引擎算）、超魔、职业（-1）、法术环数（-1）、目标地点的区域（无效＝自己）、坐标 | 1＝存好，2＝不行。存一个条件成立时由引擎放出的法术（见“触发术”），同标签的被取代 |
| `OpenWinter.ContingencyInfo` | 生物、标签、要问什么（Spell、CasterLevel、SaveDC、MetaMagic、Class、SpellLevel、Condition、Value、Left） | 状态（2＝没有），再取数值 |
| `OpenWinter.ContingencyEnd` | 生物、标签（""＝全部） | 1＝清掉了，2＝没有 |
| `OpenWinter.ContingencyFire` | 生物、标签 | 1＝放出了，2＝没有、生物已死、或被脚本拦下 |
| `OpenWinter.NullField` | 物件、种类（0 取消、1 魔法、2 灵能、3 两者）、半径（尺，0＝10） | 无。物件成为魔法或灵能失效的场（见“失效场”），取代原有的 |
| `OpenWinter.InNullField` | 生物、种类（1 魔法、2 灵能） | 1＝它站的地方该种失效，2＝没有 |
| `OpenWinter.NullCone` | 物件、种类（0 取消、1 魔法、2 灵能、3 两者）、长度（尺，0＝150） | 无。物件朝面前投出一个锥形的失效场（见“眼魔的眼”），两套规则都有 |
| `OpenWinter.EyeRay` | 生物、第几道射线（0–9）、目标 | 1 射出、2 接触攻击没中、0 没有这道或没有目标、−1 这只眼已是法术柄、−2 本轮用过、−3 那个方向已有三只、−4 那里魔法无效、−5 太远、−6 现在不能行动、−7 还欠法术柄没选、−8 被脚本拦下 |
| `OpenWinter.EyeRayState` | 生物、第几道 | 1＝本轮还能射，否则同上的 0、−1、−2、−7 |
| `OpenWinter.EyeArcUsed` | 生物、方向（0 前、1 左、2 后、3 右、4 上、5 下，版本 222） | 本轮已有几只眼（射线与法术柄合计）朝那边用过 |
| `OpenWinter.Stalk` | 生物、第几只眼（0–9）、1＝改成法术柄、0＝改回射线 | 1＝好，2＝没有这只 |
| `OpenWinter.IsStalk` | 生物、第几只眼 | 1＝是法术柄，2＝不是 |
| `OpenWinter.StalkCount` | 生物 | 它有几只法术柄 |
| `OpenWinter.StalksOwed` | 生物 | 它还欠几只眼没改成法术柄（每个能施的法术环数一只） |
| `OpenWinter.StalkSang` | 生物 | 1＝本轮用法术柄唱过法术（不能咬、不能说话），2＝没有 |
| `OpenWinter.CentralEye` | 生物、1 睁、0 闭、−1 反过来 | 1 好、0 它的种族没有主眼、−1 主眼已献出、−2 本轮已开关过、−6 现在不能行动 |
| `OpenWinter.EyeOpen` | 生物 | 1＝反魔法锥开着，2＝没有 |
| `OpenWinter.HandStrength` | 生物 | 它奥法之手的力量（有 ForkArcaneHands 的职业等级合计），0＝没有 |
| `OpenWinter.TurnLevel` | 生物 | fork_turnlevel.2da 给它的驱散等级，0＝没有行 |
| `OpenWinter.RebirthBind` | 生物、锚物件的标签、天数骰子 | 1＝绑好、2＝绑了但旧规则开着（不会复活）、3＝玩家角色不行 |
| `OpenWinter.RevenantBind` | 生物、天数骰子、等级检定难度、复活地点的标签 | 同 RebirthBind；不靠物件，死后过天数就在地点（或尸体处）复活，先掷 1d20＋生命骰对难度（0＝不掷），没过就这么死了（需求 533c） |
| `OpenWinter.DeityAlignment` | 神祇名 | 神祇的阵营代码（LG…CE），表里没有则空串（需求 569，ow_inc：OW_GetDeityAlignment）|
| `OpenWinter.DeityDistance` | 生物, 神祇名 | 生物阵营与神祇阵营在九宫格上的步数（斜角不算一步），不认得的神祇 -1（需求 569，ow_inc：OW_GetDeityDistance）|
| `OpenWinter.RelicState` | 物品 | 圣物状态 0 关／1 仅基础／2 第一层／3 第二层（需求 568，ow_inc：OW_GetRelicState）|
| `OpenWinter.RelicOpen` | 物品, 层, 职业位置 | 开圣物连接，1 开了、0 拒绝（需求 568，ow_inc：OW_OpenRelicConnection）|
| `OpenWinter.RelicClose` | 物品 | 关连接并归还保留的位，1 有连接（需求 568，ow_inc：OW_CloseRelicConnection）|
| `OpenWinter.TemplateClassChoices` | 职业行号 | 模板职业可选的种类，`;` 隔开，没有则空串（需求 549，ow_inc：OW_GetTemplateClassChoices） |
| `OpenWinter.TemplateClassChoose` | 生物、职业行号、种类 | 1 选定，0 不是它的种类或已有该职业的级（需求 549，ow_inc：OW_ChooseTemplateClassKind） |
| `OpenWinter.ElementChoices` | 职业行号 | 教团与可偏爱元素，`label:air,earth;label:fire`，不是偏爱元素职业时空（需求 554，ow_inc：OW_GetElementChoices） |
| `OpenWinter.ElementChoose` | 生物、职业行号、教团、元素 | 1 选定，0 不是偏爱元素职业，-1 没有这教团，-2 教团不许这元素，-3 已选过（需求 554，ow_inc：OW_ChooseElement） |
| `OpenWinter.Infect` | 目标、疾病编号、来源、DC | 1 染上，0 没染上（免疫、豁免过了、已有病、没这个编号）（需求 557，ow_inc：OW_Infect） |
| `OpenWinter.TreatDisease` | 医者、病人 | 医疗检定总数，-1＝病人没病（需求 557，ow_inc：OW_TreatDisease） |
| `OpenWinter.Wound` | 目标、来源、每轮点数 | 1 开了伤口，0 不会流血（需求 557，ow_inc：OW_Wound） |
| `OpenWinter.WoundRate` | 目标 | 每轮因流血损失的点数（需求 557，ow_inc：OW_GetWoundRate） |
| `OpenWinter.StopWounds` | 目标 | 止住的伤口数（需求 557，ow_inc：OW_StopWounds） |
| `OpenWinter.DeedDone` | 玩家角色、事迹标签（`fork_deed`） | 记一笔事迹：1 记下，0 不是玩家或表里没有（需求 551，ow_inc：OW_DeedDone） |
| `OpenWinter.DeedHas` | 生物、事迹标签 | 1 做过（HoardValue 看身上现有的），0 没有（需求 551，ow_inc：OW_HasDeed） |
| `OpenWinter.LinkedCrystal` | 主人 | 主人还连着的灵晶（活着、同区域、在连结距离内），没有则 OBJECT_INVALID（需求 548，ow_inc：OW_GetLinkedCrystal） |
| `OpenWinter.JumpToCrystal` | 主人 | 1 主人传到了连着的灵晶处，0 没有连着的灵晶（需求 548，ow_inc：OW_JumpToCrystal） |
| `OpenWinter.RebirthHours` | 尸体 | 还有几小时复活（进位），0＝没在等 |
| `OpenWinter.RebirthCancel` | 尸体 | 1＝它在等、现在不等了，0＝没在等 |
| `OpenWinter.Project` | 本体、秒数、位面层 | 灵体，或 OBJECT_INVALID |
| `OpenWinter.Unproject` | 本体或灵体 | 1＝收回了，2＝没有灵体在外 |
| `OpenWinter.ProjectionSpirit` | 本体 | 它放出的灵体，没有＝OBJECT_INVALID |
| `OpenWinter.ProjectionBody` | 灵体 | 它的本体，不是灵体＝OBJECT_INVALID |
| `OpenWinter.HandsMayUse` | 生物、物品 | 1＝它的奥法之手拿得起、用得了这件物品，2＝不行 |
| `OpenWinter.AbsorbSpell` | 生物 | 治疗了多少生命；−1＝没有发光，−2＝没有整轮动作可用（见“吸收型法术抗力”） |
| `OpenWinter.ComponentCost` | 法术号、职业（−1＝不论）、1 问经验／0 问金币 | 这个职业施这个法术要付多少（ForkCompToXP 的职业不付金币、改付经验） |
| `OpenWinter.GraftByLabel` | fork_graft 的 Label | 行号，−1＝没有 |
| `OpenWinter.HasGraft` | 生物、移植体行号 | 1＝身上有，2＝没有 |
| `OpenWinter.GraftCount` | 生物 | 身上有几件移植体 |
| `OpenWinter.GraftAt` | 生物、第几件（0 起） | 行号，−1＝超出 |
| `OpenWinter.GraftInSlot` | 生物、部位（Slot 的字） | 那个部位上的移植体行号，−1＝空 |
| `OpenWinter.GraftFits` | 生物、移植体 | 1＝装得上；否则见“移植体”的代码 |
| `OpenWinter.GraftInstall` | 生物、移植体、1＝不管部位／上限／种族 | 1 或代码；立刻装上、不付任何代价 |
| `OpenWinter.GraftRemove` | 生物、移植体 | 1，−12＝身上没有；立刻拆掉 |
| `OpenWinter.GraftCost` | 制造者、接受者、移植体、问什么（0 金币、1 经验合计、2 其中专用经验池付的、3 工作的游戏小时） | 那个数 |
| `OpenWinter.GraftBegin` | 制造者、接受者、移植体、1＝只问不做 | 1 或代码；付钱付经验并开工 |
| `OpenWinter.GraftBeginRemoval` | 动手的人、接受者、移植体 | 1 或代码；坐一次 8 小时后拆下 |
| `OpenWinter.GraftWork` | 制造者 | 还剩几游戏小时的工；0＝没有工作或刚完成 |
| `OpenWinter.GraftJob` | 制造者 | 正在做的移植体行号，−1＝没有 |
| `OpenWinter.GraftSkip` | 制造者、1＝强制 | 1＝时间已快转并完工，2＝不行 |
| `OpenWinter.GraftCancel` | 制造者 | 1＝放弃了进行中的工作（已付的不退），2＝本来就没有 |
| `OpenWinter.GraftPool` | 制造者 | 专用经验池还剩多少 |
| `OpenWinter.GraftResume` | 制造者 | 1＝坐下开工（或本来就在做），否则代码 |
| `OpenWinter.GraftWorking` | 制造者 | 1＝正坐着做，2＝没有 |
| `OpenWinter.GraftSuits` | 生物、移植体 | 1＝这个身体合适，2＝不合适 |
| `OpenWinter.GraftWither` | 生物、移植体、几游戏小时（0＝取消） | 1，2＝身上没有；到时自己脱落 |
| `OpenWinter.GraftWitherLeft` | 生物、移植体 | 还剩几游戏小时脱落，0＝不会脱落 |
| `OpenWinter.GraftSpare` | 动手的人、移植体 | 拆下的备用移植体还能放几游戏小时，0＝没有 |
| `OpenWinter.GraftGiveSpare` | 生物、移植体、几游戏小时（0＝收回） | 无 |
| `OpenWinter.GraftMissingSpell` | 制造者、移植体 | 第一个没准备好的前置法术行号，−1＝都有 |
| `OpenWinter.GraftPanel` | 玩家的生物、身体（无效＝自己） | 1＝已叫客户端打开移植体面板；2 不是玩家。`ow_inc`：`OW_GraftPanel`（需求 234）。 |
| `OpenWinter.Place` | 生物、做什么（0 个数、1 以名字记下地点、2 删掉第几个、3 选第几个、4 问选了第几个）、第几个（0 起）、名字、地点 | 个数（或第几个）、该地点的名字、地点（区域已不在模块＝无效），再取 1；没有生物＝2（见“记住的地点”） |
| `OpenWinter.SpellDurationPercent` | 生物、法术号 | 整数：fork_magic 的 Kind DURATION 行替它施这个法术加的持续时间百分比（见“资料表”fork_magic） |
| `OpenWinter.SpellRange` | 生物、法术号、施法者等级（−1＝它最高的） | 浮点：它施这个法术的射程（米）（见“法术射程”） |
| `OpenWinter.Concentrate` | 生物、标签、法术号、法术环数（−1＝内在环数）、每轮脚本（""＝无）、结束后再留几轮 | 1＝开始专注维持（见“专注维持”），0＝经典规则或没有标签 |
| `OpenWinter.ConcentrationTag` | 生物 | 字符串：它正专注维持的法术标签，""＝没有 |
| `OpenWinter.ConcentrationSpell` | 生物 | 它正专注维持的法术号，−1＝没有 |
| `OpenWinter.EndConcentration` | 生物 | 1＝停止维持了，0＝本来就没有 |
| `OpenWinter.TakeOverConcentration` | 接手的生物、原来维持的生物 | 1＝接过来了（法术的效果不动），0＝原来的没在维持或接手的已死。接手者中途放开时，原来那个生物（活着、能行动、没在维持别的）过施法者等级检定 DC 15＋环级就接回，法术不结束（《费伦玩家指南》夺取专注；不看距离） |
| `OpenWinter.CastAs` | 施法者、法术号、目标物件（无效＝施向地点）、地点、施法者等级、职业（`CLASS_TYPE_INVALID`＝不算职业）、法术环数（−1＝不定）、豁免难度（0＝照常）、秒数（0＝照法术自己的） | 1＝照这个施法者等级跑了一次法术脚本，什么都不消耗（复制异能，接口 259）；0＝没有这个法术、施法者不在或目标地点不在任何区域 |
| `OpenWinter.TelepathyLink` | 生物甲、生物乙、秒数（0 以下＝断开两者的联结） | 1＝联结好（跨区域心灵传话，接口 258）；0＝同一个生物或缺一方 |
| `OpenWinter.MindLink` | 生物甲、生物乙、1＝链接／0＝解除 | 1＝做好（灵能心灵链接，可多方、无时限，存在两端变量里；需求 421 补）；0＝同一个生物或缺一方 |
| `OpenWinter.TelepathyPartner` | 生物 | 联结另一端的生物；无效＝没有联结、对方已死或已不在 |
| `OpenWinter.PsicrystalBond` | 灵晶、主人（无效＝解除） | 1＝结好（接口 257）；0＝灵晶与主人是同一个 |
| `OpenWinter.PsicrystalOf` | 灵晶或主人 | 主人的灵晶，或灵晶的主人；无效＝没有 |
| `OpenWinter.PsicrystalConcentrate` | 主人 | 1＝灵晶接手主人正专注维持的法术；0＝没有灵晶或没在维持 |
| `OpenWinter.ActNext` | 生物、1（0＝取消） | 1＝下一轮最先行动（预备触发，接口 256）；0＝不是生物 |
| `OpenWinter.TimeRewind` | 区域或区域里的物件 | 回到上一轮开始时的生物数（时间回溯，接口 256）；0＝这区域没有记录 |
| `OpenWinter.TimeSnapshot` | 区域或区域里的物件 | 1＝现在记一次（引擎本来每轮自己记）；0＝不在区域 |
| `OpenWinter.RemoveTaggedEffects` | 物件、标签、施加者（无效＝不限） | 移除了几个效果（连同链接的）。两套规则都有 |
| `OpenWinter.SpellComponent` | 法术号、要什么（1 昂贵材料成分的金额、2 经验成分） | 金额或经验，0＝没有（读 fork_spellcomp） |
| `OpenWinter.Interfere` | 物件、标签、半径（尺，0＝拿掉；标签 "" 且 0＝全拿掉）、干扰什么（1 施法、2 表演、3 两者）、对谁（0 其他所有生物、1 它的敌人、2 邪恶生物）、被干扰者掷的技能、难度、加不加法术环数、拥有者对抗掷的技能（−1＝无）、只干扰听得见的 | 1＝好了，0＝不行（见“施法干扰”） |
| `OpenWinter.InterferenceCheck` | 生物、种类（1 施法、2 表演）、法术号、法术环数 | 1＝被附近的光环干扰（失败），0＝没事。表演脚本自己问 |
| `OpenWinter.Ward` | 拥有者、标签、半径（尺，0＝拿掉；标签 "" 且 0＝全拿掉）、种族（−1 任何）、生命骰少于几（0 不限）、阵营（0 任何、1 邪恶、2 非善良、3 善良、4 非邪恶；需求 441：5 混沌、6 守序、7 非混沌、8 非守序）、只挡召唤生物、脚本 | 1＝好了（见“不能自愿进入的范围”） |
| `OpenWinter.WardTypes` | 拥有者、范围标签、生物类型（`;` 隔开的类型名，或 `Living`；空＝不限） | 1＝设好了，0＝拥有者没有那个范围。ow_inc 的 `OW_WardTypes`（需求 524，见“不能自愿进入的范围”，调用在 `OW_Ward` 之后） |
| `OpenWinter.WardBars` | 拥有者、标签、生物 | 1＝这个范围挡它 |
| `OpenWinter.SensedDirection` | 生物 | 它最后感知到的法术或跳跃在哪个方向（东、西北……；这＝就在身上） |
| `OpenWinter.MarkCondition` | 效果、状态名、难度、豁免种类 | 1，然后是标好的效果（每个连结的效果都标上这个状态；见“着迷与不适”）。ow_inc 的 `OW_EffectSickened`、`OW_EffectFascinated` 用它 |
| `OpenWinter.MarkBonusType` | 效果、类型名（enhancement、insight、morale、luck、resistance、competence、sacred、profane、deflection、natural、size、armor、shield、racial、alchemical、inherent、dodge、circumstance、untyped） | 1，然后是标好的效果（每个连结的效果都标上这个类型）；0 不是书里的类型（效果不动）。见“同类加值不叠加”。ow_inc 的 OW_EffectBonusType 用它 |
| `OpenWinter.HasCondition` | 生物、状态名 | 1＝有，2＝没有 |
| `OpenWinter.EndCondition` | 生物、状态名、谁解除的 | 1＝有拿掉，2＝本来没有。盟友用标准动作把着迷的人摇醒就用这个 |
| `OpenWinter.ShapeAreaOfEffect` | 效果、形状（1 圆、2 长方形、3 一组方格）、尺寸、宽、方格 | 1，然后是标好尺寸的效果；2＝尺寸不对（见“自订大小的区域效果”）。ow_inc 的 `OW_ShapeAreaOfEffect` |
| `OpenWinter.HideAreaOfEffect` | 效果、搜索难度 | 1，然后是标好的效果；2＝难度不对（见“隐藏的区域效果”）。ow_inc 的 `OW_HideAreaOfEffect` |
| `OpenWinter.AreaOfEffectKnown` | 区域效果物件、生物 | 1＝它那一方知道这个区域（没隐藏的也是 1），2＝不知道 |
| `OpenWinter.RevealAreaOfEffect` | 区域效果物件、生物 | 1＝本来不知道，现在它、它的玩家与玩家的随从都知道了，玩家看得到；2＝本来就知道 |
| `OpenWinter.ShieldAreaOfEffect` | 效果、共用吸收量 | 1，然后是标好的效果；2＝吸收量不对（见“共用吸收罩”）。ow_inc 的 `OW_ShieldAreaOfEffect` |
| `OpenWinter.LivingSpellReady` | 施法者 | 1；2＝经典规则。它下一个范围／效果法术变成活化咒语（见「模版的戒备」）。ow_inc 的 `OW_LivingSpellReady` |
| `OpenWinter.Engulf` | 活化咒语, 目标或 OBJECT_INVALID（`OW_Engulf`） | 需求 731-8：包卷。回过豁免失败的人数；-1 做不了（不是活化咒语、没有标准动作、够不着） |
| `OpenWinter.AbilityDcModifier` | 生物、属性（0–5） | 它的能力豁免 DC 用的调整值（梦育生物可用智力代替感知／魅力）。ow_inc 的 `OW_AbilityDcModifier` |
| `OpenWinter.TruthAreaOfEffect` | 效果、豁免难度、哪种豁免（1 强韧 2 反射 3 意志）、豁免类型 | 1，然后是标好的效果；2＝难度或豁免不对（见“不能说谎与诚实之域”，需求 260）。ow_inc 的 `OW_TruthAreaOfEffect` |
| `OpenWinter.TruthZoneResistance` | 效果（已用 TruthAreaOfEffect 标好）、施法者等级、法术／异能行号（−1＝法术抗力） | 1，然后是标好的效果；2＝施法者等级不是正数。每个进到区域的生物先对施法者等级掷一次法术抗力（异能给行号就用异能抗力），抗住的不被困住、不掷豁免（需求 260 追加五，ApiLevel 206；ow_inc `OW_TruthZoneResistance`） |
| `OpenWinter.TruthZoneHolds` | 区域效果、生物 | 1＝它在里面、豁免失败、不能说谎；2＝豁免过了、不在里面、或不是诚实之域。ow_inc 的 `OW_TruthZoneHolds` |
| `OpenWinter.LightAreaOfEffect` | 效果、亮度百分比（0–300） | 1，然后是标好的效果；2＝百分比不对（见“区域亮度”，需求 262）。ow_inc 的 `OW_LightAreaOfEffect` |
| `OpenWinter.AreaLight` | 区域效果、亮度百分比（0–300，−1＝取消） | 1；2＝不是区域效果或百分比不对。改已经放出来的区域的亮度。ow_inc 的 `OW_AreaLight` |
| `OpenWinter.LightAt` | 区域、x、y、z | 那一点的亮度百分比，没有区域改它就是 100。ow_inc 的 `OW_LightAt` |
| `OpenWinter.SeenAs` | 观看者、东西（生物／可放置物／门）、外观行号（−1＝原样）、名字（空＝原样）、大小百分比（0＝原样，生物 50–150）、开关（1 开 0 关 −1 原样，门与可放置物） | 1；2＝东西不对或数值不对（见“只对一个观看者换外观”，需求 263）。四项都原样＝清掉。ow_inc 的 `OW_SetAppearanceFor` |
| `OpenWinter.SeenAsClear` | 观看者、东西（无效＝全部） | 清掉了几个。ow_inc 的 `OW_SeenAsClear` |
| `OpenWinter.SeenAsWhat` | 观看者、东西、要哪一项（0 外观 1 大小百分比 2 开关） | 那一项的值；−1（大小是 0）＝原样。ow_inc 的 `OW_SeenAsWhat` |
| `OpenWinter.SenseAs` | 观看者、东西、感官（1 听 2 嗅 3 触）、文字（空＝取消） | 1，2＝感官不对、对象不是生物／可放置物／门、或是观看者自己。伪造感觉的其他感官（需求 263 追加五，ApiLevel 206）：引擎本身没有声音、气味、触感要改，只存下来给脚本问；不存档。ow_inc 的 `OW_SenseAs` |
| `OpenWinter.SenseAsWhat` | 观看者、东西、感官 | 它以为这东西听起来／闻起来／摸起来的样子（文字），空＝如实。`OW_SeenAsClear` 一并清掉。ow_inc 的 `OW_SenseAsWhat` |
| `OpenWinter.SeenAsName` | 观看者、东西 | 它以为的名字，空＝原名。ow_inc 的 `OW_SeenAsName` |
| `OpenWinter.TurnInEncounter` | 物件 | OW_YES＝在进行中的回合制战斗里（生物、那个区域、模块，无效物件＝有没有任何一场），OW_NO。ow_inc 的 `OW_TurnInEncounter`（需求 11） |
| `OpenWinter.TurnCurrent` | 无 | 轮到的生物，没有战斗时无效物件。ow_inc 的 `OW_TurnCurrent` |
| `OpenWinter.TurnRound` | 无 | 第几轮：0 突袭轮、1 起是正常轮、-1 没有战斗。ow_inc 的 `OW_TurnRound`、`OW_TurnIsSurprise` |
| `OpenWinter.TurnSecondsLeft` | 无 | 这个回合还能行动几秒（浮点）。ow_inc 的 `OW_TurnSecondsLeft` |
| `OpenWinter.TurnCheck` | 生物、种类、花费（0＝照种类）、尺数 | 0＝现在可以，其他是原因编号，-1 参数错。ow_inc 的 `OW_TurnCheck` |
| `OpenWinter.TurnActionsLeft` | 生物 | 还剩哪些动作的位：1 标准、2 移动、4 整轮、8 迅捷、16 直觉、32 5 尺快步。ow_inc 的 `OW_TurnActionsLeft` |
| `OpenWinter.TurnFeetLeft` | 生物 | 这个回合还能走几尺（浮点）。ow_inc 的 `OW_TurnFeetLeft` |
| `OpenWinter.TurnEnd` | 生物 | 结束它的回合：OW_YES，不是它的回合 OW_NO。ow_inc 的 `OW_TurnEnd` |
| `OpenWinter.TurnEncounterEnd` | 无 | 结束进行中的回合制战斗、回到即时：OW_YES，没有战斗 OW_NO。ow_inc 的 `OW_TurnEncounterEnd` |
| `OpenWinter.AreaOfEffectAbsorbLeft` | 区域效果物件 | 共用吸收量还剩多少（0＝用完或不是吸收罩）。ow_inc 的 `OW_AreaOfEffectAbsorbLeft` |
| `OpenWinter.CanSpeakWith` | 说话者、对象 | 1＝能交谈（任一方的 OW_SPEAK_KIND 合对方，或一方是另一方的随从），2＝不能。ow_inc 的 `OW_CanSpeakWith`（见“魔宠的联结”） |
| `OpenWinter.AbilityDcBonus` | 生物、特殊能力名 | fork_abilityfocus 的专长与 OW_ABILITY_DC_能力名 加在该能力豁免 DC 上的值。ow_inc 的 `OW_AbilityDcBonus`（见“底栖魔鱼”） |
| `OpenWinter.AbolethSlime` | 目标、来源、DC、快速 | 1＝染上变形黏液，0＝豁免成功，-1＝无效（经典规则、已染上）。ow_inc 的 `OW_AbolethSlime` |
| `OpenWinter.CureAbolethSlime` | 生物、完全 | 1＝治好，2＝没治好。ow_inc 的 `OW_CureAbolethSlime` |
| `OpenWinter.AbolethSlimeStage` | 生物 | 0＝没有，1＝转变中，2＝已转变。ow_inc 的 `OW_AbolethSlimeStage` |
| `OpenWinter.CraftCostPercent` | 生物、制造种类 | 制造该种类要付平常金币与经验的百分之几（100＝照常）。ow_inc 的 `OW_CraftCostPercent` |
| `OpenWinter.AbolethGlyphCost` | 制造者、施法者等级、法术环级、要经验 | 制造底栖魔鱼符印的金币（基价一半）或经验（基价 1/25），乘上制造者的百分比。ow_inc 的 `OW_AbolethGlyphCost` |
| `OpenWinter.AuraAreaOfEffect` | 生物、fork_aura 列号 | 这一列的常驻灵光现在挂在它身上的区域效果物件；没有＝无效物件。ow_inc 的 `OW_AuraAreaOfEffect`（见“常驻灵光”） |
| `OpenWinter.AuraFeet` | 生物、fork_aura 列号 | 这一列灵光的半径（尺）：生物的 OW_AURA_FEET_列号，没有就是表上的。ow_inc 的 `OW_AuraFeet` |
| `OpenWinter.TrueSightFeet` | 生物 | 限距离真知的尺数（局部变量与 OW_TRUESIGHT_尺数 标记的效果取最大；0＝没有）。ow_inc 的 `OW_TrueSightFeet` |
| `OpenWinter.SeesTrueForm` | 观看者、目标 | 1＝看得到真身（有真知效果，或限距离真知够得到目标；能识破伪装技能的伪装），2＝看不到。ow_inc 的 `OW_SeesTrueForm` |
| `OpenWinter.AreaOfEffectBetween` | 区域、起点、终点、标签开头（空＝全部）、第几个（从 0 起） | 两点连成的直线（平面）穿过或碰到的区域效果物件，离起点近的先；没有那么多＝无效物件。ow_inc 的 `OW_AreaOfEffectBetween` |
| `OpenWinter.KensaiOathBroken` | 生物 | 1＝剑圣破誓、等着赎罪，2＝没有。ow_inc 的 `OW_KensaiOathBroken`（见“剑圣破誓与赎罪”） |
| `OpenWinter.KensaiBreakOath` | 生物 | 1＝让它破誓（违背服务誓言等，由脚本判定），2＝没做（经典规则或已经破誓）。ow_inc 的 `OW_KensaiBreakOath` |
| `OpenWinter.KensaiAtone` | 生物 | 1＝像赎罪术一样解除破誓，2＝本来就没破誓。ow_inc 的 `OW_KensaiAtone` |
| `OpenWinter.SteadfastSight` | 生物 | 1＝视觉对幻影与幻觉免疫（坚定感知），2＝没有。ow_inc 的 `OW_SteadfastSight`（见“灵能生物的负向等级、能量爪、坚定感知、抑能力场”） |
| `OpenWinter.PsionicPowerLost` | 生物、异能的 spells.2da 列号 | 1＝负向等级暂时拿走了这个异能，2＝没有。ow_inc 的 `OW_PsionicPowerLost` |
| `OpenWinter.ViewFrom` | 生物、观看的生物（无效物件＝看地点）、地点、秒数（0＝直到结束） | 感应器；开不了＝无效物件。ow_inc 的 `OW_ViewFrom`（见“远程观看与认识的生物”） |
| `OpenWinter.ViewManifest` | 身体或它的感应器、专注 DC（不含异能等级）、灵能点倍数 | 1＝这次观看可以透过感应器显能一次，2＝没在看或已用过。ow_inc 的 OW_ViewManifest（见“远程观看与认识的生物”） |
| `OpenWinter.ViewEnd` | 身体或它的感应器 | 1＝结束了一次观看，2＝没在看。ow_inc 的 `OW_ViewEnd` |
| `OpenWinter.ViewBody` | 感应器 | 它的身体；别的物件＝无效物件。ow_inc 的 `OW_ViewBody` |
| `OpenWinter.ViewSensor` | 身体 | 正在用的感应器；没有＝无效物件。ow_inc 的 `OW_ViewSensor` |
| `OpenWinter.NotifyScry` | 窥视者、被看的物件或无效物件、地点、法术号或 -1 | 1＝有脚本跳过事件挡下了。ow_inc 的 `OW_NotifyScry`（见“远程观看与认识的生物”） |
| `OpenWinter.ViewSensorSet` | 身体或感应器、察觉 DC、法术号、施法者等级、生命值 | 1＝设好了，2＝没在看。ow_inc 的 `OW_ViewSensorSet` |
| `OpenWinter.ViewSensorSpot` | 身体或感应器、静止时的躲藏加值、移动时的躲藏加值 | 1＝设好了，2＝没在看。ow_inc 的 `OW_ViewSensorSpot`（需求 520；跟 `OW_ViewSensorSet` 的智力检定二选一，后呼叫的算） |
| `OpenWinter.ViewSightOnly` | 身体或感应器、1＝只有视觉与听觉／0＝感应器有的感官都算 | 1＝设好了，2＝没在看。ow_inc 的 `OW_ViewSightOnly`（需求 517，遥视后呼叫） |
| `OpenWinter.ItemLinkSet` | 物品、生物、关联种类（0 解除） | 1＝做了，2＝不行。ow_inc 的 `OW_ItemLinkSet`（见“物品与生物的关联”） |
| `OpenWinter.ItemLinkCreature` | 物品 | 关联的生物；没有或不在模组里＝无效物件。ow_inc 的 `OW_ItemLinkCreature` |
| `OpenWinter.ItemLinkKind` | 物品或持有的生物、生物 | 关联种类（生物取身上最亲近的一件），0＝无关。ow_inc 的 `OW_ItemLinkKind` |
| `OpenWinter.WindEffect` | 生物、风力（0–6） | 强韧 DC，再取结果（0 无、1 受阻、2 吹倒、3 吹走）。ow_inc 的 `OW_WindEffect`（见“风对生物”） |
| `OpenWinter.MarkRangedWind` | 效果、攻击减值（-1＝射不出去，0＝取消） | 效果改成带远程风力，再取 1。ow_inc 的 `OW_EffectRangedWind`（见“只影响远程的风”） |
| `OpenWinter.KnownCreature` | 生物、做什么（0 个数、1 记下生物、2 删掉第几个、3 选第几个、4 问选了第几个）、第几个（0 起）、要记的生物 | 个数（或第几个）、那项的名字、它在模块里对应的生物（没有＝无效物件），再取 1；没有生物＝2。ow_inc 的 `OW_KnownCreatureCount` `OW_KnownCreatureAdd` `OW_KnownCreatureRemove` `OW_KnownCreaturePick` `OW_KnownCreaturePicked` `OW_KnownCreatureName` `OW_KnownCreatureObject` |
| `OpenWinter.QueueCastTarget` | 施法者、目标（无效物件＝清掉） | 无。给它下一次施法多指定一个目标（见“多目标施法”） |
| `OpenWinter.CastTargetCount` | 施法号 | 施法者在第一个目标之外挑了几个；−1＝没给清单（照旧由脚本挑） |
| `OpenWinter.CastTarget` | 施法号、第几个（从 0 起）、彼此距离上限（尺，0＝不限） | 这一道射线或次要目标打谁：挑的那个；清单不够、那个不在或死了、离第一个目标超过上限＝第一个目标；没给清单＝无效物件 |
| `OpenWinter.NextSpellDamage` | 生物、数值（0＝清掉）、轮数（0＝用掉为止） | 无。它下一个造成伤害的法术，对每个目标多这么多伤害（见“下个法术加伤”） |
| `OpenWinter.DetectAlignment` | 看的人、目标、轴（0 守序／混乱，1 善良／邪恶） | 侦测阵营看到的 ALIGNMENT_*（面具等，见“侦测看到的阵营与狡诈魔法”）；不是生物＝−1 |
| `OpenWinter.CanDivine` | 预言的施法者、目标、施法者等级（0＝他正施的法术）、法术的施法者（无效对象＝看目标本身） | 1 预言有效，0 被挡 |
| `OpenWinter.DivinationWard` | 物件（生物、物品、门、置放物或区域）、秒数（大于 0 那么久，小于 0 直到收回，0 收回） | 防占卜（需求 432，只 PnP；PHB 防心灵术、隔绝术、私人圣所）：被防的东西身上有那一类（预言系）法术一律失败，不掷施法者等级检定（防侦测要掷）；预言的有效与否问 CanDivine 也回 0；侦测隐形、真视不显示被防的生物。站在被防区域里的东西同样算被防；它自己施的预言不受影响。1 成功，0 没有这个物件，−5 经典规则。ow_inc 的 `OW_SetDivinationWard` |
| `OpenWinter.DivinationWarded` | 物件 | 1＝被防（它自己有防，或所在区域有防），0＝没有。经典规则回 0。ow_inc 的 `OW_IsDivinationWarded` |
| `OpenWinter.IsArtifact` | 物品 | 需求 441：物品是不是神器（1／0）：物品整数 OW_ARTIFACT 不是 0，或 baseitems.2da 该行选填列 Artifact 不是 0。梅尔法师的失效术用它放过神器 |
| `OpenWinter.InAntimagic` | 物件 | 需求 441：物件是不是站在魔法失效的地方（1／0，反魔法场，同 NullField）；物品算它躺着的地方或携带者站的地方 |
| `OpenWinter.CastShiftClass` | 生物 | 神圣转变的龙，施法者等级现在加到哪个职业（classes.2da 行），没有转变或没有神术职业＝−1（需求 445）。ow_inc 的 `OW_GetCastShiftClass` |
| `OpenWinter.ChooseCastShiftClass` | 生物、职业行（−1＝回到第一个） | 选神圣转变加到哪个神术职业；1 完成，0 生物没有这个神术职业。ow_inc 的 `OW_ChooseCastShiftClass` |
| `OpenWinter.LegendLocHas` | 生物、地点 Id | 生物现在是否持有传奇地点的奖励（得到了、没到期）：1 是，0 否（需求 439；脚本自己套用态度、领导力之类用）。ow_inc 的 `OW_LegendLocHas` |
| `OpenWinter.LegendLoc` | 生物、地点 Id（fork_legendloc 的 Id） | 模组脚本宣告生物做完了 Method＝script 的传奇地点（需求 439，只 PnP）：引擎照常查条件，给奖励，或叫玩家选专长。1 完成或待玩家选，0 没有这个生物或不是 script 地点，−1 条件不符，−5 经典规则。ow_inc 的 `OW_LegendLocComplete` |
| `OpenWinter.StripItemMagic` | 物品 | 梅尔法师的失效术（需求 432，两套规则）：永久去掉物品上所有物品属性（临时的也去），基础物品与外观留着，成了普通物品；回传去掉了几个。豁免、神器例外、反魔法区由法术脚本自己处理。ow_inc 的 `OW_StripItemMagic` |
| `OpenWinter.WildEmpathy` | 用的人、目标、是否赶时间（TRUE＝整轮动作，−10） | 3.5 野性共鸣：成功后目标的态度（1 敌对～5 乐于帮忙）；0 不能对它用（或经典规则），−1 今天已对它试过（见“野性共鸣与跟动植物说话”） |
| `OpenWinter.NatureTalk` | 说话的人、动物或植物、问题（1 附近的生物，2 危险，3 水，4 陷阱，5 最近有谁经过这里） | 它的回答（简体中文）；不能说话＝空字串 |
| `OpenWinter.StartSong` | 歌者、歌（fork_song 列） | 1 开始；0 没这首歌；−1 没有次数；−2 不会唱（专长、歌唱等级、表演级数）；−3 被沉默；−4 耳聋失败（次数已花）；−5 已在唱（见“吟唱”） |
| `OpenWinter.StopSong` | 歌者、歌（−1＝全部） | 1 停了，0 没在唱 |
| `OpenWinter.SongRefrain` | 歌者、歌 | 副歌：迅捷动作＋再花一次；结果同 StartSong |
| `OpenWinter.SongList` | 歌者 | 正在唱的歌，旧的在前，“列,列”；没有＝空字串 |
| `OpenWinter.SongHears` | 歌者、听的人、歌 | 1 听得到（范围内、同区域、两边都没被沉默、听的人不聋） |
| `OpenWinter.WildShapeSizeAdjust` | 生物 | 整数：它的变体给野性变身体型限制加几级体型（`fork_variant` 的 WildSize 加总；−1＝小一级；没变体 0；经典 0）。引擎本身没有野性变身体型限制，由变身脚本问（需求 453，ApiLevel 206） |
| `OpenWinter.SpontaneousCureLimit` | 生物 | 整数：它的变体禁止把这一环以上法术换成治疗（`fork_variant` 的 SpontCureLevel 取最低；0＝无）；引擎没有自发治疗，由施法脚本问（需求 453，ApiLevel 206） |
| `OpenWinter.PowersCheck` | 生物、百分比 | 1 力量检定失败、0 通过（或经典规则、百分比 0）；好／中立的鸦阁牧师（`fork_turnkind` Retry 的行，见需求 407）失败机率加倍（上限 100）；结果记在 OW_POWERS_CHECKS／OW_POWERS_FAILS（需求 407，ApiLevel 206） |
| `OpenWinter.PowersChance` | 生物、百分比 | 同上但不掷骰，回失败机率（百分比，PnP；经典回 0） |
| `OpenWinter.SongUses` | 歌者、次数池（空＝BARDIC） | 今天剩几次 |
| `OpenWinter.SongLevel` | 歌者、次数池（空＝BARDIC） | 歌唱等级（池里各职业等级相加） |
| `OpenWinter.SpellRite` | 施法者、法术号 | 0 能施放，1 不是这个法术要的天界生物，2 破了节制（读 fork_component，只有 PnP） |
| `OpenWinter.CountsAsCelestial` | 生物、种类（ARCHON、CELESTIAL、ELADRIN、GUARDINAL） | 1＝施法成分上算这种天界生物 |
| `OpenWinter.CombatManeuver` | 动作、攻击者、目标、加值、选项 | 0 旧引擎或经典规则（照旧走 PRC 老函式；选项 force 的卸除两种规则都做，不回 0），1 成功，2 失败，−1 没有这个动作，−2 不是生物，−3 现在做不了，−4 没有这个选项（见下） |
| `OpenWinter.PanelNotify` | 生物、面板名、JSON 文字 | 给该玩家的客户端送 panel-reply 通知（见下「面板桥」） |
| `OpenWinter.MoonPhase` | （无） | 月相 0～7（0 新月、1 娥眉月渐盈、2 上弦、3 盈凸、4 满月、5 亏凸、6 下弦、7 残月），按战役游戏日算（见下「月相」） |
| `OpenWinter.FullMoon` | （无） | 今天是满月日回 1，否则 0 |
| `OpenWinter.FullMoonNight` | （无） | 现在是满月夜（满月日黄昏后到次日黎明）回 1，否则 0 |
| `OpenWinter.GrappleState` | 生物 | 0 擒抱不归引擎管（经典规则、`OW_PRC_MANEUVERS`、`fork_maneuver` 没有 Grapple 列），1 没在擒抱，2 擒抱中，3 压制着别人，4 被压制；被力场擒抱住的生物两种规则下都照实回 2 或 4 |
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
| `OpenWinter.Extract` | 抓的生物、被抓的生物 | 夺心魔的触手试一次（见下「夺脑」）：0 不能、1 又攀上一根、2 检定输了、3 脑被抽出来目标死了、4 赢了但没效果（免疫）、5 被事件挡下 |
| `OpenWinter.BraceAgainstCharge` | 生物 | 把主手武器准备好对抗冲锋（标准动作，见下「准备对抗冲锋、复合弓、矛可掷」）：1 准备好了、0 经典规则、−1 没有可以这样用的武器、−2 现在不能行动 |
| `OpenWinter.BodyMadeOf` | 生物、材质（; 分开，Wood＝任何木材） | 它的身体（生物字串 `OW_BODY_MATERIAL`）是不是其中一种材质做的：1 是、0 不是或没设 |
| `OpenWinter.BladeOut` | 生物、配件标签 | 拔出藏刃（移动动作，见下「藏刃」）：1 拔出了、0 没用（经典规则或没表）、−1 没有这种藏刃、−2 没带着那件配件、−3 已经有一把在外面 |
| `OpenWinter.BladeAway` | 生物 | 收起藏刃（移动动作）：1 收了、−4 本来就没有 |
| `OpenWinter.ExtractCount` | 抓的生物 | 它现在有几根触手攀在被抓者头上，没有回 0 |
| `OpenWinter.Fling` | 抓的生物、被抓的生物、要抛向的目标（OBJECT_INVALID＝正对面抛开） | 攫取的抛掷（见下「攫取」）：1 抛了、0 旧擒抱、−1 没有这样抓着、−2 被事件挡下 |
| `OpenWinter.Encase` | 生物、硬度、壳的生命值、秒数（0＝直到打破） | 把生物包进壳里（见下「包进壳里」），1 成功，0 不能 |
| `OpenWinter.EncaseBreak` | 生物 | 把壳打开，1 成功，0 本来就没壳 |
| `OpenWinter.EncaseFlags` | 生物、旗标（1 伸进灵界、2 不透光，相加） | 设壳的附加性质（见下「包进壳里」），1 成功，0 没有壳 |
| `OpenWinter.EffectSpellResistanceAgainst` | 数值、描述子位元 | 只对带这些描述子的法术与异能算的法术抗力效果，再取 1。ow_inc 的 OW_EffectSpellResistanceAgainst（见“失效场”后的“条件抗力与解除检定”） |
| `OpenWinter.GrappleAction` | 抓的人、fork_grappleaction 的 Label | 对正抓着的人做一个特殊擒抱动作（先找压制住的那个）：1 做了，2 事件订阅者拦下，0 用的是旧引擎擒抱；负数做不到：−1 没有这列，−2 没在擒抱，−3 缺专长，−4 要先压制，−5 附着的肢体不够 |
| `OpenWinter.SpecialAttack` | 使用者、fork_specialatk 的 Label、半圆朝向的物件（可空） | 区域特殊攻击（编号 403，PnP）：龙的碾压、扫尾。回受影响的生物数（0 以上），负数＝拒绝：-1 没这个 Label，-2 这个生物不能用，-3 体型不够，-4 经典规则，-5 死了或不能动作。标准动作。说明见「龙的碾压、扫尾」 |
| `OpenWinter.Breath` | 使用者、fork_breath 的 Label、喷吐朝向的物件（可空；空＝朝使用者面对的方向）、DAMAGE_TYPE 位（0＝生物整数 OW_BREATH_TYPE，再不然取该列 DamageTypes 的第一个） | 随生命骰成长的喷吐（编号 426，PnP；龙裔「龙之相·心」）。回线内（锥内）的生物数（0 以上），负数＝拒绝：-1 没这个 Label，-2 这个生物不能用，-3 经典规则，-4 死了或不能动作，-5 还在冷却，-6 擒抱中专注检定没过，-7 这个种类不在该列的 DamageTypes，-8 生命骰不够（MinHD）。表里写了 Feat（和 Sub）的专长一使用，引擎就照那一列喷。说明见「随生命骰成长的喷吐」。ow_inc：OW_Breath |
| `OpenWinter.AbsorbBody` | 魔像（生物整数 OW_ABSORB_FLESH＝1）、尸体（生物）、fork_absorb 的 Part、是否换成这部分的新能力（1＝换，0＝保留原有）、选填 sLose（先放弃哪些技能，需求 127） | 死尸魔像吸收肉体（编号 469 第 3 项，PnP）。从尸体取同一部分：fork_absorb 那一列 Skills 里的技能，魔像的等级升到尸体原来的等级，但不超过魔像生命骰＋3，所需点数从魔像其他技能（等级最高的先扣）转来，总数不增加；Feat 列的能力在尸体符合 NeedClass／NeedFeat／NeedRace（空＝不限）时给魔像（同时只一项，换新就收回旧的）；治疗 2d8＋5；尸体被销毁（玩家角色只标记 OW_ABSORBED）。回 1 完成，-1 表里没这个 Part，-2 不是能吸收的尸体（亡灵、构装、自己、已吸收过），-3 经典规则，-4 魔像死了，-5 魔像没有 OW_ABSORB_FLESH。ow_inc：OW_AbsorbBody |
| `OpenWinter.GrappleBreath` | 生物、专注 DC（0＝20） | 擒抱中还能不能吐息或用类法术、超自然能力（编号 403）：1 可以（没在擒抱，或擒抱的列带 KeepBreath 且专注检定过了），0 不行。每次叫都由引擎掷一次专注 |
| `OpenWinter.ForceGrapple` | 施力者、目标、擒抱加值（整个修正值）、选项（sure、pin、check，分号隔开） | 远距力场擒抱（编号 316）：1 成了，2 检定输了，−2 不是生物，−3 现在做不了，−4 没有这个选项（见下「远距力场擒抱」）。ow_inc：OW_ForceGrapple |
| `OpenWinter.ForceRelease` | 施力者（OBJECT_INVALID＝不管是谁）、被擒抱的生物 | 放开力场擒抱：1 放开了，0 本来没有。ow_inc：OW_ForceRelease |
| `OpenWinter.WindAt` | 对象 | 它所在处的风速（英里／时，无风 0；区域、触发器、模块的风都算，需求 766）。ow_inc：OW_WindAt |
| `OpenWinter.PullStuck` | 对象（生物） | 对 3 米内粘住它的东西做一次力量检定：1 脱开、0 没脱开、-1 没有（需求 780）。ow_inc：OW_PullStuck |
| `OpenWinter.RelicArm` | 对象（持用者） | 给手上的圣物武器备毒，回传今天还剩几次（-1＝没备成，需求 598）。ow_inc：OW_RelicArm |
| `OpenWinter.SpendAction` | 生物、动作种类（ow_inc 的 OW_ACTION_*：1 标准、2 移动、3 迅捷、4 直觉、5 自由、6 整轮） | 让生物花掉一个动作（编号 299）：1 花了，0 现在没有（讯息告诉玩家原因）。ow_inc：OW_SpendAction。移动动作给 OW_ACTION_MOVE（编号 311，远距之手这类）。只在战斗中、PnP 规则且玩家开着 PnP 动作经济时才会不够，其余总是回 1 |
| `OpenWinter.MayBeMoved` | 目标、搬动者、1＝念力、检定加值 | 能不能把目标搬动（编号 295，见「钉在原地」）：1 可以。目标不是生物回 1。ow_inc：OW_MayBeMoved(目标, 搬动者, 念力, 加值) |
| `OpenWinter.SuppressItem` | 物品、秒数 | 压制物品的所有属性这么久（0＝马上恢复），1 成功，0 不是物品 |
| `OpenWinter.Volley` | 射手、目标 1–4、箭数、1＝分开掷骰 | 多重射击（只在 PnP）：回命中的箭数；0 经典规则，−1 手上不是射击武器，−2 目标超过 30 尺，−3 没目标 |
| `OpenWinter.MoveAttack` | 攻击者、目标、先去的位置、之后去的位置（区域无效＝略过那段） | 跳跃攻击／游走射击（只在 PnP）：排进一个整轮动作，1 已排入，0 经典规则，−1 没目标，−2 不能攻击 |
| `OpenWinter.FlybyAttack` | 攻击者、目标、先去的位置、之后去的位置（区域无效＝略过那段） | 空袭（需求 427，只在 PnP）：飞行中、有空袭的生物，移动中任一点出一次攻击，距离按飞行速度；被打的那个离开触及仍能借机。1 已排入，0 经典规则，−1 没目标，−2 不能攻击，−3 没在飞，−4 没有空袭 |
| `OpenWinter.ThrowMelee` | 投掷者、目标 | 把主手的近战武器丢出去（只在 PnP）：1 命中，2 没中，0 经典规则，−1 手上不是近战武器，−2 超过 50 尺，−3 没目标 |
| `OpenWinter.DanceStart` | 持武器者、武器 | 放出跳舞武器（DMG p.225，只在 PnP；物品整数 OW_DANCING＝轮数，书上 4）：武器离手落在脚边，每轮自己打一次（用持武器者的攻击加值，打他正在打的敌人，30 尺内），持武器者可自由行动；时间到飞回主手（手满就进背包）。1 开始，0 经典规则，−1 不是跳舞武器，−2 不在手上，−3 已在跳舞 |
| `OpenWinter.GrapplePartner` | 生物、序号（从 0） | 跟它擒抱的生物；压制它的或被它压制的排第一；超过个数回 OBJECT_INVALID |
| `OpenWinter.NearestTree` | 位置、最远距离（米）、第几棵（1＝最近） | 树（`fork_trees` 列出外观的可放置物），没有＝OBJECT_INVALID。只认可放置物，图块集自带的树不算 |
| `OpenWinter.TreesWithin` | 位置、半径（米） | 状态，再取棵数 |
| `OpenWinter.SkillBonusFor` | 生物、技能、物品 | 状态，再取种族对“关于这件物品”的检定另加的值（`fork_race_skill` 有 Material 的行；`GetSkillRank` 不含）。PnP |
| `OpenWinter.LanguageKnown` | 生物、`fork_language` 行号 | 状态，再取 1＝这是它会说的语言（行号可超过 30；不算巧言术）。经典规则一律 1。ow_inc 的 `OW_LanguageKnown` |
| `OpenWinter.LanguageLearn` | 生物、`fork_language` 行号 | 状态，再取 1＝刚学会、0＝本来就会。写进生物自己的 `ZH_LANG` 系列局部整数。ow_inc 的 `OW_LanguageLearn` |
| `OpenWinter.LanguagePenalty` | 说话者、听者、技能 | 状态，再取 0 或减值：听者听不懂说话者时，说服（12）−5、威吓（24）−2、说出口的唬骗 −5（需求 348）。ow_inc 的 `OW_LanguagePenalty` |
| `OpenWinter.LanguageParley` | 说话者、敌对的目标、DC（0＝25） | 状态，再取 1 谈成（目标与说话者及其队伍停战 10 分钟）、0 没谈成、−1 不能谈（子规则关着、不敌对、智力低于 3、这个人试过）。用目标的母语 +2，听不懂照上一行减值，目标已在战斗 −10（需求 349）。ow_inc 的 `OW_LanguageParley` |
| `OpenWinter.LanguageGuess` | 生物、`fork_language` 行号、说话者（可无效） | 状态，再取 1 懂、2 猜中（智力检定 DC 20，每个说话者标签、每种语言只掷一次）、0 不懂（需求 349）。给秘密语言的对话选项用。ow_inc 的 `OW_LanguageGuess` |
| `OpenWinter.LanguageUnderstands` | 生物、`fork_language` 行号、1＝读写（0＝听） | 状态，再取 1＝懂：会说这种语言（读写还要识字）、巧言术（听）、通晓语言（听与读）。经典规则一律 1 |
| `OpenWinter.LanguageCanTalk` | 说话者、听者 | 状态，再取 1＝说话者能让对方听懂：有一种对方懂的语言、巧言术、心灵感应够得着 |
| `OpenWinter.LanguageForeign` | `fork_language` 行号、原句 | 不懂这种语言的人看到的样子（假话＋口头禅＋语气与肢体，数字与 `<...>` 照原样）；同一句每次一样 |
| `OpenWinter.Bluff` | 说谎者、对象、难信修正（可信 0、有点难信 5、难信 10、离谱 20、对方想相信 −5） | 状态，再取 1＝对方信了。唬骗对察言观色（skills.2da 标签 SenseMotive 那行，没有就用感知调整值）；不论信不信，说谎者都记一轮“说了谎” |
| `OpenWinter.DetectLie` | 目标、施法者等级 | 状态，再取 1＝它这一轮说了谎、而且法术穿过了它的流利（`OW_GLIB`：施法者等级检定 DC 15＋流利的等级）。测知谎言、诚实之域用 |
| `OpenWinter.HasSubtype` | 生物、亚种名（`"Fire"`） | 状态，再取 1＝有这个亚种：`OW_SUBTYPE`、种族的 `racialtypes` ForkSubtype、`fork_subtype` 外观、元素或异界生物外观标签含这个名字 |
| `OpenWinter.Desiccate` | 生物、伤害量、造成者 | 状态，再取实际失去的生命值。干枯伤害（《沙暴》）：致命、不受抗力免疫减免影响，另记在 `OW_DESICCATION` |
| `OpenWinter.CureDesiccation` | 生物、最多治多少 | 状态，再取治回的生命值：只治干枯伤害（补水术） |
| `OpenWinter.HasHead` | 生物 | 状态，再取 1＝有头可砍（斩首、利刃）：`OW_NO_HEAD`、`appearance` 或 `racialtypes` 的 ForkNoHead 填 1＝没头，软泥一律没头。PnP 下剑圣的利刃斩首对没头的无效 |
| `OpenWinter.SawThrough` | 说谎者、听者 | 状态，再取 1＝听者识破过他的唬骗、还没恢复信任（`OpenWinter.Bluff` 输了会自动记） |
| `OpenWinter.MarkSawThrough` | 说谎者、听者、1 记下识破／0 恢复信任 | 状态。佯攻等别处的唬骗由脚本记；恢复信任的条件由脚本定。记的是物件编号，读档后可能对不上 |
| `OpenWinter.Light` | 生物、明亮尺、昏暗尺、颜色（0xRRGGBB，0＝白）、来源字串 | 1 设好，2 不是生物，0 旧引擎。生物自己发的光：尺数照 PHB p.164 照明表的两个半径（火把 20／40，蜡烛 0／5：昏暗那个是外缘）。同一来源再给就取代，两个尺数都 0 就拿掉，所以重复给不会累积；不进存档（给光的脚本读档后再给）。规则与画面都照伸得最远的那个来源：夜里（PnP）看得到光的外缘（乘昏暗视觉倍数），别人照常距离看得到它；侦察／躲藏夜间规则里，躲的人发光算被照到，看的人发光时外缘（乘昏暗视觉倍数）内的人算照到。客户端照着画，和装备的光并存时取伸得远的。两种规则都算。查询 `CreatureInfo` 的 `LightFeet` |
| `OpenWinter.RaceOverlay` | 生物、`racialtypes` 行号 | 1 已盖上，2 不适用（不是生物、经典规则、已经盖过、与本族相同），−1 没有这一行，0 旧引擎。不可逆（见 `OW_RACE_OVERLAY`） |
| `OpenWinter.ApplyTemplate` | 生物、模板 Label（`fork_template`） | 套上模板（需求 332，PnP）：1 套上，0 不是生物或旧引擎，−1 没有这个模板，−2 已经有，−3 跟身上的模板互斥，−4 种族或类型不合，−5 经典规则，−6 脚本在 OW_ON_TEMPLATE_BEFORE 拦下。包装 `OW_ApplyTemplate` |
| `OpenWinter.TemplatePick` | 生物、组、选项（`Row` 标签或专长号，空串＝就这样定下） | 模板的选择（需求 591，PnP）：1 选了；2 没这组或这项；3 这组已定；4 已选满；5 经典规则；6 还没选够。包装 `OW_TemplatePick` |
| `OpenWinter.TemplatePicked` | 生物、组 | 选了什么，`选项,选项`，空串＝还没选（需求 591）。包装 `OW_TemplatePicked` |
| `OpenWinter.TemplateCommand` | 生物、被告知的字数 | 1 听懂了，0 没听懂（迷惑一轮）；模板有 `CommandLimit` 才会听错（需求 594）。包装 `OW_TemplateCommand` |
| `OpenWinter.LastHitWasCritical` | 生物 | 它上一次命中是否重击：1/0（需求 707）。包装 `OW_GetLastHitWasCritical` |
| `OpenWinter.MountBuy` | 角色、行、价格（-1 表价） | 买坐骑；回新编号或 ≤0 的结果码（需求 705）。包装 `OW_MountBuy` |
| `OpenWinter.MountStable` | 角色、编号 | 寄放；回结果码。包装 `OW_MountStable` |
| `OpenWinter.MountRetrieve` | 角色、编号 | 领回跟随并收马厩费。包装 `OW_MountRetrieve` |
| `OpenWinter.MountTrain` | 角色、编号、种类 0 指令／1 工作／2 饲养、行 | 开始训练。包装 `OW_MountTrain` |
| `OpenWinter.MountTrainCancel` | 角色、编号 | 取消训练。包装 `OW_MountTrainCancel` |
| `OpenWinter.MountCount` | 角色 | 拥有几匹。包装 `OW_GetMountCount` |
| `OpenWinter.MountIdAt` | 角色、序号（从 0） | 那一匹的编号，超出回 0。包装 `OW_GetMountId` |
| `OpenWinter.TurnOne` | creature, target, bonus (int); returns int | one turn undead use against that one alone (`OW_TurnOne`) |
| `OpenWinter.MakeSpellVessel` | item, maker, capacity (int); returns int | the item takes in the maker's spells as uses a day (`OW_MakeSpellVessel`) |
| `OpenWinter.TemplateRemoveByMagic` | creature, label, caster level | 767: 1 removed (RemoveKills also kills), 0 check failed, -1 no such template, -2 magic can't. |
| `OpenWinter.WindWallBetween` | area, x1, y1, x2, y2 | 766: the blocking wind wall between two spots, or invalid. |
| `OpenWinter.TemplateFed` | 生物、需求名 | 喂一次，那个需求（`fork_template_cond` 的 `need:名字`）重新计时；回 1（需求 589）。包装 `OW_TemplateFed` |
| `OpenWinter.DoorState` | 门或容器 | 状态位：1 卡住、2 闩住、4 秘门，0 没有（需求 596）。包装 `OW_DoorState` |
| `OpenWinter.PutDoorState` | 门或容器、位 | 设状态位（0＝全清），回 1；不是门回 0（需求 596）。包装 `OW_SetDoorState` |
| `OpenWinter.ClearDoorState` | 门或容器、要清的位 | 清掉那几位，回真正清掉的位（需求 596）。包装 `OW_ClearDoorState` |
| `OpenWinter.CreatureWeight` | 生物 | 体重，磅（需求 596）。包装 `OW_CreatureWeight` |
| `OpenWinter.GroundSlope` | 生物 | 面向前方的坡度，百分比，上坡为正（需求 596 第 3 项）。包装 `OW_GroundSlope` |
| `OpenWinter.Leap` | 生物、东（米）、北（米）、种类 | 跳跃或沿墙跑，返回走的米数（需求 613）。包装 `OW_Leap` |
| `OpenWinter.ResonanceJoin` | 领袖、成员 | 加入共鸣组，返回 1（需求 597）。包装 `OW_ResonanceJoin` |
| `OpenWinter.ResonanceLeave` | 生物 | 主动离开。包装 `OW_ResonanceLeave` |
| `OpenWinter.ResonanceLeader` | 生物 | 组的领袖。包装 `OW_ResonanceLeader` |
| `OpenWinter.ResonanceAssign` | 领袖、从、到、属性、点数 | 分配属性伤害，返回移动的点数。包装 `OW_ResonanceAssign` |
| `OpenWinter.LavaTouch` | 生物、等级 | 这一轮碰到熔岩（1 接触、2 浸入）。包装 `OW_LavaTouch` |
| `OpenWinter.SongBegin` | 生物、歌曲标签 | 开始表演歌曲，返回 1（需求 610）。包装 `OW_SongBegin` |
| `OpenWinter.SongEnd` | 生物 | 停止歌曲。包装 `OW_SongEnd` |
| `OpenWinter.MountCall` | 主人、fork_mount 行 | 召出专用坐骑，返回坐骑（需求 603）。包装 `OW_MountCall` |
| `OpenWinter.CohortCall` | 主人、fork_cohort 行 | 召出部属，返回部属。包装 `OW_CohortCall` |
| `OpenWinter.CohortLimit` | 主人 | 领导力允许的最高部属等级。包装 `OW_CohortLimit` |
| `OpenWinter.SpiritKeep` | 夥伴、法术环数 | 灵体夥伴存法术能量，1 存下。包装 `OW_SpiritKeep` |
| `OpenWinter.SpiritSpend` | 夥伴、法术环数 | 取回法术能量，1 取到。包装 `OW_SpiritSpend` |
| `OpenWinter.BreathBlow` | 生物、目标 | 龙魔宠吐息，返回伤到几个，-1 不能。包装 `OW_BreathBlow` |
| `OpenWinter.SlaMetaChoose` | 生物、专长、法术 | 选类法术能力超魔专长对应的能力，1 选定（需求 628）。包装 `OW_SlaMetaChoose` |
| `OpenWinter.SlaMetaCast` | 生物、专长、目标、施法者等级、法术环数 | 用超魔形式施放，1 成功。包装 `OW_SlaMetaCast` |
| `OpenWinter.SlaMetaLeft` | 生物、专长 | 今天剩余次数。包装 `OW_SlaMetaLeft` |
| `OpenWinter.WardOff` | 出示者、目标、"holy"／"garlic"／"mirror" | 目标有这项弱点就退缩一轮；1＝成功（需求 672）。包装 `OW_WardOff` |
| `OpenWinter.TempEssentia` | 生物、点数、秒数 | 给可叠加、会到期的临时魂能点（需求 677）。包装 `OW_TempEssentia` |
| `OpenWinter.Command` | 下令者、目标、指令、种类、小时、代价 | 下暗示／指使（需求 677）；1＝成功。包装 `OW_Command` |
| `OpenWinter.CommandEnd` | 目标、种类或 "" | 结束指令；包装 `OW_CommandEnd` |
| `OpenWinter.CommandDefied` | 目标 | 记今天没有服从；包装 `OW_CommandDefied` |
| `OpenWinter.SunMoonAsk` | 生物 | 弹出设日月法术位的窗口（需求 604）。包装 `OW_SunMoonAsk` |
| `OpenWinter.SunMoonSet` | 生物、职业、环、槽、日法术、月法术 | 直接设好日月法术位；1＝成功。包装 `OW_SunMoonSet` |
| `OpenWinter.TransmuteMemoryAsk` | 生物 | 弹出转换记忆的窗口（需求 604）。包装 `OW_TransmuteMemory` |
| `OpenWinter.SlaMetaSlots` | 生物、专长 | 这个专长拿了几次＝几个选择格（需求 634）。包装 `OW_SlaMetaSlots` |
| `OpenWinter.SlaMetaChooseSlot` | 生物、专长、格号、法术 | 指定某一格的能力，1 选定。包装 `OW_SlaMetaChooseSlot` |
| `OpenWinter.SlaMetaChosen` | 生物、专长、格号 | 该格选的法术，没有为 -1。包装 `OW_SlaMetaChosen` |
| `OpenWinter.SlaMetaCastSlot` | 生物、专长、格号、目标、施法者等级、法术环数 | 用该格施放，1 成功。包装 `OW_SlaMetaCastSlot` |
| `OpenWinter.SlaMetaLeftSlot` | 生物、专长、格号 | 该格今天剩余次数。包装 `OW_SlaMetaLeftSlot` |
| `OpenWinter.DetectConeBegin` | 施法者、种类、法术、回合数、距离、锥角、旗标 | 开始侦测锥，返回 1（需求 597）。包装 `OW_DetectConeBegin` |
| `OpenWinter.TraceAlignment` | 同 `OpenWinter.Trace` | 需求 706-12：该条行迹行为者当时的善恶、守序混乱值（-1 没记）。种类 256＝单纯路过（只记在区域，最多 20 条） |
| `OpenWinter.DetectConeTurn` | 施法者、朝向 | 转向并从第 1 轮重来。包装 `OW_DetectConeTurn` |
| `OpenWinter.DetectConeEnd` | 施法者 | 结束侦测。包装 `OW_DetectConeEnd` |
| `OpenWinter.SlowFall` | 生物、轮数 | 挂羽落效果那么多轮，回 1；轮数不足 1 或已死回 0（需求 597 第 11 项）。包装 `OW_SlowFall` |
| `OpenWinter.MoveBody` | 东西、向东米（浮点）、向北米（浮点） | 把生物、物品或可动的置放物推过去，走到哪回多少米（需求 597 第 20 项）。包装 `OW_MoveBody` |
| `OpenWinter.MoveBodyUp` | 东西、向东米、向北米、向上米（浮点） | 需求 706-7：散落物品或可动置放物带高度移动（不会低于地面；之后平移保持高度）。生物不吃高度（走飞行）。`OW_MoveBody` 第四个参数 |
| `OpenWinter.CreateSimulacrum` | 原物、位置、主人、施法者等级 | 需求 708 拟像术（PHB p.279）：半数职业等级／HD 的复制体，做主人的跟班；原物 HD 超过施法者等级两倍回无效物件。装备只留外观、背包空、不能升级、0 生命化为冰雪消失、不能复活。包装 `OW_CreateSimulacrum` |
| `OpenWinter.SimulacrumHD` | 原物 | 复制体会有的 HD（材料 100 金／HD、经验 100／HD 最少 1000）。包装 `OW_SimulacrumHD` |
| `OpenWinter.RemoveTemplate` | 生物、模板 Label | 拿掉模板：它的效果、它给的专长（生物原本就有的留着）、它改的类型；1 拿掉，0 本来就没有或被脚本拦下。包装 `OW_RemoveTemplate` |
| `OpenWinter.ShiftForm` | 生物、形态 Label（`fork_form`，空串＝回到原本样子） | 让生物变成指定形态（需求 363，PnP）：poly 形态是 `polymorph.2da` 的变形，keep 形态不换装备、不挡施法，只改外观与效果。形态效果标签 `OW_FORM_`＋Label，换形态或变回时整批拿掉。变完以该生物为 OBJECT_SELF 跑 race_skin。poly 形态结束时生物当场变回（不等变形的 0.5 秒），所以 OW_ON_FORM_AFTER 与 race_skin 里的 SetCreatureBodyPart（头、尾）作用在本来的外观上；引擎不存也不还原身体部件、翅膀、尾巴，形态只还原它改过的外观类型、体型、种族、头像、音效组。1 完成，0 不是生物或旧引擎，−1 没有这个形态，−2 已经是，−3 生物的模板没列这个形态（fork_template Forms），−5 经典规则，−6 脚本在 OW_ON_FORM_BEFORE 拦下。包装 `OW_ShiftForm`、`OW_GetForm` |
| `OpenWinter.FormsAvailable` | 生物 | 字符串：此刻能变的 `fork_form` 形态标签，`;` 隔开（模板 Forms 列表，加上每个形态的 Variant、Req 两栏；经典规则或没有就是空串）。需求 612，包装 `OW_FormsAvailable` |
| `OpenWinter.AstralBegin` | 领队、旗标、修正 | 整数：开始星界旅程（需求 597 第 13 项，见版本表 475）；1 开始、−2 已在旅程、−3 经典规则、−4 参数不对。包装 `OW_AstralBegin` |
| `OpenWinter.PolymorphAs` | 生物、蓝图、最多生命骰、秒 | 整数：照蓝图变形（需求 642，见版本表 504）；0 变了、1 经典、2 没这生物、3 生命骰超过、4 不准。包装 `OW_PolymorphAs`。 |
| `OpenWinter.SilverCordHit` | 攻击者、旅者、伤害 | 整数：打星界旅者的银线；−1 没有线、0 硬度挡掉、1 受损、2 回到身体、3 断。包装 `OW_SilverCordHit`。 |
| `OpenWinter.EffectMuteSounds` | 无 | 效果与成功旗标：带着它的生物没有脚步声与叫声。包装 `OW_EffectMuteSounds`。 |
| `OpenWinter.AstralEnd` | 领队、结果文字 | 整数：结束领队的旅程并跑 `OW_ON_ASTRAL_END`；1 结束、0 没有旅程。包装 `OW_AstralEnd` |
| `OpenWinter.AstralProgress` | 领队 | 整数：12 天内通过的检定次数，没有旅程 −1。包装 `OW_AstralProgress` |
| `OpenWinter.AstralMemberCount` | 领队 | 整数：旅程中的人数（含领队），没有旅程 0。包装 `OW_AstralMemberCount` |
| `OpenWinter.AstralMember` | 领队、序号 | 对象：旅程中第几个成员（0 是领队），没有则无效对象。包装 `OW_AstralMember` |
| `OpenWinter.ShadowWalkReady` | 生物 | 整数：1＝站在昏暗或更暗处（影行术可用），否则 0（需求 597 第 13 项，版本表 476）。包装 `OW_ShadowWalkReady` |
| `OpenWinter.ShadowWalkLand` | 生物、目标位置 | 位置：影行术结束时的落点（从目标往随机水平方向 1d10×100 尺；不是可走地面则再同向 1d10×1000 尺；仍不行取最近可走地面），无效位置＝没有生物或区域；找不到可走地面时生物整数 `OW_SHADOW_TIRED` 设 1。包装 `OW_ShadowWalkLand` |
| `OpenWinter.ShadowWalkStray` | — | 整数：跟丢领队的人 1＝在幽影界漫游、2＝掉回物质界，各一半。包装 `OW_ShadowWalkStray` |
| `OpenWinter.ForceGround` | 生物, 秒（浮点） | 整数：1＝已压制，0＝没有生物（需求 563 第 11 项，版本表 477）。飞行者落地且不能飞、游泳者留在水面，到时自己放开；0 秒放开。包装 `OW_ForceGround` |
| `OpenWinter.GroundHeld` | 生物 | 整数：1＝仍被强制压制中。包装 `OW_GroundHeld` |
| `OpenWinter.OutOfTime` | 物件, 秒（浮点）, 磅数上限 | 整数：1＝已离开时间流，-1＝不是地上物品或放置物，-2＝太重／无重量／静态，-3＝没有时间（需求 577 第 2 项，版本表 479）。包装 `OW_OutOfTime` || `OpenWinter.BackInTime` | 物件 | 整数：1＝本来在外、现在放回。包装 `OW_BackInTime` || `OpenWinter.OutOfTimeLeft` | 物件 | 浮点：还剩几秒（0＝不在外）。包装 `OW_OutOfTimeLeft` |
| `OpenWinter.BackInTime` | 物件 | 整数：1＝本来在外、现在放回。包装 `OW_BackInTime` |
| `OpenWinter.OutOfTimeLeft` | 物件 | 浮点：还剩几秒（0＝不在外）。包装 `OW_OutOfTimeLeft` |
| `OpenWinter.AreaOfEffectMove` | 区域效果、位置 | 整数：1＝已移动，-1＝不是区域效果，-2＝位置在别的区域（需求 565 第 9 项，版本表 481）。包装 `OW_AreaOfEffectMove` |
| `OpenWinter.AreaOfEffectResize` | 区域效果、半径（米）、长、宽 | 整数：1＝已改，-1＝不是区域效果；0 或更小的数＝不变（版本表 481）。包装 `OW_AreaOfEffectResize` |
| `OpenWinter.IncorporealFor` | 生物, 秒（浮点） | 整数：1＝已设，0＝没有生物；0 秒或更少＝结束（需求 626，版本表 482）。包装 `OW_IncorporealFor` |
| `OpenWinter.IncorporealLeft` | 生物 | 浮点：计时还剩几秒（0＝没有）。包装 `OW_IncorporealLeft` |
| `OpenWinter.WalkedSeconds` | 生物 | 整数：自上次休息起在陆地上走了多少游戏秒（需求 629，版本表 484）。包装 `OW_WalkedSeconds` |
| `OpenWinter.NotifyVisibleChange` | 行动者、位置、法术（−1＝不明） | 整数：1＝已发 `OW_ON_VISIBLE_CHANGE`，0＝没有行动者（需求 564 第 12 项，版本表 485）。包装 `OW_NotifyVisibleChange` |
| `OpenWinter.ObjectVolume` | 物件 | 整数：立方尺数，-1＝不知道（需求 564 第 13 项，版本表 486）。包装 `OW_ObjectVolume` |
| `OpenWinter.InkCloud` | 生物 | 墨汁云（需求 374，PnP）：有整数 `OW_INK_CLOUD`（半径，尺）的水中生物在原地放一团墨汁，持续 60 秒，每游戏日一次，云里的生物受攻击有 50% 失手（遮蔽，规则键 `INK_CLOUD_CONCEALMENT`）。1 放了，0 不是生物或它没有墨汁云，−1 不在水中，−2 今天用过了，−5 经典规则。受伤时在水里会自己放。包装 `OW_InkCloud` |
| `OpenWinter.JournalSetDynamic` | 玩家、编号、标题、正文、状态、来源、是否整队 | 动态任务（需求 490）：在玩家（整队＝队伍里的玩家）的日志写入或改写不在 module.jrl 的任务；编号任意文字至多 48 字；状态 0 进行中、1 完成、2 失败；同一编号再写＝改写（保留第一次写的日期时间）。随角色存（角色局部字串 `OW_DQ_`＋编号）。返回收到的玩家数。包装 `OW_JournalSetDynamic` |
| `OpenWinter.JournalRemoveDynamic` | 玩家、编号、是否整队 | 把动态任务移出日志；返回原本有的玩家数。包装 `OW_JournalRemoveDynamic` |
| `OpenWinter.JournalDynamic` | 玩家、编号或序号（字串）、要什么 | 要什么：0 该编号的状态（−1 没有）、1 动态任务数、2／3／4／5 第几个（从 0，旧的在前）的编号／标题／正文／来源（字串）。包装 `OW_JournalDynamicState`／`Count`／`Info` |
| `OpenWinter.Narrate` | 对象、文字、样式 | 旁白（需求 488）：对象是玩家的生物＝只给他；区域＝区域里的玩家；`GetModule()` 或无效对象＝所有在线玩家。样式 0 一般、1 场景标题、2 城主私语。客户端收到 notify `narrate` {text, style, from（默认“城主”）}，同一段文字也进聊天记录。返回收到的玩家数；旧引擎什么也不显示（返回 0）。包装 `OW_Narrate` |
| `OpenWinter.Jet` | 生物、要远离的对象（无效＝向后） | 喷射（需求 375，PnP）：有整数 `OW_JET_FT`（尺）的水中生物沿直线冲出这么远，水到头就停，每分钟一次。1 冲了，0 不是生物或没有 `OW_JET_FT`，−1 不在水中，−2 不到一分钟，−5 经典规则。包装 `OW_Jet` |
| `OpenWinter.Ignite` | 生物、回合数、点火的对象（可无效） | 著火（需求 424，PnP）：目标著火这么多轮，每轮 1d6 火焰伤害，入水立刻熄灭，火伤害不了它（免疫火）也熄；已著火取较长。1 著火，0 不能（死亡、在水里、不是生物、0 轮），−5 经典规则。包装 `OW_Ignite` |
| `OpenWinter.Extinguish` | 生物、是否花一个移动动作（1 花、0 免费） | 熄火（需求 424，PnP）：1 熄了，2 本来没著火，−1 没有移动动作，0 不是生物，−5 经典规则。包装 `OW_Extinguish` |
| `OpenWinter.Whirlwind` | 生物、1 变成旋风或 0 结束旋风 | 风元素的旋风（需求 424，PnP）：有整数 OW_WHIRLWIND 的生物，每 10 分钟可变成旋风一次，持续每 2 生命骰 1 轮（至少 1 轮），地面速度同飞行速度（OW_FLY_SPEED），变成旋风时不做挥击攻击、不威胁周围；比它小一级以上、不是它朋友的生物碰到（5 尺内）每轮一次：反射豁免失败受伤，再一次反射失败被卷起（不能自己移动，敏捷 −4、攻击 −2，每轮自动受同样的伤害；会飞的每轮反射豁免可挣脱）。DC 与伤害按体型（小型 11、1d4，中型 13、1d6，大型 16、2d6，超大型 22、2d8，21、24 生命骰起 25、28）。回 1 已变，2 本来就是，−1 没到 10 分钟，−2 在水里，0 不是能变的生物（或没这个生物）、结束时本来不是旋风，−5 经典规则。结束：1 结束了。包装 `OW_Whirlwind`。水元素的漩涡不是这个系统 |
| `OpenWinter.Vortex` | 生物、1 变成漩涡 或 0 恢复原形 | 水元素的漩涡（需求 424，只 PnP，MM 水元素）：变成漩涡后每 2 生命骰持续 1 轮（至少 1 轮），不能挥击、不威胁；接触的比自己小一级以上的生物反射豁免失败受伤再豁免，再失败被卷入。1 成功，2 本来就是，0 没有 OW_VORTEX 或不是生物（恢复原形时：本来不是漩涡），−1 不在水下，−2 10 分钟内用过，−5 经典规则。包装 `OW_Vortex` |
| `OpenWinter.TrapBreak` | 生物、陷阱物件 | 破陷阱者（DS-01，只 PnP，fork_variant 的 TrapBreak 栏或生物整数 OW_TRAP_BREAK＝1）用近战攻击解除已找出的机械陷阱：攻击掷骰加攻击加值对陷阱的解除 DC（天然 20 必中，1 必失）；魔法陷阱（traps.2da ForkMagic）与太简单的陷阱（traps.2da ForkSimple）不算；要拿着近战武器、够得着、花一个标准动作；失败陷阱对他触发。1 解除，2 失手触发，0 不能，−1 没有标准动作，−5 经典规则。包装 `OW_TrapBreak` |
| `OpenWinter.TrapGuard` | 生物 | 破墙者（DS-06）对陷阱的防护加值（fork_variant 的 TrapGuard 栏）：引擎已加在对陷阱的豁免上，也加在陷阱攻击掷骰对的护甲等级上（`OpenWinter.TrapAttack`）。包装 `OW_TrapGuard` |
| `OpenWinter.BreakBonus` | 生物 | 破墙者（DS-06）破门破墙的力量检定加值（fork_variant 的 BreakStr 栏）：引擎的 `OpenWinter.ForceOpen` 已加；别的破墙脚本自己加。包装 `OW_BreakBonus` |
| `OpenWinter.TrapAttack` | 陷阱物件、受害者 | 陷阱对受害者的攻击掷骰（只 PnP，需求 251／440 补）：d20＋陷阱的攻击加值（物件整数 `OW_TRAP_ATTACK`，没有就看 traps.2da 选填列 `ForkAttack`，都没有就不掷）对受害者的护甲等级加陷阱感知（盗贼、野蛮人、游荡者）和破墙者的陷阱防护；天然 20 必中、1 必失。回 1 命中、0 没中、−1 没有攻击掷骰或经典规则。引擎在带攻击加值的陷阱触发时自己掷一次（没中就不跑陷阱脚本、结果留在陷阱整数 `OW_TRAP_HIT`），这个函数给脚本自己掷的陷阱用。包装 `OW_TrapAttack` |
| `OpenWinter.ForceOpen` | 生物、门或容器 | 力量检定撞开锁住的门或容器（只 PnP，需求 440 补）：标准动作；d20＋力量调整＋体型（比中型每大一级 +4、小一级 −4）＋属性检定加减（战慄 −2）＋`BreakStr` 对 DC（物件整数 `OW_BREAK_DC`，有 DMG 门表的值时照门表填；没有按硬度：5 以下 16、7 以下 23、更高 28）；天然 20 必开、1 必不开。成功：门被撞毁（同被打坏）、容器只开锁，都跑 OnUnlock。回 1 撞开、0 纹丝不动、−1 没有标准动作、−2 不能试（没锁、够不着、已毁）、−5 经典规则。包装 `OW_ForceOpen` |
| `OpenWinter.Grisgol` | 生物 | 卷匣魔像（需求 438，MM3，只 PnP）：照生物字串 OW_GRISGOL_SPELLS（法术编号，逗号隔开，0–9 环各一）给它类法术能力：每个每天 1 次、施法者等级 20、豁免 DC＝10＋法术环数的一半（不加属性调整值）。返回新加几个。引擎在生物初始化时也会做一次，所以魔像做出来之后才设字串时才要调用。包装 `OW_Grisgol` |
| `OpenWinter.Disassemble` | 生物、1 变成一堆绳子 或 0 重新站起 | 绞杀魔像的解体（需求 440，只 PnP）：每天（游戏时间 24 小时）1 次，生物整数 OW_DISASSEMBLE＝1 才能；变成绳堆后不能动、不能攻击，每轮回复 10，重新站起要整轮动作（由调用者花）。1 成功，0 不能或本来不是绳堆，−1 今天已用过，−5 经典规则。包装 `OW_Disassemble`；效果标签是下面第一个名字 |
| `OpenWinter.VortexRelease` | 水元素、被放的生物（无效＝全部） | 水元素把卷入的生物喷出来，回传放了几个；0 没有。包装 `OW_VortexRelease` |
| `OpenWinter.VortexHolder` | 生物 | 卷着它的水元素，没有回无效物件。包装 `OW_VortexHolder` |
| `OpenWinter.BindElemental` | 物品、属性 Label、施法者等级 | 1 成功，0 没有物品，-1 没这个属性，-2 种类不对，-3 等级不够，-4 已束缚，-5 经典规则。包装 `OW_BindElemental` |
| `OpenWinter.HarvestDragon` | 死龙、采集者 | 做出几件，-1 不是死龙，-2 采过了，-3 经典规则或没表。包装 `OW_HarvestDragon` |
| `OpenWinter.HasTemplate` | 生物、模板 Label | 1 有，0 没有。包装 `OW_HasTemplate` |
| `OpenWinter.CanTakeTemplate` | 生物、模板 Label | 能不能套（不套上）：回答跟 ApplyTemplate 一样，1＝可以。包装 `OW_CanTakeTemplate`；建角介面用 |
| `OpenWinter.TemplatesFor` | 生物、Kind（0 全部） | 这个生物能套的模板 Label，`;` 隔开，照表的顺序（建角问先天的：Kind 1）；经典规则或选了 PRC8 模板时空字符串。包装 `OW_GetTemplatesFor` |
| `OpenWinter.ClassVariants` | 生物、职业行号 | 生物为该职业选的变体标签，`;` 隔开（需求 366，G11 `ForkVariants`）；没有或系统关（经典规则、`VARIANTS` 关）时空字符串。包装 `OW_GetClassVariants` |
| `OpenWinter.AddClassVariant` | 生物、职业行号、变体标签 | 给生物该职业的一个变体：1 成功，0 不是生物，−1 没有这个变体，−2 职业不对，−3 种族，−4 已有，−5 跟已有的冲突，−6 太晚，−7 经典规则或系统关，−8 阵营，−9 替换等级超过上限，−10 域。包装 `OW_AddClassVariant` |
| `OpenWinter.ClassSlotReplaced` | 生物、职业行号、槽名（`fork_vslot` Slot） | 生物的变体取代了该槽就 1，否则 0（系统关时 0）。包装 `OW_GetClassSlotReplaced` |
| `OpenWinter.TemplateLA` | 模板 Label | 那个模板的等级调整，没有这个模板 0。包装 `OW_GetTemplateLevelAdjustment` |
| `OpenWinter.TemplateName` | 模板 Label | 给玩家看的名字（Name：strref 或文字，`_`＝空格；空的用 Label），没有这个模板空字符串。包装 `OW_GetTemplateName` |
| `OpenWinter.SizeChange` | 生物、+1（变大）或 −1（缩小）、秒数（选填：再推施放者、施法者等级） | 1 已生效，2 不适用（不是生物、变形中、已是最小／最大体型、效果被免疫），3 身上有相反的那一种、两者抵消都结束，0 旧引擎。时效内体型级别改一级：力量 +2 敏捷 −2（缩小相反），是两个带标签 `OW_SIZE_LARGER`／`OW_SIZE_SMALLER` 的魔法效果，可解除、休息或死亡照一般效果清掉，清掉体型就还原；同向再放＝换成新的不叠加。攻击与防御的体型修正、擒抱等照新体型；手上武器跟着变大小（持法不变，伤害骰照新体型进一级或退一级）；变大到大型触及 10 尺；外观缩放 2 倍（原书高度加倍；缩小为一半）；效果记施放者与施法者等级，解除魔法照这个等级检定（没给施放者＝目标自己、等级 0，解除魔法照 0 级检定；类法术能力的施法者等级由脚本传，例如小巨灵＝生命骰）；速度不变。变形时结束。存档只存本来的体型，读回后效果还在就继续。两侧都可用；目标类型与豁免由脚本判 |
| `OpenWinter.TempSpellLike` | 生物、`spells.2da` 行号、次数、秒数（选填：再推施法者等级、来源字串） | 1 已给，2 不适用（不是生物、没有这个法术、次数或秒数不大于 0），0 旧引擎。暂时多出的类法术能力：那么多次、都已就绪，进特殊能力列（法术书的特殊能力页、施放、`GetHasSpell`、NWNX_Creature 的列表都看得到），时间到就收回，用掉没用掉都收。每次给都各自计时，同一法术再给＝多几次、各有各的到期。施法者等级 0＝生物的生命骰。休息照常让它们重新就绪。不进存档（引擎读档时从生物模板重读类法术能力，所以读档就结束；要延续由脚本读档后再给）。两种规则都可用。例：位面之拥（《灵能全书》）给半天界／半炼狱模板的类法术能力（《怪物图鉴》p.144、p.147），施法者等级＝模板生物的生命骰 |
| `OpenWinter.EndTempSpellLike` | 生物、来源字串（""＝全部） | 状态，再取收回了几次。提早结束 `TempSpellLike` 给的（能力被解除时） |
| `OpenWinter.TempAbility` | 生物、`spells.2da` 行号、每轮次数、秒数、施法者等级（0＝生命骰）、来源字串 | 1 已给，2 不适用。接口 242（《灵能全书》行踪无定）：持续期间特殊能力列多出这个能力，每轮开始（给的那一刻起每 6 秒）重新就绪那么多次，用没用都一样；每次是迅捷动作：瞬发、没有施法时间、占这轮的迅捷动作（回合动作规则下），不引发借机攻击。类法术能力不花灵能点。时间到收回，`OpenWinter.EndTempSpellLike` 也能提早收；不进存档（同 `TempSpellLike`）。ow_inc：OW_TempAbility。传送距离等由能力脚本自己定（行踪无定＝自己的速度） |
| `OpenWinter.NoAir` | 生物、秒数（浮点） | 1 已给，2 不适用（不是生物，或不呼吸空气：亡灵、构装、元素、`OW_NO_BREATH`、水栖、能在水下呼吸、龙的不死），0 旧引擎。需求 411（底栖魔鱼的黏液云，《怪物图鉴》）：那么久之内，不管在不在水里、有没有 `OW_NO_AIR` 区域，这个生物都没有空气可吸：先憋气（体质×2 轮，`ForkPnpBreath` 照样算），之后每轮体质检定 DC 10、每轮 +1，失败依次 0 生命、−1、死亡，同 `OW_NO_AIR` 区域。再给取到期时间较晚的；秒数 0 或负＝马上可以呼吸。到期自动恢复，不进存档。每个还在云里的生物由脚本每轮（或每半个云持续期）重给一次；云里的豁免与每 3 轮放一次由脚本自己管。两种规则都可用。ow_inc：OW_NoAir |
| `OpenWinter.TraceCount` | 物件（区域、生物、物品）、种类（位元，0＝全部）、秒数（0 以下＝全部留着的） | 条数。见〈最近的事（Trace）〉 |
| `OpenWinter.Trace` | 物件、序号（从 0，最新的在前）、种类、秒数 | 种类（0＝没有这条），再取几秒前、做的人、名字、种族、性别、年龄（岁；不是生物 −1）、另一方、名字、数值、地点、去处、文字 |
| `OpenWinter.AddTrace` | 做的人、数值、文字、另一方或无效物件 | 1 记下（记在做的人、所在区域、另一方），2 没记（没有人、或 `OW_TRACE_OFF`） |

`CreatureInfo` 的名称（不分大小写）：

| 名称 | 数值 |
|---|---|
| BaseFortitude、BaseReflex、BaseWill | 职业等级给的基本豁免，不含属性、专长、效果 |
| LandSpeed | 现在的陆地速度（尺）：种族或自身的，加上武僧、野蛮人，扣掉中甲重甲（照 PnP 子规则）；经典规则一律 30 |
| SwimSpeed、BurrowSpeed | 游泳、掘地速度（尺），0＝没有 |
| Darkvision、Blindsight | 尺；0＝没有，−1＝不限距离（经典规则） |
| LightFeet | 生物自己发的光伸多远（尺，`OpenWinter.Light`），0＝没有 |
| LevelAdjustment | 种族的等级调整，照目前规则：PnP 有填 `racialtypes` 的 ForkPnpLA 就是它，不然 `ecl.2da` 的 LA；PnP 的真龙用目前年龄段 `fork_dragon` 的 LA 栏（需求 478，有填才换）（不含模板与买断） |
| TemplateLA | 引擎模板（`fork_template`，需求 332）的等级调整合计；PRC 自己 templates.2da 的不算 |
| TotalLA | LevelAdjustment＋TemplateLA |
| FlyMode | 0＝没有飞行模式（不会飞、经典规则或 `OW_FLY_OWNED`），1＝有、关着，2＝开着（要飞或在空中） |
| TempSpellLikeUses | `OpenWinter.TempSpellLike` 给的、还没到期的次数（用掉的也算） |
| TempSpellLikeSeconds | 那些里最晚到期的还剩几秒（无条件进位），0＝没有 |
| NoHands | 1＝没有手（`OW_NO_HANDS` 或种族栏） |
| FlySpeed FlyManeuver FlyHover | 飞行速度（尺，含穿甲减慢）；机动 1–5；1＝能悬停。都照 `OW_FLY_SPEED`／`OW_FLY_MAN`／`OW_FLY_HOVER` 变量；不会飞全回 0 |
| FlyHeight | 现在离地的高度（分米） |
| Swimming、Burrowing、SpiderClimb、BreathesWater | 1 是，0 否 |
| Nonlethal | 累计的非致命伤害 |
| ClimbSpeed | 攀爬速度（尺），0＝没有 |
| Climbing | 1＝正站在只有攀爬者上得去的岩壁、岩架上 |
| Reach | 近战触及（尺），一般 5 |
| LowLight | 昏暗视觉的倍数：1 没有，2 昏暗视觉，4 更好的那种（ForkPnpLowLight 2） |
| ColdProtection、HeatProtection | 天生的防寒、防热等级，0＝没有 |
| NeedsBreath、SeesEthereal、Humanoid | 1 是，0 否：要不要呼吸、看不看得见虚体、是不是类人生物 |
| CreatureType | 生物类型编号：0 类人、1 异怪、2 动物、3 构装、4 龙、5 元素、6 精类、7 巨人、8 魔兽、9 怪物类人、10 泥怪、11 异界、12 植物、13 亡灵、14 虫类 |
| TypeRace | 职业／专长把生物类型改掉后，它算作哪个 `racialtypes` 行（`fork_creaturetype`、`OW_CREATURE_TYPE`）；没改＝-1。`GetRacialType` 仍回原种族 |
| RaceOverlay | 盖在身上的种族（`racialtypes` 行号），−1＝没有 |
| SizeChange | 暂时的体型改变：1 变大、−1 缩小、0 没有 |
| OwnSize | 本来的体型级别（不算暂时改变） |
| HitDice | 生命骰数：角色等级减去怪物职业里不给生命骰的级（`fork_monclass`）。`GetHitDice` 仍回角色等级 |
| CharacterLevel | 角色等级（各职业等级之和） |
| MonsterClass | 怪物职业的职业行号，−1＝没有（PnP 下一次给满种族生命骰的旧角色也算） |
| MonsterClassLevel | 算作有几级怪物职业（旧角色＝满级） |
| Nondetection | 防侦测的难度（11 或 15＋等级），0＝没有 |
| Endurance | 坚忍给相关检定的加值：4 或 0 |
| LanguageClassSkill | 1＝语言技能对这个生物永远是本职（种族 ForkLangClassSkill） |
| LanguageCount | `fork_language` 的语言数（最多 992）；脚本用它代替写死的 18 |
| LanguagesKnown | 会说的语言（位元，只含 `fork_language` 0–30 行；31 行以后用 `OpenWinter.LanguageKnown`）。玩家是自己的；别的生物见 `OW_LANGS`。经典规则全 1 |
| LanguageSpeaking | 平常说的语言：`OW_SPEAK_LANG` 指定的，不然通用语，不然第一种；−1 没有语言 |
| Literate | 1＝识字（只当过野蛮人且没设 `ZH_LANG_LITERATE` 的是文盲） |
| LiedThisRound | 1＝这一轮说过谎（`OpenWinter.Bluff` 或聊天时勾“当谎话说”） |
| CannotLie | 1＝现在不能说谎：身上有 `OW_NO_LIE`（局部整数或效果标签），或站在诚实之域里而且豁免失败（需求 260） |
| LightPercent | 它站的地方的亮度百分比：没有区域改就是 100，0＝全黑，200＝两倍亮（需求 262） |
| LightLevel | 它站的地方的亮度等级：0 黑、1 昏暗、2 明亮（需求 508）。区域整数 OW_LIGHT_LEVEL（0／1／2）说了就用它，没说室外夜里是昏暗、其余明亮；自己带着光（OW_Light 或光照特效）的生物站在明亮里；改亮度的区域在 0% 是黑、50% 以下是昏暗，取最暗的 |
| LifeHidden | 1＝生命迹象与思想被藏住：身上有 `OW_HIDE_LIFE`（局部整数或效果标签）。侦测生命、侦测思想的脚本看到 1 就当它不是活的（需求 264） |
| Desiccation | 现在身上的干枯伤害（普通治疗也会治掉，记的量不超过少掉的生命值） |

`Rule` 的名称：Classic（经典规则，看模块变量）；Rules30（PnP 侧用 3.0 版，经典规则下永远 0）；其余是玩家选项，目前整个程序共用一份：TurnActions、ArmorBonus、PowerAttack、Expertise、CritNoStack、LooseManeuverRecovery；Familiars 是主人的 PnP 子规则「魔宠」（新魔宠用 3.5 的）。其他 PnP 子规则单独关掉的状态还没开放给脚本。 另外，PnP 子规则（PnpRule）的每个名字都能问（需求 173）：Tumble、Spellcraft、Vision、FiveFootStep、WaterDependency、Languages、Grapple、Metamagic、RaceSpeed、ClassSpeed、ArmourSpeed、DomainSlot、Conversion、AdamantineFists、Swimming、Familiars、RestHours、CampaignTime、DamageReduction、SpellSwap（自发施法者 PnP 换法术，第 18 位）、SpellRange（法术射程，第 32 位＝OW_PNP_OFF2 第 0 位）、ComponentPouch（施法材料包，第 56 位，预设关、位设起来才算开）、PartyCarry（第 60 位＝OW_PNP_OFF2 第 28 位，zh 的 W011 带人，这里只留位）、PartyLeadership、KoboldRiteFast、PartyXpFull（队友不稀释击杀经验，第 65 位＝OW_PNP_OFF3 第 1 位，预设关、位设起来才算开）、ArmourDonning（穿脱身甲要时间，第 66 位＝OW_PNP_OFF3 第 2 位，预设关、位设起来才算开；关＝立刻穿脱）、MassiveDamage（巨创致死，第 69 位＝OW_PNP_OFF3 第 5 位，预设关、位设起来才算开）、ExClassAlignment（阵营不符失去职业能力：圣武士、德鲁伊、野蛮人，第 70 位＝OW_PNP_OFF3 第 6 位，预设关、位设起来才算开）、DruidArmour、LanguageExtras（多带队友，第 61 位＝OW_PNP_OFF2 第 29 位，预设关、位设起来才算开）、FormGearRuin（形态变大毁装备，第 59 位，需求 365；58 号别线用作 Climb）、PlaneTraits、CraftXp、CraftCasterLevel、CraftFeat、CraftGold、CraftTime、CraftTools（做手艺没有工具 −2、精制工具 +2，PHB 第 70 页，第 67 位，预设开；需求 619）、TempleRelicIdentify（神殿代鉴定圣物的可选服务，第 68 位，预设关）、Flight、Climb（任何种族的玩家用攀爬技能上岩壁，失败会摔，第 58 位；F8-50）、Maneuvers（战斗动作）、Positioning（位置夹击与掩蔽，还没做，永远照总开关回答）、Aging、Environment（地形与天候，第 19 位）、Survival（饥渴与疲乏，第 20 位）——回这一项现在算不算（经典规则下永远 0；OW_PNP_OFF 关掉的回 0）。以后 PnpRule 新增的名字（例如位面线的 PlaneTraits）自动能问，不用再改这里；引擎还没有那个名字时 OW_Rule(名字, 默认) 回默认值。Familiars 这个名字沿用原来的回答（新魔宠用不用 PnP 表）。 Aging 是 PnP 子规则「年龄」（年龄段调整属性）。 细项（第 33–55 位，存 OW_PNP_OFF2，各自挂在一个大项下，大项关掉时一并算关）：Environment 下 DifficultTerrain、Gravity、ColdAndHeat、Sunlight、ColdWater、DustStorms、Altitude；Survival 下 HungerAndThirst、Fatigue；PlaneTraits 下 PlaneAlignment、PlaneEnergy、PlaneMagic、PlaneHazards、PlaneEncounters；Maneuvers 下 Sunder、Trip、Disarm、BullRushAndOverrun、Charge、FightingDefensively、AidAnother、ShieldBash、Feint。 PnpRule 编号上限 64（`World.PnpRuleLimit`，0–63），`PnpSubRuleTests.EveryPartHasItsOwnNumberWithinTheLimit` 检查不重复、不超出；各线新加编号前先看 `World.PnpRules.cs` 现有的。另：PlayerQuickRebirth（需求 701，第 71 位，缺省关）：玩家角色复生缩短等待。EpicCompromise（第 72 位，缺省开）：传奇法术折衷做法；开＝替身法术可用、仪式不用帮手；关＝照原书。Invisibility（第 73 位＝OW_PNP_OFF3 第 9 位，缺省开）：隐形术与高级隐形术照原版书（隐形加 50% 隐蔽；高级隐形每级 1 轮、攻击不显形）；关＝无冬原版（两者都是攻击即解除的普通隐形，高级隐形另带独立的 50% 隐蔽）。

### 家園（Homes）

玩家住房（`Rules/ForkHomes.cs`）：每个角色一份私人区域实例，服务器拥有全部状态，玩家用径向选单操作（下面〈玩家端的入口〉）。模块只要放一个叫 `ow_home` 的区域当模板（没有放的话用引擎自带的样板，需求 449），其余都在这儿做。

- 家的内容是「整块区域」存下来的（`ObjectSerializer` 的 CAF，压缩后放在 campaign 数据库 `ow_homes` 的 `home` 一列，跟着角色的 UUID 走），不是物件清单；所以摆进去的家具、打开的门都照原样回来。
- 谁的家写在区域局部字符串 OW_HOME_OWNER（角色的 UUID，PersistenceSystem 给的那串）。进去的人对不上就被送回自己开着的家，没开着的送回模块入口。
- 存档时机：离开家时、维护轮扫到没人在家时，以及主人已经离开世界时（`Rules/ForkHomesSystem.cs` 每 20 秒跑一趟 `ForkHomes.Sweep`，靠区域上的 OW_HOME_PLAYERID 替不在线的角色存档）；有人在家时每 3 趟（约 1 分钟）也写出去一次，摆放、收起、转向当下也存，当机最多丢一分钟的变动；OpenWinter.SaveHome 可以随时手动存。
- 存档读不出来（旧版写坏的档、格式变了）时，原档挪到 `home_broken` 一列并告诉玩家一句，不会静悄悄换成空房间：管理员可以从那一列把旧档捞出来。
- 家具走「物品 → placeable → 物品」：背包里 OW_FURN_PLACE 指的物品，由径向选单的「摆放家具」（客户端瞄准，`home-place`）或脚本 `GiveFurniture` 摆出对应的 placeable 并消耗一件（物品栏使用不会自动摆）；摆出来的家具由「收起来」或 `GiveFurniture` 变回物品。**只能在自己的家里摆、收、转**（别人的开放家园里访客动不了主人的家具）；每个家最多 200 件（区域整数局部变数 OW_HOME_LIMIT 可改），位置要在区域范围内、站得住（有行走网格的区域要落在可走的地面上，离别的家具不到 0.4 米放不下）。摆出来时家具的 tag 沿用物品的 tag（物品没设就用 OW_FURN_ 加物品 resref），收起时靠 placeable 上的 OW_FURN_ITEM。
- 重整房间（`ForkHomes.Refurbish`，径向「重整房间」→「是，重整」，请求 `home-refurbish`）：在自己家里、没有别人在时，把所有家具和储物箱里的东西收回背包（背包没有容量限制，不会放不下），关掉旧区域、清掉存档，再按模块**现在**的模板开一间新的。模块换了家模板时，旧家照旧，玩家要换才按这个。
- 战斗中不能进家（`EnterHome`、径向「回家」、拜访都一样，提示「战斗中不能回家」）；在家里随时能离开。
- 首次提示：进游戏时客户端提示家园系统（可勾不再提醒，存在 Settings.Gameplay.HideHomeNotice，属界面线）。服务器仍记 `home_offered`（`home-offered` 请求、`home-state` 的 `offered`），给脚本或别的界面用。
- 拜访：`home-visitable` 回目前向这位玩家开放的玩家名单（家开着、访问等级允许），径向「家」下出现「拜访」；`home-state` 带 `visiting`（站在别人家里），那时「离开家」只把客人送回来时的地方。拜访不能摆、收、转主人的家具。
- 存家时不存跟着主人的随从（佣兵、动物伙伴、魔宠、召唤物；`Master` 有效的生物），否则下次进家会多一份；叫它「留在家里」的（`ForkHomes.Stay`，已离开队伍）照样存。
- 离开家时随从跟主人回原场景：家要关时还站在家里的随从（主人在读取新区域）先等，主人到了就跳到主人身边，不会被关在家里（`ForkHomes.SendFollowersOut`，离开与定时整理都会做；等 2 分钟还没到就送回进家前的位置）。旧存档里多存的随从复制（没「留在家里」标记、家的区域本身也没放的生物）在进家时清掉（`ForkHomes.DropStrayCopies`）。
- 家具上限：默认 200；`fork_homes.2da` 可加选填 `Limit` 列给每种家各自的上限，区域局部变数 OW_HOME_LIMIT 优先。带物品的家具（柜子、箱子）里还有东西时收不起来。
- 回来后站的地方是路上那个 tag 为 OW_HOME_ENTRY 的路标，没有就用第一个路标，再没有就用区域中心。
- 新家会从模板把家具以外的东西原样带来，但如果模块另外放了一个叫 `ow_store` 的 placeable 蓝图（带物品栏的箱子、柜子之类），那么每座新家入口旁会多摆一只，tag 是 OW_HOME_STORE。它属于区域而不属于家具，所以收不进口袋，也跟家具一起存档。模块没有这个蓝图就跳过一次，新家就是一间空房。已经存档的家不会重复摆。
- 这一批函数是 ApiLevel 12（`OpenWinterPlugin.ApiLevel` 跟着加了 1，版本表有那一行）；脚本可以用 `OW_ApiLevel() >= 12` 判断在不在，也可以直接调用看回传（0＝旧引擎）。
- 多房间（`ForkHomes.AddRoom`／`GoToRoom`，径向「家」→「建造家园」→「添建房间」「房间」，请求 `home-addroom`、`home-room`）：在自己家里可以在主房间之外最多再添建 3 间；新房间是模块 `ow_home_room` 区域的另一份拷贝，模块没有这个区域就用玩家家的房型，各房间互不相通，靠径向菜单走来走去。每间房各自存成 campaign 数据库一列（主房间 `home`，添建的 `home_room_1`…`home_room_3`），添建了几间记在 `home_rooms`；没人在的房间由维护轮存好并关掉，再走进去时按存档开。拜访、访问等级、重整房间都只对主房间；添建的房间不对访客开放。`home-state` 多带 `rooms`、`maxRooms`、`room`（现在站在第几间，不在自己家是 −1）。外面的场景（庭院、户外区域）这一版没有。
- 费用与庭院（`ForkHomes.AddYard`）：添建房间要金币（第 N 间 1000×N，模块整数局部变量 OW_HOME_ROOM_COST 可改），庭院另收 2000（OW_HOME_YARD_COST）；金币不够提示、不动。庭院是模块 `ow_home_yard` 区域的拷贝（房间号 9，存在 `home_yard` 一列），模块没有这个区域就不提供庭院；只能从主房间添建，只有一个。有 `ow_home_door` 蓝图时，新房间和主房间之间各摆一扇门（径向选单点门「走过去」，请求 `home-door`）。
- 家具商店（fork_furniture 表，请求 `home-catalog`、`home-buy`）：自己家里径向「家」→「建造家园」→「家具商店」买，金币够就把家具（物品或引擎做的契据）放进背包，再从背包摆。床、灯、制作站用表的 Function 栏接需求 395 的变量。
- 同伴留家（`ForkHomes.Stay`／`Recall`，请求 `home-stay`）：在自己家里点同伴选「留在这里」，它离队站在原地、随房间存档；点它「一起走」带回来。
- 访客开箱：别人家里的箱柜默认只有主人能开，主人在主房间选「对访客开放箱子」（`home-guest-store`）才让访客开。
- 战斗中、30 米内有敌对生物时，进家和拜访都不行（提示「附近有敌人，不能回家」）。
- 玩家端的入口：径向选单的 4 号位（控制／魔宠／变身都没占用时）会多出「Make This Home／Go Home／Leave Home」，客户端自己发 `home-enter`／`home-leave`，状态由 `home-state` 通知（`Requests/HomeRequests.cs`）。脚本不必自己接这一层。

| 函数 | 参数（先压的在前） | 取回 |
|---|---|---|
| `OpenWinter.HasHome` | 生物 | 1 有家，2 没有 |
| `OpenWinter.ClaimHome` | 生物 | 1 刚领到，2 本来就有 |
| `OpenWinter.EnterHome` | 生物 | 家的区域 id（物件），再取回状态：1 进去了，2 没进去（模块里没有 `ow_home` 区域模板，或区域实例建不出来） |
| `OpenWinter.SaveHome` | 生物 | 1 存好了，2 不在自己家（没开着的家或站在别人家） |
| `OpenWinter.LeaveHome` | 生物 | 1 出来了（先存档再送回进家前站的地方），2 本来就不在自己家 |
| `OpenWinter.ForgetHome` | 生物 | 1 删掉了它的家存档、房型和首次提示答案（管理员脚本清理已删的角色用，引擎不会自己调用），2 拒绝：别人还在那个家里 |
| `OpenWinter.GiveFurniture` | 生物、家具（物品或 placeable） | 1 摆好或收起，2 没动（不是 `OW_FURN_` 家具、`OW_FURN_PLACE`／`OW_FURN_ITEM` 指的模板不存在、或不在自己家） |

**家具由主人调整（需求 394）**：玩家只能在**自己的家里**、调**自己的家具**（`ForkHomes.IsFurniture`：摆出来的家具 placeable），不然回 `not-home`／`not-furniture`。调整的是 placeable 自己的状态：位置、朝向，以及基础范围（scope 0）的视觉变换（见〈放置物的视觉变换〉）；全部随家存进 `ow_homes`（家是整块区域存的，不用另外存）。调整立即生效并广播 `visual-transform`；位置、朝向走一般的对象更新。引擎限制（`ForkHomeFurniture`）：缩放（整体、分轴各自）夹在 0.1 到 4；一次请求每轴最多挪 2 米，挪完夹在区域内（边缘留 0.5 米，区域格子是 10 米见方）；「抬高」（`moveZ`，即平移 Z 通道 33）累计夹在 ±2 米；倾斜（X、Y）夹进 −180 到 180。客户端请求（`ClientRequests`，格式都是 JSON）：

| 请求 | 字段 | 做什么 |
|---|---|---|
| `home-furniture-list` | 无 | 回家里所有家具的列表 |
| `look-open` | `{target}`（自己或自己的傭兵／同伴的 id，缺省自己） | 回通知 `look`：`{target,targets:[{id,name}],items:[{slot,id,name,desc,baseItem,modelType,parts,colors,partColors,orig:{parts,colors,partColors},renamed}],body:{appearance,modelType,gender,head,tail,wings,pheno,portrait,portraitId,parts:{BodyPart_*:值},colors:{skin,hair,tattoo1,tattoo2},scale,footstep,soundset},bodyOrig,name,desc,renamed,canEdit}`。只列穿在身上的物品；`modelType` 0 简单 1 分层 2 武器 3 盔甲；盔甲 `parts` 19 项（ArmorModelFields 顺序）、`colors` 6 项、`partColors` 36 项（255＝没设）；武器 `parts`／`colors` 各 3 项 |
| `look-item` | `{target,item,parts?,colors?,partColors?}` | 给目标手上的物品换外观，物品本身（id、属性、堆叠、装备槽）不变；数组里 -1 或没给的项不动；任何一项被拒就全部不改。回 `look-result {ok,reason,skipped}`（reason：disabled／not-held／refused／no-target）再回 `look` |
| `look-body` | `{target,appearance?,gender?,head?,tail?,wings?,pheno?,portrait?,portraitId?,parts?{BodyPart_*},colors?{skin,hair,tattoo1,tattoo2},scale?,footstep?,soundset?}` | 只改给了的栏位；不合的（非部件模型的部件、没有的翅膀…）跳过，名字列在 `look-result.skipped`。scale 走视觉变形 10 |
| `look-name` | `{target,item?,name?,desc?,restore?}` | 改名／描述（item 缺省就改目标本身）；restore 还原。回 `look-result` 再回 `look` |
| `cheat` | `{target,key,value}`（对象 id；值一律文字）。生物 key：`xp（走 SetXP：调低会降级、够了有升级提示） gold lc ge hp ability:0-5 skill:N feat:N(1给/0收) known:职业:法术 flag:plot flag:immortal flag:noprereq（升级时职业与专长先决不挡）`；物品 key：`charges identify(1/0) flag:plot|droppable|cursed|stolen|pickpocketable iprp`（iprp 值＝`type,sub,costTable,costValue,p1,p1v` 用 `;` 连接，整串取代）；`visual:N`（视觉变形通道 10 缩放、11–13 分轴缩放、21–23 旋转、31–33 位移）。 | 回 `cheat-result {ok,reason,log:[{n,target,key,before,after}]}`；reason：disabled／no-target／bad-key／bad-value |
| `cheat-level` | `{target,level}`（1–引擎等级上限） | 把经验值设成该级的门槛（照经验表），走 SetXP：降级真的降，升级仍要自己选 |
| `cheat-undo` | `{n?}` | 还原第 n 条（0 或缺省＝最后一条）；reason：none／gone |
| `cheat-log` | 无 | 只回 `cheat-result`（带日志；每条 `{n,target,key,before,after,beforeText,afterText}`，物品属性那类的两个 Text 是看得懂的属性文字） |
| `cheat-restore` | `{target?}`（不给＝自己） | 立即得到休息完成的全部回复（生命、法术位、能力次数、灵能点、招式、魂能；并跑模块的休息脚本让 PRC8 的计数也回满），不耗时、不限地点；死亡时 reason=dead |
| `cheat-clear` | `{target?}` | 清掉效果、疾病、毒、负向等级；休息也清不掉的（种族自带的永久超自然、unyielding）保留 |
| `cheat-nocost` | `{target?,on?}` | 带 on：开／关这个生物的零消耗（记进作弊记录，可撤销），回 `cheat-result`；不带 on：回通知 `cheat-nocost {target,on}`。开着时不扣：法术位、已准备法术、类法术能力、灵能点、专长次数、歌曲池、招式、传奇法术位、道具充能／每日次数／消耗品、权杖能力、传古能力次数、施法的材料物品与金币经验（付不起也照放；器材和材料包仍要带着）。PRC8 新法术书（NewSpellbook）剩余次数也不减（版本 520；引擎拦它写 `NewSpellbookMem_职业_格` 的较小值）。照收：制造与研发（造物、嫁接、研发传奇法术、传古仪式）、PRC8 脚本自己扣的经验／金币 |
| `cheat-cast` | `{spell,target?,pos?:{x,y,z},cl?}` | 玩家立刻、免费施放（会不会都行），对目标或地点（都不给＝自己）；cl 缺省＝人物等级，PRC8 法术也照（一轮内设 PRC_CASTERLEVEL_OVERRIDE） |
| `cheat-learn` | `{target?,spell,class,forget?}` | 写进该生物那个职业的法术书／已知清单（环级照该职业）；记日志可还原；reason：no-class。PRC8 自己存在别处的清单（祈唤、言灵、招式）不在此列 |
| `cheat-give` | `{target?,resref,count?}`（自己或队友，1–100） | 按蓝图给已鉴定的物品；不记日志 |
| `cheat-item` | `{item}`（自己或队友身上的） | 回通知 `cheat-item {item,name,value,props:[{n,text,temporary,tag}],types:[{type,name,subs}]}` |
| `cheat-itemtype` | `{item,type}` | 回通知 `cheat-itemtype`，格式同 `enchant-type` |
| `cheat-prop` | `{item,add:"type,sub,costTable,costValue,p1,p1v"}` 或 `{item,remove:n}` | 加／删一条属性；加完比原来贵的差额从玩家金币扣（不够 reason=gold，删掉不退）；金币与属性各记一条日志，属性整份记、还原不丢临时时限与标签 |
| `cheat-list` | `{list:"spell"\|"feat"\|"item"\|"creature"\|"area"\|"template"\|"power"\|"invocation"\|"maneuver"\|"vestige"\|"utterance"\|"mystery"\|"runescar"\|"epic"\|"language",search?,source?:"nwn"\|"prc8"\|"ow",group?,level?,page?}` | 回通知 `cheat-list {list,groups:[{key,name,count}],rows:[{id,resref,name,group,source,note}],page,pages,total}`，每页 100。法术组：psionic、invocation、utterance、mystery、maneuver、school:字母、ability；level＝法术固有环级。专长组同升级界面的分类。物品按 baseitems 类型、生物按种族（note＝CR），含游戏能读到的全部蓝图（第一次列要读一遍，之后快） |
| `cheat-systems` | `{target?}` | 回通知 `cheat-systems {target,systems:[{code,name,on,toggle,classes:[{id,name,level}],resources:[{key,name,now,max}],pickLists:[list]}],windows}`。code：psionics invocation maneuver incarnum vestige utterance mystery runescar epic metamagic turning daily pets grafts language；toggle＝有新版开关的系统代码（没有为 ""），on＝新版开着；classes＝该系统全部职业与此生物的级数（0＝没有）；max=-1＝没有上限可显示；windows 同 `prc-window` 能开的 |
| `cheat-know`／`cheat-forget` | `{target?,system,id,class?}`（system＝上面的 pickLists／cheat-list 的清单名） | 直接给／拿掉：不看先决与已知上限，也不占升级要选的名额；记日志（key `know:清单:id:职业`）可还原。reason：bad-value、no-class（祈唤、言灵、秘术、招式要有那类职业；PRC8 灵能异能也要）、off（符文疤新版没开）、full（七处都刻了）。招式给了就备妥且未消耗；契灵＝对自己施放契灵法术（不检定缔约） |
| `cheat-swap` | `{target,a,b,flags?}`（两件都在目标手上，装备栏位种类相同） | 两件的物品属性互换，玩家付互换后两件总价比原来多出的差额（金币不够 reason=gold，种类不同 reason=kind）；flags:true 连诅咒／剧情／偷来的旗标也换。金币、两件的属性、旗标各记一条日志，可一条条还原。回 `cheat-result` |
| `cheat-store` | `{store?}`（只有玩家本人，佣兵不行） | 没给 store：回通知 `cheat-stores {stores:[{id,name,area}]}`（模块里放好的商店；调色盘蓝图的商店不列）；给了 store：为玩家打开那家商店。appraise 没读（引擎没有鉴定检定可开关）。只给单人主机或 DM |
| `transform` | `{target,scale?,scaleX/Y/Z?,rotX/Y/Z?,transX/Y/Z?,reset?}`（生物、物品、放置物） | 走 cheat 的 `visual:N`，所以同样记录、可还原；reset 把各通道改回默认 |
| `cheat-spawn` | `{resref,hostile?,count?}`（1–20） | 需求 687 G：在玩家身旁生生物（单人主机或 DM），hostile 设敌对阵营否则平民阵营；生出来的带局部整数 `OW_CHEAT_SPAWN`；回 `cheat-result`（reason：disabled／bad-value／failed） |
| `cheat-despawn` | 无 | 清掉全部 `cheat-spawn` 生的生物 |
| `cheat-creature` | `{target,action}`（heal／kill／destroy／ai） | 走 DM 动作；destroy 不能用在玩家；reason：no-target／bad-value／failed |
| `cheat-template` | `{target,label}` | `ForkTemplates.Apply`；不给时 reason＝`template:代码`。不进记录、不能还原 |
| `cheat-class` | `{target,class,levels?}` | 直接加该职业等级（自动升级的选法），玩家角色先补到该级经验。不能还原 |
| `cheat-jump` | `{plane}`（位面 id，走位面旅行、无视次元锚）、`{waypoint}`（标签或对象 id）或 `{area}`（resref、标签或 id） | 玩家跳过去（区域：它的路径点或门，没有就中央） |
| `cheat-time` | `{hour?}`（0–23）`{moon?}`（0–7，0 朔 4 望） | 改时间（只往前走）；moon 按整天走到那个月相 |
| `cheat-weather` | `{weather?}`（0 晴 1 雨 2 雪，-1 还原；室内回 failed）`{cold? heat? dust?`（0–5）`altitude?`（0–3）`wind?`（0–6）`lava?`（0–2）`}` | 玩家所在区域；后几项写区域变量（`OW_COLD` 等），0 拿掉。熔岩伤害要含 `ForkLava` 的版本 |
| `cheat-nearby` | 无 | 回通知 `cheat-nearby {objects:[{id,name,kind}]}`：20 米内的生物和放置物（kind＝creature／placeable），近的在前，最多 60 |
| `cheat-areamark` | mark?（water／rail）, on? | 需求 687 补二：给所在区域加上或拿掉 `OW_WATER_ROUTE`／`OW_RAIL_STATION`（加上时把当前位置记进本人已知地点；拿掉时整数、字符串两种写法都拿掉）。一律回通知 `cheat-areamark {area, water, rail}`，不带 mark 只查询；有改动另回 `cheat-result` |
| `cheat-effect` | target?, effect?, rounds?, save? | 需求 687 补三：给生物挂测试用状态（stun、paralyze、sleep、fear、confuse、charm、blind、deaf、silence、slow、entangle、knockdown、petrify、poison、disease、curse、negativelevel、abilitydamage、fatigue、exhausted、sicken、daze）。rounds 缺省 10，0＝永久；save 为真时先过豁免（DC 10＋½玩家等级）。回 `cheat-result`（bad-value、no-target、immune、saved）；不带 effect 回通知 `cheat-effect {effects:[{key,name}]}`。挂上的效果标记为 `OW_CHEAT_EFFECT` |
| `cheat-unlock` | 无 | 需求 687 补三：20 米内的门和容器开锁、陷阱解除；回 `cheat-result` |
| `cheat-mark` | scope?, name?, type?, value?, radius?, target?, clear? | 需求 687 补四：写 `OW_`／`PRC_`／`ZH_` 局部量到本区域、脚下的圈（here，区域脚本圈，缺省 5 米）、物件或模块；不带 value＝拿掉；clear 清掉本台在本区域标的。不带 name 回通知 `cheat-mark {area, pnp, marks:[{scope,name,value,id,radius,x,y}]}` |
| `douse` | target? | 需求 714：扑灭自己或同伴身上的火（`ForkBurning.Douse`） |
| `mimic-list` | 无 | 需求 695：回通知 `mimic-list {able, wearing, heard:[{id,name}]}`（wearing＝正在模仿的对象编号，0 无） |
| `mimic-set` | target | 需求 695：模仿听过的某个生物（0＝恢复自己的嗓音）；回通知 `mimic-list` |
| `cheat-planes` | 无 | 回通知 `cheat-planes {planes:[{id,areas}]}` |
| `cheat-wait` | `{days}`（1–365）或 `{rounds}`（1–14400） | 时钟往前走，持续时间、冷却、按天算的东西照算；休息才回的次数不回（用 cheat-restore） |
| `cheat-craft-finish` | 无 | 进行中的打造、移植、仪式立刻完工（狗头人仪式仍要宝石）；什么都没有回 `none` |
| `cheat-freecraft` | `{on}` | 玩家本人打造不花金钱、经验和空白物（局部整数 `OW_CHEAT_FREECRAFT`） |
| `home-furniture-select` | `object`（家具 id） | 选一件，回它现在的状态（客户端开调整面板用） |
| `home-furniture-adjust` | `object`；选填：`rotateX`、`rotateY`（度，绝对值，倾斜）、`rotateZ`（度，绝对值，朝向，同脚本的 GetFacing）；`scale`（整体）、`scaleX`、`scaleY`、`scaleZ`（分轴，绝对值，和整体相乘）；`moveX`、`moveY`、`moveZ`（米，**相对**现在的位置：X、Y 是区域坐标；Z 是抬高）；`reset`（true＝先把倾斜、缩放、抬高全部归零，位置和朝向不动） | 没写的字段不动；回调整后的状态。每次调整后立刻存家（不用等 confirm）。径向选单对家具有「调整」子环（东西南北各挪 0.25 米、抬高／降低 0.1 米、尺寸小／大／特大、复原），发的就是这个请求。属「立刻生效」的请求（`ClientRequests.ActsAtOnce`） |
| `home-furniture-confirm` | 无 | 立刻存家（离开家时本来也会存） |

回应都是通知 `home-furniture`（只发给这个玩家）：`{ ok, reason, piece }`；`list` 请求回 `{ ok, reason, list }`。`reason` 为空或 `not-home`／`not-furniture`。`piece`：`{ id, tag, name, position:[x,y,z], facing, rotateX, rotateY, scale, scaleX, scaleY, scaleZ, lift }`（`lift` ＝平移 Z）。选中的框、手柄、拖动都是客户端的事；每次调整一条 `adjust` 请求，拖动时请客户端自己节流。

### 放置物的视觉变换、分轴缩放（需求 394）

- **区域文件（GIT）读写**：放置物的视觉变换（只有基础范围 scope 0）存在 GIT 放置物结构里。仓库里没有 NWN:EE 对这组字段的记录，所以字段名是**我们自己的**平铺浮点数：`OwScale`（整体缩放，通道 10）、`OwScaleX`／`OwScaleY`／`OwScaleZ`（分轴缩放，通道 11–13）、`OwRotateX`／`OwRotateY`／`OwRotateZ`（度，通道 21–23）、`OwTranslateX`／`OwTranslateY`／`OwTranslateZ`（米，通道 31–33）。字段不写＝该通道的默认值（缩放 1，其余 0）；没有这些字段的区域读写都跟以前一样。读出后与脚本的 `GetObjectVisualTransform`／`SetObjectVisualTransform` 是同一张表；存的是各通道当前（渐变结束时）的值。放置物结构里别的不认得的字段原样保留。运行中新进区域的放置物（如摆出来的家具）带着变换时，`AreaStateSync` 会广播 `visual-transform`，玩家进区域时本来就会补发。
- **分轴缩放通道**：OW_SCALE_X＝11、OW_SCALE_Y＝12、OW_SCALE_Z＝13（`ow_inc.nss` 里的常量，传给 `SetObjectVisualTransform` 的 `nTransform`），默认 1，**和整体缩放（10）相乘**。随既有的 `visual-transform` 通知发给客户端（`transform` 取 11／12／13）。客户端要认这三个通道，模型最终缩放＝`scale(10) × (scaleX, scaleY, scaleZ)`；ObjectFx 的 `VisualPose` 目前只有一个整体缩放，要加三个分量（默认 1）。NWN:EE 线协议（`VisualTransformData`）没有分轴，通过桥接连上去的原版客户端只看得到整体缩放。
- 翻转：上下颠倒或侧翻用旋转 X／Y 180 度；**不做镜像**（使用者决定）。

### 可坐的放置物（需求 394）

放置物本地变量（工具集变量面板可设）。设了 OW_SIT 的放置物被「使用」（点它或 `ActionInteractObject`）＝走到旁边坐下，不用脚本；已坐在上面的再点一次、或自己走开（玩家下别的命令）＝站起来。一个座位同时一个人。下面任何一个变量有设，`ActionSit` 也照它的位置、朝向和动画坐。

| 变量（登记在〈变量：公开〉） | 意思 |
|---|---|
| OW_SIT | 非 0＝使用这个放置物就坐下（整数） |
| OW_SIT_X、OW_SIT_Y、OW_SIT_Z | 座位相对放置物的位置（浮点，米；在放置物自己的坐标系里，随它的朝向转）。没设＝放置物的位置 |
| OW_SIT_FACE | 坐的人的朝向，加在放置物朝向上（度，默认 180，即背向放置物的朝向，原来的行为） |
| OW_SIT_ANIM | 字符串：`chair`（坐椅，ANIMATION_LOOPING_SIT_CHAIR＝6，默认）、`ground`（地坐，SIT_CROSS＝7）、`lie`（躺，DEAD_BACK＝17，床用，躺下的位置和朝向用上面的偏移和 OW_SIT_FACE）。站起来的落点：先回到坐下前站的地方（离座位 0.05–3 米内）；不知道那里（读档后）时：`chair` 在座位正北 0.6 米（原版量到的）、`ground` 在坐的人面前 0.6 米、`lie` 在坐的人右手边 1 米（下床） |
| OW_ON_SIT | NWNX_Events 事件（不分 BEFORE／AFTER，订阅名就是这个）：坐下、站起各一次；OBJECT_SELF＝放置物；`GetEventData`：`STATE`（1 坐下，2 站起）、`SITTER`（坐的人，`OBJECT` 同）、`KIND`（chair／ground／lie） |

### 家具的功能（需求 395）

放置物（家园家具就是一般放置物）本地变量，工具集变量面板可设；不碰家园代码，任何放置物都能用。「使用」＝点它或 `ActionInteractObject`／`ActionUseObject`。

| 变量 | 意思 |
|---|---|
| OW_REST | 非 0（整数）＝床。使用它：走到旁边，躺下（默认 `lie` 动画；`OW_SIT_ANIM`、`OW_SIT_X/Y/Z`、`OW_SIT_FACE` 照 394 的座位设定），然后照休息钮的规则休息（`RestAction`：战斗中或旁边有敌人拒绝、禁休息区拒绝、`restduration.2da` 时长、结束回复、模块的 OnPlayerRest 事件、PnP 的休息时数照 `PnpRule`），休完或取消就起身；躺着再点一次＝取消并起身。一张床同时一个人。设了 `OW_REST` 的放置物，`OW_SIT` 不再另外坐下（以休息为准）。NPC 使用＝立刻休完。 |
| OW_CRAFT | 制作站种类（整数，或字符串如 `forge`）。使用它：给使用者发通知 `craft-open`，数据 `{object: 放置物 id, kind: 种类（字符串）}`，客户端／K2 的制作窗口据此打开；引擎不自己开窗口、不检查技能。 |
| OW_LIGHT | 非 0（整数）＝电灯开关。使用它：切换亮灭（`Placeable.Illuminated`，同 `SetPlaceableIllumination`，且不管 placeables.2da 有没有灯色），发通知 `furniture-light` `{object, on, color, radius}` 并重发 `area-recompute-lighting`（`{placeables:[{id,on}]}`）。**状态存在区域**：区域字符串变量 `OW_LIGHTS_OFF`＝关着的灯，以 `\|` 分隔，每条是 `标签@X,Y,Z`（位置取到 0.01），整区存档（家园）带着走；放置物进区域时（载入、摆放）照这张表还原亮灭，玩家进区域时补发关着的灯与有颜色／半径的灯。没有变量的放置物照旧。 |
| OW_LIGHT_COLOR、OW_LIGHT_RADIUS | 选填（整数颜色、浮点半径）：原样放进 `furniture-light` 通知，给客户端画灯光；引擎不另外使用。 |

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
| DispelDC | 驱散这个法术的检定要达到的难度：11＋施法者等级＋物品整数变量 OW_DISPEL_DC（接口 324，同生物上的 292） |

- 限制：还没有画面显示；临时属性的剩余时间目前不随存档保存（读档后变永久，是原有的缺口）。
- 驱散物品上的法术：脚本逐个取 DispelDC（或 CasterLevel 自己算），d20＋驱散者施法者等级达到就 `ItemSpellRemove`。
- 解除缓冲施在物品上（接口 324）：物品整数变量 OW_DISPEL_DC（如 5）加进每个法术的 DispelDC；OW_DISPEL_LAST＝法术行号，那个法术在清单里排最后（“第几个”照这个顺序），按顺序检定就最后才轮到它。两个变量随物品存档。引擎自己不对物品做驱散检定（EffectDispelMagic* 只作用于效果），要由驱散脚本照上面做。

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
- 事件：OW_ON_SPELL_EMITTER（法术要走发出者之前，可跳过＝照常从施法者放、不扣个数）、OW_ON_SPELL_EMITTER_END（用完、到期、消失、清除、被取代、超出距离）、OW_ON_HELD_CHARGE（握着的法术要放出，可跳过＝继续握着）。
- 限制：握着的电荷没有时限，休息不清；远程接触攻击的检定仍由施法者掷。

### 长施法时间（LongCast）

3.5《玩家手册》第 10 章：施法时间以分钟、小时计的法术。只在 PnP 生效，经典规则照原来的秒数。资料表 fork_casttime（见“资料表”）列出法术或专长与秒数。例：造粮术（Create Food and Water，PHB p.214）10 分钟＝一列 Spell 填它的 spells.2da 列号、Seconds 600、Skip 1；这时不必再把 spells.2da 的 ConjTime 拉长。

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
- 按生物类型挡（接口 524，PHB 反生命护罩 p.199：挡动物、异怪、龙、妖精、巨人、类人生物、魔兽、类人怪、软泥、植物、蠕虫）：OW_Ward 之后呼叫 OW_WardTypes(拥有者, 标签, 类型)，类型名用 Humanoid、Aberration、Animal、Construct、Dragon、Elemental、Fey、Giant、MagicalBeast、MonstrousHumanoid、Ooze、Outsider、Plant、Undead、Vermin，`;` 隔开；写 Living 就是除构装、元素、外来者、不死以外的所有活物；空＝不限。类型和别的条件一起算（都符合才挡）。反生命护罩施法者往前走把生物往外挤、护罩里的生物被挤出去，引擎不做强制位移（范围本来就不挡已经在里面的）；施法者攻击护罩里的生物不破坏护罩，是脚本的事。
- 存在拥有者的局部变量里（OW_WARD_TAGS、OW_WARD_ 接标签），随存档保留；拥有者要活着。

### 着迷与不适（Condition）

PHB 3.5 词汇表的着迷（fascinated）与不适（sickened），用游戏原有效果组成，引擎认得出来：

- OW_EffectSickened()：攻击、武器伤害、豁免、技能 −2（攻击减值、DAMAGE_TYPE_BASE_WEAPON 伤害减值、全豁免减值、全技能减值连在一起）；PnP 下属性检定也 −2（对抗力量、擒抱、先攻、游泳、溺水）。
- OW_EffectShaken()（战栗，ApiLevel 141）：攻击、豁免、技能 −2，PnP 下属性检定也 −2（引擎自己掷的属性检定与 OW_AbilityCheckRoll 都扣）。状态名 OW_CONDITION_SHAKEN（OW_HasCondition、OW_EndCondition 认得）；引擎自己的恐惧（Frighten、专长命中的战栗）做出一样的标记效果；旧脚本打 ZH_Shaken 标签的效果也算战栗，不会扣两次。
- OW_EffectFascinated(难度, 豁免)：不能行动（目眩）、聆听与侦察 −4。PnP 下明显威胁立刻结束：被攻击（命中与否）、受到伤害、被着迷法术以外的敌意法术指向；可能的威胁：每秒检查，敌对生物新进入 30 尺内，给一次新的豁免（有给难度才有；天然 20 必过、1 必失败）。结束时发 OW_ON_FASCINATION_END。盟友摇醒：脚本用 OW_EndCondition。
- OW_EffectCalmed()：心神安定（《龙族大全》p.89–98 平静灵光等）：不能攻击（还能格挡、挡箭）、不能施放敌意法术（spells.2da HostileSetting＝1）；被攻击、受到伤害、被平静法术以外的敌意法术指向就结束（两种规则都一样），结束时发 OW_ON_CALM_END（REASON、BY）。效果本身只是心灵效果画面，免疫心灵效果的由脚本自己判定。
- OW_EffectCurse(效果)（ApiLevel 272）：把效果标成「诅咒」给移除诅咒认，效果本身不变（麻痹仍是麻痹，移除麻痹、自由行动照样对它起作用）。标签是 OW_CURSE（纯标签，不是变量），会换掉效果原有的标签。移除诅咒（nw_s0_remeffect，已改）除了游戏自己的诅咒效果，也拿掉带这个标签的效果；超自然效果驱散不掉，移除诅咒拿得掉。`OW_GetIsCurseEffect(效果)`：游戏自己的诅咒或带这个标签就是 TRUE。例：贝诺巫妖之触的麻痹 `OW_EffectCurse(SupernaturalEffect(EffectParalyze()))`。
- OW_SizeChange(生物, 级数, 秒, 施放者, 施法者等级)（需求 537，OpenWinter.SizeChange 的包装，无新 ApiLevel）：级数 +1 变大、−1 缩小；施放者与施法者等级选填（解除魔法照这个等级检定）。回 OW_SIZE_DONE（1）、OW_SIZE_NOT_APPLICABLE（2）、OW_SIZE_CANCELLED（3，抵消了相反的改变），旧引擎回 0。
- OW_GetLinkedCrystal(主人)／OW_JumpToCrystal(主人)（需求 548，ApiLevel 279）：见 ApiLevel 279 一行；灵晶传送用这两个（连着才传，距离与留在别处的规矩同需求 518）。
- 法术、施法者等级、创造者照法术脚本的效果；整个连结一起拿掉。免疫目眩（心灵效果）就免疫着迷。
- 经典规则：只有游戏原有效果（目眩、各项减值），引擎不另外结束着迷、属性检定不另扣。旧引擎上 OW_MarkCondition 原样传回效果。
- 其他状态也可以用 OW_MarkCondition 自己组、OW_HasCondition 查，但引擎只认 FASCINATED、SICKENED、CALMED 的规则。

### 同类加值不叠加（需求 76，ApiLevel 162）

3.5《玩家手册》p.171「综合魔法效果」：同一数值上，同一种类型的加值只取最大一个；不同类型相加；闪避、情境加值（和没有类型的）来自不同来源时相加；罚值相加。只在 PnP 规则下，经典规则、旧存档都与以前一样。

- 第一批管能力值、豁免、技能、攻击；第二批（ApiLevel 163）管护甲等级、伤害、速度、临时生命。护甲等级只处理游戏五种以外的类型（五种本来就分开），伤害按伤害种类分开，速度按百分比，临时生命同一法术取最高。法术效果、物品属性、Grant（OW_Grant）三边放进同一个池，同类型取最大，再进上限。
- 给效果标类型：OW_EffectBonusType(eEffect, "insight")（效果连结里每一个都标）。不是书里的类型原样传回效果。标记放在效果的第 4 个字符串（OW_BT），所以一个效果不能同时标状态和类型（罚值本来也不用）。
- 不想改脚本：在 fork_bonus_type.2da 填法术的类型（Spell Type 选填 Stat）。表里没有的法术照旧，所以可以分批填。
- 物品：itempropdef.2da 加选填列 ForkBonusType。没有就是增强，开了装备同类取最高（RulesToggles.PnpItemNoStack）才分类型；生物皮肤、生物武器栏位的属性不动。 规则开关名 HasteNoDoubleCast（RulesToggles.HasteNoDoubleCast，W009）：疾速术不加快施法，即使在经典规则下，用 OW_Info 问。
- 有 NWNX NoStack 规则的那一类（能力、技能、豁免、攻击）仍由它管，引擎的类型池不介入。
- 同一来源（同一个法术、同一件物品）在“可相加”的类型（闪避、情境、无类型）里只算一次。

### 自订大小的区域效果（ShapeAreaOfEffect）

vfx_persistent.2da 的区域效果大小形状固定；PHB 3.5 各法术的“区域”照原书尺寸时，脚本先把 EffectAreaOfEffect 交给 OW_ShapeAreaOfEffect 再施加：

- 单位是米（原书的尺用 FeetToMeters）。圆：尺寸＝半径。长方形：尺寸＝面向方向的长、宽＝横向的宽。一组方格：尺寸＝方格边长，方格写成 `x,y;x,y`，以方格为单位从中心算起，x 沿面向、y 横向（尖石术 3 级：`0,0;1,0;2,0` 或任意排法，每格 20 尺）。
- 圆照原本以立体距离算；长方形与方格只看平面。方格区域的半径（GetAoEObjectRadius 以外，按距离检查的地方）取能盖住所有方格的圆。
- 尺寸记在效果的第 4 个字符串（OW_SHAPE），建立区域物件时才套用；扩大法术照样再放大两倍。
- 画面仍是该列原本的视觉效果（客户端把方格区域画成盖住它的圆）。
- 经典规则：照旧用表上的固定区域。旧引擎或尺寸为 0：效果原样传回。

- 需求 432 项 4（任意半径的区域，复仇风暴 360 尺＝109.728 米的云）：ow_inc 的 OW_AreaOfEffectRadius(效果, 半径米)＝圆形的自订大小，没有半径上限。云下挡远程武器攻击：区域物件造出来后在它上面设整数 OW_WIND_ZONE 为 −1（接口 327 已有），攻击线穿过这个区域的远程武器攻击就失手。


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

- 用 ApplyEffectAtLocation 放在某处就不动；用 ApplyEffectToObject 放在自愿的生物或物件上就跟着走（地上的物品被人收进背包，区域就结束）。
- 罩里的目标受到伤害时，伤害来源站在罩外才算：先过目标自己的免疫、抗性、伤害减免，剩下的从共用吸收量扣，扣到 0 为止，多的照常伤害。来源在罩里、或没有来源（无效物件），不吸收。罩里的人往外打不受影响。
- 吸收量用完或时间到，区域就结束（挂在生物上的效果一起移除）。查剩多少：OW_AreaOfEffectAbsorbLeft。
- 吸收量记在效果的第 4 个字符串（OW_ABSORB，跟其他标记用 ~ 隔开）；挂在物件上的会随着扣减更新效果上的数字，存档读回时接着剩下的算。放在地点上的区域随区域存档（区域效果清单里带着它自己的效果与剩下的吸收量），读档后在原地、照剩下的时间与吸收量放回。
- 经典规则：照同一套。旧引擎或吸收量 0：效果原样传回。

### 不能说谎与诚实之域（OW_NO_LIE、TruthAreaOfEffect）

需求 260。PHB 诚实之域、《Complete Psionic》同名异能：区域里意志豁免失败的不能故意说谎，可以不回答或避重就轻；之后走进来的也要豁免，离开就恢复。两套规则都算。

- 不能说谎的标记：生物局部整数 OW_NO_LIE 不为 0，或身上有标签以 OW_NO_LIE 开头的效果（效果没了就恢复）。
- 不能说谎的生物：OW_Bluff 不掷骰直接失败（回 0），不记“这一轮说过谎”，也不记被识破；玩家在聊天勾“当谎话说”的那句不会说出去，他自己收到“你现在无法说谎。”
- 脚本问：OW_CreatureInfo(生物, "CannotLie")。对话的说谎选项用它当出现条件（或标出来）。
- 诚实之域：先把 EffectAreaOfEffect 交给 OW_TruthAreaOfEffect(效果, 难度, 豁免, 豁免类型) 再施加（可以跟 OW_ShapeAreaOfEffect 等一起用）。区域出现时站在里面的、之后走进来的，各掷一次豁免（对抗区域的制造者）；失败的在里面时不能说谎，玩家会收到一句提示；离开就恢复，再进来重新豁免。区域自己的进入／离开脚本照常跑（在豁免之后）。
- OW_TruthZoneHolds(区域, 生物)：这个区域有没有困住它。
- 标记记在效果的第 4 个字符串（OW_TRUTH:难度,豁免,豁免类型）；谁过了谁没过不进存档，读档后第一次用到时重新豁免。
- 没做：法术抗力检定（引擎不替区域掷，要的话脚本在进入脚本里自己用 ResistSpell 再给 OW_NO_LIE 标签的效果）。

### 区域亮度（LightAreaOfEffect、AreaLight）

需求 262。XPH 操控光亮：把一块地方调暗或调亮，每 5% 一级。两套规则都算。

- 先把 EffectAreaOfEffect 交给 OW_LightAreaOfEffect(效果, 百分比) 再施加：0＝全黑，100＝不变，200＝两倍亮。放出来以后用 OW_AreaLight(区域, 百分比) 改（−1＝取消），存档跟着区域的效果走。
- 站在里面的生物：
  - 50% 以下：要靠光看的观察者只能在原视距 × 百分比的距离内看到它；0% 完全看不到（昏暗视觉没用）。黑暗视觉照它自己的距离看得到，盲视、听觉不受影响。
  - 每调暗 25% 躲藏 +1，最多 +4。
  - 0% 时攻击它的人如果黑暗视觉、盲视都够不到，当作看不见目标（跟隐形一样的失手与失去敏捷）。
  - 150% 以上：被看到的距离乘同样比例，最多两倍。
- 几个区域重叠：有调暗的取最暗的，否则取最亮的。
- 脚本问：OW_LightAt(区域, 位置)、OW_CreatureInfo(生物, "LightPercent", 100)。
- 客户端：改亮度时发通知 aoe-light（见 NOTIFY.md）；画面实际变暗变亮要客户端那边接，目前还没接。
- 原书写 200% 只维持 1 轮：时间由脚本管（到时候 OW_AreaLight 调回去）。

### 只对一个观看者换外观（SeenAs，OW_SetAppearanceFor）

需求 263。XPH 伪造感觉：目标的一种感官感觉到的细节被换掉，每轮可以再换；大小最多增减一半。两套规则都算。

- OW_SetAppearanceFor(观看者, 东西, 外观行号, 名字, 大小百分比, 开关)：东西是生物、可放置物或门。外观行号是 appearance.2da／placeables.2da／doortypes.2da 的行；大小只对生物（50–150）；开关只对门与可放置物。东西本身不变，别人看到的也不变。
- 观看者是玩家：马上重发那个东西给他（换外观、名字、大小、开关），之后的更新也维持；名字走跟 NWNX_Player_SetCreatureNameOverride 同一条通道。
- 观看者不是玩家：只有下面的查询会变，引擎的 AI 不会因此改变行为，要骗 NPC 由脚本看查询结果决定。
- 再调一次就是换；四项都给“原样”或 OW_SeenAsClear 就清掉。OW_SeenAsWhat、OW_SeenAsName 查它现在以为的样子。
- 不进存档（跟 NWNX 的每玩家外观一样），观看者或东西消失就清掉。
- 没做：声音、气味、触觉这些感官的替换，引擎没有对应的每人通道。

### 藏住生命迹象与效果结束脚本（OW_HIDE_LIFE、OW_EFFECT_END_）

需求 264。XPH 暂缓生命：假死期间侦测生命、侦测思想的异能看不出你是活的；被解除也会醒。两套规则都算。

- 标记：生物局部整数 OW_HIDE_LIFE 不为 0，或身上有标签以 OW_HIDE_LIFE 开头的效果。OW_CreatureInfo(生物, "LifeHidden") 回 1。引擎自己没有侦测生命／思想的感官，所以由那些异能的脚本问这一项、跳过回 1 的。
- 效果结束脚本（任何物件、任何标签都能用）：物件的局部字符串 OW_EFFECT_END_<标签> 写脚本名（OW_EffectEndScript(物件, 标签, 脚本)）。它身上最后一个带这个标签的效果消失时，在它身上跑这个脚本——时间到、被解除魔法驱散、脚本移除都算。跑之前引擎把它的局部整数 OW_EFFECT_END_EARLY 设成 1（提早结束）或 0（时间到）。
- 假死效果用一般的魔法效果（子类型魔法）加标签，解除魔法就能驱散它，然后跑醒来的脚本。
- 受伤 4 轮后醒、主动解除 10 轮后恢复：时间由脚本管。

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

### 常驻灵光、限距离真知、两点之间的区域效果

接口 156（《龙族大全》p.89–98：威慑灵光、平静灵光、勇气灵光、明视、亵渎爆发）。

- 常驻灵光：fork_aura（Feat Aoe Feet Enter Heartbeat Exit Pnp）每列一种。有 Feat 专长的生物，引擎每秒检查，让它身上一直挂着 vfx_persistent 第 Aoe 列的区域效果（超自然、永久，跟着生物走），半径 Feet 尺（圆形）；生物的 OW_AURA_FEET_列号（尺）优先（威慑灵光半径由龙自选）。三个脚本空着就用 vfx_persistent 那列的；心跳脚本就是“每轮”。读档、换区域、休息、复活、被驱散后自动补回；死亡或失去专长就拿掉；半径改了就换一个新的。效果标签 OW_AURA_列号_尺数。Pnp＝1 只在 PnP 规则。脚本找灵光物件：OW_AuraAreaOfEffect；查半径：OW_AuraFeet。表引擎不附，由加专长的线填。
- 限距离真知（明视：30 尺内真知，还能识破一般伪装）：生物的局部整数 OW_TRUESIGHT（尺），或它身上标签为 OW_TRUESIGHT_尺数 的效果（效果没了就没了）。范围内跟有真知一样：看得见隐形、魔法黑暗里的、躲藏的。伪装技能的伪装由脚本问 OW_SeesTrueForm（真知效果或限距离真知够得到＝识破）。
- 两点之间：OW_AreaOfEffectBetween(区域, 起点, 终点, 标签开头, 第几个) 列出直线穿过的区域效果（力场墙、虹光墙等，按标签筛），脚本自己决定穿过或摧毁（DestroyObject）。
- 经典规则：常驻灵光照表（Pnp＝0 的列）、限距离真知与两点之间照同一套；资料端不设就是没有。

### 气势投射与识破过唬骗的人（需求 278）

只在 PnP 规则。识破过气势投射剑圣唬骗的生物（见 OpenWinter.SawThrough），对这个剑圣的唬骗、交涉、收集情报、威吓有 +10：唬骗对抗与佯攻时算进对抗里，其他对着它做的这四种检定算作剑圣减 10（OpenWinter 的技能检定问法、引擎的对人检定都算）。恢复信任后取消。佯攻失败不会自动记识破，要记的由脚本记。

### 剑圣破誓与赎罪

接口 160（《完美战士》p.50–51 前剑圣；PHB 赎罪术）。只在 PnP 规则：

- 破誓：引擎每秒检查，剑圣（有独门兵器专长）不再守序就破誓；把浸透过的独门兵器（或装着它的袋子）给人、卖掉也破誓。破誓记在生物（和皮肤）的 OW_KENSAI_BROKEN＝1，随角色存档，换模组也带着。违背服务誓言是角色扮演，脚本判定后用 OW_KensaiBreakOath。
- 兵器离手：自己把独门兵器给人（GIVEN）、卖给商店（SOLD）、丢在地上（DROPPED）、放进容器（STORED）时，先发 NWNX 事件 OW_ON_KENSAI_FORSAKE（对象＝剑圣；ITEM、HOW、TO），跳过就不算。GIVEN、SOLD 没被跳过就破誓；DROPPED、STORED 只发事件，要算放弃由脚本 OW_KensaiBreakOath。被偷、死后掉落、被缴械、武器被摧毁都不算（原书：为誓言毁掉的武器不算违誓）。
- 破誓后：所有剑圣能力失效（独门兵器、气势投射、承受、气势战主等），不能再升剑圣等级（升级检查列出原因）。破誓与恢复都发 NWNX 事件 OW_ON_KENSAI_OATH（REASON＝ALIGNMENT／FORSAKE／SCRIPT／ATONED，ITEM），玩家收到一行提示。
- 赎罪：spells.2da Label 含 Atonement 的法术（PRC 的赎罪术）落在破誓剑圣身上，施法者是生物时要跟剑圣同阵营，就解除；脚本也可用 OW_KensaiAtone。赎罪时还不守序的，先记 OW_KENSAI_ATONED＝1，这段期间不再判破誓，回到守序就恢复能力（记号清掉）。放弃兵器的剑圣赎罪后可以浸透新的独门兵器。
- 经典规则：照旧只看阵营，不守序失效、回到守序恢复；不记破誓、不发事件。现有角色没有记号＝没破誓。

### 灵能生物的负向等级、能量爪、坚定感知、抑能力场

接口 175（XPH 第 4 章“负向等级”、心灵抹除、能量爪、坚定感知）：

- 负向等级（只在 PnP）：灵能生物身上每个负向等级，让它失去一个“能显现的最高环”的已知异能，最大能量点同时少那个异能的点数（2×环级−1，或 fork_powers 的 Cost）；负向等级解除就回来。挑法：环级高的先、同环里 spells.2da 列号大的先，所有显现职业（学会的、职业给的、当作某职业的）合在一起挑。被拿走的异能不能显现。心灵抹除脚本只要给负向等级。脚本可用 OW_PsionicPowerLost 问某个异能现在是不是被拿走了。
- 能量爪（两套规则）：生物身上标签 OW_ENERGY_STRIKE_伤害类型（冷 32、电 256、火 128……）的效果，让它的天生武器（生物武器）每次命中多 1d6 该能量，重击再多 1d10（×3 武器 2d10、×4 武器 3d10，依此类推），不随重击倍数相乘。有好几个这种效果时只算最新的（新的显现取代旧的）。武器物品本身的局部整数 OW_ENERGY_STRIKE＝伤害类型，也让那件武器（不限天生）这样加伤。
- 坚定感知（两套规则）：生物局部整数 OW_STEADFAST_SIGHT 不为 0，或身上有标签以 OW_STEADFAST_SIGHT 开头的效果：对幻影与幻觉免疫——隐形（不含魔法黑暗）挡不住它，幻术法术（spells.2da School＝I：朦胧术、移位术）给的隐蔽对它没有失误率。引擎不认得的幻影（镜影术的分身）由脚本用 OW_SteadfastSight 判断。Spot、Search 的 +6 由脚本用技能效果给。
- 增幅两种花法让玩家分点数：已有（Augment2，法术书请求 psi-augment 的 second，见“灵能点、灵能集中、显现选项”）。
- 抑能力场（接口 195，XPH 抑能术；只在 PnP，经典规则不动模组自己的脚本）：力场的区域脚本在进出时给生物写／清局部整数 OW_PSI_STATIC_DC（意志豁免难度）与局部物件 OW_PSI_STATIC_BY（力场的来源）。难度大于 0 而显现者不是来源时，每次显现（排队施放在扣点那一刻，迅捷／立即灵能当场）先作一次意志豁免；失败这次多花 4 点。付不出、或加上 4 点超过显现者等级，就显现失败、一点不扣（法术失败事件原因 0，玩家看到提示）。力场重叠不叠加：只有一个难度、一次附加费。

- 真知术／识破隐形看穿狡诈魔法者的隐形（接口 104，只在 PnP）：识破隐形、真知术都是预言法术，对身上的隐形法术全是“有狡诈魔法的施法者”施的目标，要过 d20＋看的人的施法者等级 对 15＋隐形施法者等级，没过就仍看不见；每个效果对每个目标只掷一次。隐形里有一道不是狡诈魔法者施的（或本人自己的）就照旧看穿。接在 `ForkNondetection.Sees`。

### 多目标施法（CastTarget）

灼热射线的几道射线分给 30 尺内不同目标（PHB 3.5 第 274 页），《完全奥术》分裂射线多出的那道、连锁法术的次要目标，由施法者自己挑。只在 PnP 规则下有。

- 玩家的施法请求（客户端 `cast-spell`）可带 `targets`：第一个目标之外的物件号清单。脚本在下令施法前用 OW_QueueCastTarget 逐个指定，这次施法开始时取走。
- 施法开始时检查：要跟施法者在同一区域、不能是物品，最多 16 个；跟这次施法一起记下（施法号）。
- 法术脚本用 OW_CastTarget(施法号, n, 尺) 取第 n 道射线或次要目标：清单里第 n 个；清单不够（玩家按 Esc＝其余都打第一个）、那个不在或死了、离第一个目标超过给的尺数，就是第一个目标。空清单也算有给。
- 没给清单：OW_CastTarget 回无效物件、OW_CastTargetCount 回 −1，脚本照旧自己挑（首要目标，死了换 30 尺内下一个敌人）。经典规则一律不记清单。
- 还没做：客户端选完第一个目标后继续点选的介面；目前只有请求字段与脚本指定。

### 施法前检查（PreCast）

引擎自己做 3.5 的施法前检查，不 include PRC（x2_inc_spellhook 的 X2PreSpellCastCode）的新法术脚本也照样有。只在 PnP 规则下有；模块整数 OW_PRECAST_OFF = 1 关掉（保留 PRC 那份的模块用）。擒抱中也不能施放施法时间超过一个标准动作的法术（fork_casttime 的秒数大于 6），一开始就拒绝（reason `grappledslow`，提示「你被擒抱住，无法施展施法时间超过一个标准动作的法术」），法术和施法位都留着，不算失败（需求 141；不照书补回时改成不施放，ApiLevel 144）。

- 时机：引导结束、反制与其他失败之后、花掉法术位之前；物品（卷轴、魔杖自带成分）与假施法不问。
- 擒抱（本引擎的擒抱任一方，或 PRC8 的 IsGrappled；PHB 3.5 第 156 页）：有姿势成分的法术不能施放，除非加了法术定身；其余要专注检定 DC 20＋法术环级。失败＝失去法术。施法时间超过一个标准动作的限制还没做。
- 昂贵成分（fork_spellcomp；PHB 3.5 第 174 页）：要有那么多金币与经验，经验不能扣到掉级；不够＝不施放、法术位留着。施放了就扣掉。classes.2da ForkCompToXP＝n 的职业（眼魔法师不带材料）不付金币，改付金额÷n（至少 1）的经验，法术自己的经验成分照付；OW_GetComponentCost 可问。
- 谁要付（需求 331）：只有玩家、玩家操纵的生物、玩家的随从（henchman）付昂贵成分、要法器、要材料包；怪物、NPC、召唤物视为自备（原书假设 NPC 有）。模块整数 OW_PRECAST_PAYERS＝1＝所有施法者都付；生物整数 OW_PRECAST_PAYS＝1 一定付、-1 一定不付（压过前两者）。C# `ForkPreCast.Pays`。
- 变动金额（需求 331）：fork_spellcomp 可加 Per PerGold PerXP MinXP 四栏。Per＝1：每个目标生物的生命骰（总等级）加 PerGold 金币、PerXP 经验；Per＝2：每个“单位”加，单位是施法者整数 OW_COMP_UNITS（脚本或对话在施法前设，例如圣居驻留法术的环级、操纵死尸的生命骰、星界投射多带的人数；付完就清掉）。Gold、XP 栏仍是固定部分。MinXP：有经验成本时至少这么多（拟象 1000）。C# `ForkPreCast.Cost(w, spell, class, caster, target)`、`SpellTable.ComponentScale`。
- 法器（需求 331）：fork_spellcomp 的 Focus 栏＝物品 tag 或蓝图名；付成分的施法者背包或身上要有，不消耗；没有＝不施放、法术位留着（原因 "focus"）。C# `ForkPreCast.HasFocus`、`SpellTable.ComponentFocus`。
- 施法材料包（需求 331）：PnP 子规则 `PnpRule.ComponentPouch`（第 56 位＝OW_PNP_OFF2 第 24 位），**预设开、位设起来才算关**（需求 444 改：之前是预设关、位设起来才算开；旧存档里选过它的位现在变成「不玩」，没选过的变成玩，不再特别照顾）。开着时，付成分的施法者施放 fork_spellcomp M＝1（未标价的材料或法器）的法术，要带 tag OW_COMPONENT_POUCH 的物品（施法材料包，原书 5 金币）；DF＝1＝另需神术法器，神术施法者（classes.2da Arcane＝0）要带 tag OW_HOLY_SYMBOL 的物品（圣徽）；DF＝2＝“M/DF”，神术施法者用圣徽代替材料包。没有＝不施放、法术位留着（原因 "pouch"）。有标价的材料照上面扣钱，不用材料包。选项页 PnP 子规则里有这一项。C# `ForkPreCast.HasPouch`、`SpellTable.ComponentPouch`、`World.PnpOptIn`。
- 多带队友（需求 434）：PnP 子规则 PartyLeadership（第 61 位＝OW_PNP_OFF2 第 29 位；第 60 位＝第 28 位在 zh 是 PartyCarry，这里留空），**预设关、位设起来才算开**（与 ComponentPouch 同样做法）。开着时，有领导力专长（feat.2da LABEL Leadership）的玩家的 AddHenchman 不看模块的队友数，改照 DMG 领导力表：领导力分数＝人物等级＋魅力调整值（25 封顶）；1 名部属（等级不超过表上等级）加追隨者（等级 1–5 各按表上名额）；加入时先试当部属，不行再当追隨者，两者都没位子就不能加入；总数不超过模块整数的上限。已在队里的不会被赶走。追隨者不升级（LevelUpHenchman 回 0）。没有专长的玩家照模块原本的上限。
- 狗头人龙行仪式（需求 436）：PnP 子规则 KoboldRiteFast（第 62 位＝OW_PNP_OFF2 第 30 位），预设关、位设起来才算开：关＝斋戒照原书 9 天（所处地方华氏 40 度以上，即触发器或圈的 OW_HEAT 值 ≥40，为 3 天），开＝斋戒缩成 1 游戏小时；24 小时入定、DC 10／20 专注、宝石价值、永久扣生命、先决条件照原书。
- 传奇地点（需求 439）：PnP 子规则 LegendLocations（第 64 位＝OW_PNP_OFF3 第 0 位；63 号是 zh 上的 DruidArmour），预设开：模组在区域、触发器或区域效果上设字串 OW_LEGEND_LOC＝fork_legendloc 的 Id，玩家在里面照 Method（imprison 囚禁、meditate 冥想、perform 表演、script 脚本）做完就永久得到 Grant 的奖励；细节见资料表一览与 NOTIFY.md 的 legend-loc。
- 神术法器分种类与施法免材（G10）：神术法器有三种，圣徽（tag OW_HOLY_SYMBOL，牧师、圣武士）、邪徽（OW_UNHOLY_SYMBOL，阵营为邪恶的牧师、圣武士）、冬青与槲寄生（OW_NATURE_FOCUS，德鲁伊、游侠）；classes.2da 栏 `ForkFocus`（HOLY／UNHOLY／NATURE）可指定某职业用哪种。DF 的检查与材料包发放都按这个种类走；发放记在 OW_POUCH_GIVEN（第 2 位圣徽、第 3 位邪徽、第 4 位冬青槲寄生，对应值 2／4／8）。专长“施法免材”（28460，`ForkPreCast.FeatEschewMaterials`）：材料金额低于 1 金币的法术免带材料包；法器、神术法器、经验成分、1 金币以上的材料不受影响（C# `ForkPreCast.Eschews`）。替换系统 `COMPONENTS`（`ForkSystems.Components`）：默认新版；选 PRC8 版时引擎不查金额、经验、法器、材料包（PRC8 自己的材料成分由模块变量 PRC_MATERIAL_COMPONENTS 管，默认关）。`ForkFocus.Buy(生物, Label)` 付钱换一件法器（脚本或购买界面用）。
- 开始施法前的成分检查（G10，需求 355 由 G10 自己做）：玩家在法术开始前（还没播施法动作）就被告知缺什么：金币、经验、法器、材料包、神术法器，每项一句消息；缺的是 fork_focus 里有的法器时同时弹出“法器”购买小窗（`ForkFocusShop`，点“购买”＝`ForkFocus.Buy`）。类法术能力与灵能（法术位种类为能力）开始前不查、施法时也不收金币、法器、材料包，只扣经验成分（`Check`／`Pay` 的 `sla` 参数）。C# `ForkPreCast.Missing(w, 施法者, 法术, 职业, 目标)` 回消息清单，空＝不缺（选 PRC8 版成分系统、经典规则、怪物与 NPC 都回空）；施法结束时的 `Check` 仍保留当保险。法术说明（建角与法术书的 chargen-describe）末尾多一行“成分：…”（`ForkPreCast.ComponentLine`，PnP 且新成分系统开着才有）。
- 材料包与圣徽的发放（需求 333）：子规则 ComponentPouch 开着时，引擎每 3 秒看一次在区域里、活着、要付成分的生物（玩家、玩家操纵的、玩家随从）：有施法职业（classes.2da SpellCaster）没材料包就给一份，有神术施法职业（Arcane＝0）没圣徽就给一份；新角色进入世界、旧存档开着子规则游玩都一样。已经有的不重复给；给过（或本来就有）记在生物整数 OW_POUCH_GIVEN，丢掉不再补。子规则关着完全不给。物品由引擎自己造（杂项小物品，材料包 5 金、圣徽 1 金，名称简中）；模块或 hak 有蓝图 `ow_comppouch`／`ow_holysymbol` 的话改用蓝图（tag 照样改成 OW_COMPONENT_POUCH／OW_HOLY_SYMBOL）。商店要卖：用这两个蓝图名放进商店，或脚本 CreateItemOnObject 后改 tag。C# `ForkComponentPouch.Give`、`Make`；`InventorySystem.CreateOn(Item, …)` 可放程序造的物品。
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
- fork_song 的选填栏 Spell（需求 456 第 26 项）：填引擎自己当专长施放的那首歌的法术号（原版吟游诗人歌、战之歌者歌）。施放这个法术时，引擎先问周围的表演干扰（OW_InterferenceCheck 的表演类，失败这次施放就丢了；没咒语的歌手沉默也一样不行），再让这行算“正在唱”：照这行的 Rounds、Concentrate、受击检定、沉默、被别的歌或施法打断来结束，不扣次数也不额外花动作（那是原版专长自己的），法术脚本照常跑。这行有 Script 时，起唱照样以歌者为 OBJECT_SELF 跑它：事件变量同本系统的歌（1 起唱、2 每轮、3 停唱，需求 456 第 49 项，欢乐之歌用）。只 PnP：经典规则下原版歌就是它自己的法术脚本，引擎不登记「正在唱」、不问表演干扰、不跑 Script，沉默怎么算交给法术脚本。没填 Spell 的行不受影响。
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
- OW_TakeOverConcentration：由另一个生物接着维持（夺取专注一类），效果不动、结束时照样移除原施法者做出的；接手者放开时原来的维持者可检定接回（DC 15＋环级），接回时不发结束事件。引擎分不出“法术时间到”和“放弃专注”：时间到时用 OW_EndConcentration 收尾，原维持者仍可能检定接回一个已经没有效果的维持。
- 记录存在生物的局部变量 OW_CONC 里，随存档保留；读档后轮数重新算。
- 限制：维持中再施法不另作检定（标准动作已被占掉，PnP 回合规则会拦同一轮的另一个标准动作）；剧烈晃动、天气等其他干扰不检定。

### 复制异能、心灵传话、灵晶、预备触发与时间回溯（接口 256–259）

- OW_CastAs（接口 259，复制异能一类）：施法者照给的施法者等级把法术脚本跑一次，不花法术位、灵能点、材料或经验，不经施法动作，也不会被打断。给了职业与环数，豁免难度照那个职业的施法属性与那个环数算；没给照施法者自己的算。目标在别的区域、或 NPC 没看见目标时照原版拒绝。（需求 456 第 27 项）可再给豁免难度（大于 0 就用它，例如风暴歌者的难度）和秒数（大于 0 时，这次复制出的法术自己造的限时效果最长只留这么多秒；法术脚本照常算时间，只是被截短）。
- OW_MindLink（需求 421 补，扩展灵能手册 120 页交流光环）：两个生物建立或解除心灵链接，一个生物可链接任意多个，不限时间。一端说话（交谈、耳语）时，所有还活着的链接对象的玩家都会收到，标〔心灵传讯〕。记录存在两端的本地字符串，随存档保留；进出光环时由脚本再次调用建立或解除。
- OW_TelepathyLink（接口 258，XPH p.88 Correspond）：两个生物联结一段秒数。一端说话（交谈、耳语）时，另一端的玩家不论在哪个区域、隔多远都会收到，聊天行开头标〔心灵传讯〕，内容照原话（联结传的是意思，不管语言）。一个生物只有一条联结，新的取代旧的（两端都断）。到期、任一端死亡或不在时断开。记录存在两端的变量里，随存档保留。
- OW_PsicrystalBond（接口 257，XPH p.21–23、表 2-4）：把一个生物结成主人的灵晶；跟随（随从、召唤）由脚本自己做，这里只管联结。灵晶像魔宠一样：基本攻击加值照主人，基本豁免与技能级数取自己与主人较好的，生命值上限是主人的一半；天生护甲与智力（至少 6）照主人最高显现者等级每两级加一。OW_PsicrystalConcentrate 让灵晶接手主人用 OW_Concentrate 维持的法术：之后打到灵晶才要专注检定，打主人不算；灵晶死亡或无助时结束。
- 灵晶的其他能力（接口 268，XPH p.21–23、p.63、p.207）：
  改良灵晶（专长 28055–28057）每个让主人的显能者等级算高一级。「身旁」＝同区域 2.5 米内，或灵晶带在主人身上（见“变量：公开”的灵晶变量）。
  共享异能：对自己显现的灵能留下的持续效果同时给身旁的灵晶，来源照主人，分开就结束；即时效果、区域效果、召唤、延迟发作的不重复。改在灵晶上显现个人灵能见下面的自身法术改施。
  传递接触异能（3 级）：开着传递时，对别人显现触碰灵能由身旁的灵晶带着走过去碰（敌人用攻击）；走不动的灵晶送不到。迅捷的触碰灵能不经过灵晶。
  心灵感应：引擎让灵晶会主人会的语言；感应距离由脚本到 5 级时设在灵晶的心灵感应变量上。
  遥视（13 级，一天一次、一轮）：脚本用 OW_ViewFrom，观看的生物给灵晶。传递异能（15 级）：脚本用 OW_SpellEmitter，生物给灵晶、标签给传递标签，只限同一区域。
  经由心灵链接传送：开了自动记地点的模块，玩家的灵晶进区域时也记进主人的地点清单；其他情况脚本用 OW_PlaceAdd。
  灵晶容纳（p.63）：整轮动作让灵晶进入灵能集中（脚本给，主人要有该专长）；身旁的灵晶集中着时，主人多一次可消耗的集中。
  飞行用引擎飞行变量；硬度设在灵晶的硬度变量上。
- 自身法术改施在伙伴身上（接口 273，PHB p.53 共享法术后半、XPH p.22；两套规则都生效）：施法者开着开关变量时，射程自身、没有范围的法术（不含类法术能力、专长、物品）改以 2.5 米内的伙伴为目标，当作接触法术，自己不得到。伙伴依次是脚本指定的生物、魔宠、动物伙伴；指定了而它不在身旁就照常施在自己身上。灵能改施在身旁的灵晶。脚本执行期间伙伴的种族回答施法者的种族；脚本仍放在施法者身上的持续效果会移到伙伴身上。原书没有给这种施法距离限制，之后分开不结束。
- OW_ActNext（接口 256）：生物下一轮最先行动，先攻变成最高（比排第一的多 1），之后一直保持这个位置（像延后行动后的位置）。只在回合制战斗的新一轮开始时生效；即时制的先攻只显示，没有作用。记在生物变量 OW_ACT_NEXT，用掉就清。
- OW_TimeRewind（接口 256）：引擎每轮（6 秒）记下有玩家在的区域里每个生物的位置、生命值、是否死亡，以及效果与各自剩下的时间。回溯时整个区域回到上一轮开始时：动作清掉、回到原位、之后得到的效果移除、之后失去的效果照当时剩下的时间放回（区域效果重新做出；召唤物已不在的召唤效果不放回）、死了的复活成当时的生命值。之后才出现的生物不动，之后被摧毁的不回来。谁记得由脚本自己处理。记录不进存档，读档后第一轮还没有记录。OW_TimeSnapshot 可在需要时多记一次。
### PnP 动物伙伴表（需求 280，PHB p.35–36）

PnP 规则且模组有 fork_companion 表（有至少一行）时生效，三件事一起：

- 换表：建角、升级的伙伴清单与资料页、召唤都读这张表。栏位同 hen_companion，另加 LevelAdj（正数：较强的伙伴从伙伴等级扣掉的级数，原书 3／6／9／12／15；空或 0＝不扣）。角色只记行号，所以前面各行要和 hen_companion 是同样的动物，新动物接在后面（已有角色下次召唤时换成新蓝图；原版客户端照旧能用）。行号无效时给第一个不扣级的行。蓝图照旧是 BASERESREF＋两位等级。
- 扣级：伙伴等级（含 fork_stack 叠上去的）减去 LevelAdj；扣完不到 1 级的不能选，已经带着这种伙伴而等级不够时召唤不出来（玩家收到提示）。伙伴等级以脚本问到的为准，也是扣过的值。
- 9 级以上（扣级后）：天生攻击有三下以上（生物武器栏的 OW_NATURAL_COUNT 之和，没有生物武器时算 fork_natural）就设 OW_MULTIATTACK＝1；不到三下就设 OW_PRIMARY_AGAIN＝1。在召出时决定。
- 共享法术：主人对自己施的法术（只限法术，不含类法术能力与专长）也施到 2.5 米内的动物伙伴身上，不受它的种类限制（脚本问种族时回答主人的种族）；分开超过这个距离就结束、回来不恢复。主人设 OW_SHARE_OFF 可关掉。射程自身的法术改施在伙伴身上见接口 273。龙之邻的龙照原来的共享，不重复。

主人升级时，模块字串 OW_ON_COMPANION_LEVEL 填的脚本对在场的动物伙伴执行。

### 回合制战斗的脚本接口（需求 11）

- 查询：见函数表的九项。经典规则、没开回合制、没有进行中的战斗时一律回答不在战斗中；OW_TurnCheck 与 OW_TurnActionsLeft 这时照即时制本轮已用掉的动作回答。查询都不花动作。
- 事件：模块局部字符串写脚本名。OW_TB_BEGIN_SCRIPT、OW_TB_END_SCRIPT 在战斗所在区域上跑（开始、结束）；OW_TB_TURN_BEGIN_SCRIPT、OW_TB_TURN_END_SCRIPT 在轮到的生物上跑。延后行动后真正行动时算回合开始；触发预备动作插进来的那一下不算回合，不发事件。延后算那个回合结束。
- 脚本在引擎做完引起它的变动后才跑（最迟下一个更新步），所以脚本里可以直接结束回合或整场战斗；回合结束脚本跑的时候，轮到的已经可能是下一个。一次最多连跑 32 个，其余下一步再跑。还没跑的事件不存档。
- 单区禁开：区域局部整数 OW_NO_TURN_BASED 为 1，那里不会开始回合制战斗；战斗中设上，下一步就回到即时。清掉后，要等有生物重新进入战斗才会开始。
- OW_TurnEncounterEnd 之后打斗照即时继续；同样要有生物重新进入战斗才会再开一场。想一直挡住就用区域变量。

### 灵能点、灵能集中、显现选项（Psionics）

《扩展灵能手册》。灵能点与显现只在 PnP 生效；灵能集中两套规则同一个入口。

- 灵能点：显能职业的点数之外，种族栏 ForkPnpPowerPoints、专长表（有该专长就加 Points）、生物变量加点，全部进同一个池，休息回满。没有显能职业也可以有点数。脚本用 OW_PowerPointsOf 查、OW_PowerPointsSpend 扣（不够就不扣、回 FALSE）。
- 灵能集中（第 37 页）：OW_PsionicFocus 问、消耗、取得、失去。状态仍放在 PRC8 的生物变量 PRC_PsionicFocus，经典规则下 PRC8 自己的脚本照常读写；PnP 下休息会失去。睡着、昏迷、死亡时不算集中。取得（3）只有灵能生物能做，整轮动作由脚本自己扣。
- 每次变化发事件：跳过「取得」＝不给；跳过「消耗」＝算已付、集中留着（一次集中付两样的专长用这个）。
- 灵能生物（第 166 页灵能克星等）：种族栏 ForkPsionic＝1、生物变量标记，或 PnP 下有显能职业、有灵能点。
- 显现选项：灵能表的 Choices 指向一张小表（Label 字符串号、Value）；玩家在法术书里选（请求 psi-choice，{spell, value}），没选＝第一行。Augment2＝第二种强化每档点数（请求 psi-augment 的 second）；两种强化连同基本花费不超过显能者等级，第二种用第一种剩下的。
- 显现时填的数值（接口 197，XPH 心力回馈）：灵能表 AmountMin、AmountMax（数字，或 ML＝显能者等级；AmountMax 空＝这个灵能不用填）、Split（1＝可以分摊烧多项属性，见下）。玩家在法术书里填（请求 psi-amount，{spell, value}），脚本可写生物变量 OW_PSI_AMOUNT_ 接法术号；没填＝下限，超出就夹在上下限内。显现时引擎写给脚本 OW_PSI_AMOUNT。
- 心力回馈同时燃烧多项属性（接口 197）：玩家在法术书填「各项属性烧多少」（请求 `psi-split`，`{spell, burn:[力,敏,体,智,感,魅]}`，六个非负整数，空或不给＝清除），存在生物字串 OW_PSI_SPLIT_ （后接法术号），脚本也能写。显现时灵能表选填栏 Split＝1 的灵能（心力回馈）才收；法术书条目对它们多一个 split（目前的 "a,b,c,d,e,f"，没填给 ""；不能分摊的给 null）。六个数加起来要等于填的数值、被提升的那项（选项值的十位）不烧、每项不烧到 1 以下，才算数；引擎写给脚本 OW_PSI_SPLIT_0 到 OW_PSI_SPLIT_5（各项烧多少；不合或没填全是 0，这时脚本照旧只烧选项值个位那一项）。A 的 `zh_psi_psyfeed` 脚本要改成：若 `OW_PSI_SPLIT_0..5` 总和＞0 就按各项烧、否则照旧。
- 暂时灵能点（接口 215，XPH 食心）：OW_PsiTempPoints（生物、点数、秒数（0＝直到移除）、标签）。每次给的是一个不显示图示的效果（第四个字符串 OW_PSI_TEMP| 开头），跟一般效果一样会到期、被移除、存档。同标签不叠：不少于旧的剩余就取代，比较小就作废；不同标签相加。桌面规则：算进灵能点、先花暂时的（最早到期的先花），到期剩下的收回；OW_PsiTempPointsLeft 问剩多少。经典规则：直接加进 PRC 的局部 PRC_PowerPoints，效果没了时把没花掉的扣回（那之后点数池掉了多少算先花暂时的；点数池比给时还多＝休息补满过，不扣）。
- 强制狂野冲动（接口 240，CPsi 混沌裂隙）：生物局部整数 OW_FORCED_SURGE＝冲动的等级（混沌裂隙是每 3 个显能者等级 1 级）。有值时它显现的每个灵能都照 XPH 狂念者的狂野冲动：显能者等级加这么多，强化到这么多点不花点数（超过的照付），不能超载；每次显现有 5%×等级的机率心灵衰竭：恍惚 1 轮，失去等于狂念者等级的灵能点（没有狂念者等级就用这次的显能者等级，是本接口自订）。引擎写给灵能脚本 OW_PSI_SURGE（这次的冲动等级，没有＝0）、OW_PSI_ENERVATED（1＝衰竭了）。放、清由区域效果的进出脚本做（意志豁免、异能抗力脚本自己判）；ow_inc：OW_SetForcedSurge（生物、等级，0＝清掉）、OW_ChaosRiftSurge（显能者等级）。两套规则都看，经典规则下 PRC 自己的灵能不走引擎就不受影响。
- 脚本造的墙（接口 241，XPH 星质墙）：OpenWinter.MakeWall 把一个放置物变成一段直墙，以它站的点为中心、沿它的朝向摆，长、高、厚照给的。不管模型是什么，引擎在行走网格里给它一个自己的方块：走、飞、爬都过不去，也挡视线（太薄的墙在网格里至少算 0.5 米厚，免得一步跨过去）。玩家看到的也是这个方块，不是放置物原来的模型：服务器在生成消息的 Extra 里送 {"wall":[长,高,厚]}（厚至少 0.5 米），OpenWinter 客户端照尺寸画一块银蓝色、半透明、微微发光的墙；已经在场的放置物变成墙后会重新生成给在场的玩家。蓝图随便给一个放置物即可（原版 NWN 客户端连进来看到的是蓝图的模型）。它不再是静态的，有自己的生命值，可以被攻击、打破；打破或移除后路就通了；时间到自己消失。形状与剩余秒数存在它身上的局部字符串 OW_WALL，随存档，读档或重建地块时引擎照这个把方块放回去。ow_inc：OW_MakeWall（同上）、OW_CreateWall（放置物蓝图、中心地点（墙沿地点的朝向摆）、长、高、厚、每 10 尺一格的生命值、秒数：每 10 尺造一段，各有生命值，传回造了几段）、OW_CreateWallRing（蓝图、中心、半径、高、厚、每格生命值、秒数：围成一圈，球、半球都用这个，因为地面上能挡路的就是这一圈）。星质墙每 10 尺方格每寸厚 10 点生命值、每 4 级厚 1 寸，由灵能脚本自己算。两套规则都一样。
- 只挡一样的墙（接口 291，XPH 能量墙：不透明但走得过去）：先 MakeWall，再用 OpenWinter.WallBlocks 分别设定挡不挡移动、挡不挡视线。不挡移动的墙走、飞、寻路都当它不在；不挡视线的墙照样挡路但看得过去。走得过去又看不过去的墙，客户端画成几乎不透明。穿墙时的伤害等由能力脚本自己做（例如触发区）。设定跟墙一起存档（墙字符串的第五个数：1 可穿过、2 可看穿、3 两样）。ow_inc：OW_WallBlocks，或 OW_MakeWall、OW_CreateWall、OW_CreateWallRing 最后两个参数 bBlocksMovement、bBlocksSight（默认都 TRUE）。两套规则都一样。
- 无形墙、被特定法术破的墙、怕某种伤害的墙（需求 417 第 7 项，力场墙、冰墙、石墙）：墙已经能挡路、挡视线、被打破、到时消失、各自存档，这几样是补它的。OW_WallHidden：墙照样挡路，客户端一块方块也不画（生成消息 Extra 的 wall 第四个数多一个位 4；其他 NWN 客户端仍看到蓝图模型）；要连视线也穿过，再用 OW_WallBlocks 把挡视线关掉。OW_WallBreakers：墙的局部字符串 OW_WALL_BREAK 存一串法术号（逗号隔开）；任何带着其中一个法术号（HitPoints.Damage 的 spellId，也就是法术脚本用 EffectDamage 伤害墙，或 NWNX DealDamage 带法术号）打到墙上，墙当场倒；不走伤害的法术（驱散、解离）由它自己的脚本问 OW_WallBreakBy。OW_WallWeakness：墙的局部字符串 OW_WALL_WEAK 存「伤害类型位 百分比」（分号隔开几组）；符合的伤害按百分比放大或缩小（冰墙怕火 200，砌墙的石头对酸 50）。两个局部字符串随墙存档；没设就跟以前一样。两套规则都一样。
- 别的生物的显能者等级（XPH 赠予能量）：OW_PowerPointsOf 的 3。死了多久（XPH 灵能复活）：生物死时记下局部浮点 OW_DIED_AT（游戏时间秒数），OW_DeadRounds 给死了几整轮。
- 迅捷、即时灵能：灵能表 Action 填 Swift 或 Immediate。不排队、不引发借机攻击、不做专注检定，扣动作与点数后当场跑脚本；这一轮没有该动作就拒绝、不扣点。即时的可以在别人的回合用。
- 专长给本职技能：有表上专长的角色，升该职业（Class 空＝任何职业）时把 Skill 当本职技能。只在 PnP。
- 法术书回应：顶层 powerPoints（points、maxPoints、innate；没有点数＝null）与 psionicFocus；灵能条目多 choices、choice、augment2、action、amount（{min, max, value}，不用填＝null）。
- 视为某显能职业（宝石龙等）：生物变量 OW_PSI_AS_CLASS（classes.2da 行号＋1）、OW_PSI_AS_LEVEL（视为几级）、OW_PSI_AS_POWERS（字符串，`法术号[:位阶],…`）。没有该职业也照它的表算点数与显能者等级（有职业等级时取高的），清单上的灵能可以显现，NPC 的 AI 也会挑。
- 职业直接给的灵能：资料表 fork_psigrant（Class、Level、Spell、PowerLevel），该职业（或它加显能等级的职业）到这一级就会，不占已知名额；法术书照位阶列出。
- 灵能自己的花费与时间：灵能表 Cost 栏＝基本点数（空＝2×位阶−1）；Action 可填 Swift、Immediate、Move、Free、FullRound（Round 同 FullRound）。整轮的照整轮施法排队，其余不排队当场显现。
- 专长先决“种族”“施法者等级”（需求 456 第 34 项）：`feat.2da` 加栏 ForkRace（racialtypes 行号，用分号隔，例 `7;12`；亚种、多种族的角色按职业变体 Races 一样的算法，任何一个对上就行）和 ForkMinCasterLevel（数字：有施法职业，其中最高的施法者等级不低于它；例植入体制作专长填 5）。两套规则都查，不满足报 "requires one of the races: …" 或 "requires caster level N."。
- 专长先决“显能者等级 N”：`feat.2da` 加栏 ForkMinManifester（数字）。只在 PnP 检查，看升级后任一灵能职业的显能者等级（含推高它的进阶职业；同一级拿到的等级就算），不够时报 "requires manifester level N."；经典规则不查这一栏。例：亲和灵晶填 1，灵晶容纳填 3。
- 瞬发异能（专长 4944，+6 点，局部 PRC_PsiMeta_Quicken）：改成迅捷动作、当场显现、不引发借机攻击，一轮一次；本来就是迅捷、即时、自由动作的不适用。扩大异能（4943，+4，PRC_PsiMeta_Widen）：脚本的形状范围、造出的效果区域与特效由引擎放大一倍，脚本不要自己再乘。连锁异能（4937，+6，PRC_PsiMeta_Chain）：引擎在 1.5 秒后对主目标 30 尺内的其他目标再跑脚本（至多显能者等级个、上限 20），伤害减半并可反射豁免，不造成伤害的难度 −4。分裂射线（4941，+2，PRC_PsiMeta_Split）：对第二个目标再跑一次脚本。增远异能（+0，PRC_PsiMeta_Enlarge）：射程加倍；模组没有这个专长行，资料在 feat.2da 加一行 LABEL 为 Enlarge_Power 的专长后即生效。每项都消耗一次灵能集中。
- 哪些灵能能用哪项：灵能表 Meta 栏填了就以它为准（Q 瞬发、W 扩大、C 连锁、S 分裂射线、E 增远，- 全不行）。空着时：瞬发看 Action；扩大都行；连锁、增远要近距、中距、远距；分裂射线一律不行（射线类灵能要在 Meta 写 S）。不适用的专长不花点数、不耗集中。
- 扩展知识（专长 4867–4876）：每个还没用掉的，下次升显能职业时多一个已知灵能名额，可以从任何显能职业或学派的清单挑，位阶比自己能显现的最高位阶低至少 1。用掉的数目记在那一级的升级纪录里，降级会退还。
- 加速行动里展现异能（接口 282，XPH 第 144 页转位者）：脚本在生物上设局部整数 OW_BONUS_MANIFEST＝1，本轮下一个展现时间不超过标准动作、且本轮还没展现过异能时，不占本轮的动作（战斗里也照加速的节奏接着打）；开始展现就用掉，没用掉的在轮边界清掉。整轮的异能（瞬发后不算）与自由动作的异能不吃它也不扣它。本轮是否展现过记在 OW_POWER_THIS_ROUND。只在 PnP。

### 失效场（NullField）

反魔场、反灵能场之类：OW_NullField(物件, 种类, 半径尺) 让物件（生物、可放置物、地点物件）带一个圆形的场，跟着它移动；区域变量 OW_NULLFIELD 则整个区域都是。只在 PnP 生效。

- 种类：1 魔法、2 灵能、3 两者。模块变量 OW_NULLFIELD_SEPARATE 没设＝魔法与灵能互通（《扩展灵能手册》第 65 页默认），魔法场也挡灵能、灵能场也挡魔法；设 1＝各挡各的。
- 场里施法（不含物品）会被拒绝：「这里魔法无效」；显现灵能同理。已有的效果与召唤生物默认不处理，由脚本看 OW_ON_NULL_FIELD 自己做，或打开下面的压制。
- 压制已有的效果（接口 298）：场（锥、整个区域）上再设局部整数 OW_NULLFIELD_SUPPRESS＝1。场里生物身上法术或异能给的魔法、超自然效果暂时不起作用（时间照走，仍可移除、解除，随存档），出场就恢复；召唤生物暂时消失，场不再盖住时回到原处。带这个开关的场两套规则都生效。场自己给的效果请用 TagEffect 打上 OW_NO_SUPPRESS。不压制的：物品属性、没有法术编号的效果（常驻灵光除外）、负向等级、石化、疾病、毒、时间停止；只靠效果标签起作用的功能也照常。
- 接口 321（同一个 OW_NULLFIELD_SUPPRESS 场，两套规则）：
  - 超自然能力：站在场里的生物用不了表 fork_supernat 的 Spell 栏列的能力（同接口 305，回馈「你现在用不了超自然能力。」）。
  - 变形：法术或异能给的魔法、超自然变形（不是非凡的）暂停：生物马上变回原形（装备回到原位），变形效果留在清单里时间照走；出场或场没了就重新变过去。形体剩下的额外生命值记在生物整数 OW_NULLFIELD_SHAPE_HP，变回去时用回这个数，不会进出一次就补满。限制：重新变形时引擎照 polymorph.2da 重建形体物品，法术脚本当初合并到形体物品上的装备属性（荒野变形的 IPWildShapeCopyItemProperties）不会回来；要的话脚本听 NWNX_ON_POLYMORPH 再合并一次。
  - 地上的区域效果（以及别人身上跟着走的区域效果）：只有场盖住的那部分失效。站在场里的生物（与区域效果追踪的其他物件）算离开区域效果（触发离开事件，心跳不算它），出场或场没了、它还在范围内就重新进入。区域效果物件本身不消失，画面照旧。不暂停：场自己的区域效果、没有法术编号的（常驻灵光除外）、非凡的、效果打了 OW_NO_SUPPRESS 的。
- 生物进出时发事件 OW_ON_NULL_FIELD（KIND、WAS、ENTERED）。查询用 OW_InNullField。
- 锥形的场（OW_NullCone）见“眼魔的眼”，两套规则都生效；圆形的场与整个区域的场仍只在 PnP。
- 站在场里的生物不受法术影响：ResistSpell（MyResistSpell）对它回“免疫”。

### 条件抗力与解除检定

- 接口 288（思维护盾、意志钢塔）：OW_EffectSpellResistanceAgainst（数值, 描述子位元）给的法术抗力只在对抗带这些描述子的法术、异能时算（位元照 prc_spells.2da 的 Descriptor，影响心灵是 65536）；角色卡与其他场合不算。该法术脚本里的 GetSpellResistance 看得到。两套规则都有，随效果存档。
- 接口 292（解除缓冲）：生物局部整数 OW_DISPEL_DC 加到解除它身上效果的检定难度上；OW_DISPEL_LAST 是法术编号，那个法术的效果最后才检定。只管引擎的 EffectDispelMagic；自己掷检定的脚本自己读。

### 暂失超自然能力与天生护甲（接口 305）

星质形态这类：在生物身上放带下列标签的效果（任何效果都行，同一法术可放多个），效果没了就恢复。两套规则都有，随效果存档。

- 标签 OW_NO_SUPERNATURAL：生物自己给自己的超自然效果暂时不起作用（做法同失效场的压制，最多迟半秒；标签效果本身那个法术的效果不算）；表 fork_supernat 的 Spell 栏列的法术用不了（回馈「你现在用不了超自然能力。」）；眼魔射线射不出。引擎分不出哪个能力是超自然的，主动能力要列进表里。
- 标签 OW_NO_NATURAL_ARMOR：天生护甲（含天生护甲类的加值）不计入 AC。
- 穿过细缝：场景脚本自己认这个法术或效果的标签即可，引擎不用另给状态。

### 眼魔的眼（EyeRay、Stalk、CentralEye、NullCone）

眼魔种族的十道眼射线、眼魔法师的法术柄、中央主眼的反魔法锥（《怪物图鉴》3.5 第 26 页、《疯狂领主》第 42 页）。两套规则都有。

**眼射线**：fork_eyeray.2da 一行一道：Race（种族）、Ray（0–9）、Spell（射线用的法术，跑它的冲击脚本）、Save、DCAbility（难度看哪项属性，空＝魅力）、CL（施法者等级，空＝生命骰）、Name；另可加 Feet（射程，空＝150 尺）、Touch（空或 1＝先做远程接触攻击，0＝不用）、DC（直接指定难度；空＝10＋生命骰÷2＋属性调整值）。

- OW_EyeRay(生物, 第几道, 目标)：自由动作，不占标准动作。每只眼每轮一次；同一个方向（以本轮第一次用眼时的面向分前、左、后、右四个 90 度）最多三只。接触攻击没中，这只眼本轮也算用过。
- 射线是超自然能力：自己或目标站在魔法失效的地方（含自己睁着的主眼锥）就射不出去。
- 射出前发事件 OW_ON_EYE_RAY（RAY、SPELL_ID、TARGET），可拦下。
- 战斗外没有轮：第一次用眼后 6 秒算一轮过去。

**法术柄**：OW_SetStalk(生物, 第几只眼) 把眼柄改成法术柄，那道射线就没了（记在生物身上、随存档）。classes.2da ForkStalkCast＝1 的职业（眼魔法师）用法术柄施法：

- 自由动作、没有施法时间、不占标准动作、不转身；照样引发借机攻击。玩家点了当场放出（不排队、不走过去，够不着就拒绝）；脚本或 NPC 排进队列的，本轮放不了就等下一轮。
- 每个法术环数每轮一个（一只法术柄管一个环数），加上“同方向最多三只”——跟射线合计。对自己放的法术不算方向。
- 有言语成分（没用默发）的法术要唱出来：本轮 OW_GetStalkSang 为真，生物武器的啃咬不出手；说话由模块自己看这个值挡。
- 有眼射线的种族每个能施的法术环数（0 环也算）要献一只眼：OW_GetStalksOwed 大于 0 时不能用法术柄施法，射线也不能射，要先 OW_SetStalk 选够。没有眼射线的种族不用献。
- 施法者等级＝职业等级两倍用原有的 CLMultiplier；法术书照“法术书职业的自发施法”（ForkSpellbookSpont）；抄卷轴用原版的 LearnScroll。

**主眼**：racialtypes.2da ForkNullCone（1 魔法、2 灵能、3 两者）与 ForkNullConeFeet（长度，空＝150 尺）＝这个种族有主眼。OW_CentralEye(生物, 睁或闭) 每轮一次、自由动作；睁着时面前 90 度的锥里魔法无效，跟着它转，它自己不在锥里。classes.2da ForkNoCentralEye＝1 的职业（或生物变量 OW_NO_CENTRAL_EYE）＝主眼已献出，开不了。任何物件也可以用 OW_NullCone(物件, 种类, 尺) 直接投一个锥。

**客户端的眼射线列（需求 406）**：通知 `eye-rays`（给操控这个生物的玩家，Subject＝这个生物；说明在 notify/player.md）：`{ rays: [{ ray, spell, name, state, feet }], arcs: [前, 左, 后, 右], owed }`，`state` 同 OW_GetEyeRayState（1 能射、0 没有、−1 法术柄、−2 本轮用过、−7 欠法术柄没选），`arcs` 是本轮各方向已射几只（同 OW_GetEyeArcUsed），`owed` 是还欠几根法术柄。进游戏、换区域、状态变了（射了、新的一轮、改法术柄）都会送；没有 fork_eyeray 行的生物送一次空的 `rays` 让客户端收起。客户端请求 `eye-ray { ray, target }`（目标物件 id）＝OW_EyeRay，自由动作；射不出去给一行消息，不论成败紧接着再送一次 `eye-rays`。属「立刻生效」的请求。C#：`EyeRayFeed`、`EyeRayRequests`。

还没做：锥里已有的法术效果与召唤物（同“失效场”，脚本看 OW_ON_NULL_FIELD）。

### 奥法之手（ForkArcaneHands、fork_handitem）

classes.2da ForkArcaneHands＝1 的职业（眼魔法师）有奥法之手：力量＝这类职业的等级合计（OW_GetHandStrength），徒手攻击的命中与伤害用这个力量。OW_GetHandsMayUse(生物, 物品)＝手拿不拿得了：fork_handitem.2da（BaseItem）列出的基础物品；没有这张表＝魔杖、法杖、权杖（baseitems 46、45、44）。靠穿戴生效的物品不要列。“没有手”那一半（ForkNoHands）在种族接口；C# 接点 `ForkNoHands.HandItem` 指到 `ForkBeholder.HandsMayUse`。

### 吸收型法术抗力（fork_absorb_sr、AbsorbSpell）

《疯狂领主》第 44 页眼魔法师 10 级。fork_absorb_sr.2da：Class 与 MinLevel（或 Feat）＝谁有；法术抗力＝生命骰＋Base（空＝5），最高 Max（空＝30）。这份抗力挡下一个法术后生物“发光”：OW_SR_GLOW＝1、OW_SR_ABSORB＝那个法术的环数，发事件 OW_ON_SR_GLOW（SPELL_LEVEL、CASTER；光效由脚本加），发光期间这份抗力不算。OW_AbsorbSpell(生物)：整轮动作、不引发借机攻击，治疗 Heal（空＝5）×环数的生命（多的浪费），发光结束、抗力恢复。两套规则都有。

### 巫妖：专长神圣防御、驱散等级、变形免疫、命匣重生、灵体投射（接口 350、352、353、354）

- **神圣防御**（专长 904，托姆勇士 classes.2da 第 32 行）：每 2 级托姆勇士等级，所有豁免 +1（专长描述原文；905–908 在 feat.2da 是已删行）。引擎自己算，旧角色直接生效。没有用官方服务器量过（官方编译器不在本机）。
- **驱散等级**：fork_turnlevel.2da 的每行把一个职业的等级算进驱散亡灵等级。书上规则的驱散（ForkTurning）自动加；经典规则的驱散是原版脚本 nw_s2_turndead，只认牧师、圣武士、黑守卫，模块要在覆盖版脚本里加上 OW_GetTurnLevel(生物)。
- **变形免疫**：别人施的变形（EffectPolymorph，施予者不是它自己）无效，自己的照常。来源三条，任一即可：专长 27380（龙裔的变化免疫，兼挡石化）、整数变量 OW_KEEPS_FORM、fork_keepform.2da 的行（职业等级或专长）。
- **命匣重生**（书上规则，只管非玩家生物；玩家的巫妖由模块脚本复活）：OW_SetRebirth(生物, 命匣标签, "1d10") 绑上。绑定的生物死时，命匣（带那个标签的物件：置物、地上的或被人带着的物品，哪种都行）还在，它的尸体就留着不腐（东西也在尸体上），并记下复活日。到期命匣还在，在命匣旁（带着的就在持有者旁）站起一具新身体：复制自尸体，满血，什么都不带，变量照旧（仍然绑着），在新身体上发 NWNX 事件 OW_ON_REBIRTH。命匣先被毁、尸体被救活或被毁，就不会复活。命匣怎样可被毁由模块定（置物的生命值、脚本的 DestroyObject）。经典规则不管，OW_SetRebirth 回 2。
- **灵体投射**（两套规则都有）：OW_Project(玩家角色, 秒数, 位面层) 造一个灵体（复制自本体，不带东西，标签 OW_PROJECTION），玩家像操纵魔宠一样接管它；本体留在原处，定身。时间到、OW_Unproject、灵体死、玩家不再操纵它（本体受伤等）就结束：灵体消失，本体恢复，NWNX 事件 OW_ON_PROJECTION_END 在本体上跑。每日几次由模块自己数（专长 USESPERDAY）。不进存档。

### 移植体（fork_graft、fork_grafttype、fork_graftpool）

出处：《疯狂领主》第 208–216 页与“移植血肉”专长、《死灵之书》第 70 页、《魔物大全》第 207 页；部位、五件上限、生命代价、八小时拆除照《艾伯伦的魔法》第 127 页与《龙之族裔》第八章。两种规则都有效，全由表决定。

- **fork_graft.2da**，一行一件：Label、Type（fork_grafttype 的 Label）、Slot（部位，自定的字，例如 HEAD、SKIN、FLESH、LEGS、ARMS；同一个 Slot 一个身体只能有一件；空＝不占部位）、Price（市价）、XP（制造经验；空＝Price÷25）、HP（装着时永久少掉的生命上限，不是伤害、治不回来，拆掉才还）、Feats（给的专长号，逗号分隔；身上本来就有的不算它给的）、Script（装上与拆下时在接受者身上跑，接受者的 OW_GRAFT_EVENT＝1 装上／2 拆下、OW_GRAFT_ROW＝行号）、RaceReq（接受者的种族，算亲族）、Spells（制造前置法术的行号，逗号分隔；每次坐下开工都要各有一发准备好或可施放的，开工时用掉，不另付材料与经验）。
- **fork_grafttype.2da**，一行一类：Label、Feat（这一类的“移植血肉”专长）、CreatorRace（制造者种族；空＝不限）、Limit（一个身体最多几件这一类；0＝不限）、Exclusive（1＝身上有这一类就不能有别类）、OneDay（1＝不管市价只要一天工，经验等装上时才付；《艾伯伦的魔法》）、IdleDays（没做完的移植体搁着几天没人动就死掉，工作与已付的都没了；0＝不会；《艾伯伦的魔法》7）、Reuse（骰子，如 4d6：安全拆下的可在 24 小时内再装到别人身上，新接受者受这么多体质伤害；空＝不能再用）、WitherDays（骰子，如 1d4+1、2d4：装到不合适的身体上几天后脱落；空＝不合适的身体直接拒绝）、NotRaces（永远不合适的种族，逗号分隔，算亲族）、Host（1＝只有身上整数变量 OW_GRAFT_HOST_<Label>≠0 的身体才合适）、Lab（1＝制造与拆除只能在带整数变量 OW_GRAFT_LAB≠0 的区域做：安静、备好材料的地方）。制造者“会”一类＝有 Feat 且种族对；或身上整数变量 OW_GRAFT_KNOW_<Label>≠0（血肉编织者的“改造大师”，不看种族）。
- **制造**：OW_GraftBegin(制造者, 接受者, 移植体)。开工时付市价一半的金币与全部经验（OneDay 的类别经验等装上才付）；工时＝每 1000 金币市价一天、一天做 8 小时（不足算一天），制造者在 classes.2da ForkGraftFast＝n 的职业有 n 级时改成每 1000 金币一小时。OW_GetGraftCost 的第 3 项是工作小时数。
- **坐下开工**：工作一次一次坐着做。OW_GraftBegin 自动开始第一次；之后用 OW_GraftResume。一次是制造者行动队列里的一个动作，8 游戏小时（快手 1 小时），接受者要一直在 3 米内。下别的命令、进入战斗、接受者走开或死掉，这一次就白做（事件 EVENT＝3），钱与经验不退也不再扣，可以再坐下；日子不必连续，但普通制造者从上一次开工起 24 小时内只能做完一次（−14）。做完的时数记在制造者身上（OW_GRAFT_JOB、OW_GRAFT_JOB_ON、OW_GRAFT_JOB_LEFT 等），会进存档；正坐着的那一次不进存档，读档后要重新坐下。OW_GraftWork 问还剩几小时工，OW_GetGraftWorking 问现在是不是坐着。OW_GraftSkip 一次次快转模组时间到完工（脱战且只有一名玩家，或强制；中途法术不够等坐不下去就停在那里回 2）；OW_GraftCancel 放弃，已付的不退。
- **前置法术**：fork_graft 的 Spells。少一个就回 −13，OW_GetGraftMissingSpell 问是哪一个。用备用移植体、拆除都不用法术。
- **面板要的资料**（需求 234，`Players/ForkGraftPanel.cs`；不改规则，按下去跟脚本调用走同一套检查）：身上的移植体和手上的工作是状态通道 `ForkStatus` 的列，组 `graft`：`graft/own/<行号>`（值是「放弃的生命」或「还剩几小时脱落」，数字在 `valueArgs`）、`graft/job`（进度条，`current`/`max` 是做了几小时／共几小时，`on`＝正坐着做，`objects` 是对象）、三个按钮 `graft/job/resume`、`graft/job/skip`、`graft/job/cancel`（按下送 `status-act`，名字 `graft-resume`、`graft-skip`、`graft-cancel`）。可做清单用请求 `graft-offers` {bearer} 问，回 `graft-offers` 通知；开工送 `graft-begin` {bearer, graft}，拆除送 `graft-remove` {bearer, graft}，结果回 `graft-result` {op, graft, code}（code 就是上面的回传码）。别人的身体要在同一区域 10 米内，不然当成自己。脚本用 `OW_GraftPanel(oPC, oBearer)` 叫客户端打开面板（`graft-panel` 通知）。入口（接口 334）：`hud` 通知的 `self.canGraft`＝玩家操作的生物会做至少一类移植体（`ForkGraft.Knows`），或手上有还没过期的备用件（`ForkGraft.CanMakeAny`）；客户端据此放「移植体」入口。对别人的「为他移植」直接送 `graft-offers` {bearer}，不用先开面板（10 米内同区域才算那个人）。fork_graft 可加 `Name` 列放显示名的英文键，没有就用 `Label`。通知的栏位见 `docs/NOTIFY.md`。
- **装错身体会脱落**：合不合适＝RaceReq、类别的 NotRaces 与 Host、身体自己的整数变量 OW_GRAFT_UNFIT≠0（模组标的，例如虚体；只对填了 NotRaces 或 Host 的类别算）。OW_GetGraftSuits 问。类别有 WitherDays 时不合适的身体照样装得上，掷骰得天数，到时自己脱落（事件 EVENT＝2、WITHERED＝1；要不要复原术由模组脚本接）。OW_GraftWither 可以自己指定几小时后脱落或取消，OW_GetGraftWitherLeft 问还剩几小时。
- **拆下再用**：类别有 Reuse 时，OW_GraftBeginRemoval 做完后动手的人身上留一件备用的（OW_GRAFT_SPARE_<行号>，24 游戏小时）。期限内对别人 OW_GraftBegin 同一件：不付金币经验、不用法术，只要坐一次；装上时新接受者受 Reuse 骰出的体质伤害。OW_GraftRemove 硬拆的、死者身上的都不留备用。OW_GetGraftSpare 问还剩几小时，OW_GraftGiveSpare 让脚本给或收回。
- **专用经验池**：fork_graftpool.2da（Class、Level、XP）：每个职业取已到的最高一行，相加。这些职业的等级一变，池子重新填满、上次剩的作废。给自己移植，经验先全部从池子出；给别人移植，池子最多出一半；其余扣自己的经验，不会扣到掉级。OW_GraftPool 问剩多少。
- **拆除**：OW_GraftBeginRemoval 是会那一类的人坐一次 8 小时（被打断就重来）；OW_GraftRemove 立刻拆（硬扯、脚本用）。拆掉后它给的专长与生命代价一起消失。
- **不付代价直接装**：OW_GraftInstall（生来就有的怪物、奖励）。
- 代码：1 好、0 没有这件、−1 不会这一类、−2 制造者种族不对、−3 接受者种族不对、−4 部位已占、−5 这一类已到上限、−6 不能混类、−7 金币不够、−8 经验不够、−9 手上已有工作、−10 离太远、−11 已经有这件、−12 身上没有、−13 前置法术没准备、−14 今天已经做过一次、−15 战斗中、−16 这里不是能做的地方（类别 Lab）。
- 事件 OW_ON_GRAFT：对象＝接受者时 GRAFT、EVENT（1 装上、2 拆下或脱落）、MAKER、WITHERED（1＝自己脱落的）；对象＝制造者时 EVENT 3＝这一次工作被打断、4＝没做完的移植体搁太久死了。
- 引擎不管的：外观（移植体的样子由 Script 栏的脚本自己换，资料线做）；制造、拆除的专属画面（接口需求 227）。

### 记住的地点（Place）

传送、次元门、位面转移这类“去去过的地方”的法术与异能用：每个生物有一张地点清单，玩家在法术书里挑（请求 place-pick：{pick}＝选第几个、{forget}＝删掉第几个；引擎回 places：picked、places 列表的 index、name、area、here）。

- 记在生物变量：OW_PLACES（个数）、OW_PLACE_ 接序号（字符串 `区域标签|x|y|z|朝向|名字`）、OW_PLACE_PICK（选中的序号＋1）。同名＝取代，最多 200 个。
- 模块变量 OW_PLACES_AUTO 设 1：玩家角色进入区域时自动记下（以区域名字为名）。
- 脚本：OW_PlaceAdd、OW_PlaceRemove、OW_PlacePick、OW_PlacePicked、OW_PlaceCount、OW_PlaceName、OW_PlaceLocation。引擎自己不传送，由法术脚本读出地点再跳。
- 熟悉度与落点（需求 117，PHB p.292 传送术、p.262 异界传送；XPH 灵能传送术、灵能异界传送写明“如同该法术”，没有另外的强化规则，所以共用）：每个地点有熟悉度 0–3，OW_PlaceFamiliar 读写（存档里在地点字符串里多一段，旧存档＝0）。脚本传送前 OW_TeleportRoll(熟悉度) 掷表：目标正确／目标误差（再用 OW_TeleportOffset(行程英里) 取位移）／相似地区（由脚本找最近的相似区域；没有就失败）；遇难由引擎重掷，脚本只要扣每人伤害。传送术的距离是每等级 100 英里、同行每 3 级一人（`ForkTeleport.RangeMiles`、`Companions`）。异界传送落点偏差用 OW_PlaneShiftMiles。经典规则：没有这张表，永远目标正确。法术行（spells.2da）仍要资料线加，引擎只给骰表与位移。

### 远程观看与认识的生物（RemoteView）

接口 196（XPH 千里眼感知、遥视、千里手；两套规则都有，模组自己的窥视脚本不动）。

- OW_ViewFrom（生物、观看的生物或无效物件、地点、秒数）：在那个地点或那个生物身上放一个看不见、碰不到、不会动的感应器（标签 OW_VIEW_SENSOR，是一个生物），玩家像附身魔宠一样接管它：镜头、看见与听见的都到那里（别的区域也行），身体留在原地不能行动。放在生物身上就一直跟着它，进别的区域也跟。只有玩家自己的角色、没在控制别的东西时才能开；已有的观看先结束。秒数 0＝直到结束。
- 结束：时间到、脚本 OW_ViewEnd、玩家放手（unpossess-familiar）、身体受伤（同魔宠）、死亡或离开、跟的生物不在了或死了。结束时在身体上发 NWNX 事件 OW_ON_VIEW_END（SENSOR、SUBJECT、REASON＝time 时间到、ended 脚本结束、released 放手、gone 目标不在、body 身体出事、replaced 被新的取代、manifested 透过感应器显能后结束）。OW_ViewBody 由感应器找身体，OW_ViewSensor 由身体找感应器。
- 可在感应器发动的异能（fork_powers 的 Remote＝1）：感应器只会身体已知异能里的这些，由它在原地显现，用身体的显现者等级、属性与专长，扣身体的灵能点。异能脚本跑在感应器上，要身体用 OW_ViewBody。
- 窥视事件（接口 312，XPH 侦测遥视、遥视陷阱）：开始观看时发 NWNX 事件 OW_ON_SCRY，发在被看的生物或物件上（只看地点时发在区域上），以及整数变量 OW_SCRY_WATCH（尺）罩得到那个点的每个生物上。数据：VIEWER、TARGET、SENSOR、SPELL_ID（-1＝不知道）、KIND（view＝感应器观看，script＝脚本自己的窥视）、AREA、POS_X、POS_Y、POS_Z。处理脚本跳过事件＝挡下：OW_ViewFrom 给无效物件，已开的观看以 blocked 结束。不走感应器的窥视由脚本用 OW_NotifyScry 发。观看中跟着生物移动不再重发。
- 感应器能被看见的只有带真知术或识破隐形的生物（遥视陷阱：识破隐形者认得出半实体视点），以及察觉检定过了的生物（接口 328：OW_NOTICED_SENSOR 是这个感应器）；任何生物都听不见它。看得见就能选它当目标：设了生命值的可以攻击，挂了法术效果的可以解除。
- OW_ViewSensorSet（接口 314，PHB 探知的感应器；开始观看后呼叫）：察觉 DC 大于 0＝40 尺内智力 12 以上的生物各掷一次 d20＋智力调整值，过了就记物件变量 OW_NOTICED_SENSOR、发 NWNX 事件 OW_ON_SENSOR_NOTICED（SENSOR），玩家另收到一行提示；施法者等级大于 0＝感应器上挂一个该法术与等级的魔法效果（标签 OW_SENSOR_SPELL），被解除时观看以 dispelled 结束；生命值大于 0＝感应器不再是灵界状态，受到这么多伤害时以 destroyed 结束。
- NUI 面板（接口 315）：观看或附身魔宠、生物时，身体上开的与感应器上开的面板都照常显示，点击与绑定回到开它的那个生物，NuiGetEventPlayer 给的就是它。感应器上的面板在观看结束时关掉。
- 透过视点显能（接口 313，XPH 遥视术）：OW_ViewManifest（身体或感应器、专注 DC＝20、点数倍数＝2）开给正在进行的这次观看，只给一次。感应器学会身体已知的全部异能；每个异能花倍数的灵能点，倍数后的总花费仍不能超过显现者等级（所以只能显现较低级的异能），点数从身体扣；身体的专注灵能可以投进超能专长。显现时用身体掷专注检定（DC＋异能等级），失败异能没有显现、点数照花。目标是感应器自己的异能（个人范围、或对自己显现）落在身体上（接口 328）：异能脚本改在身体上跑，OBJECT_SELF 与目标都是身体，OW_PSI_* 设定照抄到身体。成败都在异能脚本跑完后结束观看（REASON＝manifested）；需要专注维持的异能转给身体维持，过载的伤害落在身体上。感应器在放手后再留 60 秒（看不见、不受玩家控制），让异能脚本的延迟动作还有施法者，然后消失；留超过 60 秒的延迟不保证。经典、PnP 一样。
- 数据要做的：遥视术在 OW_ViewFrom 成功后呼叫 OW_ViewManifest(身体)。遥感术等照原样只靠 fork_powers 的 Remote 栏，不要呼叫。
- OW_ViewSensorSpot（接口 520，XPH 遥视术：看得见隐形者会发现，其他生物要以偵察对抗躲藏；开始观看后呼叫，参数：身体或感应器、静止时的躲藏加值＝40、移动时的躲藏加值＝20）：感应器周围 120 尺内的任何生物（不要求智力）每次观看各掷一次偵察（d20＋偵察技能，每 10 尺减 1）对抗感应器的躲藏（d20＋感应器的躲藏，即身体敏捷的调整值，再加静止或移动的加值；它看着的东西最近 2 秒内动过算移动），不低于就算发现：记 OW_NOTICED_SENSOR、发 OW_ON_SENSOR_NOTICED、可以选它当目标（接口 328），跟智力检定一样。它与 OW_ViewSensorSet 的智力检定二选一，后呼叫的算。数据要做的：遥视术在 OW_ViewFrom 成功后呼叫它。
- OW_ViewSightOnly（接口 517，XPH 遥感术／远距观看；开始观看后呼叫，参数：身体或感应器、1＝只有视觉与听觉，0＝还原）：这次观看的视点只有视觉与听觉，盲视、盲感、颤动感知、真视范围、不屈视觉这类别的感官经感应器得不到任何资讯（视点的察看范围、暗视与照明照旧）；没有观看时回 2。观看结束就失效，不进存档。数据要做的：遥感术在 OW_ViewFrom 成功后呼叫它。
- 感应器不进存档：存档时略过，读档后没有观看。
- 认识的生物：玩家角色看见的生物（经感应器看见的也算）都记下，问清单时把队友补进去，脚本也可用 OW_KnownCreatureAdd 加。遥视、窥视术、传讯这类“认识的生物”法术用：玩家在法术书里挑（请求 creature-pick：{pick}＝选第几个、{forget}＝删掉第几个；引擎回 known-creatures：picked、creatures 列表的 index、name、area、here、party），脚本用 OW_KnownCreaturePick；法术脚本用 OW_KnownCreaturePicked、OW_KnownCreatureObject 读出来。
- 记在生物变量：OW_KNOWN（个数）、OW_KNOWN_ 接序号（字符串 `物件号|标签|名字`）、OW_KNOWN_PICK（选中的序号＋1），随生物存档。超过 100 个丢最旧的。找不到同一个物件时，用同标签同名字的第一个生物；都没有＝无效物件（仍留在清单上）。
- 脚本：OW_KnownCreatureCount、OW_KnownCreatureAdd、OW_KnownCreatureRemove、OW_KnownCreaturePick、OW_KnownCreaturePicked、OW_KnownCreatureName、OW_KnownCreatureObject。

### 物品与生物的关联（ItemLink）

接口 319（XPH 遥视术、PHB 探知：持有目标的画像、物品、身体部分会改变熟悉度与豁免）。两套规则都有。只有脚本会设，引擎不自动标记。

- OW_ItemLinkSet（物品、生物、种类）：种类 1 画像（豁免 -2）、2 私人物品或衣物（-4）、3 身体部分（-10）、0 解除。记在物品变量 OW_LINK_CREATURE（字符串 `物件号|标签|名字`）与 OW_LINK_KIND，随物品存档。
- OW_ItemLinkKind（物品或生物、目标）：这件物品，或这个生物身上穿戴与携带（含容器里）的最亲近一件。豁免调整值由法术脚本自己套。

### 只影响远程的风（RangedWind）

接口 318（XPH 御风术；DMG 风力表）。两套规则都有。只影响远程武器攻击（含投掷），射线等接触攻击不算。

- OW_EffectRangedWind（效果、风力）：身上带着它的生物，它射出的和射向它的远程攻击都受影响。大于 0＝攻击减值（强风 2、烈风 4）；-1＝射不中（暴风以上）；0＝取消。随效果存档。
- 整个区域：区域整数变量 OW_RANGED_WIND，写法相同。局部的风用区域效果的进出脚本给生物上效果。
- 穿过的风区（接口 327，XPH 控制气流）：区域里任何物件（区域效果、置放物、路径点）带整数变量 OW_WIND_ZONE（写法相同）就是一块风区：以它为圆心、浮点变量 OW_WIND_ZONE_RADIUS（米）为半径的圆；没设半径的区域效果用它自己的形状。射手到目标的直线（从上往下看）经过风区就受它的风，不管两边站在哪里。随物件存档。
- 风墙（接口 524，PHB 风墙 p.301：普通箭矢、弩矢、投掷武器被偏转而落空）：风区物件再带浮点变量 OW_WIND_ZONE_LENGTH（米）＝一道墙，沿物件的朝向（GetFacing）延伸，射击直线（从上往下看）跟这一道线段相交就算穿过，朝向与射线平行的不算。OW_WIND_ZONE 写 -1＝射不中。整数变量 OW_WIND_ZONE_NORMAL 非 0＝只拦普通投射物：武器（物品）带整数变量 OW_MASSIVE_MISSILE 非 0 的（巨人的巨石、弩炮箭）穿过它不受影响。墙拦小型飞行生物、吹散气体烟雾，引擎不做，脚本自己用风区外的东西处理。长度与高度（每级 10 尺×5 尺）由法术脚本算。
- 几股风不叠加，取最重的一股。

### 随机天气与风（RandomWeather）

接口 506（DMG 第三章「天气」，表 3-23 随机天气、表 3-24 风力效果；SRD 的 Weather 同一套）。只在 PnP 规则下，跟「地形与天气」（环境）那一项走；经典不做，风仍由设计者与脚本手设。

- 谁会掷：每个露天区域（Flags 里不是室内、也不是地下），每个游戏小时一次；模块整数 OW_WEATHER_HOURS 可改间隔（小时数），-1＝不做。区域整数 OW_WEATHER_FIXED 非 0 的区域不动，留给设计者。读档时天气的进度（风暴还剩多久）随存档；没有天气的旧存档在第一次掷之前是平静。
- 表（寒带／温带／沙漠）：百分骰 01–70 正常（平静；依季节，我们算平静；炎热平静）；71–80 异常（热浪 01–30 或骤寒 31–100；热浪 01–50 或骤寒 51–100；刮风）；81–90 恶劣（降水；降水；刮风）；91–99 风暴（冰雪暴；雷暴或冰雪暴；沙尘暴）；100 强烈风暴（风雪暴；暴风、风雪暴、飓风或龙卷风各四分之一；豪雨）。冰雪暴与风雪暴、雪与雪雨只在会结冰时有：寒带，或温带的冬天（月份 12、1、2）；不结冰时冰雪暴改雷暴、风雪暴改暴风、雪改雨、雪雨改雨。
- 风速（英里／时）：平静 0–10（正常、热浪、骤寒、降水、豪雨），刮风 11–30，风暴（雷暴、冰雪暴、沙尘暴）31–50，暴风与风雪暴 51–74，飓风 75–174，龙卷风 175–300，都是在范围里随机。书上没有直接给强烈沙尘暴（风暴级风力、少数）的几率，所以不做；设计者要有，自己写 OW_WIND 与 OW_DUST（区域整数 OW_WEATHER_FIXED 留给自己）。
- 持续：降水与豪雨 2d4 小时，风暴（沙尘暴、冰雪暴、雷暴）2d4-1 小时，暴风 1d6 小时，风雪暴 1d3 天，飓风 24–48 小时（对一地真正有影响的时间），龙卷风 1d6×10 分钟；十次雷暴有一次自带一场龙卷风，在雷暴期间的某个时刻起 1d6×10 分钟，这段时间风速是龙卷风的，之后回到雷暴的风。持续期间新的一掷不会换掉它，只是风速与风向跟着变。结束就回到平静，OW_DUST 一并收掉。热浪与骤寒书上没给持续时间，每次掷都重来。
- OW_WEATHER（脚本读）：0 正常、1 热浪、2 骤寒、3 刮风、4 降水、5 雷暴、6 冰雪暴、7 沙尘暴、8 暴风、9 风雪暴、10 飓风、11 龙卷风、12 豪雨。OW_WEATHER_PRECIP：1 雾（降水里 01–30）、2 雨（31–90）、3 雪、4 雪雨（91–100）。温度（热浪＋10 度、骤寒−10 度）与降水的画面、声音都不由这个系统做，脚本读 OW_WEATHER 自己处理。
- 变量与读它的东西：OW_WIND、OW_WIND_DIR、OW_WAVES 是飞行、游泳读的那三个整数（区域、触发器、模块都可以设，这里只写区域）。书上的风力效果（强风吹倒小东西等）由读风的地方处理。

- 龙卷风漏斗（接口 542，SRD 天气：龙卷风约 30 英里／时、吸人、强韧 DC 30）：随机天气选到龙卷风，或雷暴带来龙卷风那一阵，区域里就放一个标签 OW_TORNADO 的漏斗（置放物，带整数 OW_TORNADO_WEATHER 记号，找它用这个记号），位置随机，顺着区域的 OW_WIND_DIR 以约 13.4 米／秒前进，出界从另一边进来；龙卷风结束（持续时间照上面：天气 1d6×10 分钟）漏斗就拿掉。吸人与卷人（吸力范围 OW_TORNADO_PULL、卷入范围 OW_TORNADO_RADIUS）是 ForkWindSystem 做的，两个范围、速度和外观可由表 fork_tornado 设。外观先用隐形物件，模型与音效等 O 线给资料。设计者自己放的 OW_TORNADO 物件不受影响（只有带 OW_TORNADO_WEATHER 记号的才由天气管）。
### 最近的事（Trace）

接口 253、254、255（XPH 侦测传送、追踪传送、阅读物体、心灵占卜、超能感应；两套规则都有）。引擎记“谁、什么时候、在哪里、做了什么”，同一份纪录三种问法：

- 区域：在这里发生的事——从这里传走、传到这里、进出、攻击、施法、脚本自己记的。
- 生物：自己做的与别人对它做的——传送、进出区域、跟谁打（双方都记）、用了什么法术或异能、拿到与失去的物品。
- 物品：经手的人——每个拿到它、失去它的生物，从谁那里拿到、在哪里。物品带着自己的纪录转手。
- 种类（位元）：1 传送（走门与区域转换、卡住被挪、跳跃落地、遥视感应器、DM 移动都不算；同区域 10 尺以内也不算；地点＝出发处，去处＝目的地）、2 进入区域、4 离开区域、8 攻击（另一方＝被攻击的；同一对 30 秒内只记一次）、16 法术（数值＝spells.2da 列，另一方＝目标物件）、32 拿到物品（物品上：另一方＝从谁或哪个容器来，无效＝新做出来；生物上：另一方＝物品；数值＝叠数）、64 失去物品（另一方＝物品）、128 脚本自己记的（`AddTrace`：数值、文字由脚本定）。
- 生成、复制、读档、反序列化、玩家登入时身上带的物品与第一次放进区域都不记（不算拿到、不算进入），所以读进来再存回去不会多出变量。
- 名字、种族、性别、年龄记的是当时的；物件之后可能已经不在。时间用游戏时钟，秒数是游戏时间的秒（一小时＝模组的每小时分钟数）。
- 记在各物件的字符串变量 OW_TRACE，随存档；旧存档没有＝空的。每个物件最多留 OW_TRACE_MAX 条（模块，默认 100），超过 OW_TRACE_HOURS 游戏小时（模块，默认 24）的丢掉；模块 OW_TRACE_OFF＝1 什么都不记。
- 脚本：OW_TraceCount、OW_RecentTeleports（＝区域的传送条数）、OW_Trace（读一条，回种类，之后用 OW_TraceAge、OW_TraceActor、OW_TraceActorName、OW_TraceActorRace、OW_TraceActorGender、OW_TraceActorAge、OW_TraceOther、OW_TraceOtherName、OW_TraceValue、OW_TraceFrom、OW_TraceTo、OW_TraceText 取各栏）、OW_AddTrace。追踪传送：读区域最近一条传送的 OW_TraceTo，再 JumpToLocation 跟过去。

### 先攻加值效果（EffectInitiative）

接口 202（CPsi 神圣心智的知觉灵光、时间斗篷这类有期限、会叠的先攻加值；两套规则都有）。

- OW_EffectInitiative（加值、类型）给一个不显示图示的效果，套在生物上时它的先攻加上那个数（负数＝减值）。跟一般效果一样可给期限、标签、连结，会被移除、驱散、存档。
- 类型：OW_BONUS_UNTYPED 0 无类型、MORALE 1 士气、INSIGHT 2 洞察、LUCK 3 幸运、COMPETENCE 4 熟练、ENHANCEMENT 5 增强、CIRCUMSTANCE 6 环境、SACRED 7 神圣、PROFANE 8 邪恶。同类型只算最高的；无类型、环境与所有减值都相加。
- 记在效果的第四个字符串：OW_INITIATIVE| 接 `加值|类型`。旧引擎没有这个接口时给一个什么都不做的效果。

### 持续期间用一次的加值（EffectSaveOnce、EffectConfirmOnce）

接口 219（CPsi 战争之魂：持续期间一次 +10 洞察豁免、一次重击威胁自动确认；两套规则都有）。

- OW_EffectSaveOnce（加值）：不显示图示的效果。持续期间第一次「失败、而加上这个数就会成功」的豁免（自然骰 1 不算）自动加上去并成功，效果随即移除；等于让受术者挑在要紧的那一次用。身上有好几个时，用够用的最小那个。
- OW_EffectConfirmOnce（）：不显示图示的效果。持续期间第一次重击威胁的确认骰没过、而目标不免疫重击时，直接确认，效果随即移除。
- 两个都要单独套用（不要连结别的效果），给期限就到期消失；会被驱散、移除、存档。效果第四个字符串：OW_ONCE_FX| 接 `save|加值` 或 `confirm`。旧引擎给一个什么都不做的效果。
- 跟需求 76 的生物变量 OW_AFTER_BONUS 分开算，变量先用。

### 持续期间用一次的重掷与加值（EffectRerollOnce、EffectBonusOnce）

接口 293（《灵能全书》第二次机会、心灵预兆：下一次攻击、豁免、属性或技能检定任选一种；两套规则都有）。

- 种类位相加：1 攻击检定（含接触攻击）、2 豁免、8 技能检定、16 属性检定。涵盖的几类里哪一类先发生就用掉整个效果。
- OW_EffectRerollOnce（种类位）：涵盖的掷骰第一次失败时重掷，以新结果为准。
- OW_EffectBonusOnce（加值、种类位）：涵盖的掷骰第一次「失败、而加上这个数就会成功」时加上去（攻击、豁免自然骰 1 不算）；身上有好几个时用够用的最小那个。
- 需求 642 第 2 项（版本 509）：种类位再加 32（常量 OW_ONCE_ALWAYS）＝不等结果会不会改变，下一次涵盖的掷骰就加上并用掉（多个时用最大的）。不加 32 是默认：只在会让失败变成功时用（XPH 预知类「看到结果才决定」，引擎掷骰不能暂停）。灵能脚本可用 fork_powers 的 Choices 让显能者在法术书里选哪一种。
- 引擎自己问的：攻击检定、接触攻击、豁免、有难度的技能检定（引擎的与脚本的 GetIsSkillSuccessful）。取 20 与没有难度的对抗掷骰不问。属性检定引擎不问：掷属性检定的脚本在失败后调 OW_TakeRerollOnce（生物、16）重掷，或 OW_TakeBonusOnce（生物、16、差多少）拿加值。
- 跟一般效果一样给期限、驱散、移除、存档；要单独套用（不要连结别的效果）。效果第四个字符串：OW_ONCE_FX| 接 `reroll|0|种类位` 或 `bonus|加值|种类位`。旧引擎给一个什么都不做的效果。
- 另外：生物变量 OW_REROLL 现在脚本的 GetIsSkillSuccessful 失败时也会重掷（原来只有引擎的技能检定和豁免）。

### 持续期间用一次的未命中（EffectMissOnce）

需求 417 第 9 项（预知时刻、预兆：把一次攻击变成未命中）。
- OW_EffectMissOnce（种类位）：不显示图示的效果。种类位 1 近战、2 远程武器、4 接触攻击（法术的接触攻击也算），相加，0 或没给＝全部。身上有它的生物被打，第一下本来会命中的攻击改判未命中（战斗回馈 Foreseen），效果随即移除；本来就没中的不用掉它。跟 OW_EffectBonusOnce 一样要单独套用，给期限就到期消失，会被驱散、移除、存档。旧引擎给一个什么都不做的效果。两套规则都有。
- 「下一次检定的洞察加值」已经有：攻击、豁免、技能、属性检定的一次性加值用 OW_EffectBonusOnce 与 OW_EffectRerollOnce（接口 293）、生物变量 OW_AFTER_BONUS、OW_SKILL_ONCE、OW_CHECK_ONCE、效果标签 OW_NEXT_ATTACK 与 OW_AC_NEXT_INSIGHT（下一次被攻击时的 AC 洞察加值）。这次没有新钩子，只补了「改判未命中」。
- 只挡远程的伤害减免（防箭术，需求 417 第 8 项）：不用新接口。EffectDamageReduction 的第四个参数非 0＝只对远程攻击算（引擎本来就读它：近战的攻击不被它减免）；与 OW_ReductionBypass 的条件文字合用，例如「10/魔法、只对远程」＝第四个参数给 1、条件文字给 `magic`。

### 吊起与坠落（Hoist、HoistMove、HoistDrop）

需求 417 第 10 项（奥提路克念动球、反重力：抬起、搬运被困的生物，吊到空中再摔下；原来用麻痹代替）。
- OW_Hoist（生物、尺数）：把不会自己飞的生物升到离地那么高，用的是飞行高度局部整数 OW_FLY（分米），所以客户端把它画在空中，地面规则当它离地；以 2 米／秒升降。局部整数 OW_HOISTED＝1 记着它被吊着。自己会飞的生物回 -2、不动。吊着时不能走动是法术自己的事（定身效果）。
- OW_HoistMove（生物、位置）：把它（吊着的或被困的）横着搬到同一区域的另一处，保持高度；位置要有地可站。
- OW_HoistDrop（生物）：放手。照书的坠落伤害：吊得多高，每 10 尺 1d6、最多 20d6（重力骰、坠落减免 OW_FALL_REDUCE、盗贼的缓降与羽落术都照算），一次扣；落地后清掉 OW_FLY 与 OW_HOISTED。回传伤害点数（羽落术、没有重力＝0），没被吊着回 -1。
- 两套规则都有。吊得很高的生物不会被飞行系统（ForkFlight）收回：只有会飞的生物才归它管。

### 号令植物的第二用法（AnimatePlant、PlantRest、PlantLeft、IsPlantObject）

需求 415 第 6 项。普通植物（树、灌木、藤：放置物）或植物生物暂时当作施法者指挥的生物，时间到变回植物。两套规则都有。
- 植物生物（种族标签含 Plant，或有局部整数 OW_PLANT 的生物）：编进主人的麾下（受控的随从，跟随、攻击、守卫都用一般随从指令），到时放回原阵营。已有主人的回 -6。
- 放置物植物：换成脚本给的生物蓝图（由脚本按植物大小选，生命骰上限同样由脚本传入），放置物整个状态存在生物的内部字串里；到时间、被 `PlantRest` 叫停或主人没了，放置物原样立在生物现在站的地方（地面踩得到的碰撞跟着刷新）。生物若被打死，植物就是死了，不复原。
- 拴绳：根生的植物可限制离开原地的距离（米，从受指挥那一刻站的位置量）；每 0.5 秒查一次，超出就拉回边缘并清掉动作；很小的数就只能就地攻击。0＝不限。
- 剩余秒数是生物局部浮点 OW_ANIM_LEFT（引擎倒数，存档保留；已被指挥时再给一次＝重设时间）。时间是真实世界时间秒数。
- 号令植物施法者的用法：法术脚本先 OW_IsPlantObject 找目标，再 OW_AnimatePlant(植物, 秒数, 施法者, 蓝图, 拴绳, 生命骰上限)；法术的豁免、范围、总生命骰数由法术脚本自己算。

### 暗门与隐藏物件（SecretMark、SecretFound、SecretKnown）

需求 417 第 11 项（侦测暗门；原来靠本地变量或标签字样判断）。
- OW_SecretMark（门或放置物、搜索难度）：物件的局部整数 OW_SECRET＝搜索难度（大于 0 才是暗物件）。没人找到前，玩家客户端完全不被告知它的存在（同隐形生物的做法；DM 看得到），但它还在原地，关着的暗门照样挡路。
- 找到：玩家这边的生物（含随从）每回合在搜索范围内（同陷阱搜索：侦测模式全额、否则减半；难度超过 MAX_NON_ROGUE_DETECT_LEVEL 只有盗贼）对它掷一次搜索检定；脚本也可以用 OW_SecretFound 直接给（侦测暗门术）。找到后局部整数 OW_SECRET_FOUND＝1，所有玩家从此都看得到，随物件存档；找到的玩家看到一行提示。已知的限制：找到是整队共享，不分哪个玩家。
- OW_SecretKnown：已找到或根本不是暗物件＝1，还藏着＝2。两套规则都有。

### 幻象与第二视点（通知）

需求 417 第 12、13 项。引擎先存状态、发通知；画面与声音是客户端的事，客户端目前还不画。
- 第二视点（窥视之眼、魔宠之眼）：能看到眼睛所见的部分早就有（玩家局部物件 OW_SEES_WITH 指向一个生物，同一区域；见变量表）。这次新增世界系统 ForkViewpoint，每 0.5 秒给设了 OW_SEES_WITH 的玩家发通知 viewpoint：{eye, x, y, z, facing}（眼睛的物件号、位置含飞行高度、朝向度数），眼睛移动超过 0.25 米或转向超过 5 度才重发；不再有眼睛（拿掉、死了、换区域）发 {eye:0}；客户端也可以送 viewpoint 请求要现状。客户端用它画第二个画面或把镜头移过去。
- 幻象的影像与声音：OW_Illusion 在某处造一个「影像」或「声音」（鬼魅音效、幻觉影像、程序影像），引擎记着（ForkIllusion），给整个区域发通知 illusion：{id, caster, kind, x, y, z, text, radius, seconds}，结束或时间到发 illusion-end：{id}；客户端送 illusions 请求（进区域时）可取回仍在进行的。检定识破、影像淡化是法术脚本自己的事。改变一个生物的外观（面纱术、高等幻象的伪装）不在这里，用每个观看者各看各的外观（NWNX_Appearance）。

### 能量伤害骰增减（EffectEnergyDice）

接口 224（CPsi 能量操控：一个寒冷、闪电、火焰或音波伤害的法术、异能或喷吐多或少 5 个伤害骰；两套规则都有）。

- OW_EffectEnergyDice（骰数、距离＝0）：不显示图示的效果。距离 0：效果所在生物的下一个这类能力；给距离（米）：伤害落下时离带效果者这么近的任何生物（含自己）的下一个这类能力，几个都在范围内时用最近的。
- 第一个碰到的能力把它用掉（效果移除），那个能力在 12 秒内打到的每个目标都改。对带效果者敌对、又有法术抗力的生物，先掷 d20＋效果的施法者等级对抗法术抗力，没过也算用掉。
- 「可变伤害」＝能力的脚本掷的骰：引擎记下生物的脚本最后一次掷的 d2–d12（骰面与骰数），伤害前没掷骰的不动。多的骰另外掷了加上；少的照比例扣（10 骰少 5 骰＝减半），最少到 0 骰。只看这四种伤害类型。
- 效果第四个字符串：OW_ENERGY_DICE| 接 `骰数|距离`。旧引擎给一个什么都不做的效果。

### 下一个可变效果取最小（EffectMinimizeNext）

接口 236（CPsi 能量抑制：到你下回合结束前，影响你的下一个法术、异能、类法术或类灵能能力，骰子全当 1；被 5d6 射线打中只受 5 点；两套规则都有）。

- OW_EffectMinimizeNext（尺＝0）：尺大于 0（需求 565 第 8 项，能量抑制增幅）时，同一次施放对带效果者身边这么多尺内的所有生物也取最小（效果仍由带效果者用掉）。不显示图示的效果，单独套用、给期限（到下回合结束＝12 秒）。第一个伤害或治疗落到带效果者身上的法术／异能把它用掉（效果移除），那个法术 12 秒内落到这个生物身上的伤害、治疗都取最小。只算带效果的这个生物，同一法术的其他目标照常。
- 「可变数值」＝法术脚本掷的骰：脚本每掷一次 d2–d12，超过最小值（骰数）的部分累加在掷骰的物件上；EffectDamage、EffectHeal 造出来时带走累积的这份（`Effect.DiceExcess`）并归零；取最小＝减掉这份，最少 0。没掷骰的伤害不动，效果也留着。
- 先扣这份，再算引擎做的强效（Empower）、能量操控等；版本 533 起：脚本自己乘的强效按强效后的最小值算；属性伤害（EffectAbilityDecrease）、负向等级、临时生命值是骰出来的也一样取最小（最少 1）。
- 效果第四个字符串：OW_MINIMIZE_NEXT。旧引擎给一个什么都不做的效果。

### 对某个对象的数值（FavoredEnemyBonus、SkillRankVersus）

接口 77（PRC8 自己跑的攻击轮和唬骗／察言观色对抗要知道对手是谁）。

- OW_FavoredEnemyBonus（生物、对象）：生物打这个对象的宿敌伤害加值。桌面规则按 3.5《玩家手册》第 46 页（每种宿敌各自的加值），经典规则（OW_RULES_CLASSIC）照原版 1＋游侠等级÷5。不是宿敌、对象不是生物都是 0。旧引擎 0。
- OW_SkillRankVersus（生物、技能、对象）：GetSkillRank 加上只在对方是这个对象时才算的部分（宿敌、fork_foe、种族对种族、OW_VersusCreature 的效果等），对抗检定用。不消耗任何一次性加值，不掷骰。用不了的技能 -1；旧引擎 0（改用 GetSkillRank）。

### 一个物件挂多支受伤脚本（AddDamageScript）

接口 300（《灵能全书》命运连结、分担痛苦、能量反击、意志坚壁；两套规则都有）。

- OW_AddDamageScript（物件、标签、脚本名）：物件快受伤时跑这支脚本；同一标签再挂＝换脚本、位置不变。OW_RemoveDamageScript（物件、标签）拿掉。标签和脚本名不能含 `;` 或 `=`。
- 跟 NWNX_Damage 的 DAMAGE 事件同一时机：先跑物件自己的（或全局的）NWNX_Damage 脚本，再按挂上的先后跑这些；每支的 OBJECT_SELF 是受伤的物件，用 NWNX_Damage_GetDamageEventData／SetDamageEventData 读改伤害，后面的看到前面改完的数。
- 记在物件局部字符串 OW_DAMAGE_SCRIPTS（`标签=脚本;标签2=脚本2`），随物件存档。效果结束时由脚本自己拿掉。旧引擎上不起作用。
- 旁人受伤（需求 345）：OW_AddNearDamageScript（生物、标签、脚本名）挂的脚本，在**别的生物**（半径内，局部浮点数 OW_NEAR_DAMAGE_RANGE，单位米，缺省 3.0 约 10 尺）快受伤时跑，排在受伤者自己的脚本之后；OBJECT_SELF 是挂脚本的这个生物，读改的是受伤者的伤害事件（改成什么受伤者就受什么，守护＝改成 0 再自己受），跑的时候这个生物的局部对象 OW_NEAR_VICTIM（谁受伤）、OW_NEAR_DAMAGER（谁打的）有值，跑完清掉。谁算盟友（GetIsFriend）与即时动作（`OpenWinter.SpendAction`，每轮一次）由脚本自己判断；推迟伤害（时间灵域）＝脚本把伤害改 0 再自己一轮后补上。记在局部字符串 OW_NEAR_DAMAGE_SCRIPTS，随生物存档。

### 只对某个生物有效的效果（VersusCreature）

接口 261（CPsi 迷恋术等魅惑：唬骗、交涉、威吓、察言观色的加值只对被吸引的那个生物；两套规则都有）。

- OW_VersusCreature（效果、生物）：效果里 VersusRacialTypeEffect 能套的部分（技能、豁免、攻击、伤害、AC、隐蔽、免疫等）改成只在对方是那个生物时算，跟「对某种族」一样（`EffectQueries.AppliesVersus`），不算进角色表上的平常数值。给 OBJECT_INVALID＝又对谁都算。回传改好的副本，原效果不变。
- 技能检定的对方：脚本的 GetIsSkillSuccessful 用 OBJECT_SELF（对话里就是说话的 NPC）；引擎自己对某人的检定用那个人。豁免用 WillSave 等的 oSaveVersus。
- 引擎的对抗检定也算（接口 289）：佯攻（佯攻者的唬骗、被佯攻者的察言观色；后者要有察言观色那列或 OW_SENSE_MOTIVE_SKILL）、说谎与直觉（`OpenWinter.Bluff`、聊天里标成谎话的话）双方。
- 跟效果一起存档（`Effect.VersusCreature`）。旧引擎原样传回效果（变成对谁都算）。

### 单一观察者察觉不到某生物（MarkUnaware）

接口 287（XPH 遮蔽心灵／群体遮蔽心灵：从目标的意识里抹掉施法者的一切信息；两套规则都有）。

- OW_EffectUnaware（要藏起来的生物）：回传一个效果，套在观察者身上。效果在身上期间，观察者任何感官都察觉不到那个生物：视觉、听觉、盲感、盲视、嗅觉、震颤感知、借别人的眼睛、同一队伍都不算数。群体版给每个目标各套一个。
- 套上的当下观察者就从感知里丢掉它（照常给“听不到”“看不见”的 OnPerception），之后不能攻击它、不能对它施法（正在打的立刻停），藏匿检定也不掷。玩家观察者看不到它的模型，也收不到它说的话。
- 只对这一个观察者：别人照常察觉它；范围效果照样打到它；它打观察者时算看不见的攻击者（观察者措手不及、攻击方 +2）。观察者挨打后效果不会自己解除，能力要“攻击就结束”由脚本自己移除。
- 结束方式跟一般效果一样（时间到、解除魔法、RemoveEffect），结束后下一次感知照常重新察觉。跟效果一起存档（`Effect.UnawareOf`），认的是那个对象。旧引擎回传一个什么都不做的效果。

### 区域风向（OW_AreaWind）

接口 304（XPH 星质蔓生怪、星质形态的逆风顺风限制；两套规则都有）。引擎早已有 NWNX_Area 的 GetAreaWind，ow_inc 补一个直接取向量的包装。

- OW_AreaWind（区域）：回传脚本用 SetAreaWind 设的风：吹去的方向，长度＝风力大小。没设过（区域档的风力没有方向）、旧引擎＝零向量。
- 顺风、逆风：拿移动方向与这个向量做内积，正＝顺风，负＝逆风。

### 同一区域的位面层（OW_PlaneLayerSet）

接口 330（DMG 3.5 以太位面、阴影位面与物质位面并存）。只在 PnP 且位面特性（PnpRule.PlaneTraits）开着时生效；经典规则或关掉时一律当物质层，设过的值留着不用。

- OW_PlaneLayerSet（生物或物件、层）：OW_PLANE_LAYER_MATERIAL 0、ETHEREAL 1、SHADOW 2、FORCE 3（只给物件：力场，同时在每一层）。记在整数变量 OW_PLANE_LAYER，随存档；旧存档都是物质层。置放物、门、物品也可以设（以太界的东西、力场墙）。OW_PlaneLayerGet（物件）回所在层。
- 感知（看见与听见同一套）：同层互相看得见；以太层看得见 60 尺内的物质层，阴影层看得见物质层；物质层看不见阴影层，看得见以太层只限能看见以太的生物（种族特性 ForkPnpSeeEthereal、变量 OW_SEE_ETHEREAL）；以太层与阴影层互相看不见；力场每一层都看得见。看不见的不会送到玩家画面上。
- 只有同层（或对方是力场）才碰得到：近战、远程攻击（含借机攻击）、对生物或物件施法与显能（对自己不算）、法术范围（GetFirstObjectInShape 由生物的脚本问时只列碰得到的）、生物互相推挤碰撞、捡地上的物品。例外：物质层施放、带力场描述符（spells／prc_spells 的 Descriptor 或 PRC_Descriptor 有 force）的法术与异能也碰得到以太层（DMG：力场效果延伸进以太位面）。
- 以太层的移动：穿过物质的墙、关着的门、置放物，水面、熔岩、坑洞上照样飘过，在墙里保持原来的高度；只有以太层与力场层的物件挡得住，区域边界照旧。寻路也照这套走。
- 画面：不在物质层的生物画成半透明。在以太层的玩家整个画面蒙上一层灰蓝的雾，在阴影层的变暗（`ObjectFlags.EtherealView`／`ShadowView`，客户端 `EffectPlayer.Conditions`）。
- 以太化、幽影步、虚体漫游、闪现术等法术与种族要接这个由 G8／P／B 在脚本里呼叫。

### 风对生物（OW_WindEffect）

接口 323（XPH 星质形态、PHB 气化形态；DMG 3.5 第 95 页表 3-24 风力效果）。两套规则都有。

- OW_WindEffect（生物、风力）：风力 OW_WIND_LIGHT 0、MODERATE 1、STRONG 2、SEVERE 3、WINDSTORM 4、HURRICANE 5、TORNADO 6。回传 OW_WIND_NONE 0、OW_WIND_CHECKED 1（受阻）、OW_WIND_KNOCKED_DOWN 2（吹倒）、OW_WIND_BLOWN_AWAY 3（吹走），照表按体型算。OW_WindSaveDC（风力）＝强韧豁免 DC（10、15、18、20、30）。吹倒、吹走、受阻的实际处理（倒地、滚多远、非致命伤害）由脚本做。
- 生物整数变量 OW_WIND_SIZE：风把它当小这么多级的体型。OW_WIND_BLOWN 非 0：强风以上一律吹走（气态生物）。随生物存档。
- 引擎自己用到的：位面狂风（fork_planes Special＝wind，喧癫）吹倒的「微型以下」按风看到的体型算，OW_WIND_BLOWN 的生物也会被吹倒。区域风（OW_AreaWind）多大算哪一级由脚本自己定。

### 水面行走（MarkWaterWalk）

接口 302（XPH 身体平衡；两套规则都有）。

- OW_EffectWaterWalk（效果、开＝真）：回传同一个效果的副本；身上带着它的生物把深水当地面走。长期的直接设生物整数变量 OW_WATERWALK＝1。
- 走路速度、走路动作照常；不算游泳：不掷游泳检定、不会溺水、水里才有的效果（离水即干渴的种族补水等）不算在水里。会游泳的生物带着它时也是在水面走。飞行中不受影响。
- 客户端把它画在水面（地块地面高度下 0.15 米，游泳者是下 1 米）。服务器上的位置仍是水域走网格的高度（有的地块是水底），距离、视线跟游泳者一样算。
- 效果结束时还在深水上、又不会游泳的生物，移到最近的地面（40 米内）；会游泳的原地改成游泳。直接拿掉变量 OW_WATERWALK 不会搬人。
- 跟效果一起存档（`Effect.WaterWalk`）。旧引擎原样传回效果，要过水仍靠游泳速度（游过去）。

### 暂时存在的物品（CreateTempItem）

接口 225（《灵能全书》次级／高级／真实造物术、召唤护甲；两套规则都有）。

- OW_CreateTempItem（目标、蓝图、期限、数量＝1、离身秒数＝0）：照 CreateItemOnObject 做出物品，物品上放一个不显示的暂时魔法效果，期限就是效果的期限；效果没了（到期、被驱散、被移除）物品就销毁，不管在哪。回物品，做不出来回无效物件。
- 商店不收（卖不掉）。
- 可叠放的物品（接口 276）：限期物品只跟同时消失的叠在一起，不会并进永久的堆或期限不同的堆；从它分出、复制出的一份带同样的剩余期限。
- 神莓这类“限期、能用、当一餐”的东西这样组合：可叠放的蓝图带特殊能力（只对自己、单次使用）属性，用 OW_CreateTempItem 做出所需数量；物品局部字符串 OW_ON_ACTIVATE 指向脚本，脚本给治疗（每天上限由脚本自己记），并在使用者身上设局部整数 OW_EAT＝1（算吃了一份）。可叠放的堆上不要设 OW_FOOD：它按整件物品算份数，不按堆里的个数。分堆、复制是否带着物品的局部变量照物品系统原本的做法。
- 离身秒数大于 0：从身上脱下（不在任何装备栏）满这么久也消失，中途穿回去重算（召唤护甲：12.0，两轮）。要直接穿上就接着用 ActionEquipItem。
- 期限依材质由脚本自己算（造物术的材质表照原书）；挑物品的对话或面板、鬼斧神工的「照制作技能完成」不在这个接口，等 K2 打造物品。
- 效果第四个字符串：OW_TEMP_ITEM| 接离身秒数；物品变量 OW_TEMP_OFF 是引擎记脱下次数用的。旧引擎就是普通的 CreateItemOnObject，不会消失。

### 不死特性效果（EffectUndeadTraits）

接口 222（冥河帷幕之类：让不是不死生物的生物得到不死特性；两套规则都有）。

- OW_EffectUndeadTraits（部分＝0）：不显示图示的效果，部分是下面几项相加，0＝全部。效果移除、到期、被驱散就没了。
- 1 强韧：要过强韧豁免的东西都免疫（豁免回 2，免疫）。2 疲劳：不会疲乏、力竭。4 非致命：不受非致命伤害。8 无体质：体质不加也不减生命值（3.5 不死生物没有体质）。16 正负能量反转：法术的治疗变成同量的正能量伤害，负能量伤害变成治疗；种族本来就是不死生物的不改，留给脚本照旧处理。32 不呼吸：不会淹死、窒息。
- 64 只免体能属性伤害（需求 565 第 6 项，晦暗之纱）：力量、敏捷、体质的属性伤害落不下来，别的属性照受；不在“全部”里，要单独传 64（ow_inc 常数 OW_UNDEAD_PHYSICAL）。巨创致死免疫：引擎没有 PnP 巨创致死规则（一击 50 点以上强韧 DC 15），没有东西可免疫，不加位。
- 心灵、毒、睡眠、麻痹、震慑、疾病、死亡、重击、偷袭、属性减值、负等级用原版的 EffectImmunity，跟这个效果连结在一起。
- OW_HasUndeadTraits（生物、部分＝0）：种族是不死生物，或带这效果的那部分，就是 TRUE。旧引擎只看种族。ow_inc 有常数 OW_UNDEAD_FORTITUDE、OW_UNDEAD_FATIGUE、OW_UNDEAD_NONLETHAL、OW_UNDEAD_NO_CON、OW_UNDEAD_INVERSION、OW_UNDEAD_NO_BREATH、OW_UNDEAD_ALL。
- 效果第四个字符串：OW_UNDEAD_TRAITS| 接部分的数字。旧引擎给一个什么都不做的效果。

### 祝圣与亵渎（UndeadCreationBlocked）

接口 228、229（PH 3.5 p.212 祝圣术、《完美神力》p.58 神圣驱魔师崇圣存在，专长 27050；两套规则都有）。

- 亵渎：生物身上有 PRC 亵渎术的效果（法术列 2342、3987、3988，或标签 EFFECT_DESECRATE_AURA），就算站在亵渎范围里或被亵渎术指定，两者不分。
- 崇圣存在：20 尺内的不死生物攻击、伤害、豁免 −1。驱魔师自己被亵渎时不给这 −1；只有这种被压住的驱魔师在 20 尺内时两边抵消，不死生物身上亵渎术给的攻击、伤害、豁免加值也不算（亵渎给的暂时生命值不收回）。
- OW_UndeadCreationBlocked（地点）：地点在祝圣术（法术列 2167）的范围里，或 20 尺内有没被亵渎压住的崇圣存在，就是 TRUE。用 CreateObject 之类自己做出不死生物的脚本先问它；旧引擎回 FALSE。
- 引擎自己挡召唤：EffectSummonCreature 召出的生物种族是不死生物、出现点被挡时，不出现，召唤效果拿掉，原本的召唤物留着，召唤者收到「这里被祝圣了，不死生物无法出现。」。

### 重力（GravityAt、FallDie）

接口 168（DMG 3.5 第 5 章位面特性“重力”；只在 PnP，经典规则下永远正常）。重力从哪里读见变量表 OW_GRAVITY。

- 负重：玩家的负重等级按所在处重力算携带重量：重力重×2、轻×0.5、无重力×0。物品本身的重量（检视、GetWeight）不变，只影响“负重／超重”。
- 坠落：引擎自己的坠落（攀爬失手、翅膀撑不住）每 10 尺一颗骰：正常 d6、重 d10、轻 d4，最多 20 颗；无重力不受伤。
- 脚本：OW_GravityAt（地点）读重力；OW_FallDie（生物）读骰面；OW_FallDamage（生物, 尺数）照它掷一次坠落伤害（不足 10 尺 0；无重力 0），陷阱、坑洞脚本用它，伤害自己套。
- 主观定向（给以后的飞行／坠落用）：OW_GravityChangeDownDc（连续第几轮）＝感知检定 DC 16，连续每轮 +6；OW_SubjectiveFallFeet（是否第一轮）＝第一轮 150 尺、之后每轮 300 尺。
- 射程按重力缩放在射击那边（接口 233），不在这里。

### 困魂（SoulBind）

接口 205（PHB 困魂术；两套规则都有）。

- 尸体上有生物整数 OW_SOUL_BOUND＝1 与局部物件 OW_SOUL_GEM（一件物品）时，灵魂困在宝石里：所有复活效果（法术、PRC 复生脚本、模组重生脚本都走 EffectResurrection）都失败，施法者与死者收到“这个灵魂被困住了。”；死亡面板的重生按钮也不放行，面板留着。DM 复活不受限。
- 放出：宝石不在了（摧毁、卖掉消失）；或宝石是用 OW_SoulBind 困的，而它放在宝石上的效果被驱散或移除。放出时清掉尸体的两个变量，人仍是死的。
- OW_SoulBind（尸体、宝石、效果）：设好两个变量，并在宝石上放一个永久、魔法、不显示图示的效果（施法者等级与法术号取自给的效果，给法术脚本里做出来的任一效果即可），宝石记 OW_SOUL_WARD＝1；驱散魔法对宝石用就能驱掉。效果第四个字符串：OW_SOUL_BIND| 接尸体物件号。只设两个变量不呼叫它也行，那样只有摧毁宝石能放出。
- OW_SoulBound（尸体）问还困不困；脚本直接读变量可能读到宝石已毁但还没清的旧值。
- 宝石上的效果跟物品一起存档。

### 对异界生物的效果（OW_VersusExtraplanarEffect）

接口 210（魂融位面护卫“对抗异界生物”的豁免加值这类）。

- OW_VersusExtraplanarEffect（效果）＝`VersusRacialTypeEffect(效果, RACIAL_TYPE_OUTSIDER)` 再加标签 `ZH_RACE:Extraplanar`。所有吃种族限定的效果（豁免、攻击、伤害、防御、技能、免疫）都适用；效果的标签被占用。
- 桌面规则：只对不在母位面的生物生效（OpenWinter.IsExtraplanar 的判定：区域的 OW_PLANE 与生物的 OW_HOME_PLANE 不同，星界、以太、阴影位面上不算），不管种族；在自己位面上的外来者不算。经典规则：照 PRC8 对外来者。
- 跟 `ZH_RACE:亚种` 同一套：标签以 `ZH_RACE:` 开头的种族效果改按标签判定。旧引擎没有这个判定时就是对外来者。

### 法术射程（fork_spellrange）

PnP 子规则「法术射程」开着时（PHB 第 148 页）：近距＝25 尺＋每两个施法者等级 5 尺，中距＝100 尺＋每级 10 尺，远距＝400 尺＋每级 40 尺。走近目标、延后的超魔、迅捷灵能都用它。经典规则或子规则关掉：照 `ranges.2da`。

- 资料表 fork_spellrange（Spell、Base、PerLevel、Div、Class）给某个法术自己的射程：Base＋PerLevel×（等级÷Div，舍去）尺；Class 有填＝看该职业的等级，空＝施法者等级。例：圣力之矢 400 尺＋每级 40 尺。选填 Feat 栏：填了的列只给有那个专长的施法者用，并优先于没填 Feat 的列（同一法术可写多列）。
- 脚本查射程：OW_SpellRange(生物, 法术, 施法者等级)。
- 脚本查专长加的持续时间：OW_SpellDurationPercent(生物, 法术)，回 fork_magic 里 Kind DURATION 行加起来的百分比（幻术强化的“持续时间”）。

### 进阶职业加施法等级（ForkCastAdvance、CastAdvance）

3.5 的“既有施法职业 +1 级”每级只加**一个**职业，由玩家选。`classes.2da` 的 ForkCastAdvance 栏写 `1` 的进阶职业在 PnP 下照此办；写 `1:N` 还要求被加的职业已能施展 N 环法术。哪几级有加、限奥术或神术，照旧看 ArcSpellLvlMod／DivSpellLvlMod（或 ArcCastProg／DivCastProg）：两栏都有＝奥术神术都可选。没写这一栏、或经典规则：照旧，第一个奥术职业与第一个神术职业两边都加。

- 升级请求多一个字段 `castAdvance`（classes.2da 行号）。不给时引擎自己选：只有一个符合就选它，多个就选施法者等级最高的。升级计划回 `castAdvance.choices`（可选的职业，施法者等级高的在前）与 `castAdvance.chosen`。
- 被选的职业：施法者等级、法术位随之增加；有已知法术表的（术士、吟游诗人等）当场照它的表多学法术，学进该职业；之后它自己升级也从加过的那一行往下算。法术书职业不因此多抄法术。
- 等级记录多 `OwCastAdvance`（被加的职业）；降级时收回等级与当级学的法术。旧角色没有这一栏的级数照旧算（加给第一个同类职业，不补学法术），合法角色检查不会因此判不合法。
- `OW_CastAdvance(生物, 进阶职业, 施法职业)`＝照选择加了几级。引擎内另有 `CreatureRules.LastCastAdvance`（该进阶职业最近一级加给谁，额外法术位之类跟着它）、`CastAdvanceTargets`、`CasterLevelSources`。
- 升级请求带 `auto`（推荐）时，补的是照请求里 `castAdvance`／`castAdvanceDivine` 选的职业会学到的法术（其余已选项目同样照带）。
- 奥术、神术各加一个（秘术神使、奥法圣职者）：栏写 `2`，两套规则都照此办。升级请求另有 `castAdvanceDivine`（神术那一个），计划回 `castAdvanceDivine.choices`、`castAdvanceDivine.chosen`；等级记录多 `OwCastAdvanceDiv`。没给就各选施法者等级最高的。
- 限制：客户端升级画面还没有选项，目前都是引擎自动选；“要先会某个法术”的条件没有做。

### 职业自己表以外的法术、额外已知法术与额外法术位（fork_spelllist、fork_spellpick、fork_extraslot）

两套规则都生效。一个法术在某职业的哪一环：先看职业自己的表（SpellTableColumn），再看 fork_spellaccess，最后看下面这些；施法、学法术、准备法术都认。

- 加进法术表：fork_spelllist 一行＝有 Feat（可空）且 Class 到 MinLevel 级（可空）时，Spell 以 SpellLevel 环进到 ToClass 的表。ToClass＝classes.2da 行号、`ARCANE`、`DIVINE`、`ADVANCED`（Class 那一行加施法等级的职业）或空（任何施法职业，显能职业除外）。同一法术有多行取最低环。选填栏 Known（需求 380 的 E43）：写 `1` 的行，升级时（等级套用之后，变体或专长给的标记专长已在身上）自动把那个法术算进施法职业的已知法术，不占该职业已知法术表的名额：对每个有已知法术表或法术书的职业（ToClass 符合的），按该行的环把法术加进它的已知法术，已经知道的不重复；没有已知法术表也没有法术书的准备型职业本来就能用整张表，不处理。不是升级时拿到的标记专长（脚本给的）要自己调 `ForkSpellLists.GrantKnown`。降级不收回。
- 领域当法术表：classes.2da 的 ForkDomainList 写 `1` 或 `2`＝这职业的法术表就是所选领域的法术（domains.2da 的 Level_1～Level_9，按领域里的环），PickDomains 只选这么多个领域（写 `1` 时 Domain2＝−1）。神圣十字军一类。
- 额外已知法术：fork_spellpick 一行＝升 Class 到 Level 级（Level 空＝每级），有 Feat（可空）时，多学 Count 个法术（选填 LevelAdd：职业表外的法术按它在 Lists 里的最低环再加这么多环学，自己表上已有的不列；需求 604 博学：LevelAdd＝1、Lists＝Wiz_Sorc）。学进 ToClass（写法同上；空＝这一级 CastAdvance 选的，否则 Class 加施法等级的，否则施法者等级最高的）。从 Lists 里挑：spells.2da 的栏名用空格或逗号隔开，`OWN` 或空＝学的职业自己的表，`*`＝所有职业的表；不超过 MaxLevel（可空）与能施展的最高环。School（学派字母，可多个）、Descriptor（prc_spells.2da 描述子，十六进制位）写了就只能挑符合其一的。职业表外的法术按它在各表里最低的环学，之后一直算在这个职业的表里（生物字符串变量 OW_SPELLPICK_ 接职业行号，`法术号:环 …`）。地狱裔、崇高秘法师一类。
- 额外法术位：fork_extraslot 一行＝升 Class 到 Level 级时，给一个能施展 MinSpellLevel 环的施法职业 Count 个额外法术位（奥术职业有填 CountArcane 就用它），每个位放哪一环由玩家选，不超过能施展的最高环；HighestOnce＝`1` 时最高环只能放一个。第一次选定哪个职业之后就固定（整数变量 OW_EXTRASLOT_FOR_ 接 Class 行号）；选的环记在字符串变量 OW_EXTRASLOT_ 接职业行号（`环 环 …`）。法术位明细（Breakdown）多一个 `chosen`。奇术师一类。
- 法术书职业的自发施法：classes.2da 的 ForkSpellbookSpont＝`1`、没有已知法术表、MemorizesSpells＝0 的职业像法师一样有法术书、升级抄法术，但像术士一样不用准备、用法术位直接施展。ForkBookFirst 填了＝1 级时法术书里的 1 环法术数（不填＝3＋属性调整值）。眼魔法师一类；施法者等级加倍照旧用 CLMultiplier。
- 隨意施放已知法术（需求 362）：classes.2da 的 ForkAtWill＝`1` 的职业（PRC 的邪术、言灵、秘术职业），已知法术（职业的 KnownSpells，和术士一样）可以直接施放，**不占也不扣法术位**、不用准备、引擎不限次数；每日次数与检定由法术自己的 PRC 脚本管（邪术 UseInvocation、言灵 UseUtterance、秘术 UseMystery）。职业在 classes.2da 里 SpellCaster 是 0 也行。已知法术有子选单法术（spells.2da SubRadSpell1～5）时，直接施子法术也行。不适用超魔。施法者等级用职业自己的施法者等级（没有就取该职业等级）。请求：沿用原来的施法请求（法术号、class＝这个职业，或 -1 让引擎自己找；脚本的 ActionCastSpell 同理），不需要新请求；施法职业就是这个职业，PRCGetSpellId 拿到这个法术号。C 的法术书与快捷栏照 KnownSpells 列即可。
- 加上其他职业的施法者等级：classes.2da 的 ForkCasterOthers＝N（大于 0）时，这职业的施法者等级（已有等级时）再加上其他施法职业施法者等级总和÷N。和平使徒一类（写 `2`）。
- 升级请求多 `extraSpells`（每个 fork_spellpick 选项一组法术号，依计划顺序）、`extraSlotClass`（拿额外法术位的职业）、`extraSlots`（每个位的环）。升级计划回 `extraSpells`（learnInto、count、maxLevel、choices＝各环可选）、`extraSlots`（target、targets、fixed、count、maxLevel、highestOnce）、`domainCount`。错误代码 `extra-spells`、`extra-slots`。
- 限制：降级时不收回额外已知法术与额外法术位，等级记录（LvlStatList）也不记；奇术师的额外灵能点、崇高秘法师 5 级“视为已知”的圣化法术没有做；客户端升级画面还没有这几页，NPC 自动升级不选。

### 灵域的主要与次要（需求 356，炽念使、圣念者）

PnP、新版灵能下：fork_psionics.2da 的选填栏 MantlePrimary＝N 的职业（炽念使填 2）：生物持有的灵域专长（异能清单 Discipline 栏填的那些）里，按取得顺序最先的 N 个是主要灵域，其余是次要灵域；也可用生物字符串变量 OW_MANTLE_PRIMARY_职业号（逗号分隔的专长号）明确指定（没有就按顺序）。选新异能时（照 CPsi 炽念使「灵域」原文）：来自次要灵域的异能，选了之后该次要灵域的异能数不能多于任一个主要灵域的异能数（也就是要少于最少的那个主要灵域的现有数）；来自主要灵域或没有灵域的异能随时可选；清单被这条规则滤到什么都不剩时（她只剩这些可选）不滤。同一级选好几个时按顺序逐个重算，违规回规则错误。没填 MantlePrimary 的职业不受影响。

对调（8、15 级）：fork_psionics.2da 选填栏 MantleSwap 填可对调的职业等级（炽念使 8,15）。那一级升级画面（chargen 数据 mantleSwap {class, primary[], secondary[]}，专长号）可选一个主要灵域与一个次要灵域对调：升级选择带 mantleSwapPrimary、mantleSwapSecondary（专长号，-1＝不换）；对调在这一级自己的异能选完之后生效，只改生物字符串变量 OW_MANTLE_PRIMARY_职业号，升级记录里记 OwMantleSwapPrimary、OwMantleSwapSecondary、OwMantleSwapClass（合法性检查照记录重放）。对调后新主要灵域的异能数若少于某个次要灵域，之后升级只能从这种落后的主要灵域选异能（原文：直到所知异能超过其他灵域），选不出时同样不滤。

神祇灵域（圣念者）：fork_psionics.2da 选填栏 MantleDeity＝1 且 fork_deitymantle.2da 有行：该职业的灵域专长只能选角色神祇（生物的 Deity 字段，忽略大小写）在表里列的那些；没有神祇或表里没有的神祇就一个灵域也选不了（原文：1 级必须信仰一个神）。第二个灵域 6 级、第三个 12 级由 A3 在 fork_pick 排程。失去神祇的「前圣念者」处理没做。C#：`ForkMantles`（`PrimaryCount`、`Primary`、`Secondary`、`May`、`Filter`、`SwapLevels`、`CanSwap`、`Swap`、`ByDeity`、`OfDeity`、`DeityAllows`）。

### 面板桥（需求 346）

客户端的面板要用脚本里的规则（例如 PRC8 职业的窗）时，不用每个窗都开新接口：客户端送请求 panel-call {panel, op, args}（args 是 JSON 或 JSON 文字，最多 8192 字），引擎跑模组字串变量 OW_PANEL_SCRIPT 指的脚本，OBJECT_SELF 是玩家的生物，生物身上有字符串 OW_PANEL、OW_PANEL_OP、OW_PANEL_ARGS。脚本把答案写进生物的字符串 OW_PANEL_REPLY（JSON 文字），引擎回通知 panel-reply {panel, op, data}（栏位见 NOTIFY.md）并清掉这些变量；脚本也可随时调 ow_inc 的 OW_PanelNotify(玩家, 面板名, JSON) 主动推（变动时自动送用这个）。没设 OW_PANEL_SCRIPT 或脚本不存在就当没这回事。PnP 与经典一样。C#：`ForkPanelBridge`。规则全在脚本里，引擎不复制；符文疤痕的 PRC 侧脚本（用 prc_nui_rb_inc 的函数）由 PRC8 线写。

### 月相与形态施法限制（需求 363，兽化人）

月相：ow_inc 的 OW_MoonPhase()（0 新月、1 娥眉月渐盈、2 上弦、3 盈凸、4 满月、5 亏凸、6 下弦、7 残月）与 OW_IsFullMoon()（满月日回 TRUE），脚本函数 OpenWinter.MoonPhase、OpenWinter.FullMoon。按战役游戏日算（一个游戏月 28 天）：周期默认 28 天，周期第 0 天是新月，满月持续 3 个游戏日（原书：满月前后三天），居中放在周期中间（默认第 13～15 天），整个游戏日（昼夜）都算。模块整数 OW_MOON_CYCLE（周期天数）、OW_MOON_OFFSET（起点偏移天数）、OW_MOON_FULL_DAYS（满月持续天数）可调。C#：`ForkMoon.Phase(world)`、`ForkMoon.IsFull(world)`、`ForkMoon.Day(world)`。

推到客户端 HUD（需求 364）：通知 game-time（栏位见 NOTIFY.md）：游戏日、时、分、月相 0～7、是否满月日、距下个满月日的天数；玩家登入、进区域送一次，日、小时、月相或满月状态变了才再送；改 OW_MOON_CYCLE、OW_MOON_OFFSET、OW_MOON_FULL_DAYS 也会跟着更新。C#：`GameTimeFeed`、`ForkMoon.DaysToFull`。

聊天栏语言（需求 405）：通知 `speech`（栏位见 notify/player.md）给玩家本人：`{ on, usual, languages: [{row, name}], lie }`。登入、进区域各送一次，之后会说的语言、平常说的语言、巧言术起止、语言规则开关有变才再送。`on`＝语言规则在用（经典规则或关了语言分项为 false，此时 usual -1、languages 空、lie false）；`languages` 只列会说的（只听得懂的不列，巧言术时列全部），`name` 是 fork_language 的 Name（简中）；`lie`＝能不能「当谎话说」（PnP 且没被真言类效果压住）。没有新函数、没有新变量。

满月夜的事件（需求 365 第 5 点，兽化人被动变身）：PnP 才有（设了 OW_RULES_CLASSIC 就不动）。满月夜＝满月日的黄昏之后到黎明（模块的黄昏、黎明小时，夜算在它开始的那个游戏日，午夜后的凌晨仍属前一天）。模块整数 OW_MOON_NIGHT 满月夜里是 1，否则 0；它变了，引擎跑模块字符串 OW_ON_MOON_NIGHT 指的脚本（OBJECT_SELF 是模块，变量已是新值，脚本用 OW_IsFullMoonNight() 或该整数分进入／离开），一次一回；脚本自己去找要变身的生物、做 Control Shape 检定（DC 25，先天的不变）。状态存在模块里，存档读进满月夜中间不会再触发。受伤引发的变身引擎不另做，用战斗事件脚本。C#：`ForkMoonEvents`、`ForkMoon.IsFullNight`。

形态施法限制：生物整数 OW_NO_VERBAL、OW_NO_SOMATIC、OW_NO_MATERIAL（1＝缺这一项成分）。`ForkPreCast.Check` 里（PnP 才查，同 355 的成分检查）：缺的成分法术需要，就放不出来，法术位不动，原因码 verbal、somatic、material，给玩家一句简体中文提示。无声法术免言语成分、静默法术免姿势成分；材料成分＝fork_spellcomp 有金额，或有未标价的 M。C#：`ForkFormCasting.Lacking`。形态表 Cast 栏（none／nov／空）的接线是 J3 的 ForkForms。G10 的 `ForkPreCast.Missing` 合并时，把 `ForkFormCasting.Lacking` 放在同一处（不占金额，先于成分金额检查）。

### PRC 脚本的豁免难度（PRC_DC_BASE_OVERRIDE）

PRC 的 `PRCGetSaveDC` 自己查法术环数：脚本里写死的几个 spells.2da 栏，其余查 `cls_spell_*` 表。用自己的 spells.2da 栏（classes.2da 的 SpellTableColumn）又没有 `cls_spell_*` 表的职业，PRC 会算成 0 环。这类职业的法术跑冲击脚本时，引擎把自己算的难度放进施法者的 `PRC_DC_BASE_OVERRIDE`（PRC 留给模块的变量，PRC 仍会再加它自己的专长与目标修正），脚本跑完拿掉；两套规则都做。模块自己设了 `PRC_DC_BASE_OVERRIDE` 或 `PRC_DC_TOTAL_OVERRIDE`、或是物品施放，引擎不动。

- 限制：只有冲击脚本本身看得到；延迟指令、区域效果的心跳请用 OW_CastDC。

### 灵域光环（需求 396）

《完美灵能》灵域光环、能力的引擎项，对应的脚本由灵能线（A3）写。只桌面规则。

- 视为某性质的武器：生物字符串或效果标签 OW_WEAPON_COUNTS_AS（见变量表），伤害减免的检查看得到。
- 擒抱／绊摔／冲撞／卸除检定加值、重击威胁范围、硬度减半、对抗法术／灵能抗力的常驻加值：OW_Grant 的新项目 `Grapple`、`Trip`、`Bullrush`、`Disarm`、`CritThreat`、`HardnessHalf`、`Penetration|条件`（见“加值（Grant）”）；配合条件 `Focus` 就是“灵能集中时才有”。
- 盟友对攻击盟友者／已受伤者的攻击与伤害加值：OW_Grant 的 `Attack|VsAttackerOfAlly`、`Damage|VsAttackerOfAlly`、`Attack|VsHurt`、`Damage|VsHurt`（不另做条件式 OW_NEXT_ATTACK；常驻的用这个）。
- 对光环内的人施法要先过专注检定：早就有，用 OW_Interfere（见“施法干扰”）：对象＝光环拥有者，对谁＝它的敌人（1），技能＝专注（1），难度、加不加法术环数、半径照原文；灵能集中得失用 OW_ON_PSIONIC_FOCUS 事件登记或拿掉光环。灵能也是法术，同一条路。
- 吸取灵能点：事件 OW_ON_POWER_MANIFEST（有人显能付点数后）加 OW_PowerPointsDrain（拿点数给另一个生物）。

### 加值（Grant）

引擎记住每个加值的来源，直接算进规则，用来代替皮肤物品上的加值。只在 PnP 生效。

- 项目：Str Dex Con Int Wis Cha、Fortitude Reflex Will AllSaves、`Skill:<skills.2da 列号>`、AllSkills、`Check:Str`…`Check:Cha`（该属性的检定）、`Check:All`（任何属性检定；需求 64，不认得这些项目的旧引擎回 −1）。AC 还没做。
- 项目（编号 335，魂器）：`Attack`（攻击检定）、`Damage`（武器伤害，每次伤害骰都加，重击照乘），可在 `|` 后接这一击的条件，逗号隔开、全部符合才算、最多 4 个：`Melee`、`Ranged`、`Natural`（天生武器）、`Unarmed`、`Weapon`（制式武器）、`Race:racialtypes 列号`、`Subtype:亚种名`（如 Cold）、`Align:Good|Evil|Lawful|Chaotic`（目标阵营）、`Incorporeal`（目标虚体），例如 `Damage|Melee,Race:24`（对不死近战伤害）。同类型取最高照下面的叠加规则，各条件的同类型加值也一起只取最高。`AbilityDamage`：每次受属性伤害（永久的属性减少：毒、吸取）少受这么多，扣到 0 就不受。`Resist:Trip`、`Resist:BullRush`、`Resist:Overrun`：抵抗绊摔／冲撞／冲越的对抗检定加值（自己发动时不算）。C#：`ForkBonuses.ToAttack`、`ToDamage`、`AbilityDamageReduction`、`ToResist`。
- 项目（编号 734，只看法术）：`SpellDamageFire`、`SpellDamageAcid`、`SpellDamageCold`、`SpellDamageElectrical`、`SpellDamageSonic`：持有者放的法术造成该类型伤害时，每个受术者每次施法多这么多点。只加近战武器伤害用 `Damage|Melee`（可再接 `As:Fire`）；猛力攻击时才加用 `PowerAttackDamage`（不超过本次猛力攻击的减值）。
- 项目（编号 740-5，只算防守方）：`Resist:Grapple`、`Resist:Disarm`、`Resist:Sunder`。震慑拳 DC 的临时加值用 `StunDC`。伤害护盾标签加 `;NOREACH`＝长触及武器打的不受伤。限时的远程 30 尺内攻击减值用 `Attack|Ranged,Within30` 给负值。下一次命中跑脚本用 OW_NEXT_HIT_SCRIPT（OW_NEXT_HIT_KIND＝any，见变量表）。
- 项目（编号 345，灵域能力）：`AC`（护甲等级，算作偏斜加值，类型照上面规则叠加）、`Initiative`（先攻）、`Speed`（移动速度，单位尺，10＝30 尺的移动多 1/3）、`Trained:技能行`（该技能视同受过训练：GetHasSkill 回 1，没有等级也能用）。条件（`lasts` 里 `;` 后）新增 `Focus`：只在生物灵能集中（`PRC_PsionicFocus`）时算，得到或失去集中立刻跟着变，不必重给，例：`Keep;Focus`。只 PnP。
- `AC` 可带条件（编号 729）：`AC|Subtype:Cold,Align:Evil`，条件看攻击者（`Type:`、`Race:`、`Subtype:`、`Align:` 等针对目标的那些；`Melee` 一类说打击本身的不行）；算护甲等级时没有攻击者就不加。
- 项目（编号 396，灵域光环；只 PnP）：`Grapple`、`Trip`、`Bullrush`、`Disarm`：这个动作的对抗检定加值，自己发动或抵抗都算（引擎所有擒抱、绊摔、冲撞、卸除的检定都问 `ForkBodyMods.Bonus`，已含它）。`CritThreat`：武器重击威胁范围多这么多数（加在精通重击、锐锋之后，只加一次不翻倍）。`HardnessHalf`：值大于 0＝打门、放置物、有 OW_HARDNESS 的生物时，对方硬度只算一半。`Penetration|条件`：打法术抗力／灵能抗力的施法者等级检定加值，条件写目标：`Type:Outsider`（生物类型名）、`Race:racialtypes 列号`、`Subtype:名`、`Align:Good|Evil|Lawful|Chaotic`，逗号隔开全部符合才算，例如 `Penetration|Type:Outsider`（不写条件＝对谁都加）。`Attack|…`、`Damage|…` 的条件多了 `VsHurt`（目标生命值不满）、`VsAttackerOfAlly`（目标正在打（上一击或现行攻击令）别的、与授予者友好的生物，不含授予者自己）和 `Type:名`，例如 `Damage|VsHurt`。C#：`ForkBonuses.ToManeuver`、`ToCritThreat`、`HalvesHardness`、`ToPenetration`。
- 项目（编号 421，圣念者光环；只 PnP，ApiLevel 18）：`SpellDC`（这个生物所施法术、异能的豁免 DC 加值；可在 `|` 后接描述条件 `Descriptor:Light`、`Descriptor:Darkness`，逗号隔开，施放的法术描述要全含；可用描述名 Acid Air Chaotic Cold Darkness Death Earth Electricity Evil Fear Fire Force Good LanguageDependent Lawful Light MindAffecting Sonic Water；描述取自 prc_spells.2da 或施法者的 PRC_Descriptor；不带条件＝所有法术）、`FatigueIgnore`（值大于 0＝这个生物不受疲劳与力竭的任何负面效果：属性减值、减速、不能跑与冲锋都不套用，也包括 PRC8 的 PRCFatigue、PRCExhausted 与狂暴后遗症的属性减值；疲劳状态本身保留，疲劳等级照旧回报，收回来源或离开光环后立刻生效）。光暗各给一个来源时两项相加。
- 项目（编号 421 补，力场光环；只 PnP，ApiLevel 20）：IgnoreIncorporealMiss（值大于 0＝这个生物的武器攻击打虚体目标时无视 50% 失手率；非魔法武器穿过的免疫照旧，幽灵之触不受影响）。
- 项目（编号 423，元素光环；只 PnP，ApiLevel 21）：`Penetration|Element:Air`（也可 Earth、Fire、Water；值大于 0）：这个生物的武器攻击打伤害减免时，视同带该元素，所以只有那个元素才能破除的减免（元素武器、元素生物，穿透条件写 air／earth／fire／water）被破除；不是抗性检定加值，法术伤害仍不受减免。穿透条件与 的 Bypass 与穿透条件文字都认这四个元素名，武器视同带有的性质列表也认。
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
- 选项用分号隔开：`no-aoo` 不引发借机；`no-touch` 免接触攻击（`hit` 同义：这一击已经命中）；`no-counter` 失败时对方不反绊、不反卸除，冲撞与冲越失败也不退后、不倒地；`follow` 冲撞者跟着推（没有就只推 5 尺、自己不动）；`not-grappled` 擒抱只用一个肢体抓：检定 −20，自己不算被擒抱；`drop` 卸除下来的武器掉在地上（空手卸除也不拿到手里）；`force` 只给卸除用，见下。
- `force`（编号 317，念力移物这类的远距卸除）：加值就是施行者的整个检定（d20＋加值），对手照常掷对抗攻击骰（体型差不算）；不限同一区域、经典规则也做；不引发借机、不用接触、失败不反卸除，成功武器掉在目标脚下。目标不可卸除、武器是剧情物品回 −3。
- `seize`（需求 564-8，遥感之手）：同 `force`，但夺下的东西进施放者自己的背包，不掉到地上（对方手里拿的那件，拿不走的＝掉地上）；只卸除（disarm）可用
- 回 0 时什么都没发生：脚本照旧走 PRC 的 `DoTrip`／`DoGrapple` 等。擒抱另要 fork_maneuver 有 Grapple 列。
- 精通绊摔、精通卸除等专长照常算（免借机、+4、绊倒后补一击）。

擒抱事件（`NWNX_Events_SubscribeEvent`；都带 `HOLDER`、`HELD` 两个对象，脚本的 OBJECT_SELF 是 HOLDER）：见「变量：公开」的 OW_ON_GRAPPLE_*。

### 引发借机（ProvokeAoO）

`ow_inc` 的 OW_ProvokeAoO(目标)：周围威胁目标的每个敌人照引擎的借机规则各打一次（奥图迷舞术之类）；每轮借机次数、隐匿、招架照常算。回打借机的数量（0 没人，或旧引擎）、−1 经典规则（什么都不做）、−2 不是生物。C#：`CombatSystem.ProvokeByScript`。

### 专长等级（FeatLevel）

`ow_inc` 的 OW_FeatLevel(生物, 专长)：fork_featlevel 里 Level 为 1 的各职业等级相加（没列回 0，旧引擎也回 0）。C#：`ForkFeatLevels.Level`、`ForkFeatLevels.ExtraUses`。

### 重击时武器能力的额外骰不乘倍

桌面规则（DMG p.224）：物品的伤害加成属性（含对阵营、对种族的）里有骰的（iprp_damagecost NumDice 大于 0，例如火焰 1d6）重击时只掷一次，不乘倍；固定数值的照样乘。经典规则照原版，每倍都再掷。职业放进武器的能力（fork_weapability 表）也是物品属性，一样适用。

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

### 巫妖、幽魂的特殊攻击怎么接

编号 533b 第 6、7 点（MM 巫妖、幽魂；只 PnP）。判断：现成的接口够用，加了两处小东西。传统上这些是脚本做的触碰：fork_natural 给天生武器（触碰），模板用 Feats 给一个专长，fork_onattack 里该专长一行 When 填 8（一击打中造成伤害才跑），Script 以那个生物为 OBJECT_SELF，目标是本地物件 OW_ONATTACK_TARGET，伤害是整数 OW_ONATTACK_DAMAGE，脚本里自己做豁免与效果（巫妖的伤害之触、麻痹之触，幽魂的吸取之触）。恐惧灵光：fork_onattack 的 Fear 行加 FearBelow＝5，只吓生命骰少于 5 的敌人（不再比自己的生命骰），失败的都恐慌；它仍在攻击、冲锋时才发动，不是持续的光环。凝视、悲啼这类要主动使用的，仍用专长按钮配脚本。虚体：编号 165 早就有（生物整数 OW_INCORPOREAL 或外观行的 ForkIncorporeal；非魔法武器穿过、魔法武器一半落空、穿墙），模板现在可以用 fork_template 的 Incorporeal 列＝1 给它，模板拿掉就收回。
编号 557-1（命中细节，K3 提）：跑 When 8 的脚本时，生物另有本地整数 OW_ONATTACK_CRIT（这一击是重击＝1）和 OW_ONATTACK_SLOT（打中的是哪件：1 主手、2 副手、3 起是天生武器，按顺序 3 是第一件），跑完清掉。C#：`ForkOnAttackSystem.CritLocal`／`SlotLocal`，`Trigger` 多两个选填参数。
需求 574（PHB p.150–151 完全掩蔽，只 PnP）：射、掷出手前先看射手到目标的视线，被墙或关着的门完全挡住就不出手（提示 There is no line of sight to the target.）；部分挡住的仍由掩蔽算 AC。C#：`CombatSystem.NoSight`。需求 575 前半（PHB p.156，只 PnP 擒抱）：擒抱中拔轻武器改花本轮的移动动作（`TurnEconomy.Move`），成功后同一击就用新武器；移动动作已用掉就拔不出，改成造成擒抱伤害。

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

永久失去等级的纪录（接口 308，《灵能全书》心灵手术；两套规则都有）：豁免失败让经验值减少时，记下游戏小时与少掉的经验值（生物局部字符串 OW_LOST_LEVELS，随角色存档）。`OW_LostLevels（生物、几小时内＝0 不限）` 回有几笔；`OW_RestoreLostLevel（生物、几小时内）` 把时限内最近一笔的经验值还回去并删掉那笔，回还了多少（等级照常自己升回来）。没有经验值可扣的生物（没有升级纪录、直接降职业级的）不记。本接口之前失去的等级没有纪录。


### 借机攻击只打一个对象

生物的本地物件 OW_AOO_ONLY 设了，它就只对那个生物作借机攻击，别人引发的一律不打（编号 220；《Complete Psionic》粉碎心智：只对正在攻击的生物作借机攻击）。没设或设成无效物件＝照常。在 NWNX_ON_COMBAT_ATTACK_OF_OPPORTUNITY 事件之前判断，所以被挡下的不跑事件。两种规则都有。脚本负责设定和删除（例如每轮改成它正在攻击的对象）。C#：`CombatSystem.AooOnlyLocal`。

### 不能攻击但能防卫（平和）

身上有标签 OW_PACIFIED 的效果期间（ow_inc 的 OW_EffectPacified() 给的，或任何用 TagEffect 打上这个标签的效果；编号 221，《Complete Psionic》消除敌意）：不能攻击、不能施放敌对的法术、异能或能力（spells.2da HostileSetting＝1，讯息「You cannot do that while pacified.」）；照常移动、防卫，保有敏捷对 AC 的加值。期间恐惧与困惑被压住：那些效果还在身上（平和结束后照常生效），但不会逃跑、不掷困惑表、不跑 statescripts，恐惧的豁免 -2 也不算。士气加值**没有压制**（引擎不知道效果的加值类型），要压的话脚本自己处理。受到伤害、专注结束时由脚本移除。两种规则都有。C#：`ForkPacified`（`Tag`、`Is`）。

### 不能做肉体攻击（还能施法、显能）

身上有标签 OW_NO_PHYSICAL 的效果期间（ow_inc 的 OW_EffectNoPhysical() 给的，或任何用 TagEffect 打上这个标签的效果；编号 294，《扩展灵能手册》不动如山、星质形态）：不能用武器或天生武器攻击、不作借机攻击、不能做靠身体的战斗动作（冲撞、绊摔、擒抱这些）。已经在擒抱里的，轮到它的自动擒抱动作也不做（脚本的挣脱仍可用）。敌对的法术、异能、能力照常；恐惧与困惑不受影响；挡架、拨箭照常。随效果保存，两种规则都有。C#：ForkPacified.NoPhysical。

### 钉在原地（强制移动要对抗检定）

生物本地整数 OW_ANCHORED≠0（编号 295，不动如山）：别人要搬动它时（冲撞、威猛击飞、擒抱里的拖带、移土法术的抛飞）先做力量对抗检定，搬动者赢了才动得了；它的检定另加本地整数 OW_ANCHOR_BONUS。念力类的搬动一定失败。自己移动不受影响。脚本做的推、拉、传送引擎看不出来，搬之前叫 OW_MayBeMoved 问一声。力量检定含 OW_Grant 给的 Check:Str。两种规则都有（经典规则下只有引擎里走得到的那几处和脚本）。C#：CombatSystem.MayBeMoved。

### 只挡一次攻击的 AC

效果标签（用 TagEffect 包 EffectACIncrease；编号 297，《扩展灵能手册》心灵预兆）：下一个对它掷攻击的人（命中与否、接触攻击与擒抱／绊摔的接触也算）用掉它，连同链在一起的效果移除。OW_AC_NEXT＝照那个效果自己的 AC 类型加（角色卡看得到；闪避类失去敏捷时不算；接触攻击无视的类型照样无视，但仍用掉）。OW_AC_NEXT_INSIGHT＝洞察加值：措手不及、接触攻击也算，跟 OW_AC_INSIGHT 取最高，角色卡不显示。两种规则都有。

### 坠落与撞击的伤害减免

生物本地整数 OW_FALL_REDUCE（编号 301，身体平衡）：它受的坠落伤害（攀爬失手、飞行坠地）和被威猛击飞撞上东西的伤害减这么多百分比：50＝减半（向下取整，最少 1），100 以上＝没有，负数＝加重。脚本自己算坠落伤害时请一并读它。两种规则都有。C#：ForkGravity.FallHurt。

### 门与置放物的硬度

编号 303（灵能锁）：引擎没有「用力量撞开」的检定，门只能打坏。要让它更难打坏，用原版脚本函数 SetHardness（或 NWNX_Object 设生命值）。原先战斗结算读的是蓝图里的硬度，SetHardness 改了没有作用；现在读物件当前的硬度，置放物的硬度也会存进存档。

### 空手伤害骰与对物件加倍

生物本地字串 OW_UNARMED_DICE（如 1d8；编号 306，橡木身躯）：它的空手打击改掷这组骰（取代平常的和武僧的；体型改变照样升降）。写法不对就当没设。生物本地整数 OW_UNARMED_OBJECT_TIMES≥2：空手打门和置放物时伤害乘这么多倍（2＝双倍），在扣硬度之前。两种规则都有。C#：CreatureCombatRules.UnarmedDiceLocal、CombatSystem.UnarmedObjectLocal。

生物本地整数 OW_UNARMED_OBJECT_FULL＝1（编号 322，橡木身躯）：上面的加倍只算全回合攻击里的那几下。即时制下＝一般攻击轮自己的每一下（借机攻击、顺势斩、冲锋那一下、战技与脚本发起的攻击都不算；猛扑算）；回合制下＝这回合的攻击已经是全回合攻击，第一下时移动动作还在就当场宣告全回合攻击（用掉移动动作，之后不能再移动）。C#：CombatSystem.UnarmedObjectFullLocal、AttackContext.FullAttack。

### 怕某种材质的武器

编号 322（橡木身躯怕木制武器），两种规则都有。生物本地字串 OW_WEAK_MATERIAL：材质名，多个用 ; 分开（不分大小写）；Wood＝任何木材（材质属性是各种木材的列，或材质名里有 wood）；也可写 iprp_matcost 的列号。打中它的那件东西（发射器射出的看弹药，其余看武器；徒手不算）的材质照 OW_MATERIAL → 材质物品属性 → baseitems 的 ForkMaterial 读。合上时：伤害先乘 OW_WEAK_MATERIAL_TIMES（生物整数，≥2 才算），再加 OW_WEAK_MATERIAL_DMG（生物字串：骰子如 1d6，或整数），加的部分算这一击自己的物理类型，在伤害减免之前，重击不再乘。C#：CombatSystem.MaterialWeakness、CombatSystem.MadeOfAny(世界, 物品, "材质;…")。

编号 519（橡木身躯「容易被任何能影响木制品的特殊攻击所影响」，两种规则都有）：生物字串 OW_BODY_MATERIAL＝身体是什么材质做的（如 Wood，多个用 ; 分开）。OW_BodyMadeOf(生物, 材质) 问它的身体是不是那种材质：专门对木头起作用的法术脚本（木材扭曲、木材成型、驱木）拿它把这个生物也选作目标，再照对木制物品的效果作用在它身上。引擎自己不施这些法术，也不改别的伤害；怕木制武器是上面 OW_WEAK_MATERIAL 的事。

### 准备对抗冲锋、复合弓、矛可掷

编号 522（PHB p.113、p.116，只 PnP）。一，准备对抗冲锋：fork_weaponuse 的 SetAgainstCharge 填 1 的武器（长矛、矛）。被冲锋时的迎击（先打一下、命中伤害加倍）是 `MeetCharge` 的（站着待命、什么也没打，或生物整数 OW_SET_CHARGE＝1，就算准备好）；OW_BraceAgainstCharge(生物) 是主动的标准动作：之后一轮内、没有移动超过一步，那个生物即使正在打架也算准备好：被冲锋的是它，走 MeetCharge；有别人冲向别的目标、冲进它触及范围，它也打一下（单人单次冲锋只打一下、加倍一次，用完准备就解除）。生物整数 OW_SET_CHARGE（脚本让 NPC 打架中也撑着）与它并存，见变量表。引擎不替没人玩的生物准备，由脚本或 AI 决定。二，复合弓：物品整数 OW_COMPOSITE_RATING＝力量评级。射击伤害加力量调整值，最多加到评级（跟现有的威力评级取大）；力量调整值比评级低一点，攻击 −2。三，矛可掷：fork_weaponrange 里有射程增量的近战武器，OW_ThrowMelee 掷出时用自己的增量和增量数（空＝5 个）、不扣 −4，不再按即兴投掷的 10 尺；没有射程列的近战武器照旧即兴投掷。

### 反击伤害与给天生攻击（编号 335）

魂器、法术这类持续效果用，C# 静态方法（`Combat.ForkCombatGrants`），来源字串规则同 Grant（1–64 字，不以 `/` 结尾），同来源再给＝替换，`Revoke(生物, 来源)` 收回（`名字/` 收回所有这样开头的来源）。**不存档**：给的人要在读档后再给（新魂能每 2 秒对账）。两种规则都有。
- `GrantRetaliation(生物, 来源, 骰数, 面数, DAMAGE_TYPE_*)`：被近战命中（打出伤害）时，攻击者受这么多该类型伤害（烈焰斗篷）。触及武器打的不算；远程不算。骰数 0＝收回。
- `GrantNatural(世界, 生物, 来源, fork_natural 列, 多几颗骰)`：那一列当作它种族本来就有的天生攻击（列上的 Race、Feat、Class 不看），伤害骰数多几颗（魂能点加骰）。列 −1＝收回。限制：加骰后的骰数在 iprp_monstcost 里找不到同骰的列时，那把天生武器没有伤害骰属性。

视觉（编号 335 第 5 项，已有的，不用新接口）：效果标签 OW_LOWLIGHT（昏暗视觉）、OW_BLINDSIGHT_60（盲视 60 尺）、OW_BLINDSENSE_30（盲感）、OW_AUTOSEARCH，见 ForkSenses；黑暗视觉原本只认生物本地整数 OW_DARKVISION（尺），现在效果标签 OW_DARKVISION_60 也算（取最大）。还没有：「只对不死的盲视」「侦测魔法光环」，要的话另提。

### 天生武器的擒抱触发、耙抓、撕扯、勇猛、攀附（编号 339–342）

只在 PnP 生效，经典不变。
- 339 OW_GRAB_TRIGGER（物品本地整数，放在生物武器栏的天生武器上）：只要这只生物有任何天生武器标了 1，只有标了的那几件命中才会启动精通擒抱／绊摔（熊的爪、猫科的啮咬）；都没标＝照旧，任何天生武器命中都启动。耙抓用的爪不会触发。C#：ForkGrapple.GrabTriggerLocal。
- 340 耙抓：生物本地字串 OW_RAKE（如 1d4）：它正抓着一个对手（它抓住的一方）时，每轮攻击在一般攻击之后再多两次，攻击加值同它的主要天生攻击（不减值），伤害＝OW_RAKE 的骰＋半份力量，挥砍；猛扑那一轮（冲锋的全回合攻击）同样含这两次，不必先抓住。撕扯：生物本地字串 OW_REND（如 2d6）＋整数 OW_REND_STR（百分比，150＝1.5 倍力量调整，不设＝0）：同一轮里它的两件不同天生武器都命中同一个对手，对手额外受一次伤害（挥砍），每轮一次。若它的天生武器里有任何一件的物品整数 OW_REND_CLAW 是 1，只有标了的算（爪算、啮咬不算）。耙抓的爪不算。C#：NaturalWeapons.Rake、CombatSystem.Rend、PlannedAttack.Rake。
- 341 勇猛：生物本地整数 OW_FEROCITY＝1：生命值降到 0 以下也不倒下、不丢动作，照常走路攻击，到死亡门槛（-10）才死。玩家角色同样不算「濒死」。脚本 GetIsDead 对它不回 1。C#：ForkFerocity.Fights、Creature.Ferocious。
- 342 攀附／吸血：生物本地字串 OW_ATTACH（如 CON:1d4；属性 STR DEX CON INT WIS CHA）：它的天生武器打伤生物后就咬住：跟着对手移动，失去敏捷 AC 加值，每轮（6 秒）对对手造成该骰的属性伤害（持续的属性减少，标签 OW_BLOOD_DRAIN）。被擒抱压制、自己或对手死亡、对手离开区域、读档时脱离（附着不存档）。C#：ForkAttach.OnHurt、Release、Attached、Victim。限制：吸血伤害不显示在战斗记录里；擒抱压制要走引擎的擒抱系统。

### 使用专长的事件

编号 326（失能术：目标一尝试标准动作就清醒），两种规则都有。生物尝试使用主动专长时（玩家点、或脚本 ActionUseFeat；要拥有且还有次数；猛力攻击这类开关模式不算），它自己的本地字串 OW_ON_FEAT_SCRIPT 和模块的同名字串列的脚本（多个用 ; 分开）各跑一次，OBJECT_SELF＝使用者。跑的时候使用者的本地整数：OW_FEAT_USED 专长号、OW_FEAT_SUBFEAT 子专长、OW_FEAT_ACTION 动作种类（1 标准、2 移动、3 迅捷、4 立即、5 自由、6 全回合；照 fork_feataction 表，表里没有的算标准）、OW_FEAT_SPELL 放的法术（feat.2da 的 SPELLID，没有是 -1）；本地物件 OW_FEAT_TARGET 目标。生物本地整数 OW_ON_FEAT_ONCE＝1：跑完一次就把它自己的 OW_ON_FEAT_SCRIPT 和这个旗标一起清掉。算的是「尝试」：之后专长仍可能被拒（动作不够等）。施法型专长也会触发，要排除就看 OW_FEAT_SPELL。C#：Rules.ForkFeatUseEvent。

### 属性伤害事件

属性降低效果（EffectAbilityDecrease，含毒、病造成的）落到生物身上之前，发事件 OW_ON_ABILITY_DAMAGE（编号 290，意志坚壁）。订阅者用 SkipEvent 整个挡掉，或用 SetEventResult 给一个数字改量（≤0＝不落；仍不会把属性降到 3 以下）。引擎分不出属性伤害、吸取和一般减值，脚本照 SPELL_ID、DURATION_TYPE、SUB_TYPE、TAG 自己判断（体型改变的减值也会经过这里）。隐藏的效果和物品属性不经过。两种规则都有。C#：EffectSystem.AbilityDamageEvent。

### 远距力场擒抱

念力移物这类用力场从远处擒住人（编号 316）。ow_inc 的 OW_ForceGrapple(施力者, 目标, 擒抱加值, 选项)，两种规则都有。

- 成立：施力者与目标做对抗擒抱检定（d20＋给的加值，对上目标抵抗擒抱的修正），不用接触、不引发借机、不看体型。选项 sure 免检定；pin 同时压制（还没擒住就一次检定成立并压制；已经擒住的另做一次检定，输了仍擒着）；check 只对已经擒住的目标掷一次对抗检定、什么都不改（伤害等由脚本做）。对已经擒住的目标再叫、不带 pin 与 check，只更新加值。压制跟擒抱的压制一样维持一轮，要继续就再压一次。
- 被擒住的一方：算在擒抱中（不能移动、对别人失去敏捷加值、施法要过专注、不能借机、压制时 AC −4），每个攻击动作只能挣脱，对手要比的是那个加值。
- 施力者：不在擒抱里，照常行动、攻击；离多远、在哪一区都不会分开。施力者死亡或消失、目标死亡、目标挣脱、OW_ForceRelease，或任何结束它所有擒抱的效果，就结束。专注中断之类由法术脚本判断后放开。
- 一个目标同时只能有一个力场擒抱；施力者正跟它贴身擒抱时不能再用力场。
- 随存档：记在目标身上的 OW_FORCE_HOLDER、OW_FORCE_BONUS、OW_FORCE_PIN，读档后一轮内接回。
- 擒抱事件 OW_ON_GRAPPLE_BEGIN、_END、_PIN、_ESCAPE 照发。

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

星质茧（XPH p.94）这类：ow_inc 的 OW_Encase(生物, 硬度, 生命值, 秒数) 把生物包进壳里。壳在的时候，打这个生物的所有伤害（武器、法术、脚本的 ApplyEffect 伤害都算）都打在壳上：每次先减硬度，剩下的扣壳的生命值，扣到 0 壳就破、生物出来，那一下多出来的伤害不算。里面的生物不能移动，只能做纯精神的动作：灵能异能、类法术能力、没有语言和姿势成分的法术（无声法术＋静止法术可以），不能用物品；不行时玩家收到「你被包在茧里，做不到这件事。」。没做的：伤害以外的效果（定身、状态）照样落在生物身上；攻击掷骰仍对生物的 AC。两种规则都一样。第五个参数是旗标（接口 307，群体星质茧）：OW_ENCASE_ETHEREAL 壳伸进灵界，里面的生物不能变成灵体状态（给它的 EffectEthereal 整个作废；场景里别的离开方式由脚本读 OW_ENCASE_FLAGS 自己挡）；OW_ENCASE_OPAQUE 壳不透光，里面的生物看不见外面。旗标随存档，壳没了就清掉。C#：`ForkEncase`。敌对来源（敌对法术或敌方生物）的非伤害效果也不会落在壳里的生物身上，直接丢掉（需求 118）。

### 特殊擒抱动作

夺心魔吸脑（MM p.187）这类只在擒抱里才能做的动作：模组在 fork_grappleaction.2da 列出来，脚本（AI、玩家的选单）用 ow_inc 的 OW_GrappleAction(抓的人, Label) 叫。引擎检查：在擒抱里、专长、要不要先压制、附着的肢体数（OW_GRAPPLE_LIMBS，几根触手黏上由生物自己的脚本记），然后发 OW_ON_GRAPPLE_ACTION_BEFORE 事件（订阅者可拦：心灵屏障之类），记下花掉的动作，跑那一列的脚本（伤害、死亡由脚本自己做），最后发 _AFTER。经典规则没有桌面擒抱，回 0。C#：`CombatSystem.GrappleAction`。

### 夺脑

夺心魔（MM p.187，编号 513）：生物整数 OW_EXTRACT＝n（4）。桌面规则的擒抱里，它抓住对方时第一根触手就攀在对方头上；之后每轮它第一个选择（自动时）做一次擒抱检定，每根已攀上的触手检定 +2：赢了再攀上一根；n 根都攀上以后再赢一次，就把脑抽出来，对方立刻死亡。构装、元素、软泥、植物、亡灵，还有没有头或有两个以上头的（目标的整数 OW_HEADS 设成 0 或 2 以上）抽不出脑，检定赢了也没效果。擒抱结束触手数清零。玩家的夺心魔从菜单调 OW_Extract(抓的, 被抓的)；每次尝试都发 OW_ON_GRAPPLE_ACTION（ACTION 是 extract），订阅者在前置事件里跳过就等于被心灵屏障之类挡下。数据：谁有 OW_EXTRACT 由 fork_monster 的变量给。只 PnP，经典规则什么都不做。

### 攫取

攫取专长（MM p.304，龙 p.70-71，编号 515）：fork_grab 的一行填 Snatch＝3（目标至少小三级）、SnatchDice（伤害骰，如龙的 8d6+26；空＝擒抱那一击的武器伤害）、SnatchType（伤害类型，缺省 2 穿刺）。这样抓住比自己小三级以上的生物，每轮自动受伤（自动选项会选伤害，不要擒抱检定，反射也减不了）；小得不够的仍照一般擒抱。OW_Fling(抓的, 被抓的, 抛向谁)：标准动作，放开它并抛出 1d6×10 尺（朝指定目标，不指定就正对面抛开，被墙或关着的门挡住就停在那里），飞过每 10 尺受 1d6 钝击伤害；被抛的在空中就取这个伤害和从那个高度摔下来的伤害里高的一个；发 OW_ON_GRAPPLE_ACTION（ACTION 是 fling）。何时抛由 AI 或脚本决定，引擎不自动抛。放开（立刻动作）照旧用擒抱选项的放开。只 PnP。

### 藏刃

编号 516 第二段（甲刃出刀、弓刃、手弩刃、脚刃、肘刃、膝刃、袖剑、乐器藏刃、十字弩刺刀）。fork_gear 的一行填 Blade＝基础物品号，这件配件的刀就在拔出的时候视作那个基础物品的武器，攻击 −BladePenalty（空＝2）；Over＝0（缺省，脚刃、肘刃、膝刃、袖剑、乐器藏刃）代替空手，主手什么都没拿才用；Over＝1（弓刃、手弩刃、十字弩刺刀）代替主手里那件携带配件的射击武器，拔出就是近战姿势，收起（BladeAway）才能射击。携带配件的物品（物品的 xGear 字段＝该行 Label）要穿戴着，Carried＝1 的行（乐器）放在背包里也行。OW_BladeOut(生物, 标签) 拔出、OW_BladeAway(生物) 收起，都是移动动作；拔出的是哪一把记在生物字符串 OW_BLADE（存档保留），配件不在了自动收起。替身武器是用时由基础物品现做的、没有主人、不存档。没做：藏刃被发现的搜索 DC（脚刃等 DC15 写在 Note 里），要的话由模组脚本自己判断。只 PnP，经典规则什么都不做。

### 龙的碾压、扫尾

编号 403（PnP，MM p.70-71 真龙）。`fork_specialatk.2da` 一行一种攻击，使用者符合 Race 或 Feat、体型够大就能用：脚本 `OW_SpecialAttack(使用者, Label, 朝向)`，或使用表里写的专长（`ForkManeuvers.Use` 看到专长在表里就直接做，A10 的专长不必另写脚本；不是标准动作的写 Action）。

- 碾压（Kind=Crush，Shape 缺省 Body）：龙占的空间里、体型比龙小 TargetSmallerBy 级以上、不是友方的生物，各做一次反射（DC＝吐息 DC）。失败的被压制（龙抓着它，擒抱状态），当下受 Dice＋StrMult×力量调整值的钝击伤害，之后只要压制没断，每轮再受一次。龙保持压制就是一般擒抱（压制每轮要靠擒抱检定续）；龙离开（超出触及）、放手或被挣脱就断。龙跳起或飞行落下的动作引擎不管，由脚本带过去。
- 扫尾（Kind=TailSweep，Shape=Semicircle）：以龙占用空间边缘中点为圆心、朝外的半圆（缺省朝龙身后，传了朝向物件就朝那边），范围内小 TargetSmallerBy 级以上的生物受伤害，反射过了减半；不抓人。
- 吐息 DC：`Breath`＝10＋龙族生命骰（龙种族职业等级，没有就总等级）一半＋体质调整值；生物整数 OW_BREATH_DC 大于 0 就用它。
- 书上的伤害表（MM p.70）与取向：碾压 超大型 2d8、巨型 4d6、超巨型 4d8；扫尾 巨型 2d6、超巨型 2d8；尾巴拍击 大型 1d8、超大型 2d6、巨型 2d8、超巨型 4d6。碾压与扫尾不在天生攻击阶梯上，要用 Dice 的体型表写。
- 啮咬视为擒抱：fork_grab 的列填 Weapon（啮咬的 BaseItem）与 KeepBreath＝1；擒抱中吐息、类法术用 OW_GrappleBreath(生物, DC) 问。

### 随生命骰成长的喷吐、视觉分段、专长免疫、翼的飞行（编号 426）

只在 PnP 生效。龙裔的「龙之相」三个专长（心、意、翼）的引擎部分；专长本身的号码与说明在 B 的资料里，这里只给接口。

- 心（喷吐线）：fork_breath.2da 一行一种喷吐，专长（Feat，选填 Sub＝子专长号）或种族（Race）符合就能用。专长一使用，引擎就喷（ForkManeuvers.Use 先看这张表）；脚本用 OW_Breath(使用者, Label, 朝向, 伤害类型)。长度＝LenPerHD×生命骰，不少于 LenMin（缺省 5），不多于 LenMax；伤害＝Dice＋每 PerHD 个生命骰多 DicePer（龙裔心：Dice 1d8、DicePer 1d8、PerHD 3；长度 LenPerHD 5、LenMax 100）；DamageTypes 列出可选的种类（Acid;Cold;Electrical;Fire），本次用哪个由调用参数、再由生物整数 OW_BREATH_TYPE（DAMAGE_TYPE 位）决定，都没有就取第一个；DC 缺省＝10＋一半生命骰＋体质调整值（生物整数 OW_BREATH_DC 大于 0 就用它），豁免缺省反射，过了减半（有回避则不受伤，完善回避失败也减半）。Cooldown 是冷却的回合数骰（1d4，从这次喷完算，每个 Label 各记一个时间）。线内的所有生物都吃（含友方，Foes＝1 才排除友方）；线宽 Width（缺省 5 尺）；Shape＝Cone 时是锥形，Arc 是张角（缺省 90 度）。一般只算引擎的每次使用，每日次数由 fork_feataction、fork_featlevel 那类表另管。生命骰＝角色等级总和或怪物生命骰，取大的。擒抱中要先过专注检定（同 OW_GrappleBreath）。喷完记进回合动作（Action，缺省标准动作）。 需求 440 再加选填栏：Local（生物整数变量名：那个整数非 0 的生物就能用这一行，不看 Feat 与 Race，魔像用）、CooldownPlus（冷却的轮数再加几）、Shape 可填 Burst（以使用者为中心，半径 LenMin 尺，各方向）、ThenSave（Fort、Will、Reflex）、ThenDC（数字，或属性名如 Con＝受害者自己的该属性值，空＝喷吐的 DC）、ThenAbility（Str…Cha）、ThenDamage（数字或骰子）：在喷吐里的生物这个豁免失败就受那个属性伤害。炼金术魔像例：`alch OW_ALCH Cone 15 5d6 Acid 21 1d4 1 Fort Con Con 2`，破裂爆发用同一行改 Burst 5、没有冷却。喷吐函数加一个可选的免费参数（不花动作、不算冷却、死了也能爆）；ThenEffect 填 Blind 时，ThenSave、ThenDC 照用，ThenDamage 是失明的轮数（数字或骰子），不要 ThenAbility，也可以没有 Dice（泥土魔像的喷吐不伤人）：`mud OW_MUD Cone 15 **** **** 17 1d3 **** Reflex 17 **** 1d3`（列次序随表头）。影钢魔像的负能量冲击波：`pulse OW_PULSE Burst 40 12d6 Negative 19 1d4 1 **** **** **** **** Action 5`，Action 5 是自由动作
- 意（视觉与免疫）：fork_visionhd.2da（Feat、MinHD、DarkVision、LowLightMult、BlindSense）：对每个持有的专长，取生命骰够得上的、MinHD 最大的那一行；黑暗视觉（尺）、盲感（尺）取各专长中最远的，昏暗视觉倍数（2 以上才算；2＝一般，3、4＝更好）取最大的；和种族、fork_darkvision 的黑暗视觉取大，昏暗视觉倍数和种族的取大（视距、带光距离都照这个倍数，见昏暗光下的视距）。盲感用法同效果形式的 OW_BLINDSENSE：该距离内不用看见或听见就知道对方在哪。免疫：fork_feat_immune.2da（Feat、Immunity、MinHD）：Immunity 写 IMMUNITY_TYPE_ 后面的名字（PARALYSIS、SLEEP、STUN、POISON……）或数字；等同效果或物品给的免疫，效果挂不上。魔法睡眠免疫也可以直接设生物整数 OW_IMM_SLEEP。聆听、搜索、侦察的种族加值用 fork_feat_skill。
- 翼（飞行、滑翔、俯冲）：飞行系统本来就有（见「飞行模式」）。专长怎么接：fork_feat_gift 的 GrantFly（飞行速度）、GrantFlyMan（机动 1 笨拙至 5 完美）、GrantGlide（滑翔速度，也让坠落只吃 1 个骰）、GrantFlyHD（要几个生命骰才能飞）、GrantFlyFreeHD（几个生命骰起飞行不疲乏），都只在 PnP，同专长多行取最大（两个 HD 栏取最小），失去专长只收回引擎自己给的。疲乏照原有：连续飞行满体质调整值回合（至少 1）就收翅滑翔，每日累计飞行超过 10 分钟疲乏；OW_FLY_FREE_HD 以上不会累。俯冲：飞行中攻击下方生物，高至少 10 尺、距离 30 尺以上、拿穿刺武器就自动俯冲（冲锋，命中伤害加倍）。跳跃 +10：fork_feat_skill 填 Jump。

### 种族的能量免疫与易伤

编号 403（PnP）。`fork_race_energy.2da`：红、黄铜、金龙火焰免疫＋寒冷易伤 50，白龙寒冷免疫＋火焰易伤 50，银龙强酸、寒冷免疫＋火焰易伤 50，黑、绿、赤铜强酸免疫，蓝、青铜电击免疫，各占几行，写法见表格列表。引擎在算伤害免疫时一并加上（`ForkRaceEnergy.Percent`）。

### 压制物品属性

解除魔法、解除灵能对物品（PHB p.223、XPH p.92：1d4 轮）：ow_inc 的 OW_SuppressItem(物品, 秒数)。期间这件物品的属性全部不算：穿戴者的加值、免疫、武器的强化、命中效果、伤害属性、护甲的命中施法都停；时间到自动恢复，存档保留。0 秒＝马上恢复；重复压制取较长的。没做的：物品价值、鉴定显示仍照原属性；脱下再穿上到下一次检查（最多一秒）之间属性会短暂生效。两种规则都一样。C#：`ForkItemSuppression`。

### 多重射击

多重射击（PHB p.97）：ow_inc 的 OW_Volley(射手, 目标1, 箭数, 分开, 目标2–4)。一个标准动作射 2 支箭（基本攻击 +11 三支、+16 四支，箭数超过就压到上限），目标都要在 30 尺内；一次攻击检定 −4，每多一支再 −2；精准伤害（偷袭、死亡攻击）和重击只算第一支。分开＝强化多重射击（XPH p.47）：箭轮流射给各目标，每支自己掷骰、都算精准伤害。每支箭照样耗弹药。谁能用（专长、fork_maneuver）由叫的脚本决定，引擎只照上面算。经典规则不发这些专长，回 0。C#：`CombatSystem.Volley`。

### 跳跃攻击与游走射击

跳跃攻击、游走射击（PHB p.100）：ow_inc 的 OW_MoveAttack(攻击者, 目标, 先去的位置, 之后去的位置)，不要的那段给 GetLocation(OBJECT_INVALID)。排进一个整轮动作：先走到第一个位置，近战武器再走到目标身边，打一下（这一轮的其他攻击作废），再走到第二个位置；全程不超过速度，走满就停在原地。近战时，打完离开目标触及范围不引它的借机攻击（OW_SPRING_FROM）；射击武器只是让「移动—射击—移动」合法，离开别人的触及照样引借机。谁能用由叫的脚本决定。经典规则的跳跃攻击仍是原本的专长，回 0。C#：`CombatSystem.MoveAttack`、`ForkMoveAttackAction`。空袭（MM p.304）用 OW_FlybyAttack，参数同；要飞着、有空袭（专长或 OW_FLYBY），距离按飞行速度，不免被打那个的借机攻击。战斗反射（PHB p.92，专长或 OW_COMBAT_REFLEXES）：引擎本来就读专长表 LABEL 为 CombatReflexes 的行，每轮借机攻击＝1＋敏捷调整值；这次补了局部变量写法，给 507 里还没有专长行的蓝图用。

### 被破坏物品的残骸

破坏武器（PHB p.158）把物品打到 0 生命值时原本直接消失。物品设了 OW_KEEP_REMAINS＝1 就留下残骸（完美战力 p.50：剑圣的独门兵器可以从残骸修复、重新浸透不用再付经验）：同一件物品、属性与 UUID 都在，标 OW_ITEM_RUINED＝1，从身上卸下、不能装备；用原本的修理（工艺检定、价格五分之一）修好后恢复。每次破坏前先跑模组字串 OW_ON_ITEM_DESTROYED 指的脚本（OBJECT_SELF＝物品），职业脚本可以在这里记下要接回的力量。一叠里的一件照旧只少一件。经典规则没有破坏武器，不受影响。C#：`ForkSunder.Damage`、`ForkSunder.Ruined`。
物品属性可选清单（请求 360，附魔页用）：C# `ItemProperties.Choices(世界, 基础物品, 现有物品)` 列出这种基础物品能加的属性：itemprops.2da 按该基础物品的 PropColumn 过滤，每个属性一项（itempropdef 行号），带上它的子类型行号、成本值行号（iprp_costtable）、参数行号（iprp_paramtable），没有那一类的就是单个 -1。给了现有物品就扣掉它已有的属性（没有子类型的整项去掉，有子类型的去掉已有的子类型）。价格不在这里，用 ItemPricing。物品锁定：物品整数 OW_LOCKED＝1，C# `ForkItemLock.Set`、`ForkItemLock.Locked`。
种族生命骰的升级限制（请求 347）：ecl.2da 的 RaceHD（几级）与 RaceClass（哪个职业）：玩家的种族生命骰没补完时，别的职业在升级清单里 available＝false，原因句是 Your race's Hit Dice come first: {0} more level(s) of {1}.（客户端翻成简体），LevelUp 也拒绝。非玩家（隐藏队友、脚本升级）与 checkVariables＝false 的预览不受限；C# `ProgressionRules.RacialHitDiceOwed`。

### 虚体、幽冥、投掷与返回

虚体生物（MM p.310）：生物整数 OW_INCORPOREAL＝1，或外观表 `appearance` 的 ForkIncorporeal 栏＝1。不是虚体的攻击者用武器打它：非魔法武器（没有强化加值；射击时弓或箭有强化都算魔法）直接穿过，魔法武器一半机会落空（命中后掷 d100，50 以下算穿过）；幽冥武器（物品整数 OW_GHOST_TOUCH＝1）照常命中。虚体打虚体照常。法术（或其他非武器来源）打虚体生物：有 50% 机会它的实体部分不造成伤害（一个效果掷一次；正能量、负能量、力场〔DAMAGE_TYPE_MAGICAL〕照常）；虚体的施放者不受此限，只 PnP（需求 165）。虚体的攻击者打实体生物时无视对方的护甲、盾牌和天生护甲（偏斜等加值照算），只 PnP。 虚体穿墙（MM p.310；PnP）：虚体生物走路、路径规划、5 尺步都当「幽魂」走（同以太位面的走法，接口 330）：不挡于墙、关着的门、障碍物，水坑与深渊上飘过；挡得住的只有力场（物件设整数 OW_PLANE_LAYER＝3，不管有没有开位面特性）和区域边缘。虚体不能停在墙里：停下时若在墙或关着的门里，引擎把它移到 4 米内最近的开阔处，找不到就退回上一个站过的开阔处，都没有才留着不动。已知限制：站在障碍物（雕像、箱子）的脚印里不算墙，可以停。C#：`ForkIncorporeal.Passes`、`InWall`、`Settle`，`ForkPlaneLayer.CrossesWalls`。

投掷近战武器（PHB p.113 临时武器）：ow_inc 的 OW_ThrowMelee(投掷者, 目标)，一个标准动作，射程增量 10 尺、最远五个，−4；武器有投掷能力（OW_THROWING＝1，DMG p.226）就不扣。用敏捷算攻击、力量算伤害，照一般投掷。丢出去的武器落在目标脚边，有返回能力（OW_RETURNING＝1）就回到手上。返回的一般投掷武器（匕首、飞斧）也不会用掉。照书（DMG p.226）：丢出去之后武器离手进背包，锁住（`ForkItemLock.InFlight`，不能穿、不能卖、不能用），过一轮（6 秒）才回到主手（主手有东西就留在背包）；这一轮里不能再丢（需求 143）。回来时不检查熟练等条件（`InventorySystem.Equip` 新增选填参数 `force`）；存档当下还在飞的武器读档后在背包里。`CombatSystem.SendBack`／`ComeBack`。

跳舞（DMG p.225）：物品整数 OW_DANCING＝N（轮数，书上 4）的武器拿在手上，脚本调 ow_inc 的 OW_DanceStart(持武器者, 武器)（引擎没有玩家的使用按钮，职业内容给一个特殊能力或物品激活脚本去调）：武器离手落在脚边，持武器者自由行动；每轮（6 秒）武器自己打一次，用持武器者的攻击加值与伤害，打他正在打的敌人（攻击指令或最近一击的对象，同一区域 30 尺内，没有就这轮不打）；N 轮后飞回主手，主手有东西就进背包；持武器者死了或离开区域，武器留在原地。跳舞期间不能再次放出（−3），也不在手里。以上只在 PnP；经典规则原版没有这些，不受影响。C#：`ForkIncorporeal`、`CombatSystem.ThrowMelee`、`CombatSystem.Returns`、`CombatSystem.DanceStart`／`DanceRound`。

剑圣独门兵器也能浸透这三项（fork_weapability 表 的剑圣能力列，Flag 17＝幽冥、18＝投掷、19＝返回；书上各 +1，建议 Kind：幽冥 0、投掷与返回 1），只在主人拿着时有效，换别人拿就没有：幽冥打虚体照常命中（拳头或天生武器当独门兵器时也算）；投掷让 OW_ThrowMelee 不扣 −4；返回让丢出去的独门兵器回到手上。引擎没有玩家的投掷按钮：职业内容给一个特殊能力，脚本里调 OW_ThrowMelee。没有返回能力的独门兵器丢出去照旧算丢下（OW_ON_KENSAI_FORSAKE，HOW＝DROPPED，不破誓）。能不能浸透可用 OpenWinter 的 KensaiFlag 查。只在 PnP。C#：`KensaiRules.GhostTouches`、`Throws`、`ComesBack`。

### 语言的代价与原创扩展（需求 348、349）

语言不通的代价只在 PnP 的语言规则下生效，经典规则什么都不改。巧言术、通晓语言、心灵感应照说话时一样算听懂。说话者指定了现在说的语言时听者要懂那一种；没指定时只要有任何办法让对方听懂就算通。没有语言的说话者不算在用语言。

- 依赖语言的法术（法术表 fork_lang_spells 的行，或 prc_spells 的 Descriptor 带 Language-Dependent）：听不懂施法者的目标豁免 +4。表里标 NoSave 1 的（本来不给豁免），在过法术抗力后让它做一次意志豁免，过了就无效。
- 说服 −5、威吓 −2、说出口的唬骗 −5；佯攻是肢体动作，不减。
- 召唤生物听不懂主人时，命令晚一轮（6 秒）才照做，「原地待命」下不了。只限召唤物。
- 书写：放置物或物品设了书写语言（见公开变量 OW_WRITTEN_LANG），读不懂的人检视时掷一次解读文字（没有级数就用智力），DC 20：过了看到大意（作者写的大意，没写就是【】与[]里的词和数字），没过只看到假话，升级后可以再试。

原创扩展另有一个子规则 `PnpRule.LanguageExtras`（第 57 位＝OW_PNP_OFF2 第 25 位），属于语言子规则，预设开，可单独关：

- 战吼：敌对生物与玩家方开战时用母语喊一句（fork_lang_cry 有它语言的行才喊，30 米内同一边 60 秒一次）；听懂的玩家这一轮对他们先攻 +2，对他们的第一次豁免 +1。
- 喊话停战：见函数 LanguageParley。引擎没有界面，由脚本（对话、专长）叫。
- 同乡价：店主的母语（不是通用语）顾客会说时，买价 −5%、卖价 +5%。店主是在自己脚本里叫 OpenStore 的生物，模组也可以自己设在商店上。
- 猜语言：见函数 LanguageGuess。

## 原版接口的补充

原版就有、以前在 OpenWinter 没有作用的接口。沿用原版名字，不加 ApiLevel。

### 奔跑模式：SetActionMode／GetActionMode 的模式 100

PnP 才有（经典规则拒绝）。玩家在模式列切换「Run」（开了一直跑、再按一次停，不另占按键）；脚本用 `SetActionMode(oCreature, 100, TRUE/FALSE)`、`GetActionMode(oCreature, 100)`。开着时在陆地上移动＝奔跑：速度为平常移动（视为双倍移动）的 倍数÷2，倍数 4，穿重甲或重负载 3，再加 `fork_feat_gift` 的 Run（飞跑专长填 1）。奔跑中失去对 AC 的敏捷加值（有 Run 的不失去）；攻击或施法（物品除外）会停止奔跑。可连续跑体质值那么多轮，之后每轮体质检定 DC 10（每做过一次 +1，加 `fork_feat_gift` 的 RunCheck，耐力专长填 4），失败就停下、休息 1 分钟才能再跑；站着不动满一轮就重新计算。疲惫（力竭）时不能跑。尚未还原（等引擎）：原书奔跑须直线、助跑跳跃 +4（飞跑）；目前路线照寻路、没有跳跃系统。

### 飞行模式：SetActionMode／GetActionMode 的模式 101

PnP 才有（经典规则没有这套飞行，翅膀只有外观）。有飞行速度（`OW_FLY_SPEED` 大于 0）的生物在模式列多一个「Fly」：打开＝起飞（设 `OW_FLY_WANT`），关掉＝降落（拿掉它）。不能飞时（负重、疲惫、被缠住、生命骰不够）打开会被拒绝并说明原因；底下没有地方落地时照旧留在空中，模式保持开着；规则让它降下来（太慢、太累、掉下来）时模式自动关掉。飞行中照常点地面移动；攻击下方的生物时，如果够高（至少高 10 尺）、够远（30 尺到两倍飞行速度）、手上是穿刺武器（或 `OW_DIVE_ANY`）、路上没有阻挡，就自动俯冲（冲锋：第一击 +2、命中伤害加倍，AC −2 一轮），不然照常攻击。脚本用 `SetActionMode(oCreature, 101, TRUE/FALSE)`、`GetActionMode(oCreature, 101)`。脚本自己管起降的（专长切换形态等）在生物上设 `OW_FLY_OWNED`＝1，模式就不出现。AI 控制的生物照旧由脚本或 AI 设 `OW_FLY_WANT`。查询 `CreatureInfo` 的 `FlyMode`。

### Get2DAString：PnP 下 ecl.2da 的 LA 改读 racialtypes 的 ForkPnpLA

PnP 时 `Get2DAString("ecl", "LA", 种族行)` 回 `racialtypes` 该行 ForkPnpLA 的数字（有填才换，大小写不分），所以 PRC 从 `ecl.2da` 算经验与 ECL 的脚本（`inc_ecl` 的 `GetTotalLA`，经 `Get2DACache`）都拿到原书的等级调整；经典规则、或那栏没填，照读 `ecl.2da`。叠加种族（`OW_RACE_OVERLAY`）不影响，读的是角色自己的种族行。模板等级调整与等级调整买断照旧由 PRC 加减。查询 `CreatureInfo` 的 `LevelAdjustment`（种族那一项，照目前规则）。例：幻影裔 PnP +3（《邪魔宝典》p.138），经典 +1（PRC8）。

### 职业先决表与阵营分 PnP／经典：classes 的 ForkPnpPreReq、ForkPnpAlignRestrict、ForkPnpAlignRstrctType

PnP 时 `classes` 某列 ForkPnpPreReq 有填，就用那张 `cls_*` 表代替 PreReqTable：升级检查、升级画面的条件说明、推荐、算不算进阶职业（不能一级就拿）都照它；ForkPnpAlignRestrict 有填，就连同 ForkPnpAlignRstrctType 一起代替 AlignRestrict、AlignRstrctType（类型没填＝0，不限制；十进制或 `0x` 十六进位都行）。InvertRestrict 两边共用原栏。经典规则、或那栏没填，照读原栏（PRC8 原表一格不动）。脚本 `Get2DAString("classes", "PreReqTable"／"AlignRestrict"／"AlignRstrctType", 职业行)` 在 PnP 也回换过的值（阵营回 `0x` 两位十六进位），所以 PRC 缓存的 PreReqTable 也是换过的。已经在某进阶职业、但不符 PnP 前置的旧角色不收回已升的等级，只挡下一级。

### 职业奖励专长表分 PnP／经典：classes 的 ForkPnpBonusFeats

PnP 时 `classes` 某列 ForkPnpBonusFeats 有填，就用那张 `cls_bfeat_*` 表（只有 Bonus 一栏，格式同原表）代替 BonusFeatsTable 来决定每个职业等级能自选几个奖励专长：升级计划与升级画面的可选数量、推荐、表尾之后照最后间隔续算、史诗补欠都照它。经典规则、或那栏没填，照读 BonusFeatsTable（原表不动）；原栏空、只填这栏＝只有 PnP 给。奖励专长能从哪些专长里挑仍照 `cls_feat_*`，不受这栏影响。脚本 `Get2DAString("classes", "BonusFeatsTable", 职业行)` 在 PnP 且有填时回换过的表名。例：武装者（534）PnP 照职业说明每 4 级一个，经典照旧表。

### 一个职业的多组自选名额：fork_pick.2da

职业除了通用专长与奖励专长外，另有几种自选（宿敌、特殊能力……），各有名额和清单时用这张表。只在 PnP 起作用，经典规则当它不存在。

| 栏 | 含义 |
|---|---|
| Class | classes.2da 行号 |
| Group | 组名（标签）；同一职业同一标签的几行合成一组（不规则的时间表可以写几行） |
| Name | 给玩家看的组名 strref；`****` 就显示 Group |
| Start | 第一次给名额的职业等级 |
| Every | 之后每几级再给；`****` 只给一次 |
| Amount | 每次几个（`****` 算 1） |
| Cap | 最后给到的职业等级；`****` 不限 |
| FeatsTable | 这组可挑的专长：一张有 FeatIndex 栏的 2da；可加 GrantedOnLevel 栏＝该职业几级起才能挑 |

- 组里列出的专长，这个职业的奖励专长名额（含 fork_classextend 欠选）不再提供；它若同时是通用专长，仍可用通用专长名额拿。
- 先决条件照常检查。有名额又还有可挑的，升级必须选满；推荐会照清单补上。
- 升级画面和建角画面在原来的专长步骤里一起选：上方列出各组名额，清单里组内专长后面标组名。
- 奖励专长总数要自己扣掉分出去的组：用 `ForkPnpBonusFeats`（见上节）另给 PnP 的奖励专长表，经典表不动。
- 升级记录带 OW_PickGroups 标记；没有标记的旧等级做合法性检查时不套用分组。奖励专长表本身照现在的数据查，所以把 PnP 名额改少时，已经按旧名额升过的角色会被查出多选。
- 只在升级时选；表外续算与补欠仍用 fork_classextend。

### 替换系统每套分开选 PRC8 版或新版：fork_system（接口 285）

新系统替换 PRC8 的某套系统时，每套各选一个版本。**经典规则一律用 PRC8 版**；PnP 规则下照本局的选择，没选就照该系统声明的默认。内置五套（没有 fork_system.2da 就只有这五套）：`PSIONICS`（新灵能，默认新版）、`INCARNUM`（新魂能，默认 PRC8 版）、`TEMPLATES`（引擎模板 `fork_template`，默认新版，需求 332；PRC8 版＝它的 templates.2da）、`COMPONENTS`（新法术成分，默认新版，PRC8 版＝它自己的材料成分开关）、`VARIANTS`（职业变体，默认新版，关＝只有标准职业）。

| 栏（fork_system.2da） | 含义 |
|---|---|
| Code | 系统代号（大写）；填内置代号＝改它的名字、说明或默认 |
| Name | 给玩家看的名字：strref，或文字（`_` 代空格）；`****` 保留原来的 |
| Desc | 说明，写法同上 |
| Default | PnP 下没选时：1 新版、0 PRC8 版；`****` 保留原来的 |

- 选择存模块变量 `OW_SYS_代号`（魂能沿用 `OW_INCARNUM`）：1 新版、2 PRC8 版。模块自己设了就以模块为准；存档、战役下一章沿用。主机在角色选择画面「替换系统」里选，选项页给新游戏设默认（只列内置三套）；**第一个角色进入游戏后锁定**（`OW_SYS_LOCKED`）。
- 职业属于哪套系统：`classes.2da` 的 ForkSystem 栏填代号；灵能另认 `PsiCastProg` 有 1 或列在 `fork_psionics` 的职业（别的灵能职业要自己填 ForkSystem）。系统没开新版时，这些职业的 ForkPnpPreReq、ForkPnpAlignRestrict、ForkPnpBonusFeats 与 `fork_pick` 分组不生效。
- 只在某个版本出现的列：`classes.2da`、`feat.2da`、`spells.2da` 的 ForkSystemOnly 栏。`代号`＝只在新版，`!代号`＝只在 PRC8 版（经典规则算 PRC8 版），空＝都有。藏起来的职业不能选、专长不能挑也不自动给、法术不进职业清单；角色已经有的不移除。
- `fork_prcsw_pnp` 可加 System 栏（写法同 ForkSystemOnly）：这一行的开关值只在对得上时套用。
- 角色拿某系统的第一个职业等级时记下版本（局部整数 `OW_SYSVER_代号`）。带到选了另一版的局里照样能玩，合法性检查按记下的版本查旧等级，但**不能再升那套系统的职业**，升级画面说明原因。那套系统的等级全部失去后可以重新记。接口加入前就有的角色没有记录，不受限，下次升该系统职业时记下。
- 脚本问：`OW_SystemOn("PSIONICS")`，1＝在玩新版。数据脚本里原来看 `OW_RULES_CLASSIC` 来决定灵能走哪套的，应改问这个。

### 专长算作别的专长、知道异能的先决、可重复专长的次数（接口 778、774、777）

都只在 PnP 有效。

- `feat.2da` 选填栏 `ForkCountsAs`：`2830` 或 `2872;2873;2874`（专长行号）。持有这一行专长的人，在下列地方算作也持有列出的专长：职业先决表的 FEAT、FEATOR（FEATGRP、FEATOF 也算，但同一组里一个专长只顶一行）、`feat.2da` 的专长先决（PREREQFEAT1/2、OrReqFeat0–4、ForkAllFeats 等看“已有专长”的栏）、脚本的 `GetHasFeat`。不进专长清单、不给使用钮和次数；引擎自己的规则不读这一栏，所以新版专长已经做的效果不会再套一次。不连锁（被算作的专长自己的 `ForkCountsAs` 不跟着算）。
- `GetHasFeat` 对算作持有的专长回 1，不看使用次数。PRC 脚本里按那个专长给的效果会照做：数据线填之前要确认脚本做的事和引擎做的事不重叠。
- `feat.2da` 选填栏 `ForkReqPower`：`spells.2da` 行号，可写多个（`;` 分隔，全部都要）。要学会过该异能（任何职业学的或职业直接给的；暂借的不算），同一级学的异能也算（PHB p.87）。只在用新版灵能时检查。提示 "requires the power <名字>."。
- 可重复选的专长：`feat.2da` 的 `GAINMULTIPLE`＝1；脚本用 `OW_FeatCount` 问次数。改善灵晶仆（28055）设了它以后，灵晶仆的显能者等级每多选一次再 +1（XPH p.46“特殊”）；人格由脚本按次数给。

### 对话文字过译文表（用户端，需求 25）

对话视窗（新版与经典版）显示 NPC 的话和每个回复选项前，用户端把文字按换行拆开，每行先整行查 localization 的译文表（中文是 cn.tsv），查不到再拿表里带 `{0}` 的模板比对，套上译文；都查不到就原样显示。所以脚本（PRC 动态对话的 SetHeader／AddChoice、SetCustomToken 等）可以只写英文，把句子和译文加进 cn.tsv 即可。不用呼叫任何函数，经典与 PnP 相同。模板可以 `{0}` 开头（例：`{0} is known.`），但去掉占位符后至少要有 4 个字（对话）；系统讯息、飘字（不是人说的话）也收 `{0}` 开头的模板，那里要至少 8 个字。模组自带的对话（tlk 或已是中文）不在表里，不受影响。行里夹着颜色码或 `[[action]]` 标记的，要整行连标记一起写进表才对得到。回复的「继续」「结束对话」先分类再翻，不受影响。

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

`OW_PROMPT_TEXT`（玩家字串：最近一次 PromptText 的答案） `OW_PICKED`（玩家字串：挑中的蓝图 resref） `OW_PICKED_APPEARANCE`（玩家整数：挑中的外观行，-1 没挑） `OW_PROMPT_OK`（玩家整数：1 答了、0 取消） `OW_PICKED_KEY`（玩家字串：OW_PickFromList 挑中行的键） `OW_PICKED_INDEX`（玩家整数：挑中行的行号，-1 没挑） `OW_MASTERY_`（生物字串，后接专长号：技能精纯挑的技能行，`;` 隔开，需求 605） `OW_CRAFTSKILL_FAIL_`（生物整数，后接法术号：用技能检定代替法术失败时的总等级，升级前不能重试，需求 625） `OW_ITEM_PSIONIC`（物品整数：灵能物品的显能者等级，需求 596） `OW_POSSESSION_LEAVE`（附身者生物整数：不为 0 则附身中的宿主可用标准动作离开，请求 possession-leave，需求 565-11） `OW_UNTIL_REST_HEALPOOL_`（生物整数，后接专长号：今天治疗池已花的点数，休息归零，需求 617） `OW_SPELL_IMMUNE_DESC`（生物字串，配合 OW_SPELL_IMMUNE：描述符名逗号分隔，这些描述符的法术不被免疫挡掉，如 OW_SPELL_IMMUNE_EXC 按编号；需求 440） `OW_GRAFT_SHOP`（移植师字串：fork_graftshop 的 Shop 名，限定它做哪些；没设＝会的类别全做；需求 465） `OW_GRAFT_JOB_FREE` `OW_GRAFT_JOB_PAID` `OW_GRAFT_JOB_TOTAL` `OW_GRAFT_JOB_PAYER`（移植师身上：这件是雇来做的、收的价、总小时、付钱的人；做完或取消即清；需求 465） `OW_GRAFT_COMMISSION`（身体上：正在为它做移植体的移植师，状态行用） `OW_GRAFT_VIRTUAL` `OW_GRAFT_VAREA`（冒险者手册的虚拟移植师：标记、开工所在区域；需求 468） `OW_GRAFT_WS_`（玩家字串，后接 Shop 名：该移植师的委托，读档后重建；需求 468） `OW_MINERAL` `OW_MINERAL_MASS`（放置物：金属与矿物侦测权杖看得到的矿物名称、磅数；需求 397） `OW_ITEM_CL`（物品整数：取消权杖算物品豁免用的施法者等级） `OW_ROD_MINUTES` `OW_ROD_RULING`（统御权杖：已用分钟、开始统御的时间） `OW_ROD_THUNDER` `OW_ROD_SPARK` `OW_ROD_DAY_` `OW_ROD_WEEK`（雷电权杖：雷鸣／闪电备好到几秒、`OW_ROD_DAY_`后接 thunder／spark／clap 为用过的世界日、雷电齐发下次可用的世界日） `OW_ROD_SNAKE` `OW_ROD_USED` `OW_ROD_USED_DAY`（物品整数：火焰扑灭权杖今天用掉的次数与那天的世界日；需求 397） `OW_ATTUNED_`（物品整数：加上持有者编号，那个持有者拿着这把武器的游戏分钟，满 1440 就是配合完成；需求 474） `OW_ROD_FIXED` `OW_ROD_SAFE_FROM` `OW_ROD_SAFE_ROD` `OW_ROD_SAFE_UNTIL`（蟒蛇、不动、安全权杖：蛇的编号、固定标记、每个人进乐园前的位置、乐园对应的权杖与结束日；需求 397） `OW_ROD_STORED` `OW_ROD_ABSORBED`（吸收权杖：现存与累计吸收的法术环数） `OW_ROD_RELEASE`（生物整数：吸收权杖的能量付下一个法术到几秒） `OW_ROD_FORM`（物品整数：连枷、领主之力权杖现在的形态） `OW_ROD_ARMED`（物品整数：毒蛇权杖的蛇出现到几秒为止） `OW_ROD_NEXT`（物品整数：毒蛇权杖下次能用的世界日） `OW_RAISE_ONLY`（生物整数：尸体只能用复生类法术救回，需求 597） `OW_KIND_`（生物整数前缀 + 种类名：1 属于、-1 排除，需求 597） `OW_NO_INHALE`（生物整数：屏住呼吸，不受 INHALED 种类的法术，需求 597） `OW_POLY_KEEPS`（生物整数：变形后仍能用自己的法术与灵能，需求 597） `OW_CREATION_CODE`（造物者整数：最近一次 OW_CreateCreation 的代码，需求 597） `OW_BREATHSTEAL`（生物整数：偷袭龙时牺牲的偷袭骰数，需求 617） `OW_BREATH_BLOCKED_UNTIL`（生物浮点：龙到这个游戏时间前不能喷吐，需求 617，引擎写，脚本可读） `OW_POISON_USE`（生物整数：＞0＝用毒训练，不会毒到自己，需求 617） `OW_INV_HELLSHIELD`（生物整数：狱火护盾开着，需求 624） `OW_INV_INFUSE`（生物整数：等着套上下一次物品施法的狱火灌注种类，用掉即清，需求 624） `OW_UNTIL_REST_HELLINFUSE`（生物整数：今天狱火灌注已用次数，休息归零，需求 624） `OW_HELLFIRE_CON`（效果标签：狱火体质伤害，需求 624） `OW_DIMANCHOR`（效果字串标记：次元锚，需求 624） `OW_DIVINE_GIFTS`（生物整数：会的神之眷顾位，需求 624） `OW_DIVINE_BLAST`（生物整数：等下一发魔焰的不洁／治疗之焰，用掉即清，需求 624） `OW_DIVINE_GIFT_`（效果标签前缀 + 眷顾号，需求 624） `OW_ELDRITCH_ARM`（生物整数：下一个法术接魔焰的方式，需求 624） `OW_UNTIL_REST_WEAVE`（生物整数：今天魔焰织法已用次数，休息归零，需求 624） 

没写位置的是生物变量；没写类型的是整数。`OW_RULES_CLASSIC` 为 1 时多数不生效。

| 名字 | 意思 |
|---|---|
| `OW_RULES_CLASSIC` | 模块：1＝经典规则，没设＝PnP |
| `OW_RULES_30` | 模块：1＝已做好 3.0 版的规则用 3.0，没设＝3.5（默认）；`OW_RULES_CLASSIC` 为 1 时不看。目前读它的：法术专攻系列专长的 DC（3.5＝+1／+2／+3，3.0＝+2／+4／+6） |
| `OW_TURN_BASED` | 模块：1＝允许回合制战斗（经典规则下无效）。主机可在选角画面（规则选择旁）开关；模块自己设了就以模块为准 |
| `OW_NO_TURN_BASED` | 区域：1＝这个区域不用回合制战斗（需求 11） |
| `OW_TB_BEGIN_SCRIPT` | 模块局部字符串：回合制战斗开始时在战斗区域上跑的脚本 |
| `OW_TB_END_SCRIPT` | 模块局部字符串：回合制战斗结束时在战斗区域上跑的脚本 |
| `OW_TB_TURN_BEGIN_SCRIPT` | 模块局部字符串：回合开始时在轮到的生物上跑的脚本 |
| `OW_TB_TURN_END_SCRIPT` | 模块局部字符串：回合结束时在那个生物上跑的脚本 |
| `OW_PARTY_CONTROL` | 模块：1＝允许操作队友，-1＝禁止，没设＝由主机决定（主机的选择记在模块变量 `OW_PARTY_CONTROL_HOST`，默认关）。经典规则下一样有效。规则在 `Players/ForkPartyControl`：只能操作自己的（含队友召出来的）雇佣队友、动物伙伴、魔宠、召唤物、自己支配／奴役来的生物（受支配随从；只限支配，被魅惑的不行；操作期间引擎放开支配的「不可下令」锁，放手时锁回，判断用 `FamiliarPossession.DrivableBy`），要同区、活着、可下令、不在对话中、没人在操作，本尊没死（倒地濒死时仍可操作、可换人，好让队友去救）；挂在引擎的 `ControlGate` 上，所以名单的 `canControl` 也照这套。切走时给本尊 `ForkStandIn`（跟随被操作的队友、还手），切回时拿掉。本尊死亡、队友死亡／消失／被解雇／离开区域、开关被关时自动交还并提示；被操作的队友被他人支配或魅惑、本尊被支配时也交还且不能切；自己支配来的生物一解除支配（驱散、到时、豁免成功）就交还。界面：角色选择画面「操作队友（测试版）」开关（单人默认关，记在设置 `Gameplay.PartyControl`，换模块时带到下一个模块，模块自己设了就不能改）；自己队友的环形菜单「操作」（完整队友菜单放在西北「非战斗命令」环），操作中在自己身上「换回自己」、在本尊身上也有「换回自己」；事实 `canControl`、`controlling`、`controlOwner`。请求 `party-control { target }`（目标是自己的角色＝交还）、`party-control-release`。队伍头像：HUD 资料 `self.owner`（操作中＝本尊 id，否则 0）、队员的 `canControl`；被操作的队友也收到自己的 HUD（`HudFeed.Fed`），队伍名单以本尊的队伍为准。两种界面都在头像上双击：能操作的队员＝操作它，本尊＝换回自己；现代界面本尊名字前加「◆」并绿框、自己的框名字前加「⇄」，经典界面本尊头像绿框、大头像金框，悬停文字说明。本尊代管可设两项（操作中右键本尊的环形菜单；请求 `party-control-standin { stay?, attack? }`）：原地待命／跟随、不还手／还手，记在角色的局部整数 `OW_PARTY_STANDIN_STAY`、`OW_PARTY_STANDIN_NO_ATTACK`（1＝开，跟存档走），环形事实 `standInStay`、`standInAttack`。从没给过快捷栏的队友第一次操作时，客户端照默认规则自动填好并存在它身上。操作中施法提示行发给被操作的队友（本尊与它的施法直接认出法术名，别人的用它的法术辨识）；换人／交还时重发新视角看得到的陷阱，旧视角的潜行目标不会因此被误显示。脚本 `ActionRest` 对被操作的队友仍照 NPC 立即完成（原版队友行为，故意不改）。回合制（`OW_TURN_BASED`）里：能操作的队友轮到时操作自动切过去、等她下令（切换会丢掉它的 AI 排好的动作和目标），轮到本尊时切回本尊（本尊濒死时不切，直接过）；遭遇结束回到开打前操作的那个；状态条有「结束回合」按钮（状态行 `ow_turn`，动作 `ow_turn_end`，不开操作队友时也有）。设成交给电脑的见 `OW_PARTY_TURN_COMPUTER`。**测试版，已知限制**：读档回到自己的角色 |
| `OW_NO_PARTY_CONTROL` | 区域：非 0＝这个区域不能操作队友（已在操作的会被交还） |
| `OW_PARTY_CONTROL_HOST` | 模块：主机在选项里选的「操作队友」（1＝开，没设＝关）；只在 `OW_PARTY_CONTROL` 没设时才看，一般不用自己写 |
| `OW_ABILITY_AI` | 模块：1＝玩家一方的生物（追随者、跟班、伙伴、魔宠、召唤物，没人操作时）战斗中由引擎自动使用九剑招式与灵能（`Rules/ForkAbilityAi`，docs/ABILITY_AI.md）；法术、专长、攻击仍是原版脚本。实机验过前默认关 |
| `OW_ABILITY_AI_AUGMENT` | 生物：能力 AI 自己设过的增幅点数＋1；`OW_PSI_AUGMENT` 与它不符就当是玩家设的，AI 不改 |
| `OW_COHORT_NATIVE` | 模块：1＝追随者的生成、名字外观、起始装备、分经验、登记、删除由引擎做（`Rules/ForkCohortNative`，docs/COHORT.md）；没设或 0＝招募仍在背后跑 PRC8 手册脚本的最后一步。实机验过前默认关 |
| `OW_COHORT` | 生物：1＝引擎做出来的追随者（跑原版跟班脚本，每轮分主人的经验）；引擎自己写，一般不用设 |
| `OW_TEMPLATE_FREE` | 模块：1＝玩家可以在冒险者手册「模板一览」直接选模板，-1＝不行，没设＝由主机决定（记在模块变量 `OW_TEMPLATE_FREE_HOST`，默认关；设置 `Gameplay.FreeTemplates`，新游戏带入，换模块带到下一个模块）。只在桌面规则新版模板下有效。能不能选照 `ForkTemplates.CanTake`，选了走 `Apply`（同样发 `OW_ON_TEMPLATE`）。请求 `template-free { on }`（单人或城主、模块没设时才能改）、`template-pick { label }`；规则资讯带 `freePick`、`canSetFree`。F8-82。 |
| `OW_PARTY_STANDIN_STAY` | 玩家角色（随存档）：非 0＝操作队友时，她自己的角色原地等候；没设＝跟随。一般由客户端的选项写入 |
| `OW_PARTY_STANDIN_NO_ATTACK` | 玩家角色（随存档）：非 0＝操作队友时，她自己的角色不主动出手；没设＝照常出手。一般由客户端的选项写入 |
| `OW_PARTY_TURN_COMPUTER` | 队友（随存档）：非 0＝回合制里它的回合交给电脑；没设＝操作队友开着时由主人下令（轮到它时操作自动切过去）。一般由队友环形菜单写入（请求 `party-control-turns { target, computer }`，事实 `turnsByMe`、`turnsByComputer`） |
| `OW_WEATHER_HOURS` | 模块整数（接口 506）：随机天气每几个游戏小时掷一次，没设＝1，-1＝不做，见“随机天气与风” |
| `OW_CLIMATE` | 区域整数：气候，1 寒带、2 温带（没设）、3 沙漠，随机天气按它掷表 |
| `OW_WEATHER_FIXED` | 区域整数：非 0＝这个区域的天气与风由设计者管，随机天气不动 |
| `OW_TORNADO` `OW_TORNADO_PULL` `OW_TORNADO_RADIUS` `OW_TORNADO_WEATHER` | 龙卷风漏斗（需求 542）：标签 OW_TORNADO＝漏斗；物件浮点 OW_TORNADO_PULL（吸力米）、OW_TORNADO_RADIUS（卷入米）；整数 OW_TORNADO_WEATHER＝1 是随机天气放的漏斗（天气结束时拿掉） |
| `OW_WIND` `OW_WIND_DIR` `OW_WAVES` | 区域整数：风速（英里／时）、风向（1–360）、浪（1 平静、2 有浪、3 风暴）；随机天气每次掷都写这三个，设计者与脚本也可以手设 |
| `OW_WEATHER` `OW_WEATHER_PRECIP` | 区域整数（随机天气写，脚本读）：天气种类（0 正常、1 热浪、2 骤寒、3 刮风、4 降水、5 雷暴、6 冰雪暴、7 沙尘暴、8 暴风、9 风雪暴、10 飓风、11 龙卷风、12 豪雨）与降水种类（1 雾、2 雨、3 雪、4 雪雨） |
| `OW_PRC_MANEUVERS` | 模块：1＝PRC8 原有的战斗动作照跑 PRC 脚本，没设＝用引擎的 |
| `OW_INCARNUM` | 模块：魂能系统的版本选择，1 新版、2 PRC8 版、没设＝默认（PRC8 版）；经典规则下无效；新系统（引擎内的魂能：魂能点、灵魂融合、脉轮、魂能专长）已可用，部分灵魂融合与职业能力还没做完。见“替换系统”（接口 285） |
| `OW_SYS_INVOCATIONS` | 模块：新版邪术（A13，fork_system 代号 `INVOCATIONS`，默认 PRC8 版，只 PnP）。新版由 `Rules/ForkInvocationsClass` 每秒对一次邪术师（classes 112）的职业能力：伤害减免 x/寒铁（3 级 1，每 4 级 +1，效果标签 `OW_INV_CLASS`）、10 级选的能量抗力（PRC8 专长 4461–4465 是选择记录；5 点，20 级 10 点，同标签）、操纵物品（4 级起把 `UseMagicDevice` 加进 `OW_TAKE10`，生物整数 `OW_INV_TAKE10`＝这一项是它加的）；生物字符串 `OW_INV_CLASS_SIGN` 记上次套的内容。新版开着时 fork_system 的 PrcScripts 略过 PRC8 的 `inv_warlock`。规则数字在 `Rules/ForkInvocations`（魔焰骰数、等效法术等级〔勘误版〕、DC、各阶开放等级、已知数）。魔焰与各邪术效果仍是 PRC8，原生版待需求 621 另外新版用原生法术处理器（需求 621，`Rules/ForkInvocationsCast`）丢魔焰（法术 2083）与塑形魔力之矛、连锁、锥、线、魔力之灭（18058、18099、18125、18126、18142），异变读施法者整数 `BlastEssence`：等效法术等级与 DC 照原书（异变或塑形的等级），远程接触（重击骰数加倍）、法术抗力（强酸之焰无视）、对物体半伤（重锤之焰全伤）、塑形的反射减半、连锁次级目标半伤；异变效果做了恐惧（颤栗）、作呕、暗影、硫磺（着火，生物整数 `OW_INV_BRIMSTONE`）、寒霜（敏捷 −4，标签 `OW_INV_HELLRIME`）、困惑、强酸、深黯、束缚、阻碍、重锤、灾厄、穿透（法术抗力 −5 一分钟；穿透检定 +4 借需求 345 的 `OW_NEXT_ROLL_BONUS_SPELLRESISTANCE`，没用掉就还原）。邪术的奥术失败率：轻甲不算，中甲有战地施法者也不算。没做的（惊骇一击、魔焰大刀、推斥、恶臭、腐化、衰亡、魂能之焰）以及第二个异变、狱火魔焰、法术之焰、魔焰雕塑者、心灵射击、狂野乱舞时整发交回 PRC8 脚本。 |
| `OW_SYS_TRUENAMES` | 模块：新版真名魔法（A16，fork_system 代号 `TRUENAMES`，默认 PRC8 版，只 PnP）。开着时真名师（classes 228）的言灵由 `Rules/ForkTruenamesCast` 原生处理（真名咏唱检定、抵抗／序列法则沿用 PRC 变量 `PRC_LawOfResistance`／`PRC_LawOfSequence`＋正向法术号），`fork_utterance` 没写效果的仍跑 PRC8 脚本 |
| `OW_SYS_SHADOWCASTING` | 模块：新版暗影秘术（A16，fork_system 代号 `SHADOWCASTING`，默认 PRC8 版，只 PnP）。规则数字在 `Rules/ForkShadowcasting`；开着时 `ForkShadowcastingCast` 原生处理 `fork_mystery` 写了效果的秘术（每日次数照原书、记在 PRC 变量 `PRC_MystUses`＋主法术号），学习时加原书分支规则 |
| `PathBonus1`～`PathBonus6` | 角色持久变量（沿用 PRC8 shd_inc_mystknwn）：已领的暗影秘使奖励专长 feat 号。新版（A16 `ForkShadowPaths`）开着时应得数照原书＝已开始路径数÷2（2 级起），减去这里已填的；请求 `shadow-path-feat {feat}` 领一个，法术书职业项 `pathBonus`（还欠几个）、`pathFeatChoices`（可选 feat 号） |
| `OW_SYS_MARTIAL` | 模块：新版武术选项（A15，fork_system 代号 `MARTIAL`，默认新版（C 的原生窗 zh-modern db03d0ed），只 PnP）。新版由 `Rules/ForkMartial`＋`Players/ForkMartialPanel` 照《战斗卷册》做原本 PRC8 对话问的选择：快速恢复（专长 4242，每天一次、迅捷、恢复一招）、灵魂复苏（2890，耗灵能专注与等同招式等级的灵能点、迅捷、恢复一招）、适应武器（3538，休息之间一次、脱战，把一种武器的专注／专精／精通重击等专长连同等级纪录一起换到身上带着且熟练的另一种武器）、永恒训练（24127／法术 19308，每天 1＋3/5/7/9 级各一次、每遭遇一次：对一种族攻击与伤害＋智力洞察，或借一招虔心／钢魂招式到遭遇结束）、玉凤法师（法术 19287/19292/19298/19302：奥术之怒＋4 攻击与每环 1d10、秘凤减伤 2×环/邪恶（上限 10）、火鸟 1 分钟 10 尺光环每环 1d6 半火半魔法、反射 DC 14＋施法属性）。开着时用这些专长不跑 PRC8 脚本，改送 `martial-open`；协定 `專案資料/a15_tob/協定-九劍原生.md` |
| `OW_SYS_BINDING` | 模块：新版契约魔法（A14 灵契师，fork_system 代号 `BINDING`，默认 PRC8 版，只 PnP）。新版由 `Rules/ForkBinding*.cs` 做：立契、契约强身、契灵能力、契约专长；PRC 的 bnd_* 脚本跳过（PrcScripts） |
| `OW_BIND_SECONDS` | 模块整数（A14）：一般立契要几秒（画徽记＋召唤＋立契），没设＝126 |
| `OW_BIND_RUSH_SECONDS` | 模块整数（A14）：快速立契要几秒，没设＝66（检定 −10） |
| `OW_BND_N` | 生物整数（A14 12-07，引擎写，脚本别动）：目前的契约数 |
| `OW_BND_V` | 生物整数前缀（A14 12-07，引擎写，脚本别动），后接序号 0…：第几个契约的契灵（fork_vestige 行号） |
| `OW_BND_Q` | 生物整数前缀（A14 12-07，引擎写，脚本别动），后接序号：1＝有益契约、0＝有害契约 |
| `OW_BND_T` | 生物字符串前缀（A14 12-07，引擎写，脚本别动），后接序号：契约结束的 Clock.TotalMs（24 游戏小时） |
| `OW_BND_AUG` | 生物字符串（A14 12-07，引擎写，脚本别动）：选定的契约强身（fork_pact_aug Label，`;` 隔开，可重复） |
| `OW_BND_AUGOK` | 生物整数（A14 12-07，引擎写，脚本别动）：1＝立契时没选强身，现在可补选一次 |
| `OW_BND_SIGN` | 生物整数（A14，玩家按钮写）：1＝压制表征（有害契约的表征一律显示） |
| `OW_BND_PEND` | 生物字符串（A14 12-07，引擎写，脚本别动）：进行中的立契，`契灵行|快速|完成游戏秒|X|Y|强身` |
| `OW_BND_EXPEL` | 生物整数（A14 12-07，引擎写，脚本别动）：今天用掉的解除契约次数，休息清 |
| `OW_BND_EXPELPEN` | 生物整数（A14 12-07，引擎写，脚本别动）：1＝下一次立契检定 −10（解除契约后），立契后清 |
| `OW_BND_RAPID` | 生物整数（A14 12-07，引擎写，脚本别动）：1＝今天已用过快速立契专长（不吃 −10），休息清 |
| `OW_BND_TG_` | 生物整数前缀（A14，玩家按钮写），后接 fork_vestige_ab Label：1＝可开关的契灵能力开着 |
| `OW_BND_ON_` | 生物整数前缀（A14 12-07，引擎写，脚本别动），后接 fork_vestige_ab Label：1＝这个可开关的契灵能力契约在而且开着（需求 675；`fork_auraeffect` 的 Local 栏填它，契灵减值灵光跟着契约与开关） |
| `OW_BND_AC_` | 生物字符串前缀（A14 12-07，引擎写，脚本别动），后接能力 Label：契灵主动能力冷却到的游戏秒 |
| `OW_BND_AD_` | 生物整数前缀（A14 12-07，引擎写，脚本别动），后接能力 Label：每日次数的主动能力今天用了几次，休息清 |
| `OW_BND_EFFECTS` | 生物字符串（A14 12-07，引擎写，脚本别动）：契约给的真效果记录（`项目=类型=数值;…`），变了才重给 |
| `OW_BND_EFFECT` | 效果标签（A14）：契约给的真效果（能量抗性／免疫、DR、专长、看见隐形、真知、黑暗视觉、隐蔽、天生护甲、快速治疗）与每个契约的标记效果（SpellId＝契灵的 spells 行号） |
| `OW_BND_ACT` | 效果标签（A14）：契灵主动能力造成的状态。下一击类（Shape NEXT，需求 675）的效果标签是 `OW_NEXT_ATTACK|条件|BND:能力`，用了或 12 秒到就没 |
| `OW_BND` | `ForkBonuses` 来源前缀（A14，写成 `OW_BND/`）：契约能力（`OW_BND/契灵/能力/n`）与契约强身（`OW_BND/AUG/项目`）给的加值 |
| `OW_SYS_MARTIAL` | 模块：新版武术选项（A15，fork_system 代号 `MARTIAL`，默认 PRC8 版，只 PnP）。新版由 `Rules/ForkMartial`＋`Players/ForkMartialPanel` 照《战斗卷册》做原本 PRC8 对话问的选择：快速恢复（专长 4242，每天一次、迅捷、恢复一招）、灵魂复苏（2890，耗灵能专注与等同招式等级的灵能点、迅捷、恢复一招）、适应武器（3538，休息之间一次、脱战，把一种武器的专注／专精／精通重击等专长连同等级纪录一起换到身上带着且熟练的另一种武器）、永恒训练（24127／法术 19308，每天 1＋3/5/7/9 级各一次、每遭遇一次：对一种族攻击与伤害＋智力洞察，或借一招虔心／钢魂招式到遭遇结束）、玉凤法师（法术 19287/19292/19298/19302：奥术之怒＋4 攻击与每环 1d10、秘凤减伤 2×环/邪恶（上限 10）、火鸟 1 分钟 10 尺光环每环 1d6 半火半魔法、反射 DC 14＋施法属性）。开着时用这些专长不跑 PRC8 脚本，改送 `martial-open`；协定 `專案資料/a15_tob/協定-九劍原生.md` |
| `OW_UNTIL_REST_TOB_SUDDEN` `OW_UNTIL_REST_TOB_APT` `OW_UNTIL_REST_TOB_ETBL` | 生物整数（A15）：快速恢复已用、适应武器已用、永恒训练今天已用几次；休息时随 `OW_UNTIL_REST_` 前缀一起清掉 |
| `OW_TOB_ETBL_TEMP` `OW_TOB_ETBL_TEMPCLS` | 生物整数（A15）：永恒训练借来的招式（spells 行）与它挂在哪个武术家职业；遭遇结束（离开战斗）或下一场遭遇开始时收回 |
| `OW_TOB_WRATH` `OW_TOB_WRATH_UNTIL` | 生物整数（A15）：奥术之怒烧掉的法术环级（下一次攻击命中加这么多 d10 魔法伤害）与到期时间（unix 秒，6 秒）；攻击效果标签 `OW_NEXT_ATTACK\|OW_TOB_WRATH`（＋4） |
| `OW_TOB_FIREBIRD` `OW_TOB_FIREBIRD_UNTIL` `OW_TOB_FIREBIRD_DC` | 生物整数（A15）：火鸟步法烧掉的环级、光环到期时间（unix 秒，1 分钟）、反射 DC；每轮开始（PrcManeuvers.OnRoundStart）烧 10 尺内其他生物，PRC8 的 `ToB_JPM_FireB` 清掉就停 |
| `OW_TOB_JPM_MYSTIC` | 效果标签（A15）：秘凤步法烧法术位给的伤害减免 2×环/邪恶；PRC8 的 `ToB_JPM_MystP` 清掉时移除 |
| `OW_TOB_ETBL_RACE` | 效果标签（A15）：永恒训练对一种族的洞察攻击／伤害加值（SpellId 19315），遭遇结束移除 |
| `OW_SYS_` | 模块，前缀：后接系统代号（如 `OW_SYS_PSIONICS`），1 新版、2 PRC8 版、没设＝默认（接口 285） |
| `OW_SYS_CRAFTING` | 模块：PRC8 制作能力（`prc_craft`）改开原生制作窗／附魔页，1 新版（默认）、2 PRC8 版（`Rules/ForkCraftTalk`，docs/CRAFTING-NATIVE.md） |
| `OW_SYS_LOCKED` | 模块：1＝已有角色进入，各系统版本不能再改（接口 285，引擎写，脚本只读） |
| `OW_VARIANT_` | 生物，前缀：后接职业行号，该职业选的变体／替代能力标签（`;` 分隔；G11 `ForkVariants`，引擎写，脚本只读） |
| `OW_ON_VARIANT_` | 模块（字符串，名字后接变体标签的大写）：该变体在升级时被选上后，跑这个脚本（OBJECT_SELF 是该生物，一次），见表 fork_variant 的说明（需求 367；C# `ForkVariantEffects`） |
| `OW_SYSVER_` | 生物，前缀：后接系统代号，该角色这套系统的等级是在哪个版本下拿的：1 新版、2 PRC8 版（接口 285，引擎写，脚本只读） |
| `OW_FLY` | 离地高度（分米），0＝在地面 |
| `OW_MOTION` | 画面上的动作状态，脚本指定：1 飞行、2 游泳、3 攀爬、4 被擒抱，-1＝一律不显示；没设（0）＝引擎自己算（被擒抱 → 贴天花板算攀爬 → 飞行 → 游泳）。只影响客户端播哪套动作，不改体型（`Phenotype`）、不进存档。经典规则下也生效 |
| `OW_WATERWALK` | 生物：非 0＝能在水面行走（接口 302，见“水面行走”） |
| `OW_SONG` | 生物（字符串）：正在表演的歌曲标签（`fork_song`，需求 610） |
| `OW_SLAMETA_` | 生物（整数）：`OW_SLAMETA_`＋专长行号（第二格起再加 `_`＋格号）＝这个专长选的类法术能力的法术号加 1（需求 628、634） |
| `OW_SLAMETA_USED_` | 生物（整数）：`OW_SLAMETA_USED_`＋专长行号（第二格起加 `_`＋格号）＝今天用了几次 |
| `OW_SLAMETA_DAY_` | 生物（整数）：`OW_SLAMETA_DAY_`＋专长行号＝次数对应的游戏日加 1 |
| `OW_SLAMETA_QROUND` | 生物（整数）：最近一次瞬发类法术能力所在的轮数加 1（每轮最多一次） |
| `OW_FOLLOWER_KIND` | 生物（字符串）：`Mount` 或 `Cohort`，表示它是主人召的专用坐骑或部属（需求 603）；再召同种会换掉旧的 |
| `OW_LEADER_MOD` | 生物（整数）：领导力的修正和（声誉、部属死亡等），加进领导力得分 |
| `OW_SPIRIT_CAP` | 生物（整数）：灵体夥伴能存的法术环数 |
| `OW_SPIRIT_STORED` | 生物（整数）：灵体夥伴已存的法术环数 |
| `OW_BREATH_DICE` | 生物（整数）：龙魔宠吐息的 d6 数 |
| `OW_BREATH_TYPE` | 生物（字符串）：吐息的能量 |
| `OW_BREATH_NEXT` | 生物（整数）：下次可吐的世界秒 |
| `OW_SONG` | 生物（字符串）：正在表演的歌曲标签（`fork_song`，需求 610） |
| `OW_LAVA` | 触发区／圈／区域（整数）：熔岩（DMG p.304，PnP，归「环境」）：1 接触每轮 2d6 火焰、2 浸入每轮 20d6 且没有空气（需求 597 第 12 项）；飞行、漂浮的生物不受地面标记影响；需求 642 的危险点搜索也认它 |
| `OW_LAVA_TOUCH` | 生物（整数）：脚本说这一轮碰到熔岩的等级，下一轮检查后清掉 |
| `OW_LAVA_AFTER`、`OW_LAVA_DICE` | 生物（整数）：离开熔岩后还要受伤几轮、每轮几个 d6 |
| `OW_ENV_HALF` | 生物（整数）：大于 0 时环境伤害（熔岩）减半（身体适应） |
| `OW_RES_MEMBERS` | 生物（字符串）：共鸣组领袖身上，成员对象号用 `;` 隔开（需求 597 第 10 项） |
| `OW_RES_LEADER` | 生物（对象）：共鸣组成员身上，领袖是谁 |
| `OW_LEAP_FEET` | 生物（整数）：一跳最远尺数（立定跳远；`fork_feat_move` Kind Leap 加上去，需求 613） |
| `OW_LEAP_RISE_FEET` | 生物（整数）：跳上去的地面最多高出脚下几尺（屋顶跳跃；Kind Rise） |
| `OW_WALLRUN_FEET` | 生物（整数）：沿墙跑一次最远几尺（飞檐走壁；Kind WallRun） |
| `OW_SPEED` `OW_SWIM` `OW_BURROW` | 自身的陆地、游泳、掘地速度（尺） |
| `OW_BURROW_WANT` `OW_BURROWING` | 脚本要求掘地；引擎写：现在是否在地下 |
| `OW_BURROW_CRUSH` | 生物：非 0＝掘地结束时若还在不能待的地方（地下无地面处）被推出到最近的空地，每推出 5 尺受 1d6 钝击伤害（需求 456 第 24 项；不设就只推出、不伤） |
| `OW_STABLE` | 生物：非 0＝瀕死且被稳定着（`OW_Stabilize` 写，站起来或死了自动清；脚本只读） |
| `OW_CLIMB` | 大于 0＝蛛行 |
| `OW_WALL_MATERIAL` | 字符串（需求 706-8），设在触发器上，否则区域，否则模块：`ROCK`／`EARTH`／`WORKED`（凿砌过的石工、砖墙等人造面）。什么都没设＝天然岩石 |
| `OW_CLIMB_EARTH` | 生物整数（需求 706-8；XPH 岩壁行走）：≠0＝它的攀爬只抓得住岩石与泥土。在标成别的材质的墙面上一动就掉下来（每轮至多掉一次）。脚本照旧用 `OW_CLIMB` 给攀爬能力，另设本变量 |
| `OW_STONEWORK_SEARCH` | 生物整数（需求 706-8）：在石工处（材质 `WORKED`；没标材质时地底区域也算）搜索加这么多。与石工知识专长叠加 |
| `OW_CLIMB_HALF` | 生物整数（需求 673；XPH 壁行者）：≠0＝蛛行者在墙面和天花板上半速、不能奔跑。PnP |
| `OW_MOVE` | 效果标签 `OW_MOVE:…`（需求 677）：`OW_MOVE:fly=60,man=4,climb=20,swim=30,glide=40,burrow=10`（尺；man＝机动性 1–5）。效果在身上时给这些移动方式，到期或被解除就收回。PnP |
| `OW_NOFLY` | 效果标签（需求 677）：带着它不能飞，在空中的会掉下来（照坠落规则）；时间用效果的持续时间控制 |
| `OW_LOWERDR` | 效果标签 `OW_LOWERDR:n`（需求 677）：目标的每一种伤害减免都少 n；不叠加取最大。C# `ForkLowerReduction.Apply` 会顶掉旧的重新计时 |
| `OW_SEAL_SPELL` | 门／箱子整数：灵印封存的法术行＋1 |
| `OW_SEAL_ML` | 门／箱子整数：灵印的显能者等级 |
| `OW_SEAL_DC` | 门／箱子整数：灵印异能的豁免 DC |
| `OW_SPECIAL` | 物品字串：特殊奇物代号；`greaterice`（高级冰心）持有者每轮受 1d4+1 寒冷伤害，黄昏自动降下寒冬（需求 676；Frostburn） |
| `OW_FIMBUL_DAY` | 高级冰心整数：今天已用过芬布尔之冬的日号（引擎记 `DayNumber`＋1） |
| `OW_SQUEEZE` | 生物整数或效果标签（需求 564-10；XPH 星质形态，PnP）：能穿过关着的门和铁栅，不被别的生物占位挡住 |
| `OW_AIRTIGHT` | 门或阻挡物的整数：≠0＝密封，`OW_SQUEEZE` 也过不去 |
| `OW_BARS` | 置放物等的整数：≠0＝栅栏、铁闸，`OW_SQUEEZE` 能穿过 |
| `OW_CLIMB_SPEED` | 生物：攀爬速度（尺），能走岩壁、岩架（不含天花板），在上面按这个速度对 30 尺折算。种族用 `racialtypes` 的 ForkPnpClimb。PnP |
| `OW_CLIMB_DC` `OW_CLIMB_FAST` `OW_CLIMB_ROUND` `OW_CLIMB_OK` | 没有攀爬速度的玩家也能爬岩壁、岩架（PnP，《玩家手册》p.69 攀爬）：在上面每轮（6 秒）攀爬检定。DC＝所在触发范围的整数 `OW_CLIMB_DC`，没有看区域的，再没有看模块的，都没有＝15（粗糙天然岩壁）；触发范围或区域设 −1＝没有抓手，一上去就掉下来；重力（G1 编号 168）以后加在这个 DC 上。加值＝攀爬技能（没有就力量调整值减防具检定减值），再减负重减值。成功该轮四分之一速度前进（生物设 `OW_CLIMB_FAST`＝1 是加速攀爬：检定 −5、半速），差 4 以内原地不动，差 5 以上掉到最近的地面，每 10 尺 1d6（至少 1d6、最多 20d6）；攀爬中受伤马上再检定，没过就掉下来。攀爬中失去对 AC 的敏捷加值与盾牌加值。`OW_CLIMB_ROUND`／`OW_CLIMB_OK` 是生物身上记这一轮检定的内部变数。深水里算游泳不算攀爬。只在走网格本来标为可攀的陡面生效，标了 DC 的地方不会因此变成能爬。尚未还原：抓住坠落的同伴；（需求 193）触发器上的 OW_CLIMB_DC 大于 0 时，那块范围里任何实心地面（不只陡坡）都能用攀爬技能爬，只对触发器有效，整个区域的值不算 |
| `OW_REACH` | 生物：近战触及（尺），大于 5 的部分加在近战距离上。种族用 ForkPnpReach。PnP |
| `OW_SEE_ETHEREAL` | 生物：非 0＝看得见虚体生物。种族用 ForkPnpSeeEthereal。PnP |
| `OW_NO_BREATH` | 生物：非 0＝不呼吸：不怕稀薄空气、呛咳、溺水。种族用 ForkPnpNoBreath；亡灵、构装、元素（含 ForkRaceKin 指向它们的）本来就不呼吸。PnP；没有空气的区域里不窒息 |
| `OW_COLD_PROT` `OW_HEAT_PROT` | 生物：天生的防寒、防热等级；`OW_COLD`、`OW_HEAT` 不超过这个等级时不检定、不受伤。种族用 ForkPnpColdProt、ForkPnpHeatProt。PnP |
| `OW_TYPE` | 生物（字符串）：生物类型，Humanoid、Aberration、Animal、Construct、Dragon、Elemental、Fey、Giant、MagicalBeast、MonstrousHumanoid、Ooze、Outsider、Plant、Undead、Vermin 之一。种族用 ForkPnpType；都没写就照种族行（或 ForkRaceKin）推。PnP |
| `OW_CREATURE_TYPE` | 生物：非 0＝它的生物类型改成这个 `racialtypes` 行（16 元素、24 亡灵…；不能是 0）。职业／专长给的用 `fork_creaturetype`。两种规则都认 |
| `OW_PACT` `OW_PACT_` | 引擎自己用：`fork_race_pact` 的惩罚记成标签 `OW_PACT_<行>` 的超自然临时效果（到期自动收回，脚本可按标签移除来提前解除）；生物区域变量 `OW_PACT`＝受过罚的记号。PnP |
| `OW_NONDETECT` `OW_NONDETECT_SELF` | 生物、物品、门或置放物（物品见接口 309、门与置放物见接口 325，两套规则；对它施放的预言系法术与 OW_CanDivine 认）：身上防侦测的施法者等级；`OW_NONDETECT_SELF` 非 0＝自己施的（难度 15＋等级，否则 11＋等级）。专长给的用 `fork_nondetect`。PnP |
| `OW_CAST_DC` | 区域、触发器、圈或区域效果物件上的整数（需求 432 补，只 PnP，`ForkPreCast`）：站在里面施任何法术，要先过专注检定，DC＝这个数＋法术环，失败损失法术（PHB p.70 暴雨风：5，剧烈动作：10；复仇风暴的云：5）。多处取最高；0＝没有。复仇风暴的云：造好后在区域效果物件上设 OW_CAST_DC（再配 OW_WIND_ZONE＝-1 挡远程） |
| `OW_DIVWARD` | 任何物件（需求 432，只 PnP，`ForkDivinationWard`；SetDivinationWard 写）：浮点数，防占卜到哪个游戏时间为止，−1＝一直有；不要自己写，用函数。区域上有它，站在里面的东西都算被防 |
| `OW_RACE_OVERLAY` | 生物：盖在身上的种族，值＝`racialtypes` 行号＋1，0＝没有；由 `OpenWinter.RaceOverlay` 写，脚本只读。盖上时：本族的种族专长拿掉、换上那一行的；那一行的属性调整加在本族的上面；天赋职业、亲族（`IsRace`、针对种族的效果）两边都算；每级额外技能点改照那一行；那一行的自动语言加进会的语言（原本会的不拿掉，例：龙语）；亚种保留本族的、再加那一行的（例：龙血）；种族领域（`fork_race_domain`）两边都认，选的领域合本族或那一行任一边即可；其余种族特性栏一律改读那一行，那一行没写就等于没有：没有头、天生武器（`fork_natural` 的 Race 列）、稳固（`fork_stable` 的 Race 列）、黑暗视觉、昏暗视觉、盲视、带光倍数、闭气、离水窒息、水分依赖、渴、寒热豁免、高原适应、遗言、看见以太、种族法术与豁免（fork_magic）、种族本职技能、矮人穿甲不减速、每日次数。照本族不变（《龙族种族》p.10）：体型与触及、正常专长节奏、外观、行走／游泳／攀爬速度、类型、种族生命骰与等级调整。进存档，换模组也带着。种族外皮脚本自己用 `CreatureInfo` 的 RaceOverlay 判断该给哪一族的效果。PnP |
| `OW_TEMPLATES` | 生物（字符串）：身上的引擎模板，Label 以 `;` 隔开（需求 332）；由 `OpenWinter.ApplyTemplate`／`RemoveTemplate` 写，脚本只读（`OW_GetTemplates`）。进存档 |
| `OW_TEMPLATE_` | 效果标签前缀：`OW_TEMPLATE_`＋模板 Label 大写＝模板给的效果（超自然、永久）；引擎每 3 秒补回少掉的（死亡复活、驱散后），模板拿掉时一起拿掉 |
| `OW_TEMPLATE_FEATS_` | 生物（字符串）：`OW_TEMPLATE_FEATS_`＋Label 大写＝这个模板给的、生物原本没有的专长（`;`），拿掉模板时只拿这些 |
| `OW_TEMPLATE_LAX_` | 生物（整数）：`OW_TEMPLATE_LAX_`＋Label 大写＝这个模板的 `LAIf` 套上时算出的等级调整加数；取消模板时清掉（需求 622） |
| `OW_TEMPLATE_TYPE_WAS` | 生物：模板改类型前的 `OW_CREATURE_TYPE`＋1，所有改类型的模板拿掉后还原 |
| `OW_ON_TEMPLATE` | **事件**（不是变量，需求 338）：生物套上或拿掉引擎模板时，`OW_ON_TEMPLATE_BEFORE`（`SkipEvent` 就不改）与 `OW_ON_TEMPLATE_AFTER`；OBJECT_SELF＝生物，TEMPLATE＝Label，ADDED＝1 套上／0 拿掉。旧存档 PRC 模板搬家时也发（BEFORE 拦不住）。外观脚本不必订阅事件：模板改完后（套上、拿掉、旧存档 PRC 模板搬家）引擎会以该生物为 OBJECT_SELF 直接执行模块脚本 race_skin，没有这支就略过（需求 357），脚本要能重复执行无害 |
| `OW_ON_FORM` | **事件**（不是变量，需求 363）：生物换形态时，`OW_ON_FORM_BEFORE`（`SkipEvent` 就不换）与 `OW_ON_FORM_AFTER`；OBJECT_SELF＝生物，FORM＝新形态 Label（变回原样为空），FROM＝原来的。外观脚本照旧用 race_skin，不必订阅 |
| `OW_FORM` | 生物（字符串）：现在所处的形态 Label（需求 363），由 `OpenWinter.ShiftForm` 写，脚本只读（`OW_GetForm`）。进存档，keep 形态读档后仍在 |
| `OW_FORM_SPECIALS` | 生物（字符串）：现形态 fork_form 的 Specials 格原文，变形态时写、离开时清，脚本自己解读（需求 363） |
| `OW_FORM_CAST` | 生物（字符串）：现形态的 Cast 格原文，如 OW_NO_VERBAL;OW_NO_SOMATIC，给施法限制用（需求 363；施法判断由 J4 做） |
| `OW_FORM_GEAR` | 生物（字符串）：现形态的 Gear 格原文，脚本自己解读（需求 363） |
| `OW_FORM_CONTROL` | 生物（字符串）：现形态的 Control 格原文，谁操控这个形态，脚本自己解读（需求 363） |
| `OW_FORM_ADDED` | 生物（整数）：poly 形态的 Str Dex Con 欄不是 0 时设 1，表示 `OW_FORM_ADD`、`OW_FORM_STR`、`OW_FORM_DEX`、`OW_FORM_CON` 是这个形态写的，离开形态时一起清（需求 363） |
| `OW_FORM_SPECIAL_TEXTS` | 生物（字符串）：形态的 Specials 欄里值不是整数的项（`OW_RAKE=1d8`）设成的生物字符串名，`;` 隔开，离开形态时按这个清（需求 365，ForkForms） |
| `OW_FORM_RUINED` | 生物整数：形态变大时被毁的装备件数（`fork_form` Gear 含 ruin_if_bigger，子规则 FormGearRuin；离开形态清掉，需求 365） |
| `OW_SWARM` | 生物整数（只 PnP，需求 612）：现形态 `fork_form` 的 Type 是 swarm 时为 1（同时免疫重击与偷袭），离开形态时清掉 |
| `OW_FORM_ACTION` | 生物（字符串，需求 612）：现形态 `fork_form` 的 Action 格原文（`swift`、`standard`），变形时写、离开时清，脚本自己读 |
| `OW_ASTRAL_TRAVELER` | 生物整数（只 PnP，需求 597 第 13 项）：1＝显出星界旅者异能，可以被星界旅团的领队带上（`OW_AstralBegin` 找手牵手的成员时看这个）；脚本自己设与清 |
| `OW_ASTRAL_SPEED` `OW_ASTRAL_CORD` | 生物整数（需求 597 第 13 项）：星界旅程中的成员，别人看见的速度（尺，30，增幅薄膜 40）与银线还连着（1）；旅程结束引擎清掉，斩断银线由脚本做 |
| `OW_ASTRAL_DC` `OW_ASTRAL_MILES` `OW_ASTRAL_RESULT` | 领队：整数 `OW_ASTRAL_DC`＝知识（位面）检定的 DC（预设 20）；旅程到达时引擎写整数 `OW_ASTRAL_MILES`（离目的地 10–1000 里，1d%×10）；结束时写字符串 `OW_ASTRAL_RESULT`（arrived、stranded 或 `OW_AstralEnd` 给的文字） |
| `OW_SHADOW_TIRED` | 生物整数（需求 597 第 13 项）：最近一次 `OW_ShadowWalkLand` 找不到可走地面时设 1（全员疲乏），否则 0；脚本读 |
| `OW_GROUND_UNTIL` `OW_GROUND_SET` | 生物整数（需求 563 第 11 项，引擎写，脚本别动）：`OW_ForceGround` 压制到哪一秒（游戏时间）；压制自己设了 `OW_NO_FLY` 时为 1（到时只收自己设的）。脚本用 `OW_GroundHeld` 问 |
| `OW_OOT_UNTIL` `OW_OOT_PREV` `OW_WEIGHT_LB` | 物件整数（需求 577 第 2 项）：`OW_OOT_UNTIL`＝回来的那一秒、`OW_OOT_PREV`＝离开前的平面层（引擎写，脚本别动）；`OW_WEIGHT_LB`＝放置物的重量（磅，脚本设，`OW_OutOfTime` 的重量检查用） |
| `OW_WILD_ZONE` | 区域效果整数（需求 565 第 3 项）：非 0＝狂乱魔法区，站在里面的生物施法照狂乱魔法特性（`ForkPlaneMagic`）；由脚本设，见版本表 480 |
| `OW_INC_SHARE_OFF` | 生物整数（A12 12-07）：1＝共享灵魂融合关着（主人的融合不给魔宠／动物伙伴）；没设＝开 |
| `OW_INC_SM` | 生物整数前缀（A12 12-07，引擎写，脚本别动），后接专长号：塑造灵魂融合（fork_inc_feat Kind SHAPE）选定的融合，值＝fork_meld 行号＋1，选了就不改 |
| `OW_INC_XP` | 生物整数前缀（A12 12-07，引擎写，脚本别动），后接 fork_meld 行号：扩展灵魂融合容量这次塑魂放在该融合上，下次塑魂重写 |
| `OW_INC_UNTIL` `OW_INC_PREV` | 生物整数（需求 626，引擎写，脚本别动）：`OW_IncorporealFor` 的结束秒数、以及之前 `OW_INCORPOREAL` 的值＋2（到时还原） |
| `OW_SAVE_KIND` | 效果标签前缀（需求 596，`OW_EffectSaveVersus`）：标签 `OW_SAVE_KIND|` 加以 ";" 隔开的法术种类；这个效果的加值只算在对这些种类的法术的豁免上 |
| `OW_MARCH_CHECKS` | 玩家生物整数（引擎写，G1 强行军）：已做过的强行军体质检定次数（走满 8 小时后每多走一小时一次，DC 10 起每次加 1，失败受 1d6 非致命伤害）；休息清掉走路秒数后重算 |
| `OW_WALKED_SECONDS` `OW_UNTIL_REST_WALKED` | 玩家生物整数（需求 629，引擎写）：自上次休息起在陆地上走的游戏秒数；后者是休息时被清掉的标记（清掉就把前者归零） |
| `OW_VOLUME_CUFT` | 物件整数（需求 564 第 13 项）：这个物件的体积（立方尺），盖过 `fork_volume` 表；`OW_ObjectVolume` 读 |
| `OW_ON_ASTRAL_END` | 模块（字符串）：星界旅程结束时跑的脚本名，以领队为 OBJECT_SELF，结果在领队的 `OW_ASTRAL_RESULT`（需求 597 第 13 项） |
| `OW_FORM_DROPPED` | 生物整数：形态的 Gear 含 drop_worn 时，掉到地上的装备件数（蛇、鸟等没有身体可穿；470④；离开形态清掉） |
| `OW_FORM_SPECIAL_INTS` | 生物（字符串）：形态的 Specials 欄（`NAME=值;NAME2=值`，只写名字＝1）设成的生物整数名，`;` 隔开，离开形态时按这个清（需求 363） |
| `OW_NEXT_ROLL_BONUS_` | 生物（整数）：名字后接种类，`GRAPPLE`（下一次擒抱检定：发起、维持、挣脱、移动）或 `SPELLRESISTANCE`（下一次突破目标法术／异能抗力的检定），值加到那一次检定上，掷完（不论成败）引擎清掉（需求 345，PnP）。技能、豁免、属性检定、任一 d20 已有 `OW_SKILL_ONCE`、`OW_AFTER_BONUS`、`OW_CHECK_ONCE`、`OW_LUCK_SPEND`，这里不重做 |
| `OW_NEXT_ROLL_VS_` | 生物（字符串）：名字后接同样的种类，`;` 隔开的生物类型名（`CreatureRules.TypeNames`，如 Outsider）或种族行；设了就只对这些对手算（对别的对手既不加也不清），例：位面灵域对外层位面生物的抗力检定 +4（需求 345） |
| `OW_FORM_` | 效果标签前缀（需求 363）：形态给的效果标签是它加 Label（大写），换形态或变回时整批拿掉；脚本可按这个标签找 |
| `OW_FORM_FEATS` | 生物（字符串）：现形态给的专长（原本就有的不算），离开时拿掉（需求 363） |
| `OW_FORM_APPEARANCE_WAS` | 生物（整数）：keep 形态换外观前的 AppearanceType＋1，变回时还原（需求 363） |
| `OW_FORM_SIZE_WAS` | 生物（整数）：keep 形态改体型前的体型＋1，变回时还原（需求 363） |
| `OW_TEMPLATE_PRC_MOVED` | 生物：1＝已检查过 PRC8 的旧模板（玩家角色进入新模板的游戏时一次）：PRC 持久整数 `template_N` 有设、且 `fork_template` 的 PrcRow 指到 N 的，删掉 PRC 的标记、从 `template_LA` 扣掉 templates.2da 那一行的 LA，改套引擎的同一个模板（不问先决条件） |
| `OW_PRC_TEMPLATE` | 生物（字符串，需求 400，引擎写）：经典规则建角选的 PRC8 `templates.2da` 行号，`,` 隔开（`1,4`）；进游戏后 PRC 的 OnEnter 跑完（局部整数 `ONENTER` 没了）、模块有脚本 `ow_prc_templ` 时，引擎以该玩家为 OBJECT_SELF 执行它（脚本对每个行号 `ApplyTemplateToObject(行, OBJECT_SELF)`，源码 `tools/nwscript/ow_prc_templ.nss`），之后清掉本变量。模块没有 `ow_prc_templ` 就不跑、变量留着。只经典规则；PnP 一律只用 `fork_template`，两套互不相见 |
| `ow_prc_templ` | **模块脚本**（需求 400）：见上条 `OW_PRC_TEMPLATE`；要编译进模块（用 PRC8 的 include），没有它经典建角选的 PRC 模版不会套上 |
| `ow_prc_ttest` | **模块脚本**（需求 400）：经典规则建角「模版」步骤判断每个 PRC 模版能不能选。引擎对请求 `chargen-prc-templates` 建一个临时生物（已选的种族、阵营、职业），逐行写好下面三个局部变量里的行号后以它为 OBJECT_SELF 执行本脚本；脚本跑 `ApplyTemplateToObject(行, OBJECT_SELF, FALSE)`（只跑 PRC 的 TestScript，不套用）并把结果写回。每次请求用完即毁掉临时生物（不存档、不触发事件、不进区域）；按种族、阵营、职业缓存。模块没有此脚本，则每项都当可选（canTake 真、reason 空）。源码 `tools/nwscript/ow_prc_ttest.nss`；回给客户端的字段见 `docs/notify/progression.md` |
| `OW_PRC_TROW` | 临时生物（整数，需求 400，引擎写）：要判断的 `templates.2da` 行号，给 `ow_prc_ttest` 读 |
| `OW_PRC_TOK` | 临时生物（整数，需求 400，`ow_prc_ttest` 写）：1＝能选，0＝不能选；没写或脚本出错当能选 |
| `OW_PRC_TWHY` | 临时生物（字符串，需求 400，脚本选填）：不能选的原因，原样给客户端的 reason；不写就是原因未知（空） |
| `OW_TEMPLATE_LA_SENT` | 生物：引擎加进 PRC `template_LA` 的等级调整（玩家角色存在角色数据库 sqlocalsplayer_table，其他生物是局部整数 `template_LA`），PRC 自己的模板照算 |
| `OW_SIZE_LARGER` `OW_SIZE_SMALLER` | 效果标签：`OpenWinter.SizeChange` 放的两个属性效果。脚本可用标签查或移除（移掉一个另一个跟着走，体型还原），不要自己造同标签的效果 |
| `OW_OVERLAY_FEAT_DEBT` `OW_OVERLAY_SKILL_DEBT` | 生物：盖上种族时本族多给、还没退的专长数（首级额外专长）与技能点数（每级额外技能点，先扣未用的点，扣不完的记在这里）。退哪个专长、哪些技能由脚本让玩家选（`NWNX_Creature` 的移除专长、设技能等级），退完脚本把数减掉。换模组也带着 |
| `OW_DRAGON_ASPECT` | 生物整数（需求 425，只 PnP；脚本只读）：龙裔重生仪式时选定的龙之相，值＝龙之相表的行号＋1，0＝没有（没做过仪式）。选定后不能改；选定时授予那一行的 Feat（心、智、翼）。龙之相的效果（吐息、感知、飞行俯冲）不在引擎，由模组的专长脚本按这个值或那些专长做。仪式做完时一并盖上种族覆盖、清年龄加减值、年龄从头算（行为修正：原来把年龄规则也归 0，等于之后永远不老化；《龙之族裔》p.10：重生后以成年出现、失去年龄带来的加值减值，活满 200 年进中年，表 1-1 为 200／300／400）：年龄规则保留，年龄设为成年年龄（`fork_age` 里盖上去的那行有就用那行的 Adult，没有就用原种族的），之后按盖上去的种族那行（`fork_age` 的 Race 填 293–298 这样的覆盖行：Adult 0、Middle 200、Old 300、Venerable 400、MaxDice 2d100）老化，没有那行就照原种族的表。进存档，换模组也带着 |
| `OW_MATERIAL` | 物品（字符串）：材质名，给 `fork_race_skill` 的 Material 比对。没设就看物品的材质属性（85，`iprp_matcost` 的 Label），再没有看 `baseitems` 的 ForkMaterial 栏 |
| `OW_WATERBREATH` | 能在水下呼吸。专长 4793、身上有水下呼吸类法术的效果也算（见 `fork_waterbreath`）；不再能呼吸时憋气从头算 |
| `OW_DARKVISION` `OW_BLINDSENSE` | 自身的黑暗视觉、盲感（尺）。盲感也认效果标签 `OW_BLINDSENSE_<尺>`，效果没了就收回 |
| `OW_DIM_SIGHT_PCT` | 模块：昏暗光下的视距（PnP）。户外夜晚（照时钟，或区域设成永远夜晚）看得见、察觉得到的距离＝平常视距×这个百分比（不填＝25）×昏暗视觉倍数（`CreatureInfo` 的 LowLight：2，更好的 4），不超过平常视距；自己带光（`VFX_DUR_LIGHT_*`）至少 40 尺×种族 ForkTorchLight×昏暗视觉倍数；黑暗视觉看到它的距离；带光的目标照平常视距看见。室内照原本光照、经典规则不缩 |
| `OW_LOWLIGHT` `OW_AUTOSEARCH` `OW_BLINDSIGHT` | 生物：效果形式的感官，区域变数非 0，或身上有效果的标签等于这个名字（盲视带尺数：标签 `OW_BLINDSIGHT_60` 或变数填尺数），效果到期、被解除就收回。`OW_LOWLIGHT` 昏暗视觉；`OW_AUTOSEARCH` 不开侦测模式也当成主动搜索（陷阱、躲藏者）；`OW_BLINDSIGHT` 该距离内无视隐蔽与隐形、不用检定就发现。PnP |
| `OW_LANGS` | 非玩家生物会说的语言：字串 `"0;18"`（`fork_language` 行号，可超过 30）或整数位元（只代表 0–30），模组作者指定；没设就看 `fork_creature_lang`，再看种族 ForkLangAuto，再不然智力 3 以上会通用语、1–2 没有语言。PnP |
| `OW_LANG_ALL` `OW_LANG_HEAR` | 生物：区域变数非 0 或效果标签同名。`OW_LANG_ALL` 巧言术（听懂、会说所有口语）；`OW_LANG_HEAR` 通晓语言（听懂读懂所有语言、不会说）。效果到期就收回。PnP |
| `OW_LOOK_SCALE` | 生物（浮点）：模型缩放倍数，送给客户端画（>0 才算，没设＝1）。建角时照 `fork_race_heads` 的 Scale 写上；脚本可自己设，下次送外观时生效。只是外观，不改体型与触及 |
| `OW_TELEPATHY` | 生物：心灵感应的尺数（变数或效果标签 `OW_TELEPATHY_100`），范围内与任何有语言的生物互通，说话不过滤。PnP |
| `OW_SPEAK_LANG` | 生物或物件：现在说哪种语言，`fork_language` 行号＋1（0＝平常的）。生物要会说才算；物件（告示、喇叭）没设就说通用语。PnP |
| `OW_SPELLHIT_ID` `OW_SPELLHIT_CL` `OW_SPELLHIT_BY` | 模块脚本 `ow_spellhit`（编号 404，PnP 才调；没有这个脚本就不调；经典规则不调）：法术对生物生效后，以目标为 OBJECT_SELF 运行它。目标身上的局部变量：`OW_SPELLHIT_ID`（整数，法术行号）、`OW_SPELLHIT_CL`（整数，施法者等级）、`OW_SPELLHIT_BY`（物件，施法者；自己对自己施放时就是目标本身）。「生效」＝这次施放的法术第一次对该生物施加效果（含视觉效果），且这次施放对它的 ResistSpell／SpellResistanceCheck／SpellImmunityCheck 没有判为抵抗或免疫；每次施放对每个目标只调一次（双生法术各算一次）。脚本跑在法术脚本结束之后的下一帧，三个变量留在目标身上直到下次调用时改写。用法：任务术之类要被破除魔法、移除诅咒解除的效果，在 ow_spellhit 里按法术行号判断 |
| `OW_WRITTEN_LANG` `OW_WRITTEN_GIST` | 放置物或物品：`OW_WRITTEN_LANG`（整数）＝描述是用哪种语言写的，`fork_language` 行号＋1，读不懂的人检视时看不到原文；`OW_WRITTEN_GIST`（字串，选填）＝只看出大意的人读到的话。PnP（需求 348） |
| `OW_STORE_KEEPER` | 商店（物件）：店主生物。`OpenStore` 由生物的脚本叫时自动写上，模组也可以自己设；同乡价用（需求 349） |
| `OW_GLIB` | 生物：流利（区域变数或效果标签 `OW_GLIB_<施法者等级>`），侦测谎言的法术要过施法者等级检定 DC 15＋这个等级 |
| `OW_SUBTYPE` | 生物：自己的亚种，字串 `"Fire"` 或 `"Fire;Cold"`（`OpenWinter.HasSubtype` 认） |
| `OW_NO_HEAD` | 生物：1＝没有头（斩首无效），−1＝不管种类一律有头 |
| `OW_BAB_FLOOR` | 基本攻击加值至少这么多 |
| `OW_FORM_ADD` `OW_FORM_STR` `OW_FORM_DEX` `OW_FORM_CON` | 变形在自身属性上加值 |
| `OW_MIGHTY` | 额外骰数，用掉即清 |
| `OW_BREATH_TYPE` | 生物，整数（需求 426，PnP）：下一次喷吐用的伤害种类（DAMAGE_TYPE 位：16 强酸、32 寒冷、128 电击、256 火焰），必须在 fork_breath 该列的 DamageTypes 里，不在或没设就用第一个。脚本、选单设；调用 OW_Breath 时给了种类参数就以参数为准 |
| `OW_GRAB` | 1＝天生武器命中后自动擒抱较小的生物（PnP 且有擒抱资料时走新的擒抱：免接触、免借机，照 `fork_grab` 的缺省值） |
| `OW_BREATH_DC` | 生物，整数：大于 0 就当作龙的吐息 DC（碾压、扫尾的 DC 取 Breath 时用它；没有就是 10＋龙族生命骰一半＋体质调整值，需求 403） |
| `OW_GRAB_OFF` | 1＝这个生物命中后不自动抓（玩家或脚本关掉精通擒拿） |
| `OW_GRAB_HOLD` | 1＝`fork_grab` 里 HoldOnly 为 2 的列改用「只用命中的肢体抓」（检定 −20、自己不算被擒抱）；没设就照一般擒抱 |
| `OW_CONSTRICT` | 生物字符串：缠勒伤害骰（如 `1d8`、`2d6`，同 fork_grab 的 Constrict）。只给本来就会擒拿的生物（OW_GRAB＝1 或有 fork_grab 列），盖过列上的缠勒；擒抱成功当下与之后每次擒抱伤害成功都加这份钝击伤害（至少 1）。写法不对当没设；已经抓住的那次擒抱照开始时的值。只在 PnP 擒抱 |
| `OW_CONSTRICT_STR` | 生物整数：OW_CONSTRICT 加几个「半份」力量调整（同 ConstrictStr：2＝1 倍、3＝1.5 倍；没设＝不加）。没设 OW_CONSTRICT 时不看 |
| `OW_SCORPION_GRASP` | 1＝蝎之擒开着（专长 5178 的按钮开关；`fork_grab` 那一列用 Local 认它）。徒手／轻武器／单手武器造成伤害就免费擒抱，单手武器抓人时掉下 |
| `OW_SET_CHARGE` | 1＝生物在打架时也把武器立着对抗冲锋（AI、脚本用）。没设时只有「站着没在攻击」的生物算准备好；PnP、手上武器 `fork_weaponuse` SetAgainstCharge 为 1 才有作用。冲锋者进到它的触及时它先打一下，命中伤害两倍。C# `CombatSystem.SetWeapon`、`MeetCharge` |
| `OW_FORCE_HOLDER` `OW_FORCE_BONUS` `OW_FORCE_PIN` | 力场擒抱（编号 316），记在被擒住的生物身上：施力者（物件）、擒抱加值（整数）、压制剩下的秒数（浮点，没压制就没有）。引擎设、引擎清、随存档；脚本只读，要改用 OW_ForceGrapple／OW_ForceRelease |
| `OW_GRAPPLE_BONUS` `OW_GRAPPLE_ESCAPE` `OW_GRAPPLE_RESIST` | 脚本加的擒抱加值：全部擒抱检定／只加挣脱／只加抵抗别人的检定。脚本自己设、自己清（法术效果、架势、专注状态这类表里写不出的条件用这个） |
| `OW_ONHIT_SCRIPT` | **物品**字符串（武器、弹药；徒手时看手套）：用它打出伤害（大于 0）时跑这个脚本。OBJECT_SELF＝攻击者，`GetSpellTargetObject()`＝目标，`GetSpellCastItem()`＝这件物品。两种规则都有。放在**生物**身上时（可用 ; 分隔几个脚本）：这个生物不管用什么打出伤害都跑，`GetSpellCastItem()`＝武器，徒手为 OBJECT_INVALID；给“下一次武器命中”的异能与法术用 |
| `OW_ONHIT_ONCE` | 生物整数：1＝生物身上的 OW_ONHIT_SCRIPT 只跑在下一次打出伤害的攻击上，跑完两个变量一起清掉 |
| `OW_NEXT_HIT_SCRIPT` | 生物字符串（需求 734-7，两种规则）：下一次种类符合且打出伤害（大于 0）的攻击跑这些脚本（`;` 分隔），跑完与 `OW_NEXT_HIT_KIND` 一起清掉；没打中或打别的种类不消耗。脚本环境同生物身上的 `OW_ONHIT_SCRIPT` |
| `OW_NEXT_HIT_KIND` | 生物字符串：`bite`（啮咬）、`claw`、`natural`（任何天生武器）、`unarmed`（徒手，需求 765）、`any` 或空（任何攻击）；生物武器的 `OW_NATURAL_KIND` 优先。后面接 `;spend`（如 `unarmed;spend`）＝符合种类的那一击没打中或没造成伤害也用掉，脚本只在打出伤害时跑 |
| `OW_HOLD_TOUCH` | 生物整数（需求 735-3，只 PnP）：大于 0 时下一个射程“接触”的法术／异能不当场放出，由自己握着（用掉后清掉）。把有害的接触法术直接放在自己身上也一样。握着的在下一次徒手、天生武器或带 `OW_ALSO_NATURAL` 的武器近战命中时放出；`OW_HeldCharge`／`OW_HeldChargeEnd` 照用（标签 `channel`） |
| `OW_EXTRA_NATURAL` | 生物字符串（需求 735-4，只 PnP）：不占生物武器格的天生攻击，每项 `基本物品,次数,NdM[,secondary][,full][,伤害类型]`（后三个顺序不拘：次要攻击、全额力量、整份伤害算该能量，如 `cold` 或 DAMAGE_TYPE_* 数值），`;` 分隔，例：两爪各 1d4＝`69,2,1d4`。三格都占满时也照打；清掉字符串＝收回 |
| `OW_UNTIL_ENCOUNTER_END` | 效果标签（需求 740-3，只 PnP 用得到）：带它的效果在持有者离开战斗（自己没有目标、也没人以它为目标）两轮后移除；凶暴的反胃＝`OW_EffectSickened` 打这个标签、永久施加 |
| `OW_COUNTERATTACK` | 生物整数（需求 740-8，只 PnP）：大于 0 时，被近战攻击（命中与否）且威胁到对方，立刻免费反打一下，减 1。借机攻击引发的不算 |
| `OW_ENCOUNTER_QUIET` | 引擎记账：脱离战斗的轮数 |
| `OW_NONLETHAL_WEAPON` | 整数（编号 237，弱化打击）：武器物品设 1＝这把制式武器打出的伤害全部变成非致命伤害，不扣生命值（同仁慈武器的做法）；生物设 1＝它的徒手与天生武器攻击变成非致命。制式武器只看物品身上的，不看持有者的。C# `CombatSystem.NonlethalWeapon(攻击)` |
| `OW_RIPOSTE` | 生物整数（编号 238，完美还击）：1＝有人近战攻击它而落空时，它马上对攻击者做一次借机攻击；每轮（6 秒）最多一次，只在真的打出借机攻击时才算用掉。要它威胁得到攻击者（在战斗中、手上近战武器、看得见、够得到），也占它这轮的借机攻击次数。远程、接触攻击、打自己的不算 |
| `OW_LIVING_ARROW` | 生物整数（编号 243，活化箭矢）：1＝它每轮（6 秒）第一发远程攻击无视掩护与隐蔽（不加掩护 AC，隐蔽失手率当 0），同一轮之后的照常。C# `AttackContext.LivingArrow` 标出这一发 |
| `OW_SHIELD_TAKEN` | **效果标签**（`TagEffect`）：伤害护盾（`EffectDamageShield`）带这个标签时，不按固定值＋骰子，而是把这一击打出的伤害还给攻击者，最多 nDamageAmount（0＝不封顶），类型照 nDamageType（伤痛反馈）。没有标签的伤害护盾：近战打中时攻击者受 nDamageAmount＋nRandomAmount（DAMAGE_BONUS_*）的该类型伤害。只算近战；两种规则都有 |
| `OW_SHIELD` | **效果标签**：伤害护盾（`EffectDamageShield`）的标签写成 OW_SHIELD 或 OW_SHIELD_TAKEN 后面接限定，用分号隔开（需求 456 第 22 项）：BARE＝只有徒手或天生武器打来的才还伤；REFLEX=难度＝攻击者反射豁免过了只受一半；REFLEXNONE=难度＝过了就不受伤。例（燃烧之肤）：OW_SHIELD;BARE;REFLEX=15。没限定的 OW_SHIELD 就是普通伤害护盾 |
| `OW_POISON_REDUCE` | 毒素造成的每次伤害减这么多（最少 0）：毒的属性伤害（初次、二次）与毒的脚本（poison.2da Script_1、Script_2）对中毒者造成的生命伤害各自减。与 `fork_poison` 相加。两种规则都有 |
| `OW_AC_INSIGHT` | **效果标签**（`TagEffect` 包 `EffectACIncrease`）：洞察加值的 AC（预知防御）。几个这种效果只算最高的；失去敏捷加值时（措手不及、无助等）不算；接触攻击也算。只在攻击结算里算，角色卡上的 AC 不显示。两种规则都有。只对陷阱的 AC 用原版的 `VersusTrapEffect` 包起来 |
| `OW_NO_FLANK` | 1＝不会被夹击：没有夹击加值，也不能因夹击而偷袭（全域视觉）。脚本自己设、自己清。两种规则都有 |
| `OW_UNCANNY` | 1＝暂时有直觉闪避，2＝暂时有精通直觉闪避（危险感知增幅）。脚本自己设、自己清；精通直觉闪避对盗贼等级的比较照职业等级算 |
| `OW_FLANK_SPOT` | **地点**变量：身边一格当成自己站的格子来算夹击（精通夹击指定的方格）。只在 PnP；要在同一区域、离本人 2.5 米内、在本人对目标的触及内才算，否则当没设。PnP 的夹击照位置算：近战攻击者的对面有另一个威胁目标的生物才算夹击，远程不吃夹击。有指定方格时双方都有两个位置：攻击者的实际位置或指定方格，任一个对着别人的实际位置或指定方格就算；自己的指定方格不算自己的同伴（只有自己一人时设了也没用）。经典照原版（看目标在打谁） |
| `OW_FEINT_BONUS` | 整数：佯攻时加在自己唬骗上的加值（可负）。PnP 佯攻＝唬骗对抗目标的察言观色＋基本攻击加值；对非人形 −4、动物智力（1–2）−8，无智力（智力 0、构装、蠕虫、软泥、或 `OW_MINDLESS`）不能佯攻；成功写 `OW_FEINT_BY` |
| `OW_FEINT_TAKE10` | 整数：1＝佯攻固定取 10 |
| `OW_FEINT_COST` | 整数：佯攻花的动作（`TurnEconomy`：1 标准、2 移动、3 迅捷、5 自由），盖过默认（标准；有 fork_maneuver 的 ImprovedFeint 专长为移动） |
| `OW_SENSE_MOTIVE` | 整数：察言观色加减值。被佯攻者掷 d20＋基本攻击加值＋察言观色＋这个值。察言观色＝skills.2da 标签 `SenseMotive` 那列的技能级数（含感知、技能效果；桌面规则，编号 206）；模块没有那列：感知调整值＋模块整数 `OW_SENSE_MOTIVE_SKILL` 指的列的级数（有设才算） |
| `OW_VS` | 效果标签前缀：技能加减效果的标签写成 OW_VS:用途（多个用逗号隔开，不分大小写）时，平常的技能级数不算它，只有带同一用途的检定才算（见下「技能检定的用途」） |
| `OW_STANDUP_COST` | 生物整数：PnP 下倒地后起身花的动作，用 TurnEconomy 的编号（0 或没设＝移动动作，5＝自由动作，3＝迅捷） |
| `OW_STANDUP_NO_AOO` | 生物整数：1＝PnP 下起身不引发借机攻击（速起之类） |
| `OW_PRONE_NO_PENALTY` | 生物整数：1＝PnP 下倒地不受罚：自己的近战攻击不 −4，近战打它的也不 +4（远程打它的 −4 照算） |
| `OW_POSTURE` | 生物整数（需求 544）：0 站、1 跪、2 坐（倒地是击倒效果，不用它）。PnP 下跪或坐：自己近战攻击 −2，近战打它的 +2、远程打它的 −2（PHB p.311）；`OW_PRONE_NO_PENALTY`＝1 或 fork_proneclass 的 NoPenalty 一并免除（轻灵战斗）。C#：`ForkProne.Crouched`／`DefenderBonus` |
| `OW_BALANCE_DC` | 触发器或区域整数（需求 543）：窄面（横梁、绳索）的平衡 DC。PnP 下生物在上面移动，每 6 秒做一次平衡检定（skills.2da 标签 Balance，没有就 Tumble）：快于半速 −5、`OW_BALANCE_TUMBLE`＝1 的全速翻滚 −10（`OW_BALANCE_QUICK`＝1 快速杂技免这两项）；差 4 以内停下，差 5 以上摔倒（倒地一轮），`OW_BALANCE_DROP`（尺）有值就走 `ForkFall`。平衡或攀爬中受伤立刻重检，失败就摔。`OW_BALANCE_STEADY`（整数，稳固姿态，填职业等级）：重检加这个数、平衡和攀爬中不丢敏捷加值。`OW_BALANCE_QUICK` 也免攀爬加速的 −5。C#：`ForkBalance` |
| `OW_BALANCE_DROP`、`OW_BALANCE_TUMBLE`、`OW_BALANCE_QUICK`、`OW_BALANCE_STEADY` | 需求 543：平衡检定的修正，见 `OW_BALANCE_DC` 一条 |
| `OW_BALANCE_ROUND`、`OW_BALANCE_OK` | 需求 543：引擎自己写，记最近一次平衡检定的轮数与是否通过；脚本只读 |
| `OW_NATURAL_STEP` | 生物整数（需求 571-2）：强化天生攻击额外多升的级数，加在 fork_naturalup 的 Steps 上 |
| `OW_ONATTACK_CRIT`、`OW_ONATTACK_SLOT` | 生物整数（需求 557-1）：跑 When 8 的脚本时，这一击是不是重击、打中的是哪件武器（1 主手、2 副手、3 起天生武器） |
| `OW_ARMS` | 生物整数（需求 553，螳螂人四臂，CPsi p.149）：4 以上＝四臂，1～3＝照常两只手；没设就看种族 `racialtypes.2da` 的 `ForkArms` 栏（4＝四臂，空＝2）。四臂多两个武器栏：槽 20 `RightHand2`（0x100000）、21 `LeftHand2`（0x200000），只放武器；双手武器占一整对手（放右手 2，左手 2 腾空）。存档格式不变（`Equip_ItemList` 的 StructType 就是槽位元，旧存档照读；新存档里这两格的角色在旧版本上读不到那两件武器）。每件额外武器一轮打一次，当副手攻击；没有专长附送。库存视图 JSON 有布尔 `fourArms`；外观里的装备清单本来就含所有槽，槽 20、21 的武器 `Slot`＝0x100000／0x200000。C#：`ForkArms`（`Count`、`Four`、`Held`）、`CreatureCombatRules.Extras`。 |
| `OW_MULTIWEAPON` | 生物整数：非 0＝有多武器战斗（MM p.304）：三件以上武器时每一击都 −2（否则主手 −6、副手 −10 照双武器算）；也认 feat.2da `LABEL` 为 `ZH_MultiweaponFighting` 的专长 |
| `OW_MAGIC_WEAPON` | 物品整数（需求 563 第 6 条，召唤武器等）：非 0＝这把武器对伤害减免算魔法武器（不用有强化）。只 PnP。C#：`ForkWeaponMarks.Magic` |
| `OW_PSIONIC_WEAPON` | 物品整数（需求 564 第 9 条）：非 0＝这把武器的打击算灵能（`10/psionic` 的减免被它克服；`ReductionBypass` 的特征名 `psionic`，`OW_COUNTS_AS` 字串也认）。只 PnP |
| `OW_EXTRA_NONLETHAL` | 物品字串（或生物字串，给天生武器与徒手）：如 `1d6`（需求 563 第 7 条，痛苦打击）：每次打中另加这么多非致命伤害，不被伤害减免削。只 PnP |
| `OW_VAMPIRIC` | 物品整数（需求 563 第 5 条，吸血之刃／吸血鬼之爪）：打中造成伤害时，持有者回复武器自己骰出的基础伤害（不含力量、强化、额外伤害）的这个百分比（50＝一半）；致死那击、非致命、没造成伤害都不回复。只 PnP |
| `OW_FORCE_AMMO` | 物品整数（弹药，需求 565 第 4 条，灵界截击）：非 0＝射出时伤害改成力场（DAMAGE_TYPE_MAGICAL）。只 PnP |
| `OW_DAMAGE_TYPE` | 物品整数（需求 597-19，黑石之锤）：1 钝击、2 穿刺、3 砍击＝这把武器的物理伤害只算这一种（盖过武器本来的类型与「额外伤害类型」属性）。只 PnP |
| `OW_GRAFTED` | 物品整数（需求 597-18，武器嫁接）：≠0＝这把武器长在身上：打到它（过了硬度）的伤害，持有者同数受力场伤害；它被毁时持有者体质基础值永久 −2（至少 1）。只 PnP。是否算天生武器（传接触异能）由物品自己标 `OW_NATURAL_TOUCH` |
| `OW_EXTRA_MOVE`、`OW_EXTRA_STANDARD` | 生物整数（需求 563 第 4 条）：这一轮多这么多个移动／标准动作（和 `OW_EXTRA_SWIFT` 一样，轮末清掉；用掉时 `OW_EXTRA_SWIFT_USED`＝1）。`OW_GrantSwiftStep(生物)`：本轮多一次 5 尺步伐（不引发借机攻击、不算本轮的移动） |
| `OW_EXTRA_MOVE_USED`、`OW_EXTRA_STANDARD_USED` | 生物整数：用掉了额外的移动／标准动作后为 1，轮末清掉；额外迅捷动作用掉只写 `OW_EXTRA_SWIFT_USED`，两边互不影响 |
| `OW_DRAWN_HANDS` | 生物整数（引擎写，需求 776）：本轮已经拔出武器的手（位），轮末清掉 |
| `OW_RELIC_HURT_` | 前缀，生物整数（引擎写，需求 598）：后接生物号，那个生物伤过持圣物的它（2＝用重击） |
| `OW_RELIC_ARMED` `OW_RELIC_POISON_DAY` `OW_RELIC_POISON_USED` | 物品整数（引擎写）：圣物备好了毒、今天是哪天、今天用了几次 |
| `OW_ONATTACK_KIND` | 生物字符串（需求 780）：命中类脚本里打中的是哪一类 |
| `OW_ADHESIVE` `OW_BROOD` `OW_STUCK_OWNER` | 黏着 DC、幼虫蓝图（生物）；粘住的武器原主（物品对象），需求 780 |
| `OW_NATURAL_REACH` `OW_ENGULF_PINNED` | 物品整数：这件天生武器多几尺触及；受害者整数：还被压制在吞没者体内（需求 780） |
| `OW_NATURAL_DEXATK` `OW_NATURAL_NOSTR` `OW_NATURAL_FLAT` | 物品整数（引擎按 fork_natural 写，需求 780） |
| `OW_NATWEAPON_` | 前缀，效果标签（需求 777）：后接 fork_natural 列号（可再 `_骰数`），效果在就有那件天生武器 |
| `OW_RELIC_THRALL` `OW_RELIC_DOMINATE` | 生物物件本地量：圣物现在支配着谁；支配效果的标签 |
| `OW_RETREAT_UNTIL` | 生物整数（需求 564 第 1 条）：强制退避到这个世界秒数为止；引擎写，脚本只读 |
| `OW_CRIT_DOUBLE` | 生物整数（需求 626 第 5 条，只 PnP）：位和，1＝近战武器的威胁范围加倍，2＝天生攻击与徒手的威胁范围加倍；只加倍一次，不与锐锋、精通重击叠加 |
| `OW_SWIFT_DEADLY`、`OW_DEADLY_ROUND`、`OW_DEADLY_MAIN`、`OW_DEADLY_OFF` | 生物整数（需求 617 迅捷致命，只 PnP）：≠0＝一轮里主手、副手都命中同一目标，就得一次迅捷动作的 5 尺步伐（一轮一次）。内部记号 `OW_DEADLY_ROUND`、`OW_DEADLY_MAIN`、`OW_DEADLY_OFF` 引擎自己写 |
| `OW_FLANK_EXTRA` | 生物整数（需求 617 强化夹击，只 PnP）：攻击被夹击的敌人时，夹击加值再加这么多点（设 2＝+4） |
| `OW_FLANK_ALLY_EXTRA` | 生物整数（需求 617，只 PnP）：同种族的盟友与它夹击同一目标时，盟友的夹击加值再加这么多（设 2＝+4）；按位置夹击才算，取最大 |
| `OW_CONCEAL_FAR`、`OW_CONCEAL_NEAR` | 生物整数（需求 626 第 3 条，只 PnP）：对超过 5 尺外／5 尺内的攻击者的隐蔽百分比（迷雾长袍：FAR 10＋5/点；灵魂链接后相邻也算＝再设 NEAR）。中心到中心 2.3 米为界，与其他隐蔽取大 |
| `OW_DEATH_LOWER` | 生物整数（需求 626 第 4 条，只 PnP）：死亡门槛再低这么多点（怒爪每点魂能 3）。死战不倒（0 以下仍站着打到死亡门槛）早有：`OW_FEROCITY`＝1（需求 341） |
| `OW_LIVING_ARROW` | 生物整数（需求 243，565 第 5 条改）：每轮前这么多发远程攻击无视掩蔽与隐蔽（1＝只第一发，和以前一样）。射出时发事件 `OW_ON_LIVING_ARROW`（`TARGET`），命中或落空时发 `OW_ON_LIVING_ARROW_END`（`TARGET`、`HIT`），脚本据此开箭矢视点（`OW_ViewFrom`） |
| `OW_ON_LIVING_ARROW`、`OW_ON_LIVING_ARROW_END` | NWNX 事件（需求 578 第 1 条）：活化箭矢射出时（`TARGET`）、命中或落空时（`TARGET`、`HIT`），事件的主体是射手 |
| `OW_DON_HASTY` | 生物整数（需求 579，PHB p.123 Donning Armor；PnP，只在战斗中）：非 0＝下一件身体护甲快速穿上（AC 少 1、检定减值多 1，戴快速着装束带不加减值）。战斗中穿身体护甲要时间，穿好前新甲不生效、旧甲还在：时间照 fork_armor 选填栏 `DonRounds`／`HastyRounds`（轮数），没填照 Kind（light／medium／heavy，没写 Kind 看底 AC 1 到 4 算轻）：轻甲 10 轮、快速 5 轮；中重甲 40 轮、快速 10 轮；脱下不花时间，PHB 的「有人帮忙减半」没做。fork_gear 选填栏 `QuickDon`＝1 是快速着装束带。战外一律立刻穿上 |
| `OW_FREE_MOVE` | 需求 563-15：生物整数，≠0＝自由行动（水下照常移动、不用游泳检定；自动赢得挣脱擒抱／压制的检定，别人擒抱它则必败）。脚本在 14152 灵能行动自如持续期间设，也可靠法术 14152 的效果。只 PnP 擒抱／游泳规则下起作用 |
| `OW_HASTY_DON`、`OW_DON_ARRIVING`、`OW_DOFF_NOW`、`OW_DONNING_UNTIL` | 需求 579 引擎自己写：护甲物品整数（快速穿上的标记；穿好／脱下那一刻的内部标记）、生物整数（穿脱甲结束的世界秒数）；脚本只读。穿脱都受 PnP 开关 `PnpRule.ArmourDonning`（66，默认关、要选才开）管：关掉或经典规则＝立刻穿脱、无惩罚；只对玩家角色计时。表 fork_armor.2da 可选列 `DonRounds`／`HastyRounds`／`DoffRounds`（回合数）、`NeedsHelp`（1＝没人帮忙只能快穿） |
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
| `OW_NEEDS_RIDER` | 生物整数 1（需求 469，发条战马；只 PnP）：它只在有能行动的骑手骑着时才自己行动；没人骑，或骑手死亡、被麻痹／晕眩／睡着／石化等无法行动，它原地静止、不挥击（行动闸门 Hold）。骑上后马上恢复。每秒才重数一次带这个变量的生物，所以新生成的马最多晚 1 秒才停。经典规则无作用。 |
| `OW_CARRY_SCRIPT` | 生物字符串：带者每轮为它带着的每个生物跑一次的脚本（OBJECT_SELF＝带者） |
| `OW_CARRYING` | 生物物件：上面那个脚本跑的时候，带者身上记着这次轮到的被带者 |
| `OW_ENCASED` | 效果标签：把被包住的生物定在壳里的效果（时间到就消失，壳也跟着没了） |
| `OW_ENCASE_HP` | 生物整数：壳剩下的生命值 |
| `OW_ENCASE_HARDNESS` | 生物整数：壳的硬度 |
| `OW_ACID_DISSOLVE` | 生物整数：它的强酸溶掉装备的反射 DC（灰泥怪 16、黑布丁 21；需求 514，只 PnP；没设＝没有这个特性） |
| `OW_ACID_MATERIALS` | 生物整数：它的强酸吃得动的材质，1 金属、2 木、4 有机物，加起来（需求 514；没设＝全吃） |
| `OW_LIGHT_LEVEL` | 区域整数：这个区域的亮度等级，0 黑、1 昏暗、2 明亮（需求 508，给影绸甲这类“昏暗黑暗里”的效果用；没设就看室外夜晚） |
| `OW_ENCASE_FLAGS` | 生物整数：壳的附加性质（1 伸进灵界、2 不透光） |
| `OW_NO_SUPERNATURAL` | 效果标签：暂时失去超自然能力（见“暂失超自然能力与天生护甲”） |
| `OW_NO_NATURAL_ARMOR` | 效果标签：天生护甲不计 |
| `OW_NO_SUPPRESS` | 效果标签：失效场与上面的标签都不压制这个效果 |
| `OW_DISPEL_DC` | 生物或物品整数：解除它身上效果（物品：它上面的法术，接口 324）的检定难度加值 |
| `OW_DISPEL_LAST` | 生物或物品整数：法术编号，这个法术的效果最后才检定解除（物品：ItemSpellInfo 清单排最后） |
| `OW_GRAPPLE_ACTION_HELD` | 特殊擒抱动作的脚本跑的时候，抓的人身上的本地物件：被抓的那个 |
| `OW_GRAPPLE_LIMBS` | 生物整数：现在附着在对手身上的肢体数（夺心魔的触手），生物自己的脚本记，fork_grappleaction 的 Limbs 看它 |
| `OW_SENSE_MOTIVE_SKILL` | **模块**整数：哪一列 skills.2da 当察言观色（感知调整值＋它的级数）；有设就盖过标签 `SenseMotive` 那列，给旧模块用 |
| `OW_MINDLESS` | 整数：1＝无智力（不能被佯攻） |
| `OW_NEXT_ATTACK` | **效果标签**（`TagEffect`）：`EffectAttackIncrease`／`EffectDamageIncrease` 只给下一次攻击（攻击骰与那一击的伤害），那一击打完（中或不中）就移除；两种规则都有。标成 `OW_NEXT_ATTACK:`＋`ObjectToString(目标)` 时只对那个目标算、也只有打它才用掉（破邪、威力打击）。需求 345：标签后可接 `|NOT:Good`（Good、Evil、Lawful、Chaotic，`;` 隔开多个，可跟在 `:<ObjectToString>` 后），只对不是这些阵营的目标算，打到那些阵营的目标既不用也不扣。需求 675：条件 `|ONLY:Evil`（只对这些阵营）、`|RACE:24;11`（只对这些 racialtypes 行）、`|TYPE:Undead;Outsider`（只对这些生物类型），不符的目标既不用也不扣。需求 596-1：标签再加条件 `|TOUCH`（`OW_NEXT_ATTACK|TOUCH`，可与 `|NOT:Evil` 并用）＝那一击算接触攻击，无视护甲、盾牌、天生护甲、强化加值（灵能锤击术） |
| `OW_ARMOR_SPIKES` | 生物整数（需求 632，PnP，PHB p.123）：非 0 且穿着尖刺盔甲时，甲刺作副手攻击（军用轻武器、穿刺 1d6／小型 1d4、×2、照双武器减值；不占手，持盾照用；副手有武器或在盾击时以它们为先；护甲的增强不加到这一击） |
| `OW_SPIKE_ENHANCE` | 护甲物品的整数（需求 632）：甲刺自己附魔的增强值，只加到甲刺攻击的命中与伤害；打造脚本写 |
| `OW_CONFUSION_IGNORE` | 生物整数（需求 597 第 7 项）：非 0＝混乱（精神崩溃）的人选「最近的生物」时不选它（灵晶仆） |
| `OW_DOUBLE_DAMAGE` | **效果标签**（`TagEffect`，需求 606）：带着它的期间每一击多一倍伤害倍数（与重击相加，PHB p.304；精准伤害等额外骰不乘）。只要那一击就用 `OW_NEXT_ATTACK\|DOUBLE`（打完就没）。整轮单击：脚本先挂标签，再 `OW_FreeAttack`（躲闪攻击另挂一轮的闪避 AC，反击在 `OW_ON_ALLY_ATTACKED`／被打事件里 `OW_FreeAttack`） |
| `OW_ONHURT_SCRIPT` | 字符串：这个生物被攻击打出伤害时跑这个脚本。OBJECT_SELF＝受伤者，`GetLastDamager()`＝攻击者。照专长挂的用 `fork_onhurt` |
| `OW_HIT_DAMAGE` `OW_HIT_RANGED` `OW_HIT_CRITICAL` | 上面两种脚本跑的时候，OBJECT_SELF 身上的这一击资料：伤害总量、1＝远程、1＝重击。跑完就清掉 |
| `OW_SHOT_RULES_OFF` | 模块：1＝不算「射进近战 −4」与掩蔽（射程增量照旧） |
| `OW_SHOT_RANGE` | 射手、武器或弹药：射程增量的百分比（200＝距离武器；跟专长的倍数相加：1.5 倍加 2 倍＝2.5 倍） |
| `OW_SHOT_NO_MELEE` `OW_SHOT_NO_COVER` `OW_SHOT_NO_CONCEAL` | 射手、武器或弹药：1＝射进近战不 −4／无视掩蔽（完全掩蔽除外）／无视未达完全的隐蔽 |
| `OW_SHOT_PHASE` | 射手、武器或弹药：1＝相位射击（魂之弓相位箭，CPsi p.37），墙和门不算掩蔽（连完全掩蔽也穿过）；挡在中间的生物照样给软掩蔽。引擎的远程攻击本来就不看视线，所以这只改掩蔽；法术墙（区域效果）目前也不挡一般射击 |
| `OW_COVER_IMPROVED` | 生物：1＝站在改良掩蔽后（PHB p.151：箭孔、杀人洞；画线判断不出，由触发器或脚本设）。有掩蔽时加倍：AC +8、反射豁免 +4，会减半的反射伤害照精通闪避算（豁免成功不受伤、失败减半）。只在 PnP 掩蔽（Positioning）有作用。C# `ForkShooting.CoverArmor`、`CoverSave` |
| `OW_COMBAT_FOCUS_UNTIL` | 生物（浮点）：战斗专注到哪个游戏时间结束（PHB2 战斗专注专长，引擎原生版；fork_system `COMBATFORMS` 选新版、PnP 才有）。遭遇里第一次命中时引擎设成 10 轮＋其他战斗专长数轮；脚本也可自己设来开始专注。专注中：意志 +2（战斗专长 ≥3 个 +4）、战斗稳固对抗冲撞／绊摔／擒抱／缴械／冲越 +4（+8）、战斗防御闪避对所有对手且 ≥3 个再 +1、战斗勇武快速治疗 2（4）、战斗警觉 ≥3 个 5 尺盲视。C# `ForkCombatFocus`；fork_system.2da `PrcScripts` 填 `prc_combatfocus` 才不会和 PRC8 重复算（需求 535） |
| `OW_COMBAT_FOCUS_USED` | 生物：1＝这场遭遇已进过战斗专注（每场一次）；脱离战斗时引擎清掉。C# `ForkCombatFocus.OnLeave` |
| `OW_COMBAT_FOCUS` | 效果标签：战斗勇武的快速治疗（随专注结束一起到期）。C# `ForkCombatFocus.OnHit` |
| `OW_COMBAT_STRIKE` | `OW_Grant` 来源：战斗进击（26024，新版）用专长时结束专注，本轮攻击与伤害 +战斗专长数，一轮后收回。C# `ForkCombatFocus.Strike` |
| `OW_SUPPRESSED_UNTIL` | 物品整数：属性被压制到哪个游戏时间（秒）；引擎自己设、到时自己清，存档保留 |
| `OW_SPRING_FROM` | 生物物件：跳跃攻击后移开时，被打的那个；它不对这个生物做借机攻击。引擎在动作中设、结束清 |
| `OW_COMBAT_REFLEXES` | 生物整数：非 0＝它有战斗反射（需求 427，只 PnP），不管专长表有没有那一行；每轮借机攻击次数加敏捷调整值。专长表有 LABEL 叫 CombatReflexes 的行，有这个专长的也一样 |
| `OW_FLYBY` | 生物整数：非 0＝它有空袭（需求 427），不管专长表有没有那一行；LABEL 叫 FlybyAttack（或 Flyby）的专长行也一样。`OpenWinter.FlybyAttack` 要它 |
| `OW_KEEP_REMAINS` | 物品整数：1＝被破坏（物品生命值归零）时不消失，变成残骸（OW_ITEM_RUINED）。模组或职业脚本自己设（剑圣的独门兵器） |
| `OW_REPAIR_ONLY` | 物品字符串：只有这个 UUID 的生物能用引擎的修理修好它（剑圣独门兵器的残骸），别人得到「Only its owner can repair that.」，不指定目标的修理也跳过它。没设照旧；脚本直接删变量、设损伤不受限制。职业脚本自己写主人的 UUID |
| `OW_ITEM_RUINED` | 物品整数：引擎设，1＝已成残骸：卸下、不能装备；属性与 UUID 原样留着。照原本的修理流程修好就清掉；脚本删掉这个变数也算修好 |
| `OW_VARIANT_OFF` | 生物整数（引擎内部）：合法性重放时，在职业变体之前（或没有变体）取的等级设成 1，那一级不按变体算 |
| `OW_VARIANT_SETLOCALS` | 生物字符串（引擎内部）：fork_variant 的 SetLocal 写过的变量名（`string:名称=0;int:名称=0`），好在变体失效时清掉（需求 418） |
| `OW_Variants` | 升级记录条目字段（升级记录里的一项，不是变量）：这一级取了该职业的变体（C# `ForkVariants.MarkField`） |
| `OW_LOCKED` | 物品整数：1＝制作／附魔中锁定（请求 360）：不能装备（已穿的由 ForkItemLock.Set 自动卸下）、出售、使用（含物品施法）、丢弃，也不能换主人（交易、商店、箱子取走／放入）。制作脚本设，完成或取消时清掉；随存档。PnP 与经典一样 |
| `OW_ON_ITEM_DESTROYED` | 模组字串：武器或盾牌被破坏时跑的脚本（OBJECT_SELF＝那件物品），在它消失或变成残骸之前；脚本可以自己处理（例如自己 DestroyObject 或设 OW_KEEP_REMAINS） |
| `OW_INCORPOREAL` | 生物整数：1＝虚体（MM p.310），−1＝一律不是（不管外观表）。没设就看 `appearance` 的 ForkIncorporeal 栏 |
| `OW_GHOST_TOUCH` | 物品整数：1＝幽冥武器（DMG p.225），打虚体照常命中；射击时弓或箭有都算 |
| `OW_THROWING` | 物品整数：1＝投掷能力（DMG p.226），近战武器丢出去不受 −4 |
| `OW_RETURNING` | 物品整数：1＝返回能力（DMG p.226），丢出去会回到手上；一般投掷武器（匕首、飞斧）也不会用掉 |
| `OW_DANCING` | 物品整数：跳舞武器（DMG p.225），值＝跳舞的轮数（书上 4），用 OW_DanceStart 放出 |
| `OW_DANCING_LEFT`、`OW_DANCING_OWNER` | 物品整数（引擎自己写，脚本只读）：跳舞还剩几轮、放出它的生物 id；跳舞时才有 |
| `OW_ONATTACK_SCRIPT` | 生物字符串：攻击、冲锋、飞越敌人时自动跑的脚本（见「气势凶猛这类自动发动」） |
| `OW_ONATTACK_WHEN` | 生物整数：OW_ONATTACK_SCRIPT 在哪些情况跑，位元 1 攻击、2 冲锋、4 飞越；0＝全部 |
| `OW_ONATTACK_COOLDOWN` | 生物整数：OW_ONATTACK_SCRIPT 的冷却秒数；0＝一轮 |
| `OW_ONATTACK_TARGET` | 生物物件：自动发动的脚本跑的时候，触发它的那个敌人（引擎设、跑完就清） |
| `OW_ONATTACK_DAMAGE` | 生物整数：When 位元 8（打中）的脚本跑的时候，那一击造成的伤害（引擎设、跑完就清，编号 533b） |
| `OW_ONATTACK_EVENT` | 生物整数：自动发动的脚本跑的时候是哪种情况，1 攻击、2 冲锋、4 飞越（引擎设、跑完就清） |
| `OW_ON_MOUNT` | **事件**（不是变量）：`OW_ON_MOUNT_BEFORE` 在骑上之前（OBJECT_SELF＝骑手，MOUNT），`SkipEvent` 就不骑（回 -5）；`OW_ON_MOUNT_AFTER` 在骑上之后 |
| `OW_ON_DISMOUNT` | **事件**（不是变量）：`OW_ON_DISMOUNT_BEFORE`／`_AFTER` 在下坐骑之后（MOUNT、REASON：0 脚本、1 死亡、2 被摧毁或不见） |
| `OW_SMITE_ONCE` | 生物整数：下一击一次性斩击加的伤害（编号 211，见「一次性斩击」）；打完就清 |
| `OW_SMITE_ALIGN` | 生物整数：一次性斩击对哪种阵营（ALIGNMENT_*；0＝不限） |
| `OW_WARD_SUMMONED` | 生物整数：这个阵营（ALIGNMENT_*）的召唤生物用天生武器碰不到它（防护邪恶第三项，编号 213，见「被攻击前的守护」）；0＝没有 |
| `OW_CONJURED` | 生物整数：非 0＝它算「召唤来的」，不论是不是谁的召唤伙伴；防护邪恶、魔法圈的接触挡把它当召唤生物（需求 432） |
| `OW_SG_AMULET` | 盾卫的整数：它的护符的物件 id（需求 431，制作线写）。护符被毁、找不到时盾卫停止动作；有护符整数 OW_SG_GOLEM 指到它的护符出现，就接上去恢复 |
| `OW_SG_GOLEM` | 护符的整数：它的盾卫的物件 id（需求 431，制作线写）；穿着护符（装备栏）的生物就是配戴者，盾卫以它为主人，尽量走到它身边；下了“守护我”命令且在它身边时，所有打配戴者的攻击检定 −2 |
| `OW_SG_SHARE` | 盾卫的整数：1＝护卫他人开着（引擎写，OpenWinter.GuardianShield 设） |
| `OW_SG_WARD` | 配戴者的整数：替他分担伤害的盾卫的物件 id（引擎写） |
| `OW_SG_SPELL` | 盾卫的整数：存着的法术号加 1，0＝没存（引擎写，OpenWinter.GuardianStore 设） |
| `OW_SG_SPELL_CL` | 盾卫的整数：存着的法术的施法者等级（引擎写） |
| `OW_SG_SPELL_DC` | 盾卫的整数：存着的法术的豁免 DC（引擎写） |
| `OW_SG_STOPPED` | 盾卫的整数：1＝护符找不到，正停着不动（引擎写） |
| `OW_LINKS` | 区域字符串：区域连结的记录，每条「边,另一区域的 tag,它的边,位移」，分号隔开（需求 167；引擎写，用 OpenWinter.AreaLink 设） |
| `OW_LINK_AT` | 生物浮点：上一次走过区域连结的游戏时间，两秒内不再换区（引擎写） |
| `OW_BAZAAR_SHELF` | 物品字符串：奇珍集市里这件的货架代码（引擎在建店时写，需求 435） |
| `OW_BAZAAR_SOURCE` | 物品字符串：奇珍集市里这件的来源（Source 栏） |
| `OW_BAZAAR_RULES` | 物品字符串：奇珍集市里这件只在哪套规则上架（PNP 或 CLASSIC；没有＝都上架） |
| `OW_BAZAAR_MINLEVEL` | 物品整数：奇珍集市里这件要买家等级几才看得见（没有＝不限） |
| `OW_BAZAAR_SWITCH` | 物品字符串（需求 443）：奇珍集市里这件要模组整数这个名字不是 0 才看得见（没有＝不限） |
| `OW_MATMODE` | 模组字符串（需求 443 改版，存档带）：材料规则，book＝原书（PnP 默认）：背包里带着该法术的材料物品（prc_spells.2da 照法术编号的那一行，Component1–4 是物品 tag，PRC8 自己的施法钩也读它；没有这些列就看 materialcomp.2da 里 SpellId 等于法术编号的行），这些物品的总价值要不少于 fork_spellcomp 的金币，施法时从便宜的开始一件件（堆叠一个个）用掉，直到价值够，不扣钱；不够就施法失败（原因 matitems）；该法术没有材料物品仍扣金币。gold＝简化：从钱包扣 fork_spellcomp 的金币。prc＝旧版：PRC8 的系统付，引擎不扣金币。没设时：PRC_MATERIAL_COMPONENTS 不是 0 就是 prc，否则 book。奇珍集市里请求 bazaar-matmode {mode} 改它：单人游戏是玩家，多人只有 DM；rules-info 和 store-open（bazaar）多送 matmode、canSetMatmode。fork_bazaar 的 Switch 可填 matmode:book、matmode:gold、matmode:prc（只在这个规则下上架） |
| `OW_BAZAAR_TECH` | 模组整数（需求 482，存档带）：奇珍集市「出售现代与未来科技武器」开关，`fork_bazaar` 第 517–525 列的 Switch 看它。玩家在集市里勾（请求 bazaar-switch），也可以脚本直接设；没设过时用 `fork_bazaar_switch` 的 Default（内置 0）。 |
| `OW_LEVELLOSS_CON` | 效果标签：1 级的生物被 OpenWinter.LoseLevel 夺去 2 点体质时那个永久效果的标签（需求 432）；脚本想还回，就移除带这个标签的效果 |
| `OW_WARD_NAUSEA_DC` | 生物整数：攻击它的某阵营生物要过的强韧 DC，失败反胃 1d4 轮（至高荣耀）；0＝没有 |
| `OW_WARD_NAUSEA_ALIGN` | 生物整数：哪种阵营的攻击者要做反胃豁免（ALIGNMENT_*；0＝邪恶） |
| `OW_ELEMBOUND` | 需求 582：物品字符串，元素束缚的属性 Label（fork_elembound），见 ApiLevel 301 行 |
| `OW_HARVESTED` `OW_DRAGON_ENERGY` `OW_DRAGON_KIND` `OW_NONMAGIC` | 需求 584：龙尸整数 OW_HARVESTED（采过了）、龙尸／龙部位字符串 OW_DRAGON_ENERGY（吐息能量）与 OW_DRAGON_KIND（哪种龙）、物品整数 OW_NONMAGIC（非魔法，不受反魔法场影响）；见 ApiLevel 300 行 |
| `OW_RELIC` `OW_RELIC_DEITY` `OW_RELIC_TIER_OPEN` `OW_RELIC_SLOT`（接 1／2） `OW_RELIC_MINHD`（接 1／2） `OW_RELIC_EFFECT`（接 1／2／3） `OW_RELIC_EFFECT1` `OW_RELIC_EFFECT2` `OW_RELIC_EFFECT3` `OW_RELIC_SLOT1` `OW_RELIC_SLOT2` `OW_RELIC_MINHD1` `OW_RELIC_MINHD2` `OW_RELIC_BASE` `OW_RELIC_T1` `OW_RELIC_T2` `OW_RELIC_RESERVE` `OW_ON_RELIC_CHANGE` `OW_LORE_DC` `OW_TB_DAY` `OW_TRUE_BELIEVER` | 需求 568 圣物：见 ApiLevel 290 行（物品本地 OW_RELIC／OW_RELIC_DEITY／OW_RELIC_SLOTn／OW_RELIC_MINHDn／OW_LORE_DC；引擎写 OW_RELIC_TIER_OPEN；属性标签 OW_RELIC_BASE／OW_RELIC_T1／OW_RELIC_T2；生物本地字符串 OW_RELIC_RESERVE；事件 OW_ON_RELIC_CHANGE）|
| `OW_LORE_TRIED_` | 物品（整数）：名字后接生物编号；有 OW_LORE_DC（含圣物 DC 20）的物品，那个生物鉴定失败时引擎记下它当时的鉴定（Lore）加值，之后加值没升过不准再试（PHB：技能等级提高才能重试）。只在有 DC 的路径 |
| `OW_NAUSEATED` | **效果标签**：守护给的反胃（EFFECT_TYPE_DAZED）；带着它就不再做反胃豁免 |
| `OW_ON_ATTACKED` | **事件**（不是变量）：`OW_ON_ATTACKED_BEFORE` 在桌面规则下攻击骰之前（OBJECT_SELF＝被攻击的目标，ATTACKER），`SkipEvent` 就让这一击失败；`OW_ON_ATTACKED_AFTER` 随后 |
| `OW_ON_ALLY_ATTACKED` | **事件**：有人在桌面规则下攻击一个友军（攻击骰之前）时，对 60 尺内每个有 fork_reaction AllyAttacked 行的友军发出（OBJECT_SELF＝这个友军，带 ATTACKER、VICTIM）；脚本在这里用 OW_FreeAttack 或花直觉动作回应（需求 451，审判） |
| `OW_NEGLEVEL` | **效果标签**：`OW_NEGLEVEL:<到期游戏小时>:<DC>`，OW_NegativeLevel 给的负向等级，24 游戏小时后豁免（编号 216，见「负向等级 24 小时后的豁免」） |
| `OW_AOO_ONLY` | 生物物件：只对这个生物作借机攻击；没设＝照常（编号 220，见「借机攻击只打一个对象」） |
| `OW_PACIFIED` | **效果标签**：平和，不能攻击、不能施放敌对法术，可移动防卫，压住恐惧与困惑（编号 221，见「不能攻击但能防卫（平和）」） |
| `OW_NO_PHYSICAL` | **效果标签**：不能做武器／天生武器攻击与靠身体的战斗动作，仍可施法、显能（编号 294，见「不能做肉体攻击（还能施法、显能）」） |
| `OW_ANCHORED` `OW_ANCHOR_BONUS` | 生物整数：钉在原地，强制移动要过力量对抗检定、念力一定失败；加值（编号 295，见「钉在原地（强制移动要对抗检定）」） |
| `OW_AC_NEXT` `OW_AC_NEXT_INSIGHT` | **效果标签**：只挡下一次攻击的 AC（编号 297，见「只挡一次攻击的 AC」） |
| `OW_FALL_REDUCE` | 生物整数：坠落与撞击伤害减免百分比（编号 301，见「坠落与撞击的伤害减免」） |
| `OW_UNARMED_DICE` | 生物字串：空手打击的伤害骰，如 1d8（编号 306，见「空手伤害骰与对物件加倍」） |
| `OW_UNARMED_OBJECT_TIMES` | 生物整数：空手打门与置放物的伤害倍数（编号 306） |
| `OW_GRAB_TRIGGER` | 物品整数（生物武器栏的天生武器）：1＝只有标了的天生武器命中才启动擒抱／绊摔（编号 339） |
| `OW_RAKE` | 生物字串：耙抓每次的伤害骰，如 1d4（编号 340，见「天生武器的擒抱触发、耙抓、撕扯、勇猛、攀附」） |
| `OW_RAKE_CLAW` | 引擎自己做的耙抓爪物品上的标记（编号 340），不用设 |
| `OW_REND` | 生物字串：撕扯的伤害骰，如 2d6（编号 340） |
| `OW_REND_STR` | 生物整数：撕扯加的力量调整百分比，150＝1.5 倍（编号 340） |
| `OW_REND_CLAW` | 物品整数（天生武器）：1＝撕扯只算标了的爪（编号 340） |
| `OW_FEROCITY` | 生物整数：1＝生命值到 0 以下仍照常战斗，到死亡门槛才死（编号 341） |
| `OW_ATTACH` | 生物字串：攀附与吸血，如 CON:1d4（编号 342） |
| `OW_BLOOD_DRAIN` | 吸血造成的属性减少效果的标签（编号 342） |
| `OW_UNARMED_OBJECT_FULL` | 生物整数：1＝OW_UNARMED_OBJECT_TIMES 只算全回合攻击（编号 322） |
| `OW_WEAK_MATERIAL` | 生物字串：怕的武器材质，; 分开，Wood＝任何木材（编号 322，见「怕某种材质的武器」） |
| `OW_WEAK_MATERIAL_DMG` | 生物字串：被那种材质打中时多受的伤害，骰子或整数（编号 322） |
| `OW_COMPOSITE_RATING` | 物品整数：复合弓的力量评级（编号 522，见「准备对抗冲锋、复合弓、矛可掷」） |
| `OW_BODY_MATERIAL` | 生物字串：身体用什么材质做的，; 分开，如 Wood（编号 519，OW_BodyMadeOf 查，只专门对某种材质起作用的法术脚本用它把这个生物也选进来） |
| `OW_WEAK_MATERIAL_TIMES` | 生物整数：被那种材质打中时伤害倍数，≥2 才算（编号 322） |
| `OW_EXAMINE_SCRIPT` | 字串（生物或模块）：玩家检视这个生物（模块：任何生物）时跑的脚本，; 分开（编号 641，只 PnP） |
| `OW_EXAMINEE` | 物件（检视者）：上述脚本执行期间＝被检视的生物 |
| `OW_EXAMINE_NOTE` | 字串（检视者）：上述脚本写的话，加在检视卡描述前面，用完即清 |
| `OW_CORD_DAMAGE` | 生物整数：银线累积受到的伤害（编号 642） |
| `OW_CORD_RESULT` | 生物字串：银线结果 returned／severed |
| `OW_ON_CORD_CUT` | 模组字串：银线结果出来时跑的脚本 |
| `OW_ON_FEAT_SCRIPT` | 字串（生物或模块）：尝试使用主动专长时跑的脚本，; 分开（编号 326，见「使用专长的事件」） |
| `OW_ON_FEAT_ONCE` | 生物整数：1＝生物的 OW_ON_FEAT_SCRIPT 跑一次就清掉（编号 326） |
| `OW_FEAT_USED` | 生物整数：OW_ON_FEAT_SCRIPT 跑时，正在用的专长号（编号 326） |
| `OW_FEAT_SUBFEAT` | 生物整数：同上，子专长（编号 326） |
| `OW_FEAT_ACTION` | 生物整数：同上，动作种类 1 标准 2 移动 3 迅捷 4 立即 5 自由 6 全回合（编号 326） |
| `OW_FEAT_SPELL` | 生物整数：同上，专长放的法术，-1 没有（编号 326） |
| `OW_FEAT_TARGET` | 生物物件：同上，目标（编号 326） |
| `OW_POUNCE_ROUND` | 生物整数：下一次冲锋结尾全回合攻击，冲锋后清掉（编号 223，见「猛扑：冲锋结尾全回合攻击」） |
| `OW_POUNCE` | 生物整数：每次冲锋结尾都全回合攻击（怪物的猛扑），不会清 |
| `OW_SPRINT` `OW_SPRINT_AT` `OW_SPRINT_RUN`（效果标签） | 生物整数（接口 343，只在 PnP）：疾驰倍数（猎豹 10）；冲锋可跑的距离是速度×倍数而不是 2×速度，每游戏小时一次。OW_SPRINT_AT＝上次用的游戏时间（秒，引擎写，随存档），只有真的比平常 2×速度跑得更远才算用掉。冲锋的助跑那一轮也真的按倍数跑（需求 343，带这个标签的移动速度效果，一轮；超过一般的速度上限） |
| `OW_RUN_FEAT` `OW_RUN_CHECK` | 生物整数（接口 344，PnP 奔跑）：OW_RUN_FEAT＝1 当有「健跑」（加进 fork_feat_gift 的 Run 之和：奔跑倍数＋1、保住敏捷加值），OW_RUN_CHECK＝继续奔跑的体质检定加值（熊的耐力 4）；与专长表相加 |
| `OW_POUNCE_DMG` | 生物整数：下一次冲锋每一下攻击的伤害环境加值，冲锋后清掉 |
| `OW_NATURAL_SECONDARY` | 生物武器栏物品整数：1＝次要天生攻击（−5、一半力量）（编号 230，见「生物武器栏的天生武器：主要、次要、一件打几次」） |
| `OW_NATURAL_KIND` | 生物武器栏物品字符串（需求 358）：这件天生武器叫什么（如 `drain`），给 fork_template 的 SpreadHit 比对；没设就穿刺的叫 bite、劈砍的叫 claw |
| `OW_TEMPLATE_PENDING` | 生物字符串（需求 358，引擎写）：被传染、还没发作的模板，「Label@游戏秒;…」，到时间引擎套上。别手改 |
| `OW_TEMPLATE_RHD_` | 生物整数（需求 363，引擎写）：`OW_TEMPLATE_RHD_`＋Label 大写，模板 RacialHD 给了几级，拿掉模板时退回。别手改 |
| `OW_TEMPLATE_ABIL_` | 生物整数（需求 533a，引擎写）：`OW_TEMPLATE_ABIL_`＋属性号 0–5（力敏体智感魅），模板 `SetAbility` 的合计：−1＝这个属性没有（按 10、调整值 0 算），大于 0＝固定值（Cha:1 就是 1）；0 或没有＝不改。属性分数和属性调整都读它 |
| `OW_TEMPLATE_NOSKILLS` | 生物整数（需求 533a，引擎写）：1＝有模板的 `NoSkills` 为 1，技能等级都按 0 算（等级本身还记着，模板拿掉就回来；未受训的检定仍能做） |
| `OW_TEMPLATE_SINGLE` | 生物整数（需求 533a，引擎写）：1＝有模板的 `SingleAction` 为 1：每轮只有一次攻击、回合制下一轮只能一个移动或一个标准动作（冲锋这样的整轮动作不拦） |
| `OW_TEMPLATE_LOST_` | 生物字符串（需求 533a，引擎写）：`OW_TEMPLATE_LOST_`＋Label 大写＝模板 `FeatsReplace` 拿走的专长（`;`），拿掉模板时还回去 |
| `OW_TEMPLATE_HDC_` | 生物字符串（需求 533a，引擎写）：`OW_TEMPLATE_HDC_`＋Label 大写＝非玩家生物套模板 `HitDie` 前的各职业等级（`职业:等级;…`），拿掉模板时还原 |
| `OW_TEMPLATE_HDP_` | 生物整数（需求 533a，引擎写）：`OW_TEMPLATE_HDP_`＋Label 大写＝套 `HitDie` 前的基础生命值，拿掉模板时还原 |
| `OW_TEMPLATE_SPEED` | 生物整数（需求 536，引擎写）：模板 `SpeedAdd` 的合计（尺），地面与飞行速度都加；0 或没有＝不改 |
| `OW_TEMPLATE_REND` | 生物整数（需求 536，引擎写）：1＝生物的撕扯变量是模板写的，拿掉模板时收回（自己设的撕扯不动） |
| `OW_TEMPLATE_HP` | 生物整数（需求 550，引擎写）：模板给的额外生命值，最大生命值加上它 |
| `OW_TEMPLATE_ABMIN_` | 生物整数（需求 550，引擎写）：后接属性名，模板定的属性最低值 |
| `OW_TEMPLATE_LOCALS` | 生物字串（需求 571，引擎写）：模板写过的整数和原来的值，拿掉时还原 |
| `OW_TEMPLATE_FLYMUL` | 生物整数（需求 590，引擎写）：模板给飞行速度的百分比 |
| `OW_TEMPLATE_T10WAS` | 生物字串／整数（需求 590，引擎写）：模板给 `Take10` 之前 `OW_TAKE10` 的值 |
| `OW_TEMPLATE_BY_` | 生物对象（需求 594，引擎写）：后接模板 Label 大写，套上模板的那个生物（`Master creator` 用） |
| `OW_TEMPLATE_MASTER_` | 生物对象（需求 594，引擎写）：后接模板 Label 大写，模板给它的主人 |
| `OW_TEMPLATE_MDONE_` | 生物整数（需求 594，引擎写）：主人已死、`OnMasterDeath` 已跑过 |
| `OW_TCOND_` | 效果标签前缀（需求 589）：`OW_TCOND_`＋模板 Label 大写，条件模板效果 |
| `OW_TCOND_DMG_` | 效果标签前缀（需求 589）：需求没满足留下的属性减值 |
| `OW_TCOND_FED_` | 生物浮点（需求 589，引擎写）：后接需求名大写，上次喂的游戏时间 |
| `OW_TCOND_NOCURE` | 生物整数（需求 589，引擎写）：1＝cureblock 行成立，不能回血 |
| `OW_AURAEFF_` | 效果标签前缀（需求 588）：`OW_AURAEFF_`＋Label 大写＋`_`＋光环携带者 |
| `OW_AURAEFF_OWNER` | 生物对象（需求 588，引擎写）：`script:` 光环跑脚本时的携带者 |
| `OW_AURAEFF_TARGET` | 生物对象（需求 588，引擎写）：`script:` 光环跑脚本时被测的生物 |
| `OW_CMOD_` | 效果标签前缀（需求 603）：`OW_CMOD_`＋变体标签大写，变体给伙伴、魔宠的属性与防御 |
| `OW_FMOVE_ADD_` | 生物整数（需求 613，引擎写）：后接 SWIM／CLIMB／BURROW，专长加进那种速度的尺数（收回时扣掉） |
| `OW_FMOVE_LAND` | 效果标签（需求 613）：专长给的陆地速度加值 |
| `OW_TPICK_` | 生物字串（需求 591，引擎写）：后接组名大写，模板的选择 `选项,选项`，结尾 `;` 或 `-`＝已定 |
| `OW_DOOR_STATE` | 门或容器整数（需求 596）：1 卡住、2 闩住、4 秘门，任一位就打不开 |
| `OW_WEIGHT` | 生物整数（需求 596）：体重（磅），不设就按 appearance.2da 的 ForkWeight 栏或体型 |
| `OW_TEMPLATE_KEEPFORM` | 生物整数（需求 536，引擎写）：1＝生物的保持原形变量是模板 `Immune` 写的，拿掉模板时收回 |
| `OW_TEMPLATE_ALC_` | 生物整数（需求 536，引擎写）：`OW_TEMPLATE_ALC_`＋Label 大写，模板 `ForceAlign` 套上前的守序混乱值＋1，拿掉模板时若没再变过就还回去 |
| `OW_TMPLMAD_` | 效果标签前缀（需求 536）：模板 `Madness` 迷糊生物一轮的效果标签，后接 Label 大写；不用 `OW_TEMPLATE_` 开头，免得模板刷新时被当成多余的收走 |
| `OW_TEMPLATE_FLY` `OW_TEMPLATE_FLYWAS_` | 生物整数（需求 539，引擎写）：`OW_TEMPLATE_FLY`＝1 表示 `OW_FLY_SPEED`／`OW_FLY_MAN` 是模板 `FlySpeed`／`FlyManeuver` 定的；`OW_TEMPLATE_FLYWAS_`＋SPEED／MAN＝套之前的值＋1，模板都拿掉时据此还原 |
| `OW_TEMPLATE_TKEEP_` | 生物整数（需求 539，引擎写）：`OW_TEMPLATE_TKEEP_`＋Label 大写＝1，生物属于模板 `TypeUnless` 里的类型，没改类型；拿掉模板时据此不去还原类型 |
| `OW_TEMPLATE_CLB_` | 生物整数（需求 392，引擎写）：`OW_TEMPLATE_CLB_`＋Label 大写，模板的 Climb 欄給了 `OW_CLIMB`（本來沒有）的記號，拿掉模板時據此還原。別手改 |
| `OW_TEMPLATE_ALN_` | 生物整数（需求 393，引擎写）：`OW_TEMPLATE_ALN_`＋Label 大写，模板的 ForceAlign 套上前的善恶值＋1，拿掉模板时据此还原。别手改 |
| `OW_TEMPLATE_RHP_` | 生物整数（需求 363，引擎写）：`OW_TEMPLATE_RHP_`＋Label 大写，模板 RacialHD 给了几点基础生命值，拿掉时退回。别手改 |
| `OW_NATURAL_COUNT` | 生物武器栏物品整数：每轮打几下（不设＝1，0＝不打） |
| `OW_NATURAL_ALT` `OW_NATURAL_GRAB` `OW_NATURAL_PICK_` `OW_NATURAL_SET` | 生物武器栏物品整数：组号（编号 376，鳄的啮咬或尾巴拍击）；同组的生物武器每轮只打一件，其他的攻击不打（急速的额外一击算在选中的那件上）。选哪件：生物整数 `OW_NATURAL_PICK_<组号>`（前缀，1 起算，按栏位顺序）指定的；没指定就是——对手比它小而它没在擒抱人时，带 `OW_NATURAL_GRAB`＝1 的那件（擒抱）；其余取骰子平均较高的。成套（编号 383，象的抵撞，或挥击加两下践踏）：同组里再给生物武器栏物品整数 `OW_NATURAL_SET`＝套号，选的是一整套——选中套里所有件一起打（套里各件的 `OW_NATURAL_COUNT` 次数都算）；没写套号的每件自成一套；`OW_NATURAL_PICK_<组号>` 指到哪件就是哪件所在的整套；没指定时按总伤害（有套号的套＝各件平均×次数的总和，单件照旧只看那件平均）比，擒抱那一件所在的套仍在对手比它小时优先。C# `NaturalWeapons.Alternatives`。只 PnP |
| `OW_TRAMPLE` `OW_INK_CLOUD` `OW_JET_FT` `OW_INK_AT` `OW_INK_VFX` `OW_TRAMPLE_AOO` `OW_JET_AT` `OW_JET_NO_AI` | 生物：`OW_TRAMPLE` 字串，践踏伤害骰如 `2d6+15`（编号 373）：它移动（冲锋或走路）经过比它小一级以上的敌人（1.5 米内）时，对方做反射豁免，DC＝10＋½生命骰＋力量调整，失败受钝击伤害，成功减半，每个对手每轮一次。`OW_INK_CLOUD` 整数半径（尺）、`OW_JET_FT` 整数尺数，见 `OpenWinter.InkCloud`／`Jet`；`OW_INK_AT`、`OW_JET_AT` 字串是引擎记的上次时间，脚本想重置就清掉。`OW_JET_FT` 的生物（不是玩家）在水里，身边 3 米内有敌人且被围攻（两个以上）或生命低于一半时自己向离最近敌人的反方向喷射一次（需求 385，冷却照 375 一分钟）；生物整数 `OW_JET_NO_AI`＝1 就只让脚本触发。城主的 dm-action 新增 jet（对选中的生物手动喷射）。都只 PnP 生物整数 `OW_INK_VFX`（需求 374 补）：墨云放出时在原地播这个 visualeffects.2da 行，持续一分钟；没填不播。墨云只存在一分钟，不进存档。 生物整数 `OW_TRAMPLE_AOO`（需求 373 补，145 改）：被践踏者的选择，1＝若它威胁践踏者且还有借机攻击，改打一次 −4 的借机攻击、不豁免，伤害全吃；0＝豁免；没填时玩家豁免、非玩家自己挑（豁免过得去的机会不到三成且能还手就还手）。 |
| `OW_MULTIATTACK` | 生物整数：多重攻击，次要天生攻击 −2 |
| `OW_PRIMARY_AGAIN` | 生物整数：主要天生武器一轮再打一次，−5（需求 280，PHB p.36 动物伙伴不足三种天生攻击时；只在 PnP 下算，减速、单次攻击时没有）。引擎在召出 9 级以上伙伴时设 |
| `OW_ON_COMPANION_LEVEL` | 模块字串：主人升级时，对在场的动物伙伴执行的脚本（需求 280；让按伙伴等级给的东西立刻更新） |
| `OW_SWALLOW` | 生物整数：能吞小几级以上的生物（编号 231，见「吞噬」） |
| `OW_EXTRACT` | 生物整数：夺脑要几根触手攀在头上（夺心魔 4，编号 513，见「夺脑」） |
| `OW_BLADE` | 生物字符串：现在拔出的藏刃的配件标签（编号 516 第二段，见「藏刃」，存档保留，引擎写，收起就清） |
| `OW_BLADE_PENALTY` | 替身武器整数：藏刃的攻击减值（引擎写在做出来的替身武器上，不存档） |
| `OW_HEADS` | 生物整数：头的个数，0 没有头、2 以上多头，都抽不出脑；没设当 1 个（编号 513） |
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
| `OW_SUNDER` | 生物：每轮第一击改成击破的机率（1–100；-1＝不做）。没设：有精通击破武器 30，其余看模组的 `OW_NPC_SUNDER`（没设 5，-1＝不做）；玩家的同伴、智力 3 以下的没设就不做；最重一击过不了硬度时不尝试。只在 PnP 且 `fork_maneuver` 有 `SunderWeapon` 列时 |
| `OW_NPC_SUNDER` | 模组：没有人操控的生物每轮第一击改成击破的机率（1–100；没设 5；-1＝都不做）。生物自己的 `OW_SUNDER` 优先 |
| `OW_GRAPPLE_LETHAL` | 生物：擒抱里造成伤害的种类（PHB p.156）。1＝致命（没有精通徒手打击、不是武僧、不用天生武器时检定 -4）；-1＝非致命（能自由选致命的也选非致命）。没设：武僧、精通徒手打击、用天生武器或攫抓擒住的造成致命，其余徒手造成非致命。缠勒与盔甲尖刺一律致命。只在 PnP 擒抱 |
| `OW_GRAPPLE_NOHURT` | 生物（浮点，引擎设）：到这个游戏时间前不做造成伤害的擒抱检定——持武器（轻型或单手）以攫抓展开擒抱的那一轮（《沙暴之书》蝎之拥） |
| `OW_NO_COUNTER` | 模组或生物（整数，位元）：1＝绊摔失败时防守方不反绊，2＝卸除失败时不反卸；生物自己设的优先，−1＝照常反击。不设＝照原书都会反击 |
| `OW_SHIELD_BASH` | 生物（整数）：1＝盾击开着（按钮、PRC8 选单 2344 或脚本）；−1＝非玩家生物不会自己用盾打（不设时手持武器、有精通盾击或双武器战斗、智力 4 以上的非同伴敌人会自己用盾打） |
| `OW_GRAPPLE_REQ` | 物件：要擒抱的目标（PnP 新擒抱时带上要求者自己的 `fork_grab` 列：缠勒、体型限制、加值） |
| `OW_GRAPPLE_REACH_FT` | 生物整数（需求 710）：它用 `OW_GRAPPLE_REQ` 发起的擒抱，双方相距多少英尺以内维持（鏈魔的链条）；不设或小于 4 米照旧 4 米。设着就一直有效，PnP 新擒抱也认 |
| `OW_GRAPPLE_DRAG` `OW_GRAPPLE_TO` | 物件：拖动的对象；选好的地点 |
| `OW_DROP_WEAPON` | 立刻放下手中武器 |
| `OW_DISARM_WEAPON` | 物件：被缴械打掉的武器，引擎立刻让它掉落（PRC8 的 DoDisarm） |
| `OW_HELD_PIN` | 物件：PRC8 擒抱中被抓的玩家选了反压制而不是挣脱时，记下抓住它的人；prc_grapple 读 |
| `OW_TRIP_DROP` | 1＝绊摔失败时可丢下武器 |
| `OW_SKILL_IF` | 生物字符串（只 PnP，需求 382）：`技能:加值:条件;技能:加值:条件`。技能＝`skills.2da` 行号或 Label（Hide）；加值是无类型整数，加进技能总值（每次检定和角色表都算）；条件：`grass`＝站在草地砖（surfacemat Label 含 Grass）或森林地形（ForkTerrain），`water`＝游泳或站在水砖上，`terrain:名`＝那种地形（Terrain 枚举名）；不认得的条件永不成立；几条相加。豹、虎、狮在高草里 Hide＋8、鳄鱼在水里＋8 就这样写。`ForkSkillIf.Bonus` |
| `OW_TAKE10` | 生物字符串（只 PnP，需求 386）：`skills.2da` 行号（Label 也行）列表，`;` 隔开；这些技能随时可取 10（猿、豹的攀爬，被追赶也行）。同闪避舞者、游荡者的取 10：检定有 DC 且 10＋技能值已达 DC 时，d20 当 10，否则照掷。`ForkSkillIf.TakesTen`，接在 `SkillSystem.Check` |
| `OW_STAMPEDE` `OW_STAMPEDE_DC` `OW_STAMPEDE_FT` | 生物整数（只 PnP，需求 384，`ForkAquatic.Stampede`）：OW_STAMPEDE＝1 是兽群一员。群里一只受伤（血量比上次看少）或脚本调 `OW_Stampede` 时，30 尺（9.144 米）内每只同群、不互为敌人、不是跟随者（Master 无）、还没在冲的，一起朝同一个方向直线狂奔 OW_STAMPEDE_FT 尺（默认 60，约 8 秒）：背向吓到它的东西（脚本给的，否则 20 米内最近的敌人，没有就向后）。冲的时候路上体型至少小一级、不是兽群的生物，每回合一次做反射豁免，DC＝OW_STAMPEDE_DC（默认 24），失败吃伤害骰（生物字符串 `OW_TRAMPLE` 当骰，没有就 2d6）的钝击，成功减半。主要给城主放的兽群，单个跟随者的野牛不触发。脚本 `OW_Stampede(生物, 吓到它的对象)`，NWNX 函数 `Stampede` |
| `OW_IMM_SLEEP` `OW_IMM_STUN` | 生物整数（需求 424，只 PnP）：1＝免疫睡眠、免疫震慑；与效果或物品给的免疫相同（效果挂不上，显示 Immune to Sleep 一类的字样）。构装、不死、植物、泥怪、元素用 |
| `OW_PLANT_TRAITS` | 生物整数（只 PnP）：植物生物（种族 Plant、ForkPnpType Plant 或 `OW_PLANT`）照《怪物图鉴》免疫心灵影响、毒、睡眠、麻痹、震慑、重击、偷袭，别人的变形无效（`ForkPlantTraits`）；−1＝这只没有这些特性 |
| `OW_MASTERY` `OW_BULLRUSH_NO_AOO` | 生物（需求 424，只 PnP）：`OW_MASTERY` 字符串 Air、Earth、Water＝御风、御土、御水（与元素专家的一样：风，空中的对手攻击与伤害 −1；土，双方着地 +1，对手在空中或水中 −4；水，双方在水中 +1，一方着地 −4；土与水的加值也加在冲撞的对抗检定上）。`OW_BULLRUSH_NO_AOO`＝1：这个生物的冲撞不引发借机攻击 |
| `OW_ONHIT_IGNITE` `OW_DOUSE` `OW_BURNING` | 生物整数（需求 424，只 PnP）：`OW_ONHIT_IGNITE`＝近战命中造成伤害后，目标做反射豁免（DC 取这个值；1＝10＋½生命骰＋体质调整）失败就著火 1d4 轮。`OW_DOUSE`＝1：这样的命中把目标的火熄掉，并对目标身上带火焰描述的法术（prc_spells.2da 的 Descriptor 含 Fire，0x400）做解除魔法：每个法术掷 d20＋攻击者生命骰，对 11＋该法术的施法者等级（目标的 `OW_DISPEL_DC` 加高），成功就结束（水元素碰到魔法火源）。`OW_BURNING`：引擎写，1＝正在著火，脚本只读 |
| `OW_WHIRLWIND` `OW_WHIRL_ON` `OW_WHIRL_READY` `OW_WHIRL_DC` `OW_WHIRL_SPEED` `OW_WHIRLED` | 生物（需求 424，只 PnP，`ForkWhirlwind`）：`OW_WHIRLWIND`（整数）不是 0＝能变旋风（用函数 `Whirlwind`）。`OW_WHIRL_ON`（整数）：引擎写，1＝正是旋风，脚本只读。`OW_WHIRL_READY`（浮点数）：引擎写，下次能变的游戏时间（秒）。`OW_WHIRL_DC`（整数）：大于 0 时取代体型表的豁免 DC。`OW_WHIRL_SPEED`（整数）：引擎自用，变成旋风前的地面速度加 1。`OW_WHIRLED`：被旋风卷起的生物身上两个减值效果的标签 |
| `OW_ONHIT_IGNITE` `OW_DOUSE` `OW_BURNING` | 生物整数（需求 424，只 PnP）：`OW_ONHIT_IGNITE`＝近战命中造成伤害后，目标做反射豁免（DC 取这个值；1＝10＋½生命骰＋体质调整）失败就著火 1d4 轮。`OW_DOUSE`＝1：这样的命中把目标的火熄掉。`OW_BURNING`：引擎写，1＝正在著火，脚本只读 |
| `OW_VORTEX` `OW_VORTEX_SAND` `OW_VORTEX_DC` `OW_VORTEX_DAMAGE` `OW_VORTEX_FORM` `OW_VORTEX_HELD` `OW_VORTEX_READY` | 生物（需求 424，只 PnP，水元素的漩涡）：`OW_VORTEX`＝1 这个生物可以变成漩涡（水下，每 10 分钟一次）；`OW_VORTEX_DC` 整数，覆盖所有豁免 DC（默认按体型：小型 13、中型 15、大型 19、超大型 25，高等 21 生命骰起 28、长老 24 起 31）；`OW_VORTEX_DAMAGE` 字符串如 2d8，覆盖伤害骰（默认小型 1d4、中型 1d6、大型 2d6、超大型起 2d8，钝击）。引擎写、脚本只读：`OW_VORTEX_FORM`＝1 正处于漩涡形态；`OW_VORTEX_HELD`＝1 被漩涡卷住（不能自己走动、敏捷 −4、攻击 −2，施法要专注检定 DC 10＋法术环，每轮受伤并豁免脱身）；`OW_VORTEX_READY` 下次能变的游戏秒。`OW_VORTEX_SAND`＝1（引擎看不出深水下哪里是底，由脚本设）：漩涡触底卷起沙尘，直径为漩涡最高高度（小 20、中 30、大 40、超大 50、高等与长老 60 尺）的一半；5 尺内的生物有隐蔽（失手 20%），5 尺外全隐蔽（50%），黑暗视觉看不穿，里面施法专注 DC 15＋法术环。漩涡移动不引发借机：本引擎移动本身不引发借机，不必另做 |
| `OW_TRIP_BITE` | 生物整数：1＝生物武器（咬）命中并造成伤害时，免费绊摔一次：对抗检定 +2，免接触攻击、不引发借机、失败不会被反绊；对方已倒地或体型过大不动作。只在 PnP；有标 `OW_GRAB_TRIGGER` 的天生武器时只认那一把，爪耙（OW_RAKE）不算（狼人狼形与混合形，需求 365；`CombatSystem.BiteHit`） |
| `OW_BITE_DISEASE` | 生物整数：`disease.2da` 的行号；有这个旋钮时，生物武器命中并造成伤害，目标做强韧豁免，失败得该疾病（已患病者不再得）。DC 用 `OW_BITE_DISEASE_DC`（大于 0 时），否则照原书 10＋生命骰一半＋体质调整。行号 0 也算（所以要「没有」就删掉这个整数）。只在 PnP（鼠人，需求 365） |
| `OW_BITE_DISEASE_DC` | 生物整数：疾病咬的强韧豁免 DC；0 或没设＝照上一行的原书算法。疾病效果的整数 5 存这个 DC（0＝用 disease.2da 的 First_Save／Subs_Save），之后每天的豁免也用它 |
| `OW_OVERRUN_AVOID` | 玩家生物：1＝被冲越时闪开而不是挡（有精通冲越则无效） |
| `OW_END` | 1＝额外攻击与投掷用双头武器的另一端 |
| `OW_BLEED` `OW_FEINT_BY` | 流血伤口模式；物件：谁对它佯攻成功 |
| `OW_DSTUDY_TARGET` `OW_DSTUDY_DC` `OW_DSTUDY_READY` | 研究目标的致死攻击（目标是物件） |
| `OW_REROLL` | 下一次失败的豁免或技能重掷 |
| `OW_DAMAGE_SCRIPTS` | 物件字符串：挂上的受伤脚本（接口 300），用 `OW_AddDamageScript` 改 |
| `OW_NEAR_DAMAGE_SCRIPTS` | 生物字符串：挂上的旁人受伤脚本（需求 345），用 `OW_AddNearDamageScript` 改 |
| `OW_NEAR_DAMAGE_RANGE` | 生物（浮点数）：旁人受伤脚本管多远，单位米，缺省 3.0（需求 345） |
| `OW_NEAR_VICTIM` `OW_NEAR_DAMAGER` | 生物（对象）：旁人受伤脚本跑的时候，谁快受伤、谁打的；引擎设、跑完清，脚本只读（需求 345） |
| `OW_FORM_ABILITY_USES_` `OW_FORM_ABILITY_USES_1` `OW_FORM_ABILITY_USES_2` `OW_FORM_ABILITY_USES_3` | 生物整数（只 PnP）：形态能力（`polymorph.2da` SPELL1／2／3 栏）剩几次（前缀 `OW_FORM_ABILITY_USES_` 加栏号）；有这个整数时，每次施放前先看，0 以下拒绝施放（提示“You can't use that ability now.”），放出去就减 1；没有＝不限。脚本自己在每天开始时设回 3（异变转移，需求 371；`ForkFormAbility.Allow`） |
| `OW_ON_FORM_ABILITY` | 事件（NWNX 事件脚本，BEFORE 可跳过，只 PnP）：变形生物每次要施放形态能力时发，标签 COLUMN（1–3，SPELL 栏号）、SPELL（法术号）；脚本跳过＝拒绝施放，不扣次数（需求 371） |
| `OW_ON_LEAVE_AREA` | 事件（NWNX 事件脚本，AFTER，只 PnP）：选了带 `fork_variant` LeaveOnSave 的变体的生物，对法术做反射豁免通过时（`GetReflexAdjustedDamage`）发；标签 SPELL（法术号）、CASTER（施法者对象，十六进制）。引擎不挪人，脚本自己决定把它挪出范围（需求 378⑥） |
| `OW_FORM_ABILITY_DC` | 生物整数（只 PnP）：大于 0 时是形态能力的豁免 DC，取代法术自己的；异变转移的 10＋魅力调整值＋生命骰一半由脚本算好设进来（需求 371） |
| `OW_SLA_CL` `OW_SLA_DC_ABILITY` | 生物整数（只 PnP，需求 408）：类法术能力（`AddSpecialAbility`／`SpecAbilityList` 条目，或不占职业法术位的专长施放）每次施放时算施法者等级与豁免 DC。`OW_SLA_CL` 大于 0：施法者等级＝它与生物最高的施法职业施法者等级取较高者（登记时给的数不用）；`OW_SLA_DC_ABILITY`（0 力量…5 魅力）：DC 的属性调整值用这个属性，不设＝魅力（引擎本来就是 10＋法术环数＋魅力调整值，环数取 spells.2da 的 Innate）。都不设＝不变；职业法术位、物品、灵能不受影响 |
| `OW_MITHRAL` | 物品整数（只 PnP，需求 419）：设 1＝秘银（3.5 原书）。护甲、盾牌：奥术失败率 −10 个百分点、护甲检定减值 −3（各最少 0）、护甲最大敏捷 +2（本来无上限的仍无上限），都是固定数字；只有移动速度与职业／专长的护甲等级判断（野蛮人、僧侣速度、失败率豁免专长等）把护甲基础 AC 当成低 1（最少 0）；护甲 AC 本身不变。任何带它的物品重量减半（物品说明与负重都用新值）。武器大小、持用方式、价格不管（由做物品的人处理）；经典规则下完全忽略 |
| `OW_FORM_ABILITIES_LOCKED` `OW_FORM_ABILITIES_ALLOWED` | 生物：整数 1（只 PnP）时，变形（`polymorph.2da`）后不能用形态的 SPELL1–3 能力，只有字符串 OW_FORM_ABILITIES_ALLOWED 里列的栏号（`1;3`）能用，别的当没有（灵域异变转移专长：原书「平常不能用所变形态的超自然能力」，专长每次变形放出一项；需求 345⑤，谁放、每天 3 次由脚本管，引擎只做闸门）。进存档 |
| `OW_LOST_LEVELS` | 生物字符串：永久失去等级的纪录 `游戏小时:经验值;`（接口 308），用 `OW_RestoreLostLevel` 找回 |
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
| `OW_REGEN` | 生物局部整数（需求 732，只 PnP）：3.5 再生 N。除 `OW_REGEN_BYPASS` 指定的以外，受到的伤害都是非致命伤害（不扣生命值、不吃临时生命值），每轮回复 N 点非致命伤害。免疫非致命伤害的生物（不死等）照常受伤 |
| `OW_REGEN_BYPASS` | 生物局部字符串（需求 732）：仍然致命的种类，用 `;` 或 `,` 隔开。能量类型（`Fire`、`Acid`、`Cold`、`Electrical`、`Sonic`、`Positive`、`Negative`、`Divine`、`Magical`）只让那一部分伤害致命；武器性质（`Silver`、`ColdIron`、`Good`、`Evil`、`Lawful`、`Chaotic`、`Adamantine`、`Magic`、`Epic`）让那一击的物理伤害致命。空＝全部非致命 |
| `OW_SUDDEN_META` `OW_INSTANT_META` | 等着套到下一个法术的超魔 |
| `OW_ROD` | 物品上：做出来的权杖＝`fork_rod` 行号＋1（需求 397），0 或没有＝不是 |
| `OW_DQ_` | 角色上的局部字串，引擎写：动态任务（需求 490），后面接任务编号，内容是 JSON（标题、正文、状态、来源、第一次写的日期时间）；请用 `OW_JournalSetDynamic` 等函数改，不要直接写 |
| `OW_AREAS_SEEN` | 角色上的局部字符串，引擎写：这个角色进过的区域，区域 resref 小写、各夹一条竖线；事件 `PlayerEnteredArea` 的 `firstTime` 靠它，随角色存 |
| `OW_ROD_SNAKE` `OW_ROD_SNAKE_AT` `OW_ROD_HOLDER` `OW_ROD_RECALL` | 物品上，引擎写：蟒蛇权杖丢出去后——蛇的编号、蛇在哪个世界秒出现、丢它的持用者（生物编号）、召回完成的世界秒；变回权杖时清掉（版本 133）；`OW_ROD_HOLDER` 警觉权杖插在地上时也写（版本 136） |
| `OW_ROD_DYED` | 生物上，引擎写：被惊异权杖染色前的皮肤与头发颜色（"皮肤,头发"），一小时后还原（版本 248） |
| `OW_STUCK_DC` | 物品上，引擎写：粘在蛛网魔像身上的武器要拉脱的力量检定难度（版本 225） |
| `OW_STUCK_TO` | 物品上，引擎写：粘住这件武器的魔像（版本 225） |
| `OW_MORAL_IMPRINT` | 构装生物上，蓝图写或引擎写：1＝制造时带上制造者的道德印记（虹光魔像，版本 221） |
| `OW_IMPRINT_GE` | 构装生物上，引擎写：印记的善恶方向，1 善、−1 恶、0 无（版本 221） |
| `OW_ROD_HANGS` | 物品上，模块写：挂在不动权杖上的重量（磅），算进它的 8000 磅承重（版本 216） |
| `OW_ROD_PUSHED` | 物品上，引擎写：不动权杖上次被推动的世界秒（每轮最多推十尺，版本 134） |
| `OW_ROD_SAFE_AGE` | 生物上，引擎写：进安全权杖的乐园时的年龄（年），出来时把多出的年数还回去（版本 135） |
| `OW_ROD_SAFE_HEALED` | 安全权杖的乐园区域上，引擎写：上次疗愈里面的人的游戏日（天数）；新的一天来了就按天数补疗愈（版本 227） |
| `OW_PARADISE_ENTRY` | 区域 `ow_paradise`（安全权杖的乐园样板，模块可有自己的同名区域）里，这个 tag 的路标是进去的人站的中心；没有就用区域中心（版本 227） |
| `OW_ROD_PLANT_UNTIL` | 物品上，引擎写：警觉权杖插在地上到哪个世界秒（版本 136） |
| `OW_DRAIN` | 效果的 Tag：标成吸取（不是伤害）的能力值减值，`ForkAbilityRecovery.Recover` 不会把它恢复（版本 135） |
| `OW_ROD_META` `OW_ROD_MAX` `OW_ROD_UNTIL` | 引擎写在生物身上：用过超魔权杖、等着套到下一个法术的超魔值、能用的最高法术环数、失效时刻（游戏秒）。脚本只读；一次只能有一支，60 秒内没用上就失效（用掉的次数不退） |
| `OW_PSI_AUGMENT` | 每次灵能多花的点数 |
| `OW_PSI_ML` `OW_PSI_LEVEL` `OW_PSI_AUGMENT_USED` | 引擎写给灵能脚本：显能者等级、位阶、实际强化 |
| `OW_PSI_AUGMENT2` | 每次灵能第二种强化多花的点数 |
| `OW_POWER_IMMUNE` | 生物整数 1＝对受异能抗力影响的灵能效果完全免疫，法术照常（需求 665，XPH，只 PnP） |
| `OW_DISPEL_PSIONICS` | 生物整数＝检定加值（心灵术士杀手 10）：它自己每轮最多一次放解除灵能爆发（30 尺），有敌人身上带异能或范围内有敌人的异能区域时才放（需求 665，只 PnP） |
| `OW_LEG_SPD`（后接 0～3：`OW_LEG_SPD0`～`OW_LEG_SPD3`） | 生物整数（引擎写）：传古「强化移动」现在给陆地／游泳／飞行／攀爬各加几尺 |
| `OW_CHEAT_NOCOST` | 生物整数：作弊台零消耗打开（`cheat-nocost`，需求 687；引擎各扣除处看它） |
| `OW_CHEAT_NOPREREQ` | 生物整数：作弊台 `flag:noprereq` 打开（升级时职业与专长先决不挡，需求 687，引擎写） |
| `OW_CHOICE_` | 前缀：生物字符串 `OW_CHOICE_<Label>`＝`fork_choice` 已选的值 `"v,v"`（需求 654，引擎写） |
| `OW_CHOICE_GAVE_` | 前缀：生物字符串，该项给出的专长（重选时撤掉用，引擎写） |
| `OW_CHOICE_SKILL_` | 前缀：生物整数 `OW_CHOICE_SKILL_<技能行>`＝选项给的技能加值（引擎写，算技能时加上） |
| `OW_CHOICE_DONE_` | 前缀：生物字符串，`fork_choice` 里按 `@触发` 已经处理过的专长（引擎写） |
| `OW_CHOICE_OWED_` | 前缀：生物整数，因为专长已有而欠着要另选的个数（引擎写） |
| `OW_PSI_TALENT` | 生物字符串 `"法术:环级,..."`：不靠职业等级会的异能（潜藏天赋）。有灵能职业的用最高的那个显现；没有的当 1 级显能者、以魅力显现（需求 667） |
| `OW_VEIL` | 被伪装物件的整数：本次伪装的序号（需求 677，引擎写；0／没有＝没伪装）。效果标签同名 |
| `OW_VEIL_T_` | 前缀：生物整数，后接序号：1 没看穿、2 看穿了（引擎写） |
| `OW_VEIL_DC` | 被伪装物件：意志 DC（引擎写） |
| `OW_VEIL_CL` | 被伪装物件：施法者等级（引擎写） |
| `OW_VEIL_DICE` | 被伪装物件：看穿时受的 d6 个数（引擎写） |
| `OW_VEIL_CASTER` | 被伪装物件：施法者（引擎写） |
| `OW_VEIL_LOOK` | 被伪装物件：原外观＋1（引擎写） |
| `OW_VEIL_REAL` | 被伪装物件：真名（引擎写） |
| `OW_VEIL_NAME` | 被伪装物件：原来的自定名（引擎写） |
| `OW_VEIL_RENAMED` | 被伪装物件：名字换过的记号（引擎写） |
| `OW_SEVERED_` | 前缀：本体生物物件，后接 EYE／HAND：分离出去的部位（需求 677，引擎写） |
| `OW_SEVERED_MISSING_` | 前缀：本体整数，后接 EYE／HAND：还没回来（引擎写） |
| `OW_SEVERED_OWNER` | 部位生物：它的本体（引擎写） |
| `OW_SEVERED_KIND` | 部位生物整数：1 眼、2 手（引擎写） |
| `OW_SEVERED_WEAPON` | 部位生物：它带走的武器（引擎写） |
| `OW_REGROW_` | 效果标签前缀，后接 EYE／HAND：部位被毁、正在长回（引擎挂） |
| `OW_CHOICE_LABEL` | 生物字符串：`fork_choice` 的 Script 跑时的 Label |
| `OW_CHOICE_PICKED` | 生物字符串：`fork_choice` 的 Script 跑时刚选的值 `"v,v"` |
| `OW_PSI_AUGMENT2_USED` | 引擎写给灵能脚本：第二种强化实际用的点数 |
| `OW_PSI_CHOICE` | 引擎写给灵能脚本：这次显现选的 Value（没有选项＝0） |
| `OW_PSI_AMOUNT` | 引擎写给灵能脚本：这次显现填的数值（不用填＝0） |
| `OW_PSI_META` `OW_PSI_RAY` `OW_PSI_NEAR` `OW_PSI_DC` `OW_PSI_PEN` | 引擎写给灵能脚本：这次显现的超能专长（META：1 强效、2 极效、4 延时；RAY：射线／远程接触加伤；NEAR：30 尺内加伤；DC：难度加值；PEN：穿透加值） |
| `OW_PSI_AREA` `OW_PSI_RANGE` `OW_PSI_TARGETS` | 引擎写给灵能脚本：AREA、RANGE＝面积、射程倍数（扩大／增远时 2，否则 1）；TARGETS：1 连锁、2 分裂射线（引擎自己对其他目标再跑一次脚本） |
| `OW_PSI_AMOUNT_` | 后接灵能的法术号：玩家或脚本给该灵能填的数值 |
| `OW_PSI_SPLIT_` | 生物字串，后接灵能的法术号：心力回馈各项属性烧多少，"力,敏,体,智,感,魅"；显现时合格就以 `OW_PSI_SPLIT_0`…`OW_PSI_SPLIT_5` 写给脚本（整数，不合是 0） |
| `OW_DIED_AT` | 生物：最近一次死亡时的游戏时间（秒，局部浮点） |
| `OW_INITIATIVE` | 先攻加值效果第四个字符串的开头（接竖线、`加值`、竖线、`类型`） |
| `OW_SOUL_BOUND` | 尸体：1＝灵魂困在宝石里（困魂） |
| `OW_SOUL_GEM` | 尸体：困住灵魂的宝石（局部物件） |
| `OW_SOUL_WARD` | 宝石：1＝用 OW_SoulBind 困的，宝石上的效果没了就放出 |
| `OW_BELIEVED_HAZARD` | 生物字符串：它信以为真的危险圆（x｜y｜米｜到期的规则秒），电脑控制时绕开（需求 735） |
| `OW_FIRE_SCENE` `OW_FIRE_SECONDS` `OW_FIRE_TEMP` | 场景火：引擎在看顾；剩余燃料秒数（没有＝不会烧完）；1＝熄灭时销毁物件（需求 735） |
| `OW_CORRUPTION` `OW_DEPRAVITY` | 生物：肉体腐败点、精神堕落点（需求 731） |
| `OW_TAINT_STAGE_` `OW_TAINT_ROW_` `OW_TAINT_SINCE_` | 生物（后接 C 或 D）：已定型的阶段、症状表的行、各阶段达到的日历小时（需求 731） |
| `OW_TAINT_` | 生物（后接 C 或 D、阶段、`_`、行）：1＝现在有这个症状（需求 731） |
| `OW_TAINT_LOST` `OW_TAINT_SPELL_` | 生物：越过重度失去角色（1 肉体、2 精神）；后接法术名：今天已受过这个净化法术（需求 731） |
| `OW_ON_TAINT_SYMPTOM` `OW_ON_TAINT_LOST` | 事件：症状定型（KIND、STAGE、ROW）；越过重度（KIND）（需求 731） |
| `OW_LEGEND_BACK` `OW_LEGEND_TRIAL` `OW_LEGEND_TRIAL_DAY_` | 角色：从哪里出发；进行中的试炼（地点｜步｜对手）；后接地点：失败是第几天（需求 763） |
| `OW_LEGEND_SCENE_` `OW_LEGEND_ENTRY` `OW_LEGEND_CHAMPION` | 引擎场景区域的标签前缀；入口路点标签；决斗对手的标签（需求 763） |
| `OW_LEGEND_TRAVEL` | 模块整数 -1：不许从手册前往传说地点（需求 763） |
| `OW_ON_FIRE_OUT` | 事件：场景火熄灭（事件资料 CAUSE＝water／fuel／script，需求 735） |
| `OW_GAZE_SCRIPT`、`OW_GAZE_FEET` | 生物：凝视脚本与范围（尺，默认 30）；脚本空＝没有凝视（需求 771） |
| `OW_GAZE_TARGET` | 生物（对象）：凝视脚本里这次要豁免的生物（需求 771） |
| `OW_GAZE_GUARD` | 生物：0 照常看、1 移开视线、2 闭眼（需求 771） |
| `OW_AURA_OFF_` | 生物整数前缀，后接灵光 Label 大写：大于 0＝按住这个灵光（需求 780） |
| `OW_BLOOD_HOUR` | 生物字串（引擎写）：这一小时开始的日历毫秒|已吸的体质点（需求 780） |
| `OW_WATCHED` | 生物（对象）：守护对象（需求 780） |
| `OW_SOUL_DEFENSE` | 生物整数 1：自带精魂与魂能容器 `SoulDefense`（需求 780） |
| `OW_KEEP_REST` | 效果标签前缀：休息不掉、仍可解除（需求 780） |
| `OW_LYCAN_INFECTED` | 生物字串：被咬时的模组日历毫秒，试过颠茄后接 `|1`（需求 767） |
| `OW_NO_ARCANE_UNTIL` | 生物：游戏日历第几小时之后才能再恢复奥术（梦魇术，需求 734） |
| `OW_OWNED_BY` | 物品：穿戴过它或带过它又离手的生物（联系物里的“所有物”，需求 734） |
| `OW_LINK_` | 物品整数，后接生物的标签／名字：脚本指定的联系物种类（需求 734） |
| `OW_SOUL_BIND` | 困魂放在宝石上的效果第四个字符串的开头（接竖线、尸体物件号） |
| `OW_ENERGY_DICE` | 能量伤害骰增减效果第四个字符串的开头（接竖线、骰数、竖线、距离；接口 224） |
| `OW_FORBID` | 禁类动作效果第四个字符串的开头（接位元，需求 597，`OW_EffectForbidActions`）；脚本别自己写，用函数 |
| `OW_MINIMIZE_NEXT` | 下一个可变效果取最小的效果第四个字符串（接口 236） |
| `OW_TEMP_ITEM` | 暂时存在的物品身上效果第四个字符串的开头（接竖线、离身秒数；接口 225） |
| `OW_TEMP_OFF` | 暂时存在的物品：引擎记脱下次数（离身计时用） |
| `OW_UNDEAD_TRAITS` | 不死特性效果第四个字符串的开头（接竖线、部分的数字；接口 222） |
| `OW_RulesOnly` | `feat.2da` 的栏（接口 232）：空＝两套规则都能选，`PNP`＝只有 PnP 规则能选，`CLASSIC`＝只有经典规则能选（看模组变量 OW_RULES_CLASSIC）。建角、升级的专长选单不列另一套规则的，硬送会报先决条件不符；已经有的专长不移除 |
| `OW_MUTE_SOUNDS` | 消声效果第四个字符串（需求 642） |
| `OW_POLY_AS` | 照蓝图变形的变形效果第四个字符串开头（接竖线、蓝图；需求 642） |
| `OW_PSI_POOL`、`OW_PSI_POOL_MAX` | 物品整数：自带灵能点池的现有与上限（需求 650，灵冠、灵容） |
| `OW_PSI_POOL_FROM` | 生物物件变量：付费用的灵容（需求 650） |
| `OW_PSI_ATTUNED_BY`、`OW_PSI_ATTUNED` | 灵容上：同调对象、10 分钟过后为 1（需求 650） |
| `OW_ONCE_FX` | 持续期间用一次的加值效果第四个字符串的开头（接竖线、`save`、竖线、加值，或 `confirm`；接口 219）；`next|加值|豁免种类`＝下一次豁免（需求 624） |
| `OW_PSI_TEMP` | 暂时灵能点效果第四个字符串的开头（接竖线、规则 p 或 c、剩余点数、给时的 PRC 点数池、标签） |
| `OW_FORCED_SURGE` | 生物：强制狂野冲动的等级（接口 240；有值时每次显现都算狂野冲动） |
| `OW_PSI_SURGE` `OW_PSI_ENERVATED` | 引擎写给灵能脚本：这次显现的狂野冲动等级（没有＝0）、1＝心灵衰竭了（接口 240） |
| `PRC_PowerPoints` | PRC 的灵能点（经典规则；暂时灵能点加进这里） |
| `OW_PSI_PICK_` | 后接灵能的法术号：该灵能选定的 Value |
| `OW_PSI_STATIC_DC` `OW_PSI_STATIC_BY` | 抑能力场：意志豁免难度（整数）与来源（局部物件），见“灵能生物的负向等级、能量爪、坚定感知、抑能力场” |
| `OW_ON_VIEW_END` | 身体上的 NWNX 事件：观看结束（SENSOR、SUBJECT、REASON），见“远程观看与认识的生物” |
| `OW_VIEW_SENSOR` | 远程观看感应器的标签，也是它身上效果的标签 |
| `OW_ON_SCRY` | NWNX 事件：有人从远处窥视（接口 312），见“远程观看与认识的生物” |
| `OW_ON_VISIBLE_CHANGE` | NWNX 事件：有人造成可见的环境变化（需求 564 第 12 项），见版本表 485 |
| `OW_SCRY_WATCH` | 生物整数：这么多尺内有人窥视时它也收到事件 |
| `OW_SENSOR_SPELL` | 可解除的感应器身上效果的标签（接口 314） |
| `OW_ON_SENSOR_NOTICED` | 生物上的 NWNX 事件：察觉到一个感应器（SENSOR） |
| `OW_NOTICED_SENSOR` | 生物物件变量：最近察觉到的感应器；是正在观看的感应器时这个生物看得见它（接口 328） |
| `OW_RANGED_WIND` | 区域整数：只影响远程攻击的风（减值，-1 射不中），见“只影响远程的风” |
| `OW_WIND_ZONE_LENGTH` `OW_WIND_ZONE_NORMAL` `OW_MASSIVE_MISSILE` | 物件浮点（米）、整数；武器整数（需求 524，风墙）：风区是一道墙（长度，沿朝向）、风区只拦普通投射物、武器是巨石一类大型投射物（不被只拦普通投射物的风区拦）。见“只影响远程的风” |
| `OW_WIND_ZONE` `OW_WIND_ZONE_RADIUS` | 物件整数、浮点（米）：射击直线穿过的风区（接口 327），见“只影响远程的风” |
| `OW_WIND_SIZE` `OW_WIND_BLOWN` | 生物整数：风当它小几级体型；非 0＝强风以上一律吹走（接口 323），见“风对生物” |
| `OW_LINK_CREATURE` | 物品字符串：关联的生物（接口 319） |
| `OW_LINK_KIND` | 物品整数：关联种类 1 画像、2 私人物品、3 身体部分 |
| `OW_PSI_` | 前缀：身体上以它开头的局部整数（灵能设定）照抄到远程观看的感应器上 |
| `OW_KNOWN` `OW_KNOWN_` `OW_KNOWN_PICK` | 生物：认识的生物个数、各项（`物件号|标签|名字`）、选中的序号＋1 |
| `OW_PSI_BONUS` | 生物变量：额外的灵能点上限 |
| `OW_PSIONIC` | 生物变量：非 0＝算灵能生物 |
| `OW_PSI_AS_CLASS` | 生物变量：视为哪个显能职业（classes.2da 行号＋1） |
| `OW_PSI_AS_LEVEL` | 生物变量：视为该职业几级 |
| `OW_PSI_AS_POWERS` | 生物变量，字符串：视为该职业时会的灵能，`法术号[:位阶]` 用逗号隔开 |
| `OW_SPELLPICK_` | 生物，字符串：后接职业行号＝从表外学到、算进这个职业表的法术，`法术号:环` 用空格隔开（引擎写） |
| `OW_EXTRASLOT_` | 生物，字符串：后接职业行号＝选给这个职业的额外法术位的环，用空格隔开（引擎写） |
| `OW_EXTRASLOT_FOR_` | 生物：后接给额外法术位的职业行号＝固定给哪个职业（引擎写） |
| `OW_EXTRASLOTF_` | 生物，字符串：后接职业行号＝专长专属额外法术位（需求 402，`fork_extraslot` 的 `Feat`＋`OnlyFeatSpells`），每项写成“职业等级:专长行”，用空格隔开（引擎写，降级时收回） |
| `OW_NULLFIELD` | 物件或区域：1 魔法、2 灵能、3 两者失效的场。由 `NullField` 写；区域上设＝整个区域 |
| `OW_NULLFIELD_FEET` | 物件，浮点：场的半径（尺，没设为 10） |
| `OW_NULLFIELD_SEPARATE` | 模块：1＝魔法场只挡魔法、灵能场只挡灵能 |
| `OW_NULLFIELD_SUPPRESS` | 物件或区域整数 1：这个场也压制已有的效果、让召唤生物暂时消失；场内用不了 fork_supernat 列的能力，变形暂停，地上的区域效果对场内的东西暂停（接口 321） |
| `OW_NULLCONE` | 物件：1 魔法、2 灵能、3 两者失效的锥形场，朝物件面前。由 `NullCone`、`CentralEye` 写 |
| `OW_NULLCONE_FEET` | 物件，浮点：锥的长度（尺，没设为 150） |
| `OW_NO_CENTRAL_EYE` | 生物：1＝主眼已献出，`CentralEye` 开不了 |
| `OW_STALK_` | 生物，后面接眼的编号 0–9：1＝这只眼是法术柄。由 `Stalk` 写 |
| `OW_STALK_SANG` | 生物：1＝本轮用法术柄唱过法术（只读；用 OW_GetStalkSang 问才会过期）；唱了法术的那一轮，该生物也不能说话（SpeakString、ActionSpeakString、玩家的说话、低语、喊话频道都被拦下；队伍、私聊、DM 频道不算），只 PnP（需求 182）。 |
| `OW_ON_EYE_RAY` | NWNX 事件，对象＝生物：RAY、SPELL_ID、TARGET；跳过＝不射 |
| `OW_SR_GLOW` | 生物：1＝吸收型法术抗力刚挡下法术、正在发光（见“吸收型法术抗力”） |
| `OW_SR_ABSORB` | 生物：被挡下的法术环数 |
| `OW_ON_SR_GLOW` | NWNX 事件，对象＝生物：SPELL_LEVEL、CASTER |
| `OW_GRAFTS` | 生物，字符串：身上的移植体行号，逗号分隔（由 Graft 系列函数写；进存档） |
| `OW_GRAFT_FEATS_` | 生物，字符串，后面接移植体行号：那件移植体给的专长（内部） |
| `OW_GRAFT_KNOW_` | 生物，整数，后面接 fork_grafttype 的 Label（大写）：≠0＝会做这一类移植体，不看种族 |
| `OW_GRAFT_XP` | 生物：专用经验池剩余（用 OW_GraftPool 读，才会在升级后重填） |
| `OW_GRAFT_XP_LEVELS` | 生物：经验池上次填满时的职业等级记号（内部） |
| `OW_GRAFT_JOB` | 制造者：进行中的工作（行号＋1；负数＝拆除） |
| `OW_GRAFT_JOB_ON` | 制造者，对象变量：那件工作的接受者（没有＝自己） |
| `OW_GRAFT_JOB_DUE` | 制造者，字符串：正坐着的这一次做完的日历毫秒（没坐着就没有） |
| `OW_GRAFT_JOB_LEFT` | 制造者：还剩几游戏小时的工 |
| `OW_GRAFT_JOB_NEXT` | 制造者，字符串：下一次最早能坐下的日历毫秒 |
| `OW_GRAFT_JOB_IDLE` | 制造者，字符串：没做完的移植体死掉的日历毫秒（类别 IdleDays） |
| `OW_GRAFT_JOB_XP` | 制造者：装上时才付的经验（类别 OneDay） |
| `OW_GRAFT_JOB_SPARE` | 制造者：1＝这件工作用的是拆下的备用移植体 |
| `OW_GRAFT_SPARE_` | 动手的人，字符串，后面接移植体行号：备用移植体的期限（日历毫秒） |
| `OW_GRAFT_WITHER_` | 接受者，字符串，后面接移植体行号：脱落的日历毫秒 |
| `OW_GRAFT_WITHERING` | 接受者：身上有几件正在脱落的（内部） |
| `OW_GRAFT_HOST_` | 生物，整数，后面接 fork_grafttype 的 Label（大写）：≠0＝是这一类合适的身体（类别 Host＝1 时才看） |
| `OW_GRAFT_LAB` | 区域，整数：≠0＝这里可以制造、拆除 Lab＝1 的类别 |
| `OW_GRAFT_UNFIT` | 生物，整数：≠0＝任何有 NotRaces 或 Host 的类别都不合适（模组标，例如虚体） |
| `OW_GRAFT_EVENT` | 接受者：移植体脚本跑的时候 1＝装上、2＝拆下 |
| `OW_GRAFT_ROW` | 接受者：移植体脚本跑的时候＝行号 |
| `OW_ON_GRAFT` | NWNX 事件：对象＝接受者 GRAFT、EVENT（1 装上、2 拆下或脱落）、MAKER、WITHERED；对象＝制造者 EVENT 3 工作被打断、4 没做完的死了 |
| `OW_ON_NULL_FIELD` | NWNX 事件，对象＝生物：KIND（1 魔法、2 灵能）、WAS（之前在不在）、ENTERED（1 进入、0 离开） |
| `OW_PLACES` | 生物：记住的地点个数 |
| `OW_PLACE_` | 生物，字符串：后接序号（0 起）＝一个地点 `区域标签\|x\|y\|z\|朝向\|名字` |
| `OW_PLACE_PICK` | 生物：选中的地点序号＋1，0＝没选 |
| `OW_PLACES_AUTO` | 模块：1＝玩家角色进区域时自动记下 |
| `OW_FOREIGN_DC` `OW_DOC` | 物品：异文难度；可伪造的文件 |
| `OW_FORGED` `OW_FORGERY_CHECK` `OW_DECIPHERED_` | 物品：伪造品与伪造检定；生物：后接物品标签＝已解读 |
| `OW_TERRAIN` | 区域或触发区，字符串：地形种类（`none` 也算回答） |
| `OW_GROUND_KIND` | 区域或触发区，字符串（需求 393）：这片难行地面的名字（如 Rubble 碎石），`fork_feat_terrain` 的 Terrain 栏填同名就能无视它。碎石地形那条线落地时设这个 |
| `OW_DIFFICULT` | 区域或触发区：1 困难地形、2 极难；触发区 −1＝困难地形里的小路 |
| `OW_COLD` `OW_HEAT` | 区域或触发区：1–3 寒冷、炎热的程度；触发区 −1＝有遮蔽 |
| `OW_NO_AIR` | 区域：非 0＝没有空气。里面要呼吸的活物先憋气（体质×2 轮，`racialtypes.2da` `ForkPnpBreath` 可改倍数），之后每轮体质检定 DC 10、每轮 +1，失败依次 0 生命、−1、死亡；能在水下呼吸也没用 |
| `OW_BOUNDS_X` `OW_BOUNDS_Y` `OW_BOUNDS_R` | 区域（浮点）：圆形可走界线的圆心与半径（米），`AreaBounds` 写；脚本直接改也行，半秒内生效 |
| `OW_BOUNDS_EDGE` | 区域（字符串，需求 430 选配）：可走界线的画法，void＝虚空墙，其他或没设＝雾墙。引擎在玩家进区域时、界线出现、消失或圆心半径变 0.5 米以上时单发通知 area-bounds（`bounds` 一项，格式同通知 zones 的一圈，id 为 0、tag 为 bounds，没有界线＝null），客户端可画边界 |
| `OW_TRAP_BREAK` | 生物整数（DS-01，只 PnP）：1＝能像破陷阱者那样用近战攻击解除机械陷阱（给没有 fork_variant 变体的内容或脚本用），见函数 TrapBreak |
| `OW_TRAP_ATTACK` `OW_TRAP_HIT` `OW_BREAK_DC` | 陷阱／门／容器物件整数（只 PnP，145）：`OW_TRAP_ATTACK` 陷阱的攻击加值（设了，陷阱触发时就掷攻击；没设看 traps.2da 选填列 `ForkAttack`）；`OW_TRAP_HIT` 引擎写的上次攻击结果（1 命中、0 没中）；`OW_BREAK_DC` 门或容器被力量检定撞开的 DC（没设按硬度）。见函数 TrapAttack、ForceOpen |
| `OW_WEAPON_MODE` | 物品整数（只 PnP，需求 480 补）：`fork_weapons` 里写了 `或` 的武器，持用者用哪一个（0 第一个、1 第二个，没设取最后一个）；见 `ForkWeaponStats` |
| `OW_INERT` | 效果标签（需求 485，只 PnP）：`fork_heal` 的 INERT 行的世界生物，生命 −1 到 −9 时挂的麻痹效果；治疗到 0 以上或休息就拿掉。脚本不要自己设，要判断是否 inert 就查有没有这个标签的效果 |
| `OW_DR` | 生物字串（需求 440，只 PnP）：自带伤害减免，`数量/克服条件`，多条用 `;` 隔开，取没被克服的里最大的一条。克服条件同 fork_reduction 的 Bypass：`magic`、`epic`、`good`、`evil`、`lawful`、`chaotic`、`silver`、`coldiron`、`adamantine`、`bludgeoning`、`piercing`、`slashing`，`+` 是都要、`\|` 是任一，`-` 是什么都克服不了；例 `10/adamantine+bludgeoning`、`20/piercing\|slashing`、`10/evil`。法术伤害不受它拦。经典规则不读 |
| `OW_SPELL_IMMUNE` `OW_SPELL_IMMUNE_EXC` | 生物整数与字串（需求 440、438，只 PnP，魔像的魔法免疫）：整数非 0＝免疫一切要做法术抗力检查的法术（脚本调 `MyResistSpell` 的那条路径，超自然与类法术能力同样走那条）；字串＝例外的法术编号（spells.2da 行，逗号隔开），这些照常生效，由法术脚本自己做魔像的特殊效果（加速、缓速、治疗、伤害）。不改变现有的法术免疫效果 |
| `OW_GRISGOL_SPELLS` `OW_GRISGOL` `OW_GRISGOL_PARALYSIS` | 生物（需求 438，卷匣魔像，只 PnP）：字串＝它的类法术能力的法术编号（逗号隔开，0–9 环各一）；整数 1＝即使没有法术也是卷匣魔像。是卷匣魔像的生物被近战打中时：不是穿刺的武器引出窒息之尘（攻击者周围 10 尺内生物强韧 DC 23，失败受 1d4 体质伤害，再一次强韧 DC 23，失败感染胶质症）；挥击（钝击武器或徒手）者反射 DC 19 失败就被麻痹（效果标签是第三个名字，永久，要解除麻痹的法术才能解）；徒手或天生武器的攻击者受 1d8+5 负能量（意志 DC 19 减半，亡灵与构装不受）。没做：抹消术、秘密文页的特殊反应，被摧毁后卷轴的疯狂诅咒 |
| `OW_SLA_DC_HALF` | 生物整数（需求 438，只 PnP）：大于 0＝它所有类法术能力的豁免 DC 是 10＋法术环数的一半，不加属性调整值（像魔法物品那样）；`Grisgol` 会设 |
| `OW_GOLEM_HEAP` `OW_GOLEM` `OW_DISASSEMBLE` `OW_DISASSEMBLED` `OW_DISASSEMBLE_DAY` | 生物（需求 440，只 PnP）：OW_GOLEM＝1 的生物，引擎每秒替它做：自动喷吐、狂暴、绳索旋风（见下面几行）。OW_DISASSEMBLE＝1 才能 `Disassemble`；引擎写 OW_DISASSEMBLED（1＝在绳堆里）与 OW_DISASSEMBLE_DAY（上次用的游戏日）；OW_GOLEM_HEAP 是绳堆效果的标签 |
| `OW_ACID_TOUCH` `OW_STICKY` `OW_RUPTURE` `OW_RUPTURE_BREATH` `OW_DEATH_BREATH` | 生物（需求 440，魔像被近战打中时，不要 OW_GOLEM）：字串 OW_ACID_TOUCH（骰子，如 `2d6`）＝徒手或天生武器的攻击者受这么多强酸；整数 OW_STICKY（反射 DC）＝攻击者反射失败：武器粘在魔像身上，掉在它脚边，天生武器的攻击者陷入被擒抱；整数 OW_RUPTURE（伤害门槛）＋字串 OW_RUPTURE_BREATH（fork_breath 的 Label）＝一击伤害不低于门槛就免费爆一次那一行；字串 OW_DEATH_BREATH（Label）＝它死时爆一次 |
| `OW_AUTO_BREATH` `OW_BERSERK` `OW_BERSERKING` `OW_BERSERK_PCT` `OW_ROPE_WHIRL` `OW_GARROTE` | 生物（需求 440，OW_GOLEM＝1 才有自己动的）：字串 OW_AUTO_BREATH（fork_breath 的 Label）＝战斗中目标在射程里就自己喷（受那一行的冷却管）；整数 OW_BERSERK＝1：战斗中每 6 秒狂暴机率加 1%（OW_BERSERK_PCT，引擎写），掷中后写 OW_BERSERKING＝1，之后攻击离它最近的生物，友军也打，没有办法恢复；整数 OW_ROPE_WHIRL＝1：每 1d4 轮，10 尺内有敌人就对每个敌人挥击一次；整数 OW_GARROTE（强韧 DC）：它擒抱的对手，擒抱伤害检定赢 10 以上，活物强韧失败眩晕 1 轮 |
| `OW_SLA_DC_FIXED` | 生物整数（需求 440，只 PnP）：大于 0＝它所有类法术能力的豁免 DC 就是这个数（蛛网魔像的蛛网 DC 13） |
| `OW_NO_NATURAL` `OW_NO_BREATH` `OW_NO_FLY` | 生物整数（需求 446，只 PnP；`fork_form` 的 Specials 写 `OW_NO_NATURAL;OW_NO_BREATH;OW_NO_FLY`，形态结束时引擎自己清掉）：1＝不用自己的天生武器（生物武器栏的爪、咬等；形态自己 Natural 栏给的不受影响）、不能喷吐（喷吐函数回 −4）、不能飞（高度算 0，原来的飞行高度变量不动，恢复后继续飞）。真龙变成人形或动物形时用：属性值与生命值是 keep 模式本来就留着的 |
| `OW_CLOUD_WALK` | 生物整数（需求 446 补，只 PnP；类 `ForkCloudWalk`）：1＝踩着云雾走。在云雾类区域效果里不算“在里面”，也站得上去（见版本表 53）。vfx_persistent.2da 选填栏 Cloud 标哪些行是云雾。可用 `fork_form` 的 Specials 写。 |
| `OW_HIT_ABILITY` `OW_PRISM_TOUCH` `OW_BLIND_AURA` | 生物（需求 440，只 PnP）：字串 OW_HIT_ABILITY，如 `Cha:1d6:Will:16`（属性、骰子或数字、豁免、DC）＝它的近战伤害命中后，被打的生物（不是亡灵、构装）豁免失败受那个属性伤害（深黯魔像的悲哀之触；毒素咬用 `Str:1d6:Fort:15`，每一击都算，不分咬或爪）。整数 OW_PRISM_TOUCH（豁免 DC）＝虹光之触：它命中的、或徒手打中它的生物，d8 随机一色：红火 5d6、橙酸 5d6、黄电 5d6、绿 10d6（强韧减半）、蓝冷 5d6、靛永久困惑（意志无效）、紫音波 5d6、白力场 5d6。字串 OW_BLIND_AURA，如 `20:8:2d4`（尺：生命骰上限：轮数）＝OW_GOLEM＝1 的它，这范围内生命骰不高于上限的生物靠近时失明那么久，不能豁免，每次靠近一回（虹光躯体）。吞噬用现成的 OW_SWALLOW，绝望音波用现成的 fork_aura（给魔像一个专长、AoE 脚本给 −2）。引擎没做：泥土魔像喷吐留下的油腻、吞噬的窒息 |
| `OW_PHYLACTERY` | 物品整数（需求 438，卷匣魔像，只 PnP）：= 1 的物品算巫妖的命匣；造卷匣魔像时要有一件，造好后用掉。 |
| `OW_ZONES` `OW_ZONE_NEXT` | 区域：圈（需求 430，`ZoneCreate`）。`OW_ZONES` 字符串，用 `;` 隔开，每个圈 `编号,x,y,半径,开,标签,起始半径,起始游戏小时,每天长,长到,到顶后每天长`（米；开＝1 表示边界打开；标签里的 `,` `;` `%` 转义成 `%2C` `%3B` `%25`；起始半径 >0 才在长大）；`OW_ZONE_NEXT` 整数，下一个圈编号用到哪（编号不重用）。引擎写，不要直接改；读不懂的条目当作没有 |
| `OW_ZONE_TURN` `OW_ZONE_NO_UNDEAD` | 圈整数（用 `ZoneSetInt`，需求 432 第 6 项，只 PnP）：`OW_ZONE_TURN`＝站在圈里的转死灵者的检定修正（圣化 Hallow ＋4、亵渎 Desecrate −4，多圈取最大正值加最小负值）；转死灵与命令死灵（驱散检定里算的「斥退」方向）取相反数；与原有的 `HallowTurn` 生物变量相加。`OW_ZONE_NO_UNDEAD`＝1：引擎不读，只给 P 的造死灵脚本用 `ZoneMark` 问「不死不能在此转化」 |
| `OW_ZONE_WATER` | 圈（浮点，用 `ZoneSetFloat`）：圈内水面升高多少尺，负＝降低。引擎把它做成圈那个圆上的一块 `WaterLevel`，圈长大时重做 |
| `OW_ZONE_SUN_FOG` `OW_ZONE_MOON_FOG` `OW_ZONE_SKYBOX` `OW_ZONE_WEATHER` `OW_ZONE_MUSIC_DAY` `OW_ZONE_MUSIC_NIGHT` `OW_ZONE_MUSIC_BATTLE`、字符串 `OW_ZONE_EDGE`（"void"＝客户端画虚空墙，其他或没设＝雾墙） | 圈（整数，用 `ZoneSetInt`；设了才算）：只在圈里生效的雾量（0–255）、天空盒（skyboxes.2da 行）、天气（0 晴 1 雨 2 雪）、背景音乐（ambientmusic.2da 行）。玩家走进圈时引擎单发他一人 `area-fog`、`area-skybox`、`weather`、`area-audio`（同 `NWNX_Player` 的 `UpdateFogAmount` 等），走出（或圈被拿走）时再单发区域本来的值。整个场景就用现有的区域接口（`SetFogAmount`、`SetSkyBox`、`SetWeather`、`MusicBackgroundChangeDay` 等），不必用圈。区域自己后来又改了这些时，圈里的人要走出再走进才换回圈的值 |
| `OW_ZONE_AMBIENT` `OW_ZONE_DIFFUSE` `OW_ZONE_SUN_FOG_COLOR` `OW_ZONE_MOON_FOG_COLOR`、字符串 `OW_ZONE_SUN_DIR` `OW_ZONE_MOON_DIR` | 圈整数（用 `ZoneSetInt`，需求 430 选配，0xRRGGBB，设了才算）：圈里的环境光色、漫射光色、日雾色、月雾色；字符串（用 `ZoneSetString`，`x,y,z`）：日光、月光的方向。玩家走进圈时引擎单发他一人渐变（1.5 秒）的 `area-light-color`（月环境、月漫射、日环境、日漫射各一条）、`fog-color`、`area-light-direction`，走出时发区域本来的值（光向只在区域自己设过时才还原）。区域自己后来又改了这些时，圈里的人要走出再走进才换回圈的值 |
| `OW_GROW_R0` `OW_GROW_RATE` `OW_GROW_CAP` `OW_GROW_SLOW` `OW_GROW_H0` `OW_GROW_EDGE` | 区域：随日历长大的可走界线（需求 167，`AreaGrowth`、`OW_AreaGrowth`）。R0（浮点）＝上次定下的半径（米），RATE＝每天长几米，CAP＝长到多大为止，SLOW＝到顶之后每天长几米，H0（整数）＝从哪一游戏小时起算，EDGE（整数）＝1 表示已长到区域最近的一边。由 `AreaGrowth` 写，每 5 秒与读档时按日历算出半径写进 `OW_BOUNDS_R`；不要直接改，用 `OW_AreaGrowth`／`OW_AreaGrowthExtend` |
| `OW_GROUND` | 区域（字符串）：脚本划的难行地块，`GroundPatch` 写。用 `;` 隔开，每块 `编号,c,x,y,半径,等级` 或 `编号,r,x0,y0,x1,y1,等级`（米）。读不懂的条目当作没有。 |
| `OW_HEIGHT` | 触发区（浮点，米）：这片地面比行走网格高（正）或低（负）几米，影响视线与掩蔽，只在桌面规则下（需求 146）。地块盖过触发区 |
| `OW_HEIGHTS` | 区域（字符串）：脚本抬高或挖低的地块，`HeightPatch` 写。用 `;` 隔开，每块 `编号,c,x,y,半径,高度` 或 `编号,r,x0,y0,x1,y1,高度`（米）。读不懂的条目当作没有 |
| `OW_GROW_NEXT` `OW_GROW_TERRAIN` `OW_GROW_OF` | 区域（需求 167）：`OW_GROW_NEXT`（整数）＝1 让长大的区域长到最近的边时接出新区域；`OW_GROW_TERRAIN`（字符串）＝新块用的地形名（`AreaInstancing.CreateTerrain`），脚本（创世术那条线）设；`OW_GROW_OF`（字符串）＝引擎写在新块上，记它属于哪个区域，取消生长时一起清掉，不要自己改
| `OW_WB_OFF` | 物品，整数（需求 201）：1＝这件物品的水下呼吸暂时失效（`fork_waterbreath` 的 `Item` 行），脚本照口令设、解除时清 |
| `OW_GROUND_HEIGHT` | 区域字符串（需求 146，`OpenWinter.RaiseGround`）：升高或降低、**影响走路、寻路和站的高度**的地块（`OW_HEIGHTS` 只影响视线与掩蔽，两份各管各的、名字不冲突），"编号,c,x,y,半径,米" 或 "编号,r,x0,y0,x1,y1,米"，用 ; 隔开，随存档；重叠相加 |
| `OW_WATER` | 区域（字符串）：脚本升降的水位，`WaterLevel` 写。用 `;` 隔开，每块 `编号,c,x,y,半径,尺` 或 `编号,r,x0,y0,x1,y1,尺`（米、尺）。读不懂的条目当作没有 |
| `OW_WATER_DEPTH` | 区域（浮点，尺）：这个区域的水有多深（`WaterLevel` 降水时算水会不会干），没设或不是正数＝10 |
| `OW_UI_ARG` | 生物（整数）：面板里选的数值。客户端 `use-feat` 带 `arg` 时引擎写在使用者身上，专长脚本读完自己清掉（需求 50）。 |
| `OW_AFTER_BONUS` `OW_AFTER_KINDS` `OW_AFTER_TEXT` | 生物：留到掷骰之后才用的一次性加值（需求 76，只在桌面规则下）。`OW_AFTER_BONUS` 整数 N；`OW_AFTER_KINDS` 位：1 攻击检定（含接触攻击）、2 豁免、4 先攻；`OW_AFTER_TEXT` 字符串＝用掉时给玩家的一行（没写用通用句）。攻击、豁免**失败、而且再加 N 就成功**时自动用掉并改判成功；加了也不够、或骰出自然 1，不用掉。先攻是掷的时候直接加并用掉（同一次进入战斗的显示与回合顺序拿到同一个数）。用掉后三个变量清掉。引擎不分加值类型：与别的洞察加值不叠加要由脚本自己把关。 |
| `OW_SKILL_ONCE` `OW_SKILL_ONCE_SKILLS` `OW_SKILL_ONCE_TEXT` | 生物：掷骰前宣告、下一次技能检定的一次性加值（需求 76）。`OW_SKILL_ONCE` 整数 N；`OW_SKILL_ONCE_SKILLS` 字符串＝逗号隔开的技能编号（"7,14"；空＝任何技能），不在名单里的检定不动它；`OW_SKILL_ONCE_TEXT` 同上。取 20 的检定与不给反馈的检定不用。 |
| `OW_CHECK_ONCE` `OW_CHECK_ONCE_ABILITIES` `OW_CHECK_ONCE_TEXT` | 生物：掷骰前宣告、下一次属性检定的一次性加值（需求 64，只在桌面规则下）。`OW_CHECK_ONCE` 整数 N；`OW_CHECK_ONCE_ABILITIES` 字符串＝逗号隔开的属性编号（"0,2"＝力量、体质；空＝任何属性），不在名单里的检定不动它；`OW_CHECK_ONCE_TEXT` 同上。真的掷骰的那次才用掉：绊摔／冲撞／冲越的对抗检定、憋气的体质检定、脚本以 `OW_AbilityCheckBonus(…, TRUE)` 问的那次；先攻用 `OW_AFTER_KINDS` 的 4。用掉后 `OW_ONCE_USED`＝16。 |
| `OW_ONCE_USED` `OW_ONCE_SCRIPT` | 生物：上面两种加值用掉时，引擎把种类（1 攻击、2 豁免、4 先攻、8 技能、16 属性检定）写进 `OW_ONCE_USED`，并以该生物为执行者跑 `OW_ONCE_SCRIPT`（字符串，脚本名；用来扣当天次数）。 |
| `OW_LUCK_POOL` `OW_LUCK_SPEND` `OW_LUCK_KINDS` `OW_LUCK_USED` `OW_LUCK_SCRIPT` | 生物：幸运池（需求 100，窃运者；只在 PnP，经典不动）。`OW_LUCK_POOL`＝池里的点数（脚本加、脚本管上限与 1 分钟消失）。掷骰前宣告：`OW_LUCK_SPEND`＝这次投几点，`OW_LUCK_KINDS`＝用在哪种（位同需求 76：1 攻击含接触攻击、2 豁免、8 技能、16 属性检定；0＝任何一种）。下一次那种检定加上 min(宣告, 池) 的值并从池里扣掉；宣告用掉（池空也用掉、加 0）。用掉时引擎把种类写进 `OW_LUCK_USED`，并以该生物为执行者跑 `OW_LUCK_SCRIPT`（脚本名）。跟需求 76 的 `OW_AFTER_BONUS`（失败后才加的洞察）各算各的，可以同一次都用 |
| `OW_LUCKY_DICE` `OW_DICE_SCRIPT` `OW_DICE_ROLLED` `OW_DICE_REROLL_MAX` `OW_DICE_REROLL` | 施法者：幸运魔法（需求 100，只在 PnP）。`OW_LUCKY_DICE`＝K：这个生物的法术脚本（法术事件里，或它造的区域效果的脚本）每次 d2–d12 掷 n 颗，可重掷其中 max(1, n÷K) 颗，接受新值（更差也照用）。没写脚本时引擎挑点数最小的几颗。写了 `OW_DICE_SCRIPT`（脚本名）就由它挑：引擎先把每颗点数写进 `OW_DICE_ROLLED`（"3;1;6"）、可重掷几颗写进 `OW_DICE_REROLL_MAX`，以施法者为执行者跑脚本，脚本把要重掷的第几颗（从 1 起）写进 `OW_DICE_REROLL`（"2;3"；空＝不重掷，超过的略过）。d20、d100 不算。法术一个目标掷一次时每次各算 |
| `OW_FATE` `OW_FATE_KINDS` `OW_FATE_WHEN` `OW_FATE_COST` `OW_FATE_SCRIPT` `OW_FATE_ASK` `OW_FATE_AMOUNT` `OW_FATE_VERSUS` `OW_FATE_USE` `OW_FATE_USED` `OW_FATE_SAVE_USE` `OW_FATE_SAVE_MISS` `OW_FATE_SAVE_DC` | 生物：命运之证（需求 100，只在 PnP）。`OW_FATE`＝剩几次（脚本每天补）；`OW_FATE_KINDS` 位：1＝打中自己的攻击，在伤害算出后、套用前叫攻击者重掷（从攻击检定重来：重击、伤害重算；隐蔽、招架不重来；接触攻击伤害未知当 0），2＝自己失败的豁免重掷。`OW_FATE_WHEN`：0＝每次都自动用，1＝攻击只在这一击会让生命值降到 0 以下时用（豁免一律用），2＝只由脚本决定，3＝问玩家（只对有玩家控制、攻击那一类：这一击要落下时拿住 6 秒，通知 `fate-ask` {attacker, name, amount, seconds} 给他，他用请求 `fate-answer` {use} 回答；答用才扣次数并重掷，答不用或超时就照常落下；同时只问一次，豁免没法停下来问，照玩家的常设答案 `OW_FATE_SAVE_USE`：0 不用，没写或其他＝用；请求 `fate-save` {use, maxMiss, minDc} 设定；版本 228：`OW_FATE_SAVE_MISS`＝N（大于 0）只在这次豁免只差 N 点以内时才自动用，`OW_FATE_SAVE_DC`＝N（大于 0）只在豁免 DC 不小于 N 时才自动用，两个都不写＝不限，请求里没带的字段不改；`OW_FATE_SCRIPT` 仍可改最后的答案）。`OW_FATE_SCRIPT`（脚本名）有写时先跑：引擎写好 `OW_FATE_ASK`（1 攻击、2 豁免）、`OW_FATE_AMOUNT`（这一击的伤害或豁免 DC）、`OW_FATE_VERSUS`（物件：攻击者或豁免来源）与引擎的决定 `OW_FATE_USE`（1 用、0 不用），脚本可改 `OW_FATE_USE`。用了：`OW_FATE` 减 1，池扣 `OW_FATE_COST` 点（窃运者填 5）；不够就把池清空、`OW_FATE_USED`＝2（够＝1），由脚本给 −2 减值。重掷结果照用，更差也一样。同一颗骰只会问一次 |
| `OW_EXTRA_SWIFT` `OW_EXTRA_SWIFT_USED` | 生物（整数）：这一轮多几个迅捷动作（需求 76）。本轮迅捷动作已用时再用一个，就扣它并把 `OW_EXTRA_SWIFT_USED` 设 1；轮边界两个都清。引擎不分动作是不是纯心智：限制由给它的脚本自己把关。 |
| `OW_EXTRA_ATTACK` | 生物（整数）：每轮多几次攻击（需求 393，E19；只 PnP）。照加速、连发等额外攻击的算法排在一般攻击之后（迭代减值照额外攻击），可以是脚本、变体、专长按轮设的。经典规则不读 |
| `OW_BONUS_MANIFEST` `OW_POWER_THIS_ROUND` | 生物（整数）：前者由脚本设 1，本轮下一个异能不占动作（接口 282，见“灵能点、灵能集中、显现选项”）；后者是引擎记本轮已展现过异能。轮边界两个都清。只在 PnP |
| `OW_POWER_EXTRA` | 生物（整数）：本轮已用额外迅捷动作展现过异能（需求 599；轮边界清） |
| `OW_POWER_NORMAL` | 生物（整数）：本轮已用正常动作展现过异能（需求 599；轮边界清） |
| `OW_TEMPLE_IDENTIFY` | 生物（整数）＝1：这个 NPC 提供神殿代鉴定圣物（110 gp，本项目自定价，非原书规则）；要开选用规则 `TempleRelicIdentify`（PnpRule 68，默认关），经典规则无效。跟它对话打开页面。 |
| `OW_LAPSED_` | 引擎自己写（后接职业行号）：阵营不符而失去能力、等待赎罪术的职业（规则 ExClassAlignment）；脚本只读 |
| `OW_LAPSE_SEEN_` | 引擎自己写（后接职业行号）：这次堕落已经处理过（伙伴离开、已告知玩家）；脚本只读 |
| `fork_legacy_ability` | 2da 表：自制传古物品的能力清单 A–I（《传古武器》第 4 章），传古物品发掘页读 |
| `fork_legacy_cost` | 2da 表：自制传古物品的个人代价表 4-1～4-10 与三个仪式的价钱，传古物品发掘页读 |
| `OW_LEGCOST_TABLE` `OW_LEGCOST_ITEM` `OW_LEGCOST_OWNER` | 生物字符串：个人代价表号（4-1…）、传古物品的 UUID；物品字符串 `OW_LEGCOST_OWNER`＝付代价的角色 UUID（引擎写） |
| `OW_LEGCOST` `OW_LEGCOST_WHICH` `OW_LEGCOST_PAID` `OW_LEGCOST_STUCK` `OW_LEGCOST_ATK` `OW_LEGCOST_SAV` `OW_LEGCOST_ONE` `OW_LEGCOST_SKL` `OW_LEGCOST_CL` `OW_LEGCOST_ML` `OW_LEGCOST_HP` `OW_LEGCOST_PP` `OW_LEGCOST_SLOT` `OW_LEGCOST_SKU` `OW_LEGCOST_SK_` | 生物整数（引擎写，脚本只读）：单项豁免选哪个、已付到几级、哪一级付不出、攻击／全部豁免／单项豁免／技能／施法者等级／显能者等级减值、失去的生命与灵能点、各环法术位扣在哪个职业（行号＋1）、扣掉的未用技能点与各技能级数 |
| `fork_legacy_item` | 2da 表：固定传古物品的能力，一行一项（ItemTag、LegacyLevel 角色生命骰门槛、Ability＝`fork_legacy_ability` 行号），见「传古能力」 |
| `OW_LEG_N` `OW_LEG_A` `OW_LEG_L` `OW_LEG_P` | 物品整数（自制传古物品）：能力数；第 i 项（1 起）的能力行、解锁角色等级、制作时选的东西（技能／属性／能量种类，`OW_LEG_P<i>`） |
| `OW_LEG_SWAP` `OW_LEG_EXTRA` `OW_LEG_USED` `OW_LEG_HOLDER` | 物品上记持有者的变动（引擎写，脚本只读）：第 i 项换成的能力行＋1、多一次、本日已用；`OW_LEG_HOLDER` 字符串是这些变动属于谁，换人从原样开始 |
| `OW_LEG_CHN` `OW_LEG_CUR` `OW_LEG_EMP` `OW_LEG_QCK` `OW_LEG_EUSED` `OW_LEG_QUSED` `OW_LEG_SENT` `OW_LEG_AWAY` | 物品上记传古专长（引擎写，脚本只读）：第 i 项指定给引导／治愈／强效／瞬发；今天强效、瞬发用了几次；今天转移过；转移出去到何时 |
| `OW_LEG_LENT` `OW_LEG_LENT_N` `OW_LEG_LENT_CL` `OW_LEG_LENT_DC` `OW_LEG_LENT_UNTIL` | 接受传古转移的物品上（引擎写）：能力行＋1、剩余次数、施法者等级、豁免 DC、到期时间 |
| `OW_LEG_MASTER` `OW_LEG_MASTER_DAY` | 生物（引擎写）：传古大师持续到何时、今天用过 |
| `OW_LEG_FLAT` `OW_LEG_DARK` `OW_LEG_CONCEAL` `OW_LEG_FEATHER` `OW_LEG_NONDET` `OW_LEG_REGEN` `OW_LEG_REGEN_AT` `OW_LEG_REGEN_OLD` `OW_LEG_INSIGHT` | 生物（引擎写）：穿戴中的传古常驻能力（见「传古能力」）；INSIGHT＝所选种族行＋1 |
| `OW_LEG_SHOCK` `OW_LEG_SHOCK_DIE` `OW_LEG_SHOCK_PCT` `OW_LEG_PSIMETA` `OW_LEG_PSIMETA_MAX` `OW_LEG_PSIMETA_UNTIL` `OW_LEG_STORING` | 生物整数（引擎写）：待放的电击、待用的超灵专长、传古物品正等着存法术（还能存几环） |
| `OW_LEG_STORE_N` `OW_LEG_STORE_S` `OW_LEG_STORE_L` `OW_LEG_STORE_CL` `OW_LEG_STORE_DC` `OW_LEG_STORE_M` | 物品整数（引擎写）：储法的个数；第 i 个（1 起）的法术行＋1、环级、施法者等级、DC、超魔 |
| `OW_ONCE_ANY` | 生物整数（引擎写）：已备好的一次性加值是同一个，用掉一种就全清（传古片刻预知） |
| `OW_MINDREAD_WIS` `OW_MINDREAD_TAINT` `OW_TAINT` `OW_ON_TAINT` `OW_MIND_LOCKED` `OW_DC_INT` `OW_DC_NECROMANCY` `OW_DC_SLA` `OW_SECRET_CLOAK` `OW_CON_DAMAGE_HALF` | 生物整数与事件：见「模版的戒备（需求 719）」 |
| `OW_SOUL_SPEED` `OW_LIVING_SPELL_READY` `OW_LIVING_SPELL` `OW_LIVING_SPELL_CL` `OW_LIVING_SPELL_DC` `OW_LIVING_SPELL_META` `OW_LIVING_SPELL_UNTIL` | 生物变量：魂能速度、活化咒语，见「模版的戒备（需求 719）」 |
| `fork_mindread` | 2da 表（可没有）：列 Spell，另外算作读心／控心的法术 |
| `OW_LEG_XRAY` `OW_LEG_XRAY_ROUNDS` `OW_LEG_COMPANION` `OW_LEG_COMPANION_BACK` `OW_LEG_COMPANION_KIND` | 传古透视与长效伙伴（引擎写）：透视开着、今天看了几轮；伙伴的阶；倒下后可再召的游戏时间（后接阶）；物品上记的生物（后接能力序号） |
| `fork_legacy_companion` | 2da 表（可没有）：列 Tier（1／3／5）、ResRef，换掉引擎的长效伙伴名单 |
| `OW_LEGACY_CHANNEL` | 传古引导加值效果的标签（引擎写） |
| `OW_LEG_WIZ` `OW_LEGACY_DR` | 生物整数：传古巫术加倍的环级（位）；对远程减免效果的标签（引擎写） |
| `OW_LEGACY` | 引擎放在传古物品上的常驻物品属性的标签（引擎写，别手改） |
| `OW_ON_LEGACY` | 事件：启动一项 `Kind`＝SCRIPT 的传古能力（ROW 能力行、CODE 即 Param1、TARGET 目标对象） |
| `OW_EPIC_DESIGN_` | 引擎自己写（后接编号）：角色自己研发并保存的传奇法术设计（种子、要素与价钱）；脚本只读 |
| `OW_LEG_` | 引擎自己写（前缀）：自制传古物品记在物品／角色上的变量，放弃该传古物时按前缀清掉 |
| `OW_EPIC_OWN` | 效果标签：角色自己研发的传奇法术施放后挂的效果 |
| `OW_TS_SITE` | 试金石（Sandstorm 专长）：角色局部整数，目前连结的地点编号 1–6。 |
| `OW_TS_USES` | 试金石：高阶能力剩余次数。 |
| `OW_TS_BASEDAY` | 试金石：基础能力用过的日子。 |
| `OW_TS_HIGHDAY` | 试金石：高阶能力上次使用的日子（每周一次的地点用）。 |
| `OW_TS_LINKED` | 试金石：是否已付过第一次连结的费用（1 天、10 经验、250 金币）。 |
| `OW_TOUCHSTONE` | 试金石地点给的效果标签。 |
| `OW_EPIC_UNDEAD` | 自创传奇法术的死灵种子召起的亡灵随从的标签（Tag），用来数现有的随从。 |
| `OW_EPIC_BOOK` | 现成传奇法术照原书效果时用的效果标签。 |
| `OW_EPIC_BOOK_MINION` | 现成传奇法术召来的随从的标签（Tag）。 |
| `OW_EPIC_SAFETIME` | 传奇法术「避险时流」等着触发的效果标签（Tag）。 |
| `OW_EPIC_SAFE` | 「避险时流」触发后那一轮不受伤害的效果标签。 |
| `OW_EPIC_PERIPETY` | 「矢返」的效果标签，同名生物整数是还能反弹的次数。 |
| `OW_EPIC_KINETIC` | 「动能掌控」的效果标签，同名生物整数是已吸存的伤害。 |
| `OW_EPIC_REFLECT_MELEE` | 反射种子：还能把几次近战弹回去的效果标签。 |
| `OW_EPIC_REFLECT_RANGED` | 反射种子：远程的同上。 |
| `OW_EPIC_REFLECT_SPELL` | 反射种子：弹回一个不超过某环的法术（用掉即消失）。 |
| `OW_EPIC_REFLECT_ALWAYS` | 「传奇法术反射」：永久弹回 9 环以下法术。 |
| `OW_EPIC_WARD` | 结界种子：每轮先吸收若干伤害的效果标签。 |
| `OW_EPIC_HEDGE` | 结界种子：某一生物类型近战碰不到的效果标签。 |
| `OW_EPIC_COUNTER` | 「传奇反制术」预备在敌人身上的效果标签。 |
| `OW_EPIC_FIGMENT` | 幻象种子造出的幻影的标签（Tag），一受伤就消失。 |
| `OW_EPIC_DISMISS` | 带「可解除」因子的自创传奇法术效果标签；造出的物品与幻影上同名整数局部变量记施法者编号，解除时一并消失。 |
| `OW_EPIC_` | 自创传奇法术各护盾效果标签的共同前缀（效果整数第 6 格为 1 表示可解除）。 |
| `OW_EPIC_CONTINGENT` | 触发应变的自创传奇法术等待中的效果标签，效果字串是设计内容。 |
| `OW_FANG` | 魔牙术（照 3.5）效果标签前缀，后接「:加值:武器」。 |
| `OW_META` | 放下的持续区域效果上记范围类超魔（塑形、扩大）的标记前缀，存档用。 |
| `OW_LEG_DC` | 传古残片：研究的 DC（物品整数，默认 20） |
| `OW_LEG_KNOWN_` | 传古残片：该角色的研究进度（后接 uuid；1 认出、2 知仪式）；引擎写，脚本只读 |
| `OW_LEG_STUDIED_` | 传古残片：该角色研究失败时的加值（后接 uuid）；引擎写，脚本只读 |
| `OW_CAST` | 引擎内部：放下的区域效果上记着造出它的那次施法（效果标记前缀 `OW_CAST:`，存档用）；脚本不用 |
| `OW_RS_` | 符痕战士（系统 RUNESCARS）引擎自己写：身上各部位刻着的符痕法术（后接部位号）；脚本只读 |
| `OW_RS_CL_` | 同上：那个部位符痕的施法者等级 |
| `OW_RS_USED_` | 同上：那个部位的符痕已经用掉 |
| `OW_RS_P_` | 同上：存好的刻写配置里各部位的法术 |
| `OW_RS_PCL_` | 同上：配置里各部位的施法者等级 |
| `OW_RS_PICK_` | 同上：释放符痕时选的对象 |
| `OW_RS_ITEM_` | 同上：释放符痕时选的物品 |
| `OW_SPECIAL` | 物品（字符串）：特殊物品配方的标签（`lesserice`、`greaterice`、`cerulean1`…`cerulean5` 等）；制作系统写，`fork_deed` 的 `Craft` 事件读（需求 627） |
| `OW_HARMONIZE` | 生物（整数）：1 开始吟游音乐只花移动动作，2 开始与专注都是（需求 664） |
| `OW_TEMPLATE_FLYSTEP` | 生物（整数）：模版让飞行机动变动的级数（需求 663），引擎自己写 |
| `OW_SUNMOON_` | 生物，字符串：后接职业行号＿环＝日月法术位“槽,日法术,月法术”（需求 604，引擎写） |
| `OW_TRANSMEM` | 生物，字符串：转换记忆当天多出的法术位，休息时收回（需求 604，引擎写） |
| `OW_SCHISM` | 生物，整数：1＝心智分裂，每轮多一次次要心智展现异能（需求 668，脚本写） |
| `OW_SCHISM_USED` | 生物，整数：次要心智本轮已用（引擎写，轮末清） |
| `OW_SCHISM_MIND` | 生物，整数：次要心智正在展现，显能者等级 −6（引擎写） |
| `OW_LINKPOOL` | 生物，字符串：共享生命池的组名（需求 665，蓝图写） |
| `OW_HURL_RESREF` | 生物，字符串：被投掷生物的蓝图（需求 665，蓝图写） |
| `OW_HURL_COUNT` | 生物，整数：一次投几只，默认 6（需求 665） |
| `OW_HURL_SPENT` | 生物，整数：已投出、还没再生（引擎写） |
| `OW_HURL_OWNER` | 生物，对象：被投出的生物记投掷者（引擎写） |
| `OW_HURL_UNTIL` | 生物，浮点：被投出的生物到期的游戏时间（引擎写） |
| `OW_PLANARBURST` | 生物，整数：位面分离爆发的意志 DC（需求 665，蓝图写） |
| `OW_PLANARBURST_NEXT` | 生物，浮点：下次能爆发的游戏时间（引擎写） |
| `OW_DRAGON_LASTEPS` | 生物，整数：真龙已走过几个只加等级调整的步（需求 671，引擎写） |
| `OW_SUNLIT` | 生物，整数：吸血鬼已晒了一轮（引擎写） |
| `OW_RUNNING_WATER` | 区域，整数：1＝这里的水面是流水（需求 672，建模组者写） |
| `OW_IN_RUNNING_WATER` | 生物，整数：1＝正站在流水里（触发器写） |
| `OW_WARDED_BY` | 生物，对象：被谁用圣徽等逼退（引擎写） |
| `OW_WARDED_UNTIL` | 生物，浮点：逼退到什么游戏时间（引擎写） |
| `OW_SPAWN_MASTER` | 生物，对象：是谁的攻击给了它扩散模板（引擎写） |
| `OW_REBIRTH_NEVER` | 生物，整数：1＝彻底毁灭，不返魂（引擎写） |
| `OW_NATURAL_SAVEHALF` | 天生武器物品，整数：意志豁免伤害减半（引擎写） |
| `OW_ESSENTIA_TEMP` | 效果字符串标记：临时魂能点的效果（引擎用） |
| `OW_COMMAND` | 生物，字符串：正在执行的指令（需求 677，引擎写，脚本／AI 读） |
| `OW_COMMAND_KIND` | 生物，字符串：suggestion、lessergeas 或 geas（引擎写） |
| `OW_COMMAND_BY` | 生物，对象：下令者（引擎写） |
| `OW_COMMAND_DEFIED` | 生物，整数：1＝今天没有服从 |
| `OW_COMMAND_NEXT` | 生物，字符串：指使术下次结算的时钟毫秒（引擎写） |
| `OW_COMMAND_EFFECT` | 效果字符串标记：指令效果（引擎用） |
| `OW_COMMAND_PENALTY` | 效果标签：次级指使术的属性减值（引擎用） |
| `OW_ON_COMMAND` | NWNX 事件：下指令前后（数据 KIND TEXT BY，可跳过） |
| `OW_ON_COMMAND_END` | NWNX 事件：指令结束（数据 KIND TEXT BY） |
| `OW_TOUCH_WEAPON` | 物品，整数：1＝能量刃，接触攻击、只造成 `OW_TOUCH_DMG`（需求 684） |
| `OW_TOUCH_DMG` | 物品，字符串：`fire:1d8+5`，`;` 分隔多项 |
| `OW_SIZE_OWN` | int（引擎写）| 模版永久增加的体型级数（需求 685）|
| `OW_SIZE_OWNSCALE` | int（引擎写）| 上述增大的模型绘制比例（千分比）|
| `OW_TEMPLATE_SIZE_` | int（引擎写，后接模版标签）| 该模版实际增大的级数 |
| `OW_TEMPLATE_SIZEFROM_` | int（引擎写，后接模版标签）| 增大前的体型 |
| `OW_ALSO_RACE` | int（引擎写）| 1＝另兼算其他种族 |
| `OW_ALSO_RACE_` | int（引擎写，后接 racialtypes 行号）| 兼算该种族 |
| `OW_VISION_LOWLIGHT` | int | 1＝只有昏暗视觉（失去黑暗视觉；法术仍可给）|
| `OW_UNTRAINED_` | int（后接 skills 行号）| 非 0＝该技能可不受训使用 |
| `OW_ONATTACK_DTYPE` | int（脚本执行时）| 打中的物理伤害类型：1 钝击、2 穿刺、4 挥砍（需求 685）|
| `OW_GHOST_GEAR` | int（模版写）| 1＝虚体时装备与随身物也是虚体（需求 672）|
| `OW_WARD` | 物品 string | `holy`／`garlic`／`mirror`（`;` 分隔）：使用（独特力量）或手持（大蒜任一穿戴位）逼退有该弱点的生物 |
| `OW_VEHICLE` | 物品 string | `airship`／`galleon`／`rail`：元素载具（要有独特力量属性才能使用）|
| `OW_VEHICLE_PENDING` | object（引擎写）| 正在选目的地的载具物品 |
| `OW_WATER_ROUTE` | 区域 int／string | 元素帆船可停靠的港口 |
| `OW_RAIL_STATION` | 区域 int／string | 闪电列车车站 |
| `OW_MILES_X` | 区域 int | 大地图位置（英里），算旅行时间 |
| `OW_MILES_Y` | 区域 int | 同上 |
| `OW_VEHICLE_MILES` | 模块 int | 区域没标位置时的里程（缺省 100）|
| `OW_ON_SR_RESIST` | 事件（需求 696）：自身法术抗力挡下法术时在该生物上发出；`SPELL`、`SPELL_LEVEL`、`CASTER` |
| `OW_PP_BONUS` | 生物整数（需求 696）：职业与专长之外的额外灵能点，可由模版 `Locals` 给 |
| `OW_TOUCH_REACH` | 生物整数（需求 696）：接触法术可从这么多尺施放（超过 5 才有效） |
| `OW_LAST_HIT_CRIT` | 生物（整数）：上一次命中是否重击（需求 707，引擎写） |
| `OW_NEED_STAGE_`+需求名、`OW_NEED_TRIES_`+需求名 | 生物（整数）：带豁免的需求现在第几阶段、豁免过几次（需求 707，引擎写） |
| `OW_TEMPLATE_RISE` | 模块（字符串）：等着起身的吸取致死者（需求 707，引擎写） |
| `OW_TEMPLATE_RISING` | 生物（整数）：这具尸体已排进起身（需求 707） |
| `OW_ON_TEMPLATE_RISE` | 事件（需求 707）：起身的生物上发出；`TEMPLATE`（Spread 格）、`MASTER` |
| `OW_MOUNTS` | 角色（字符串，JSON）：拥有的购买坐骑，进存档、换模组带走（需求 705，引擎写） |
| `OW_OWNED_MOUNT`、`OW_MOUNT_OWNER` | 坐骑生物：编号（整数）与主人（对象）（需求 705） |
| `OW_MOUNT_GEAR`、`OW_MOUNT_LOAD` | 效果标签：马铠加值与超载减速（需求 705） |
| `OW_ON_MOUNT_EVENT` | 事件（需求 705），在主人上发出：`KIND`=bought/trained/failed/died/thrown、`ID`、`ROW` |
| `OW_ATTACKED_MORALE` | creature int (a fork_form Specials or a script) | attack rolls against it take this morale penalty; not the undead or constructs; tabletop rules |
| `OW_SPECIES` | creature string | names its species for a template's Kin |
| `OW_TEMPLATE_CLASS_` | creature strings, prefix | what fork_template_class changed, to put back |
| `OW_TEMPLATE_LANG_` | creature ints, prefix | languages a template added to choose |
| `OW_BRAND_EVIL` | effect tag (a script) | good creatures take the bearer one attitude step worse |
| `OW_VESSEL_CAPACITY` | item int (`OW_MakeSpellVessel`) | the value of spells it can still take |
| `OW_VESSEL_MAKER` | item string | UUID of the only one whose spells it takes |
| `OW_LEG_MOUNTED` | item int | the mount the legacy item is now; it can't be put on |
| `OW_LORE_ALIAS` | 物品属性标签 | fork_lore_alias 列出的脚本加到物品上的 Lore 加值，引擎给每个知识技能做的副本（跟原属性一起移除） |
| `OW_TEMPLATE_ABMAX_` | 生物整数（后缀＝属性号 0–5） | fork_template AbilityMax 给的该属性上限，引擎维护 |
| `OW_SONG_LABEL` | 歌手字符串 | 歌曲脚本运行时这首歌的 fork_song Label（请按它分歌，不要按行号 OW_SONG_ROW）。需求 740 起 fork_song 只有一套：OW_SongBegin(对象, Label) 可起任一行（OW_StartSong 用行号照旧）；Pool 填 NONE（或旧 610 写法：不填 Pool 而填 Skill／Mode，或表里没有 Pool 列）＝不耗次数的表演；Skill＋Rank 对任何行都检查；OW_SONG＝正在表演的 Label（几首用 \| 隔开） |\n
| `OW_NO_HEAL` | creature | int | Request 734: not 0, nothing heals it and resting gives back no hit points; `OW_Repair` is the paid repair. |
| `OW_SAVE_VS_CREATOR` | effect tag | | Request 734: on a saving throw increase or decrease, counts only when the save is against the effect's creator or an area of effect of theirs. |
| `OW_SIZE_FORM` | 生物整数 | 所在形态（fork_form `SizeStep`）让体型离自身几级（需求 742，引擎写）。`SizeStep` 从生物自己的体型算（poly、keep 都行，最大超巨型），天生武器与武器伤害骰跟着变；触及范围不照原书时在 `Specials` 写 `OW_REACH=5` |
| `OW_FORM_SPEED` | 生物整数 | 所在形态的基础陆地速度（尺，fork_form `SpeedFeet`；职业加速照加）（需求 742） |
| `OW_HAS_` | 生物整数前缀 | `OW_HAS_ImprovedOverrun`=1 这类：不用专长就有 fork_maneuver 那项“精通”（需求 742，可写在形态的 `Specials`） |
| `OW_PROTO_DRACOLICH` | 生物整数 | 原始龙巫妖（占了别的尸体，2d4 天）：不能施法、没有吐息与威慑气势；脚本据此停掉额外寒冷伤害。`fork_rebirth` 欄 `Possess`=1（要有 `Anchor`）的模版死后灵魂进命匣，每轮找 90 尺内的尸体（原身直接成功；真龙／其他龙／其他爬虫类的中型以上尸体，魅力 DC 10／15／20）；`OW_ON_REBIRTH` 带 `PROTO`（需求 731-3，引擎写） |
| `OW_PROTO_UNTIL` | 生物字符串 | 原始龙巫妖结束的时间（引擎写） |
| `OW_PROTO_APPEARANCE_WAS` | 生物整数 | 原始龙巫妖前的外观（引擎写） |
| `OW_PROTO_ARMOUR_WAS` | 生物整数 | 原始龙巫妖前的天生护甲（引擎写） |
| `OW_PROTO_BREATH_WAS` | 生物整数 | 原始龙巫妖前的 `OW_NO_BREATH`（引擎写） |
| `OW_POSSESS_FAILED` | 生物字符串 | 龙巫妖检定失败过、永远不能占的尸体（引擎写） |
| `OW_REPTILE` | 生物整数 | 1＝这是爬虫类（龙巫妖可占，DC 20）；爬虫类人形不用写（需求 731-3，蓝图写） |
| `OW_TEMPLATE_DOWN` | effect tag | | 767: the paralysis of a creature that fell instead of dying (fork_template DownCheck). |
| `OW_TEMPLATE_DOWN_NEXT` | creature | string | 767: while down, the game time of its next level check (engine). |
| `OW_WIND_ZONE_BLOCKS` | object | int | 766: the wind wall stops Tiny or smaller flyers and gaseous creatures from crossing. |
| `OW_WARD_OWNER_MOVED` | creature | int | 766: while a ward's script runs, 1 when the owner's own movement brought the ward over it. |
| `OW_TAINT_LOST` | creature | int | 731/779: past severe taint: 1 corruption, 2 depravity. |
| `OW_CORRUPTION` `OW_DEPRAVITY` | creature | int | 731/779: the taint points of body and mind. |
| `OW_TAINT_TEMPLATED` | creature | int | 779: the tainted template has been given (engine). |
| `OW_TEMPLATE_SPEED_ONE` | int, creature | kept by the templates: SpeedAdd that goes to one way of moving |
| `OW_TEMPLATE_SPEED_ONEFLY` | int, creature | 1: that way is flight |
| `OW_SPEEDADD_MODE` | int, creature | set by a script: 1 land, 2 flight for a SpeedAddOne template; 0 picks the faster |
| `OW_TEMPLATE_FLYMAX` | int, creature | kept by the templates: cap on FlySpeedMul |
| `OW_TEMPLATE_GRABBONUS` | int, creature | kept by the templates: GrabBonus |
| `OW_TCOND_CHECK` | int, creature | kept by fork_template_cond: added to ability checks |
| `OW_TEMPLATE_NOOLDNAT` | int, creature | kept by the templates: NoOldNatural |
| `OW_NO_SWIM` | int, creature | 1: no swim speed of its own or its race |
| `OW_TEMPLATE_DRSWAP` | int, creature | kept by the templates: reductions good overcomes are overcome by evil |
| `OW_TEMPLATE_NOPSIPOOL` | int, creature | kept by the templates: no power points of its own |
| `OW_TEMPLATE_SKILLPOOL` | string, creature | kept by the templates: SkillPool ranks |
| `OW_DIES_AT_ZERO` | int, creature | 1: no dying, destroyed at 0 hit points (tabletop rules) |
| `OW_TEMPLATE_OPEN` | float, creature | game time until which its magic immunity and damage reduction are gone |
| `OW_COFFIN` | location, creature | where its coffin is; a script sets it |
| `OW_COFFIN_REST` | float, creature | game time until which it rests in the coffin (also the effect tag) |
| `OW_PRIVATE_HOME` | int, area | 1: a home one with the invite weakness cannot enter unasked |
| `OW_INVITED_` | int, creature | prefix + area tag: it has been invited in |
| `OW_DODGE_TARGET` | 生物（对象）：`DodgeTarget` 闪避加值对着谁；没设或对象已不在就是正在攻击的对手（需求 630，脚本写） |
| `OW_TEMPLATE_REPLAY_` | 生物（整数，前缀＋属性号）：只写在合法角色重播用的临时副本上，模板加的属性（引擎写） |
| `OW_FATIGUE_TIMED` | 生物（浮点）：限时疲乏到什么游戏时间（需求 633，引擎写） |
| `OW_FATIGUE_TIMED2` | 生物（浮点）：第二份限时疲乏（需求 633，引擎写） |
| `OW_INC_FULL` | 生物（字符串）：念能灌注选中的容器名（需求 630，引擎写） |
| `OW_INC_FULL_UNTIL` | 生物（浮点）：念能灌注到什么游戏时间（需求 630，引擎写） |
| `OW_INC_BOOST_UNTIL` | 生物（浮点）：圣力魂抚的容量 +1 到什么时间（需求 630，引擎写） |
| `OW_INC_PSIBLADE` | 生物（整数）：下一次念刃攻击要加的 d6 数（需求 630，引擎写） |
| `OW_INC_AUGMENT` | 生物（整数）：午夜强效已启动（值＝专长号）（需求 630，引擎写） |
| `OW_INC_AUGMENT_POWER` | 生物（整数）：午夜强效当天选定的灵能（法术行＋1）（需求 630，引擎写） |
| `OW_INC_META_` | 生物（整数，前缀＋METAMAGIC 位）：午夜超魔押在这一位上的魂能点（需求 630，引擎写） |
| `OW_INC_METAFEAT` | 生物（整数）：午夜超魔的专长号（需求 630，引擎写） |
| `OW_AGELESS` `OW_AGE_FACTOR` | 生物：不老位（整数）与年龄段门槛倍数（浮点），`MakeAgeless` 写（需求 157）。 |
| `OW_NPC_LVLUP_SCRIPT` | 模块（字符串）：非玩家升完级后在它身上跑的脚本（对应玩家的 OnPlayerLevelUp）；脚本里 GetPCLevellingUp 回这个生物。手动升级、LevelUpHenchman、NWNX Creature.LevelUp 都会触发（一次 Creature.LevelUp 加几级只在最后一级后跑一次）。没设变量、脚本不存在、玩家、或设了 `OW_RULES_CLASSIC` 都什么也不做。 |
| `OW_PANEL_SCRIPT` | 模块（字符串）：面板桥（需求 346）叫的脚本名。 |
| `OW_PANEL` `OW_PANEL_OP` `OW_PANEL_ARGS` `OW_PANEL_REPLY` | 生物（字符串）：面板桥跑脚本时引擎放在玩家生物身上的面板名、操作名、参数（JSON 文字）；脚本把答案（JSON 文字）写进 OW_PANEL_REPLY，引擎回 panel-reply 通知；跑完全部清掉。 |
| `OW_MANTLE_PRIMARY_` | 生物（字符串，名字后接职业号）：该职业的主要灵域专长号，逗号分隔（炽念使，见「灵域的主要与次要」）；没设就按取得顺序最先的几个。 |
| `OW_NO_VERBAL` `OW_NO_SOMATIC` `OW_NO_MATERIAL` | 生物（整数）：1＝这个生物没有言语／姿势／材料成分（兽化人混合形不能出声，形态表的 Cast 栏设、形态结束清掉）。PnP 下需要该成分的法术放不出来，法术位不动；施法时附带无声法术免言语、静默法术免姿势；材料成分指标了价的（fork_spellcomp 金额）或未标价的 M。 |
| `OW_MOON_NIGHT` | 模块（整数，引擎维护）：满月夜里是 1，否则 0，见「月相与形态施法限制」 |
| `OW_ON_MOON_NIGHT` | 模块（字符串）：满月夜开始、结束时跑的脚本（OBJECT_SELF 是模块），见「月相与形态施法限制」 |
| `OW_ON_PLANE_ARRIVE` | 模块（字符串）：`OW_PlaneTravel` 旅行成功后跑的脚本（OBJECT_SELF 是带头者；需求 148 的“到达后模组事件”，让模组做过场），只有走这个函数的旅行才会跑 |
| `OW_PLANE_ARRIVED` | 生物（字符串）：最近一次 `OW_PlaneTravel` 成功到达的位面名，`OW_ON_PLANE_ARRIVE` 脚本里读 |
| `OW_MOON_CYCLE` `OW_MOON_OFFSET` `OW_MOON_FULL_DAYS` | 模块（整数）：月相周期的游戏天数（默认 28，一个游戏月）、周期起点的偏移天数（默认 0）、满月持续几天（默认 3）。 |
| `OW_AGE_DEATH` `OW_AGE_RATE` | 模块：寿终（整数，非 0＝开；默认关）与岁月流逝倍数（浮点，默认 1）。PnP 子规则「年龄」开着时，战役日历每过一年（365 天）玩家角色大一岁；到古稀后掷一次最大寿命（种族的 `MaxDice`，狗头人是魅力值，乘门槛倍数），岁数到了就老死，不受「不老死」位保护的话。 |
| `OW_AGE_EXPIRED` | 生物（整数）：老死的记号，复活类效果对它无效。 |
| `OW_AGE_SCRIPT` | 模块（字符串）：生物跨年龄段或寿终时在它身上跑的脚本。 |
| `OW_AGE_EVENT` `OW_AGE_FROM` `OW_AGE_TO` | 生物（整数）：`OW_AGE_SCRIPT` 跑的时候引擎放在该生物身上的事件（1 跨段、2 寿终）与原来、现在的年龄段；跑完清掉。 |
| `OW_REST_HOURS` | 模块（整数）：一次休息代表几个游戏小时（需求 159）。没设＝8；0 或负数＝不推进。桌面规则且子规则 `PnpRule.RestHours`（第 16 位）开着时，玩家角色休息完成后日历往后推这么多小时（`ForkRestTime.Finished`，`RestAction` 完成时叫；被打断的休息不算；NPC、`ForceRest` 不算）。多人：每位活着的玩家角色都休息完成后才推一次，先休息完的人收到一行“等其他玩家”，等 `ForkRestTime.Window`（600 秒）没等到就作废。只推日历（`GetTimeHour`、昼夜、疾病潜伏、`CampaignHours`）；以秒计的效果时限、冷却、口渴累计不跟着走。经典规则不推。 |
| `OW_ORDER` `OW_ORDER_RANK` | 生物：所属组织（字符串）与位阶（整数），见 `OpenWinter.JoinOrder`（需求 164）。随存档。 |
| `OW_ORDER_AID_SCRIPT` | 模块（字符串）：成员被请求援助时在它身上跑的脚本（`OpenWinter.OrderAsk`）。 |
| `OW_ORDER_ASKER` `OW_ORDER_AID` `OW_ORDER_ANSWER` | 生物：援助脚本跑的时候引擎放在成员身上的请求者（对象）、援助种类（整数）；脚本要拒绝就设 `OW_ORDER_ANSWER`＝2（整数）。跑完清掉。 |
| `OW_DOMINATED_BY` `OW_DOMINATED_TAG` | 玩家角色：支配者（对象）与支配挂靠的效果标签（字符串；没设＝到脚本结束为止，`*`＝身上有支配者下的 `EffectDominated` 期间）。由 `ForkDomination` 写，随存档；不要自己改，用 `OpenWinter.Dominate`（需求 151）。 |
| `OW_POSSESS_MIND` `OW_SOUL_IN_JAR` `OW_POSSESSED_BY` `OW_POSSESSING` `OW_POSSESSION_TAG` `OW_POSSESSION_FACTION` `OW_POSSESSION_LEFT` | 附身（需求 98）：魔魂壶（追加五）：`OW_POSSESS_MIND`＝附身者整数，附身开始前设，非 0＝附身者在宿主身体里用自己的智力、感知、魅力，基础攻击加值与基础豁免也用附身者的（PHB：宿主只出体能属性与天生能力）；`OW_SOUL_IN_JAR`＝宿主整数，引擎写，宿主的灵魂在壶里，附身结束清掉。宿主身上的附身者（对象）、附身者身上的宿主（对象）、宿主身上挂靠的效果标签（字符串）、宿主原本的阵营＋1（整数，生物附身生物期间）、附身者身体已离场（整数 1）。由 `ForkPossession` 写，随存档；不要自己改，用 `OpenWinter.Possess`／`Unpossess`。 |
| `OW_POSSESS_BAR_` `OW_POSSESS_BAR_ALL` | 宿主：到游戏历第几小时为止那个附身者（`OW_POSSESS_BAR_` 接附身者对象编号的十六进制）或任何附身者不得附身它（整数）。用 `OpenWinter.PossessionBar` 设。 |
| `OW_PASSAGE_` `OW_PASSAGE_NEXT` | 穿墙通道（需求 92）：区域字符串 `OW_PASSAGE_` 接编号＝起点 xyz、朝向、深度、宽度、剩余秒数、能用的生物编号；模组整数 `OW_PASSAGE_NEXT`＝最后发出的编号。由 `ForkPassage` 写，随存档；不要自己改，用 `OpenWinter.Passage`。 |
| `OW_WALL` `OW_WALL_AREA` | 脚本造的墙（接口 241）：放置物字符串 `OW_WALL`＝长、高、厚（米）、剩余秒数（0＝不会到期）、可选的第五个数（接口 291：1 可穿过、2 可看穿、3 两样）；区域整数 `OW_WALL_AREA`＝1 表示这区域造过墙（读档后去那里找）。由 `ForkWall` 写，用 `OpenWinter.MakeWall`。 |
| `OW_WALL_BREAK` `OW_WALL_WEAK` | 墙（放置物）局部字符串（需求 417 第 7 项）：`OW_WALL_BREAK`＝一串法术号（逗号隔开），带这些法术号的伤害打到墙上它当场倒；`OW_WALL_WEAK`＝「DAMAGE_TYPE_* 位 百分比」（分号隔开几组），那些类型的伤害按百分比算。用 `OpenWinter.WallBreakers`、`OpenWinter.WallWeakness` 改，随墙存档。 |
| `OW_KILL_SPELL` | 死者（生物或放置物、门）局部整数（需求 677 G）：杀死它的法术／祈唤在 spells.2da 的行号＋1；不是法术杀的没有。引擎在死亡时写，OnDeath 和 `CreatureDied` 时已经在。C#：`HitPoints.KillingSpell(o)`（没有为 -1） |
| `ZH_VOICE_MIMICRY`／`OW_VOICE_MIMICRY` | 生物局部整数（需求 695，蓝龙声音模仿）：大于 0 时可模仿听过的嗓音（最近 20 个，不存档）。聊天 `/mimic 名字`、`/mimic off`。听者各做一次意志豁免（DC 10＋½HD＋魅力调整），失败看到被模仿者名字，成功看到「真名（模仿某某）」；归 0 自动还原 |
| `OW_VERMINFRIEND` | 生物局部整数（需求 702 虫之友，只 PnP）：大于 0 时，虫类要攻击它先过它的魅力检定（DC 15＋虫 HD/4），成功则该虫 24 小时不能攻击它；它攻击这种虫就失效 24 小时。引擎另写 `OW_VERMIN_TURNED_`、`OW_VERMIN_TRIED_`（后接虫的对象编号）、`OW_VERMIN_SPOILED`（到期游戏秒） |
| `OW_VERMIN_TURNED_`、`OW_VERMIN_TRIED_`、`OW_VERMIN_SPOILED` | 引擎写在持虫之友者身上（需求 702）：前两个后接虫的对象编号，值是到期的游戏秒（被劝退／本轮已检定过）；SPOILED 是专长失效到期 |
| `OW_CHEAT_EFFECT` | `cheat-effect` 挂上的效果的标记（需求 687 补三） |
| `OW_LUCK_AUTO` | 生物局部整数（需求 702）：大于 0 时幸运重掷不询问直接用（技能检定只有这样才重掷） |
| `OW_ALSO_NATURAL` | 物品整数（需求 706）：这件武器同时算天生武器（天生武器能量、加值、魔法天生武器照样套用） |
| `OW_NATURAL_ENERGY`、`OW_DAMAGE_AS` | 需求 706（只 PnP）：天生武器的伤害整个算一种能量（值＝DAMAGE_TYPE_*）。前者生物整数，后者武器整数（`fork_natural` 选填栏 `AllEnergy` 写能量名） |
| `OW_GAZE` | 需求 706：豁免种类名，凝视攻击。spells.2da 标签含 GAZE 的行自动算，其余在 `fork_spell_effect.2da` 写。`OW_EffectSaveVersus` 现在收负值（对凝视 -4） |
| `OW_ON_GRAPPLE_DAMAGE` | NWNX 事件（需求 706）：擒抱中造成伤害后（HOLDER、HELD、AMOUNT） |
| `OW_ON_ROUND_START` | NWNX 事件（需求 706-14）：生物自己的一回合开始（CREATURE、TURNBASED）。回合制下每次轮到它时；即时下只发给 `OW_ROUND_WATCH`＞0 的生物，每 6 秒一次 |
| `OW_ROUND_WATCH` | 生物整数（需求 706-14）：＞0 时即时模式下每 6 秒收到 `OW_ON_ROUND_START` |
| `OW_SIMULACRUM` | 生物整数 1（需求 708，引擎写）：拟像术的复制体：不能升级，0 生命即消失 |
| `OW_TRACE_PICK_GOODEVIL` | 模块整数（引擎包装写）：`OW_Trace` 读到的行为者当时善恶值（需求 706-12） |
| `OW_TRACE_PICK_LAWCHAOS` | 同上，守序混乱值 |
| `OW_UNTIL_REST_LUCK`、`OW_UNTIL_REST_LUCKUSE_` | 引擎记已花的幸运点、各行（后接 fork_luck 行号）已用次数；休息清掉 |
| `OW_UNTIL_REST_LUCKPREF_` | 需求 736：后接掷骰名（skill、init、damage…）。玩家对「到休息为止自动花幸运点」的回答：1 用、2 不用、3 正在问。`OW_LUCK_AUTO`＞0 时一律使用。脚本可直接设 1 或 2 |
| `OW_ITEM_SAVES` | 模组整数（需求 743-2、745，只 PnP，默认开；设 -1 关闭，经典规则没有）：对造成伤害的法术豁免掷出天然 1 时，身上一件装备做物品豁免（持有者或物品加值取高，守财好运 +5），失败受一半伤害（按硬度与生命值，可能毁坏） |
| `OW_CHEAT_SPAWN` | 生物局部整数 1：作弊台 `cheat-spawn` 生的（需求 687），`cheat-despawn` 清它们 |
| `OW_CHEAT_MARKS` | 区域字符串（引擎写）：`cheat-mark` 标在区域上的名字，一行一个 |
| `OW_CHEAT_FIXED` | 区域整数（引擎写）：作弊台为风／尘标记设了 `OW_WEATHER_FIXED`，标记拿掉时一起还原 |
| `OW_CHEAT` | 区域脚本圈的标签（引擎写）：`cheat-mark` 的 here 圈 |
| `OW_NO_LUCK_UNTIL` | 生物整数（引擎写）：到此游戏小时前不能做任何运气重掷 |
| `OW_SHOP_DISCOUNT` | 生物整数：商店卖给他时打折百分比 |
| `OW_SHOP_DISCOUNT_MOST` | 生物整数：单笔最多折多少金币（0 不限） |
| `OW_SHOP_DISCOUNT_UNTIL` | 生物整数：折扣到期的游戏小时 |
| `OW_LEAD_CHA2_UNTIL` | 生物整数：领导力对盗贼／吟游诗人追随者魅力调整加倍，到此游戏小时 |
| `OW_LEAD_CHA2_ITEM` | 生物字符串：上一项要带着的信物标签（空＝不用） |
| `OW_UNCANNY_MIND` | 生物局部整数（需求 722-2，只 PnP）：大于 0 时，对能受心灵影响的攻击者（非构装、不死、虫、泥怪，且不免疫心灵）即使措手不及或看不见它也不失去敏捷调整 |
| `OW_ITEM_INT` | 物品局部整数（需求 718，引擎写）：智能传古物品的智力 |
| `OW_ITEM_WIS` | 同上：感知 |
| `OW_ITEM_CHA` | 同上：魅力 |
| `OW_ITEM_LAW` | 物品阵营秩序轴：1 守序、2 中立、3 混乱（苏醒时同首位佩戴者） |
| `OW_ITEM_GOOD` | 物品阵营善恶轴：1 善、2 中立、3 恶 |
| `OW_ITEM_EGO` | 物品自我意识值 |
| `OW_ITEM_MASTER` | 物品局部浮点：占上风到此游戏时间为止（期间拒绝启动能力） |
| `OW_ITEM_TRIED` | 物品局部浮点：下次意志对抗的时间 |
| `OW_ITEM_WARNED` | 物品局部浮点：下次示警的时间 |
| `OW_LEG_SENTIENT` | 生物局部整数（引擎写）：佩戴中的智能物品的属性值 |
| `OW_LEGACY_EGO` | 效果标签：阵营不合时智能物品给的负向等级 |
| `OW_CANNOT_TARGET` | 效果标签（引擎写，`OW_CannotTarget`）：持有者不能以效果的施加者为目标 |
| `OW_SOLE_FOE` | 生物局部对象（需求 719-2，只 PnP）：只有这个生物伤得了它——别人的攻击打不中，别人（含环境）的伤害无效，别人的死亡效果与敌意效果不生效 |
| `OW_SOLE_FOE_WON` | 生物局部字符串：它杀死自己的目标时跑的脚本（OBJECT_SELF＝它，目标在 `OW_SOLE_FOE`） |
| `OW_SOLE_FOE_LOST` | 生物局部字符串：它被自己的目标杀死时跑的脚本 |
| `OW_SHARED_WATCH` | 生物局部字符串（需求 719-3，只 PnP）：同区域 300 尺内值相同的生物思想链接——任一个不措手不及则全体不措手不及；全体都被夹击才算被夹击。心灵感应另用 `OW_TELEPATHY`（尺数） |
| `OW_EXTRA_LIMBS` | 生物局部整数（需求 719-7，只 PnP）：完整攻击时用肢体的天生武器多打几下（蛛形生物填 4），攻击加值同那一下 |
| `OW_LIMB` | 天生武器物品局部整数：1＝算肢体，-1＝不算；不写时啮咬槽与穿刺型生物武器不算 |
| `OW_CHEAT_FREECRAFT` | 生物局部整数 1（需求 687 M）：打造、移植不花金钱和经验，药水卷轴魔杖不耗空白物。C#：`ItemCrafting.Free(c)` |
| `OW_HOISTED` | 生物整数（需求 417 第 10 项）：1＝被 `OpenWinter.Hoist` 吊在空中（高度记在 `OW_FLY`）。引擎写，`HoistDrop` 清。 |
| `OW_SECRET` `OW_SECRET_FOUND` | 门或放置物整数（需求 417 第 11 项）：`OW_SECRET`＝搜索难度，大于 0 就是暗物件，没人找到前不告知玩家客户端；`OW_SECRET_FOUND`＝1 找到了，所有玩家看得到。用 `OpenWinter.SecretMark`、`OpenWinter.SecretFound` 改，随物件存档。 |
| `OW_SUMMON_KEEP` | 召唤者整数（接口 246）：套用 `EffectSummonCreature` 那一刻是 1，新召唤物就不赶走原来的，可以同时有好几个（元素侍者多一个、异界同伴第二名、活化植物每 3 级一株）；每个各照自己的效果到期、离开。召唤时读，召唤完就可以清掉；上限由脚本自己算；之后没设的召唤照旧把全部赶走。ow_inc：OW_SummonExtra（召唤者、蓝图、地点、秒数、视觉效果：由召唤者自己套用，用完清掉） |
| `OW_POSSESSION` | 效果标签：附身者身体上「瘫着、离场」的效果（`ForkPossession` 下，结束时拿掉）。 |
| `OW_SPELL_FAIL` | 生物：百分比整数（0–100）：它施放用法术位的法术时额外的失败率，加在奥术失败率与 EffectSpellFailure 上（需求 380 E42：抗魔式“让敌方施法有失败率”，脚本给受影响者设、解除时删）。经典规则无效。PnP |
| `OW_SPELL_FAIL_VERBAL` | 生物：百分比（0–100）：只加在有语言成分、没有用默发超魔的法术失败率上（需求 765）。只 PnP |
| `OW_UNTIL_ATTACK_OR_SAVE` | 效果标签（需求 768，保护灵光）：被攻击或掷豁免，哪个先到就整组结束（链在一起的一起走）；时限照施加时给的 |
| `OW_CLIMB_HALF` | 生物整数 1（需求 766，凌空而行）：飞行爬升时水平移动减半，爬升角度最多 45 度，不看机动性 |
| `OW_FORCE_CONC` | 被力场擒抱者整数 1：这个擒抱随持有者的专注结束而松开（引擎写，需求 748） |
| `OW_FAKE_AURA` `OW_FAKE_AURA_DC` | 物品（需求 766，魔法灵光术，只 PnP）：字符串 `none` 或 `学派,强度`（学派 0–8、强度 0 微弱到 3 压倒性），侦测魔法与鉴定照这个读；整数是识破的意志豁免 DC（缺省 11，每个生物一次）。神器无效 |
| `OW_FAKE_AURA_SEEN_` | 物品整数（引擎写，后接生物号）：那个生物研究过假灵光的结果，1 被骗、2 识破 |
| `OW_POSSESSION_SAVE` | 生物：对附身的意志豁免加值（整数，可负）。另加 `fork_magic`／`fork_class_magic` 的 Kind `POSSESSION` 行。PnP |
| `OW_COMPANION_LOST` | 生物（主人）：整数 1＝它的动物伙伴死了、或被主人用「遣散」指令送走了（需求 172，PHB p.35–36；只在 PnP 下记）。下一只动物伙伴召出来时引擎清掉。休息时游戏自己收走的、伙伴还活着时重召的不算。引擎只记这个记号；「失去后要祈祷 24 小时」由资料端做（`fork_casttime` 加一列＋`OW_ON_LONG_CAST` 的脚本看这个变量）。随存档；旧存档没有＝没失去。脚本用 `SetLocalInt`／`DeleteLocalInt` 改也可以（例如剧情里伙伴被带走）。 |
| `OW_SPEED_ICE` | 生物：整数，尺。站在冰雪地形（`Frozen`）上时陆地速度加这么多（PnP；需求 124，Frostburn 滑冰术 +60）。离开冰雪就没有；不分加值类型，脚本自己取最大的写进去。 |
| `OW_ICE_WALK` | 生物：整数，1＝在冰面（`Frozen` 地形）上跑动不用做平衡检定（PnP；需求 124／91，冰上行走、冰爪）。类 `ForkIceBalance`。 |
| `OW_ICE_DC` | 模组：整数，冰面平衡检定的 DC，没设＝10（PnP；DMG p.90）。生物在 `Frozen` 地形上以超过半速（跑动）移动时，每回合（6 秒）掷一次 d20＋平衡（skills.2da 标签 Balance 的行，没有就用 Tumble；效果标签 `OW_VS:balance` 只加在这里），失败就倒地一回合（需求 91 的击倒，起身照 `OW_STANDUP_*`）。飞行、掘地、游泳、悬浮者不受影响。经典规则：无。 |
| `OW_CEILING_M` | 区域：浮点（或整数），米。这张地图的天花板高度，盖过 `fork_ceiling` 表；没设又不在表里＝3 米。夹在 1.5–60 之间（需求 58）。 |
| `OW_NO_CATCH` | 生物：整数。设了就不会被空中的朋友接住（接住是 PnP 的房规：摔落时有朋友在空中，改受 1d6 非致命伤；G3，6631e76a）。 |
| `OW_TORNADO` | 放置物或生物的标签（不是变量）：带这个标签的东西就是一个龙卷风，会把附近的生物卷起来（G3 风与浪，6631e76a）。 |
| `OW_TORNADO_PULL` | 龙卷风上：整数，吸力，没设＝30（G3，6631e76a）。 |
| `OW_TORNADO_RADIUS` | 龙卷风上：整数或浮点，作用半径（米），没设＝4.5（G3，6631e76a）。 |
| `OW_INV_FEATS` | 生物：邪术职业能力（A13，ForkInvocations.Class）已发给它的专长清单的内部记录，引擎写，脚本只读。 |
| `OW_INV_CLASS` `OW_INV_CLASS_SIGN` `OW_INV_TAKE10` | 邪术职业能力（A13）加给生物的效果标签（OW_INV_CLASS）、效果标记的符号记录（OW_INV_CLASS_SIGN），以及「取 10」标记（OW_INV_TAKE10，用魔法装置检定用）；引擎内部使用，脚本不必写。 |
| `OW_INV_ENTHRALL` | 效果标签：靡靡之音（法术 21267，A13 `Rules/ForkInvocationsSpells`）给的迷魂效果；施法者专注结束 5 轮后随专注一起移除。引擎内部使用。 |
| `OW_INV_ENTHRALL_BY` | 生物整数：被靡靡之音迷魂过、已对该施法者（值＝施法者编号）态度友好一级的记号，24 小时内同一施法者再用不再改变态度；到期引擎清掉。引擎写，脚本只读。 |
| `OW_PHYLACTERY_CL` | 命匣物品：整数，做命匣的人的施法者等级（K2，PhylacteryMaking；做出来时写上，巫妖规则读它）。 |
| `OW_BALANCE_DROP` `OW_BALANCE_OK` `OW_BALANCE_QUICK` `OW_BALANCE_ROUND` `OW_BALANCE_STEADY` `OW_BALANCE_TUMBLE` | 生物：平衡检定的内部记录（ForkBalance，OW_BALANCE_DC 的同伴）：掉落、通过、快速、回合、稳住、翻滚；引擎自己写，脚本只读。 |
| `OW_DRAC_FEATS_OWED` `OW_DRAC_FLY_KEPT` | 生物：龙族专长的内部记录（F8-81，ForkDraconicFeats）：还欠几个龙族专长要补、重生后保留的飞行速度；引擎写，脚本只读。 |
| `OW_MCRAFT_JOBS` | 生物：普通手艺制作的进行中工单（MundaneCraftJobs，U 线），引擎写，脚本只读。 |
| `OW_CRAFT_TOOLS` | 物品：手艺「工具」判定（PnpRule.CraftTools，默认开、经典规则无效；PHB p.70：没工具 −2）；身上物品带这个整数（1 普通工具、2 精制工具 +2）算有工具（MundaneCraft.ToolMod，U 线）。 |
| `OW_DRAGONCRAFT` | 物品字符串：这件是龙类手工艺品，值＝fork_dragoncraft.2da 的 Label（MundaneDragoncraft，U 线）；引擎写，脚本只读。成品另带 OW_MATERIAL、OW_DRAGON_ENERGY、OW_DRAGON_KIND。 |
| `OW_WORKSHOP` | 置物：整数 1／2，放了它，10 米内的人制作手艺物品算有工具（2 ＝精制 +2）；DM 设定用，只在 PnpRule.CraftTools 开着时有用（U 线）。 |
| `PRC_CRAFT_TOKEN` | 物品 tag（沿用 PRC8）：10 米内非玩家生物或置物身上有它，附魔、药水、卷轴、魔杖免制作专长（ForkCraftToken，U 线）。 |
| `OW_NATURAL_STEP` | 生物：天生武器已经升到 `fork_naturalup` 表的第几级（NaturalWeapons），引擎写。 |
| `OW_ONATTACK_CRIT` `OW_ONATTACK_SLOT` | 攻击时脚本（ForkOnAttack）的上下文：这一击是否重击、用的是哪个栏位；在 OW_ONATTACK_SCRIPT 被调用时可读。 |
| `OW_TEMPLATE_FREE_HOST` | 模组：整数，开 OW_TEMPLATE_FREE 时由主持人选的模板宿主选项（ForkTemplates）。 |
| `OW_CLING_HEIGHT` | 生物：整数，十分之一米。倒挂在天花板时的高度，引擎在它上去时量好写入、下来时删掉；只读。 |
| `OW_PASSIVE_FEAT` `OW_PASSIVE_HAS` `OW_PASSIVE_WHY` | 生物：只在 `fork_passive` 的脚本执行期间有。专长编号；1＝给、0＝收回；原因 1 进入世界（加入、读档、生成）2 得到专长 3 等级变了 4 休息完 5 复活 6 变形结束 7 失去专长 8 规则切换 9 脚本要求（`OpenWinter.PassiveAgain`）10 守护神变了（Deity 字段与上次看到的不同）。 |
| `OW_STOCKED` | 商店：字符串，`fork_storestock` 已经补进去的物品蓝图（`\|a\|b\|`）。引擎写，随存档；删掉＝下次打开再补一次。 |
| `OW_DROPS_DONE` | 生物：整数 1＝死亡时已经照 `fork_drops` 给过掉落。死前由脚本设成 1＝这只不掉。 |
| `OW_ON_ACTIVATE` | 物品：字符串，脚本名。有的话，「使用物品（特殊能力／Unique Power）」以使用者为 OBJECT_SELF 跑这支脚本，并跳过模组 OnActivateItem（需求 190）；`GetItemActivated`、`GetItemActivator`、`GetItemActivatedTarget`、`GetItemActivatedTargetLocation` 照常可读。充能、每日次数、单次使用的消耗照旧。脚本用 `SignalEvent` 自己发的 ACTIVATE_ITEM 事件不看这个变量。 |
| `OW_NO_WALKMESH` | 摆设：整数，1＝不进区域的行走网格（不挡路、不挡寻路），读档与整区重建时也跳过。用 `OW_PlaceableBlocks(摆设, FALSE)` 设，它会同时把已经放进去的阻挡面拿掉；直接改这个变量要等下一次移动、转向才生效。 |
| `OW_REST_LENGTH` | 生物（整数）：上一次完整休息代表几个游戏小时（需求 177），`CreatureRules.Rest` 在清掉 `OW_UNTIL_REST_*` 之前写（玩家休息、NPC 休息、`ForceRest`、DM 强制休息都算）。桌面规则＝`OW_REST_HOURS`（没设或 ≤0 当 8，不看子规则 `RestHours` 开没开）；经典规则不写并清掉。C#：`ForkRestTime.Length(world)`、`ForkRestTime.LastHours(creature)`。跟着“休息后清掉的标记”做事的系统（例如疲乏）用它决定这次休息够不够长。被打断的休息不算休息，不会写。 |
| `OW_TIRED_TOLD` | 生物（整数）：上次提示“太累跑不动”的游戏秒数（+1），引擎写。疲乏或力竭（`ForkFatigue.Level` > 0，桌面规则）的生物不能跑：`Movement.MaxSpeed` 问 `ForkRunGate.Walks`，是就当成走路（玩家、NPC 都算；跟减速、强制行走同一条路）。玩家按着跑时每 30 秒提示一次。经典规则不受影响。 |
| `OW_REST_WAIT` | 生物（整数）：休息完成、等其他玩家时的游戏秒数（+1），引擎写，推进后清掉。 |
| `OW_CAMPAIGN_HOUR0` | 模块（整数）：战役时间的起算点（见 `OpenWinter.CampaignHours`），引擎写。 |
| `OW_FEATHER_FALL` | 效果标签（`TagEffect`）：生物身上有这个标签的效果时，坠落每轮下降 60 尺（不是立刻坠地），落地不掷伤害（需求 145，羽落术）。只看标签，效果类型不限；效果到期就恢复正常坠落。只管飞行系统（`ForkFlight`）的坠落。 |
| `OW_DRAGON_AGE` | 生物（整数）：龙的年龄段，0 幼龙……11 太古龙，龙线在龙身上设（需求 415，龙法术的运气加值等读它）。引擎不写、不读；没设＝没有年龄段。 |
| `OW_CL_BONUS` `OW_PSI_ML_BONUS` | **效果标签**（`TagEffect`），后面接冒号与整数 n，例 `"OW_CL_BONUS:1"`：生物身上有这种标签的效果时，它用职业施放的法术以高 n 级的施法者等级施放／显现的灵能以高 n 级的显能者等级显现（需求 212，死亡丧钟）。效果没了（到期、驱散、休息、死亡）加值就没了，所以期限由效果的持续时间定。几个这种效果：正的只算最高，负的全加；结果最低 1 级。只改这次施放的等级（灵能连带可花的点数上限）；每日法术位、灵能点、能学到的最高环不变；物品与类法术能力不受影响。PnP 与经典都读。 |
| `OW_FAMILIAR_PICKS` | 生物（主人），字符串：替魔宠选了 `fork_familiar` 的哪几列，逗号分隔的列号。会存档。请用 `OpenWinter.FamiliarPick` 改，不要直接写。 |
| `OW_FAMILIAR_ROW` | 生物（魔宠）：只在 `fork_familiar` 的 Script 执行期间有，是哪一列叫的。 |
| `OW_FEAT_LOSS` | **效果标签**（`TagEffect`），后面接冒号与专长号，例 `"OW_FEAT_LOSS:1234"`：生物身上有这种标签的效果时，它暂时不能用那个专长（`GetHasFeat` 回 FALSE、专长给的加值都没有），效果结束就恢复（需求 239 吸取专长；两套规则都读）。专长本身还在角色身上。要让偷的人「视为有」，另外用一般的给专长方式（如有期限的皮肤专长属性）。 |
| `OW_POWER_LOSS` | **效果标签**，后面接冒号与异能的法术号，例 `"OW_POWER_LOSS:14001"`：有这种标签的效果时它不能显现那个异能（含它的各个形态），但仍算学会（需求 239 盗取异能的受害方）。 |
| `OW_POWER_LENT` | **效果标签**，`"OW_POWER_LENT:法术号"` 或 `"OW_POWER_LENT:法术号:环级"`：借来的异能。它可以用自己显能者等级最高的那个显能职业显现这个异能**一次**，显现后引擎移除这个效果；环级没写就用该职业列表上的环级，列表上没有就用 spells.2da 的 Innate。不受该职业「最高可显现环」限制，花费仍不能超过显能者等级。它本来就会的异能不受影响。只在 PnP。 |
| `OW_METACONCERT` `OW_METACONCERT_POOL` | 生物（指挥），字符串与整数：超能共鸣的成员（物件号，逗号分隔）与共用池剩几点（需求 244）。引擎写，请用 `OpenWinter.MetaconcertJoin`／`MetaconcertLeave`／`MetaconcertPool`，不要直接改。 |
| `OW_PSI_PARASITE` | **效果标签**，`"OW_PSI_PARASITE"` 或 `"OW_PSI_PARASITE:n"`（需求 245 人格寄生，只在 PnP）：有这种标签的效果时，引擎每轮（6 秒）替它显现一个它自己会的异能，花它自己的灵能点、不占它的动作：从「比它最高可显现环至少低 n 环」（没写＝3，照原书）且付得起的异能里挑环级最高的；敌对异能（spells.2da HostileSetting 1）对它自己显现，其他的对效果的创造者显现（创造者不在射程内就改挑别的）。没有可显现的那一轮就过去。 |
| `OW_DUST` | 区域或触发区：沙暴；触发区 −1＝有遮蔽 |
| `OW_SMOKE` | 区域或触发区：烟雾（DMG p.304，PnP，归尘暴那一项）：每轮强韧 DC 15 起每次 +1，失败那轮呛咳（昏眩一轮），连续两轮起每轮 1d6 非致命伤；触发区 −1＝没有 |
| `OW_QUICKSAND` | 区域或触发区：流沙（DMG p.88，PnP，归困难地形）：每轮游泳 DC 10，差 5 以上被拖到沙下（没有空气，走游泳窒息检定）；飞行、掘地、游泳、漂浮不受影响 |
| `OW_ALTITUDE` | 区域或触发区：1 高隘口、2 高峰 |
| `OW_DRY` `OW_BARREN` | 区域或触发区：没有水；没有食物 |
| `OW_PLANE_LAYER` | 生物或物件整数：同一区域里所在的位面层（1 以太、2 阴影，没有＝物质；接口 330），用 `OW_PlaneLayerSet` 设（物件另可 3 力场），见“同一区域的位面层” |
| `OW_HUMID` | 区域整数非 0：湿润气候，条件字 `wet` 成立（需求 731-9） |
| `OW_WET_WATCH` | 生物整数（引擎写）：它有用到 `wet` 的条件行，之后留意落在它身上的水系法术 |
| `OW_WET_SPELL` | 生物浮点（引擎写）：水系法术让它保持潮湿到什么时候 |
| `OW_META_FAST_USED` | 生物整数（引擎写）：今天用掉几次超魔不延长施法时间（`fork_metafast`），休息清掉 |
| `OW_REBIRTH_ANCHOR` | 生物，字符串：命匣（任何带这个标签的物件）的标签，空＝没有绑（接口 354），用 OW_SetRebirth 设 |
| `OW_REBIRTH_DAYS` | 生物，字符串：复活要几天的骰子（默认 1d10） |
| `OW_REBIRTH_FREE` | 生物，整数：1＝不靠物件就能复活（幽魂式，需求 533c），用 OW_SetRevenant 设 |
| `OW_REBIRTH_DC` | 生物，整数：死后复活的等级检定难度（1d20＋生命骰，0＝不检定；幽魂 16） |
| `OW_BOOKS` | 模组字符串：书籍开关（需求 547），`+代码;-代码`，对着 fork_books 的 Default 开或关某本书；宿主用 World.ChooseBook 写，换模组与读档沿用。关掉的书其法术不进可学清单、其领域不能选，已会的不受影响。经典、PnP 都生效 |
| `OW_TEMPLATE_CLASS` | 生物字符串，引擎写（需求 549）：模板职业套上的模板标签，`;` 隔开；这些模板不再另算 TemplateLA |
| `OW_PSDOM_` | 生物字符串（需求 552）：这个自发施法职业的玩家自选拟似领域（domains.2da 行，`;` 隔开），脚本或选择画面写 |
| `OW_SCHEMA` | 物品整数（需求 585）：这件物品是次级法纹，值是法术环数；有它才受使用限制（职业法术列表要有该法术、法术辨识 DC 20＋环数读懂）。做法纹的脚本写 |
| `OW_SCHEMA_READ` | 物品字符串，引擎写（需求 585）：读懂过这个法纹的生物号，`|号|号|` |
| `OW_SCHEMA_FAIL_` | 物品整数，引擎写（需求 585）：后接生物号，值是那个生物上次读不懂时的法术辨识加值；加值更高才准再试 |
| `OW_RUNECIRCLE` | 置放物标签（需求 534）：符文环的标签，OW_RuneCircleCreate 刻出来的置放物都是这个标签 |
| `OW_RUNECIRCLE_LABEL` | 置放物字符串，引擎写（需求 534）：符文环的 Label（fork_runecircle）；标签 OW_RUNECIRCLE 的置放物才算符文环 |
| `OW_RUNECIRCLE_RADIUS` | 置放物整数，引擎写（需求 534）：符文环的半径，尺 |
| `OW_RUNECIRCLE_MAKER` | 置放物整数，引擎写（需求 534）：刻它的生物的对象号 |
| `OW_RUNE_` | 效果标签前缀（需求 534）：符文环给的效果打 OW_RUNE_<Label 大写>，生物离开或圆被毁就拿掉 |
| `OW_TCLASS_PICK_` | 生物字符串（需求 549）：后接职业行号＝这个模板职业选的种类（半龙的龙色），第一级前由 OW_ChooseTemplateClassKind 写 |
| `OW_PSDOM_USED_` | 生物整数，引擎写（需求 552）：后接职业行号和环（如 `OW_PSDOM_USED_9_1`）＝这一环今天已用掉的拟似领域位，休息清掉 |
| `OW_ELEM_` | 生物字符串（需求 554）：后接职业行号＝玩家选的偏爱元素，OW_ChooseElement 写 |
| `OW_SECT_` | 生物字符串（需求 554）：后接职业行号＝玩家选的教团（fork_sect 的 Label），OW_ChooseElement 写 |
| `OW_DISEASE_CARE` | 生物整数，引擎写（需求 557）：医者照料给的医疗检定结果，下一次每日疾病豁免用后清掉 |
| `OW_WOUND` | 效果标签（需求 557）：OW_Wound 附的流血伤口（REGENERATE 型效果，整数 0＝每轮点数）；可叠加；脚本可用 GetEffectTag 认出 |
| `OW_MONFEATS` | 生物字符串，引擎写（需求 561）：怪物职业的 Feats 栏替这个生物加上的专长（`;` 隔开），收回时只收这些 |
| `OW_REBIRTH_HOME` | 生物，字符串：复活地点（任何带这个标签的物件）的标签，空＝尸体躺的地方 |
| `OW_REBIRTH_AT` | 尸体，字符串：复活的日历时间（毫秒），引擎设，OW_GetRebirthHours 读 |
| `OW_ON_REBIRTH` | NWNX 事件，在新身体上：CORPSE（旧尸体）、ANCHOR（命匣） |
| `OW_PROJECTION` | 灵体的标签（接口 354） |
| `OW_PROJECTING` | 本体身上定身效果的标签 |
| `OW_PROJECTION_BODY` | 灵体，物件变量：它的本体 |
| `OW_ON_PROJECTION_END` | NWNX 事件，在本体上：REASON（ended、time、spirit、body、released） |
| `OW_KEEPS_FORM` | 生物整数：1＝别人变不了它的形，2＝连石化也挡（自己施的不算；接口 353） |
| `OW_MONSTER_TEMPLATED` | 生物整数：引擎写，1＝`fork_monster.2da` 的 Templates／Form 已套过这只怪（读档不重做）；脚本想让它再套一次就清掉 |
| `OW_PLANE` | 区域，字符串：所在位面的代号（不分大小写；没写查 `fork_plane_area`，再没有就是 `material` 物质位面）。经典规则下一样回答。脚本请用 `OW_AreaPlane` |
| `OW_PLANE_` | 区域，字符串：后接特性栏名的大写（如 `OW_PLANE_GRAVITY`）＝这个区域跟所在位面不同的那一项；同名前缀也是动态插入的位面区域的标签（`OW_PLANE_FIRE`） |
| `OW_HOME_PLANE` | 生物，字符串：母位面代号。没写：元素生物照亚种、非原生的异界生物算 `outer`、其余 `material`。脚本请用 `OW_HomePlane`／`OW_MakeHomePlane` |
| `OW_PLANE_NAME` | 区域，字符串：没有资料表给名字的位面（如游戏中造出的半位面），“去哪里”清单显示的名字 |
| `OW_PLANE_ENTRY` | 路径点：整数非 0（或标签就叫这个）＝所在位面的入口 |
| `OW_PLANE_RETURN` | 生物，位置：离开物质位面时的出发点，回物质位面没指定入口就回这里 |
| `OW_PLANE_SEEN_` | 生物，整数：后接位面代号大写（如 `OW_PLANE_SEEN_BAATOR`）＝玩家去过这个位面（引擎每秒替在场玩家记一次，脚本也可先设）；高等异界传送到去过的位面落点精准。母位面一律算去过 |
| `OW_PLANE_TIMELESS_SECONDS` | 生物，整数：在时间不流动的位面待了多少游戏秒；离开时按这个补上饥渴（引擎自己写，一般不用设） |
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
| `OW_GLARE_HOURS` `OW_SNOW_HOURS` `OW_SNOW_CHECKS` `OW_SNOW_BLIND` | 生物，引擎写：眩目剩余时间；雪地无护目走了几小时；雪盲豁免次数；雪盲效果标签（身上有就失去敏捷对 AC 的加值，`ForkDeniedDex`） |
| `OW_LIGHT_SENSITIVE` | 生物：光敏（眩光减值加倍） |
| `OW_HYPOTHERMIA` `OW_FROSTBITE` | 生物，引擎写：失温程度（也是效果标签）；冻伤效果标签 |
| `OW_FIRE` `OW_WARM_WATER` | 区域或触发区：有火（失温、冻伤治疗较易，烘干较快）；温水（冻伤治疗 −5） |
| `OW_WET` | 生物：脚本设了＝湿身（对寒冷豁免 DC +10，出水一小时后干） |
| `OW_ALTITUDE_DAMAGE` `OW_ALTITUDE_HEAL` | 生物，引擎写：高山病造成的属性伤害点数；下次恢复一点的时间 |
| `OW_DEHYDRATED_LETHAL` `OW_DEHYDRATION_CARE` `OW_THIRST_HP` | 生物，引擎写：脱水已伤及生命；脱水照料进度；口渴失去的生命 |
| `OW_REHYDRATE` | 生物：脚本设了＝解除脱水；医疗术、群体医疗术、补水术落地时引擎自己设（`SpellSystem.SpellLanded`，按 spells.2da Label，`ForkWeatherSystem.RehydrateLabels` 可加） |
| `OW_CREATE_LEVEL` `OW_MADE_FOOD` `OW_MADE_FOOD_HOURS` | 施法者：造水、造食的施法者等级；剩下的造出食物（半份数）与放了几小时（一天后坏） |
| `OW_UNDERGROWTH` | 区域或触发区：1＝灌木丛（森林地形本来就算，−1＝不算：沼泽、雪、碎石）；有林地行者专长的不减速 |
| `OW_GRAVITY` `OW_PLANE_GRAVITY` `OW_GRAVITY_ON` | 区域或触发区（整数）：重力 1 重、2 轻、3 无、4 客观定向、5 主观定向；区域（字符串）：位面线给的重力字（heavy、light、none、objective、subjective）；都没有时问位面系统该区域所在位面的重力特性（`IPlaneRules.Trait`，第 2 号）；生物，引擎写：已套用的重力 |
| `OW_CREATE_WATER` `OW_CREATE_FOOD` | 施法者造出的水（加仑）、食物（人份），分给身边同伴 |
| `OW_FLY_SPEED` `OW_FLY_MAN` `OW_GLIDE` | 飞行速度（尺）；机动 1 笨拙至 5 完美（没设为 3）；滑翔速度（尺）。0 或没设＝不会飞。职业能力、法术给飞行都设这组；怪物的飞行由 `fork_monster.2da`（编号 200）进世界时写进这组变量 |
| `OW_FLY_ZONE` `OW_FLY_ZONE_PCT` `OW_MANIFEST_ZONE` | 需求 583：物品也认 `OW_FLY_SPEED`／`OW_FLY_MAN`（穿着时给穿戴者飞行，见 ApiLevel 311）。物品字符串 `OW_FLY_ZONE`＋整数 `OW_FLY_ZONE_PCT`（空＝150）；区域字符串 `OW_MANIFEST_ZONE`：区域的这个名字等于物品的 `OW_FLY_ZONE` 时，物品飞行速度乘该百分比 |
| `OW_SEES_WITH` | 玩家角色的物件变量＝一个生物：设着时，那个生物察觉到（看见或听见）的生物也给这个玩家显示，就像自己的角色察觉到。只是显示：偷袭、隐匿、借机攻击和角色自己的察觉都不变。那个生物要和角色在同一张地图（客户端只显示一张）；不在、死了、没了就什么都不加。不进存档，删掉变量就结束。两种规则都算 |
| `OW_NO_HANDS` | 1＝没有手（眼魔），-1＝有手（不论种族）；没设照 `racialtypes` 的 ForkNoHands（叠加种族看叠加那行）。不能装头、身、手套、双手、披风、戒指；只能用穿在其他栏的物品和卷轴。`ForkNoHands.HandItem` 是奥术之手的钩子。两种规则都算 |
| `OW_FLY_HOVER` | 1＝不论机动都能悬停（盘旋专长）；没设照机动（良好以上才能）。PnP |
| `OW_FLY_HD` `OW_FLY_FREE_HD` | 能飞所需的生命骰；从多少生命骰起飞行不累（没设＝从不累） |
| `OW_FLY_LOAD` `OW_FLY_SPEED_MEDIUM` | 还能飞的最重负重（0 轻载＝没设、1 中载、2 重载；这里的负重级是行动受阻与超重）；中载以上的飞行速度（尺，没设＝OW_FLY_SPEED）（接口 209） |
| `OW_FLY_HEIGHT` | 巡航高度（分米，没设为 45） |
| `OW_FLY_WANT` `OW_FLY_EXERT` | 设了＝要飞，拿掉＝降落；设了＝累了也继续飞 |
| `OW_FLY_OWNED` | 1＝起降由脚本自己管（专长切换形态等），玩家的飞行模式（模式 101）不出现 |
| `OW_DIVE` `OW_DIVE_ANY` | 物件：俯冲的目标；1＝任何武器都能俯冲 |
| `OW_HENCH_MANUAL` | 队友：1＝由玩家选升级，`LevelUpHenchman` 不升它，只回答会到的等级 |
| `OW_HENCH_NO_CHOICE` | 模块：1＝玩家不能替队友选升级 |
| `OW_PRCSWITCH_KEEP_` | 模块，前缀：后接 PRC 开关名，非 0＝这个开关照模块自己设的值，不照 `fork_prcsw_pnp` |
| `OW_PRCSW_HOST` | 模块，字符串（引擎写）：主机在选项页「旧版脚本开关」设过的开关名，分号分隔。这些开关每次载入模块由引擎写成主机的值，桌面规则下 `fork_prcsw_pnp` 不再改它们；模块自己设的（`OW_PRCSWITCH_KEEP_`＝1 或模块档案里有该变量）不写 |
| `OW_PRCSW_FIXED` | 模块，字符串（引擎写）：首次载入时模块档案自己设了的 PRC 开关名，读档时据此仍不覆盖 |
| `OW_RACIAL_HD_FORCED` | 模块，1＝强制种族生命骰、2＝只在桌面规则下强制（新游戏默认）、0 或没有＝不强制（《怪物图鉴》以怪物为种族）：ecl.2da 有 RaceClass／RaceHD 的种族先拿满种族职业才能拿别的职业，进场一次给足经验（生物变量 `OW_RACIAL_HD_XP` 记已给）；有怪物职业的种族不能拿怪物职业。模块档案自己设了就照模块，否则照主机选项（默认关） |
| `OW_RACIAL_HD_XP` | 生物整数，引擎自己记：已给过种族生命骰经验（进场一次给足，之后不再给）。脚本不用写；看到它是 1 就表示给过 |
| `OW_PLANE` | 区域，字符串：所在位面名；没设＝`material`。脚本请用 `OW_AreaPlane` |
| `OW_HOME_PLANE` | 生物，字符串：母位面名；没设＝`material`。脚本请用 `OW_HomePlane`／`OW_MakeHomePlane` |
| `OW_PLANE_LAYER` | 区域，字符串：所在的层（如 `cania`）；层的特性先于位面的（`fork_plane_layers.2da`，再看内建的层）。见 `Rules/ForkPlanes.cs` |
| `OW_PLANE_STABLE` | 区域或触发区，整数：混沌海的稳定处：没有随机元素，魔法不狂乱。见 `Rules/ForkPlaneHazards.cs` |
| `OW_PLANE_TRAPPED` `OW_PLANE_TRAP_ON` `OW_PLANE_TRAP_HOURS` | 生物，引擎写：被缠住的位面（哈迪斯、极乐境，Special `trap`）；删掉 `OW_PLANE_TRAPPED` 就放开；对它（或自己对自己）施放祈愿术、神迹引擎自己放开；另两个是在该位面连续待的时数 |
| `OW_PLANE_SPIRE_MILES` | 区域，整数：离外域尖塔几英里；按距离压制魔法、500 英里内到不了星界（DMG 3.5 p.165） |
| `OW_PLANE_ENC_CHANCE` `OW_PLANE_ENCOUNTERS` `OW_PLANE_ENC` | 模组整数：外层位面每小时出原住民的百分比（没设 10，≤0 关）；区域字符串：用哪几张表（abyssal、infernal、celestial、blessed，`;` 分隔）或 `none`；生物整数，引擎写：遭遇出来的。见 `Rules/ForkPlaneEncounters.cs` |
| `OW_PLANE_PORTAL` `OW_PLANE_PORTAL_TO` `OW_PLANE_PORTAL_KEY` `OW_PLANE_STORE` | 摆设，字符串：被使用时送到该位面（高等异界传送式精准，带 15 米内同队玩家）、落在这个标签的入口、要带这个标签的物品才开；或打开这个标签的商店。之后照样跑 OnUsed。脚本 ActionUseObject 和玩家直接点（没有 OnUsed、没有对话也行）都生效（接口 266）。经典也有效。见 `Rules/ForkPlanePortals.cs` |
| `OW_PLANE_PORTAL_AREA` | 摆设，字符串（区域蓝图）：门通往这张区域，模组里没有就照蓝图建一张（同 CreateArea，只建一次；区域没写 `OW_PLANE` 就算门的位面），落在该区 `OW_PLANE_PORTAL_TO` 标签的路点，否则第一个路点。印记城 `owp_sigil` 用它：只能走门进去，异界传送不会落进城里。见 `Rules/ForkPlanePortals.cs` |
| `OW_PLANE_STOCK` `OW_PLANE_STOCKED` | 商店，字符串：蓝图以 `;` 分隔，引擎各放一件、无限量，只放一次（整数 `OW_PLANE_STOCKED`）。位面商人卖位面材料、门钥用。经典也有效。见 `ForkPlanePortals.Stock` |
| `OW_SIGIL` | 区域，整数：这张区域是印记城（`zh_planes.hak` 的 `owp_sigil`、`owp_sig_*`、`owp_sigf_*`、`owp_sigilinn` 都带）。封城：任何异界旅行（异界传送、传送门术、`ForkPlanes.Travel` 不带 Portal 旗标）进不来也出不去，连 IgnoreAnchor 也不行，只有门（`PlaneTravelFlags.Portal`）；城里传送照常。信仰含“Lady of Pain／痛苦女士”的生物在城里被剥皮（死）。经典也有效。见 `Rules/ForkSigil.cs` |
| `OW_SIGIL_DABUS` | 生物，整数：达布斯。在印记城里攻击或伤害它的人被丢进迷宫。伤害印记城里带 `OW_PLANE_PORTAL` 的摆设同样。见 `ForkSigil.Step` |
| `OW_PLANE_UNBIND` | 摆设，整数＝价钱（金币）：被使用时替被哈迪斯、极乐境缠住的使用者买一发祈愿术（付钱、放开）。没人主持的单人游戏靠它脱身。经典也有效。见 `Rules/ForkPlanePortals.cs` |
| `OW_SIGIL_EXIT` `OW_SIGIL_TRIES` | 生物，引擎写：迷宫里出口藏的位置、检定失败次数。玩家走到出口 4 米内过智力检定 DC 20（每失败一次 +2），过了就出迷宫，没过出口换地方。见 `Rules/ForkSigil.cs` |
| `OW_SIGIL_MAZE` `OW_SIGIL_FREE` | 生物，整数（脚本写）：`OW_SIGIL_MAZE` 把印记城里的这个生物丢进迷宫；`OW_SIGIL_FREE` 把迷宫里的放回印记城入口（`owp_sigil` 的 `OW_SIGIL_ENTRY`）。在迷宫里施放 spells.2da 标签为 Wish／Miracle 的法术也放出来。引擎在生物身上记 `OW_SIGIL_MAZED`＝迷宫区域编号 |
| `OW_SIGIL_MAZE_AREA` | 区域，整数：痛苦女士的迷宫。每次照蓝图 `owp_sig_maze` 另建一张（CreateArea），只关一人，放出后空了就拆掉；也带 `PRC_DISABLE_TELEPORTATION_IN_AREA`=3。见 `ForkSigil.Maze` |
| `OW_UNTIL_REST_` | 前缀：这样命名的整数变量在休息时自动清掉 |
| `OW_TRACK_GROUND` | 触发器或区域：追踪的地面难度（5 极软、10 软、15 结实、20 坚硬）；没标就照地形猜（PnP） |
| `OW_TRACK_FOG` | 触发器或区域：1＝有雾，看踪迹 +3（PnP） |
| `OW_MOONLESS` | 区域：1＝夜里无月或阴天，看踪迹 +6 而不是 +3（PnP） |
| `OW_FALSE_ODOUR` | 触发器或区域：1＝有盖过一切的假气味，气味追踪的基准难度 20（PnP） |
| `OW_PLANE` | 区域：1＝异位面，位面知识 5 级帮助生存检定（PnP） |
| `OW_NO_TRACE` | 生物变量或效果标签：不留足迹也不留气味（无迹可寻法术一类）（PnP） |
| `OW_TRACK_SIZE` | 生物：追踪用的体型，1 超微型到 9 超巨型，5 中型（PnP） |
| `OW_FAVORED` | 游侠（字符串）：每五级一次的宿敌加值给了哪些专长，逗号分隔，依次排列（PnP） |
| `OW_FAVORED_KIND` | 游侠：外界异类宿敌（专长 281）的亚种，1 气 2 土 4 火 8 水 16 善良 32 邪恶 64 守序 128 混乱 256 本土（PnP） |
| `OW_REBUKES` | 中立牧师：1＝震慑不死，2＝驱散不死；没设时玩家第一次用会弹窗口选，设了就不再问（PnP） |
| `OW_JumpArcOff` | 模块：1＝跳跃用原版（只有脚本读，引擎不读） |
| `OW_ITEM_CL` | 物品：物品自己的施法者等级（`ItemSpellInfo` 的 ItemCasterLevel） |
| `OW_DETECT_THICK` | 区域或模块，浮点：多厚的墙（米）挡住侦测类法术；0＝任何墙都挡 |
| `OW_DETECT_BLOCK` | 门或可放置物：1＝挡住侦测类法术，2＝永不挡 |
| `OW_TURN_LEVELS` `OW_TURN_CL` `OW_TURN_ONE` `OW_TURN_UNTIL` `OW_TURN_TAG` `OW_TURN_OFF` | 生物：法术反转的池（剩余法术等级、施法者等级、只挡一个、到期的游戏秒、标签字符串、共鸣后失效到何时）。由 `SpellTurning` 写，随存档保留；脚本只读 |
| `OW_ON_SPELL_TURNED` | NWNX 事件（无 BEFORE／AFTER），对象＝有反转的生物：SPELL_ID、CASTER、SPELL_LEVEL、LEVELS_TURNED、PARTIAL、TAG。跳过＝这个法术不反转、不扣池 |
| `OW_ON_ABILITY_DAMAGE` | NWNX 事件（无 BEFORE／AFTER），对象＝要受属性降低的生物：ABILITY、AMOUNT、SPELL_ID、CREATOR、DURATION_TYPE、SUB_TYPE、TAG。SkipEvent＝不落；SetEventResult 给数字＝改量（编号 290） |
| `OW_ON_DAMAGE_ABSORBED` | NWNX 事件，对象＝抗性挡下伤害的生物：TYPE、AMOUNT、TAG、DAMAGER（需求 563-13，结算完才发） |
| `OW_ON_SHAPE_RESUMED` | NWNX 事件，对象＝力场消失后变回形体的生物：SPELL_ID、CREATOR（需求 564-15） |
| `OW_SOUL_DESTROYED` | 生物整数 1：灵魂毁灭，不能复活（DM 除外；需求 564-14）。一旦真的被复活（DM 复活等），引擎清掉它（需求 706-19） |
| `OW_SOUL_DESTROYED` | 生物整数 1：灵魂毁灭，不能复活（DM 除外；需求 564-14） |
| `OW_BOAT` | creature int | Request 709: above 0, over deep water the creature stands at the surface (in a boat) in place of swimming. |
| `fork_aftercast` | table | Request 740 (9): Feat, Script; the script runs after each spell a creature with the feat casts. |
| `OW_AFTERCAST` | creature string | Script names ("a;b") run after each spell it casts, besides the table's. |
| `OW_CAST_SPELL` | creature int | In an after-cast script: the spell; with it `OW_CAST_LEVEL` and `OW_CAST_CLASS`. |
| `OW_CAST_LEVEL` | creature int | In an after-cast script: the spell level cast at. |
| `OW_CAST_CLASS` | creature int | In an after-cast script: the casting class. |
| `OW_CAST_TARGET` | creature object | In an after-cast script: the spell's target. |
| `OW_CAST_ALLIES` | creature int | In an after-cast script: how many allies the spell reached; they are the objects `OW_CAST_ALLY_0`, `OW_CAST_ALLY_1`... |
| `OW_CAST_ALLY_` | creature object | In an after-cast script: the allies, numbered from 0. |
| `OW_SPENT_LEVEL` | creature int | The level of the prepared spell a script used up, -1 cancelled; with it `OW_SPENT_SPELL` and `OW_SPENT_CLASS`. |
| `OW_SPENT_SPELL` | creature int | The prepared spell used up, -1 a bare slot. |
| `OW_SPENT_CLASS` | creature int | The class it was prepared by. |
| `OW_WISH_PAID` | creature int | Request 747: the open wish's 5000 experience is already paid. |
| `OW_QUENCHED_UNTIL` | item int | Request 748: the game time until which the item's fire is quenched. |
| `OW_LEG_X` | item string + slot | a legacy of one's own: the special ability the enhancement slot gives (item property "type,sub,costtable,value,paramtable,paramvalue") |
| `OW_LEG_BROKEN` | item int | remains of a destroyed legacy item: the highest ritual that was done |
| `OW_LEG_BROKEN_N` | item int | remains: how many ability slots the plan had |
| `OW_LEG_BROKEN_TABLE` | item string | remains: the personal cost table the owner used (not the ability table) |
| `OW_LEG_BROKEN_OWNER` | item string | remains: the owner's uuid |
| `OW_LEG_BROKEN_SAVE` | item int | remains: which save a single-save cost fell on (1 Fortitude, 2 Reflex, 3 Will) |
| `OW_LEG_REMAINS` | item int | on an intact legacy item of one's own: its "leaves remains when destroyed" was set by the legacy (removed when it is given up). Not a mark of remains (that is OW_LEG_BROKEN) |
| `fork_boats` | table | Request 709: a race's own crafts; see docs/CRAFTING-NATIVE.md. |
| `OW_REINC_RACE` | creature int | Request 711: the racialtypes.2da row it was born as, plus one, while reincarnated; with it `OW_REINC_STR`, `OW_REINC_DEX`, `OW_REINC_CON` (the ability adjustments in place of the race's) and the strings `OW_REINC_LOOK`, `OW_REINC_CHOICE` (the first body, for the undo). |
| `OW_REINC_STR` | creature int | Request 711: the Strength adjustment the reincarnation gave. |
| `OW_REINC_DEX` | creature int | Request 711: the Dexterity adjustment the reincarnation gave. |
| `OW_REINC_CON` | creature int | Request 711: the Constitution adjustment the reincarnation gave. |
| `OW_REINC_LOOK` | creature string | Request 711: the looks of the body it was born in. |
| `OW_REINC_CHOICE` | creature string | Request 711: the race choices made in that body. |
| `OW_DIED_OF_DEATH_EFFECT` | creature int | Request 711: 1 while dead of a death effect; cleared on raising. |
| `OW_LANG_MIND` | 生物：整数非 0 或效果标签同名。心灵影响的巧言术：听懂、会说所有口语，对免疫心灵影响的生物无效（需求 706） |
| `OW_CREATED` | 物品整数：造出来的东西，不能当施法材料（需求 706） |
| `OW_SONG_CAST_` | 生物整数（后接职业_环级，引擎内部）：休息以来用丹尼尔之歌施放的法术数（需求 696 G） |
| `OW_SONG_OVER` | 生物整数（引擎内部）：休息以来超出每日法术量施放的次数（需求 696 G） |
| `OW_SONG_BAN` | 生物整数：到这个历法小时数之前不能施 5 环以上法术（丹尼尔之歌的头痛，需求 696 G） |
| `OW_FEATSTACK_` | 生物整数（后接专长行号，引擎内部）：该专长被再挑的次数（`fork_variant` 的 Repeat，需求 699；降级时扣回） |
| `OW_ELEMWHIRL_DAY` / `OW_ELEMWHIRL_USED` | 盔甲整数：旋风盔甲当日与已用次数（460） |
| `OW_WISH_ENCHANT` | 角色整数：开着的祈愿附魔，值＝施法者等级（459） |
| `OW_WISH_BLANK` | 物品整数：祈愿凭空造出、还没附魔的物品（459） |
| `OW_THEME_CAST` / `OW_THEME_PROJ` / `OW_THEME_IMPACT` | 角色整数：法术专旨外观三段（施法手势／飞行物／命中），fork_spellfx 行号+1，0＝原样（458） |
| `OW_THEME_SPELL_0`–`OW_THEME_SPELL_9` | 角色整数：各环的专旨法术，spells.2da 行号+1（457） |
| `OW_THEME_SPELL_` | 上一行变量名的前缀（457） |
| `OW_FORM_SET_STR` / `OW_FORM_SET_DEX` / `OW_FORM_SET_CON` | 角色整数：当前形态直接给定的属性值（456） |
| `OW_RUNEWORD_REPLY` | 角色整数：可以回话的对象（453） |
| `OW_ON_RUNEWORD` | 事件：话语之环传出一句话（453） |
| `OW_SHIFT_GRANT` / `OW_SHIFT_GRANT_CL` | 角色局部变量：法术临时授予的变身规则与施法者等级，用一次即清（451） |
| `OW_SHIFT_QUICK_` | 角色字符串（后接规则名）：10 个快捷格的形态（451） |
| `OW_SHIFT_SPENT` | 角色字符串：变身能力已用掉的次数，休息清除（450） |
| `fork_shiftability` | 表：蓝图能力哪些是特异能力（450） |
| `OW_SHIFT_LEARNED` / `OW_SHIFT_MOVED` | 角色字符串：记下的变身形态；角色整数：PRC8 旧清单已搬过（449） |
| `fork_shiftform` / `fork_shiftlimit` | 表：内建形态图鉴、按等级开放的种类与体型（449） |
| `OW_ON_SHIFT` | 事件名（前后缀 _BEFORE／_AFTER）：需求 657 变身与变回 |
| `OW_SHIFT` / `OW_SHIFT_SKILL` | 效果标签：需求 657 的变身效果、变身附带的技能加值 |
| `fork_shiftprofile` | 表：需求 657 各种变身来源的得失（见 448） |
| `fork_spellfx` | 表：法术专旨外观分段，列 Slot Label Name Head Hand Ground CastHand Model Sound Vfx（见 458） |
| `fork_spelltheme` | 表：法术专旨外观预设组，列 Label Name Cast Proj Impact（见 458） |
| `OW_THINAUN_SOUL` | 物品对象变量：这把希瑙武器收着的灵魂（尸体对象） |
| `OW_ASK_PLACE`、`OW_ASK_CREATURE` | 生物：等玩家选地点／生物的脚本名（需求 655） |
| `OW_SCRYKNOW_`（后接 标签/名字） | 观察者生物：对该目标的了解程度＋1（需求 655） |
| `OW_RELIC_SHUT` `OW_RELIC_CLAW` `OW_RELIC_HEROISM` `OW_RELIC_COUP` | 圣物（需求 651，引擎自己写）：连接关闭到何时、圣物爪记号、英雄气概与慈悲一击叠加效果的 Tag |
| `OW_RUNECIRCLE` `OW_RUNECIRCLE_LABEL` `OW_RUNECIRCLE_RADIUS` | 符文环放置物的标签与本地变量：种类、半径尺数（需求 534） |
| `OW_POWER_KEPT` | 效果 Tag：借来的异能，效果存续期间随时可显现（需求 577-8） |
| `OW_ELEM_SINCE` `OW_ELEM_HURT` | 元素耐力的计时（引擎自己写） |
| `OW_DRAGONCRAFT` | 物品字符串：龙类手工艺品种类（fork_dragoncraft 的 Label，需求 636） |
| `OW_DRAGON_ELIXIR` `OW_ELIXIR_WATER` | 龙血药剂效果的 Tag 与水中呼吸记号（引擎自己写） |
| `OW_DRAGON_AGE` | 生物整数 0–11：怪物龙的年龄段（采集用，需求 645） |
| `OW_SOUL_KEPT` | 生物整数 1：灵魂被监守獠牙武器扣住，不能复活（需求 582） |
| `OW_ELEMFLARE_UNTIL` `OW_ELEMFLARE_DAY` `OW_ELEMFLARE_USED` | 护甲上的变量：燃烧护甲喷焰到何时、哪一天、用了几次（引擎自己写） |
| `OW_DISPEL_HIGHER` | 效果 Tag：只有更高施法者等级的解除能解（需求 577-5） |
| `OW_POWER_LOST_` | 生物整数前缀＋spells.2da 行：1＝这项异能不能显现（需求 578-6） |
| `OW_ON_SPELL_EMITTER` | NWNX 事件（无 BEFORE／AFTER），对象＝施法者：EMITTER、SPELL_ID、TARGET、TOUCH、TAG。跳过＝这次照常从施法者放 |
| `OW_ON_SPELL_EMITTER_END` | NWNX 事件，对象＝施法者：EMITTER、TAG、REASON（used、expired、gone、cleared、replaced、far） |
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
| `OW_ON_FIRE_IN_AREA` | NWNX 事件（需求 441，无 BEFORE／AFTER，两套规则），对象＝区域物件：有火焰伤害（DAMAGE_TYPE_FIRE，抗性之前）落在它圈里的生物、可摧毁物件或门身上时，在伤害后一刻发一次：DAMAGER、TARGET、SPELL、AMOUNT。区域自己造成的伤害不算。没人订阅就什么都不做；脚本自己决定（移除区域、伤害里面的人） |
| `OW_ARTIFACT` | 物品整数（需求 441）：不是 0＝神器，`IsArtifact` 读它 |
| `OW_NATURAL_CRIT` | 生物整数（需求 442）：天生武器（创物武器）与空手的重击威胁起点，19＝19-20；不设照旧。只加宽，不会比武器原来的窄 |
| `OW_NATURAL_CRITMULT` | 生物整数（需求 442）：同上的重击倍数，不设或较小就用武器原来的 |
| `OW_ON_WARD_INSIDE` | NWNX 事件（无 BEFORE／AFTER），对象＝被挡的生物新出现在范围里：TAG、OWNER。不能跳过 |
| `OW_SENSE_SPELLS` | 生物，整数：感知范围（尺）。范围内有人用了它那组法术（fork_sensespell）或被跳跃移动时它会感知到，不需视线（蓝宝石龙“感知传送”）。两套规则都有 |
| `OW_SENSE_GROUP` | 生物，字符串：感知 fork_sensespell 的哪一组；空＝TELEPORT |
| `OW_SENSE_EVENT` | 生物，整数：感知到时跑它 OnUserDefined 的事件号；没设＝7310 |
| `OW_SENSE_JUMP_FT` | 模块，整数：同区域跳跃超过几尺才算（没设＝10） |
| `OW_SENSED_BY` `OW_SENSED_SPELL` `OW_SENSED_AT` | 生物：引擎写，最后感知到的施法者或被移动者（物件）、法术号（−1＝跳跃）、地点 |
| `OW_ON_SENSE_SPELL` | NWNX 事件（无 BEFORE／AFTER），对象＝感知到的生物：CASTER、SPELL_ID（−1 跳跃）。不能跳过 |
| `OW_COND` | 效果的第 4 个字符串：`OW_COND:状态名\|难度\|豁免`，引擎标的状态（着迷、不适）。脚本不要改 |
| `OW_BT` | 效果的第 4 个字符串：`OW_BT:类型名`，脚本用 OW_EffectBonusType 标的加值类型。脚本不要改（与 OW_COND 共用这一格，同一个效果只有一个） |
| `OW_ON_FASCINATION_END` | NWNX 事件（无 BEFORE／AFTER），对象＝着迷结束的生物：REASON（DAMAGE、ATTACK、SPELL、THREAT、SCRIPT）、BY。不能跳过 |
| `OW_SHAPE` | 区域效果的第 4 个字符串（跟 `OW_HIDE` 等标记用 `~` 隔开）：`OW_SHAPE:C\|半径`、`OW_SHAPE:R\|长\|宽`、`OW_SHAPE:G\|边长\|方格`（米），OW_ShapeAreaOfEffect 写。脚本不要自己拼 |
| `OW_HIDE` | 区域效果的第 4 个字符串：`OW_HIDE:搜索难度`（跟 `OW_SHAPE` 等标记用 `~` 隔开），OW_HideAreaOfEffect 写。脚本不要自己拼 |
| `OW_ABSORB` | 区域效果的第 4 个字符串：`OW_ABSORB:剩下的吸收量`（跟 `OW_SHAPE` 等标记用 `~` 隔开），OW_ShieldAreaOfEffect 写。脚本不要自己拼 |
| `OW_TRUTH` | 区域效果的第 4 个字符串：`OW_TRUTH:难度,豁免,豁免类型`，OW_TruthAreaOfEffect 写。脚本不要自己拼 |
| `OW_TRUTH_SR` | 区域效果的第 4 个字符串：`OW_TRUTH_SR:施法者等级,法术行`，OW_TruthZoneResistance 写（需求 260 追加五）。脚本不要自己拼 |
| `OW_LIGHT` | 区域效果的第 4 个字符串：`OW_LIGHT:亮度百分比`，OW_LightAreaOfEffect、OW_AreaLight 写。脚本不要自己拼 |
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
| `OW_ON_CALM_END` | NWNX 事件（无 BEFORE／AFTER），对象＝心神安定结束的生物：REASON（DAMAGE、ATTACK、SPELL、SCRIPT）、BY。不能跳过 |
| `OW_AURA_FEET_` | 生物变量前缀（int）：后接 fork_aura 列号，该灵光的半径（尺），盖过表上的 |
| `OW_FALLEN_` | 生物变量前缀（int）：后接 classes.2da 行，1＝该职业堕落（需求 420，PnP；脚本用 OW_Fallen 写，引擎读，随生物存档）；堕落职业的能力、灵能点失效，不能再升 |
| `OW_AURA_` | 效果标签前缀：OW_AURA_列号_尺数，引擎挂的常驻灵光（引擎写） |
| `OW_TRUESIGHT` | 生物局部整数：限距离真知的尺数；也可当效果标签前缀 OW_TRUESIGHT_尺数 |
| `OW_KENSAI_BROKEN` | 生物（与皮肤）局部整数：1＝剑圣破誓，等赎罪（PnP；引擎写，脚本可读） |
| `OW_KENSAI_ATONED` | 同上：1＝赎罪时还不守序，回到守序前不再判破誓（引擎写） |
| `OW_ENERGY_STRIKE_` | 效果标签前缀，后接伤害类型：天生武器命中多 1d6 该能量，重击再多（倍数−1）d10（能量爪） |
| `OW_ENERGY_STRIKE` | 武器物品局部整数＝伤害类型：同上，用于那件武器 |
| `OW_STEADFAST_SIGHT` | 生物局部整数或效果标签：视觉对幻影与幻觉免疫（坚定感知） |
| `OW_NO_LIE` | 生物局部整数或效果标签：不能说谎（唬骗必定失败、聊天的谎话说不出口） |
| `OW_HIDE_LIFE` | 生物局部整数或效果标签：生命迹象与思想被藏住（`OW_CreatureInfo` 的 LifeHidden） |
| `OW_EFFECT_END_` | 后面接效果的标签（OW_EFFECT_END_<标签>）。任何物件的局部字符串：它身上最后一个带这个标签的效果消失时跑的脚本 |
| `OW_EFFECT_END_EARLY` | 效果结束脚本跑之前引擎写的局部整数：1＝提早结束（驱散、移除），0＝时间到 |
| `OW_ON_KENSAI_FORSAKE` | NWNX 事件（剑圣身上）：ITEM、HOW（GIVEN、SOLD、DROPPED、STORED）、TO；跳过＝不算放弃 |
| `OW_ON_KENSAI_OATH` | NWNX 事件（剑圣身上）：REASON（ALIGNMENT、FORSAKE、SCRIPT、ATONED）、ITEM。不能跳过 |
| `OW_ABILITY_SLIME` | ow_inc 常数 "SLIME"：变形黏液的能力名 |
| `OW_CRAFT_ABOLETH_GLYPH` | ow_inc 常数 "ABOLETH_GLYPH"：底栖魔鱼符印的制造种类 |
| `OW_SLIME_NONE` | ow_inc 常数 0：没有变形黏液 |
| `OW_SLIME_TRANSFORMING` | ow_inc 常数 1：转变中 |
| `OW_SLIME_TRANSFORMED` | ow_inc 常数 2：已转变 |
| `OW_ON_INTERFERE` | NWNX 事件（无 BEFORE／AFTER），对象＝被干扰的生物：TAG、SOURCE、KIND（1 施法、2 表演）、SPELL_ID、DC。跳过＝这次不干扰 |
| `OW_CAST_TARGETS` | 施法者，字符串：脚本给下一次施法指定的目标（物件号用 `\|` 隔开），施法开始时引擎取走。用 `QueueCastTarget` 写 |
| `OW_PRECAST_OFF` | 模块：1＝关掉引擎自己的施法前检查（见“施法前检查”） |
| `OW_SPELLHOOK_STOP` | 模块：模块施法钩子（`X2_S_UD_SPELLSCRIPT`）设 1＝拦下这次原生处理的施放；引擎读后清零（需求 621） |
| `OW_PRECAST_PAYERS` | 模块：1＝所有施法者都付成分、要法器与材料包；没设＝只有玩家、玩家操纵的、玩家随从（需求 331） |
| `OW_PRECAST_PAYS` | 生物：1＝这个生物一定付成分，-1＝一定不付（压过 OW_PRECAST_PAYERS；需求 331） |
| `OW_COMP_UNITS` | 生物：fork_spellcomp Per＝2 的法术算几个单位，施法前由脚本设，付完清掉（需求 331） |
| `OW_UNHOLY_SYMBOL`、`OW_NATURE_FOCUS` | 物品 tag：邪徽（邪恶的牧师、圣武士要带）、冬青与槲寄生（德鲁伊、游侠要带）；神术法器按职业分种类，见“施法前检查”（G10，`ForkFocus`） |
| `OW_PARTY_CARRY_PCT` | 模块整数：PnP 子规则 PartyCarry（队伍分担负重，预设关）开着时，玩家的负重上限加上每个活着的随从自己负重上限的这个百分比（没设＝50）；随从自己不加；`ForkPartyCarry` |
| `OW_FOLLOWER` `OW_PARTY_LEADERSHIP_MAX` `OW_LEADERSHIP` | 需求 434（PnP 子规则 PartyLeadership 开着）：`OW_FOLLOWER` 生物整数，1＝这个 Henchman 是追随者（引擎在 AddHenchman 时写；没有这个标记的一律当部属，旧存档不动），追隨者不升級；`OW_PARTY_LEADERSHIP_MAX` 模块整数，有领导力专长的玩家同时带的 Henchman 总数上限（含部属），没设＝6；`OW_LEADERSHIP` 生物整数，1＝当作有领导力专长（给没有这个专长行的内容用） |
| `OW_KOBOLD_RITE` `OW_KOBOLD_RITE_GREATER` `OW_KOBOLD_RITE_SPELL` | 生物整数（需求 436，只 PnP，`ForkKoboldRite`）：1＝做过龙行仪式、1＝做过高等龙行仪式、所选法术列号＋1。仪式做完引擎写，旧存档没有＝没做过；脚本可读，也可写来补数据。高等仪式让术士等级视同 +1（法术位、已知法术、施法者等级，不给魔宠等别的益处）；所选的 1 级术士法术成了类法术能力，每天 1 次（有表上的龙力储能专长则 3 次），休息（每日冥想）后恢复，施法者等级＝人物等级 |
| `OW_CASTSHIFT_CLASS` | 神圣转变的选择（需求 445，生物整数）：职业行＋1，没有＝第一个神术职业；请求 cast-shift 或 `ChooseCastShiftClass` 设 |
| `OW_LEGEND_LOC` `OW_LEGEND_LOC_` `OW_LEGEND_LOC_SPENT_` `OW_LEGEND_LOC_SEEN_` | 传奇地点（需求 439，只 PnP，`ForkLegendLoc`）：`OW_LEGEND_LOC` 区域、触发器或区域效果物件上的字串＝fork_legendloc 的 Id，站进去的玩家可得该地点奖励；`OW_LEGEND_LOC_` 加 Id，生物整数，1＝永久得到，大于 1＝限时的（结束游戏小时＋2）；`OW_LEGEND_LOC_SEEN_` 加 Id（生物整数，得到过）；模组整数 `OW_LEGEND_LOC_SPENT_` 加 Id 不是 0＝这地点的好处没了（脚本设，引擎只读）。模组上另有引擎写的 Id 加 _AT（上次有人得到的游戏小时＋1，一周一人、一夜一人用） |
| `OW_COMPONENT_POUCH` | 物品 tag：施法材料包（PnP 子规则 ComponentPouch 开着时，付成分的施法者施放 fork_spellcomp M＝1 的法术要带；需求 331） |
| `OW_NO_COMP_REMIND` | 生物整数（需求 444）：不是 0＝这个玩家不再收到缺材料的 component-lack 通知（请求 component-remind 设；施法照样被拒并有讯息） |
| `OW_HOLY_SYMBOL` | 物品 tag：圣徽（同上，神术施法者施放 DF 不为 0 的法术要带；需求 331） |
| `OW_POUCH_GIVEN` | 生物：引擎已发过施法材料包（第 1 位）、圣徽（第 2 位），丢掉不再补（需求 333，`ForkComponentPouch`） |
| `OW_PRECAST_DONE` | 施法者：通过引擎施法前检查的那次施法，法术脚本跑的时候＝法术号，跑完拿掉。用 `OW_PreCastDone()` 问 |
| `OW_ON_PRECAST` | NWNX 事件（无 BEFORE／AFTER），对象＝施法者：SPELL_ID、CLASS、LEVEL、TARGET。跳过＝失去法术 |
| `OW_NEXT_SPELL_DAMAGE` `OW_NEXT_SPELL_DAMAGE_UNTIL` | 施法者，整数：下一个造成伤害的法术对每个目标多几点；到期的规则时间（秒，0 或没有＝用掉为止）。第一个造成伤害的法术用掉。用 `NextSpellDamage` 写（见“下个法术加伤”） |
| `OW_NEXT_SPELL_DAMAGE_NOT` | 施法者，字符串：`Good;Lawful` 这样的阵营表（需求 345）：下一个造成伤害的法术／异能（异能在这里就是法术）对这些阵营的生物不加伤，法术照样打到它们；用掉时（或过期）清掉，与 `OW_NEXT_SPELL_DAMAGE` 同时设 |
| `OW_SHOWN_LC` `OW_SHOWN_GE` | 生物：侦测阵营看到的阵营（ALIGNMENT_* 常数；0＝真实阵营）。只在 PnP（见“侦测看到的阵营与狡诈魔法”） |
| `OW_SUBTLE_MAGIC` | 生物：狡诈魔法，1＝难度 15＋法术的施法者等级，大于 1＝以该数值代替 15 |
| `OW_ATTITUDE` | 生物：对野性共鸣的态度，1 敌对～5 乐于帮忙（见“野性共鸣与跟动植物说话”） |
| `OW_DOMESTIC` | 生物：家养动物，没写态度时算漠不关心 |
| `OW_TALK_ANIMALS` `OW_TALK_PLANTS` | 生物：能跟动物、植物说话（与动物交谈、与植物交谈） |
| `OW_PLANT` | 任何物件：算植物，能被与植物交谈问话 |
| `OW_TALK_` | 动植物或区域：字串 OW_TALK_ 加问题编号（1～4），改写跟动植物说话的那个回答 |
| `OW_ANIM_LEFT` `OW_ANIM_LEASH` `OW_ANIM_ROOT` | 生物：受 `AnimatePlant` 指挥时剩几秒（浮点）、拴绳米数（浮点，0＝不限）、扎根位置字串 x,y,z；引擎写，`PlantRest` 清。脚本可读 |
| `OW_AWAY_LEFT` | 生物：`SendAway` 送走后还剩几秒（浮点，引擎倒数；脚本可读，删掉不会让它回来，用 `ComeBack`） |
| `OW_EPIC_OWED_` | 生物：`OW_EPIC_OWED_<职业列>_<效果>`＝`fork_classextend` 还欠几次选择（`BONUS_FEAT`、Pick 1 的列）。用 `ClassExtendOwed` 问、`ClassExtendPick`／`ClassExtendPaid` 结清；脚本也可直接读 |
| `OW_WEEK_` | 生物：`OW_WEEK_<专长>`＝每周回复的专长这一周从战役第几小时算起（第一次用掉时记下，满 168 游戏小时次数全回；需求 251）。引擎自己写，脚本只读 |
| `OW_WEEKUSED_` | 生物：`OW_WEEKUSED_<专长>`＝这一周已经用掉几次。休息不清；引擎自己写，脚本只读 |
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
| `OW_ON_POWER_MANIFEST` | NWNX 事件（无 BEFORE／AFTER，需求 396），对象＝显能的生物，在灵能点付了、槽扣了之后：SPELL_ID、POINTS（这次花的点数，含加强）、CLASS、CASTERLEVEL、TARGET。物品施放不发。吸取灵能点的光环脚本用它：找附近的生物，调 `OW_PowerPointsDrain`。只桌面规则的灵能点会真的被扣；经典规则下 PRC 自己的池子不经这里 |
| `OW_WEAPON_COUNTS_AS` | 生物字符串（也可以是效果标签前缀 `OW_WEAPON_COUNTS_AS:Evil;Magic`，两处都算），需求 396：它的每一击对伤害减免算作这些性质：Magic、Epic（含 Magic）、Good、Evil、Lawful、Chaotic、Silver、ColdIron、Adamantine、Bludgeoning、Piercing、Slashing，`;` `,` `+` 隔开，不认得的略过。只桌面规则（经典规则看伤害力，没有性质）。光环类能力（邪恶、善良、混乱、秩序、魔法光环）用 |
| `OW_ALIGNED_ATTACK` | 生物字符串（需求 469，发条修理匠「阵营攻击（守序）」；只 PnP）：Lawful／Chaotic／Good／Evil，多个用 `;` 分隔。它的天生武器（生物武器）对伤害减免算作这些阵营；手里拿的武器不算。要让所有打击都算用 `OW_WEAPON_COUNTS_AS`。经典规则无作用。 |
| `OW_MOTIONLESS_DC` | 生物整数（需求 469，植园守卫「静止不动」；只 PnP）：它没在移动（速度≈0）、也不在战斗时，观察者要用侦查（Spot）对这个 DC 才看得出它；一动或开打就失效。DC 取代躲藏对抗（不再加「静止躲藏者」的 −5），静止时连声音也不会被听到。已经看到它的观察者在视线内继续看得到（同躲藏）；真视对它无效。经典规则无作用。 |
| `OW_PSI_DRAIN` | 暂时灵能点的标签：`OW_PowerPointsDrain` 给拿的人的暂时点数用它（同标签只留不比它小的一份），需求 396 |
| `OW_MINDLINK` | 生物（字符串）：心灵链接对象的物件号，逗号隔开（需求 421 补，见 OW_MindLink） |
| `OW_TELEPATHY_LINK` | 生物（物件）：心灵传话联结的另一端（见“复制异能、心灵传话……”）；`OW_TELEPATHY_LINK_LEFT` 存剩下的秒数 |
| `OW_TELEPATHY_LINK_LEFT` | 生物（浮点）：心灵传话联结剩下的秒数 |
| `OW_PSICRYSTAL` | 生物（物件）：主人的灵晶 |
| `OW_PSICRYSTAL_OF` | 生物（物件）：灵晶的主人 |
| `OW_PSICRYSTAL_NOSHARE` | 生物（主人）：1＝自己显现的个人灵能不与灵晶分享 |
| `OW_PSICRYSTAL_DELIVER` | 生物（主人）：1＝触碰范围的灵能由身旁的灵晶代为送达（主人显能者等级 3 起） |
| `OW_SHARE_ONTO` | 生物（施法者）：1＝射程自身的法术与灵能改施在接触到的伙伴身上（见“复制异能、心灵传话、灵晶”） |
| `OW_SHARE_ONTO_WITH` | 生物（物件）：脚本指定代替自己承受法术的伙伴（例如坐骑）；没设＝魔宠，其次动物伙伴 |
| `OW_STAY` | 生物整数：1＝它的跟随命令原地等着不动（需求 518，灵晶留在别处；设回 0 又跟着走） |
| `OW_LINK_RANGE` | 生物整数（米）：它当发出者时，施法者离它超过这个距离就结束（REASON far；需求 518；灵晶没设＝1 英里） |
| `OW_PSICRYSTAL_CARRIED` | 生物（灵晶）：1＝主人带在身上，一律算在身旁 |
| `OW_PSICRYSTAL_CHANNEL` | OW_SpellEmitter 的标签：发出点是自己的灵晶时，不要求施法者看得见它 |
| `OW_HARDNESS` | 生物：硬度。每一下伤害先扣这么多（先扣物理，再扣能量），在伤害减免之前；精金一类照物品规则可无视小于 20 的硬度 |
| `OW_ACT_NEXT` | 生物：1＝下一轮最先行动（OW_ActNext 设，回合制新一轮开始时用掉） |
| `OW_TRACE_MAX` | 模块：每个物件留几条最近的事（默认 100；见〈最近的事（Trace）〉） |
| `OW_TRACE_HOURS` | 模块：最近的事留几个游戏小时（默认 24） |
| `OW_TRACE_OFF` | 模块：1＝不记最近的事 |
| `OW_ETHEREAL` | 生物：1＝在以太状态（以太漫步、以太化、怪物以太化 724，P 法术脚本 `zh_p_ether` 设、结束时清）。暂行：位面系统还没有与物质位面重叠的以太位面，生物留在原区域，`OW_IsExtraplanar` 也照所在区域判断，不看这个变量。谁看得见以太生物看的是以太效果（`OW_SEE_ETHEREAL`） |
| `OW_HOME_OWNER` | 区域局部字符串：这是哪个角色的家（UUID，引擎写、脚本只读）。不符的玩家被请出去 |
| `OW_HOME_PLAYERID` | 区域局部字符串（引擎写）：主人的持久化玩家键（`CampaignDatabase.PlayerId`）。维护轮靠它替已经离开世界的角色存档，因为那时角色物件已经没了 |
| `OW_HOME_ACCESS` | 区域局部整数（引擎写，主人可改）：谁能进这个家。0＝只有主人（默认）、1＝主人的队友（`AssociateService.AllAssociates`）、2＝任何人。维护轮不再把被允许的访客请出去 |
| `OW_HOME_ROOM_COST`、`OW_HOME_YARD_COST` | 模块整数局部变量：添建第 N 间房的金币是前者乘 N（默认 1000），庭院的金币是后者（默认 2000）；设 0 就免费 |
| `OW_HOME_DOOR`、`OW_HOME_DOOR_TO` | 置放物 tag `OW_HOME_DOOR`＝家里通往别的房间的门（引擎用模块的 `ow_home_door` 蓝图摆，没有这个蓝图就只靠选单走）；整数局部变量 `OW_HOME_DOOR_TO`＝它通往的房间号（0 主房间，1 到 3 添建房间，9 庭院）。引擎写，脚本别改 |
| `OW_HOME_GUEST_STORE` | 主房间的区域整数局部变量（引擎写）：1＝主人允许访客打开家里的箱柜；没有或 0＝只有主人能开 |
| `OW_HOME_STAY`、`OW_HOME_STAY_TYPE` | 生物局部变量（引擎写）：这只同伴被主人叫留在家里，记着主人的 uuid 和它原来的伙伴种类，随家存档；叫它跟着走就清掉 |
| `OW_HOME_ROOM` | 区域局部整数（引擎写）：这个家区域是家的第几间房，0 或没有＝主房间，1 到 3＝添建的房间。脚本别改 |
| `OW_HOME_LIMIT` | 区域局部整数（脚本或模块设）：这个家最多摆几件家具，比 `fork_homes` 的 Limit 列和默认 200 优先 |
| `OW_HOME_STORE` | 置放物 tag（引擎写）：新家里那只仓库箱。它属于区域而不属于家具（没有 OW_FURN_ITEM），所以不会被当成家具收进口袋，并且随区域一起存档。箱子本身来自模块蓝图 `ow_store`，模块没有就跳过一次 |
| `home` | campaign 数据库 `ow_homes` 的一列：这个角色家的整块区域（CAF，压缩）。引擎写，脚本别改 |
| `home_rooms`、`home_room_1`…`home_room_3` | campaign 数据库 `ow_homes` 的列（引擎写）：添建了几间房，以及每间添建房间的整块区域（CAF，压缩）。管理员清家用 `ForgetHome` 会一起删。脚本别改 |
| `home_broken` | campaign 数据库 `ow_homes` 的一列（引擎写）：一份读不出来的 `home` 被挪到这里再开新家，免得坏档被空房间盖掉。管理员可以从这里把旧档捞出来 |
| `OW_HOME_ENTRY` | 区域的模板 `ow_home` 里，这个 tag 的路标是回家后站的地方；没有就用第一个路标，再没有就用区域中心 |
| `OW_HOME_BACK` | 生物局部位置（引擎写）：进家前站的地方，离开时回到那里；没设就用模块入口 |
| `OW_HOME_` | 物品 tag 前缀的保留前缀，也是引擎给家区域起的 tag 前缀（`OW_HOME_` 加生物 id），模块自己别抢 |
| `OW_FURN_` | 物品 tag 前缀：这类物品在背包里使用＝在家园原地摆出家具，家里的家具被使用＝变回物品（见〈家園（Homes）〉） |
| `OW_FURN_PLACE` | 家具物品的局部字符串：摆出来时用哪个 placeable 模板（resref），例如 `ow_furn_chair` |
| `OW_FURN_ITEM` | 家具 placeable 的局部字符串（引擎写）：收起来时变回哪个物品模板（resref） |
| `OW_SCALE_X` | `SetObjectVisualTransform` 的通道 11：X 轴缩放，默认 1，与整体缩放（10）相乘（需求 394，见〈放置物的视觉变换、分轴缩放〉；ow_inc.nss 的常量） |
| `OW_SCALE_Y` | 通道 12：Y 轴缩放，同上 |
| `OW_SCALE_Z` | 通道 13：Z 轴缩放，同上 |
| `OW_SIT` | 放置物：非 0＝使用它就坐下（需求 394，见〈可坐的放置物〉） |
| `OW_SIT_X` | 放置物，浮点：座位相对放置物的 X（米，随放置物转） |
| `OW_SIT_Y` | 放置物，浮点：座位的 Y |
| `OW_SIT_Z` | 放置物，浮点：座位的 Z |
| `OW_SIT_FACE` | 放置物，浮点：坐的人朝向，加在放置物朝向上（度，默认 180） |
| `OW_SIT_ANIM` | 放置物，字符串：`chair`／`ground`／`lie`（默认 chair） |
| `OW_ON_SIT` | NWNX 事件：有人坐下（`STATE` 1）或站起（2），OBJECT_SELF＝放置物，`SITTER`＝坐的人 |
| `OW_REST` | 放置物：非 0＝床，使用它就躺下休息（需求 395，见〈家具的功能〉） |
| `OW_CRAFT` | 放置物：制作站种类（整数或字符串），使用它发 `craft-open` 通知 |
| `OW_LIGHT` | 放置物：非 0＝电灯，使用它切换亮灭 |
| `OW_LIGHT_COLOR` | 放置物，整数：灯色，原样放进 `furniture-light` 通知 |
| `OW_LIGHT_RADIUS` | 放置物，浮点：灯的半径，同上 |
| `OW_LIGHTS_OFF` | 区域字符串（引擎写）：关着的灯，`标签@X,Y,Z` 以 `\|` 分隔，随区域存档 |
| `OW_AI_ARG_`（前缀＋参数名）`OW_AI_RESULT` `OW_AI_REFUSE` | AI 城主工具的脚本约定（需求 494，表 fork_ai_tools）：脚本跑的时候，OBJECT_SELF 身上有 `OW_AI_ARG_<参数名>`（字串、整数、浮点数、对象，字串列表用 "|" 连成一个字串；没给的选填参数不设）。脚本把给模型的一句话写到字串 `OW_AI_RESULT`；拒绝就写原因到字串 `OW_AI_REFUSE`（有它就算没做，也不进历史）。脚本跑完引擎把这些全删掉，别拿来存东西 |

## 变量：内部

引擎自己记账，或给客户端、诊断用。

`OW_DRAGON_RITE`（生物整数，需求 425：龙裔重生仪式的阶段，1＝进行中、2＝时数满了等玩家选择，0＝没开始；`ForkDragonRite`，进存档） `OW_DRAGON_RITE_FAST` `OW_DRAGON_RITE_SLEEP`（生物整数：斋戒、睡卵已过的时数，单位千分之一游戏小时，各到 24000 为止；被打断就清掉）
仪式进行中的内部标记（需求 436，`ForkKoboldRite`，生物整数）：`OW_KOBOLD_RITE_STAGE`（1 斋戒、2 入定）、`OW_KOBOLD_RITE_KIND`（1 龙行仪式、2 高等）、`OW_KOBOLD_RITE_GEM`（所选宝石物品号）、`OW_KOBOLD_RITE_HOURS`（这一阶段已过的游戏小时，千分之一为单位）。
AI 城主裁定（需求 764，`AiDmSystem`，进存档）：生物字串 `OW_RULING_KIND`、`OW_RULING_WORDS`（有它＝在等裁定）、`OW_RULING_SCRIPT`、`OW_RULING_ANSWER`，生物整数 `OW_RULING_CL`、`OW_RULING_VERDICT`。脚本只读 KIND、VERDICT、ANSWER。
长时间工作（需求 766，`ForkLongWork`，进存档）：生物字串 `OW_WORKJOB_NAME`、`OW_WORKJOB_SCRIPT`，整数 `OW_WORKJOB_LEFT`、`OW_WORKJOB_ALL`、`OW_WORKJOB_SKIP`，浮点 `OW_WORKJOB_REACH`，对象 `OW_WORKJOB_TARGET`；结果 `OW_WORK_RESULT`、`OW_WORK_LEFT`、`OW_WORK_NAME`、`OW_WORK_TARGET`（脚本只读结果这组）。
需求 781（`ForkCastTargets`）：玩家生物字串 `OW_FEAT_TARGETS`（use-feat 带来的其余射线目标，等 fork_rays 里的法术施放时取走）。
需求 768（进存档）：生物整数 `OW_NEXT_IGNORERESIST`（脚本设；下一次用法术位施法时用掉，那次施法的能量伤害无视这么多点能量抗力，只桌面规则）；生物字串 `OW_SUDDEN_SCHOOL`（脚本设，spells.2da School 字母；有它时 突发超魔（OW_SUDDEN_META）只给这些学派的法术，用完一起清掉）；生物字串 `OW_SPONT_PICK_`（后接法术号，引擎记玩家选的弃法）、整数 `OW_SPONT_PICKED`。`fork_spont.2da` 新栏 `Total`（用若干 1 环以上已准备法术支付，环数和达到它；不能加超魔；可用来反制）、`ToDomain`（1：转成自己领域的法术，按领域环级；牧师不再自发治疗／伤害，但领域位可准备同环治疗／伤害法术）。
传讯术的链接（需求 457，`ForkMessageLink`）：`OW_MSG_LINK`（生物字串，"十六进制对象号:到期游戏秒;…"，双方各记一份，到期自动放掉，进存档）
雜項请求的记录（需求 459，`ForkCcohMisc`，进存档）：生物字串 `OW_CCOH_VFX`（视觉效果的 Tag，只供引擎找出玩家自己加的永久特效）、`OW_SCAB_`（后面接基础物品号）与 `OW_SCAB_DEFAULT`（前缀 `OW_SCAB_` 加基础物品号；刀鞘箭袋设定 "装备,卸下,没箭装备,没箭卸下" 四个翅膀号，-1＝不改；DEFAULT 对所有武器）；生物整数 `OW_AUTOIDENT`（玩家自己的自动鉴定开关；没设过就看模组同名整数）
变体选择的记录（需求 463、453，`ForkVariantPick`，进存档）：生物字串 `OW_VPICK_`（后接职业号、下划线、变体标签；值＝玩家选的域号，或「法术号@当时最高环」）

种族选择的记录（需求 457，`ForkRaceChoice`，进存档）：生物字串 `OW_RACEPICK_`（后接组名大写；值＝选了的专长 "专长,专长"，提前定下的结尾加 ";"，一个都不选定下＝"-"）
传奇地点进行中的内部标记（需求 439，`ForkLegendLoc`，生物）：`OW_LEGEND_LOC_RUN`（字串，正在做的地点 Id）、`OW_LEGEND_LOC_MINUTES`（浮点，已过游戏分钟）、`OW_LEGEND_LOC_PICK`（整数，1＝等玩家选专长）、`OW_LEGEND_LOC_RETRY_` 加 Id（整数，检定失败时那项能力分数＋1，须涨过才可再试）。

`OW_CARRIED_ASSOCS` `OW_CARRY_ASSOC`（生物：带着随从换区的记录，`ForkCarryAssociates`）
`OW_CONFUSION_ATTACKER`（生物：困惑时“攻击来源”的记录，`ForkConfusion`）
`OW_ENERGY_CHOICE`（生物整数：驱散能量治疗所选的能量，fork_energyheal 的 Type 空时读它，`ForkEnergyHeal`）
`OW_POSSESSION_DC`（生物：附身开始时存下的豁免难度，`ForkPossession`）
`OW_SYNERGY_SITUATION`（生物字符串：做检定的脚本设、清，fork_synergy 的 Situation 栏读它，`ForkFavored`）

`OW_NATURAL_TOUCH`（物品整数：≠0＝这件武器（含天生武器）按接触攻击打，PnP，需求 456 第 33 项，`ForkTouchWeapon`）

`OW_SPELLSCHOOL`（生物字符串：这个角色自己选定算某学派的法术，`法术号:学派字母;…`，需求 456 第 11 项，`SpellTable.ChosenSchool`）

`OW_POWER_RESISTANCE`（生物或所穿物品整数：灵能抗力，需求 467，`ForkPowerResistance`）

`OW_NO_AIR_UNTIL`（生物整数：NoAir 函数给的“没有空气”到世界时钟第几秒为止；到期自己清） `OW_NULLFIELD_WINKED`（生物字符串：在失效场里暂时消失的召唤生物要回到的地方） `OW_NULLFIELD_SHAPE_HP`（生物整数：变形被失效场暂停时，形体剩下的额外生命值，恢复时用回这个数，接口 321） `OW_SR_VERSUS`（效果第四个字符串的前缀：条件法术抗力的描述子位元）
`OW_CRY_FROM` `OW_CRY_AT` `OW_CRY_SAVE`（生物：听懂了哪些敌人的战吼、什么时候、豁免加值还在不在） `OW_CRIED_AT`（生物：这一边上次喊战吼的时间） `OW_PARLEY_TRIED`（生物：谁试过对它喊话停战） `OW_LANG_GUESS_`（生物整数前缀 `OW_LANG_GUESS_<语言>_<说话者标签>`：猜语言的结果） `OW_READ_`（生物整数前缀 `OW_READ_<语言>_<物件标签>`：解读文字的结果，−1 看出了大意，否则是失败时的等级＋1）

`OW_PNP_OFF` `OW_PNP_OFF2` `OW_PNP_OFF3`（模块：关掉的 PnP 子规则，World.PnpRules.cs；0–31 号在 `OW_PNP_OFF`，32–63 号在 `OW_PNP_OFF2`，第 0 位＝32 号，64–95 号在 `OW_PNP_OFF3`，第 0 位＝64 号，上限 PnpRuleLimit＝96，C# `World.PnpWith3`；没有 `OW_PNP_OFF2` 的旧存档＝32 号以后都开） `OW_SPK_F_`（生物：自发施法者换掉的法术 `OW_SPK_F_<职业>_<法术>`=1，Rules/SpontaneousLearning.cs） `OW_MANEUVERS_MOVED` `OW_DEATH_PANEL` `OW_DEATH_PANEL_HELP`
`OW_Bypass`（物品属性栏位，不是局部变量：伤害减免属性的穿透条件，`ReductionBypass` 写的；EngineTypes.cs `ItemProperty.Bypass`） `OW_Barred1` `OW_Barred2` `OW_AgeHrs` `OW_AgeLife`（角色档：年内已过小时数；古稀后还能活的年数，掷一次留着） `OW_AgePhys` `OW_AgeMent` `OW_AgeVer`（角色档：年龄已带来的身体、心智阶段 0–3，与年龄是否已按年龄规则选定；ForkAging.cs） `OW_ENERGY_SWAP`（能量替换中造出的放置物，如守卫刻文：伤害类型与施法者） `OW_GreatAbility`（升级记录条目：该级的超凡属性专长已计入属性） `OW_EPIC_SEEN_`（生物：`OW_EPIC_SEEN_<职业列>`＝fork_classextend 已结算到的职业等级） `OW_EPIC_OFF` `OW_PICK_OFF` `OW_PickGroups`（升级记录标记）（合法性检查重放旧等级时内部用）（合法性检查重放旧等级时设） `OW_EpicExt` `OW_EpicOwed`（升级记录条目：该级照 fork_classextend 升、用掉几个欠的奖励专长） `OW_EpicGranted`（角色档清单：登入补上与脚本给的外推专长；ForkClassExtend.cs） `OW_ANIM_PLANT`（生物：被指挥的放置物植物，整个状态存成 base64，时间到立回去；ForkPlants.cs） `OW_AWAY_PLOT`（生物：送走前的 plot，1 关 2 开，回来时还原；ForkSendAway.cs） `OW_COOP_BY` `OW_COOP_META` `OW_COOP_UNTIL` `OW_TRIGGER_META`
`OW_NATURAL_DICE`（物品字符串，如 2d8：fork_natural 的天生武器物品自己打的骰，战斗读它在怪物伤害属性之前，因为 iprp_monstcost 不一定有那个骰；需求 409） `OW_DRAGON_LOOK_WAS`（生物整数：真龙套上年龄外观时记的原外观编号＋1，年龄没有外观或龙不是真龙了就还回去；需求 410）
`OW_CRAFT_JOBS`（模块：进行中的魔法物品制作，ItemCreationJobs 记账） `OW_CRAFT_XP` `OW_CRAFT_CL` `OW_CRAFT_FEAT` `OW_CRAFT_GOLD_PCT` `OW_CRAFT_TIME`（模块：制作魔法物品的五个开关覆盖，ItemCrafting.cs）
`OW_INC_USED_`（前缀，生物整数：魂能光辉、完美塑魂、图腾化身、共享魂能防护今天各用了几次，后接能力名，休息清）`OW_INC_UNTIL_`（前缀，生物字符串：那个能力生效到的游戏时间，后接能力名）`OW_INC_RADIANCE`（生物字符串：魂能光辉当前的部分与数值，如 G:2）`OW_INC_SENSES`（生物字符串：新魂能系统给的感官标签，由 `ForkIncarnum` 管）`OW_INCARNUM_CG`（来源前缀：新魂能系统交给战斗接口的天生攻击与反击，`ForkCombatGrants.Revoke` 收回）`OW_INCARNUM_SHARE`（来源前缀：魂能光辉与魂能防护分享给盟友的加值，到时收回）。`OW_INC_`（前缀，生物整数：新魂能系统的状态，`ForkIncarnum.Carried` 带进别的模组） `OW_ENGULF`（吞入者整数：非 0＝照 MM3 泥土魔像「吞噬」：每轮对被吞者以主武器 +4 攻击一次（不用 OW_SWALLOW_DAMAGE 的固定伤害）；被吞者什么都不能做，只能每轮跟吞噬者做一次对抗擒抱检定，赢了出来；打吞噬者的伤害一半（取整）改由被吞者承受，吞噬者回复那一半；被吞者的攻击都被挡下；只 PnP，需求 440；配 OW_SWALLOW／OW_SWALLOW_HOLD 用） `OW_SWALLOW_SUFFOCATE`（吞入者整数，选项，泥土魔像不用：非 0＝被吞的生物没有空气，先憋气 2×体质轮再每轮体质检定 DC10 逐轮＋1，失败溺水，需求 440 泥土魔像）／`OW_SWALLOW_BREATH`（被吞者整数：已憋的轮数，引擎写） `OW_SHADOW_BLEND`（生物整数：非 0＝除了完全日光（室外白天）外都像「隐匿于无形」，潜行可以在被看着时进入，需求 440 影钢魔像「融入阴影」；日光法术不判断） `OW_POWERS_CHECKS`／`OW_POWERS_FAILS`（生物整数：鸦阁牧师驱散失败改重掷后做的力量检定次数与失败次数，需求 407；OpenWinter.PowersCheck 也计入） `OW_TERRAIN_HAZARD`（物件整数，被豁免的来源物件：非 0＝它是自然灾害（熔岩、流沙、雪崩），对它的反射豁免也加陷阱感知（`ForkClassCounts.TrapSense` 与德尔夫的陷阱豁免）；已是陷阱类豁免不重复加；只 PnP，需求 380 E28；脚本用 `ReflexSave(目标, DC, 类型, 来源)` 时来源要填这个物件；战斗内部的豁免〔`CombatSystem.SavingThrow`〕也带来源，陷阱感知同样生效） `OW_CHEAT_LOG`（玩家字符串：作弊台改动记录，JSON，需求 459） `OW_LOOK_OFF`（模块整数：1 关掉外观工坊，需求 459） `OW_LOOK_ORIG`（物品／生物字符串：第一次改外观前的原样，JSON） `OW_LOOK_DESC_ORIG`（字符串：改描述前的原样） `OW_MADNESS_DAY`（生物整数：中了疯狂诅咒的游戏日，需求 438） `OW_MADNESS`（它的智力降低效果标签） `OW_SHAPECHANGE`（生物整数：任意变身后的外观行＋1，需求 455） `OW_SHAPECHANGE_UNTIL`（它到什么时候） `OW_FORM_DAWN`（生物浮点：Rest 填 dawn 的形态到清晨变回，这个是定下的时间，需求 363） `OW_INC_TEMP`（魂裔牧师引导来的临时魂能素） `OW_INC_TEMP_UNTIL`（它到什么时候） `OW_INC_TOUCH_UNTIL`（魂触武器到什么时候） `OW_INC_CHANNEL_AT`（上次引导的时间） `OW_INC_N`（已塑的灵魂融合个数）`OW_INC_M` `OW_INC_C` `OW_INC_K` `OW_INC_L` `OW_INC_E`（前缀，后接序号＝每个已塑融合的融合行号、职业、占据的脉轮位元、链接的脉轮位元、投入的魂能点） `OW_INC_SHAPED`（1＝今天已塑过，休息结束清掉；新角色没有＝可塑） `OW_INC_DOUBLE`（脉轮位元：可以占据、链接两个融合的脉轮，双重脉轮专长写） `OW_INC_DAMAGE`（魂能伤害） `OW_INC_R_`（前缀：后接名字＝非灵魂融合的容器里投入的魂能点，如种族能力、专长） `OW_INC_ESSENTIA` `OW_INC_CAPACITY`（生物整数：种族、专长、物品给的魂能点、给每个容器加的魂容量，不跨模组带，由种族与专长重新算） `OW_INCARNUM_EFFECT` `OW_INC_EFFECTS`（效果标签与生物字符串：魂器给的真效果——AC、法术抗力、先攻、免疫、能量抗性——按魂器与魂能点增减） `OW_INC_RAPID` `OW_INC_REBIND`（生物整数：今天用掉的快速塑魂、重链图腾灵魂融合次数，休息后清零）`OW_INC_FX` `OW_INCARNUM_FX`（生物字符串：魂器给的类型加值的记录；`OW_INCARNUM_FX/` 是它们在 `ForkBonuses` 里的来源前缀） `OW_INC_LINKED_BY`（物品整数：生物号 + 1＝这件物品的魔法被他的脉轮链接压着；`ForkIncarnumLinks` 每 2 秒续 10 秒的物品抑制）
`OW_INC_ACT_`（前缀，生物字符串：灵魂融合主动能力冷却到的游戏时间，后接 fork_meld_act 的 Label）`OW_INC_ACTD_`（前缀，生物整数：一天一次的主动能力今天用过，休息清）`OW_INC_LOCALS`（生物字符串：灵魂融合以 `Local:` 写过的变量名，`;` 隔开）`OW_INCARNUM_ACT`（效果标签：灵魂融合主动能力造成的震慑／目眩／石化）`OW_INC_FLOCK_`（前缀，生物整数：魂能专长容器 `F<专长号>` 今天已注入，24 小时内不能改，休息清）`OW_INC_TEMPHP`（效果标签前缀，后接专长号：湛蓝健壮等注入时给的临时生命，休息移除）
`OW_DECIPHER_RANKS_` `OW_DISG_APP` `OW_DISG_BODY` `OW_DISG_CHECK` `OW_DISG_COLORS` `OW_DISG_GENDER` `OW_DISG_MODEL`
`OW_DISG_ON` `OW_DISG_PHENO` `OW_DISG_TAIL` `OW_DISG_WINGS` `OW_BURIED_AREA`（被埋时所在区域）
`OW_STH_DETECT` `OW_STH_DETECT_END` `OW_STH_FX` `OW_STH_FX_FROM` `OW_STH_LOCK_` `OW_STH_LOSS_` `OW_STH_OVER` `OW_STH_RES` `OW_STH_RES_FROM` `OW_STH_SEEN_` `OW_STH_SEEN_N` `OW_STH_SERIAL` `OW_STH_SIGHT` `OW_STH_SR` `OW_STH_SR_FROM` `OW_STH_WANT_META`（盗法者记账：偷来的法术、能力、抗力与豁免，Rules/ForkSpellthief.cs）
`OW_DRY_CHECK` `OW_DRY_COUNT` `OW_DRY_ROUND` `OW_DRY_DOWN`（离水倒下，WaterDependency.cs） `OW_SEA_AT` `OW_SOAK_AT` `OW_WET_AT` `OW_NATURAL_STR`
`OW_AIR_COUNT` `OW_AIR_ROUND` `OW_SWIM_BREATH` `OW_SWIM_DROWN` `OW_SWIM_OK` `OW_SWIM_ROUND` `OW_SWIM_UNDER`
`OW_ExpertiseStep` `OW_PowerAttackStep` `OW_FullRoundActionUsed` `OW_ImmediateActionUsed` `OW_MoveActionUsed`
`OW_StandardActionUsed` `OW_SwiftActionUsed`
`OW_EYE_ROUND` `OW_EYE_FACING` `OW_EYE_USED` `OW_EYE_ARCS` `OW_EYE_TOGGLED` `OW_STALK_CAST`（眼魔本轮用过哪些眼、哪个方向几只、哪些环数的法术柄；Rules/ForkBeholder.cs）
`OW_GOSSIP_` `OW_KNOW_` `OW_TRACK_AGAIN` `OW_WAGE_DAY` `OW_KNACK` `OW_SHARE_OFF` `OW_SHARED_BY` `OW_SHARED_SPELLS`
`OW_GRAPPLE` `OW_GRAPPLE_MARK` `OW_NET` `OW_ROPE` `OW_NL_DOWN` `OW_NL_STAGGER` `OW_NL_TICKING`
`OW_PLANE_PICK_ENTRY` `OW_PLANE_PICK_NAME` `OW_PSI_ADV_` `OW_PSI_SPENT` `OW_SANCTUM_AREA` `OW_SANCTUM_DAY` `OW_SANCTUM_X` `OW_SANCTUM_Y`
`OW_FATIGUE`（也是效果标签） `OW_FATIGUE_APPLIED` `OW_FATIGUE_WEATHER` `OW_UNTIL_REST_FATIGUE` `OW_UNTIL_REST_DRY`
`OW_DRY_HOURS` `OW_HUNGER_HOURS` `OW_THIRST_NL` `OW_HUNGER_NL` `OW_WEATHER_NL`
`OW_BREATH_NEXT_`（后接 fork_breath 的 Label 小写：喷吐冷却到什么世界时间，浮点，需求 426）
`OW_AMMO_`（后接 fork_breath 的 Label 小写：Hurl 行的携带发数，生物整数，第一次丢时按 Ammo 骰掷出，需求 469）
`OW_HURL_TARGET_`（后接 fork_breath 的 Label 小写：Hurl 行上一次瞄准的目标编号，生物整数）`OW_HURL_MISSES_`（同上，对这个目标已经失手的次数）`OW_HURL_HIT_`（同上，1＝已经击中那个方格，之后次次击中）（需求 469 岩弹，引擎自己记）
`OW_SOILED_WOUND`（生物字串：骰子 `2d4`，近战命中造成伤害后一轮再受这些负能量伤害，亡灵与构装不受，PnP，需求 469 墓土魔像）
`OW_ABSORB_FLESH`（生物整数：1＝会用 OpenWinter.AbsorbBody 吸收肉体的魔像）`OW_ABSORB_FEAT`（生物整数：现有的吸收能力的专长行号＋1，引擎自己记）`OW_ABSORBED`（生物整数：这具尸体已被吸收过，需求 469 第 3 项）
`OW_RUN_SECS` `OW_RUN_CHECKS` `OW_RUN_LAST` `OW_RUN_REST` `OW_FLY_STATE` `OW_FLY_DAY` `OW_FLY_SECS` `OW_DIVE_AC` `OW_ITEM_DAMAGE` `OW_TOTAL_DEFENSE` `OW_FIGHT_DEFENSIVELY` `OW_CHARGE_AC`
`OW_GRANTS` `OW_PERF`（环境变量）
`OW_LIED`（生物上次说谎的时间，一轮内算“这一轮说了谎”） `OW_DESICCATION`（生物身上的干枯伤害） `OW_SEEN_THROUGH`（说谎者身上：识破过他唬骗的生物编号）
`OW_TRACE`（区域、生物、物品的字符串：最近的事，一行一条，ForkTraces.cs）
职业面板（`ClassPanels.*.cs`）只读、由 A 线职业脚本写的变量：`OW_DET`（侦测类法术的结果：`OW_DET<法术>N`＝几项＋1，`OW_DET<法术>_<i>` 各项名称；ClassPanels.Divine.cs） `OW_WC_RECK`（战之歌者无反顾点数＋1，`zh_cl_wc_rview`） `OW_UNTIL_REST_DK`（龙之邻经典规则今天已休息） `OW_UNTIL_REST_DKCHAT` `OW_UNTIL_REST_DKTASK` `OW_UNTIL_REST_DKGIFT` `OW_UNTIL_REST_DKPLANE`（龙之邻今天已交谈、领差事、送礼、问位面；ClassPanels.Dragonkith.cs）
盗法者（ClassPanels.Spellthief.cs，盗法者脚本写）：`OW_STH_MODE` `OW_STH_WANT` `OW_STH_ENERGY`（偷取方式、想偷的法术、先偷的能量） `OW_STH_FUEL` `OW_STH_IMMEDIATE`（20 级：直觉动作用窃得的能量） `OW_STH_NOABSORB` `OW_STH_FX_END` `OW_STH_FX_SPELL`（偷来的法术效果到期时间与法术） `OW_STH_RES_END` `OW_STH_RES_TYPE` `OW_STH_RES_AMOUNT`（偷来的抗力） `OW_STH_SR_END` `OW_STH_SR_AMOUNT`（偷来的法术抗力） `OW_STH_SIGHT_END`（秘法视觉到期） `OW_STH_N` `OW_STH_`（窃得法术几份，各份 `OW_STH_<i>_<栏>`）
`OW_TURNED` `OW_COWER` `OW_COMMANDED`（效果标签：被驱散、畏缩、被控制，`Combat/ForkTurning.cs`） `OW_FORECAST_AT`（上次预测天气的游戏时间，浮点）
NUI 窗口：`ow_turning`（中立牧师选驱散／震慑） `ow_survival`（生存的用途） `ow_focusbuy`（缺器材时买器材，G10）；NUI 客户端扩充（G10；原版 NUI 没有这些键，写了也只是被忽略）：标签（label）加 `font_size`（像素）、`font_bold`（1＝粗体）、`wordwrap`（true＝在标签框内自动换行，从上往下排）；画图清单的文字项也认 `font_size`、`font_bold`；画图清单的圆形与闭合折线 `fill` 填色修好了（以前终点重复起点，Godot 三角化失败，什么都没画）；区域天气 `AreaEnvironment.Forecast`（预报好的天气，`WeatherSystem.Roll` 依序取用）
开关总览（ClassPanels.Switches.cs，职业开关脚本写）：OW_SHARE_ONTO（射程“自身”的法术改施在伙伴身上，`zh_cl_ah_onto`；变量登记见“复制异能、心灵传话、灵晶”）；其余开关读各规则自己的变量。

## 资料表

表名超过 16 个字的（fork_supernatural、fork_weaponability、fork_creature_lang 等），V1.0 的 hak 只存前 16 个字；引擎读表时整名找不到会再找截到 16 字的名字（`ResMan.TwoDA`，2026-12-04），所以两种 hak 都读得到。新表还是尽量取 16 字以内。

| 表 | 栏位 | 用途 |
|---|---|---|
| `fork_invocation` | 新版邪术的邪术表（A13，`Rules/ForkInvocations`）：列 Label Name Class Grade SpellLevel Kind Spell PrcSpell Book：每行一个邪术 |
| `fork_utterance` | 新版真名魔法的言灵表（A16，`Rules/ForkTruenames`、`ForkTruenamesCast`）：列 Label Name Lexicon Level Normal Reverse Rounds RevRounds Save RevSave Effect RevEffect Book。Normal／Reverse 是 PRC8 真法术号（正／反），Effect／RevEffect 是 `ForkUtterEffects` 效果串，空＝那一面交回 PRC8 脚本 |
| `fork_mystery` | 新版暗影秘术的秘术表（A16，`Rules/ForkShadowcasting`、`ForkShadowcastingCast`）：列 Label Name Path Level Position Spell Target Rounds Save Effect Book。Level 0＝暗影基理；Position＝分支内第几个；Spell 是 PRC8 真法术号；Target self／target／ray；Rounds 可写 L（10L＝每级 1 分钟）；Effect 是 `ForkUtterEffects` 效果串，空＝交回 PRC8 脚本；学习时（新版开着）照 Path／Position 套原书分支规则 |
| `fork_inv_blast` | Label Kind Damage Save Effect Amount Rounds Living Mind IgnoreSR Area Feet PerDie VsRace VsEvil Native Ghost（A13，需求 621）：魔焰的异变与塑形各一行，决定伤害、豁免、效果、对谁有效、范围；后四列可省略（需求 624）：PerDie 每骰加多少伤害、VsRace 只对这个种族、VsEvil 1＝只对邪恶、Native 1＝职业给的，不必学会这个异变／塑形；Ghost 1＝打虚体不受 50% 无效（心灵之焰）。能量型异变（火冷酸电音）打虚体有 50% 无效（MM p.310） |
| `fork_inv_dice` | Class From Every Dice Max | 需求 624：不加魔焰师等级的职业按自己的等级加魔焰骰：从 From 级起每 Every 级加 Dice 骰，最多 Max 次（启迪之魂：394 2 2 1 5） |
| `fork_divine_gift` | Gift Feat | 需求 624：有这专长就会这种神之眷顾（1–8，见 `OW_DivineGift`） |
| `fork_natural_energy` | Local Kind Dice Type TypeLocal While | 需求 643（只 PnP）：见 ApiLevel 501。 |
| `fork_gunfx` | Weapon BaseItem Ready Shot Idle Walk Muzzle Sound Projectile Speed Path Beam Delay Barrel | 需求 631：`Weapon`＝fork_weapons.2da 行号（借用别的基底物品做的武器用它，例如借弩做的枪；有填就只认它），没填 `Weapon` 的行按 `BaseItem`；其余栏都可 ****。Ready／Shot＝模型的待机与射击动作名（手枪 `1hreadyr`／`1hstab`）；Idle／Walk＝叠在待机／走与跑上的手臂动作（Walk 写 `walk_` 开头，跑步用同名 `run_`）；Muzzle＝枪口闪光模型；Sound＝开火声（有填就不再放弓弦声，从射手处播）；Projectile＝飞向目标的模型；Speed 米／秒（默认 40）；Path＝空（直线）、ballistic、highballistic（抛物线，榴弹）；Beam＝RRGGBB，画一道光束代替弹体（激光）；Delay 开火时刻秒（默认 0.25）；Barrel 枪口在手前方多少米（默认 0.4）。服务器与客户端都读 |
| `fork_choice` | Label Name Trigger Options Count Result Repick Script System Unless Repeat Optional Prereq Else | 需求 654、667、670：职业或专长要求的选择。Label＝存放用的键；Name＝题目（文字或 TLK 号）。Trigger（`;` 分隔，任一成立）＝`feat:<行>`、`class:<行>:<级>`、`local:<生物整数名>`、`level:<专长>:<人物等级，用 \| 分隔，even＝每个偶数级>`（持有专长起每到一个等级选一次；末尾加 `:all`＝持有前到过的也算）、`each:<职业>`（该职业每级选一次）。Options＝`feats:<行;行>`、`skills:*` 或行号、`abilities:*` 或 0–5、`weapons:*`／`weapons:proficient`／baseitems 行、`deityweapons:<神祇没写时 weapons: 用的内容>`（`fork_deity` 的 `Weapon` 列）、`domains:*` 或行号、`powers:<环级>[:<职业行>]`（灵能职业清单上该环的异能）、`anyfeat`、`spells:<spells.2da 栏>:<上限表>`（上限表列 Level、Max、Top；不列要经验成分的法术）、`table:<2da>`（列 Value 或 Feat，选填 Name、Feat、Desc、Icon、Not）。Count 每次选几项（默认 1；`class:<职业>:<级 \| 分隔>`＝每到一级多一个）。Result（`;` 分隔）＝`feat`、`featmap:<baseitems 列名>`（两者后面可加 `@<触发>`，到那时才给）、`skill:<n>`、`power`（学会所选异能，XPH 潜藏天赋；灵能点由专长在 `fork_psifeats` 给）、`local:<名>`。Repick 1＝可改最后一次、`rest`＝每次休息后重选；Script＝选完跑的脚本；System＝所属系统代号（`fork_system`，如 ONECHOICE，没开不问）；Unless（`;` 分隔）＝`effect:<标签前缀>` 或 `local:<整数>`，有的角色不再问；`token:<名>`＝PRC8 存的该整数有值就不问，`token:<名>#`＝`<名>1`、`<名>2`…有值几个就少问几次（照 PRC8 `GetPersistantLocalInt`：玩家自己的角色读角色数据库，其余读生物变量）；Repeat 1＝多次可选同一值；Optional 1＝可跳过；Prereq 1＝只列先决条件满足的专长；Else＝要给的专长已有时改从这个来源另选一个。该选时玩家端自动弹窗。 |
| `OW_INV_BRIMSTONE` | 生物整数（A13，引擎写）：硫磺之焰的燃烧标记 |
| `OW_INV_HELLRIME` | 效果标签（A13）：寒霜之焰的敏捷 −4 效果，到期移除 |
| `fork_optional` | ModelHak TableHak Table From To（选填 PartRename、ToRow、Fallback） | 有装别的包时借用它的模型。ModelHak：放模型的 hak，几个用 `;` 隔开（整格加引号），缺任何一个就整行不用，原样记进缺少清单；这些 hak 排在最后查找，只添名字、不盖掉任何东西。Table／TableHak／From／To：从包里的同名 2da 取这些行填进本模组的空行（TableHak 几个用 `;` 隔开、新的在前，用第一个找得到的）；同一张表的几行合并后只挂一次。Table 写 `****`＝只挂 hak、不并表。PartRename（需求 275）`y:q`（几条用 `;` 隔开）：这一行 hak 里的部件资源 `p?y数字…`（`?`＝m 或 f；骨架、部件、贴图）只用 `p?q数字…` 的名字提供，模型、mtr、txi 里写的同样名字一起改（一个字母换一个字母；贴图内容不改）；用来让两个选了同一个字母的包并存。改了名的优先于包里原本同名的资源；同一个 hak 在两行写不同的 PartRename 会挂两次。PartRename 也能改部件号（需求 284）：`e:+200`（或 `e:?+200`，可用减号）把这一行 hak 里 `p?e数字_部件NNN` 的部件号全部加 200，`footl016>footl216` 只搬一个部件（两边部件名相同、长度相同；单个部件优先于整批偏移；超出 000–999 的不动；号码按包里原本的名字对）；用在只覆盖某个原版身形少数部件的包，让它不输给原版同名、也不撞别的包。模型、mtr、txi 里写的、且包里确实改了号的资源名一起改。同一格写几条时整格加引号。外观表自己加一列，RACE 填新字母；脚本可用 `ResManGetAliasFor` 判断装了没有。ToRow（需求 337）：包里 From–To 的行不放回同号，改放到本模组从 ToRow 起的空行（CEP 与 PRC8 行号冲突时用）；仍只填空行、不盖在用的行。Fallback：没装包时，ToRow（没写就用 From）起那几行的空行改成复制本模组这张表的第 Fallback 行（例：原版 VFX_IMP_MAGBLUE 那行），脚本不论装没装都有画面。Table 写 visualeffects 时，被拿到的行用到的 ProgFX_Impact／Duration／Cessation 所指的 progfx 行会一起从包里并进本模组 progfx 的空行（没有空行就接在最后），并把这三列改指向新行号；包里没有 progfx 表，或那几格没有对应行，就写 `****` |
| `fork_furniture` | Placeable Name Cost Function Item | 家具商品表：玩家在自己家里选单的「家具商店」买。Placeable＝家具的置放物蓝图，Name＝名字（文字或 strref），Cost＝金币，Function＝`Rest`（床，摆出来设 `OW_REST`）、`Light`（灯，设 `OW_LIGHT`）、`Craft:种类`（制作站，设 `OW_CRAFT`），不用就 `****`；Item＝要给的物品蓝图，`****`＝引擎做一张「家具契据」（能摆、收回来还是契据）。蓝图自己已设的功能不被盖掉。表不存在时没有家具商店 |
| `fork_homes` | Home | 房型表：玩家建家时能挑的几种区域模板。Home＝一个 `ow_home` 样子的区域 resref，第一行是默认；表不存在或全空时只有 `ow_home` 这一种。玩家挑的那一种记在 campaign 数据库 `ow_homes` 的 `home_style` 一列；模块后来不再提供那个区域时回落成默认，不会让人没有家 |
| `fork_armor` | Label Name AC MaxDex CheckPenalty SpellFailure Weight Cost Kind Druid Exotic Part | 原书的护甲类型（`Rules/ForkArmor.cs`），含扩展书（`Races of Stone`、`Races of Faerûn`、`Arms and Equipment Guide`、`Sandstorm`、`Stormwrack`、`Races of the Wild`、`Underdark`、`Serpent Kingdoms` 等）里那批异种甲。原版只按「胸甲部件给了几 AC」认护甲，所以同一 AC 的两种护甲分不开、原书十二种里缺了 Hide、Scale Mail、Breastplate、Banded Mail；这张表给一种护甲一个名字，`AC` 一项就把原版那套分开。物品用 `xArmorType` 指行：写字串＝`Label`，写数字＝行号；没写就看 `Part` 一栏有没有列到它的 `ArmorPart_Torso` 部件号；都对不上就回原版按 AC 查 `armor.2da` 的老路。`****` 的栏不回答、留给 `armor.2da`（`DEXBONUS`／`ACCHECK`／`ARCANEFAILURE%`／`WEIGHT`／`COST`），所以可以只改与原版不同的项。Weight 是十分之一磅。`Druid` 1＝德鲁伊可以穿（书里规定德鲁伊不穿金属，并列出哪些不是金属），`Exotic` 1＝穿它需要异种护甲专长；这两栏缺失或 `****` 一律当 0，所以早先写的表照常可用。表不存在时一切照旧 |
| `fork_armor` 栏 `ExoticFeat` | 需求 586-1：选填，异种护甲（Exotic＝1）这件甲的异种护甲熟练专长号（石之族裔「擅长异种盔甲」）。没有这个专长仍可穿，但攻击检定和力量、敏捷技能要吃它的防具检定减值（PnP）；栏可以没有 |
| `fork_dragontalk` | Text | 龙之邻的台词（职业脚本产生，Text＝strref）；职业面板的交谈按钮读同一行当标题（ClassPanels.Dragonkith.cs） |
| `fork_questrow` | Quest, Class, Title, Desc, Progress, Steps, Done, Feat, NeedFeat | 职业任务（A4 产生，接口需求 551／570）：`Class`＝classes.2da 行号（0＝任何人；有该职业等级或符合其他先决才显示）；`Title`、`Desc`、`Progress` 是 TLK 号，Progress 一条字串用 `|` 分四段（未接、进行中、条件满了、已完成）；`Done` 完成标记专长；`Feat` 按钮用的专长（面板当下有这个按钮，`use-feat` 就放行角色没有的专长，`ClassPanels.Offers`）；`NeedFeat` 可空。任务记录道具标签 `ZH_QUEST_LEDGER` 的本地变数 `ZQ_<任务>`（0 未接、1 进行中、2 完成）、`ZQS_<任务>`（已做几步），任务名全小写（ClassPanels.Quests.cs） |
| `fork_dragonaspect` | Label Name Desc Feat | 龙裔重生的龙之相（需求 425）：一行一个，Name、Desc＝strref（通知 aspects 的名与说明；也认直接写的文字），Feat＝选定时授予的专长（26679 心、26680 智、26681 翼）。aspects 的 id 用行号。表空＝没有可选的相，仪式完不成 |
| `fork_dragonrite` | Race Overlay | 龙裔重生：母种族（racialtypes 行号 0–5）→ 盖上去的行（293–298 龙裔甲）。**不在表上的种族不能做仪式**（通知 checks 的 race）。表缺＝没人能做 |
| `fork_dragonblood` | Feat | 龙裔重生可换成的要求龙血的 1 级专长（3837 龙尾、3838 龙翼），通知 choose.swapTo 的来源；表缺或空＝不提供交换 |
| `fork_koboldrite` | Label Feat | 狗头人龙行仪式（需求 436）：一行 Label＝storage、Feat＝专长「龙力储能」的 feat.2da 行号（有它、狗头人、3 HD 以上，仪式给的类法术能力每天 3 次，否则 1 次）；高等龙行仪式也要这个专长。表缺或没有 storage 行＝用 26682 |
| `fork_legendloc` | Id Label Name MinLevel Prereq Method Hours Minutes Check NoTake10 Charge Grant Duration Cap | 传奇地点（需求 439，只 PnP，PnP 子规则 LegendLocations）。Id 字串；Name 选填（strref）；Prereq 以 ; 分项：cursed（带着诅咒或负面魔法效果）、Level:n、Skill:技能:等级、Race:行，其余照 fork_feat_grant 的 Cond（Feat:行、Class:行:级数…）；Method：imprison（在地点里待满 Hours 游戏小时，自动开始）、meditate（请求开始，待满 Minutes 游戏分钟后掷 Check）、perform（请求，立刻掷一次 Check）、script（模组脚本用 OW_LegendLocComplete 宣告）；Check：skill:技能号:DC 或 ability:能力号:DC（0 力量…5 魅力）或 chance:面数:坏点（掷一骰，掷到坏点就失败，失败不限制重试），NoTake10＝1 不能取 10；Charge：none、one_per_week、one_per_night、one_per_year（模组记得最后得到的人，一周、同一游戏日或一年内再来被拒）、retry_after_raise（检定失败后该项能力涨了才可再试）；Grant 以 \| 分项：feat:行、feat_choice:行,行,…（玩家从符合先决的里选一个）、skill_focus:技能（该技能的技能专攻）、focus_or_choice:技能:行,行,…（已有技能专攻就改成从清单选）、skill_bonus:技能:值[:条件]、train_free:技能、bonus:项目:值[:类型]（项目写法同 OW_GrantBonus，冒号改成点，如 Skill.8、Check.All、Attack、AllSaves，负值就是惩罚）、reroll:次数[:种类]（给次数个一次性重掷效果）、break_curse（立刻解掉诅咒与负面能力／攻击／豁免／技能／AC／伤害效果）。专长类（feat、feat_choice、skill_focus、focus_or_choice、train_free）永久，再得一次不再要选专长；bonus、skill_bonus、reroll 持续 Duration。Duration：空＝永久；数字＝游戏小时；days:NdM*NdM＝骰子相乘的天数（如 days:d6*d6）；years:N＝N 年，到期自动收回加值，可再得。Cap：同时持有人数上限（0 不限；模组字串 OW_LEGEND_LOC_Id_HOLD 记名字@结束小时）。态度改友好、领导力加倍这类引擎没有的，脚本用 OW_LegendLocHas 问。打断（离开地点、战斗）就取消 |
| `fork_magic` `fork_class_magic` | Race Feat Local Kind Descriptor Subschool School Caster CasterRace CapToLevel Bonus（选填 Save、PerLevels） | 按描述子加减施法者等级与豁免；Save（只对 SAVE 行）1 强韧、2 反射、3 意志：只加在这一种豁免上，空＝全部（卓尔对法术的意志 +2）。PerLevels：每满这么多角色等级，加值再 +1（元素裔每 5 级 +1）。Kind `POSSESSION`：对附身的意志豁免加值（需求 98），Bonus 空＝取 Local 的值。Kind `DC`（需求 380 E44，幻术强化、识破难度）：加在这个生物施放的法术的豁免 DC 上（School／Descriptor 限法术，例：School I＝幻术；识破的意志豁免也用这个 DC）。Kind `DURATION`：这个生物施放的法术持续时间加的百分比，脚本用 OW_SpellDurationPercent(生物, 法术) 查，自己乘进持续时间 |
| `fork_rays` | Spell Count From Every Max Touch Script Interval | 射线法术：几道射线、谁掷触碰攻击、打一道的脚本（F1） |
| `fork_metamagic` | Meta Feat Cost Name | 新增的超魔（Meta 从 64 起） |
| `fork_metacut` | Feat Meta Cut | 专长减少的超魔升阶 |
| `fork_rod` | Key Name Price CasterLevel Spells Feats Props Effect Meta MaxLevel Uses Base Summon Align | 权杖（需求 397）。每一行是一支能打造的权杖；引擎自带一张（`ForkRods.BuiltIn`：DMG p.236 的超魔权杖：强效、延远、延时、极效、瞬发、默发，加 MIC／完美奥术的链发与能量替换〔酸冷电火〕，每种次级／一般／高等，共 33 行），模组有同名表就用模组的。**只往后加行，不改号**。**物品整数 `OW_ROD` ＝ 本表行号 ＋ 1**（0＝不是做出来的权杖；读取时减 1）。权杖是 base 44 空杖（蓝图 `nw_wmgrd002`，属性清空）。Key 短名；Name 英文（走字串表翻译，数字则当 strref）；Price 市价；CasterLevel；Spells 前置法术 spells.2da 行号，逗号分隔，可空；Feats 前置专长（超魔权杖是对应的超魔专长，选填，打造流程可读可不读）；Props 打造后挂上的物品属性，格式 `type,sub,cost,costValue,param,paramValue`，多个用 `;` 隔开，可空（超魔权杖是「施法：独有能力」每日 3 次，让权杖能被「使用」）；Effect 引擎对这支权杖做的事：`metamagic`、`withering`、`viper`、`enemies`、`metal`、`cancel`、`rule`、`thunder`、`absorb`、`alert`、`flail`、`lordly`、`python`、`immovable`、`security`、`flame`、`wonder`（见版本 101、103、106、112、113、114），空＝只有 Props；Base（选填）打造时的基础物品行，空＝44；Summon（选填）蟒蛇权杖变出的生物蓝图；Align（选填）打造者须有的阵营字母（见版本 114）；Meta 超魔权杖给的 METAMAGIC 值（含带数字的，如能量替换）；MaxLevel 能用在几环以下的法术（次级 3、一般 6、高等 9）；Uses 每日次数（超魔权杖固定 3，写在 Props 里；火焰扑灭权杖＝10，引擎读这一栏） |
| `fork_rod_wonder` | Min Max Kind Spell DC Arg | 惊异权杖（需求 397，版本 114）。掷 d%，Min–Max 含两端；引擎自带 DMG p.239 的一张（`ForkRods.BuiltInWonder`），模组有同名表就用模组的。Kind `Spell` `Delude` `Thoughts` `Rain` `Summon` `Blind` `Size` `Gems` `Petrify` `Nothing`；Spell＝spells.2da Label（字母不分大小写、忽略下划线）；DC 空或 0＝法术自己的；Arg 随 Kind，见版本 114 |
| `fork_deitydomain` | Deity Domain | 神祇给的领域（需求 96）：一行一个领域，别名用 `\|` 隔开 |
| `fork_powerres` | Feat Race Class MinLevel Value PerLevel | 灵能抗力（需求 467）：符合的行取最大值，Value＋PerLevel×（Class 的等级，没填 Class 就是总等级） |
| `fork_spellres` | Feat Race Class MinLevel Value PerLevel（选填 PerHD） | 法术抗力的常数＋每级（需求 470，PnP）：栏同 `fork_powerres`，符合的列取 Value＋PerLevel×等级（有 Class 算该职业等级，没有算全部等级），PerHD＝每个生命骰（职业等级减去不给生命骰的怪物职业级）加这么多，`fork_powerres` 也读这一栏；多列取最大，再与专长、物品等其他法术抗力来源取最大。例：纯种蛇人 Race=220 Value=14 PerLevel=1；吉斯 Value=5 PerLevel=1。经典规则不读，照 PRC 的固定值专长。 |
| `fork_metaquick` | Feat Meta | 有这个专长时，自发施法加上 Meta 里的超魔不再变成整轮动作（PnP 子规则「超魔」开着时；Meta 可多位相加） |
| `fork_autometa` | Feat Meta MaxLevel | 免升阶的超魔 |
| `fork_spellaccess` | Feat Column | 可学另一张法术表的法术 |
| `fork_summon` | Feat Class MinLevel Spell Kind Value ForUndead | 主人召出的生物加值（需求 380 的 E30、E46、E73，PnP）：主人有 Feat、Class 到 MinLevel 级、召它的法术是 Spell（都可空，至少写一项或 ForUndead）时，EffectSummonCreature 召出的生物得到加值，一次，紧跟在 Augment Summoning 之后。Kind：STR／DEX／CON／INT／WIS／CHA＝能力加值 Value；HP＝多 Value 点最大生命（现有生命跟着加）；AC＝天生护甲加值；ATTACK＝命中加值；FEAT＝给它专长 Value（feats.2da 行）；TEMPLATE＝给它 fork_template 的标签 Value。ForUndead＝1 只给不死生物（强化所造不死生物）。脚本用 CreateObject 做出来的不算召唤物，不加。C# `ForkSummonBonus` |
| `fork_spelllist` | Feat Class MinLevel Spell SpellLevel ToClass（选填 Known） | 把法术以某环加进施法职业的表（见“职业自己表以外的法术”） |
| `fork_spellpick` | Class Level Feat Count ToClass School Descriptor Lists MaxLevel | 升级时多学的已知法术，可从别的表挑 |
| `fork_extraslot` | Class Level Count CountArcane MinSpellLevel HighestOnce（选填 Feat OnlyFeatSpells） | 升级时给一个施法职业的额外法术位，环由玩家选。需求 401／402 选填：Feat＝有这个专长（已有，或这一级变体给的）才给这一行；OnlyFeatSpells＝`1` 时这行的位固定在 MinSpellLevel 那一环（Count 个，不用选，HighestOnce 不用，也不查职业已能施展到几环，由 Level 决定何时给），只能放 `fork_spelllist` 里同一个 Feat 的法术（准备法术时其余的位被占满就不能再放别的法术）；位也算进该环的额外位（法术位明细 `chosen`）。记在字符串变量 OW_EXTRASLOT_ 接职业行号（环）和 OW_EXTRASLOTF_ 接职业行号（`环:专长 …`），升级纪录可退回 |
| `fork_spellcl` | Feat Amount Spell | 需求 402（只 PnP）：有 Feat 的施法者用职业法术位施放 Spell（法术行号；`****` 或空＝`fork_spelllist` 里同一个 Feat 的所有法术）时，施法者等级加 Amount（可负，多行相加，最低 1）。射程、持续时间、伤害骰、穿透法术抗力、解除检定都跟着；物品、专长、灵能的施放不受影响 |
| `fork_spelllike` | Race Feat（选填 Template，需求 587）Spell AtWill Uses（可写 AGE＝龙的年龄段序号，需求 460③） CL（写 AGE＝龙的年龄段序号与术士等级取高；写 HALF 或 HD/2＝生命骰的一半，无条件舍去，最少 1，需求 470①） DcAbility MinHD | 需求 412（只 PnP）：种族（`racialtypes.2da` 行号）或专长（`feat.2da` 行号）给的类法术能力表；Race、Feat 填了几个就都要符合（至少填一个），还要生命骰够 MinHD（选填）。Spell＝`spells.2da` 行号；AtWill＝1 隨意施放（用了不扣、休息与否都在），否则每日 Uses 次（空＝1），休息回满。CL 大于 0＝固定施法者等级，否则取生命骰（`OW_SLA_CL` 照样可以拉高）；DcAbility（0 力量…5 魅力，空＝魅力）＝豁免 DC 的属性：10＋法术环数（`spells.2da` Innate）＋调整值。条目进特殊能力列（法术书、施放、`GetHasSpell`），引擎约一秒看一次，所以后来得到的专长、等级会补上，失去的会收回；经典规则下全部收回；不进存档（从表重算）。底栖魔鱼的幻影墙、幻化地貌、持续幻影、预置幻影、投射影像、蒙蔽就是这样登记（施法者等级 16，魅力） 需求 731：选填栏 `Su`＝1 是超自然能力，不引发借机攻击。 |
| `fork_spelllike` | Race Feat Spell AtWill Uses（选填 Variant Req Swift Per Pool 栏与 Uses／CL 公式见版本表 474；可写 AGE＝龙的年龄段序号，需求 460③） CL（写 AGE＝龙的年龄段序号与术士等级取高；写 HALF 或 HD/2＝生命骰的一半，无条件舍去，最少 1，需求 470①） DcAbility MinHD | 需求 412（只 PnP）：种族（`racialtypes.2da` 行号）或专长（`feat.2da` 行号）给的类法术能力表；Race、Feat 填了几个就都要符合（至少填一个），还要生命骰够 MinHD（选填）。Spell＝`spells.2da` 行号；AtWill＝1 隨意施放（用了不扣、休息与否都在），否则每日 Uses 次（空＝1），休息回满。CL 大于 0＝固定施法者等级，否则取生命骰（`OW_SLA_CL` 照样可以拉高）；DcAbility（0 力量…5 魅力，空＝魅力）＝豁免 DC 的属性：10＋法术环数（`spells.2da` Innate）＋调整值。条目进特殊能力列（法术书、施放、`GetHasSpell`），引擎约一秒看一次，所以后来得到的专长、等级会补上，失去的会收回；经典规则下全部收回；不进存档（从表重算）。底栖魔鱼的幻影墙、幻化地貌、持续幻影、预置幻影、投射影像、蒙蔽就是这样登记（施法者等级 16，魅力） |
| `fork_banschool` | Feat School NoCast | 专长放弃的学派 |
| `fork_pickone` | Class Level Feat School | 该级必须从中选一个专长 |
| `fork_abiluses` | Feat Base Ability | 每日次数＝Base＋属性调整值 |
| `fork_featmoreuses` | Feat Target Uses | 有 Feat 专长时，Target（多个用 ; 隔开）里原本有每日次数的专长每天多 Uses 次 |
| `fork_levelUses` | Feat Class Mult Add Div | 每日次数随职业等级 |
| `fork_stack` | Class What Base Match | 职业等级叠到别的职业给的东西：COMPANION 动物伙伴等级、FAMILIAR 魔宠等级、COMPFAMILIAR 动物伙伴兼魔宠、COMPFEAT（Base＝主人的魔宠能力等级，Match＝专长行号：到这个等级时升级发给主人，例如 13 级探视魔宠；同样受 DRUIDARMOR 限制）、FEATS（Base 职业按等级给、Label 含 Match 的专长，按两者等级和发放）、DRUIDARMOR（PnP 穿金属甲或拿金属盾失去神术与自然能力；金属盾＝物品 `OW_METAL`＝1，没设时小盾、大盾算（原书的轻钢盾、重钢盾），塔盾与 `OW_METAL`＝-1 不算；脱下后再 24 游戏小时（生物局部整数 `OW_DRUIDARMOR_UNTIL`＝到哪个 `GameClock.TotalHours`）；Base 填职业就只挡那个职业的法术，`****` 挡全部神术；只挡受誓约职业自己的能力：战士与盗贼的专长表都给的通用专长（`ProgressionRules.IsUniversalClassFeat`，PRC 的骑乘选单、结束魔法效果、战斗招式等）、角色另一个不受誓约职业也给的专长、回原形都不挡；玩家穿上违规的身甲或盾时提示）。COMPFAMILIAR 的动物伙伴算魔法兽，主人对它施无害法术（HostileSetting 不是 1）时 `GetRacialType` 回原本的种类；与主人交谈 5 级起、与同类交谈 7 级起（PHB p.53）；智力提高带来的技能点按生命骰补到聆听、侦察（各不超过生命骰＋3）；主人升级时在场的动物伙伴立刻更新，PnP 在场的魔宠离开；主人设 `OW_DELIVER_TOUCH` 时伙伴代送接触法术。另：PnP 动物伙伴等级＝德鲁伊等级＋巡林客等级的一半（PHB p.48），经典取两者较高（原版） |
| `fork_shield` | Label Name BaseItem Material AC CheckPenalty SpellFailure Weight Cost Kind Druid | 原书的盾种类（`Rules/ForkShield.cs`）。原版只有小盾、大盾、塔盾三种，木与钢不分，塔盾给 +3 而原书是 +4；这张表给一种盾一个名字，同一个 BaseItem 可以有多行（同一大小的木盾与钢盾只在重量与价钱上不同），由 `xShieldMaterial` 指认（`wood` 或 `steel`），没说材料就取该 BaseItem 的第一行。物品用 `xShieldType` 指行：写字串＝`Label`，写数字＝行号。`****` 的栏不回答、留给 `baseitems.2da`（`BaseAC`／`ArmorCheckPen`／`ArcaneSpellFailure`／`TenthLBS`／`BaseCost`）。表的顺序有讲究：没写材料的物品落在第一行，所以那一行要放与原版最接近的那种。`Druid` 1＝德鲁伊可以拿（木盾与兽皮盾），没这一栏就当 0。`MaxDex`（选填）：盾牌限制敏捷加值（塔盾 +2），`****` 或没这一栏＝不限；与护甲的上限取较低者，秘银再加 2。Weight 是十分之一磅。表不存在时一切照旧 |
| `fork_elembound` | Label Kind Element Price CL（选填 Init Resist GroundAtk GroundDmg IgniteDc Note） | 需求 582：元素束缚物品的属性，物品字符串 `OW_ELEMBOUND` 写 Label，见 ApiLevel 301 行 |
| `fork_dragonpart` | Label ResRef Min Max（选填 MinAge Dragon） | 需求 584：死去的真龙被龙匠采集出的部位物品（`Rules.ForkDragonParts.Harvest`），每具一次，见 ApiLevel 300 行；没有这张表或经典规则不采集 |
| `fork_dragoncraft` | Label Name Part Skill Price Dc Kind Note | 需求 584：龙匠（专长 ZH_Dragoncrafter）能做的龙类手工艺品（Dra 巨龙之书 p.116；`Rules.MundaneDragoncraft`，手艺制作窗的「龙类工艺」下拉）。Part：blood／bone／hide／fang（要的龙部位，靠 fork_dragonpart 的 Label 含 bone／hide／fang|claw|tooth 认）；Kind：armor（Label 以 light／medium／heavy 结尾）／shield／weapon／potion／cloak；Price＝龙类工艺成分的金币（自备部位便宜三分之一）；Dc 通常 25。没有这张表或经典规则就没有这些选项 |
| `fork_material` | Label Name Light Medium Heavy Shield Weapon PerLb Hardness HpInch WeightPct AsfCut CheckCut DexUp Lighter Druid Armor Weap Note | 扩展书的特殊材料（`Rules/ForkMaterial.cs`）：秘银、精金、黑木、龙皮、玻璃钢等。物品用 `xMaterial` 写 `Label`；旧的 `OW_MITHRAL`＝1 仍等于 `mithral`（表里有这一行就用表，没有用内置数字）。Light／Medium／Heavy／Shield／Weapon 是加价（护甲按轻中重），PerLb 每磅加价；WeightPct 重量百分比（50＝一半）；AsfCut 奥术失败减几点；CheckCut 检定减值减几点（最少 0）；DexUp 最大敏捷加几（无上限不变）；Lighter 1＝护甲类别轻一级；Druid 1＝不是金属（德鲁伊可穿）。`****`＝不变。经典规则不理会材料。价格、重量、检定、奥术失败、敏捷上限、德鲁伊判定都读这张表，硬度与每寸生命值只记录不使用 |
| `fork_weapons` | Label Name Borrow Prof Hands DmgS DmgM CritRange CritMult RangeFt WeightTenths Cost Type Special Source Note（选填 Icon） | 扩展书新增的武器（`Rules/ForkWeaponKind.cs`），不占 `baseitems.2da` 的行。物品做成 `Borrow` 那个 base item（外观、熟练、专长沿用它），再用 `xWeaponType` 写 `Label`（或行号）。选填列 `Icon`（需求 510，只 PnP）：写了图示资源名（小写，如 `ziw_xxx`），这件武器的背包、商店、装备栏、提示、地上、交易等一切物品图示都用它，整张画，不分部件；`****`、没有这一列、资源不存在时仍用借来的 base item 的图示。**重量、价钱、伤害骰、暴击范围与倍数、射程增量、伤害类型都生效**（只 PnP，经典规则照 base item；需求 480，`Rules/ForkWeaponStats.cs`）：`DmgS`（小型及更小的持武者）、`DmgM`（中型及更大）写 `1d6` 或平点 `1`，双头武器两端写 `1d8/1d6`（一个数就是两端一样）；`CritRange` 写最低威胁点数（`19`，`18/20` 读作 18）；`CritMult` 可写 `2/3`（双头武器两端各自的倍数）；`Type` 写 `B`、`P`、`S`，两个字母：双头武器且伤害写了两端时是两端各自的类型（`S/P`＝主端砍、副端刺），否则是同时（`P/S`＝刺砍，`B/P`、`B/S` 同理，`B/S` 用新的武器类型码 6）；读不懂的（`火`、`1d4或1d6` 等）退回 base item。写了 `或` 的格（`1d4或1d6`、`P或S`、`P/S或S`）是持用者择一（离别鉤的鉤尖与剑刃之类）：物品整数 `OW_WEAPON_MODE`＝0 取第一个、1 取第二个，没设取最后一个（通常是较强的）；伤害写了 `或` 时，`Type` 要么也写 `或`（逐个对应），要么写同样个数的字母（逐个对应）。熟练、武器专攻、强化重击等专长仍算在 `Borrow` 的 base item 上（已知取舍）。`RangeFt` 大于 0 时是射程增量（尺），取代 base item 的 `fork_weaponrange`。`Special` 栏没接。物品说明里的伤害、暴击、伤害类型也跟着表。`****`＝书上没给，退回借用的 base item |
| `fork_weapons` 栏 `MartialRace`、`FamiliarFeat`、`GroundPenalty` | 需求 698（只 PnP，选填）：`MartialRace`＝racialtypes 行号（`;` 隔开）、`FamiliarFeat`＝专长行号，任一符合时这把异种武器改看军用熟练（45；异种熟练照样算）。`GroundPenalty`＝持用者不在飞行时的攻击减值（足弓填 -4） |
| `fork_material` | Label Name Light Medium Heavy Shield Weapon PerLb Hardness HpInch WeightPct AsfCut CheckCut DexUp Lighter Druid Armor Weap Note（选填 PriceMult Masterwork AmmoAdd MagicAdd DimAsfCut SkillBonus DimRegen） | 扩展书的特殊材料（`Rules/ForkMaterial.cs`）：需求 508 选填三栏：DimAsfCut＝穿者在昏暗或黑暗里奥术失败再减几点（最低 0）、SkillBonus＝穿着时的无名技能加值（`hide:2;movesilently:2`）、DimRegen＝昏暗黑暗里每轮回几点生命（影绸）；秘银、精金、黑木、龙皮、玻璃钢等。物品用 `xMaterial` 写 `Label`；旧的 `OW_MITHRAL`＝1 仍等于 `mithral`（表里有这一行就用表，没有用内置数字）。Light／Medium／Heavy／Shield／Weapon 是加价（护甲按轻中重），PerLb 每磅加价；WeightPct 重量百分比（50＝一半）；AsfCut 奥术失败减几点；CheckCut 检定减值减几点（最少 0）；DexUp 最大敏捷加几（无上限不变）；Lighter 1＝护甲类别轻一级；Druid 1＝不是金属（德鲁伊可穿）。需求 481 选填三栏：PriceMult＝价格倍数（百分比，200＝普通品的两倍，只乘物品自己的基础价；材料的固定加价（Light…Weapon、PerLb、AmmoAdd、MagicAdd）一律在乘完基础物品的价格倍数（baseitems ItemMultiplier）之后才加，所以长剑的精金是 +3000；`****`或 0 以下不变）；Masterwork＝1 表示原书的倍数是「同类精制品」的倍数（龙皮、幾丁质、荒木护甲），精制品附加价（护甲与盾 150、武器 300、弹药每件 6）也一起乘，物品已带精制品性质（品质 86）则不再加；AmmoAdd＝弹药每件加几金币（箭、弩矢、弹丸；精金 60、鍍银 2…），写了它的材料，弹药不再付 Weapon 栏的加价；MagicAdd＝物品带任何魔法性质时多加几金币（寒铁、深红陨晶 2000，只 PnP）。`****`＝不变。经典规则不理会材料。价格、重量、检定、奥术失败、敏捷上限、德鲁伊判定都读这张表，硬度与每寸生命值只记录不使用 |
| `fork_weapons` | Label Name Borrow Prof Hands DmgS DmgM CritRange CritMult RangeFt WeightTenths Cost Type Special Source Note（选填 Icon） | 扩展书新增的武器（`Rules/ForkWeaponKind.cs`），不占 `baseitems.2da` 的行。物品做成 `Borrow` 那个 base item（外观、熟练、专长沿用它），再用 `xWeaponType` 写 `Label`（或行号）。选填列 `Icon`（需求 510，只 PnP）：写了图示资源名（小写，如 `ziw_xxx`），这件武器的背包、商店、装备栏、提示、地上、交易等一切物品图示都用它，整张画，不分部件；`****`、没有这一列、资源不存在时仍用借来的 base item 的图示。**目前只有重量与价钱生效**；伤害、暴击、射程由 `ForkWeaponKind` 提供，战斗还没接（接口需求 480）。`****`＝书上没给，退回借用的 base item |
| `fork_weapons` | Label Name Borrow Prof Hands DmgS DmgM CritRange CritMult RangeFt WeightTenths Cost Type Special Source Note | 扩展书新增的武器（`Rules/ForkWeaponKind.cs`），不占 `baseitems.2da` 的行。物品做成 `Borrow` 那个 base item（外观、熟练、专长沿用它），再用 `xWeaponType` 写 `Label`（或行号）。**重量、价钱、伤害骰、暴击范围与倍数、射程增量、伤害类型都生效**（只 PnP，经典规则照 base item；需求 480，`Rules/ForkWeaponStats.cs`）：`DmgS`（小型及更小的持武者）、`DmgM`（中型及更大）写 `1d6` 或平点 `1`，双头武器两端写 `1d8/1d6`（一个数就是两端一样）；`CritRange` 写最低威胁点数（`19`，`18/20` 读作 18）；`CritMult` 可写 `2/3`（双头武器两端各自的倍数）；`Type` 写 `B`、`P`、`S`，两个字母：双头武器且伤害写了两端时是两端各自的类型（`S/P`＝主端砍、副端刺），否则是同时（`P/S`＝刺砍，`B/P`、`B/S` 同理，`B/S` 用新的武器类型码 6）；读不懂的（`火`、`1d4或1d6` 等）退回 base item。写了 `或` 的格（`1d4或1d6`、`P或S`、`P/S或S`）是持用者择一（离别鉤的鉤尖与剑刃之类）：物品整数 `OW_WEAPON_MODE`＝0 取第一个、1 取第二个，没设取最后一个（通常是较强的）；伤害写了 `或` 时，`Type` 要么也写 `或`（逐个对应），要么写同样个数的字母（逐个对应）。熟练、武器专攻、强化重击等专长仍算在 `Borrow` 的 base item 上（已知取舍）。`RangeFt` 大于 0 时是射程增量（尺），取代 base item 的 `fork_weaponrange`。`Special` 栏没接。物品说明里的伤害、暴击、伤害类型也跟着表。`****`＝书上没给，退回借用的 base item |
| `fork_material` | Label Name Light Medium Heavy Shield Weapon PerLb Hardness HpInch WeightPct AsfCut CheckCut DexUp Lighter Druid Armor Weap Note（选填 PriceMult Masterwork AmmoAdd MagicAdd DimAsfCut SkillBonus DimRegen DamageCut AtkMod DmgMod DmgAdd DrBypass AcMod MasterworkMade ColdSave ColdArcaneFree CritConfirm CritDefense SaveBonus EnergyResist DragonImmune NonMagic，见 ApiLevel 294、298、300 三行） | 扩展书的特殊材料（`Rules/ForkMaterial.cs`）：需求 532 选填栏 DamageCut＝这种材料的武器每击伤害少几点（煉金銀 1，整击最少 1 点；材质物品属性的 Label 与此表 Label 用的词一样也认）。需求 508 选填三栏：DimAsfCut＝穿者在昏暗或黑暗里奥术失败再减几点（最低 0）、SkillBonus＝穿着时的无名技能加值（`hide:2;movesilently:2`）、DimRegen＝昏暗黑暗里每轮回几点生命（影绸）；秘银、精金、黑木、龙皮、玻璃钢等。物品用 `xMaterial` 写 `Label`；旧的 `OW_MITHRAL`＝1 仍等于 `mithral`（表里有这一行就用表，没有用内置数字）。Light／Medium／Heavy／Shield／Weapon 是加价（护甲按轻中重），PerLb 每磅加价；WeightPct 重量百分比（50＝一半）；AsfCut 奥术失败减几点；CheckCut 检定减值减几点（最少 0）；DexUp 最大敏捷加几（无上限不变）；Lighter 1＝护甲类别轻一级；Druid 1＝不是金属（德鲁伊可穿）。需求 481 选填三栏：PriceMult＝价格倍数（百分比，200＝普通品的两倍，只乘物品自己的基础价；材料的固定加价（Light…Weapon、PerLb、AmmoAdd、MagicAdd）一律在乘完基础物品的价格倍数（baseitems ItemMultiplier）之后才加，所以长剑的精金是 +3000；`****`或 0 以下不变）；Masterwork＝1 表示原书的倍数是「同类精制品」的倍数（龙皮、幾丁质、荒木护甲），精制品附加价（护甲与盾 150、武器 300、弹药每件 6）也一起乘，物品已带精制品性质（品质 86）则不再加；AmmoAdd＝弹药每件加几金币（箭、弩矢、弹丸；精金 60、鍍银 2…），写了它的材料，弹药不再付 Weapon 栏的加价；MagicAdd＝物品带任何魔法性质时多加几金币（寒铁、深红陨晶 2000，只 PnP）。`****`＝不变。经典规则不理会材料。价格、重量、检定、奥术失败、敏捷上限、德鲁伊判定都读这张表，硬度与每寸生命值只记录不使用 |
| `fork_weapons` | Label Name Borrow Prof Hands DmgS DmgM CritRange CritMult RangeFt WeightTenths Cost Type Special Source Note | 扩展书新增的武器（`Rules/ForkWeaponKind.cs`），不占 `baseitems.2da` 的行。物品做成 `Borrow` 那个 base item（外观、熟练、专长沿用它），再用 `xWeaponType` 写 `Label`（或行号）。**目前只有重量与价钱生效**；伤害、暴击、射程由 `ForkWeaponKind` 提供，战斗还没接（接口需求 480）。`****`＝书上没给，退回借用的 base item |
| `fork_bonus_type` | Spell Type（选填 Stat） | 需求 76（只 PnP）：法术的加值是什么类型。Spell＝spells.2da 行，Type＝增强、洞察、士气等 19 种之一（英文小写名，见 `OW_EffectBonusType`），Stat＝Ability、Skill、Save、Attack、AC、Damage、Speed 之一只管这一类数值，不写或 `****` 管全部（同一个法术可有一行全部、再加几行单独的，单独的优先）。表里没有的法术照旧（同法术取最大、不同法术相加）。 |
| `itempropdef`（选填列 `ForkBonusType`） | ForkBonusType | 需求 76（只 PnP）：物品属性的加值类型（19 种之一）。没写：增强（开了 `PnpItemNoStack` 时同类取最高）。只对装备栏位的能力、豁免、技能、攻击、护甲等级加值有效；生物皮肤栏位不动。 |
| `fork_oracle` | Label Yes Costly Worse | 需求 496：神谕的可能性表，行号＝可能性（0 最不可能）。d100 ≤ Yes 为「是」，其中最高的 Costly 个点（Yes−Costly 之上）是「是但有代价」；其余是「否」，整颗骰最高的 Worse 个点（100−Worse 之上）是「否而且更糟」。没有这张表用引擎内置 9 档（不可能 5、极不可能 15、不太可能 30、偏不可能 40、对半 50、偏可能 60、可能 70、很可能 85、几乎必然 95）。 |
| `fork_oracle_twist` | Word（选填 Zh） | 需求 496：神谕的转折词，对子时抽一行。Word 给 AI（英文），Zh 给玩家看（简体）。没有这张表用内置 20 个。 |
| `fork_treasure` | Level Gold | 需求 497：《城主指南》表 3-3「每场遭遇可得到的宝藏总值」，Level 遭遇等级、Gold 金币。超过最后一行取最后一行。没有这张表用内置 1–20 级（300 到 80000）。 |
| `fork_wealth` | Level Gold | 需求 497：《城主指南》表 5-1「人物等级与平均财产」，Level 等级、Gold 该级装备价值上限（金币）。超过最后一行取最后一行；书上没有 1 级。没有这张表用内置 2–20 级（900、2700、5400、9000、13000、19000、27000、36000、49000、66000、88000、110000、150000、200000、260000、340000、440000、580000、760000）。 |
| `fork_trapcraft` | Label Type Power Component Count Dc Kit Loss | 需求 500：制作陷阱的种类，一行一种陷阱工具。Label 是陷阱 id（`trap-craft {id}` 用它），Type 种类（fire、electrical、tangle、spike、holy、gas、frost、negative、sonic、acid）、Power 强度（minor、average、strong、deadly），Component 材料物品的 Tag（原版按 Tag 找，叠起来的全算；蓝图是它的小写），Count 要几个，Dc 制作陷阱的 DC，Kit 陷阱工具的蓝图，Loss 失败时丢材料的百分比（原版 10）。没有这张表（行数 0）用内置原版 40 行：火（炼金火）、电（石英）、缠绕（缠足袋）、尖刺（铁蒺藜）、神圣（圣水）、毒气（窒息粉）、霜（寒冰石）、负能量（骷髅指骨）、音波（雷石）、酸（酸液瓶）各四档，要 1／3／5／7 个。 |
| `fork_el` | Level Two Three Four Five Seven Ten | 需求 497：《城主指南》表 3-1「遭遇等级与生物数量」。每行一个遭遇等级，后面各栏是 2、3、4、5 至 6、7 至 9、10 至 12 个生物各要多少挑战等级才凑成这个遭遇等级（几个值用 | 隔开，分数写 1/2）。同一群取写着它的最高那行；没有这张表用内置全表。 |
| `fork_party` | Count Adjust | 需求 497：队伍人数对平均队伍等级的调整，取 Count 不超过人数的最高一行。书上没有这个数字，所以内置没有，要调整的模组自己写。 |
| `fork_fortify` | Race Feat Class MinLevel Percent | 需求 485（只 PnP）：谁有轻度强化（护命）：重击、偷袭有 Percent％ 落空。Race＝racialtypes 行，Feat，Class＋MinLevel（等级够）；写了几项就都要符合，至少写一项；取最高一行。机关人 Race 149 Percent 25。引擎也认贝诺巫妖等级自带的护命，取大。 |
| `fork_heal` | Race Feat Class MinLevel Kind Percent（选填 School Descriptor Subschool） | 需求 485（只 PnP）：活体构装一类的治疗与倒下规则。谁（Race／Feat／Class＋MinLevel，同 `fork_fortify`）；Kind：NATURAL 休息不回生命；SPELL 治疗效果（来自匹配的法术）乘 Percent％（School、Descriptor、Subschool 用法同 `fork_magic`，医疗子学派的位值用 prc_spells 的 Subschool；没填筛选＝所有治疗；取最低）；INERT 生命 0 站着但每轮只能一个移动或标准动作（disabled）、−1 到 −9 inert（昏迷无助、不流血），玩家被定住，世界里的生物挂麻痹效果（标签 OW_INERT）。整张表缺＝不变。机关人 Race 149 各一行。 |
| `fork_handbook` | Label Card Script | 需求 679：冒险者手册里换成自己脚本的卡。Card＝prc_switchesc 的选项值。客户端请求 `handbook-card` {card}，服务端只跑表里那一列的脚本（OBJECT_SELF＝玩家角色，条件在脚本里查），先收掉开着的手册对话；没有列就忽略。`rules-info` 的 `handbookCards` 列出有列的 Card。C#：`ForkHandbook.Cards`／`Use` |
| `fork_gear` | Label Name Weight Cost Blade BladePenalty Over Carried Note | 加挂在护甲或盾上的扩展书配件（`Rules/ForkGear.cs`）：快速着装束带、骑乘束带、盾鞘、族徽、甲刃、浮力辅助、迷彩、消音衬里、鳍片、龙骨、破网刺、配重。物品用 `xGear` 写字串指 `Label`，`Weight`（十分之一磅）与 `Cost` 直接加到该物品的重量与价钱上。`Note` 是这一件该做什么（例如配重对推撞＋2、最大敏捷－1、秘法失败＋10%），**引擎目前只加重量与价钱，效果还没接**。甲刺、盾刺与锁定护手不在这张表里，它们是 `xSpikes`／`xLockedGauntlet` 两个开关。表不存在时只认那两个开关 选填栏 `ShieldSpikes`（需求 555，PHB p.116）：1＝这件配件是盾刺，装了的轻盾或重盾盾击骰升一级（1d3→1d4、1d4→1d6，其他体型照 `ForkShieldBash.Dice` 阶梯）、改穿刺，重击仍 ×2；`xSpikes` 开关同效。价钱 +10、重量 +5 磅仍用现有的盾刺数字（要用配件行的，自己填 Cost、Weight）。只 PnP。C#：`ForkShieldBash.Spiked`／`Stats(w, s, shield)`。 |
| `fork_gear` 栏 `StableBonus`、`SwimOnce` | 需求 586-9／5：选填。穿着的护甲带这件配件时：`StableBonus`＝对冲撞、绊摔、推撞的稳定检定加值（稳定配重 2）；`SwimOnce`＝1 时游泳检定不再把护甲检定减值算两次（浮力辅助）。栏可以没有 |
| `fork_companion` | STRREF NAME DESCRIPTION BASERESREF LevelAdj（选填 NeedVariant） | PnP 的动物伙伴表（需求 280，PHB p.35–36）。NeedVariant＝这一行要拿了哪个变体标签才能选（`;` 分隔，拿其一即可；空＝人人可选；需求 507，如精灵猎犬填 SubElfRangerL4，只 PnP、变体开着）。有这张表时代替 hen_companion；见「PnP 动物伙伴表」那节。经典规则、没有这张表时不变 |
| `fork_classextend` | Class Effect Feat Start Every Amount Cap Pick | 职业超过职业表后照间隔继续成长（需求 226，DMG 第六章传奇职业；只在 PnP）。Start 第一次长的职业等级，Every 间隔（`****`＝只长一次），Amount 每次加多少，Cap 最后一次长的职业等级（`****`＝不限）。有 Feat 的列第 k 次（从 0 起）给专长 Feat＋k（feat.2da 连号的几列，例如偷袭 11d6、12d6…）。Effect `BONUS_FEAT`＝每次 Amount 个职业奖励专长，并从 Start−Every＋1 级起取代职业自己的奖励专长表（原书：职业自己的奖励专长停止）。Pick 1＝每次是玩家要做的选择，引擎记成「欠」（生物局部整数 `OW_EPIC_OWED_<职业列>_<效果>`），由脚本问 `ClassExtendOwed` 给选单，给了再 `ClassExtendPaid`；欠的奖励专长升级该职业时一起放进选单，也可由脚本 `ClassExtendPick` 给。其他列是数值，脚本用 `ClassExtend` 问。已经超过的旧角色登入时补：缺的专长补上（记在角色的 `OW_EpicGranted` 清单，合法性检查认得），错过的选择与奖励专长（比职业表当时给的多出来的）记成欠；只加不拿走。经典规则照旧不外推 |
| `fork_pick` | Class Group Name Start Every Amount Cap FeatsTable | 一个职业的多组自选名额（需求 271；只在 PnP），见「一个职业的多组自选名额」那节 |
| `fork_extenduses` | Feat Class Effect Week | 专长次数接上 `fork_classextend`（需求 251；只在 PnP）：Feat 的次数加上 Class 那个职业 Effect 标签的数值（地城探索者的预言术：`AUGURY_PER_DAY`）。Week 1＝有这个职业等级的生物，这个专长改成每周回复（第一次用掉后 168 游戏小时全回，休息不回）。引擎自己算、不用列在这张表的：`TRAP_SENSE`（任何职业；野蛮人、游荡者 20 级内每 3 级 +1，只加在对陷阱的反射豁免）、`MONK_SPEED`（武僧无甲速度，尺）、`SMITE_PER_DAY`（圣武士破邪斩 301：1 次，每 5 级 +1 到 20 级，之后照列）、`REMOVE_DISEASE_PER_WEEK`（圣武士移除疾病 302：每周，6 级 1 次，每 3 级 +1 到 18 级，之后照列）、`BLINDSENSE`（任何职业；加在地城探索者盲感的 30 尺上）、`BONUS_LANGUAGE`（Pick 1：`LanguageOwed`／`LanguagePaid`）。C#：`ForkClassCounts` |
| `fork_asf` | Feat MaxAC Metal | 专长免除身甲的奥术失败率（AC 至多 MaxAC；Metal 1 才含金属甲） |
| `fork_classfeat` | Feat Class | 专长强度看哪个职业的等级 |
| `fork_commonfeat` | Feat | 有职业等级的生物都有的专长 |
| `fork_domfeat` | Feat Level | 要能施该环法术才可用 |
| `fork_foe` | Feat Group Race Appearance Bonus Skills Damage RangedFeet SpellPen GoodEvil LawChaos Attack | 天敌类加值；SpellPen＝对这类生物的法术抗力检定加值（两套规则都有，同组取最高、不同组相加）；GoodEvil／LawChaos（可省）＝目标要是哪种阵营，写字母 G、N、E（L、N、C），可写几个，空或 `****` 不限（神圣驱魔师的邪恶异界生物：GoodEvil 写 E；接口 227）；选填 Attack（需求 378，只 PnP）：1＝这一行的 Bonus 也加在对这类生物的攻击检定上（狗头人游侠换的宿敵：命中、伤害、技能一起加；同组取最高、不同组相加；`ForkClassRules.FoeAttackBonus`） |
| `fork_favored_enemy` | Feat Race Kind | 另加的宿敌专长：种族（-1 不限）与亚种（Air Earth Fire Water Good Evil Lawful Chaotic Native Aquatic Gnoll，空＝不限）（PnP） |
| `fork_weaponends` | BaseItem Size End NumDice Die CritMult Type | 双头武器两端不同的伤害、重击倍数与类型（PnP；按持用者体型）。不是双头的武器只用 End 0 的列，可以按体型给骰数 |
| `fork_weaponrange` | BaseItem Feet Increments OneHand OneHandPenalty OneHandLight LoadHands SizeWeight | 远程武器的射程增量（尺）：每满一个增量攻击 -2，最远 Increments 个增量（空着＝10 个，投掷武器 5 个；PnP）；增量和最远距离都乘上远射、距离武器的倍数（编号 233，C# `ForkWeaponRange.MaxRange(w, 射手, 武器, 弹药, 投掷)`、`ForkShooting.RangeMultiplier`）；再乘射手所在处的重力（重 0.5、轻 2，`ForkGravity.RangeFactor`，编号 168），临时投掷的增量也是；OneHand 1 = 单手射，另一只手可用，一手一把当轻型武器（两种规则都有）；OneHandPenalty（编号 504，PH p.117 的弩：轻弩 2、重弩 4；只 PnP）＝可以单手射，另一只手可以拿盾、武器或另一把弩；另一只手有东西时每次射击减这个数（两手各一把时再加双武器减值，两个减值相加）；另一只手不空就不能装填（挡下，提示要空出一只手，要自己先放下）；OneHandLight 1＝单手拿时算轻武器（轻弩），没填算单手武器（重弩）；没填 OneHandPenalty 的弩照旧要两手；LoadHands 2＝装填要空出另一只手（有 OneHandPenalty 的本来就这样；投石索 baseitems 61 填 2：单手射、没有减值，PH p.118 装填要两手）；SizeWeight 1 = 重量按持有者体型，小型减半、大型加倍（PnP）。没列的武器不变。专长与附魔对增量的倍数（远射、距离武器）不要另写，放 `fork_shooting` 或 `OW_SHOT_RANGE` |
| `fork_weaponprof` | BaseItem Category Feat Also | 武器熟练类别（编号 509，PH p.113–114，只 PnP）：Category 写 Simple、Martial、Exotic（或 1、2、3）；没有对应熟练专长的人用这把武器攻击 −4（只扣攻击，不挡装备）。要的专长缺省是 46 简易、45 军用、44 异种；Feat 填了就改要那个专长；Also 另列几个同样算数的专长（空格或逗号隔开：法师、德鲁伊、僧侣、精灵这类职业／种族的几样武器熟练）。这张表的行盖过 `baseitems.2da` 的 ReqFeat0–4；没列的武器照 ReqFeat（正式资料里是空的，所以不扣）。`fork_weapons.2da` 的武器改读自己那一列 `Prof`（盖过这张表）。经典规则不看这张表。C#：`ForkWeaponProf.Feats` |
| `fork_luck` | Feat Points Roll Cost Skills PerDay | 需求 702 幸运专长（CS，只 PnP）：每个专长每种用途一行。Points＝这个专长给的每日点数（只写在一行）；Roll＝save、save1、attack、attack1、confirm、enemyattack、enemyconfirm、skill、rankedskill（只限有级数的技能）、init、damage（武器伤害）、caster、manifester、strengthbreak、sunder（30 尺内敌人破坏物品得手时让它重掷）、cheatdeath（致死伤害改为离死亡差 1 并稳定，自动）、redirect（邻接盟友被武器击中改由自己承受，多 50%）、unbelievable（有幸运点时最低基本豁免 +2），或只给脚本用的名字（spelldamage、powerdamage、heal、stabilize、luckdomain：骰子在脚本里，脚本用 `OpenWinter.LuckSpend`）；Cost 点数；Skills＝skills.2da 行号 `;` 隔开；PerDay 这一行每天次数。save1／attack1 把天然 1 当 20 |
| `fork_exotic` | BaseItem Light Double Reach Trip | 异种武器 |
| `fork_blade` | BaseItem | 匕首类武器 |
| `fork_natac` | Feat Bonus | 专长给的天生护甲 |
| `fork_race_choice` | Race Group Feat Count Min NoneLA Name | 种族留给玩家选的特性（需求 457，见“种族的选择”） |
| `fork_race_choice` | Template Row | 模板层级的选择（需求 591，`ForkTemplatePick`）：这些行用 `Template`（`fork_template` 的 Label）代替 Race，选项是 `Feat` 或 `Row`（`fork_template` 的一列，选到就套上，拿掉模板时收回）；Group Count Min Name 同上 |
| `fork_resist` | Feat Class Type MinLevel Amount Companion | 专长给的能量抗力 |
| `fork_motion_app` | Appearance Motion Model1 Model2 Model3 Model4 | **客户端读**（需求 502）。按外观指定动作模型：`Appearance`＝appearance.2da 行号，`Motion`＝同 `fork_motion` 的状态号（1 飞行、2 游泳、3 攀爬、4 被擒抱），`Model1`–`Model4` 依次找、用第一个装了的。有这一行就先用它，没有再退回 `fork_motion` 的行。外观在表里有行时，简单模型（`MODELTYPE` 不是 P，如龙）也借片段，条件是借来模型的片段动的节点有八成以上是本体的节点（节点名对得上）。借来模型里本体没有、名字以 `ow_` 开头的片段（起飞 `ow_takeoff`、降落 `ow_land`、滑翔 `ow_glide`、俯冲 `ow_dive` 等）也带进来，让脚本 `PlayCustomAnimation("ow_takeoff")` 播得到；其他名字本体没有的仍丢掉。悬停＝`pause1`（生物骨架为 `cpause1`）、慢飞＝`walk`、快飞＝`run`、攻击／受击／死亡／施法照同名片段换掉。起飞、降落、滑翔、俯冲何时播由服务器自己送（需求 503，`ForkFlightClips`），脚本不用管。**没在游戏里看过** |
| `fork_motion` | Label Model1 Model2 Model3 Model4 | **客户端读**。动作状态借哪个动作模型的片段：行号＝状态（1 飞行、2 游泳、3 攀爬、4 被擒抱），`Model1`–`Model4` 依次找，用第一个装了的（社区包只写名字，不随模块发）。没有这张表时：飞行找 `a_flying`（Project Q）再找 `wg_succubus2`（CEP），其余状态没有。有表就只照表 |
| `fork_party_save` | Feat Bonus | 全队对法术豁免 |
| `fork_knack` | Feat Class | 龙伙伴的法术天赋：看哪个职业的等级 |
| `fork_knacklist` | Color Spell | 各色龙会的奥术 |
| `fork_reduction` | Kind Id Amount Bypass Check | 伤害减免照 3.5 原书改成条件式（只在 PnP）。**引擎自带一份**（`ForkReductionTable.cs`），不用放进 hak；放了同名 2da 是在自带的上面追加（需求 608：同一 Kind＋Id 的行以 hak 的为准，其余自带的照旧）。Kind 为 `spell`（Id 是 spells.2da 行）、`appearance`（Id 是 appearance.2da 行）或 `race`（Id 是 racialtypes.2da 行：种族天生的减免，游戏放在角色皮肤上；Amount 用来认出皮肤上哪一条是种族的，其余的不动；外观有对应行时外观优先）或 `feat`（Id 是 feat.2da 行：该专长本身给的减免，游戏资料没给的，Amount 与 Bypass 就是全部）；Bypass 用 `magic` `epic` `good` `evil` `lawful` `chaotic` `silver` `coldiron` `adamantine` `bludgeoning` `piercing` `slashing` `grounded`（需求 393，E53：攻击者没在飞；`feat` 行 Bypass 写 `grounded` 就是「只对飞行的攻击者生效」的减免，如气精通 1/grounded），`+` 表示同时要、`\|` 表示任一、`-` 表示什么都穿不过；Amount 填了就取代游戏原本的数值，`****` 保留；Check 是该行的标签（spells.2da 的 Label、appearance.2da 的 LABEL、racialtypes.2da 的 Label、feat.2da 的 LABEL）必须含有的字（`+` 全部、`\|` 任一），对不上就不套用，防别的 hak 在同一行放了别的东西。表里没有的，+1～+5 当魔法、+6 以上当传奇 整套照原书的伤害减免可在 PnP 子规则里单独关掉（`PnpRule.DamageReduction`＝25，`OW_PNP_OFF` 第 25 位）：关掉后同经典，按武器 +N 判定，本表不作用。 `race` 列有数值时，该种族即使皮肤上没有这条减免也照给（外形列优先）。 |
| `fork_dragon` | Race HD Age 属性、Natural、DR、SR 等（选填 Appearance Scale） | 真龙种族的年龄阶段。选填栏（需求 410）：Appearance（appearance.2da 行号）与 Scale（百分比，100＝模型原大）是那个年龄段的外观与视觉缩放：龙没变形、也不在带自己外观的形态里时，引擎每秒把外观与缩放换成现年龄那一列的（年龄变了、变形结束、脚本或装备改了外观都会再套回），年龄没填外观就还回原来的；体型不动（Size 栏由种族脚本设）。哪个年龄用哪个龙模型要内容那边查。选填栏 LA（需求 478，只 PnP）：该年龄段的总等级调整，从那一列的 HD 起生效，空或 `****` 沿用原来的 LA 来源；PnP 时用现年龄那一列（见版本表 121） |
| `fork_language` | Name 等（选填 Secret Syllables Opener Closer Laugh Gesture） | 语言，最多 992 行（需求 351；角色学会的语言记在局部整数里，每个 31 种：`ZH_LANG` 是 0–30 行，照旧；`ZH_LANG1` 是 31–61，`ZH_LANG2` 是 62–92，依此类推到 `ZH_LANG31`。脚本别自己算位元，用 `OW_LanguageKnown`／`OW_LanguageLearn`。`cls_pres` 的 LANG 行号可超过 30；LANGPICK 的 ReqParam1 照旧是 0–30 行的位元，写成带 `;` 的清单（`5;40`，只有一项写 `40;`）就是行号清单）；Secret 1＝秘密语言（德鲁伊语），种族的 `*` 选不到，听不懂时也不给语气与肢体。Syllables 假话音节（空格分开）、Opener／Closer／Laugh 口头禅、Gesture 肢体（`;` 分开、照 `fork_lang_mood` 行序；填 strref 时是第一行的，后面依序）；格子可填 strref 或直接写字。PnP 下聊天（说话、耳语、喊叫）、`SpeakString`、对话树 NPC 台词照语言过滤：懂的人看到原句（不是通用语时带〔语言名〕），不懂的人只收到假话，原句不送；对话树台词队伍里同区域有人懂就照常；DM 一律看到原句。聊天协定可带语言与“当谎话说”（旧客户端不带就用平常的语言）。种族自带的语言写在 `racialtypes` 的 ForkLangAuto、ForkLangBonus；已有角色进入游戏时补上 ForkLangAuto，不收回已学的 |
| `fork_creature_lang` | Tag Appearance Race Langs（选填 IntCommon Telepathy Tongues Speaks） | 哪种生物会说什么语言（Langs `"0;18"`）。三栏只填一栏，先 Tag 再外观再种族，取最先符合的；生物自己的 `OW_LANGS` 优先。IntCommon＝智力到这个数另外会通用语；Telepathy＝心灵感应的尺数；Tongues 1＝常时巧言术；Speaks 0＝只听得懂、不会说（需求 349）。PnP |
| `fork_feat_lang` | Feat Language | 有 Feat 的生物就会说那种语言（需求 393，E54；只 PnP）：Language＝`fork_language` 行号；一个专长可有多行。不写进角色学会的语言，只算「会说」（`OpenWinter.LanguageKnown`、`cls_pres` 的 LANGPICK、听得懂都认）。可没有这张表 |
| `fork_lang_spells` | Spell NoSave | 依赖语言的法术：Spell 是 spells.2da 行；NoSave 1＝本来不给豁免，听不懂的目标另得一次意志豁免（需求 348）。prc_spells 的 Descriptor 带 Language-Dependent 的不必列。PnP |
| `fork_lang_cry` | Language Line | 战吼：Language 是 `fork_language` 行号，Line 是那种语言的人喊的话（`_` 代空格，或 strref）；同一语言可多行，随机挑（需求 349） |
| `fork_lang_mood` | Label Name Words | 听不懂时判断语气：Words 是关键词（`;` 分开，中英都可），句子含其中一个就是这行；Label 为 Question 的那行给问句，Laugh 的那行改用语言的笑声。Name 是显示的语气名。格子可填 strref 或直接写字（`_` 代空格） |
| `fork_age` | Race Adult Dice1 Dice2 Dice3 Middle Old Venerable MaxDice | 种族的成年年龄、三组职业的起始年龄骰、中年／老年／古稀门槛、最大寿命骰（PnP 子规则「年龄」）；没有列的种族不受年龄影响 ；行为修正：龙裔重生（需求 425）盖上去的种族列若在表里有行，重生后的年龄就按那行算（龙裔 200／300／400）|
| `fork_age_class` | Class Group | 职业算哪一组起始年龄骰（1–3）；没有列的算 2 |
| `fork_ageless` | Class Level Mode Race Feat | 职业到该等级起不老：位 1 不再受年龄身体减值（已有的保留）、2 不老死、4 魔法催老无效（永恒之躯＝5）、8 年龄身体减值永远算 0（已有的也不算；智感魅的增益照给）。需求 433（只 PnP）加两个选填栏：Race（racialtypes.2da 行号）、Feat（feat.2da 行号，可填多个，用分号隔开，或写 3841-3855 这样的范围，有其中任何一个就算）；职业、种族、专长三者任一符合，这一行的 Mode 就算数（职业栏空也行）。龙锻狗头人：Feat 填 3841-3855，Mode 填 8 |
| `fork_age_scale` | Feat Mult Label | 依专长放大寿命（需求 437，只 PnP，跟 fork_age 一起作用）：有 Feat 栏里任何一个专长（写法同 fork_ageless 的 Feat：分号隔开，或 3841-3855 这样的范围）的生物，fork_age 里的年数（成年、壮年、老年、极老、起始年龄）全乘 Mult；几行同时符合就取最大的，不连乘。Label 只给人看。彩色龙祖先填 Mult 5，金属龙祖先填 10
| `fork_psionics` | Class Book Powers Ability（选填 Disciplines Late MantlePrimary MantleSwap MantleDeity） | 灵能职业；MantlePrimary＝最先持有的几个灵域是主要灵域（炽念使 2），MantleSwap＝可对调主次灵域的职业等级（炽念使 8,15），MantleDeity＝1 灵域只能选神祇的（圣念者），见「灵域的主要与次要」 |
| `fork_deitymantle` | Deity Feat | 神祇的灵域：神祇名（同角色的 Deity 字段）与灵域专长号，每个灵域一行（圣念者，见「灵域的主要与次要」） |
| `fork_incarnum` | Class Book Ability Half Aligned | 新魂能系统的塑魂职业：每级表、豁免属性（WIS/CON）、塑魂等级是否减半（天魂者）、灵魂融合是否受阵营描述符限制（魂能师、天魂者）；只在选了新魂能系统时认（`ForkIncarnum`） |
| `fork_inc_incarn` `fork_inc_soulbn` `fork_inc_totem` | Level MeldMax Essentia Links Chakras CapMeld CapTotem TotemLevel Dual | 魂能师、天魂者、图腾师的每级表：灵魂融合上限、魂能点、可同时链接的脉轮数、可链接的脉轮（累计，用竖线隔开）、灵魂融合额外魂容量、链接图腾脉轮的额外魂容量与塑魂等级、能否同时链接图腾脉轮与自己的脉轮 |
| `fork_inc_chakra` | Chakra Slot Base | 脉轮对应的装备位置（INVENTORY_SLOT 号，空＝没有）与限定的物品底材（手套 36、护腕 78 同占手臂位置）；链接才挡这里的魔法物品 |
| `fork_meld` | Label Name Classes Chakras Align Save Totem | 灵魂融合：英文名（cn.tsv 有简中）、职业号（竖线隔开）、可占据的脉轮、阵营描述符（GOOD EVIL LAWFUL CHAOTIC；ALIGNED＝取塑魂者自己的阵营，不受限）、有无豁免、能否链接图腾脉轮；行号就是融合的号（存进存档，只能往后加）。本机《魂之魔法》88＋1 个，由 `newsys_g9_melds.py` 生成 |
| `fork_meld_bonus` | Meld When Items Type Flat Per | 灵魂融合给的类型加值（走 `ForkBonuses`，同类型取最高）：Meld＝fork_meld 的 Label；When＝ALWAYS 或 LINK:脉轮（TOTEM＝图腾脉轮）；Items＝skills.2da 的 Label、`AC`（防御等级，Type 取 armor natural shield deflection dodge）、`SR`（法术抗力）、`Initiative`（先攻，Type 同加值类型）、`Immune:<Disease|Fear|Poison|Mind|Paralysis|Sleep|Death|CriticalHit|Knockdown>`、`Resist:<Acid|Cold|Electrical|Fire|Sonic>`（能量抗性）、属性、Fortitude/Reflex/Will、Check:Str 等（竖线隔开，本模组没有的技能略过）；加值＝Flat＋Per×投入的魂能点；616 加：`DR`（伤害减免 数值/—）；626 加：`Spec:<Claw|Bite|Gore|Sting|Slam|Tentacle|Tail>:<数量>:<N>d<D>[:选项+…]`（直接给天生攻击，`ForkCombatGrants.GrantNaturalSpec`；值−1＝增强加值，选项 Atk 只攻击、Dmg 只伤害、E<Acid|Cold|Electrical|Fire|Sonic><面>＝改给那么多颗能量骰、Sec 次要攻击）、`Damage|Natural,As:Fire,Dice:4`（骰子型能量伤害，值＝骰数）；A12 加的项目：`Feat:专长LABEL`（给 feat.2da 那一行的专长，EffectBonusFeat，模组没有那行就略过）、`Conceal`（隐蔽，数值＝失手率%）、`SeeInvisible`／`TrueSeeing`（识破隐形／真知术效果）、`Local:变量名`（生物整数至少为数值，如 OW_FLY_SPEED／OW_FLY_MAN／OW_FLYBY；原本自己的较高值保留，只在仍是融合写入的值时收回，标记 `变量名_INCGIVEN`，名单记在 `OW_INC_LOCALS`） |
| `fork_meld_act` | Label Name Meld When Shape Faces Flat Per Damage Save Feet FeetPer Action Cooldown Target Status Rounds | 灵魂融合的主动能力（A12，`ForkIncarnum.UseAct`／`Acts`，客户端请求 `incarnum-act` {label, target}，状态 `acts`）：When＝ALWAYS、ESSENTIA（有投入才有）、LINK:脉轮、NOLINK:脉轮（没链接时的原形）；Meld 也可写魂能专长容器 `F<专长号>`（有该 CONTAINER 专长才出现，魂能点＝容器里的点数）；Shape＝SELF＋Status Incorporeal（自己虚体 Flat＋Per×魂能点 轮，`ForkIncorporealTimer`；Cooldown LEVEL＝每天总轮数不超过塑魂者等级）、HEAL（治疗自己 Flat＋Per×魂能点，Status 写 SoulDouble 时能链接魂之脉轮就加倍：治愈之魂）、RAY（远程接触）、TOUCH（近战接触）、TARGET（单体豁免）、LINE、CONE（90°）、BURST（以自己为中心）、SPELL／SPELLAT（Spell 栏写 spells.2da 的 Label，以塑魂者等级当类法术能力施向自己／点选的生物，`ForkCastAs.Cast`）；伤害＝Flat＋Per×魂能点 个 Faces 面骰，Damage＝Acid Cold Electrical Fire Sonic Negative Positive Magical；Save 成功减半，状态要豁免失败（无豁免时命中即中）；Feet＋FeetPer×魂能点＝射程／线长／锥长／半径；Action＝Standard Move Swift FullRound Free；Cooldown＝秒数、DAY（休息清）或 ESSENTIA（一天可用次数＝投入点数）；Target＝Undead／Living／Animal；Status＝Frightened Shaken Stunned Dazed Petrified Fatigued、Again（一轮后再受一次同样伤害）、Unmeld（用完融合解除）；Rounds＝数字、骰（1d4）或 -1 永久。DC＝融合 DC（`SaveDc`）。死魔区不能用 |
| `fork_inc_feat` | Label Feat Kind Arg Items Type Flat Per | 魂之魔法专长的规则（feats.2da 行号在 Feat，28200–28299）：Kind＝ESSENTIA（额外魂能点）、CONTAINER（魂能专长：多 1 魂能点，投入的点数装在容器 `F<专长号>`，Items/Type/Per 是随点数增加的加值）、OPEN（Arg＝开启的脉轮，Items/Type/Flat 是小加值）、DOUBLE（Arg＝可放两个灵魂融合的脉轮）、SPLIT（Arg＝链接了仍不挡物品的脉轮）、EXPANDED（A12：塑魂时在 `incarnum-shape` 每个融合带 `expanded:true` 选，次数≤拥有该专长的列数，超过回 ShapeError.Expanded；选的记在生物整数变量 `OW_INC_XP<融合行>`，下次塑魂重选，保留的融合超出新容量的魂能点会退回；快速塑魂换掉的融合把它让给换上的；都没选＝前几个融合）、IMPROVED、ACOLYTE、HEART、FORTIFIED；A12 加：CONTAINER 的 Arg 写 `TEMPHP:n`（注入时给 n×点数临时生命，休息移除：湛蓝健壮）、RESIST（没有魂能池时对抗灵魂融合效果的豁免 +2：魂能抗力）、UNDEAD（不死生物以感知代体质算融合数与 DC：不死塑魂者）。616（变体）：RECEPTACLE（职业特性的魂能容器：同 CONTAINER 可投入、Per×点数加值，但不给魂能点、不受一天一次限制，如暮精野蛮人魂能之速、棘民武僧防御洞察）、PERMELD（加值＝Flat＋Per×已塑灵魂融合数，如矮人天魂者岩石洞察）。A12 12-07：SHAPE（塑造灵魂融合：可塑一个融合，选定不改；每个这种专长当一个“职业”，号＝1000000＋专长号，`incarnum-shape` 的 class 填它；塑魂者等级＝角色等级/2，DC 用体质，魂容量照表 2-1，可链接职业能链的脉轮与 OPEN 专长开的脉轮、不占职业链接数；Arg 选填，`;` 隔开：`Meld:<融合Label>` 固定给这个、`List:<职业号或Label>` 只能从该职业列表选、`Level:<职业>` 塑魂者等级改为该职业等级/2、`Ability:WIS` 等改 DC 属性；玩家选的记在 `OW_INC_SM<专长号>`，请求 `incarnum-choose {feat, meld}`）；SHARE（共享灵魂融合：魔宠／动物伙伴在 5 尺内（ForkCompanion.Touch）也得到主人灵魂融合的加值、效果、`Local:` 变量，不含天生攻击、给的专长、生命值、主动能力；主人的链接检查每 2 秒重算一次；`OW_INC_SHARE_OFF`＝1 关闭，请求 `incarnum-share {on}`）；CRYSTAL（念能晶仆：灵晶仆 `ForkPsicrystal.Of` 活着、同区域、在 5 尺（ForkCompanion.Touch）内时魂能池 +1，离开后链接检查把多注入的 Trim 掉；`ForkIncarnum.CrystalNear`）。魂能专长一天只能注入一次（`OW_INC_FLOCK_`）。由 `newsys_g9_feats.py` 生成 |
| `fork_inc_adv` | Label Level Add | 魂能进阶职业（Witchborn Binder 等）：Label 是进阶职业的 classes.2da Label；到该职业 Level 级时，给「魂融职业等级最多的那个职业」额外加 Add 级（Add 是累计值；同职业取已到等级的最佳行，各职业相加），用于魂融等级、精华池、魂融数与脉轮。`fork_incarnum` 与三本魂融书表的 Class 栏也可改用 `Label` 栏（classes.2da 的 Label），给进阶职业自己的行 |
| `fork_inc_ability` | Class Level Kind Value Align Items Type Flat Feat | 三个魂器职业的职业能力：Kind＝RAPID（魂能师快速塑魂，Value＝每天次数）、REBIND（图腾师重链图腾灵魂融合，每天次数）、DEFENSE（天魂者魂能防护：Align＝LG／CG／LE／CE，Items 同 fork_meld_bonus 的 Immune:）；同职业同 Kind 取等级已到的最后一行。616 加：选填栏 Feat（填了就只对有该专长的生物算，给种族替换等级用）；DEFENSE 的 Align 可只写一个字母（G＝任何善良）；Kind RADIANCE_ITEM（魂能光辉生效期间另给 Items/Type/Flat）。由 `newsys_g9_feats.py` 生成 |
| `fork_inc_ability` Kind `SMITE` | Value＝每天次数 | A12 12-07：天魂者破对斩；`Activate(Activated.Smite, target)`，对阵营有对立成分的目标，下一击（12 秒内）攻击 +魅力、伤害 +天魂者等级（OW_NEXT_ATTACK:<id>）；非对立目标次数照扣 |
| `fork_inc_ability` Kind `DETECT` | Value＞0 有 | A12 12-07：魂能师侦测对立，随意使用；`ForkIncarnum.DetectOpposition`、请求 `incarnum-detect`、state 字段 `detect` |
| `fork_inc_ability` Kind `AURA` | Value＞0 有 | A12 12-07：灵光，侦测对立读灵光强度时把这个职业等级当牧师等级算 |
| `fork_inc_ability` Kind `PASSIVE` | Items/Type/Flat | A12 12-07：常驻给 Items（不看阵营），如图腾防护、完美魂化 |
| 魂能项目 `CountsAs:<Good/Evil/Lawful/Chaotic/Magic…>`、`CountsAs:Mine` | fork_meld_bonus／fork_inc_ability 的 Items | A12 12-07：攻击克服伤害减免时视为该特性（挂 OW_WEAPON_COUNTS_AS:<名>;IncarnumFx 标签效果）；Mine＝魂能师自己的那个阵营成分 |
| 魂能项目 `SaveVsRace:<racialtypes 行>` | 同上 | A12 12-07：对该种族生物的全部豁免 +值（VersusRace 豁免效果） |
| 请求 `incarnum-activate` 栏 `target` | 物件 id | A12 12-07：Smite 的目标；不填＝正在交战的对象 |
| 请求 `incarnum-detect` | — | A12 12-07：侦测对立，回 incarnum-result op detect，index＝找到几个 |
| `fork_psionics` | Class Book Powers Ability | 灵能职业 |
| `fork_powers` | Spell Script Augment Augment2 Choices Action Cost Remote AmountMin AmountMax AugmentAction AugmentActionAt Augment2ActionAt | 有脚本的灵能。Augment2＝第二种强化每档点数；Choices＝选项表名（Label Value）；Action＝Swift、Immediate、Move、Free、FullRound（空＝标准动作）；Cost＝基本点数（空＝2×位阶−1）；Remote＝1：可在远程观看的感应器上显现（见“远程观看与认识的生物”）；AmountMin、AmountMax＝显现时填的数值上下限（数字或 ML，见“灵能点、灵能集中、显现选项”）；AugmentAction＝强化花到门槛时改用的动作（Standard 或 Action 认的名字），门槛是 AugmentActionAt（第一种强化的点数）或 Augment2ActionAt（第二种强化的点数），按显现者当前选的强化判断。Augment 之后各栏可不填 |
| `fork_chatprompt` | Script Seconds | 需求 595：PRC 在聊天里等答案的脚本（prc_chat_script 的值）答多久，秒；`chat-prompt` 通知带上（选填，没这张表就不带） |
| `fork_psigrant` | Class Level Spell PowerLevel Race Uses ManifesterLevel DcAbility | 职业到这一级直接会的灵能，不占已知名额（PowerLevel 空＝灵能表的位阶；只在 PnP 读）。Race、Uses、ManifesterLevel、DcAbility 选填（需求 600）：Class 空而 Race 有值＝该种族到 Level 个生命骰时得到这个灵能类法术能力，每天 Uses 次（空＝1），显能者等级照 ManifesterLevel；见 ApiLevel 310 |
| `fork_psifeats` | Feat Points | 有该专长就多这么多灵能点（只在 PnP 读） |
| `fork_psibonus` | Class Base Divisor | 接口 102：Class 这个职业给灵能点（奇迹创造者，崇善之书 p.62）：（Base 职业等级＋Class 等级）÷Divisor，灵能术士 2、灵能武士 3；同一 Class 只取最好的一行，不同 Class 相加。只在 PnP 读 |
| `fork_featskills` | Feat Class Skill | 有该专长时，升该职业把这项技能当本职（Class 空＝任何职业；只在 PnP 读） |
| `fork_natural` | Race Name BaseItem Count NumDice Die Secondary Armed（选填 Feat Class MinLevel DamageType DamageDice Iterative Classic Kind SizeScale Dice7 StrHalves Grab Touch；Touch＝1：这件天生武器按接触攻击打，无视护甲，巫妖之触用） | 种族的爪、啮咬等天生武器（PnP）；Armed＝手持武器时还能用几次。选填栏：Feat、Class＋MinLevel＝有这个专长／职业等级才有（Race 可留空；填了的条件都要符合，三个都空的行不算）；DamageType＋DamageDice（`iprp_damagetype`、`iprp_damagecost` 行号）＝每次命中另加的伤害（火元素猛击 1d6 火）；Iterative 1＝空手时当武器用，取代拳头，照基本攻击加值打迭代攻击、全额力量；Classic 1＝经典规则下也给；SizeScale 1＝NumDice／Die 填中型的，按生物体型沿 3.5 天生攻击伤害阶梯（1d2、1d3、1d4、1d6、1d8、2d6、3d6、4d6、6d6、8d6、12d6）每大一级升一阶、每小一级降一阶（不在阶梯上的骰不动；需求 358 K 提的半龙双爪与咬）；Dice7＝七种体型（极小到超巨，CREATURE_SIZE 1 到 7）各自的骰式，用 / 隔开如 1d4/1d6/1d8/2d6/2d8/2d8/4d6（填了就盖过 NumDice／Die／SizeScale，龙表每体型是固定骰不是阶梯；单一值＝每种体型都一样，**** 或 - 空着的那格＝这个体型用 NumDice／Die；需求 409）；StrHalves＝力量调整的份数（半份为单位，1＝半、2＝全、3＝一又二分之一，尾巴拍击是 3；不填＝照攻击种类：主要全额、次要半额、唯一一击一又二分之一）；Grab 1＝这件天生武器的命中才启动擒抱（咬）：该生物只要有任一 fork_natural 行填了 Grab，就只有这些行的命中启动，爪不会（擒抱本身仍由 fork_grab 的列或 OW_GRAB 决定；需求 409）；Kind＝这件天生武器叫什么（如 drain），给生物武器物品标 OW_NATURAL_KIND，fork_template 的 SpreadHit 靠它认（需求 358）；生物武器栏里的生物武器另见「生物武器栏的天生武器：主要、次要、一件打几次」 选填栏 `MaxLevel`（需求 560）：写 Class 的列，职业等级超过它就不算（空＝不限），与 MinLevel 配成区间；同一职业两列（3–8 级 1d6、9 级起 2d6）不会同时成立。 |
| `fork_companionfeat` | Feat Bonus CapCharLevel Kind | 需求 703（只 PnP）：有该专长的生物，动物伙伴的有效德鲁伊等级加 Bonus；CapCharLevel＝1 加值不超过人物等级（已超过的不降）；Kind 只有 ANIMAL（不算魔宠）。 |
| `fork_mountshop` | Label Name Price Resref Size Trained Task LightLoad HeavyLoad Young AdultRow RaiseWeeks HD [Exotic NoRide] | 需求 705：坐骑商店；Price 空＝不卖；负重空＝按生物力量（四足） |
| `fork_animaltrick` | Label Name DC Slots Req Command Weeks | 需求 705：指令；Command＝ATTACK/FOLLOW/STAY/GUARD/STOP |
| `fork_animaltask` | Label Name DC Weeks Tricks MinInt Upgrade UpgradeWeeks | 需求 705：一般工作 |
| `fork_saddle` | Label Name Price RideBonus StayChance Bags Exotic Pack Weight Slot | 需求 705：鞍座、鞍囊、马辔 |
| `fork_template_spread` | Template, Spread, SpreadHit, SpreadTypes, SpreadDC, SpreadDelay, SpawnMax (as in fork_template), MinHD, MaxHD, MinAge, MaxAge (of the one struck down; age 0 wyrmling .. 11) | tried in order before the template row's own Spread; the first that fits is the only one that works |
| `fork_template_class` | Template, Class (classes.2da row), MinLevel, Domains (";"), Rebuke, Fall, Feats (";") | what the template does to those levels; undone with the template |
| `fork_favored_rise` | Class (classes.2da row), Level, Rises (1), NeedPrior (1: only with two or more favoured enemy feats) | from that class level, that many more favoured enemy rises to place (OW_FAVORED); tabletop rules |
| `racialtypes` ForkRaceCast（选填列） | `职业行:级数` | 经典规则下该种族本身像这个职业这么多级一样施法（法术位、施法者等级、已知法术；没有该职业等级时角色挂一个 0 级的职业栏放法术书，已知法术走补选窗口）；有该职业等级时相加。PnP 走 fork_monclass 的 CastLevel |
| `fork_lore_alias` | Script（正在运行的脚本名，末尾 `*` 为前缀）、Kind（CHECK／BONUS）、Skills（skills.2da 的 Label，`;` 分隔）、Mode（照写 BEST／EACH，引擎按 Kind） | PnP：列出的脚本 GetSkillRank／GetIsSkillSuccessful 用 SKILL_LORE 时取 Skills 里最高的（CHECK）；它的 EffectSkillIncrease／Decrease 与加到物品上的技能加值 Lore 改给每一项（BONUS）。include 里的代码按引用它的脚本名算。标签 OW_LORE_ALIAS 是跟着物品属性走的副本 |
| `fork_template` | AbilityMax StripFeats FeatUses | 需求 731 的选填列（只 PnP）：AbilityMax＝`Dex:10;Wis:10`，该属性最高到这个值（物品、效果也不能超过）；StripFeats＝专长行 `;`，带模版时失去（超自然专长没在 fork_featkind 登记的写这里）；FeatUses＝`专长:每日次数[:条件]`（条件同 ForkReq，如 `Paladin:5`；多项取成立中最大的）。另：StripKind 含 SP 时，种族给的会施法专长与这些专长的类法术也失去 |
| `fork_form` | TrackBonus | 需求 731-10：在这个形态时追踪的生存检定加值 |
| `fork_naturalup` | Feat Kind Steps | 需求 571（MM p.304 强化天生攻击，只 PnP）：有该专长（不算次数）的生物，`fork_natural` 里 Kind 栏相同的那件天生武器伤害骰在武器变大表上升 Steps 阶（空＝1；Kind 空＝每件天生武器）。生物变量 `OW_NATURAL_STEP`（整数）＝每件再升这么多阶，模板或脚本可直接设。表：1d2、1d3、1d4、1d6、1d8、2d6、3d6、4d6、6d6、8d6、12d6。C#：`NaturalWeapons.StepUp`。 |
| `fork_race_pnp` | Race Feat Op | PnP 下种族专长增减 |
| `fork_race_uses` | Race Feat PerHD（选填 Uses、Ability、MinScore） | PnP 下种族专长的每日次数：Uses 取代原次数，PerHD 随生命骰增加；Ability（0–5）现值低于 MinScore 时次数为 0（侏儒类法术要魅力 10）。任何种族行都可用 |
| `fork_feat_save` | Feat SaveType Bonus Pnp（选填 Type Cond Spells School Effect HideScript Except） | 选填栏：HideScript＝1 时 PnP 下脚本的 `GetHasFeat` 对该专长回 FALSE（Except＝`;` 隔开的脚本名照旧看得到；需求 681，引擎自己的判定与经典规则不变）；Effect＝效果型态名（`;` 隔开，如 PARALYSIS、SLEEP、STASIS、STUN；需求 416：龙图腾对麻痹和睡眠 +2），SaveType 留空的行里与 Spells、School 并列的一个条件，法术要在 fork_spell_effect 表里列有其中一种才算；Type＝加值类型名（sacred、morale…），PnP 下同名只取最高，经典直接相加；Cond＝生物区域整数变数名，非 0 才算；SaveType 留空的行＝对法术的豁免，用 Spells（法术编号 `1;2;3`）或 School（`spells.2da` 学派字母）指定，石化这类没有豁免类型的用 Spells 列法术。专长对某种豁免类型（SAVING_THROW_TYPE_* 编号，如寒冷 12、火焰 7）的加值，多行相加。Pnp 0＝两种规则都给，其他或空＝只在 PnP。天候的寒热检定不算。同一加值若脚本（PRC 的 `PRCMySavingThrow`）也在给，要先把脚本那份关掉再填表，否则重复；需求 637：选填栏 `CasterAlign`（Good、Evil、Lawful、Chaotic）的行只看来源——对该阵营生物的任何法术或效果的豁免加 Bonus（SaveType、Spells、School 不看，只 PnP；渊狱血脉对善良 +1） |
| `fork_spell_effect` | Spell Effect | 法术用的效果型态（需求 416，只 PnP 才有人读，`CreatureRules.SpellEffects`）：Spell＝spells.2da 行，Effect＝型态名，`;` 隔开，同一法术可写多列，名字自订（PARALYSIS、SLEEP、STASIS、STUN 等）。给 fork_feat_save 的 Effect 栏对照用：豁免的是这个法术，它的任一型态在那一行的 Effect 里就加。可没有这张表 |
| `fork_feat_hp` | Feat PerLevel Class | 有 Feat 的生物每个等级加 PerLevel 点最大生命（需求 393，E82；只 PnP）：Class＝classes.2da 行，只算那个职业的等级（空＝每一级）。同一生物所有符合的行相加；Toughness 的固定 +3 不是这张表。可没有这张表 |
| `fork_nondetect` | Feat Level Self | 有这个专长的生物恒定防侦测：Level＝防侦测的施法者等级（空或 0＝生命骰），Self 1＝难度 15＋等级（否则 11＋）。对它施放预言系法术、或观察者身上的真知术、识破隐形要看穿它时，施法者掷 1d20＋施法者等级，没过就对它无效（每个效果对每个生物只掷一次）。PnP |
| `fork_breath` | Label Feat Race Sub MinHD Shape LenPerHD LenMin LenMax Width Arc Dice DicePer PerHD DamageTypes DamageType Save DC Cooldown Action Foes [ThenEffect… Ground… StrMod AimDC Ammo] | 随生命骰成长的喷吐（编号 426，PnP；龙裔「龙之相·心」）。Feat、Race 至少填一个，填了的都要符合；Sub＝由哪个子专长号触发（空＝专长本身）；MinHD＝生命骰至少；Shape＝Line（缺省）或 Cone；LenPerHD×生命骰＝长度（尺），LenMin 缺省 5，LenMax 上限；Width（线宽，缺省 5）、Arc（锥张角，缺省 90）；Dice＋每 PerHD 生命骰 DicePer＝伤害骰（`1d8`；PerHD 3＝每 3 个生命骰多一颗）；DamageTypes＝可选种类 `Acid;Cold;Electrical;Fire`（空时用 DamageType 的位）；Save＝Reflex（缺省）、Fort、Will；DC＝`Breath`（缺省）、`Local:变量名` 或数字；Cooldown＝冷却回合骰（`1d4`）；Action＝回合动作号（缺省标准）；Foes＝1 排除友方（缺省都吃）。用法见「随生命骰成长的喷吐、视觉分段、专长免疫、翼的飞行」；选填 Ground（vfx_persistent.2da 行号或 LABEL）、GroundSpell（这块地的脚本和豁免借用哪个法术的行）、GroundMinutes（留多久，缺省 60）：喷吐在它走过的范围正中留下一块持续区域（泥土魔像的油腻地面，需求 440）；选填 ThenEffect＝Blind（看 ThenSave、ThenDC、ThenDamage 轮数）；ThenEffect＝Petrify：喷吐本身的豁免没过就永久石化（不看 ThenSave 等，可不填 Dice，需求 468 后补）；Cooldown 也可以是纯数字＝固定回合数（`5`）；选填 Shape=Hurl（需求 469，攻城魔像的岩弹）：LenMin＝射程增量、Width＝落点方格、`StrMod`＝1 伤害加力量调整值、`AimDC`（缺省 15）操作检定难度、`Ammo`（`3d4`，携带发数，存生物整数 `OW_AMMO_<Label 小写>`，没了回 −9）；只对有目标的使用，要看设计文件；Hurl 另有选填 Reload（装填的移动动作数）、BigHD／BigDice（够多生命骰改用的骰子），检定与表 3-26 调整值见 131 列 |
| `fork_visionhd` | Feat MinHD DarkVision LowLightMult BlindSense | 视觉随生命骰分段（编号 426，PnP）：每个持有的专长取 MinHD 够得上的最大一行；DarkVision（尺）、BlindSense（尺）取各专长最远，LowLightMult（2、3、4）取最大；与种族、fork_darkvision 的取大 |
| `fork_feat_immune` | Feat Immunity MinHD | 专长给的免疫（编号 426，PnP）：Immunity＝IMMUNITY_TYPE_ 后的名字（PARALYSIS、SLEEP、STUN……）或数字；MinHD 选填（生命骰至少）；等同效果或物品给的免疫 |
| `fork_darkvision` | Feat Class MinLevel Feet Extra | 专长或职业等级给的黑暗视觉（Feat 与 Class 至少填一个，都填则都要符合）：本来没有的取符合行里最大的 Feet，其余符合的行（或本来就有的）各加 Extra 尺。PnP；经典不分距离，不读 |
| `fork_race_skill` | Race Skill Bonus Terrain Material | 种族附条件的技能加值。Terrain＝地形名（`OW_TERRAIN` 那套：Forest、Frozen、Rock、Underground……），生物站在那种地形才有，算进 `GetSkillRank`；Material＝材质名（`;` 分隔多个，不分大小写），只在“关于一件物品”的检定里有：`GetIsSkillSuccessful` 的对象是物品时引擎自己加，脚本自己掷的用 `OpenWinter.SkillBonusFor`。商店算每件物品的价钱时也加：估价（技能 20）有 Material 的行，每 1 点＝那一件的价钱对玩家有利 1%（买价减、卖价加；同开店时脚本那次估价检定的点数算法）。两栏都填＝都要符合；都空＝无效（无条件加值写在专长或外皮）。多行相加。PnP |
| `fork_trees` | Appearance | 哪些可放置物外观（`placeables` 行号）算树，给 `OpenWinter.NearestTree`、`TreesWithin`。两侧都读 |
| `fork_monclass` | Class Level HD Race RacialClass RacialHD Str Dex Con Int Wis Cha Natural DR DRPower SR Cold Fire PoisonSave（选填 DRBypass Regen Feats CastLevel） | 怪物职业，每个职业等级一行。HD 0＝这一级不给生命骰：生命值 0、没有技能点、专长与属性点（专长每 3、属性每 4 的节奏照生命骰数算）；攻击、豁免照职业自己的表（空级重复上一行）。其余栏＝到这一级为止的总和：属性、天然护甲、减伤（DRPower＝能破它的增强值，空＝都破不了）、法抗、寒冷／火焰抗力与毒素豁免加值（100＝免疫）。有这个职业等级的角色两侧都照表给；变形时不算。PnP 才有：Race（任一行填）＝只有这个种族能选、这个种族首级只能选它；没升满不能选别的职业；RacialClass＋RacialHD＝旧角色在那个种族职业有这么多生命骰、又没有怪物职业等级的，生命骰满了视为满级，不满给到那么多生命骰对应的那一级。DRBypass＝原书能破减伤的条件（文字，取到这一级为止最后一行），写法照伤害减免表：magic epic good evil lawful chaotic silver coldiron adamantine bludgeoning piercing slashing，`+` 全要、`\|` 任一、`-` 都破不了，例：链魔 `silver\|good`。分辨武器材质与阵营的伤害减免还没进引擎，现在命中仍照 DRPower 算；脚本可读 `OpenWinter.Game.Rules.ForkMonsterClass.DamageReductionBypass`，那套减伤并入后改看这栏 选填栏 Feats（需求 561）：这一级为止给的专长（feat.2da 行，`;` 隔开，累计；失去职业等级就收回）；CastLevel（需求 561）：这个职业在自己身上的施法者等级（空＝全等级；翼蛇人填一半当吟游诗人）。 |
| `fork_monclass` | Class Level HD Race RacialClass RacialHD Str Dex Con Int Wis Cha Natural DR DRPower SR Cold Fire PoisonSave（选填 DRBypass） | 怪物职业，每个职业等级一行。HD 0＝这一级不给生命骰：生命值 0、没有技能点、专长与属性点（专长每 3、属性每 4 的节奏照生命骰数算）；攻击、豁免照职业自己的表（空级重复上一行）。其余栏＝到这一级为止的总和：属性、天然护甲、减伤（DRPower＝能破它的增强值，空＝都破不了）、法抗、寒冷／火焰抗力与毒素豁免加值（100＝免疫）。有这个职业等级的角色两侧都照表给；变形时不算。PnP 才有：Race（任一行填）＝只有这个种族能选、这个种族首级只能选它；没升满不能选别的职业；RacialClass＋RacialHD＝旧角色在那个种族职业有这么多生命骰、又没有怪物职业等级的，生命骰满了视为满级，不满给到那么多生命骰对应的那一级。DRBypass＝原书能破减伤的条件（文字，取到这一级为止最后一行），写法照伤害减免表：magic epic good evil lawful chaotic silver coldiron adamantine bludgeoning piercing slashing，`+` 全要、`\|` 任一、`-` 都破不了，例：链魔 `silver\|good`。分辨武器材质与阵营的伤害减免还没进引擎，现在命中仍照 DRPower 算；脚本可读 `OpenWinter.Game.Rules.ForkMonsterClass.DamageReductionBypass`，那套减伤并入后改看这栏 需求 556：DRBypass 有写（例 `silver|good`）的列，PnP 下减免改走 `ForkReduction` 的材质／阵营判定（`ForkMonsterClass.DamageReduction(w, o, blow)`），打得穿就不扣；没写 DRBypass 的照 DRPower。 |
| `fork_spell_type` | Spell Type | 只对一种生物类型有效的法术（魅惑人类＝Humanoid；同一法术可列多行）。目标的种族行（ForkPnpType）或自身（`OW_TYPE`）明写了别的类型就免疫；没写类型的目标照旧由法术脚本判断。PnP |
| `fork_creaturetype` | Feat Class MinLevel Race Type Classic | 职业等级或专长把角色的生物类型改掉（元素学者 10 级变元素）：Race＝改成的 `racialtypes` 行，Type＝类型名（同 `OW_TYPE`，空＝照 Race 行推），多行符合取最后一行；Classic 1＝经典也改（空＝只 PnP）。改后看新类型的：对种族的效果与物品属性（vs race 加值、伤害、命中触发）、宿敌、对种族的战斗训练、生物类型（`fork_spell_type`、类人与否）、要不要呼吸。不变的：`GetRacialType`、物品使用限制、专长先决、种族给的一切（查新类型用 `CreatureInfo` 的 TypeRace） |
| `fork_feat_gift` | Feat Land Fly Swim Climb DR（选填 Run RunCheck） | 专长给身体的加值（两种规则都算，同一专长或多个专长相加）：Land／Fly／Swim／Climb＝该速度加几尺（Fly／Swim／Climb 只加在本来就有的速度上，Land 一律加；经典下 Land 按比例加快）；DR＝伤害减免 x/–，叠加在生物其他减免最高的那个之上。《龙族大全》提高速度＝Land 10 Fly 20 Swim 10 Climb 10；忍受打击＝DR 2；Run＝奔跑倍数加几、并保住奔跑时的敏捷加值（飞跑＝1），RunCheck＝继续奔跑的体质检定加值（耐力＝4），见「奔跑模式」 |
| `fork_feat_conceal` | Feat Percent Light（选填 MinHD） | 需求 609：专长给的隐蔽（miss chance），只 PnP。Light＝Dim（昏暗或全黑处）／Dark（全黑处）／Any，空＝不成立；多行取最大 |
| `fork_scryspell` | Spell | 需求 564 第 6 项：列出的旧法术（PRC8 的探知／遥视类）放出时引擎发 `OW_ON_SCRY`，处理器跳过则法术不生效 |
| `fork_invlevels` | Class Feats Halved | 需求 624：哪些职业的等级算进邪术师（invoker）等级。`Feats` 空＝一直算；有 `Feats`（专长行号 `;` 隔开）＝`INV_Caster` 为 2 且有其中一个专长才算；`Halved` 1＝一半进位。没有这张表＝PRC8 原有的行（162、184、185 一直算，其余按专长） |
| `fork_volume` | Type Row Cuft | 需求 564 第 13 项：物件体积（立方尺）。Type＝Item／Placeable／Door，Row＝物品的 baseitems 行或放置物／门的外观行；物件整数 `OW_VOLUME_CUFT` 优先 |
| `fork_skillmastery` | Feat Count AddInt ClassOnly Prefix | 需求 605：技能精纯专长，玩家挑 Count（默认 3）＋智力调整值（AddInt 1）个技能（ClassOnly 1＝本职技能）可随时取 10；Prefix 空＝存生物字串 `OW_MASTERY_<专长号>`，有写＝每挑一个另设整数 Prefix＋技能行＝1 |
| `fork_craftskill` | Feat Class MinLevel Skill DcArcane DcDivine ForkSystemOnly | 需求 625：打造时用技能检定代替缺的法术（CAr 点化物品）：Feat 持有或 Class＋MinLevel 达到，Skill 用哪项技能，奥术法术 DC＝DcArcane＋环级、神术＝DcDivine＋环级 |
| `fork_healpool` | Feat Mult Plus Classes | 需求 617：每日治疗点数池，Mult（默认 5）×(Plus（默认 1）＋等级)；Classes＝职业行 `;` 分隔其等级相加，空＝总等级。只 PnP |
| `fork_psiitem` | Resref Level | 需求 596：算灵能物品的蓝图（不是灵能制作专长做的）与它的显能者等级；物品整数 `OW_ITEM_PSIONIC` 优先 |
| `fork_raiseclass` | Spell | 需求 597：算「复生类」的法术（只有它们救得回带 `OW_RAISE_ONLY` 的尸体）；没有表时按法术名 Resurrection、True Resurrection、Miracle、Wish |
| `fork_creaturekind` | Kind Race Appearance Feat | 需求 597：生物种类标记（`SUNLIGHT` 怕阳光、`UNDEADLIKE` 当不死看）；一行的 Race（`racialtypes` 行）、Appearance、Feat 任一符合就属这个种类 |
| `fork_creation` | Type Key Stuff | 需求 597：造物的物品材质；Type＝Resref（Key 是蓝图）、Base（Key 是 baseitems 行）、Material（Key 是 `fork_material` 标签）；Stuff＝VEGETABLE、MINERAL、PRECIOUS、OTHER1–3，`;` 隔开 |
| `fork_hide_rule` | Feat Place（选填 MinHD） | 需求 609：有专长就能在 Place 处于众目下进入潜行（视线躲藏）。Place＝Any／Natural／Urban／Dim，只 PnP |
| `fork_race_domain` | Race Must Only | 种族限制牧师的领域：Must＝两个领域里必须有一个是它（风元素裔必须选风）；Only＝两个领域都只能从这份清单里选（`;` 分隔，空＝不限）。同一种族可以多行。建角、升级选领域与套装自动补全都照它；建角数据每个种族带 `domainMust`、`domainOnly` 给客户端筛选。已经选好的角色不动（合法性重放不查）。PnP |
| `fork_race_pact` | Race VsRace VsAppearance VsSubtype Hours Attack Save Caster Manifester LoseFeats | 种族的誓约：这个种族攻击或试图伤害（攻击、战技、有害法术）某类生物后受罚。VsRace＝对方种族行，VsAppearance＝对方外观行（`;` 分隔），VsSubtype＝对方子类；填了的都要符合。Hours＝持续游戏小时（空＝24），Attack／Save／Caster＝攻击检定、全部豁免、施法者等级各减多少，Manifester（选填，需求 452）＝显能者等级减多少，空＝跟 Caster 同数（每个显能职业都减，最低留 1 级），LoseFeats＝期间不能用的专长（`;` 分隔，GetHasFeat 为假）。再犯重新计时、不叠加。例：林君精灵打绿龙 `107 11 <绿龙外观> **** 24 1 1 1 <树行专长>`。PnP |
| `fork_subtype` | Subtype Appearance | 元素子类 |
| `fork_terrain` | Tileset Terrain Ground Difficult | 地砖集当作哪种地形；选填 Ground＝整个地图的难行地面种类（同 `OW_GROUND_KIND`，如 Rubble 碎石）、Difficult＝1／2（同 `OW_DIFFICULT`），洞穴图块集整片是碎石就填；区域或触发区自己标的优先，`-1` 的路照旧不难行，两栏空＝不变 |
| `fork_monster` | ResRef Appearance Speed Fly FlyMan Hover Glide Climb Swim Burrow Tremor Hunts Reach Long Darkvision LowLight Blindsense Blindsight ColdSave HeatSave ColdProt HeatProt NoBreath WaterBreath NoHands Type Subtype Home Vars Templates Form | 怪物总表（需求 200）：非玩家生物进入世界时（PnP），照这张表补局部变数，不改蓝图。先比蓝图（ResRef），再比外观（ResRef 栏 `****` 的列的 Appearance）。每栏补一个变数，生物身上已有的不盖（蓝图或脚本给的照旧）；数字栏 0 或 `****` 不补。对应：Speed→`OW_SPEED`、Fly→`OW_FLY_SPEED`、FlyMan→`OW_FLY_MAN`（1 笨拙至 5 完美）、Hover→`OW_FLY_HOVER`、Glide→`OW_GLIDE`、Climb→`OW_CLIMB_SPEED`、Swim→`OW_SWIM`、Burrow→`OW_BURROW`、Tremor→`OW_TREMOR`、Hunts→`OW_BURROW_HUNTS`、Reach→`OW_REACH`、Darkvision→`OW_DARKVISION`、LowLight→`OW_LOWLIGHT`、Blindsense→`OW_BLINDSENSE`、Blindsight→`OW_BLINDSIGHT`、ColdSave→`OW_COLD_SAVE`、HeatSave→`OW_HEAT_SAVE`、ColdProt→`OW_COLD_PROT`、HeatProt→`OW_HEAT_PROT`、NoBreath→`OW_NO_BREATH`、WaterBreath→`OW_WATERBREATH`、NoHands→`OW_NO_HANDS`（可填 −1）；字串栏 Type→`OW_TYPE`、Subtype→`OW_SUBTYPE`（`Fire;Extraplanar`）、Home→`OW_HOME_PLANE`。Vars 自由写其他已登记的变数，格式 `名称=3;名称=fire`（整数＝整数变数，其他＝字串变数）。Reach 没填、生物是大型以上时照原书体型给触及（《怪物图鉴》p.314／《玩家手册》p.149）：高型大型 10、超大 15、巨型 20、超巨型 30 尺；Long＝1（长型：马、龙）5、10、15、20。经典规则不补。玩家角色不补。`fork_burrow` 照旧，补这张表没给的掘地三项。Templates（需求 372）：`;` 隔开的 `fork_template` 标签，怪物进世界时依次 `ApplyTemplate`；已有、种族或类型不合（-4）、互斥（-3）、无此模版都略过不报错。Form：一个 `fork_form` 标签，套完模版后 `ShiftForm` 进该形态（空＝不动，已在其中就留着）。两栏只在 PnP、玩家角色不补，每只怪只做一次（整数 `OW_MONSTER_TEMPLATED` 记着，读档不重做） |
| `fork_race_heads` | Race Gender Heads Head Skin Wings Tail Scale Hair Tattoo1 Tattoo2 | 种族的头与起始外观（需求 21，**客户端读**，两种规则都用）：Gender 0 男 1 女，`****`＝两性通用，有该性别自己的行就用那行。Heads＝建角能选的头（`;` 分隔，可写范围 `40-42`）；没装的头略过，全都没装就照旧列出全部。Head 默认头（不在可选里就取第一个可选的）、Skin 默认肤色（颜色第 0 格）、Hair 默认发色（第 1 格，`pal_hair01` 色号）、Tattoo1／Tattoo2 默认刺青色（第 2、3 格）（这三栏是需求 320，没有这些栏的旧表照旧）、Wings、Tail 默认翅膀尾巴，选种族、性别时套上，玩家之后仍可改。Scale＝角色模型缩放（1＝原大），建角时记成 `OW_LOOK_SCALE`。没有行＝同原版 |
| `fork_burrow` | ResRef Appearance Burrow Tremor Hunts | 天生会掘地的怪物（需求 57）：非玩家生物进入世界时（PnP），身上没有 `OW_BURROW` 就照这张表补 `OW_BURROW`、`OW_TREMOR`（尺）、`OW_BURROW_HUNTS`。先比蓝图，再比外观列（蓝图栏 `****` 的列）；已有的变量不盖。存档里已经在场的生物不补。 |
| `fork_waterbreath` | Spell Item Slot Pack Air | 哪些法术、物品算「能在水下呼吸」（需求 201、203）：`Spell` 是 spells.2da 列号，身上有这个法术编号的效果就不用憋气。物品行（ApiLevel 239）：`Item`＝物品 resref，穿戴的（`Slot` 填 INVENTORY_SLOT 序号限定装备栏，空＝任何装备栏；`Pack` 1＝放在背包里也算）让穿戴者在水下呼吸（适应项链、水下呼吸头盔、珍珠）；`Air` 1＝连空气里也不用呼吸；物品整数 `OW_WB_OFF`＝1 暂时失效（需口令的头盔）。引擎内建水下呼吸术 3399、水仙女 1956、冥河泅泳 18072，没有这张表也认；表只用来再加。 |
| `fork_ceiling` | Tileset Meters | 地砖集的天花板高度（米；需求 58）。倒挂的高度、够不够得着都用它；区域变量 `OW_CEILING_M` 优先。 |
| `fork_passive` | Feat Script Pnp | 专长给的常驻能力（需求 120）：持有 Feat 的生物在进入世界、得到专长、等级变化、休息完、复活、变形结束、规则切换、改换守护神时以自己为 OBJECT_SELF 跑 Script；不再持有时再跑一次让脚本收回。Pnp：1 只在 PnP、2 只在经典、`****` 都跑。引擎每秒看一次，所以最多晚一秒。原因见 `OW_PASSIVE_WHY`。脚本自己给效果加标签、先拆再给（重跑不叠），用 `SupernaturalEffect` 免驱散与休息。死着的时候不跑。 |
| `fork_favored` | Feat Class（选填 Deity） | 专长让一个职业成为本命职业（需求 128；Frostburn 赫尔德之印记）：持有 Feat 的生物，Class 的等级不算进兼职经验惩罚，种族原本的本命职业照旧。Deity 有填＝守护神要是其中之一才算（写法同先决条件的 `DEITY`：`|` 分隔、底线代空白、不分大小写），改信就失去。PnP 与经典都读。 |
| `fork_familiar` | Feat Class MinLevel Kind Value Param Script Group Range | 主人的职业、专长对魔宠的改动（需求 108；只在 PnP 读，经典的魔宠照原版）。一列一项。谁适用：Feat 有填＝主人要有那个专长；Class 有填＝主人要有那个职业至少 MinLevel 级（没填算 1）。Kind：`LEVELS` Class 的等级算进魔宠等级（原本只算法师、术士）；`RACE` 魔宠的种族类型改成 racialtypes 第 Value 列（异怪等）；`SIZE` 体型加 Value 级（负数缩小）；`APPEARANCE` 外观改成 appearance 第 Value 列；`SCRIPT` 本身不做事，只跑 Script；`MASTERSAVE` 魔宠活着且在 Range 尺内（没填 5）时主人对法术的豁免加 Value，Param 有填＝只对那些描述符的法术（`prc_spells` Descriptor 的位，十六进位，`0x10000` 影响心灵），几列取最高；`PICKS` Group 那一组主人可以选 Value 个（适用的几列取最高）。Script：任何 Kind 都可填，魔宠出现、自己的生成脚本跑完后以魔宠为 OBJECT_SELF 跑，期间有 `OW_FAMILIAR_ROW`（模板、特殊能力由它套）。Who（选填，需求 380：空／FAMILIAR＝魔宠，COMPANION＝动物伙伴，BOTH＝两者；伙伴用同一套 Kind：`LEVELS` 加进伙伴的有效德鲁伊等级、`RACE`／`SIZE`／`APPEARANCE`／`SCRIPT`、`MASTERSAVE` 伙伴在 Range 尺内时主人豁免加值；伙伴列的 Script 里 `OW_FAMILIAR_ROW` 同样有）。`PICKS`／Group 的可选项对魔宠与动物伙伴列都一样用（Who 只决定那一列作用在谁）。Group 有填的非 `PICKS` 列是「可选项」：主人用 `OpenWinter.FamiliarPick` 选了才算，选择存在主人身上，每次召唤时读，所以重新召唤前可以重选；条件不再符合的选择不算。 |
| `fork_dragoncraft` | Label Name Part Skill Price Dc Kind Note | 龙匠手艺制作目录（需求 584，U 线 MundaneDragoncraft；Draconomicon p.116）：一列一种龙类手工艺品，Part＝龙部位（对 fork_dragonpart），Price＝零件价，Dc＝手艺 DC，Kind＝种类；做的人要有专长 ZH_Dragoncrafter。数据由 A 并入。 |
| `fork_relicability` | Ability Name Kind PropType SubType CostTable Max3–Max8 Budget Weapon Theme MakeSpells Text | 自由设计圣物的能力目录（K2，RelicDesign）：一列一种能力；Kind A／B／C／H＝带属性的能力（PropType 指 itempropdef 行，Max3–Max8 是各个槽位能给的最大值），Budget＝占的预算，Weapon＝只限武器，Theme＝主题，MakeSpells＝法术行号（分号分隔，可写法术标签），Text＝说明。数据由 A 并入。 |
| `fork_featkind` | Feat Kind | 专长的种类（需求 239）：一列一个专长，Kind 是模块自订的字（`PSIONIC` 灵能专长、`METAPSIONIC` 超能专长……）。只给 `OpenWinter.FeatOfKind` 列举用，引擎本身不靠它判规则；一个专长要算两种就写两列。 |
| `fork_runecircle` | 符文环：Label、Races 等（需求 534；本体见 295） |
| `fork_synergy` | Skill FromSkill（选填 Ranks Bonus Feat Pnp） | 技能协同（需求 128）：FromSkill 的基础级数达 Ranks（没填＝5）时 Skill 加 Bonus（没填＝2）；Feat 有填＝要有这专长才算（吟游诗人逸闻知识配历史知识 5 级）。Pnp：1 只在 PnP、2 只在经典、`****` 都算。多列相加。 |
| `cls_pres_*`（原版的职业先决条件表） | LABEL ReqType ReqParam1 ReqParam2（选填 ReqParam3） | 新增的 ReqType（需求 85、123、194；旧的类型意义不变，没写新类型的表结果与以前相同）。`SPELLDESC`：P1＝描述符位（`prc_spells.2da` 的 Descriptor，十六进位，可相加）、P2＝要会几个、P3＝其中一个至少几环（选填）；算已知法术、整表准备型职业在有法术位的环级的全部法术、领域法术。`NOTRACE`：P1 种族不能选。`MODVAR`：模组上的整数变量 P1 要等于 P2（`VAR` 看的是角色自己的变量，照旧）。`DOMAIN`：要有领域 P1。`GENDER`：P1 性别（0 男 1 女…），多列＝其中之一。`DEITY`：P1 守护神名，一格可用 `|` 列多个、底线代空白、不分大小写，多列＝其中之一；NPC 也看。编号组：`FEATGRP` `CLASSGRP` `RACEGRP` `DOMAINGRP`（P1＝编号、P2＝组号）、`SKILLGRP`（P1 技能、P2 组号、P3 级数）、`BABGRP`（P1 基本攻击加值、P2 组号）、`SAVEGRP`（P1 豁免 1–3、P2 组号、P3 数值）、`SPELLGRP`（P1 法术环级、P2 组号），同组号的列算一组，各组分开算；`GRPNEED`（P1 组号、P2 至少几个）没写＝一个。原有的 `FEATOR` `RACE` `CLASSOR` 仍是各自一组「其中之一」。 需求 461 第 3 项（魂能，只在魂能系统开着时检查，没开就略过）：`ESSENTIA`：P1＝魂能池至少 N；`MELDS`：P1＝能塑造至少 N 个灵魂融合（各魂能职业里最多的那个）；`CHAKRA`：P1＝脉轮名（Crown Feet Palm Arm Brow Shoulder Throat Waist Heart Soul Totem）或位值，要有一个魂能职业现在开放那个脉轮可连。「能施放 N 级奥术／神术」早就有：`ARCSPELL`／`DIVSPELL`。 |
| `fork_storestock` | Module Store Item Price Count | 给不能改的模组的商店补货（需求 60）：Module＝模组标签或名字，Store＝商店标签或蓝图（结尾 `*` 当前缀），`****`＝任何。商店第一次打开时补 Item；Price＝单价（`****` 用物品自己的），Count＝数量（−1 或 `****`＝卖不完）。补过记在商店的 `OW_STOCKED`。两种规则都作用。 |
| `fork_drops` | Module ResRef Appearance Race Tag Item Chance Count NoSummons | 怪物死亡掉落（需求 60）：ResRef、Tag 可用结尾 `*`；四个条件栏 `****`＝不限，全是 `****` 的列不算。死时照 Chance（百分比，`****`＝100）把 Count 个 Item 放进尸体，一具只给一次（`OW_DROPS_DONE`）。NoSummons＝1 不算召唤物、魔宠、伙伴、随从。玩家角色不掉。变形的生物死时先变回，所以比的是本来的外观。 |
| `fork_planes` | Plane Kind Name Gravity Time Morphic Element Energy GoodEvil LawChaos Magic Enhanced EnhancedAs Impeded Special Subtype Area | 位面定义；同名的列取代内建的：《城主指南》3.5 第 151–167 页巨轮的 27 个位面（material；ethereal、shadow、astral；air、earth、fire、water、positive、negative；ysgard、limbo、pandemonium、abyss、carceri、hades、gehenna、baator、acheron、mechanus、arcadia、celestia、bytopia、elysium、beastlands、arborea、outlands）。Name＝显示名（英文，cn.tsv 翻译）。Kind：Material／Transitive／Inner／Outer／Demiplane。Special＝各位面页其余规则，“;”分隔：class+10（能量主导位面：用该能量的职业能力如驱散不死生物按 +10 级）、trap（诱陷：每周意志检定 DC 10+待的周数，失败就离不开）、revive（战死者次日黎明复生）、no-material（法术除力场外碰不到物质位面）、wild20（狂乱魔法检定 DC 20，混沌海）、wind（狂风：远程 −2、微型以下被吹倒，喧癫空隧）；trap、wild20、wind 已有效果（`ForkPlaneHazards`），其余只记资料。Area＝模组没有这个位面的区域时插入的地图 |
| `fork_plane_area` | Area Plane | 区域 ResRef 属于哪个位面（给不能改的模组） |
| `fork_plane_layers` | Plane Layer 加任意特性栏（Gravity Element Energy Magic Special…） | 层的特性，先于位面的；内建：baator/phlegethos Element fire、baator/cania Element cold、pandemonium/phlegethon Gravity normal。区域用 `OW_PLANE_LAYER` 指层 |
| `fork_itemhp` | BaseItem Hardness HP | 物品的硬度与生命值（击破） |
| `fork_maneuver` | Feat Spell Kind | 哪个专长、或选单专长的哪个选项（Spell）是哪个战斗动作（Kind 含 BullRush Overrun Charge ChargeBullRush ImprovedBullRush ImprovedOverrun ShieldBash ImprovedShieldBash；擒抱：Grapple ImprovedGrapple GrappleDamage GrappleAttack GrappleEscape GrapplePin GrappleBreakPin GrappleMove GrappleUseWeapon GrappleDraw GrappleRelease GrappleAuto；佯攻：Feint ImprovedFeint（PnP，经典没有）。改良战技的专长：ShieldWard（盾牌守护，被动）ShieldCharge（盾牌冲锋）ShieldSlam（盾牌猛击）AwesomeBlow（惊人一击）EarthsEmbrace（大地拥抱，被动）ScorpionsGrasp（蝎之擒，开关），PnP 由引擎接手、经典照 PRC8。**有 Grapple 这一列，PnP 下擒抱才由引擎接手；没有就照 PRC8**） 选填栏（需求 545，只管 Kind 为 Feint 的列，例：离奇虚招 27040）：`NeedBlade`＝1 主手要拿 fork_blade 列出的短刃、`PerRound`＝1 每轮一次、`Take10Feat`＝专长号，有这个专长唬骗固定取 10（`ForkManeuvers.RowOf`、`CombatSystem.FeintRowRefusal`）。 |
| `fork_grapplemod` | Feat Race Class MinLevel PerLevel ArmorMax FoeSizeMin FoeSize Check Escape Resist HoldOnly（选填 Dice SmallDice DamageType Rage） | 擒抱检定的额外加值（选填 Rage＝1：只在狂暴中才算，需求 416 熊图腾）：Feat、Race、Class 有填的都要符合（至少填一个），Check 加在所有擒抱检定，Escape 只加在挣脱，Resist 只加在抵抗别人的检定。MinLevel＝该职业至少几级；PerLevel n＝这一列的数值乘以（职业等级 ÷ n）；ArmorMax 0＝要无甲、1＝最多轻甲（没填不限）；FoeSizeMin＝对手要比自己大几级以上；FoeSize＝对手体型至少是哪一级（4＝大型）；HoldOnly＝「只用一个肢体抓」的 −20 减轻多少（多重擒拿 10、强效多重擒拿 20）。同一专长可写多列（例：2 级 +1、4 级再 +1）。可没有这张表；Dice（如 `1d6`，比中型小时用 SmallDice）＝擒抱中造成伤害时另加的伤害骰，DamageType 缺省 2 穿刺（盔甲尖刺、刺修罗的天生利刺） |
| `fork_onattack` | Feat Race Script When Cooldown（选填 Fear FearFeet FearClass FearRounds FearBelow） | 攻击、冲锋、飞过敌人头上时自动发动的能力（龙的气势凶猛，MM p.309；编号 207）：Feat／Race＝谁有（空＝不限）；Script＝跑在该生物身上；When＝位元 1 攻击、2 冲锋、4 飞过敌人头上（空＝三种都算）；Cooldown＝同一生物这一列再次发动前的秒数（空＝一轮）。见「气势凶猛这类自动发动」。需求 416：Fear＝1 且 Script 留空＝引擎自带的气势凶猛（龙、鹰图腾）：FearFeet 尺内（空＝30）比自己 Hit Dice 少的敌人做意志豁免（对恐惧），DC＝10＋½ 等级＋魅力调整值（FearClass 填职业行号就只算那个职业的等级，空＝总等级）；失败者 4 Hit Dice 以下恐慌（EFFECT_TYPE_FRIGHTENED），更强的震慑（攻击、豁免、技能 −2，标签 ZH_Shaken），FearRounds 轮（空＝4d6）；每个对象 24 小时内只试一次。可没有这张表 |
| `fork_grappleaction` | Label Name Feat Script NeedsPin Limbs Action | 模组列出的特殊擒抱动作（夺心魔的吸脑，MM p.187），脚本用 OW_GrappleAction(抓的人, Label) 叫：Name＝dialog.tlk 字串（给选单用）；Feat＝抓的人要有这个专长（没填谁都行）；Script＝跑在抓的人身上，被抓的在它的本地物件 OW_GRAPPLE_ACTION_HELD；NeedsPin 1＝要先压制住对方；Limbs＝抓的人的 OW_GRAPPLE_LIMBS 至少要这么多；Action＝花掉什么动作（TurnEconomy 编号，没填＝标准动作）。只在桌面擒抱有用。可没有这张表 |
| `fork_specialatk` | Label Race Feat Kind MinSize TargetSmallerBy Shape Radius Save DC Dice Natural StrMult DamageType Action Foes KeepBreath | 落在一片范围上的特殊攻击（编号 403，PnP；龙的碾压、扫尾，MM p.70-71）。Label＝脚本用的名字（`OW_SpecialAttack`）；Race（`racialtypes` 行）、Feat（专长号）至少填一个，填了的都要符合，Feat 填了的专长一使用，引擎就照这一列做（`ForkManeuvers.Use`）；Kind＝`Crush`／`TailSweep`；MinSize＝使用者体型至少（5 超大型、6 巨型、7 超巨型）；TargetSmallerBy＝目标至少小几级（碾压 3、扫尾 4）；Shape＝`Body`（龙自己占的空间，碾压的缺省）或 `Semicircle`（以占用空间边缘中点为圆心，朝外的半圆）；Radius＝尺，数字或体型表 `6=30;7=40`（巨型 30 尺、超巨型 40 尺），Body 不填就是龙占的空间；Save＝`Reflex`（缺省）／`Fort`／`Will`；DC＝`Breath`（10＋龙生命骰一半＋体质调整值，生物整数 `OW_BREATH_DC` 有设就用它）、`Local:变量名`、或数字；Dice＝`2d8` 或体型表 `5=2d8;6=4d6;7=4d8`；Dice 空时 Natural＝`fork_natural` 的行号，用那一列的 NumDice／Die，SizeScale 为 1 就按使用者体型沿天生攻击阶梯移动；StrMult＝再加几倍力量调整值（缺省 0；1.5，向下取整）；DamageType＝DAMAGE_TYPE 位（缺省 1 钝击）；Action＝回合动作数（TurnEconomy，缺省标准动作）；Foes＝0 连友方也算，缺省只算不是友方的；KeepBreath＝1 碾压的擒抱中龙仍可吐息（见 `OW_GrappleBreath`） |
| `fork_race_energy` | Race Type Immune Vulnerable | 种族自带的能量免疫与易伤（编号 403，PnP）。Race＝`racialtypes` 行（也认盖上的种族 `OW_RACE_OVERLAY` 和生物整数 `OW_DRAGON_KIN`）；Type＝DAMAGE_TYPE 位（16 强酸、32 寒冷、128 电击、256 火焰、2048 音波，可相加）；Immune＝1 免疫（100％）；Vulnerable＝多受几％伤害（书上的易伤 50）。同一种族可有多行，百分数相加（夹在 −100 到 100，跟物品、效果的免疫一起算）。没有这张表，或经典规则，行为照旧 |
| `fork_grab` | Feat Race Class Level Appearance Local Hit HoldOnly SmallerBy Bonus Constrict ConstrictStr Trip Weapon KeepBreath Snatch SnatchDice SnatchType | 精通擒拿（Improved Grab）与缠勒（Constrict）：符合该列的生物命中并造成伤害后免接触、免借机直接做擒抱检定。Hit＝哪些命中会触发，相加：1 天生武器、2 徒手、4 轻型武器、8 单手武器（没填＝1；蝎尾擒拿填 14）；HoldOnly 1＝只用那个肢体抓（检定 −20，自己不算被擒抱），2＝生物变量 `OW_GRAB_HOLD` 为 1 时才这样；SmallerBy＝目标至少要小几级（缺省 1；0＝同体型也行；−1＝照一般擒抱的上限，最多大一级）；Bonus＝检定加值；Constrict＝擒抱检定成功时的缠勒伤害骰（如 `2d6`）；ConstrictStr＝加几个「半份」力量调整（2＝1 倍、3＝1.5 倍）。可没有这张表，这时只认 `OW_GRAB`。谁有：Feat、Race、Class＋Level、Appearance、Local（生物变量名，不是 0 才算；填了的都要符合；熊、大猫、灰色撕裂兽、双足飞龙、软泥用外形）。Trip 1 的列不是擒抱，是狼的咬：命中后免接触、免借机直接比绊摔，输了不会被反绊。Weapon（编号 403）＝BaseItem 号，填了就只有用这种基础物品的武器命中才触发（龙的啮咬，天生武器栏里的啮咬生物武器），空＝照 Hit；KeepBreath＝1 抓住别人时仍可吐息，类法术与超自然能力要过专注检定（MM p.71；`OW_GrappleBreath` 查，类法术的施放检查对这样的持有者只剩专注检定，不再因姿势成分或施法时间超过标准动作而失败） |
| `fork_weaponuse` | BaseItem Trip Disarm Drop TwoHand Bash BashLight Reload RapidReload ReachFeet Adjacent NoThreat Provokes Nonlethal SetAgainstCharge Magazine | 武器可否绊摔、卸除加值、被反绊时可否丢下；TwoHand 1＝桌面规则下当双手武器（刺链）；Bash＝盾击的中型伤害骰（轻盾 3、重盾 4，没有这一栏的盾不能盾击），BashLight 1＝当轻武器。以下只在 PnP：ReachFeet＝长兵器在中型持有者手上的触及（10；鞭 15），持有者的天生触及照比例放大（大型持长柄刀 20 尺），打不到天生触及以内的敌人；Adjacent 1＝近身也能打（刺链、鞭）；NoThreat 1＝不威胁周围、不做借机攻击（鞭）；Provokes 1＝用它攻击像射击一样引发借机（鞭）；Reload 1＝装填是移动动作、2＝整轮动作（轻弩 1、重弩 2、手弩 1、连弩不填），装填引发借机，每轮最多射一发，整轮装填的隔轮才射；RapidReload 0＝快速装填专长对这把无效（没填＝有效，各便宜一级：移动→自由、整轮→移动）；Magazine（编号 504，只 PnP）＝弹匣的发数（连发弩 5）：打满这么多发后要换一匣，换匣是整轮动作、引借机，而且跟其他弩一样另一只手要空着（`fork_weaponrange` 的 OneHandPenalty 那一类，不空就挡下）；填了 Magazine 的武器不看 Reload 列，也不吃快速装填；Nonlethal 1＝天生造成非致命伤害（短棍、鞭、流星索、网）；SetAgainstCharge 1＝可以立起来对抗冲锋（戟、三叉矛、矮人矛斧；`OW_SET_CHARGE`），冲锋者先挨一下、伤害两倍 |
| `fork_weaponuse` 栏 `Weapon` | 需求 586-3：选填，填 `fork_weapons` 的 Label；这一行只管那一种武器（借同一个 BaseItem 的几种武器各有各的规则）。栏空或 `****` ＝照旧管整个 BaseItem |
| `fork_proneclass` | Feat StandCost NoAoO NoPenalty ChargeThrough Unburdened | 需求 538（PnP，CAd p.83–84，`ForkProne`）：有该专长（不算次数）的生物，这一列当作 OW_STANDUP_COST（StandCost，5＝自由动作）、OW_STANDUP_NO_AOO（NoAoO 1）、OW_PRONE_NO_PENALTY（NoPenalty 1）、OW_CHARGE_THROUGH（ChargeThrough，1 困难地形、2 盟友，多列相或）。Unburdened＝1：只在穿轻甲或不穿、负重不超过轻载时算（`DervishRules.Unburdened`，不看盾）。生物变量仍然有效，两边并用。空白或 **** ＝没有。例：速起（27328）StandCost 5 NoAoO 1 Unburdened 1；轻灵战斗（27310）NoPenalty 1 Unburdened 1；杂技冲锋（27329）ChargeThrough 3。 |
| `fork_onhurt` | Feat Script Melee | 有 Feat 的生物被攻击打出伤害（大于 0）时跑 Script：OBJECT_SELF＝受伤者，`GetLastDamager()`＝攻击者，`OW_HIT_DAMAGE` 等变量给这一击的资料。Melee 1＝只算近战。两种规则都有。可没有这张表 |
| `fork_turnkind` | Feat Race Only Flee Retry | 有 Feat 的生物驱散／震慑时也能影响别种生物（需求 393，E16；只 PnP）：Race＝racialtypes 行（如虫类、龙类），Only 1＝取代不死（这个生物不再影响不死）。同一生物可有多行。可没有这张表。**Flee**（选填，需求 407，鸦阁牧师 Destroy Undead）：1＝这个种族、这个 Feat 的驱散里，本来会被摧毁（生命骰 ≤ 驱散等级一半）的改成「逃离」：像一般被驱散一样 10 轮逃走、移动速度加倍，**只有被困住时才被摧毁**（引擎每半秒看一次，跑过之后位置停住不动＝被困，摧毁并提示驱散者）；日光领域（UsingSunDomain）照旧直接摧毁；震慑不受影响 **Retry**（选填，需求 407 第 3 项，鸦阁 PH p.48）：1＝不分职业，或填职业号（classes.2da 行号，多个用逗号，如牧师 `2`；只有该职业等级大于 0 的驱散者适用，同一专长给圣武士用时圣武士不重掷）；有这行 Feat 的牧师这一次驱散一个都没影响时，立刻用相反的方式重掷（好／中立改震慑，邪恶改驱散），不论成败都做一次 10% 的力量检定，结果记在生物整数 OW_POWERS_CHECKS／OW_POWERS_FAILS（失败时提示「黑暗力量察觉了你的举动」，后果由模块脚本接）。Retry 行的 Race 可空。 |
| `fork_turnresist` | Race Feat Local Bonus Wis | 额外的驱散抗性（需求 407，鸦阁「不死驱散抗性 +1」；只 PnP）：算驱散生命骰时加给符合的生物（接在原来的驱散抗性效果与物品属性之后）。每个符合的行都加：Race＝racialtypes 行（空＝不限），Feat（空＝不要求）与 Local（生物整数变量名，非 0 才算；空＝不要求），Bonus（空＝1），Wis 1＝取 Bonus 与该生物感知调整值中较大的。鸦阁：一行 `Race 24 Bonus 1`（所有不死 +1，没列的也算 +1）；一行 `Race 24 Feat <不死领主专长> Bonus 1 Wis 1`（领主再加 +1 或感知调整值取大）。没有这张表＝不加。只管引擎的驱散（ForkTurning），经典规则的 nw_s2_turndead 不看它 |
| `fork_onhit` | Feat Effect Save SaveType DC Rounds Chance Melee | 有 Feat 的生物这一击打出伤害（大于 0）后给目标挂状态（需求 393，E59；只 PnP）：Effect＝`EFFECT_TYPE_` 名（DAZED、FRIGHTENED、SLEEP、PARALYZE…），或 NAUSEATED（昏眩并标记反胃）、SHAKEN（攻击、豁免、技能 -2，并算进能力检定 -2）；Save＝1 强韧、2 反射、3 意志（空＝不豁免），SaveType＝`SAVING_THROW_TYPE_` 数字（空＝全部），DC（空＝10），Rounds（空＝1 轮），Chance（百分比，空＝100），Melee 1＝只算近战。豁免成功或免疫就不挂。可没有这张表 |
| `fork_precision` | Feat Dice Cond（选填 Energy） | 有 Feat 的生物每一击追加精准伤害（需求 393，E23；只 PnP；PHB 3.5 p.50）：Dice＝如 `2d6`，Cond＝空（每一击）、Sneak（只在这一击算偷袭时）、Melee、Ranged；需求 606：Cond 可用逗号接几个条件（都要成立），另认 Unarmed、Natural、Weapon、Charge、VsHurt、VsAttacker（目标最近一轮打过自己，反击）、Align:Evil（Good／Lawful／Chaotic）、Race:行、Type:名、Subtype:名；选填列 Energy（Fire Cold Acid Electrical Sonic Positive Negative Divine Magical）让这些骰改成能量伤害（龙拳、神圣打击）。暴击不乘；免疫暴击／偷袭的目标不吃。同一生物所有符合的行骰数相加。可没有这张表 |
| `fork_shooting` | Feat Kind Value Thrown | 射击与投掷（只在 PnP）：有 Feat 的射手得到 Kind 的效果。`Range`＝射程增量的百分比，Value 给射的、Thrown 给投掷的（远射 150、200）；`NoMeleePenalty`＝射进近战不 −4（精准射击）；`NoCover`＝无视掩蔽、`NoConcealment`＝无视未达完全的隐蔽（精通精准射击两列都填）。`Phase`＝射穿墙和门（同 OW_SHOT_PHASE）。没有这张表时照样算 −4 与掩蔽，只是没人免除 |
| `fork_stable` | Race Feat Appearance Bonus Overrun | 特别稳固的种族或专长（抵抗绊摔、冲撞、冲越）；Overrun 0＝对冲越不算（矮人）；Appearance＝四足的外形（熊、猫、狼、马、蜘蛛、龙等），四足种族（半人马、狮人、蛛化精灵、半羊人）用 Race |
| `fork_bigattack` | Kind Feat Race Class Level Appearance Spell Local MinSize FoeSmaller Dice7 StrHalves Reach7 Arc Half Prone | 大型生物的碾压与扫尾（需求 409，PnP，`ForkBigAttacks`，脚本调 BigAttack 才发动）。Kind＝crush 或 sweep；谁有同 fork_bodymod（Feat、Race、Class＋Level、Appearance、Spell、Local，至少填一个）；MinSize＝生物体型至少这么大（1 极小到 7 超巨，缺省 1：龙表碾压填 5、扫尾填 6）；FoeSmaller＝对手至少小几级才受伤（缺省 2）；Dice7＝每种体型的伤害（同天生武器的 Dice7）；StrHalves＝加几份半个力量调整；Reach7＝半径尺数（每种体型一格或一个数，缺省碾压 10、扫尾 20）；Arc＝受打击的角度（缺省碾压 360，扫尾 180，朝生物背后）；Half 1＝豁免成功减半；Prone 1＝豁免失败的被撞倒 |
| `fork_bodymod` | Feat Race Class Level Appearance Spell Local Moves Side Bonus Ability Size Each EachLocal（选填 ForkSystemOnly，需求 535） | 种族、专长、职业等级、外形、法术、局部变数给对抗检定的加值（PnP）。Feat／Race／Class＋Level／Appearance／Spell 填了的都要符合；Local＝生物身上不为 0 的局部整数。Moves＝字母 g 擒抱 b 冲撞 o 冲越 t 绊摔 d 卸除；Side 0 双方、1 发动、2 抵抗；Bonus（有 Local 而 Bonus 空＝用变数的值）；Ability 0–5＝再加该属性调整值；Size＝体型当成大几级（强壮体格），也算进「对手太大」的上限 Each × 生物变量 EachLocal 的值再加上去（塑魂每点精魄的加值）。 |
| `fork_charge` | Feat Race Class Level Appearance Spell Local Attack AC Dice Flat Powerful Pounce Need Npc Group EachAttack EachFlat EachLocal LevelClass EachLevelFlat | 冲锋的额外内容（PnP）。Attack＝+2 之外再加的攻击；AC＝−2 之外再扣的 AC；Dice（如 2d6）与 Flat＝冲锋第一击的额外伤害；Powerful＝强力冲锋（按体型 中 1d8／大 2d6／超大 3d6／巨 4d6／超巨 6d6，每多一列算大一级）；Pounce 1＝冲锋后整轮攻击、2＝两手各一击且没有 +2；Need 1＝目标失去敏捷加值、2＝只拿轻型武器、3＝轻型武器且副手没武器、4＝徒手；Npc 1＝没人操控的生物开打先冲锋；Group 相同的列只算第一列 EachAttack、EachFlat × 生物变量 EachLocal 的值加到攻击与伤害（钴蓝冲锋）。；Need 5＝这次冲锋带着已叫好的破邪斩（善或恶）；LevelClass（职业行）与 EachLevelFlat＝冲锋伤害每个该职业等级再加这么多（如冲锋破邪斩：圣武士 +2；G11 E15）。 选填栏 `StrHalves`（需求 572）：冲锋伤害再加力量调整值 × 这个数 ÷ 2（3＝1.5 倍，半人羊、牛头人）；旧资料不填照读。 |
| `fork_defend` | Class MinLevel | 防御式战斗与全力防御加上等级的职业 |
| `fork_twoweapon` | Feat OffAttacks Shield ShieldDefend RendDice RendWeapon RendStr SwiftStep | 双武器专长（编号 272；两种规则都读）：OffAttacks＝副手每轮攻击几次（高等双武器战斗填 3，第三击 −10），−1＝和主手本身的攻击次数一样、按同样的递减（完美双武器战斗）；弩没有快速装填时照旧只射一次。Shield＝双持两把武器或双头武器时给 AC 的盾牌加值（双武器防御填 1），ShieldDefend＝防御式战斗或全力防御时的值（填 2；`****`＝同 Shield）；盾牌加值只取最高，接触攻击不算。RendDice 或 RendWeapon 有填＝撕裂：同一轮内两手都打中同一个目标时追加一次伤害，每轮一次，只算这一轮排定的近战攻击（借机攻击和脚本另外发动的不算）：RendDice（如 `1d6`），RendWeapon 1＝再加两把里较小武器的伤害骰和增强加值（体型一样算副手），RendStr＝力量调整的百分比（150＝1.5 倍；力量是负的时只扣一倍）；伤害类型取较小武器的物理类型，照算伤害减免，不乘重击。多行不叠加：次数、盾牌值各取最高，撕裂取表里第一个符合的行。可没有这张表；SwiftStep＝1：这一轮两手都打中同一个敌人后，得到一次迅捷动作的 5 尺步（不算这一轮的 5 尺步，也不受“这轮已走过”限制，没用掉到本轮结束作废；G11 E72，生物整数 `OW_SWIFT_STEP` 记着到几秒）。 |
| `fork_detect` | Tileset Thickness | 该地块集多厚的墙（米）挡住侦测类法术；没列＝0.3 |
| `fork_feataction` | Feat Sub Cost Local LocalCost LocalFeat PerRound | 使用专长花什么动作（只在 PnP 读）。Sub＝子选项（`****`＝专长本身，或没有自己那一行的子选项）；Cost＝Standard、Move、Swift、Immediate、Free、FullRound；Local、LocalCost 可不填：使用者身上这个整数变量不为 0 时改用 LocalCost（按下去那一刻读，在专长脚本跑之前）。LocalFeat 可不填：使用者有这个专长（专长编号）时也改用 LocalCost，不看变量。PerRound 可不填：Free、Swift、Immediate 时每轮最多用几次（`****`＝不限），用满了就拒绝、不扣次数，新一轮重算（计数在使用者变量 OW_FEAT_ROUND_＋专长编号）。Free、Swift、Immediate 的专长不排队、不打断正在做的事：先记掉本轮的动作再当场生效（附带的法术瞬发、不走近目标），玩家点、快捷栏、`ActionUseFeat` 都一样；本轮那种动作已用掉就拒绝，不扣次数；回合制里别人的回合只有 Immediate 能用。其余消耗照旧排队，开始时记那种动作。近战攻击类专长不受这张表影响。脚本里不要再自己记 OW_SwiftActionUsed 等，否则会算两次 |
| `OW_FEAT_ROUND_` | 整数（使用者） | 引擎：本轮已当场用了几次某专长（后接专长编号，配 `fork_feataction` 的 PerRound），新一轮清掉；脚本只读 |
| `fork_reflect` | Feat Chance | 专长给的法术反弹（需求 615）：见 ApiLevel 337 行。 |
| `fork_spont` | Feat Class From To Level（选填 ToSchool ToDescriptor ToList） | 专长给的自发转换（需求 380 E41）：有 Feat 的准备型施法者可以把已准备的法术换成法术 To 当场施放，像牧师转换成疗伤术。Class（选填）限这个职业（classes.2da 行号），空＝任一准备型职业；From（选填）只能牺牲这个已准备的法术，空＝任何同环或更高环的已准备法术（照牧师的转换）；Level（选填）该转换占的法术环，给 To 不在职业法术表上的法术用，空＝To 在该职业的环位。只在 PnP「转换」子规则开着时读。5 版准备时扣一个同环位的位。需求 604：To 留空时可用 ToSchool（spells.2da 的 School 字母，逗号分隔）、ToDescriptor（prc_spells.2da 的描述语位，十六进制）、ToList（spells.2da 的法术表栏名，只取该表上的法术；本职业表里没有时按那张表的环阶）指一组法术，给出的条件都要成立。 |
| `fork_spellac` | Feat Bonus | 专长只对法术的接触攻击（TouchAttackMelee／TouchAttackRanged、射线）加的 AC（需求 380 E58）：有 Feat 的生物被法术接触攻击时 AC 加 Bonus，多列相加；武器攻击不受影响；经典规则无效 |
| `fork_spellschool` | Spell School Feat | 把法术当成另一个学派（需求 380 E67）：Spell＝spells.2da 行，School＝学派字母（A C D E V I N T），Feat 选填：有这个专长的施法者施放时它算那个学派，空＝对所有人。影响：法术专攻加值、fork_magic 的 School 行（CL／DC／DURATION／SAVE）、专精学派的禁学与法术位限制、法术防御（免疫、吸收）的学派。别处读 spells.2da 的 School 的地方不变（法术书的显示、PRC 清单等）；经典规则无效 |
| `fork_spellaction` | Feat Spell School Cost Uses Local | 专长把施法改成另一种动作（需求 380 E57，只在 PnP 读）：施法者有 Feat 时，施放（玩家点法术）改占 Cost 这种动作：Standard、Move、Swift、Immediate、Free、FullRound（同 fork_feataction），取代标准动作与迅捷（迅捷超魔）。Spell（spells.2da 行）、School（字母）选填，都空＝所有法术，取第一列符合的。鉴定时间没有这个入口，仍用 fork_casttime；需求 429：Feat 空（****、-1）的行不要专长，所有施法者都吃，当作这个法术本来的施放动作（直觉动作的羽落术用 Immediate、迅捷法术用 Swift、整轮法术用 FullRound）。有专长的行放前面，取第一列符合的。需求 471（选填，旧资料照读）：Uses（大于 0）＝这列只在 Feat 当天还剩这么多次时才算，照这列施放（法术真的放出时）扣这么多次（次数照 feats.2da USESPERDAY 与 fork_levelUses 等，休息恢复）；Local＝施法者的整数局部变量名，不为 0 才算。符合的行对异能也算：取代 fork_powers 的 Action（整轮异能遇 Standard 行就是标准动作，显能时间也跟着缩短）。 |
| `fork_reaction` | Event Kind Id Cost | 直觉动作能回应什么（需求 429，只 PnP）：Event＝时刻（Any、AttackDeclared、AttackHit、BeforeDamage、BeforeSave、ProvokesOpportunity、FoeMoves、HitPointsZero、FoeCasts、AllyAttacked；Any 每个时刻都算），Kind＝Spell（Id 是 spells.2da 行）或 Feat（Id 是 feat.2da 行），Cost＝动作名（同 fork_feataction，空＝Immediate）。生物有这个法术（能放）或有这个专长（还有次数）才列出；没列的时刻引擎也问不出，回合制那一层在对应时刻自己问 `ForkTurnBased.Reactions(生物, 时刻)`，措手不及（flat-footed）时回拒绝原因。 |
| `fork_pickcreature` | Resref Name HD Appearance | 让玩家挑一个生物用的名单（需求 462，PickCreature 默认表；HD 或 MaxHD 是生命骰上限，Appearance 外观行） |
| `fork_plantforms` | Appearance Name MaxHD | 活化植物等变成的较小植物形态（需求 455，美术线填模型清单）：Appearance＝appearance.2da 行，Name＝名字，MaxHD＝这个形态最多容许的生命骰（0＝不限）。OpenWinter.Shapechange 的「只限植物」要求外观在这张表里 |
| `fork_immune_fx` | Spell Kind Dice Type Rounds Descriptor [Local] | 对有 OW_SPELL_IMMUNE 的生物（魔像）这个法术不是被挡掉而是别的作用（需求 438 卷匣魔像）：Kind＝DAMAGE（Dice 如 2d6、Type 伤害类型名，不豁免：抹消术接触攻击伤害卷匣魔像）、INVISIBLE（Rounds 轮：秘密文页让它隐形如隐身术）、HEAL（Dice 空或 FULL＝全满，LEVEL＝每法术等级 1 点：阴影法术治疗影钢魔像，或骰子／数字：化石为泥治好泥土魔像）、PARALYZE（Rounds 轮，不豁免：绳索戏法麻痹绞杀魔像 1 轮）、HASTE（Dice 是轮数如 2d4：光亮效果加速影钢魔像，需求 440）、SLOW（Dice 是轮数如 2d6：化泥为石、中和毒性迟缓魔像，不豁免）。Descriptor 有填（描述符名，逗号分隔任一）＝不按 Spell 编号而是按法术的描述符匹配（需求 440 影钢魔像：Light→HASTE 2d4，Shadow→HEAL LEVEL）。法术行要 P 先有（spells.2da 现在没有抹消术、秘密文页）；选填 Local＝生物整数变量名：只对该整数不为 0 的生物算这一列，且优先于同一法术没有 Local 的列（需求 469 补，126）|
| `fork_graftshop` | Shop Graft PriceMult RemovePrice（选填 Name） | 移植师的可做清单（需求 465）：移植师的字串 `OW_GRAFT_SHOP` 指到 Shop 名；Graft 是 fork_graft 的 Label，或 `TYPE:` 加 fork_grafttype 的 Label（整类）；PriceMult 售价倍数（空＝1）；RemovePrice 拆除收的金币（空＝免费）。移植师还要会那一类（`OW_GRAFT_KNOW_<Label>`）。Name 是冒险者手册里该移植师的名字（需求 468，同一 Shop 取第一个非空的；没填用 Shop 名）。没这个表或没设 Shop＝会的类别全做、市价 |
| `fork_spelldesc` | Spell Descriptor | 法术的描述符补充（需求 440）：prc_spells.2da 的 Descriptor 位有的（Acid Air Chaotic Cold Darkness Death Earth Electricity Evil Fear Fire Force Good LanguageDependent Lawful Light MindAffecting Sonic Water）照读，没有的（Shadow、Negative 等）在这里列：Spell 是 spells.2da 行号，Descriptor 是名字，逗号分隔。缺列＝没有补充。给 `fork_immune_fx` 的 Descriptor 列和 `OW_SPELL_IMMUNE_DESC` 判断用，P 填资料。 |
| `fork_inc_act` | Feat Kind Class Ability Rounds Min | 魂裔牧师那三种能耗每日次数的东西（需求 428，只 PnP，要开魂能）：Feat＝耗次数的专长（次数在 feat.2da）；Kind＝CHANNEL（引导魂能，自由动作，一轮一次：得 Ability 调整值和 Class 等级÷2 中小的那个〔至少 1〕点临时魂能素，一轮）、TOUCH（魂触武器，移动动作：武器算作自己的阵营，投到容器「SOULTOUCH」里的魂能素是对反阵营的额外伤害，中立不能；Rounds 空＝3＋Class 等级÷2 轮，或写数字）、SHARE（分配魂能，标准动作：牺牲一个 Min 环以上的法术位，自己和 30 尺内友军得环数点魂能素到自己下回合结束；没魂能池的转成每点 1 生命治疗）。Class 空＝总等级 |
| `fork_absorb` | Part Skills Feat NeedClass NeedFeat NeedRace [Fresh] | 吸收肉体（编号 469 第 3 项，PnP；`OpenWinter.AbsorbBody`）：一行一个身体部分。Part＝眼 eye、耳 ear、舌 tongue、手 hand、脑 brain、心 heart、腿 leg，或脚本自己用的名字；Skills＝这部分教的技能（skills.2da 行号或 LABEL，逗号隔开）；Feat＝可得的一项能力（feat.2da 行号或 LABEL，空＝没有）；NeedClass（classes.2da 行号或 Label）、NeedFeat、NeedRace（racialtypes.2da 行号或 Label）逗号隔开，尸体符合其中一个才给能力，空＝不限 |
| `fork_energyheal` | Feat Type Mult [Uses CureSlow] | 能量治疗（需求 380 E63）：有 Feat 的生物受到 Type（DAMAGE_TYPE_* 号，多种能量用总和）的伤害时，过了免疫、抗力之后的伤害不扣血，改治疗 伤害×Mult（Mult 空＝1，小数舍去）。武器命中不算；经典规则无效。能量牆本身是法术资料（vfx_persistent 的区域效果加脚本），这里只管被该能量打到时治疗；选填 CureSlow＝1：这一列治疗的同时解除身上所有缓慢效果（需求 469，铁龙魔像的火焰）|
| `fork_spellrange` | Spell Base PerLevel Div Class（选填 Feat） | 法术自己的射程（尺）：Base＋PerLevel×（等级÷Div）；Class 空＝施法者等级（只在 PnP、子规则「法术射程」开着时读）。Feat（选填）：该列只给有这专长的施法者用，且盖过同法术没填 Feat 的列（专长加射程，例：远程法术专长），可同一法术写多列 |
| `fork_healspells` | Spell | 另外算作治疗法术的法术号（落地时清掉 OW_HEALABLE 效果）；原有的 Cure_*、Heal、Mass_Heal 不必列 |
| `fork_spellcomp` | Spell Gold XP（可加 Per PerGold PerXP MinXP Focus M DF） | 法术的昂贵材料成分（金额，法器不算）与经验成分；打造卷轴、药水、魔杖的价格要加上（C# `SpellTable.ComponentGold`、`ComponentXp`）。没列的法术＝0。后加的栏（需求 331）：Per＝1 每个目标生命骰、2 每个 OW_COMP_UNITS 单位，加 PerGold 金币、PerXP 经验，MinXP 经验下限；Focus＝要持有的法器（物品 tag 或蓝图名，不消耗）；M＝1 有未标价材料或法器（施法材料包）；DF＝1 另需神术法器、2＝M/DF（见“施法前检查”）。旧表没这些栏＝都 0 |
| `fork_focus` | Label Name Desc Tag Cost Weight Kind（可加 Only） | 引擎自造的法器物品（不用 .uti；G10）：Kind＝FOCUS 是 fork_spellcomp 的 Focus 栏用 Label 指到的器材（Tag 是物品 tag、Cost 金币、Name／Desc 直接写简中）。没有这一行的 Focus 栏照旧当物品 tag 或蓝图名。Focus 栏写“A|B”＝二选一，持有任一件即可；Only 栏（ARCANE／DIVINE）限定该行只给奥术或神术施法者用（占卜术：奥术用银镜、神术用圣水盆）。C# `ForkFocus.Labels`、`Allowed`；`HasFocus(w, c, 法术, 职业)` 按职业筛选。C# `ForkFocus.Find`、`TagOf`、`Make`、`Buy`。classes.2da 可加栏 `ForkFocus`（HOLY／UNHOLY／NATURE）指定一个职业用哪种神术法器 |
| `fork_bazaar` | ResRef Shelf Price Source Rules MinLevel（选填 Switch） | 奇珍集市（需求 435，两套规则都有）：一家永远开着的店（tag ow_bazaar，不在任何区域里），货照这张表，无限库存。ResRef＝物品蓝图，或引擎生成器：@focus（fork_focus 每一行）、@focus:标签（只一行）、@rod（fork_rod 的每一行各一件成品权杖，按该行的名称、基础物品、属性与施法者等级生成；Price 写了就用它，****＝用 fork_rod 的 Price，需求 521）、@rod:Key（只那一行）、@pouch（材料包）、@holysymbol（圣徽）、@unholy（邪徽）、@nature（冬青与槲寄生），不用另做 .uti；Shelf＝货架代码（SYSTEM 新系统用品、WEAPON、ARMOR、MATERIAL、COMPONENT、SCROLL、EPIC、MISC，空＝MISC）；Price＝一件的金币价（****＝照物品价值）；Source＝哪个系统或哪条线（简中短字）；Rules＝****（都上架）、PNP 或 CLASSIC（只在那一套规则下上架）；MinLevel＝买家角色等级到了才看得见（****＝不限）。PRC8 的 prc_magiccraft（MATERIAL）、prc_scrolls（SCROLL）、prc_epicspells（EPIC，只给 21 级以上的施法者看）的货自动并进来，Source 写 PRC。客户端请求 bazaar 开店并结束玩家正在开的对话；store-open 多送 bazaar: true，每件多送 shelf、source；rules-info 在有这张表时多送 bazaar: true；买卖照用 store-buy、store-sell、store-close。需求 443 选填 Switch＝模组整数的名字（`****` 或没有这列＝一直上架）：只在这个模组整数不是 0 时玩家才看得见、买得到（PRC8 旧材料成分 mc_* 用 PRC_MATERIAL_COMPONENTS）；材料规则见 OW_MATMODE：原书要背包里有材料物品、不扣钱，旧版交 PRC8，简化才扣钱包（经验成分都照扣） |
| `fork_spellorigin` | First Last Origin | 需求 501：法术来源的人工指定，模块自己有这张表时先看它（行数 0 不看）：列号在 First 到 Last 之间的法术，来源是 Origin（`nwn`、`prc8` 或 `ow`），第一个对上的行算。没有这张表时按资料判断：基础游戏的 spells.2da 有这列＝`nwn`；模块有两层以上的 spells.2da 时，最低一层（PRC8 自己的）有＝`prc8`，没有＝`ow`；只有一层时 19500 列以上＝`ow`，其余＝`prc8`。「有」＝Label 不是 ****。 |
| `fork_bazaar_switch` | Name Label Default | 奇珍集市里玩家自己勾的上架开关（需求 482）：Name＝模组整数名（`fork_bazaar` 的 Switch 栏用的那个），Label＝简体文字或 strref，Default＝0／1（还没设过时的值）。只有这张表列的整数能被玩家改。模组没有这张表时内置一行 OW_BAZAAR_TECH「出售现代与未来科技武器」Default 0。值存成模组整数（存档带着）；表里列的开关，`fork_bazaar` 的 Switch 看「设过的值，否则 Default」。请求 `bazaar-switch` {name, on}：一个人玩是玩家本人，多人只有主持人或 DM，其他人、表外的名字都被拒；之后重发 store-open。bazaar 的 store-open 多送 `switches`：[{name, label, on, canSet}]（canSet＝这个玩家能不能改）。客户端在集市上方画勾选框。 |
| `fork_ai_tools` | Name Label Description Params Level Script | 需求 494：给 AI 城主加工具，不写 C#。一行一个工具：Name（snake_case，不能跟别的工具重名）、Label（主机面板上的名字）、Description（英文，给模型看）、Params（参数，JSON 列表 `[{name,type,description,required,min,max,choices}]`，type 是 string／integer／number／boolean／strings／object；2DA 格子里不能有双引号，请用单引号写，文字里不要有撇号）、Level（1–4，实际不低于 3）、Script（模块脚本，最多 16 字）。AI 呼叫时引擎以出手的玩家（没有就模块）为 OBJECT_SELF 跑这支脚本，参数放在它身上的局部变量，结果与拒绝用两个局部字串回报，跑完都清掉。没有这张表就没有这些工具；表后来才进来也会自动读到。读取与检查见 `Capabilities/ModuleToolsCard.cs`。 |
| `fork_template` | Label Name Desc LA Kind Races Types Excludes Str Dex Con Int Wis Cha NatAC DR DRBypass Resist Immune SR SRPerHD Feats Type PrcRow（选填 SRMax Spread SpreadHit SpreadDC SpreadDelay RacialClass RacialHD Forms FormDR Control Vfx Regen TurnRes Climb Align ForceAlign SetAbility SkillMod NoSkills NatACBySize HitDie HDDrop HDMult FeatsReplace SingleAction SpeedAdd Rend RendStr Madness RemoveDC RegenPerHD RegenMax） | 引擎模板（需求 332，PnP 且替换系统 `TEMPLATES` 选新版；经典规则或选 PRC8 版照 PRC8 的 templates.2da）。Label＝脚本里的名字；Name、Desc＝strref 或直接文字；LA＝等级调整；Kind 1 先天（建角可选）、2 后天、3 事件给。谁能套：Races（`racialtypes` 行，`;`）、Types（生物类型名，`CreatureRules.TypeNames`，`;`）、Excludes（互斥的 Label，`;`），空＝都行；同一个不能套两次。给什么（超自然效果，标签 `OW_TEMPLATE_`＋Label）：Str～Cha 属性调整（可负）、NatAC 天生护甲、DR＋DRBypass（伤害减免与穿透条件，写法同 `OpenWinter.ReductionBypass`：magic、silver+good、-）、Resist（`fire:10;cold:10`，伤害类型名＝DAMAGE_TYPE_ 后半）、Immune（`disease;poison;sleep`，IMMUNITY_TYPE_ 后半；写伤害类型名＝对那种能量 100% 免疫，`fire`）、SR＋SRPerHD（法术抗力＝SR＋SRPerHD×生命骰，SRMax＝上限，升级会跟着更新）；DR、SR、Resist 的数值可依生命骰分段：`值@起始生命骰` 逗号隔开，取已达到的最后一段（`5@4,10@12`：4 骰以下没有、4 起 5、12 起 10；全角＠也认）；Feats（`feat.2da` 行，`;`：特殊能力；天生武器用 `fork_natural` 的 Feat 列接）；Type（`racialtypes` 行：生物改算这一类，写 `OW_CREATURE_TYPE`）；Vfx（`;`：身上一直带着的视觉效果，`visualeffects.2da` 行号，或按头型自动挑的 VFX_ 常数中段，`EYES_RED_FLAME`＝照外观 0–6 与性别挑 `VFX_EYES_RED_FLAME_ELF_FEMALE` 等，半精灵用人类的，找不到就去掉性别、再找不到用中段本身；先找 nwscript 的 VFX_ 常数，没有就找 `visualeffects.2da` 里 Label 等于这个名字的行（包自己的行，例：`ZH_FANGS`＝Label `VFX_ZH_FANGS_ELF_FEMALE` 等）；吸血鬼红眼用这个，獠牙要自己做的特效行）；PrcRow（PRC8 `templates.2da` 的行：旧存档角色身上 PRC 的这个模板搬成这一行，见 `OW_TEMPLATE_PRC_MOVED`）。C# `ForkTemplates`。传染（需求 358，PnP）：带这个模板的生物用 SpreadHit 那种打击打中并造成伤害，目标做强韧豁免，失败就套上 Spread（另一个模板的 Label，如狼人咬人的 LycanAcqWolf）。SpreadHit：natural（缺省，任何天生武器）、bite（穿刺天生武器）、claw（劈砍天生武器）、any（任何近战）、或天生武器物品字符串 OW_NATURAL_KIND 带的字（如 drain）；SpreadDC：难度，「15」或「15+dmg」（加上这一击的伤害，缺省 15）；SpreadDelay：游戏小时，0 或空＝立刻，否则过了这么久才发作（生物字符串 OW_TEMPLATE_PENDING 记着，随存档）。目标本来就能不能拿（种族、互斥、已有）照 CanTake，不行就不传。传下去也发 OW_ON_TEMPLATE 事件。形态（需求 363，PnP）：Forms＝这个模板的生物能进的 fork_form 形态 Label（";" 隔开，几个模板就合起来；没有任何模板写 Forms 就不限）、FormDR＝盖过形态自己 DR 的伤害减免（如 10/silver，先天后天不同）、Control＝盖过形态 Control 的变身难度（0＝免检定）；形态不在 Forms 里 ShiftForm 回 −3。种族生命骰（需求 363，PnP）：RacialClass（classes.2da 行号，如 12 Animal）＋RacialHD（级数）＝套上时给生物加这几级该职业（生命值、攻击、豁免、技能点、专长照职业表，选择自动），玩家也一样；这几级在升级纪录（LvlStatList）里标 OwTemplate＝模板 Label，不算玩家选的：玩家升级要的经验值照总等级（含这几级）算，经验值掉了不会先扣这几级，合法角色检查不拿职业进入规则卡它；拿掉模板时连同每级给的生命值、技能点、专长一起退。升到最高等级为止。等级调整 LA 另算（PRC 的 ECL＝总等级＋LA）。快速医疗（需求 390，PnP）：Regen＝每轮（6 秒）回复的生命点数，整数，`****` 不加；套上时加一个标签 `OW_TEMPLATE_`＋Label 的 REGENERATE 效果，拿掉模板时一起收回；不挡火焰／强酸伤害与陽光、流水、木桩（先略）。驱散抗力（需求 391，PnP）：TurnRes＝整数，驱散亡灵抗力加值（负数＝减），套上加标签 `OW_TEMPLATE_`＋Label 的 `EFFECT_TYPE_TURN_RESISTANCE_INCREASE`（负数用 DECREASE）效果，拿掉一起收回，`GetTurnResistanceHD` 读得到。蛛行（需求 392，PnP）：Climb＝非 0 时套上把生物整数 `OW_CLIMB` 设成这个数（生物本来就有的不动），拿掉模板时只在是模板给的才清掉。阵营先决（需求 393，PnP）：Align＝允许的善恶轴 `Good`／`Neutral`／`Evil`（`;` 分隔，善恶值 ≥70 Good、≤30 Evil、其余 Neutral，同引擎的 `CreatureRules.GoodEvil`），`****`＝不限；生物的善恶轴不在里面，`CanTake`／`Apply` 回 −7（`WrongAlignment`），建角（`CharacterFactory`）也拒绝并给讯息。ForceAlign＝`Good`／`Evil`：套上后把善恶值设成 100／0（法混轴不动），拿掉模板时还原套上前的值（只在善恶值还是被模板设的那个值、也没有别的模板在固定时才还原）。建角资料 `ChargenData` 的 templates 每项多送 `align`（数组）与 `forceAlign`（字串）。经典规则下 templates 改送 PRC8 `templates.2da` 的列表（需求 400，PRC 对话 AddTemplates 同款：MaintainScript 非 `****` 的行），每项 `label`＝行号字串（NewCharacter.Templates 存它）、`prcLabel`、`row`（整数）、`prc`＝true、`name`、`description`、`la`（整数，`****`＝0）、`kind`（Type 栏，1 先天只在 1 级可取、2 后天），races／types／excludes／align 空数组、forceAlign 空串 。需求 533a（不死、后天模板用，只 PnP）：SetAbility（`Con:none;Int:none;Wis:10;Cha:1`：没有这个属性＝按 10、调整值 0，或固定成这个值，效果还能往上加）、SkillMod（`Hide:8;Search:-2`，技能行号或 Label，成模板的超自然效果）、NoSkills 1（技能等级都按 0 算）、NatACBySize（`1=0;2=1;3=2;4=2;5=3;6=6;7=10`，体型号 1 超小以下到 7 超巨型，取不超过它的最大那项，加在 NatAC 上，体型变了跟着变）、HitDie（12：之后每个生命骰都是这个骰，玩家也算：升级计划与合法角色检查都读它；非玩家生物当场重算：HDDrop 1 拿掉玩家职业的生命骰（至少留 1 个，怪物职业的留着）、HDMult 把剩下的乘几倍（僵尸 2），生命值按 d12 的期望值重算，原来的记着、拿掉模板时还原；基础攻击与豁免仍是各职业自己的，原书的（生命骰一半、1/3、1/3、1/2+2）要靠 RacialClass 指到一个怪物职业）、FeatsReplace 1（只剩 Feats 给的专长，其余拿走记着，拿掉模板时还回去）、SingleAction 1（僵尸：每轮只有一次攻击，回合制下一轮一个移动或一个标准动作，冲锋照旧）|
| `fork_metafast` | Feat Uses | 超魔专家（PHB2，需求 733）：持有 Feat 者每日 Uses 次（数量写法同 fork_spelllike 的 Uses）自发施法加超魔不延长施法时间；休息归零 |
| `fork_taint` | 选填：Kind（C／D）、Row、Stage、Grants，替换某个污化症状的数值（需求 731） |
| `fork_rebirth` | Template Days DC Anchor Home | 一个模板的携带者死后怎么复活（需求 533c，只 PnP，`Rules/ForkRebirth.cs`）：Template＝fork_template 的 Label；Days 天数骰子（空＝1d10）；DC 等级检定（1d20＋生命骰，空或 0＝不检定）；Anchor 命匣（掌握它生命的物件）的标签，`{tag}` 换成生物自己的标签（如 `{tag}_phylactery`），空＝不靠物件（幽魂：MM p.147，2d4 天、DC 16）；Home 复活地点的标签，空＝尸体处。生物自己的 OW_REBIRTH_* 变量比这一行优先。只管非玩家生物。巫妖：Days 1d10、Anchor `{tag}_phylactery`；幽魂：Days 2d4、DC 16 |
| `fork_books` | Book NameStrRef Default | 需求 547：书的清单。Book 书代码（PHB、SPC……），NameStrRef 名字（strref 或文字），Default 1 默认开、0 默认关。P 填 |
| `fork_templateclass` | Class Template Levels Stage Empty GateLocal GateFrom（选填 Variants） | 需求 549：模板职业（《Savage Progressions》）。Class＝classes.2da 行；Template＝最后一级套的完整模板 Label（可空）；Levels＝最后一级；Stage＝阶段列标签前缀（第 N 级套 `Stage`＋N，如 `LichCls1`，写在 fork_template，Kind 4）；Empty＝1（默认）这职业的级不给生命骰、技能点、专长；GateLocal＋GateFrom＝生物整数必须不小于已有级数才能拿下一级（从第 GateFrom 级起管）。A 填 |。Variants＝可选种类（`;`，如半龙十色 `Black;Blue;…`）：第 N 级套 Stage＋种类＋N，末级套 Template＋种类
| `fork_specialitem` | Label Name Price CL Spells Maker Feat Days Blueprint Locals | 特定奇物配方（冰心、蔚蓝印记、法纹等，K2 线）：按名字做一件固定价格、固定施法者等级和法术的奇物。Spells 是 spells.2da 的 Label，每个写成 `label:次数`（0＝随意，n＝每日 n 次，`label:-` 只要求会、不放进物品）；Maker 写 `race:X`、`class:X`（任一即可，留空不限）；Feat 填 feat.2da 的 LABEL（空＝制作奇物）；Days 空＝每 1000 gp 一天；Blueprint 是 .uti 的 resref（空＝魔棒壳）；Locals 是 `名:整数` 对。做出的物品带整数 `OW_SPECIAL`＝Label。 |
| `fork_deed` | Deed Event Param Count Party Area Text | 需求 551：职业先决要的事迹（先决种类 DEED，ReqParam1＝Deed 标签）。Event＝Script／KillType／KillCR／FightType／SaveFail／HoardValue；Param 见 ApiLevel 281 一行；Count 次数（默认 1）；Party 同队上限（0＝只算本人）；Area 默认 1；Text 职业画面上的说明（可空）。A4 填 |
| `fork_pseudodomain` | Class Slots Domains Pick | 需求 552：自发施法者的拟似领域。Class＝classes.2da 行（不准备法术的施法职业）；Slots＝每个能施放的法术环每天多几个领域位（默认 1）；Domains＝这职业人人有的领域（domains.2da 行，`;` 隔开，可空；玩家选的另存生物字符串 OW_PSDOM_<职业行号>）；Pick＝选填，玩家在法术书里最多自己选几个领域（默认 2，0＝不给选）。A7 填 |
| `fork_runecircle` | Label Name Radius Races Maker HP Appearance Attack ACDeflect SaveAll SkillMod Immune | 需求 534：符文环。Label 代号；Name 显示名；Radius 半径（尺）；Races 谁得到效果（racialtypes 行号或 Label，`;` 隔开，空＝人人）；Maker 谁能刻（同写法，空＝任何人）；HP 石头的生命值（默认 60）；Appearance placeables.2da 行（默认 157，无形）；Attack 攻击士气加值；ACDeflect AC 偏斜加值；SaveAll 全豁免抗力加值；SkillMod `技能:加值;…`；Immune IMMUNITY_TYPE 名，`;` 隔开。K2 填 |
| `fork_elemcaster` | Class Elements Opposed | 需求 554：偏爱元素施法职业（修验者）。Class＝classes.2da 行；Elements＝可偏爱的元素（`;` 隔开，air earth fire water，空＝全部）；Opposed＝偏爱:被禁（`air:earth;earth:air;fire:water;water:fire`）。A7 填 |
| `fork_elempref` | Class Level P0 … P9 | 需求 554：每个职业等级、每个法术环，已知法术里（教团法术之外）至少几个属于偏爱元素（书里 o+a+b 的 a）。A7 填 |
| `fork_sect` | Class Label Name Elements S0 … S9 | 需求 554：教团。Label＝识别字；Name＝显示名；Elements＝这个教团让人偏爱的元素（空＝职业的）；S0–S9＝教团每环固定法术（spells.2da 行，-1＝没有）。A7 填 |
| `fork_spellelem` | Spell Element | 需求 554：法术的元素（spells.2da 行；air earth fire water，其它或没列＝无元素，不受限）。A7 填 |
| `fork_disease` | Id Name Dc DcSub Incu Interval Cures Type_1 Dam_1 Dice_1 Type_2 Dam_2 Dice_2 Type_3 Dam_3 Dice_3 Script ScriptIncu Zero | 需求 557：疾病。Id＝疾病编号（建议 1000 起，不与 disease.2da 行相撞）；Dc＝第一次豁免难度（0＝用效果带的，没带用 10）；DcSub＝每日豁免难度（空＝Dc）；Incu＝潜伏小时；Interval＝两次豁免相隔小时（默认 24）；Cures＝连续成功几次痊癒（默认 2，0＝豁免治不好）；Type_n＝能力（0–5，同 disease.2da）、Dam_n 个 Dice_n 面骰＝每次豁免失败扣多少；Script＝每次失败跑；ScriptIncu＝潜伏期结束那次失败跑；Zero＝能力降到最低（3）时疾病结束并跑的脚本（转化）。K3 填。需求 767：`Dc` 也可写按来源算的式子（`10+HD/2+Cha`；项目：数字、HD、HD/2、Str…Cha 调整值），得病时算一次、之后每日豁免同值，来源不在时按 10；`Incu` 也可写 `1d3d`（天）、`2d6h`（小时）、`1m`（分钟） |
| `fork_relic` | Relic Name Deity BaseItem Blueprint BaseProps Price MakeSpells MakeFeat Lore Source MaxCount | 需求 568：圣物清单（K2 的资料线写）；引擎只读 Relic（代号）与 Deity（神祇，没有物品本地 OW_RELIC_DEITY 时用）|
| `fork_relicpower` | Relic Tier SlotLevel MinHD Props Effect Text | 需求 568：圣物能力每层一行；引擎读 Relic、Tier、SlotLevel（要牺牲的神术环数）、MinHD（真实信者要的角色等级，空＝2×环数−1）|
| `fork_deity` | Deity Align Pantheon Name Weapon | 需求 569：神祇与阵营。`Weapon`（需求 670，选填）＝偏好武器的 baseitems 行，多把用 `|`。Deity＝角色身上的神祇名（别名 `\|`，不分大小写，同 fork_deitydomain）；Align＝LG LN LE NG N NE CG CN CE；Pantheon＝神系（Core、Faerun…）；Name＝显示名（简体）。一次补全 PHB 与 FRCS 全部神祇，资料线写、A 併 |
| `fork_spellbook` | Kind Row Book Page | 需求 547：法术或领域印在哪本书（P 填）。Kind＝spell／domain，Row＝spells.2da／domains.2da 的行号，Book＝fork_books 的代码，Page 页数。一个法术可有几行（几本书都印）；表里没有的法术／领域永远开，有一本开着的书印它也开 |
| `fork_template` | Label Name Desc LA Kind Races Types Excludes Str Dex Con Int Wis Cha NatAC DR DRBypass Resist Immune SR SRPerHD Feats Type PrcRow（选填 SRMax Spread SpreadHit SpreadDC SpreadDelay RacialClass RacialHD Forms FormDR Control Vfx Regen TurnRes Climb Align ForceAlign） | 引擎模板（需求 332，PnP 且替换系统 `TEMPLATES` 选新版；经典规则或选 PRC8 版照 PRC8 的 templates.2da）。Label＝脚本里的名字；Name、Desc＝strref 或直接文字；LA＝等级调整；Kind 1 先天（建角可选）、2 后天、3 事件给。谁能套：Races（`racialtypes` 行，`;`）、Types（生物类型名，`CreatureRules.TypeNames`，`;`）、Excludes（互斥的 Label，`;`），空＝都行；同一个不能套两次。给什么（超自然效果，标签 `OW_TEMPLATE_`＋Label）：Str～Cha 属性调整（可负）、NatAC 天生护甲、DR＋DRBypass（伤害减免与穿透条件，写法同 `OpenWinter.ReductionBypass`：magic、silver+good、-）、Resist（`fire:10;cold:10`，伤害类型名＝DAMAGE_TYPE_ 后半）、Immune（`disease;poison;sleep`，IMMUNITY_TYPE_ 后半；写伤害类型名＝对那种能量 100% 免疫，`fire`）、SR＋SRPerHD（法术抗力＝SR＋SRPerHD×生命骰，SRMax＝上限，升级会跟着更新）；DR、SR、Resist 的数值可依生命骰分段：`值@起始生命骰` 逗号隔开，取已达到的最后一段（`5@4,10@12`：4 骰以下没有、4 起 5、12 起 10；全角＠也认）；Feats（`feat.2da` 行，`;`：特殊能力；天生武器用 `fork_natural` 的 Feat 列接）；Type（`racialtypes` 行：生物改算这一类，写 `OW_CREATURE_TYPE`）；Vfx（`;`：身上一直带着的视觉效果，`visualeffects.2da` 行号，或按头型自动挑的 VFX_ 常数中段，`EYES_RED_FLAME`＝照外观 0–6 与性别挑 `VFX_EYES_RED_FLAME_ELF_FEMALE` 等，半精灵用人类的，找不到就去掉性别、再找不到用中段本身；先找 nwscript 的 VFX_ 常数，没有就找 `visualeffects.2da` 里 Label 等于这个名字的行（包自己的行，例：`ZH_FANGS`＝Label `VFX_ZH_FANGS_ELF_FEMALE` 等）；吸血鬼红眼用这个，獠牙要自己做的特效行）；PrcRow（PRC8 `templates.2da` 的行：旧存档角色身上 PRC 的这个模板搬成这一行，见 `OW_TEMPLATE_PRC_MOVED`）。C# `ForkTemplates`。传染（需求 358，PnP）：带这个模板的生物用 SpreadHit 那种打击打中并造成伤害，目标做强韧豁免，失败就套上 Spread（另一个模板的 Label，如狼人咬人的 LycanAcqWolf）。SpreadHit：natural（缺省，任何天生武器）、bite（穿刺天生武器）、claw（劈砍天生武器）、any（任何近战）、或天生武器物品字符串 OW_NATURAL_KIND 带的字（如 drain）；SpreadDC：难度，「15」或「15+dmg」（加上这一击的伤害，缺省 15）；SpreadDelay：游戏小时，0 或空＝立刻，否则过了这么久才发作（生物字符串 OW_TEMPLATE_PENDING 记着，随存档）。目标本来就能不能拿（种族、互斥、已有）照 CanTake，不行就不传。传下去也发 OW_ON_TEMPLATE 事件。形态（需求 363，PnP）：Forms＝这个模板的生物能进的 fork_form 形态 Label（";" 隔开，几个模板就合起来；没有任何模板写 Forms 就不限）、FormDR＝盖过形态自己 DR 的伤害减免（如 10/silver，先天后天不同）、Control＝盖过形态 Control 的变身难度（0＝免检定）；形态不在 Forms 里 ShiftForm 回 −3。种族生命骰（需求 363，PnP）：RacialClass（classes.2da 行号，如 12 Animal）＋RacialHD（级数）＝套上时给生物加这几级该职业（生命值、攻击、豁免、技能点、专长照职业表，选择自动），玩家也一样；这几级在升级纪录（LvlStatList）里标 OwTemplate＝模板 Label，不算玩家选的：玩家升级要的经验值照总等级（含这几级）算，经验值掉了不会先扣这几级，合法角色检查不拿职业进入规则卡它；拿掉模板时连同每级给的生命值、技能点、专长一起退。升到最高等级为止。等级调整 LA 另算（PRC 的 ECL＝总等级＋LA）。快速医疗（需求 390，PnP）：Regen＝每轮（6 秒）回复的生命点数，整数，`****` 不加；套上时加一个标签 `OW_TEMPLATE_`＋Label 的 REGENERATE 效果，拿掉模板时一起收回；不挡火焰／强酸伤害与陽光、流水、木桩（先略）。驱散抗力（需求 391，PnP）：TurnRes＝整数，驱散亡灵抗力加值（负数＝减），套上加标签 `OW_TEMPLATE_`＋Label 的 `EFFECT_TYPE_TURN_RESISTANCE_INCREASE`（负数用 DECREASE）效果，拿掉一起收回，`GetTurnResistanceHD` 读得到。蛛行（需求 392，PnP）：Climb＝非 0 时套上把生物整数 `OW_CLIMB` 设成这个数（生物本来就有的不动），拿掉模板时只在是模板给的才清掉。阵营先决（需求 393，PnP）：Align＝允许的善恶轴 `Good`／`Neutral`／`Evil`（`;` 分隔，善恶值 ≥70 Good、≤30 Evil、其余 Neutral，同引擎的 `CreatureRules.GoodEvil`），`****`＝不限；生物的善恶轴不在里面，`CanTake`／`Apply` 回 −7（`WrongAlignment`），建角（`CharacterFactory`）也拒绝并给讯息。ForceAlign＝`Good`／`Evil`：套上后把善恶值设成 100／0（法混轴不动），拿掉模板时还原套上前的值（只在善恶值还是被模板设的那个值、也没有别的模板在固定时才还原）。建角资料 `ChargenData` 的 templates 每项多送 `align`（数组）与 `forceAlign`（字串）。经典规则下 templates 改送 PRC8 `templates.2da` 的列表（需求 400，PRC 对话 AddTemplates 同款：MaintainScript 非 `****` 的行），每项 `label`＝行号字串（NewCharacter.Templates 存它）、`prcLabel`、`row`（整数）、`prc`＝true、`name`、`description`、`la`（整数，`****`＝0）、`kind`（Type 栏，1 先天只在 1 级可取、2 后天），races／types／excludes／align 空数组、forceAlign 空串 |
| `fork_template` | Label Name Desc LA Kind Races Types Excludes Str Dex Con Int Wis Cha NatAC DR DRBypass Resist Immune SR SRPerHD Feats Type PrcRow（选填 Incorporeal SRMax Spread SpreadHit SpreadDC SpreadDelay RacialClass RacialHD Forms FormDR Control Vfx Regen TurnRes Climb Align ForceAlign SetAbility SkillMod NoSkills NatACBySize HitDie HDDrop HDMult FeatsReplace SingleAction SpeedAdd Rend RendStr Madness RemoveDC RegenPerHD RegenMax） | 引擎模板（需求 332，PnP 且替换系统 `TEMPLATES` 选新版；经典规则或选 PRC8 版照 PRC8 的 templates.2da）。Label＝脚本里的名字；Name、Desc＝strref 或直接文字；LA＝等级调整；Kind 1 先天（建角可选）、2 后天、3 事件给。谁能套：Races（`racialtypes` 行，`;`）、Types（生物类型名，`CreatureRules.TypeNames`，`;`）、Excludes（互斥的 Label，`;`），空＝都行；同一个不能套两次。给什么（超自然效果，标签 `OW_TEMPLATE_`＋Label）：Str～Cha 属性调整（可负）、NatAC 天生护甲、DR＋DRBypass（伤害减免与穿透条件，写法同 `OpenWinter.ReductionBypass`：magic、silver+good、-）、Resist（`fire:10;cold:10`，伤害类型名＝DAMAGE_TYPE_ 后半）、Immune（`disease;poison;sleep`，IMMUNITY_TYPE_ 后半；写伤害类型名＝对那种能量 100% 免疫，`fire`）、SR＋SRPerHD（法术抗力＝SR＋SRPerHD×生命骰，SRMax＝上限，升级会跟着更新）；DR、SR、Resist 的数值可依生命骰分段：`值@起始生命骰` 逗号隔开，取已达到的最后一段（`5@4,10@12`：4 骰以下没有、4 起 5、12 起 10；全角＠也认）；Feats（`feat.2da` 行，`;`：特殊能力；天生武器用 `fork_natural` 的 Feat 列接）；Type（`racialtypes` 行：生物改算这一类，写 `OW_CREATURE_TYPE`）；Vfx（`;`：身上一直带着的视觉效果，`visualeffects.2da` 行号，或按头型自动挑的 VFX_ 常数中段，`EYES_RED_FLAME`＝照外观 0–6 与性别挑 `VFX_EYES_RED_FLAME_ELF_FEMALE` 等，半精灵用人类的，找不到就去掉性别、再找不到用中段本身；先找 nwscript 的 VFX_ 常数，没有就找 `visualeffects.2da` 里 Label 等于这个名字的行（包自己的行，例：`ZH_FANGS`＝Label `VFX_ZH_FANGS_ELF_FEMALE` 等）；吸血鬼红眼用这个，獠牙要自己做的特效行）；PrcRow（PRC8 `templates.2da` 的行：旧存档角色身上 PRC 的这个模板搬成这一行，见 `OW_TEMPLATE_PRC_MOVED`）。C# `ForkTemplates`。传染（需求 358，PnP）：带这个模板的生物用 SpreadHit 那种打击打中并造成伤害，目标做强韧豁免，失败就套上 Spread（另一个模板的 Label，如狼人咬人的 LycanAcqWolf）。SpreadHit：natural（缺省，任何天生武器）、bite（穿刺天生武器）、claw（劈砍天生武器）、any（任何近战）、或天生武器物品字符串 OW_NATURAL_KIND 带的字（如 drain）；SpreadDC：难度，「15」或「15+dmg」（加上这一击的伤害，缺省 15）；SpreadDelay：游戏小时，0 或空＝立刻，否则过了这么久才发作（生物字符串 OW_TEMPLATE_PENDING 记着，随存档）。目标本来就能不能拿（种族、互斥、已有）照 CanTake，不行就不传。传下去也发 OW_ON_TEMPLATE 事件。形态（需求 363，PnP）：Forms＝这个模板的生物能进的 fork_form 形态 Label（";" 隔开，几个模板就合起来；没有任何模板写 Forms 就不限）、FormDR＝盖过形态自己 DR 的伤害减免（如 10/silver，先天后天不同）、Control＝盖过形态 Control 的变身难度（0＝免检定）；形态不在 Forms 里 ShiftForm 回 −3。种族生命骰（需求 363，PnP）：RacialClass（classes.2da 行号，如 12 Animal）＋RacialHD（级数）＝套上时给生物加这几级该职业（生命值、攻击、豁免、技能点、专长照职业表，选择自动），玩家也一样；这几级在升级纪录（LvlStatList）里标 OwTemplate＝模板 Label，不算玩家选的：玩家升级要的经验值照总等级（含这几级）算，经验值掉了不会先扣这几级，合法角色检查不拿职业进入规则卡它；拿掉模板时连同每级给的生命值、技能点、专长一起退。升到最高等级为止。等级调整 LA 另算（PRC 的 ECL＝总等级＋LA）。快速医疗（需求 390，PnP）：Regen＝每轮（6 秒）回复的生命点数，整数，`****` 不加；套上时加一个标签 `OW_TEMPLATE_`＋Label 的 REGENERATE 效果，拿掉模板时一起收回；不挡火焰／强酸伤害与陽光、流水、木桩（先略）。驱散抗力（需求 391，PnP）：TurnRes＝整数，驱散亡灵抗力加值（负数＝减），套上加标签 `OW_TEMPLATE_`＋Label 的 `EFFECT_TYPE_TURN_RESISTANCE_INCREASE`（负数用 DECREASE）效果，拿掉一起收回，`GetTurnResistanceHD` 读得到。蛛行（需求 392，PnP）：Climb＝非 0 时套上把生物整数 `OW_CLIMB` 设成这个数（生物本来就有的不动），拿掉模板时只在是模板给的才清掉。阵营先决（需求 393，PnP）：Align＝允许的善恶轴 `Good`／`Neutral`／`Evil`（`;` 分隔，善恶值 ≥70 Good、≤30 Evil、其余 Neutral，同引擎的 `CreatureRules.GoodEvil`），`****`＝不限；生物的善恶轴不在里面，`CanTake`／`Apply` 回 −7（`WrongAlignment`），建角（`CharacterFactory`）也拒绝并给讯息。ForceAlign＝`Good`／`Evil`：套上后把善恶值设成 100／0（法混轴不动），拿掉模板时还原套上前的值（只在善恶值还是被模板设的那个值、也没有别的模板在固定时才还原）。建角资料 `ChargenData` 的 templates 每项多送 `align`（数组）与 `forceAlign`（字串）。经典规则下 templates 改送 PRC8 `templates.2da` 的列表（需求 400，PRC 对话 AddTemplates 同款：MaintainScript 非 `****` 的行），每项 `label`＝行号字串（NewCharacter.Templates 存它）、`prcLabel`、`row`（整数）、`prc`＝true、`name`、`description`、`la`（整数，`****`＝0）、`kind`（Type 栏，1 先天只在 1 级可取、2 后天），races／types／excludes／align 空数组、forceAlign 空串 。需求 533a（不死、后天模板用，只 PnP）：SetAbility（`Con:none;Int:none;Wis:10;Cha:1`：没有这个属性＝按 10、调整值 0，或固定成这个值，效果还能往上加）、SkillMod（`Hide:8;Search:-2`，技能行号或 Label，成模板的超自然效果）、NoSkills 1（技能等级都按 0 算）、NatACBySize（`1=0;2=1;3=2;4=2;5=3;6=6;7=10`，体型号 1 超小以下到 7 超巨型，取不超过它的最大那项，加在 NatAC 上，体型变了跟着变）、HitDie（12：之后每个生命骰都是这个骰，玩家也算：升级计划与合法角色检查都读它；非玩家生物当场重算：HDDrop 1 拿掉玩家职业的生命骰（至少留 1 个，怪物职业的留着）、HDMult 把剩下的乘几倍（僵尸 2），生命值按 d12 的期望值重算，原来的记着、拿掉模板时还原；基础攻击与豁免仍是各职业自己的，原书的（生命骰一半、1/3、1/3、1/2+2）要靠 RacialClass 指到一个怪物职业）、FeatsReplace 1（只剩 Feats 给的专长，其余拿走记着，拿掉模板时还回去）、SingleAction 1（僵尸：每轮只有一次攻击，回合制下一轮一个移动或一个标准动作，冲锋照旧）|
| `fork_tornado` | Pull Radius Speed Appearance（只看第一行，都选填） | 龙卷风漏斗（需求 542，见“随机天气与风”）：Pull＝吸力范围（米，写到漏斗的 `OW_TORNADO_PULL`，没写＝`ForkWindSystem` 的默认 30 米）、Radius＝卷入范围（米，`OW_TORNADO_RADIUS`，默认 4.5 米）、Speed＝前进速度（米／秒，默认 13.4112，约 30 英里／时）、Appearance＝漏斗的 placeables.2da 行（默认 157，隐形物件，要换成龙卷风模型时填，外观由 O 线给）。没有这张表＝全用默认。 |
| `fork_template` | Label Name Desc LA Kind Races Types Excludes Str Dex Con Int Wis Cha NatAC DR DRBypass Resist Immune SR SRPerHD Feats Type PrcRow（选填 SRMax Spread SpreadHit SpreadDC SpreadDelay RacialClass RacialHD Forms FormDR Control Vfx Regen TurnRes Climb Align ForceAlign SetAbility SkillMod NoSkills NatACBySize HitDie HDDrop HDMult FeatsReplace SingleAction SpeedAdd Rend RendStr Madness RemoveDC RegenPerHD RegenMax NatACMin NatACClear DeflectCha FlySpeed FlyManeuver RegenBelow TypeUnless） | 引擎模板（需求 332，PnP 且替换系统 `TEMPLATES` 选新版；经典规则或选 PRC8 版照 PRC8 的 templates.2da）。Label＝脚本里的名字；Name、Desc＝strref 或直接文字；LA＝等级调整；Kind 1 先天（建角可选）、2 后天、3 事件给。谁能套：Races（`racialtypes` 行，`;`）、Types（生物类型名，`CreatureRules.TypeNames`，`;`）、Excludes（互斥的 Label，`;`），空＝都行；同一个不能套两次。给什么（超自然效果，标签 `OW_TEMPLATE_`＋Label）：Str～Cha 属性调整（可负）、NatAC 天生护甲、DR＋DRBypass（伤害减免与穿透条件，写法同 `OpenWinter.ReductionBypass`：magic、silver+good、-）、Resist（`fire:10;cold:10`，伤害类型名＝DAMAGE_TYPE_ 后半）、Immune（`disease;poison;sleep`，IMMUNITY_TYPE_ 后半；写伤害类型名＝对那种能量 100% 免疫，`fire`）、SR＋SRPerHD（法术抗力＝SR＋SRPerHD×生命骰，SRMax＝上限，升级会跟着更新）；DR、SR、Resist 的数值可依生命骰分段：`值@起始生命骰` 逗号隔开，取已达到的最后一段（`5@4,10@12`：4 骰以下没有、4 起 5、12 起 10；全角＠也认）；Feats（`feat.2da` 行，`;`：特殊能力；天生武器用 `fork_natural` 的 Feat 列接）；Type（`racialtypes` 行：生物改算这一类，写 `OW_CREATURE_TYPE`）；Vfx（`;`：身上一直带着的视觉效果，`visualeffects.2da` 行号，或按头型自动挑的 VFX_ 常数中段，`EYES_RED_FLAME`＝照外观 0–6 与性别挑 `VFX_EYES_RED_FLAME_ELF_FEMALE` 等，半精灵用人类的，找不到就去掉性别、再找不到用中段本身；先找 nwscript 的 VFX_ 常数，没有就找 `visualeffects.2da` 里 Label 等于这个名字的行（包自己的行，例：`ZH_FANGS`＝Label `VFX_ZH_FANGS_ELF_FEMALE` 等）；吸血鬼红眼用这个，獠牙要自己做的特效行）；PrcRow（PRC8 `templates.2da` 的行：旧存档角色身上 PRC 的这个模板搬成这一行，见 `OW_TEMPLATE_PRC_MOVED`）。C# `ForkTemplates`。传染（需求 358，PnP）：带这个模板的生物用 SpreadHit 那种打击打中并造成伤害，目标做强韧豁免，失败就套上 Spread（另一个模板的 Label，如狼人咬人的 LycanAcqWolf）。SpreadHit：natural（缺省，任何天生武器）、bite（穿刺天生武器）、claw（劈砍天生武器）、any（任何近战）、或天生武器物品字符串 OW_NATURAL_KIND 带的字（如 drain）；SpreadDC：难度，「15」或「15+dmg」（加上这一击的伤害，缺省 15）；SpreadDelay：游戏小时，0 或空＝立刻，否则过了这么久才发作（生物字符串 OW_TEMPLATE_PENDING 记着，随存档）。目标本来就能不能拿（种族、互斥、已有）照 CanTake，不行就不传。传下去也发 OW_ON_TEMPLATE 事件。形态（需求 363，PnP）：Forms＝这个模板的生物能进的 fork_form 形态 Label（";" 隔开，几个模板就合起来；没有任何模板写 Forms 就不限）、FormDR＝盖过形态自己 DR 的伤害减免（如 10/silver，先天后天不同）、Control＝盖过形态 Control 的变身难度（0＝免检定）；形态不在 Forms 里 ShiftForm 回 −3。种族生命骰（需求 363，PnP）：RacialClass（classes.2da 行号，如 12 Animal）＋RacialHD（级数）＝套上时给生物加这几级该职业（生命值、攻击、豁免、技能点、专长照职业表，选择自动），玩家也一样；这几级在升级纪录（LvlStatList）里标 OwTemplate＝模板 Label，不算玩家选的：玩家升级要的经验值照总等级（含这几级）算，经验值掉了不会先扣这几级，合法角色检查不拿职业进入规则卡它；拿掉模板时连同每级给的生命值、技能点、专长一起退。升到最高等级为止。等级调整 LA 另算（PRC 的 ECL＝总等级＋LA）。快速医疗（需求 390，PnP）：Regen＝每轮（6 秒）回复的生命点数，整数，`****` 不加；套上时加一个标签 `OW_TEMPLATE_`＋Label 的 REGENERATE 效果，拿掉模板时一起收回；不挡火焰／强酸伤害与陽光、流水、木桩（先略）。驱散抗力（需求 391，PnP）：TurnRes＝整数，驱散亡灵抗力加值（负数＝减），套上加标签 `OW_TEMPLATE_`＋Label 的 `EFFECT_TYPE_TURN_RESISTANCE_INCREASE`（负数用 DECREASE）效果，拿掉一起收回，`GetTurnResistanceHD` 读得到。蛛行（需求 392，PnP）：Climb＝非 0 时套上把生物整数 `OW_CLIMB` 设成这个数（生物本来就有的不动），拿掉模板时只在是模板给的才清掉。阵营先决（需求 393，PnP）：Align＝允许的善恶轴 `Good`／`Neutral`／`Evil`（`;` 分隔，善恶值 ≥70 Good、≤30 Evil、其余 Neutral，同引擎的 `CreatureRules.GoodEvil`），`****`＝不限；生物的善恶轴不在里面，`CanTake`／`Apply` 回 −7（`WrongAlignment`），建角（`CharacterFactory`）也拒绝并给讯息。ForceAlign＝`Good`／`Evil`：套上后把善恶值设成 100／0（法混轴不动），拿掉模板时还原套上前的值（只在善恶值还是被模板设的那个值、也没有别的模板在固定时才还原）。建角资料 `ChargenData` 的 templates 每项多送 `align`（数组）与 `forceAlign`（字串）。经典规则下 templates 改送 PRC8 `templates.2da` 的列表（需求 400，PRC 对话 AddTemplates 同款：MaintainScript 非 `****` 的行），每项 `label`＝行号字串（NewCharacter.Templates 存它）、`prcLabel`、`row`（整数）、`prc`＝true、`name`、`description`、`la`（整数，`****`＝0）、`kind`（Type 栏，1 先天只在 1 级可取、2 后天），races／types／excludes／align 空数组、forceAlign 空串 。需求 533a（不死、后天模板用，只 PnP）：SetAbility（`Con:none;Int:none;Wis:10;Cha:1`：没有这个属性＝按 10、调整值 0，或固定成这个值，效果还能往上加）、SkillMod（`Hide:8;Search:-2`，技能行号或 Label，成模板的超自然效果）、NoSkills 1（技能等级都按 0 算）、NatACBySize（`1=0;2=1;3=2;4=2;5=3;6=6;7=10`，体型号 1 超小以下到 7 超巨型，取不超过它的最大那项，加在 NatAC 上，体型变了跟着变）、HitDie（12：之后每个生命骰都是这个骰，玩家也算：升级计划与合法角色检查都读它；非玩家生物当场重算：HDDrop 1 拿掉玩家职业的生命骰（至少留 1 个，怪物职业的留着）、HDMult 把剩下的乘几倍（僵尸 2），生命值按 d12 的期望值重算，原来的记着、拿掉模板时还原；基础攻击与豁免仍是各职业自己的，原书的（生命骰一半、1/3、1/3、1/2+2）要靠 RacialClass 指到一个怪物职业）、FeatsReplace 1（只剩 Feats 给的专长，其余拿走记着，拿掉模板时还回去）、SingleAction 1（僵尸：每轮只有一次攻击，回合制下一轮一个移动或一个标准动作，冲锋照旧）|
| `fork_template` | LAIf HPBonus HPPerHD HPBySize HPPerHDCha Vuln AbilityMin Locals SpeedMul FlySpeedMul SwimSpeed ClimbSpeed BurrowSpeed Amphibious Take10 Master OnMasterDeath CommandLimit | 需求 550、571、590、594 的选填列，写法见 ApiLevel 302、303、306、308（只 PnP） |
| `fork_feat_ability` | Feat Ability Amount | 专长给属性调整（需求 377，只 PnP，`ForkFeatTables.AbilityGrowth`）。生物拥有该专长（读生物专长表，不管次数）就永久加在属性底分上，同存的分数一样；Ability 写 Str Dex Con Int Wis Cha 或 0–5，Amount 可负；多个专长相加。进升级、角色表、先决条件的属性值（狗头人战士的体质＋2） |
| `fork_feat_skill` | Feat Skill Amount（选填 Cond Versus） | 专长给技能加值（需求 378，只 PnP，`ForkFeatTables.SkillBonus`）。拥有该专长（读生物专长表）就在技能总值上加 Amount（无类型加值，各专长相加）；Skill＝`skills.2da` 行号或 Label（Search、Disable_Trap 等）。进 `SkillRank`，所以角色表、技能检定都算（狗头人游荡者寻阱＋2、法鳞吟游诗人龙之逸闻＋5）。需求 416 选填：Cond＝条件（同 fork_feat_grant 的 Cond 写法，另认 Rage 狂暴中、Mounted 骑乘中，如马图腾骑马时骑术 +2），不符合就不加；Versus＝对手要是哪一种才加（`Race:行`、`Appearance:行` 或 `Subtype:名`，如对马的驯养动物 +2），只在有对手的检定里算（`GetIsSkillSuccessful` 与引擎的技能检定），不进角色表的总值 |
| `fork_feat_terrain` | Feat Terrain Kind Amount | 专长在某种地面上的效果（需求 393，只 PnP，`ForkFeatTerrain`）。Terrain＝地形名（Forest、Frozen……）、Undergrowth（标成灌木丛的难行地面）、别的字＝区域／触发区的 `OW_GROUND_KIND`（Rubble……），空或 * ＝任何地方。Kind＝Ignore：该地面的难行地形不减速（Amount＝能无视的最高等级 1 或 2，空＝2；接在 `ForkTerrain.Difficulty` 里，走路、冲锋、5 尺步都算）；Initiative：站在那种地形时先攻加 Amount（已接进先攻）；Speed：站在那种地形时陆地速度加 Amount 尺（已接进 `LandSpeedFeet`）。多行相加。引擎还没有碎石地形，那条线要把碎石区设成 `OW_DIFFICULT`＋`OW_GROUND_KIND`=Rubble（或补丁），不用再改这张表。Kind＝WallCover（ApiLevel 240，DC 隧道战士）：身旁两侧都有墙时，近战攻击者打它有 Amount 的掩蔽加值（只 PnP，多行取最高，不叠到真实掩蔽上）。穿林＝Ignore＋Undergrowth 已有；跳跃：引擎没有 Jump 技能，没做 |
| `fork_feat_speed` | Feat Kind Feet | 专长给某种移动动作的速度加值（需求 378，只 PnP，`ForkFeatTables.SpeedBonus`、脚本 `OW_FeatSpeedBonus(生物, Kind)`，NWNX 函数名 `FeatSpeedBonus`）。Kind＝动作名（Withdraw 撤退、Run、Charge……，由实现那个动作的代码来问），Feet＝加的尺数，各专长相加（狗头人游荡者快速撤退＝Withdraw 5）。引擎目前还没有「撤退」动作，所以这张表只提供查询，实现撤退的人（回合制线）要把这个数加进撤退速度 |
| `fork_feat_stack` | Feat Kind Type Bypass Base PerFeat CountPrereq | 按专长数叠加的减伤与抗力（需求 637，完美法师 p.43；只 PnP）：Kind＝`DR`（Bypass 如 `coldiron`）或 `Resist`（Type＝Acid Cold Fire Electrical Sonic）；数值＝Base＋PerFeat×生物持有的「以 CountPrereq 为 PREREQFEAT1／2」的专长数。与种族、亚种、职业来源相加，与法术、物品不叠（取高）。职业来源＝职业减伤表、`fork_resist`、以及标签里含 `OW_CLASS_SOURCE` 的减伤／抗力效果 |
| `OW_CLASS_SOURCE` | **效果标签**（需求 637）：这个减伤／抗力效果来自职业（邪术师的寒铁减伤、能量抗力等），可与 `fork_feat_stack` 相加 |
| `fork_organization` | Tag Org | 生物属于哪个组织（需求 614）：带这个 Tag 的生物算 Org 的成员；单个生物也可设字串 `OW_ORG`（分号隔开）。加值条件写 `Attack\|Org:名`、`Damage\|Org:名` |
| `OW_CLIFF` | 任何物件（触发器、路标、场景物、范围效果）的整数（需求 642）：>0＝这里是悬崖，数值是落差（尺）。步行网没有深度资料，悬崖要作者标 |
| `OW_CAMO` | 物品的字符串（需求 586）：迷彩涂的是哪种地形（`Terrain` 名，如 `Forest`）；`fork_gear` 的 `Terrain` 列写 `ITEM` 时用。`fork_gear` 另有选填列 `ArmourOnly`（1＝只在身甲上有效，龙骨）、`EntangleEscape`（脱网／蛛网加值，切网甲刺，须擅长该甲）、`HiddenDC` |
| `OW_ABGLYPH` | 底栖魔鱼符印置放物的标签（需求 653）；它的局部变量 `OW_ABGLYPH_LABEL`／`OW_ABGLYPH_SPELL`／`OW_ABGLYPH_CL`／`OW_ABGLYPH_DC`／`OW_ABGLYPH_MAKER`／`OW_ABGLYPH_READY`／`OW_ABGLYPH_OFF`，效果标签 `OW_ABG_`＋Effect |
| `OW_ABG_` | 需求 653 底栖魔鱼符印：符印给的效果标签前缀（后接 Effect 代号） |
| `OW_ABGLYPH_CL` | 需求 653 底栖魔鱼符印：普通符印：施法者等级 |
| `OW_ABGLYPH_DC` | 需求 653 底栖魔鱼符印：普通符印：豁免 DC |
| `OW_ABGLYPH_LABEL` | 需求 653 底栖魔鱼符印：大师符印：表的 Label |
| `OW_ABGLYPH_MAKER` | 需求 653 底栖魔鱼符印：制作者的对象号 |
| `OW_ABGLYPH_OFF` | 需求 653 底栖魔鱼符印：压制到什么时候（浮点，世界秒） |
| `OW_ABGLYPH_READY` | 需求 653 底栖魔鱼符印：普通符印：什么时候重置好 |
| `OW_ABGLYPH_SPELL` | 需求 653 底栖魔鱼符印：普通符印：储存的法术行 |
| `OW_GLYPH_DROWN_NEXT` | 需求 653 底栖魔鱼符印：深海符印溺水的下一阶段时间 |
| `OW_ABOLETH` | 生物整数：≠0＝符印当它是底栖魔鱼 |
| `OW_GLYPH_DROWN` | 生物整数：深海符印的溺水阶段（脚本删掉＝救回）；`OW_GLYPH_DROWN_NEXT` 下一阶段时间 |
| `OW_GLYPH_EXTEND` | 底栖魔鱼整数：站在扩展符印里（奴役脚本读它把距离加倍） |
| `OW_MASSIVE_IMMUNE` | 生物整数（需求 642）：非 0＝不受巨创致死（PHB p.145；选项「Massive damage」，预设关：一次 50 点以上过强韧 DC 15，否则死亡；不死生物、构装体、死亡免疫者本来就不受） |
| `OW_ORG` | 生物字串（需求 614）：所属组织，分号隔开 |
| `fork_feat_grant` | Feat Item Type Amount Cond | 专长自带的常驻加值（需求 380，只 PnP；就是 `ForkBonuses` 的加值，写法同 `OW_Grant` 的 Item／Type／Amount，不必脚本去给）。Item＝AC、Initiative、Speed、Attack、Damage、属性名 Str…Cha、Will／Fortitude／Reflex／AllSaves、`Skill:行` 等；Type＝加值类型（空或 `****`＝无类型）；Cond＝条件，`****`＝无，可用 `Feat:行`、`Class:行:级`、`Focus`、新的 `Wield:行[,行]`（主手拿的武器是 baseitems 这些行）、需求 607 的 `HPBelow:职业行:N`（现有生命低于 N×该职业等级才算，没有那个职业不算；狂战士之力：`HPBelow:0:5` 的几行给力量、豁免、AC 加减，自动生效、无次数）、需求 614 的 `Terrain:地形名`（`OW_TERRAIN` 那套：Forest、Frozen、Underground……，站在那种地形才算；偏好环境加值）、需求 606 的 `TwoLight`（两手各拿一把对自己是轻型的武器；剑刃之盾＝`AC`／`shield`／2／`TwoLight`）。同一专长多行互为不同来源。持有专长就算，失去就没有，不存进角色 |
| `fork_feat_gift` 新栏 | GrantFly GrantClimb GrantSwim GrantBurrow Regen GrantFlyMan GrantGlide GrantFlyHD GrantFlyFreeHD（后四栏需求 426：机动 1–5、滑翔速度、要几个生命骰才能飞、几个生命骰起飞行不疲乏；前两个取最大，两个 HD 栏取最小，失去专长只收回引擎自己给的） | 专长给没有的移动方式或回复（需求 380，只 PnP）：GrantFly／GrantClimb／GrantSwim／GrantBurrow＝给这个速度（尺），生物本来更快就不动；失去专长时只收回引擎自己给的（记在 `_FEATGIVEN` 结尾的标记整数里，例如 `OW_FLY_SPEED_FEATGIVEN`）；GrantClimb 同时给攀爬能力。Regen＝快速治疗每轮回几点（永久超自然 REGENERATE 效果，标签 `OW_FEATREGEN`，数值变了重给，失去专长收回）。大约每秒看一次专长的得失 |
| `fork_sneak` | Feat DiceDiv Energy Immune Vs Per Ranged Melee（选填 Self） | 改变持有者的偷袭（需求 380，只 PnP）：DiceDiv＝偷袭骰数除以几（向下取整，至少 1 骰；多个专长取最大）；Energy＝偷袭伤害改成这种类型（Acid Cold Fire Electrical Sonic Positive Negative Divine Magical，空＝照武器）；Immune＝racialtypes 行号逗号表，对这些种族不理它们对偷袭的天然免疫（亡灵、构装、免重击；Plot 生物和明确的「免疫偷袭」仍然挡）；需求 450 补选填栏：Vs＝racialtypes 行号逗号表，该行的 DiceDiv、Energy、Per、Ranged、Melee 只对这些种族的目标算（空＝所有目标，Immune 本来就是种族表所以不受 Vs 限制）；Per＝偷袭每骰固定点数代替掷骰（圣洁潜行者「每骰 2 点正能量」；致命攻击骰仍掷）；Ranged／Melee＝远程／近战偷袭加减的骰数（Melee 可写负数，半身人远程偷袭 Ranged 1、Melee −1；至少还剩 1 骰）。第三项「按攻击种类」就是 Ranged／Melee。；选填 Self＝持有者自己的阵营要求，逗号隔开：Good、Evil、Lawful、Chaotic，前面加 Not 是不能（如神圣潜行者的 NotEvil），空＝不限 |
| `fork_feat_ward` | Feat Kind Percent | 持有者有 Percent％ 的机会无视偷袭（Kind＝SNEAK）或重击（Kind＝CRIT）（需求 380，只 PnP）：每次命中时各掷一次（像防御加固），同类各专长的百分比相加。无视重击不挡偷袭，反之亦然 |
| `fork_rage` | Feat Str Con Will AC Fatigue Duration Trigger（选填 Ref AttackPenalty ExtraAttack Evasion） | 持有专长的生物在狂暴中（有 288 号狂暴法术的效果）时的额外加值（需求 380，只 PnP）：Str／Con＝属性士气加值，Will＝意志豁免士气加值，AC＝AC 变化（可负，如 −2）。狂暴结束就没有。需求 401 选填：Ref＝反射豁免士气加值（可负），AttackPenalty＝狂暴中所有攻击检定的修正（填负数，如 −2；与其他列一样受 Trigger 限制），ExtraAttack＝狂暴中每轮多几次攻击（1＝多一次，打在最高基础攻击加值上，算延伸攻击；Trigger 不满足不给；只 PnP）。Duration＝狂暴多持续几轮（专长可重复选取，选了几次就乘几次，需求 439；第一次发现正在狂暴时给狂暴效果加长一次，生物整数 `OW_RAGE_EXTENDED` 记着，狂暴结束清掉；各专长相加）。Fatigue＝狂暴结束后疲惫几轮（力量和敏捷各 −2，效果标签 `OW_RAGE_FATIGUE`，加在狂暴脚本自己给的疲惫之外，各专长相加）。Trigger＝这行的加值还需要的条件（`fork_feat_grant` 的 Cond 写法：`Feat:行`、`Class:行:级`、`Focus`、`Wield:行`），没满足就不给这行的加值，`****`＝没有。需求 416 选填 Evasion：1＝狂暴中才有反射闪避（Evasion），2＝改良反射闪避（旋风狂暴 14 级），不在狂暴中就没有，取各专长中最高的 |
| `fork_feat_hit` | Feat BaseItems Bonus Focus | 对一组武器命中加值的专长（需求 377，只 PnP，`ForkFeatTables.WeaponHit`）。BaseItems＝`baseitems.2da` 行号，`;` 隔开；拥有该专长、用其中武器（非徒手）时命中 +Bonus（算在专长命中加值里，同武器专攻位置）；Focus＝1 时它还当作这些武器的「武器专攻」（`baseitems` 的 WeaponFocusFeat 那个专长）满足 `feat.2da` 的 PREREQFEAT／OrReqFeat／ForkAllFeats 和职业先决（FEAT、FEATOR、FEATGRP），所以免单独选武器专攻就学武器专精；命中加值不因此再加一次武器专攻的 +1（矛专攻） |
| `fork_form` | Label Mode Poly Appearance Size Str Dex Con NatAC DR DRBypass Resist Feats Natural Specials Cast Gear Control（选填 Variant Req Type Action，需求 612，见版本表 473） | 形态（需求 363，PnP，`ForkForms`）。Label＝脚本里的名字；Mode：poly＝`polymorph.2da` 的变形（Poly＝行号，属性、外观、装备照那一行），keep＝不变形，保留装备与施法，只改外观与效果；Appearance（`appearance.2da` 行）、Size（体型）只在 keep 用，`****` 不动；Str Dex Con（keep 才用）、NatAC、DR＋DRBypass、Resist 写法同 `fork_template`（含生命骰分段），Feats（`feat.2da` 行，`;`）、Natural（`fork_natural` 的行号或 Label，`;`：形态加的天生攻击）；Specials 写成 `NAME=值;NAME2=值`（只写名字＝1）会同时把它们设成生物整数，值不是整数（`OW_RAKE=1d8`）就设成生物字符串（需求 365），离开形态时都清掉；Gear 含 `ruin_if_bigger` 且形态比原来大（Size 格，没有就看生物体型）时，PnP 子规则 FormGearRuin（第 59 位＝OW_PNP_OFF2 第 27 位，预设开、可关）下毁掉身上的躯干、头、手臂、脚、披风里没有任何物品属性的装备（魔法装备自动合身，任务物品不毁），件数记 `OW_FORM_RUINED`；Gear 含 `drop_worn`（蛇、鸟等没有身体可穿的形态，470④）：进入形态时身上能穿的装备（身体、头、手臂、脚、披风、双手、戒指、腰带、弹药）全部掉在脚下（照 MM 名词解释「变化形态」：新形态无法穿戴或携带的装备掉在所占空间的地面；魔法的也掉，不毁；护身符（挂在颈上）和任务物品留着，后者免得任务断掉；换回来不会自动穿回；不照书：背包内物品保留、任务物品保留（使用者 2026-12-06 决定）；技术限制：引擎没有物品大小，装备不会随形态缩放，所以只能掉落；同样看子规则 FormGearRuin），件数记在 `OW_FORM_DROPPED`；poly 形态的 Str Dex Con 是加在生物自己分数上的（`OW_FORM_ADD`＋`OW_FORM_STR/DEX/CON`），keep 形态则作为效果；Cast、Gear、Control＝原文存进对应生物字符串给脚本或施法规则读；选填 Rest（poly、keep 都可用）：`dawn`＝休息不变回，到模组的黎明小时（游戏时钟）自动变回（需求 363；不随存档，读档后留着的形态等下次休息或变形才结束）；`stay`＝休息不变回（原书后天变身持续到清晨，形态效果改为休息拿不掉的超自然永久效果），空＝休息完成时变回原样（引擎休息本来就结束变形）。清晨回人形的时间点与事件还没做，由脚本自己 ShiftForm 变回。需求 446 再加选填栏 Speed（走路速度占原本的百分之几，100 或 **** 不变；做成一个移动速度增减效果，随形态走）|
| `fork_abilityfocus` | Feat Ability Bonus | 能力专攻：有该专长时给特殊能力 Ability（名字自定，如 SLIME、ENSLAVE）的豁免 DC 加 Bonus（空＝2）（C# `ForkAboleth.DcBonus`） |
| `fork_abolethglyph` | Label Name Radius CL Price MakeSpells Effect（选填 DC Appearance） | 底栖魔鱼大师符印（需求 653）。Radius 尺；Effect：DROWN／ENFEEBLE／LAW／GLORY／SLIME／EXTEND；CL、Price、MakeSpells 给打造脚本读 |
| `fork_craftcost` | Feat Kind Percent | 有该专长时制造 Kind（如 ABOLETH_GLYPH）的金币与经验变成 Percent%，多个相乘（C# `ForkAboleth.CostPercent`） |
| `fork_aura` | Feat Aoe Feet Enter Heartbeat Exit Pnp | 有 Feat 专长的生物常驻 vfx_persistent 第 Aoe 列的区域效果，半径 Feet 尺，三个脚本空着用原列的；Pnp＝1 只在 PnP（C# `ForkAuras.Poll`） |
| `fork_auraeffect` | Label Feat Template Local Song Radius Target Save SaveType DC Effect Param Period SaveImmune Suppress SuppressCost Name | 常驻光环（需求 588，`ForkAuraTable`，只 PnP）：有 Feat 专长或 Template 模板的生物周围 Radius 尺内、Target 指的生物，按 Period 受 Effect 的影响，写法见 ApiLevel 304 |
| `fork_song` | Label Feat Skill Rank Rounds | 持续表演的歌曲（需求 610，`ForkSong`，只 PnP）：写法见 ApiLevel 329 |
| `fork_mount` | Label BASERESREF Class MinLevel Variant | 专用坐骑名单（需求 603，`ForkFollowers`，只 PnP）：写法见 ApiLevel 330 |
| `fork_slameta` | Feat Meta PerDay LevelCut | 类法术能力超魔专长（需求 628，`ForkSlaMeta`，只 PnP）：写法见 ApiLevel 331 |
| `fork_cohort` | Label BASERESREF Level LevelAdj Feat Variant | 部属名单（需求 603）：写法见 ApiLevel 330 |
| `fork_template_cond` | Template Cond Kind Param Period Penalty | 模板效果附条件（需求 589，`ForkTemplateCond`，只 PnP）：条件成立时模板才有这效果；`need:名字` 是要定期满足的需求，写法见 ApiLevel 305 |
| `fork_companion_mod` | Variant Assoc Row Stat Value Param | 职业变体改伙伴、魔宠（需求 603，`ForkCompanionMod`，只 PnP）：写法见 ApiLevel 313 |
| `fork_feat_move` | Feat Kind Feet Cond | 专长给的游泳、攀爬、掘地、陆地速度（需求 613，`ForkFeatMove`，只 PnP）：写法见 ApiLevel 315 |
| `fork_supernat` | Spell | 超自然能力的法术列（接口 305；329 起改名，原 fork_supernatural 超过 16 字查不到）：带效果标签 OW_NO_SUPERNATURAL 的生物用不了。表引擎不附，由加能力的线填 |
| `spells.2da` 的 `ForkSupernatural` 栏 | 需求 564-11：1＝这个法术／能力是超自然的，失去超自然能力或在压制场里用不了（不必再列进 fork_supernat；两处都认）。栏可以没有 |
| `fork_eyeray` | Race Ray Spell Save DCAbility CL Name（可加 Feet Touch DC） | 种族的眼射线，一行一道（Ray 0–9）：用的法术、豁免、难度属性（空＝CHA）、施法者等级（空＝生命骰）；Feet 射程（空＝150）、Touch（0＝不用远程接触攻击）、DC（直接指定）。见“眼魔的眼” |
| `fork_handitem` | BaseItem | 奥法之手拿得了、用得了的基础物品；没有这张表＝魔杖、法杖、权杖 |
| `fork_absorb_sr` | Class MinLevel Feat Base Max Heal | 吸收型法术抗力：谁有（职业到几级，或专长）、生命骰＋Base（5）、上限 Max（30）、吸收时每环治疗 Heal（5） |
| `fork_turnlevel` | Class Offset Divisor | 驱散亡灵等级（接口 352）：一职业一行，等级 L 算 (L − Offset)÷Divisor（Offset、Divisor 空＝0、1），不会小于 0，各行相加。牧师、圣武士、黑守卫、神圣驱魔师引擎自己算，不用列。书上规则的驱散自动加上；脚本用 OW_GetTurnLevel 读 |
| `fork_keepform` | Class MinLevel Feat Petrify Book | 别人变不了它的形（接口 353）：职业到几级（MinLevel 空＝1）或专长；Petrify＝1 连石化也挡；Book＝1 只在书上规则 |
| `fork_graft` | Label Type Slot Price XP HP Feats Script RaceReq Spells | 移植体，一行一件（见“移植体”） |
| `fork_grafttype` | Label Feat CreatorRace Limit Exclusive OneDay IdleDays Reuse WitherDays NotRaces Host Lab KnowFeat | 移植体的类别：制造专长、制造者种族、每身上限、能不能混类、一天工、搁置几天死、拆下再用、装错几天脱落、合适的身体；KnowFeat（选填，专长行号）：有这个专长＝会做这一类，等同 OW_GRAFT_KNOW_<Label>，不看 CreatorRace（需求 456 第 48 项，血肉编织者的改造大师） |
| `fork_graftpool` | Class Level XP | 移植专用经验池：职业到几级给多少，每个职业取已到的最高一行 |
| `fork_castshift` | Feat | 真龙的“神圣转变”专长（《龙族大全》龙族神职 1 级）：有其中一个，fork_dragon 的 Caster 栏（按年龄的术士施法者等级）改加到它第一个神术施法职业，或玩家选的那一个（需求 445：生物整数 `OW_CASTSHIFT_CLASS`＝职业行＋1，请求 cast-shift {action: choose, class}，函数 `OpenWinter.ChooseCastShiftClass`；选的职业不在了或没选＝第一个；之后才得到的神术职业也能选）。没有转变：有术士等级就加到术士；没有术士等级就用龙族种族职业（classes.2da 第 18 列）施法——模块要给那一列术士的 SpellCaster、SpellGainTable、SpellKnownTable、SpellTableColumn、SpellcastingAbil、MemorizesSpells、Arcane、CanCastSpontaneously。第 18 列自己的等级（龙的生命骰）不算施法者等级，表里没有的龙用它施不了法。第一次升术士时第 18 列已学的法术搬到术士；长龙生命骰到新年龄那一级当场补已知法术（C# `ForkExtraCasterLevels`） |
| `fork_subtlemagic` | Feat Base | 狡诈魔法：有该专长的生物施的法术，预言要过 1d20＋施法者等级 对 Base（空＝15）＋那个法术的施法者等级（只在 PnP 读） |
| `fork_wildempathy` | Feat Class Bonus（选填 Ability） | 野性共鸣：Class 的职业等级算进野性共鸣等级（Feat 空＝都算，填了要有该专长），Bonus 加到检定（只在 PnP 读）。需求 393（E70）选填 Ability（0 力量 … 5 魅力，空＝魅力）：适用的行改用这个属性的调整值代替魅力，多行取最好的 |
| `fork_skillsub` | Feat Skill UseSkill Mode Class Div（选填 Adjust Trained，需求 605） | 技能检定可以拿别的东西代替自己的（需求 393，E27；只 PnP）：有 Feat 的生物，Skill（skills.2da 行，空＝所有技能）的检定——Mode＝Skill：改用 UseSkill 的调整值；Mode＝Level：技能等级改算 Class 的职业等级（空＝总等级）÷ Div（空＝1）。只会帮忙：取原本与代替两者较好的，多行取最好的。接在 `SkillSystem.Check`。可没有这张表 |
| `fork_feat_take10` | Feat Skill | 需求 605：有该专长的生物在 Skill（skills.2da 行，空＝所有技能）上能取 10，只 PnP；和 `OW_TAKE10` 同一套取法（10＋等级已够 DC 就取 10）。可没有这张表 |
| `fork_naturetalk` | Feat Kind | 有该专长就能跟动物（Kind 1）、植物（2）或两者（3）说话 |
| `fork_song` | Label Pool Feat Level Perform Concentrate Rounds Linger Range Refrain Script | 吟唱：一列一首歌（见“吟唱”） |
| `fork_songpool` | Pool Class Feat Uses | 吟唱次数池：职业等级相加成歌唱等级与每日次数，专长加次数 |
| `fork_songfeat` | Feat Kind Bonus | 吟唱专长：1 同时唱两首，2 迅捷起唱，3 余韵多 Bonus 轮 |
| `fork_component` | Spell Component Ability Dice Die Death | 《崇善之书》法术的特殊成分（一个法术可多列）：ARCHON、CELESTIAL、ELADRIN、GUARDINAL＝只有这种生物能施放；ABSTINENCE 节制；SACRIFICE 牺牲（Ability 0～5 属性、6 生命，Dice 个 Die 面骰；Death 1＝死亡）。只有 PnP（C# `ForkSpellRites`） |
| `fork_compcaster` | Component Race Class Level Feat | 谁在施法成分上算哪种天界生物：填了的栏都要符合（Class 的等级至少 Level） |
| `fork_sensespell` | Group Spell | 感知法术的分组：哪些法术（法术脚本生效时，施法者在范围内）算这组；Spell −1＝这组也感知跳跃（JumpToLocation、传送） |
| `fork_casttime` | Spell Feat Seconds Skip Local | 施法时间比一轮长的法术与专长（只在 PnP 读）。Spell＝spells.2da 行号，或 Feat＝专长号（该专长放的法术）；Seconds＝施法时间（秒，10 分钟＝600）；Skip＝1 可在安全处快转；Local（可选，字符串）＝填了的列只在施法者这个整数局部变量不为 0 时才算，否则当没这列（例如召回失去的动物伙伴要 24 小时：`Local` 填 OW_COMPANION_LOST） |
| `OW_FEATREGEN` | 效果标签（需求 380）：`fork_feat_gift` 的 Regen 栏给的快速治疗，专长失去或数值变了就收回重给 |
| `OW_SWIFT_STEP` | 生物整数（G11 E72，引擎写、脚本可读）：欠一次迅捷动作 5 尺步，值＝到第几秒（世界时间）作废；用掉就清掉 |
| `OW_RAGE_EXTENDED` | 生物整数（需求 380）：这次狂暴已按 `fork_rage` 的 Duration 加长过，狂暴结束引擎清掉 |
| `OW_RAGE_FATIGUE` | 效果标签（需求 380）：`fork_rage` 的 Fatigue 在狂暴结束后给的力量、敏捷减值；引擎认作疲乏（不能跑、不能冲锋；再累一次变力竭） |

原版表里加的栏（接口 285）：`classes` 的 ForkSystem（职业属于哪套替换系统）；`classes`、`feat`、`spells` 的 ForkSystemOnly（只在某个版本出现，`代号` 或 `!代号`）。

原版表里加的栏：`racialtypes` 的 ForkRaceKin、ForkSource、ForkSpeed、ForkSwim、ForkPnpSwim、ForkWaterDays、ForkSeaDays、ForkDarkvision、ForkLowLight、ForkPnpLowLight、ForkBlindsight、ForkPnpBlindWater、ForkPnpBreath、ForkPnpDry、ForkPnpDryDays、ForkPnpAltitude、ForkPnpPowerPoints（天生灵能点）、ForkPsionic（1＝灵能生物）、ForkPnpColdSave、ForkPnpHeatSave、ForkTorchLight、ForkClassSkills、ForkPnpFavored、ForkPnp＋属性＋Adjust；`feat` 的 ForkAllFeats；来源书 ForkBook。`classes` 的 ForkCastAdvance（`1` 每级只加一个施法职业，`2` 奥术神术各加一个）、ForkDomainList（领域当法术表）、ForkSpellbookSpont（法术书职业自发施法）、ForkBookFirst（1 级法术书的 1 环数）、ForkCasterOthers（加上其他职业的施法者等级÷N）；`doortypes`、`genericdoors` 的 ForkDetectBlock（关着时挡侦测类法术）。
| `fork_poison` | Feat Class Race Amount | 毒素伤害减值（炼狱之血等）：符合的列 Amount 相加，与 `OW_POISON_REDUCE` 一起减每次毒素伤害。Feat 有填＝要有这专长、Class 有填＝要有这职业的等级、Race 有填＝种族要是这个；三栏都空的列不算。可没有这张表；选填栏 `Use`＝1 的行不算减值，而是这个生物用毒训练、抹毒不会毒到自己（需求 617，`OW_PoisonMishap`） |
| `fork_featlevel` | Feat Class Level MinLevel Uses | 专长的等级与每日次数：Level 1＝这个职业的等级算进专长等级（`OW_FeatLevel`，例如威力打击的伤害；同职业只算一次）；Uses＝该职业等级达 MinLevel（空＝有等级就算）时这个专长每日多几次（专长本来要有每日次数）。多列相加 |
| `fork_weapability`（旧名 `fork_weaponability`，超过 V1.0 HAK 的 16 字，新名不在时照旧读旧名，也读旧名截成 16 字的 `fork_weaponabili`，所以改名前建的 507 不重建也读得到） | Label Cost Kind Align Group Type SubType CostValue Param Flag OnHit＋每个职业一栏（Kensai、Soulbow…） | 各职业放进武器的特殊能力共用一张表。Kind：0 任何、1 近战、2 近战挥砍或穿刺、3 近战挥砍、4 近战钝击、5 远程；Align 1＝邪恶主人不能用、2＝善良主人不能用；同 Group 只能有一个；Type 等四栏＝物品属性；Flag＝引擎自己做的（1 迅捷、2 斩首、3 重创、4 瓦解、5 爆发、6 追踪、7 克敌、8 力场爆发）；OnHit＝这件武器打出伤害时跑的脚本（OBJECT_SELF＝攻击者，`GetSpellTargetObject()`＝目标）。职业栏＝该能力在这个职业遮罩里的位元号，空＝这个职业不能选。存档存的是遮罩，所以加列、换列序不动存档；旧表 `fork_kensai`、`fork_soulbow` 的列号就是职业栏的值。没有这张表或没有该职业栏时照旧读旧表 |
| `fork_splvl_pnp` `fork_splvl_30` | SpellID Class Level | 桌面规则下法术在各职业的环级与 spells.2da 不同的地方（Class＝classes.2da 行号、Label 或 spells.2da 栏名；Level `****`＝该职业没有）；3.0 表在 `OW_RULES_30` 时先看 |
| `fork_dom_pnp` `fork_dom_30` | Domain Level SpellID | 桌面规则下领域在各环给的法术与 domains.2da 不同的地方（Domain＝domains.2da 行号或 Label；Level 1–9；SpellID `****`＝该环没有领域法术）；3.0 表在 `OW_RULES_30` 时先看 |
| `fork_system` | Code Name Desc Default（选填 PrcScripts） | 替换 PRC8 的系统清单与默认版本（接口 285，见“替换系统”）。`PrcScripts`（需求 535）：这个系统新版开着时引擎不跑的 PRC8 脚本，名字用 ; 分，如 `prc_combatfocus` |
| `fork_vestige` | Label Name Level DC Spell ReqKind Req Sign Influence Desc Source | 新版契约魔法的契灵（A14，`ForkBinding`）：等级、立契 DC、契灵的 spells 行号（标记效果用）、召唤要求（Req：DARK LIGHT OUTDOORS UNDERGROUND NIGHT DAY NOTBOUND:Label，`;` 且、`|` 或）、表征、影响（简中） |
| `fork_vestige_ab` | Vestige Label Name Kind Items Shape Dice Damage Save OnSave Feet Action Cooldown Status Rounds Spell MinLevel Sign FeatRank Desc Note | 契灵能力（A14）：Kind PASSIVE（Items＝`项目=类型=数值;…`，数值可用公式 EBL/CHA/max/min）、TOGGLE、ACT（Shape RAY TOUCH TARGET LINE CONE BURST HEAL SELF SPELL SPELLAT，骰 `NdF+公式 max:N`，Cooldown 轮数／DAY／DAY:N）、PENDING（待实装，只显示） |
| `fork_pact_aug` | Label Name Item Type Amount | 契约强身（A14）：每项给一个 ForkBonuses 项目，可重复选（同项合并） |
| `fork_binder` | Label Kind Ref Mech Arg | 灵契师等级来源（A14）：CLASS 行＝职业算入有效灵契师等级（BASE、FULL、HALF、或列出第几级）；FEAT 行＝契约专长的机制（BIND EBL、CHECK、LEVELEBL、EXPEL、RAPID、IGNOREREQ、FAVORED/FOCUS/RECOVER 后接契灵 Label） |
| `fork_vslot` | Class Slot Name Kind Feats Levels | 职业特性槽（G11 职业变体，C# `ForkVariants`）：Class＝classes.2da 行号，Slot＝槽标签，Kind＝FEAT／BONUSFEAT／CASTING／SKILL／HD／PROF／SCRIPT／SPEED（需求 416：职业固定的速度加值，如野蛮人的健步如飞、武僧的无甲速度；变体取代了它，该职业就没有这项速度加值，不用填 Feats，C# `ForkVariants.ReplacesKind`），Feats＝该槽的专长行（`;`），Levels＝取得的职业等级（`;`）。仅桌面规则、系统码 VARIANTS 开启时生效。需求 447：槽名 TRAP_SENSE（Kind 随意，如 SCRIPT）：变体的 Replaces 含它时，该职业（野蛮人、盗贼）等级除以三的陷阱感知加值不算（只 PnP）|
| `fork_dragonla` | Race Step HD LA Star Years | 需求 671：《龙之书》表 3-21。一个种族按 Step 排；HD＝这步后的龙生命骰，LA＝总等级调整，Star=1＝这步只加等级调整，Years 备查 |
| `fork_variant` | Label Name Desc Class Kind Replaces Gives Races Excludes System（选填 CastType BabProg Level Hd Bab Fort Ref Will Align Max Domain SkillTable SkillAdd SkillDrop SlotLoss KnownLoss UsesAdj GainTable KnownTable CastAbility BonusAbility SpellAlign SkillPoints DomainGive） | 职业变体／替代能力：Replaces＝取代的槽（`;`，取代的槽无交集才可叠加），Gives＝`专长@职业等级;…`，Races＝racialtypes 行（`;`）或 `****`，Excludes＝互斥的变体标签，System＝`****`／PSIONICS／INCARNUM（只在该新系统开启时出现），Align＝允许的阵营（`LG;NG;CG;LN;TN;CN;LE;NE;CE`，`;`，空＝不限；法则、善恶轴≥70／≤30 算偏向），Max＝替换等级在该职业最多取几个（0＝不限）。Domain＝要有的领域（`domains.2da` 行，`;`；职业已有等级就看职业本身的领域，第一级就看这一级一起选的）；Races 也认亚种（叠在种族上的那一行）。槽的 Kind：FEAT、PROF（熟练专长）、BONUSFEAT 有效；CASTING、SKILL、SCRIPT、HD 只是标记，还没有效果（接口需求 367）。Kind＝SUBLEVEL 是替换等级：Level＝取代的职业等级（升到该级时选，升级选择 `LevelChoice.SubLevel`），Hd＝该级生命骰（0＝用职业的），Bab／Fort／Ref／Will＝从该级起加在职业表上的增减。角色所选存本机字符串 `OW_VARIANT_<职业行>`（标签，`;`）；需求 367：取代了 Kind 为 SKILL 的槽时，SkillTable（格式同 cls_skill_* 的表，整张取代职业技能表）、SkillAdd／SkillDrop（技能行，`;` 分隔，加入或拿掉职业技能；创建与升级画面的「职业技能」跟着变，`ProgressionRules.IsClassSkill` 看角色）；取代了 Kind 为 CASTING 的槽时，GainTable、KnownTable（格式同 SpellGainTable、SpellKnownTable）取代职业的每日法术数／最高环与已知法术数（经 `ProgressionRules.KnownCount`、`MaxSpellLevel` 的角色参数、法术位计算与升级规划）；变体被选上时若有模块字符串 OW_ON_VARIANT_ 加标签大写，跑那个脚本。其它类型的槽与没有这些栏的变体不受影响；PRC 的法术表读取等没有角色参数的地方仍用职业自己的表。选填 Counts（专长号，`;` 隔开，需求 428：拿了这个变体仍算有这些专长，只用在别的专长的先决条件，不给专长也不给次数；魂裔牧师 1 级取代驱散不死时填 294；只 PnP、变体系统开时）。选填 MonkAcLoss（1＝拿了这个变体，武僧防御加值里随武僧等级增长的那一份〔每 5 级 +1〕不算，感知调整值那一份留着；鳞族武僧 5 级，需求 453 (2b)）、WildSize（整数，各变体加总：野性变身体型限制再加几级体型，−1＝比德鲁伊等级本来能变的小一级；半身人德鲁伊 5 级；引擎没有自己的体型限制，变身脚本用 `OpenWinter.WildShapeSizeAdjust` 问）、SpontCureLevel（整数：变体禁止把这一环以上的法术换成治疗法术，魂裔牧师 9 级填 5；引擎没有自发治疗，施法脚本用 `OpenWinter.SpontaneousCureLimit` 问；多个变体取最低的）。选填 TrapSense（整数，需求 378：变体给的陷阱感知加值，叠在职业的上面）、Companion（`;` 隔开的 `职业行号:除数` 或 `职业行号:除数+加值`，如 `7:2+3`：该职业等级除以除数再加加值，算进动物伙伴的有效德鲁伊等级；德鲁伊、游侠本来就算（游侠一半）的部分不重复加）、LeaveOnSave（1：通过反射豁免后可离开范围，引擎只发事件 `OW_ON_LEAVE_AREA`，让脚本去挪人）。只 PnP、变体系统开时读，拿了变体就算，不要求取代某个槽。需求 401 再加：CastType（`ARCANE`／`DIVINE`：拿了这个变体，该职业的法术算奥术或神术，不管 classes.2da 的 Arcane：神术的不受奥术失败率、用神术的法术材料／圣徽规则、神术专长（PRC 施法者等级加值那类）；与 CastAbility 并用）；ALT（非 SUBLEVEL）变体的 Hd／Bab／Fort／Ref／Will 也生效：从 Level 级起（Level 空＝从 1 级起）Hd＝该职业每级生命骰（0＝职业的），Bab／Fort／Ref／Will＝加在职业表上的增减（每级一样的数）；选填 BabProg（`HIGH`／`MEDIUM`／`LOW`＝每级 1／3/4／1/2，从 Level 级起取代职业自己的攻击表，再加 Bab 列，例如修道牧师的半级 BAB）。需求 379 再加选填：FoeStep（整数，宿敌起步加值和每次提升的加值，默认 2）、FoeBoost（`racialtypes` 行，`;` 隔开：这些种族的宿敌用 FoeStep，其余仍是 2）、FoeSkills（`skills.2da` 行，`;` 隔开：宿敌加值改用这些技能，取代书上那五项；空＝照旧；选宿敌视窗里显示的加值也跟着）、CompanionRow（动物伙伴表的行：拿了这个变体，升级时伙伴种类固定为这一行，选别的会报错；`chargen` 的 `companionRow` 告诉界面）、ReplaceSpells（`旧法术行>新法术行;…`；需求 453：`旧>` 只拿掉旧的，`>新@环级` 只加进新的并指定环级；`spells.2da` 行：这个职业的法术表里旧的拿掉、新的补进、算旧的那一级；走 `SpellLevelFor`／`ClassSpellsFor`，脚本里生物自己调 `GetSpellLevelByClass`（OBJECT_SELF 是它）也算这个变体的换法；`CreatureRules.SpellLevelForClass` 只看职业的仍不含）。需求 380 再加选填：CastAbility（`STR`／`DEX`／`CON`／`INT`／`WIS`／`CHA`，E12：拿了这个变体，该职业改用这个属性施法：法术豁免 DC、要 10＋环数才能施放、每日奖励法术位都看它，取代职业自己的 SpellcastingAbil；法术书界面跟着）、BonusAbility（同样的属性名，E56：这个属性的调整值另外给奖励法术位，算法同施法属性：调整值≥环数时 (调整值−环数)÷4＋1 个，加在施法属性给的上面，没有要求属性分数）。都是变体拿了就算、只 PnP、变体系统开时读。需求 380 再加选填：PickTable（一张专长表，有 FeatIndex 栏、选填 GrantedOnLevel，格式同 fork_pick 的 FeatsTable）、PickGroup（那一组的名字，空＝变体的标签；与职业 fork_pick 同名的组会并进去）、PickCount（或 Count，每次可选几个，默认 1）、PickFree（1：这些自选专长不查先决条件）：在变体所取代的槽的职业等级（替换等级则是它的 Level）升到时，能从表里自选专长，走 `PickGroup`／升级选择里的专长组，其余槽位之外的等级不给名额但保留专长不被一般奖励专长占用。CompanionAdd（动物伙伴表的行，`;` 隔开：拿了这个变体才多出来的可选行，标准伙伴照旧可选，没拿变体的人不列也不能选；`CompanionList` 同时有时加进名单；需求 507）、CompanionList（动物伙伴表的行，`;` 隔开：拿了这个变体，伙伴只能从这几种里选，选别的升级时报错；没选时取第一个允许的；`chargen` 的 `companionList` 告诉界面；与 CompanionRow 同时填以 CompanionRow 为准）。需求 393 再加选填：FoeEvery（整数，宿敌每隔几个游侠等级提升一次，书上是 5；多个变体取最小）、FoeTypes（`feat.2da` 行，`;` 隔开：宿敌提升只能加在这些宿敌专长上；空＝不限）；E28（陷阱）再加选填：TrapFind（1：变体让他像盗贼那样能找出、解除高于 35 的陷阱，不然非盗贼过不了那条线）、SearchSkill（`技能行:减值;…`，如 `17:-5`＝以侦察减 5 代替搜索，取较高的；PnP 的「用生存寻找陷阱」就填生存那一行）、DisarmSeconds（秒数：解除装置每次要这么久，取代 4.5，几个变体取最短；设陷阱不受影响）。没做：陷阱感知加值也用在熔岩、滑沙、雪崩这类自然灾害（要地形灾害的来源标记）、解除魔法陷阱的另一条判定；E13／E37 再加选填：BookFree（`学派字母:个数;…`，如 `I:2`：该职业每开一个新的法术环（含 1 级的 1 环），自动把那环那个学派（法术学派字母，或 fork_spellschool 改写的）的个数个法术加进法术书，不占选择名额，取能学的、法术行号小的；只对有法术书的职业，PnP）、DomainSlot（整数：拿了变体的职业每个能施展的环（不含 0 环）多这么多个法术位，职业有领域时照牧师的领域位规则留给领域法术；第一个职业等级多选一个领域，`LevelChoice.Domain1`，计划回 `PickDomains`、`DomainCount`＝1。领域的法术仍读 domains.2da 的 Level_n，奥术领域要自己填那几行）；E28 再加选填 DisarmMagic（1：变体让他能像盗贼那样解除魔法陷阱；魔法陷阱由 traps.2da 的选填栏 ForkMagic＝1 标出，没填的陷阱都是机械的。只 PnP：非盗贼又没这个变体的人解除魔法陷阱一律失败，标记、回收不受限）。需求 416 再加选填：SpellAlign（1：拿了这个变体的职业不能施放与自己阵营相反的法术，看 prc_spells.2da 的 Descriptor 里守序、混乱、善良、邪恶四个位，守序施法者不能放混乱法术、善良的不能放邪恶的，反之亦然；2：连自己没有的阵营属性也不能放；不扣法术位，只 PnP，神圣吟游诗人用）、SkillPoints（整数：拿了变体的职业每级的技能点基数，取代职业的 SkillPointBase，加智力调整值，Level 栏有填的话从职业等级到了那级起生效，修道牧师每级 6＋智力）、DomainGive（`domains.2da` 行，`;` 隔开：变体给职业的额外领域，在选的两个领域之外，它们的法术算那个职业的领域法术：能用领域位施放、职业的领域法术表（classes.2da ForkDomainList）也收；领域给的专长与领域前提不看它们） 需求 418 再加选填 SetLocal（`string:名称=值;int:名称=值`，`;` 隔开）：拿了变体并生效时（替换等级是该职业升到它的 Level 起，其余是该职业有了等级起）在角色身上设这些变量，失效时（退级、变体不再被拿）清掉；只写这几个，只 PnP、变体系统开时读，引擎用内部变量记自己写过哪些。需求 417 再加选填 Restore（FULL／PART／NONE，还原度标签，空或 `****`＝没有）：引擎只原样转给选择界面（`chargen` 的变体多一个 restore），不改选择规则 需求 430 选配再加选填（DS-01、DS-06，只 PnP）：TrapBreak（1：可用近战攻击解除机械陷阱，函数 TrapBreak）、TrapGuard（`等级:加值;…`，如 `2:2;6:4`，取已到等级里最高的一档：对陷阱的豁免加值，引擎加；对陷阱攻击的护甲等级加值由陷阱脚本问函数）、BreakStr（同格式：破门破墙的力量检定加值，由破门脚本问函数）、WallSlam（`等级:XdY` 或 `等级:XdYxN`，如 `1:1d6;8:2d6x2`：冲撞把目标撞到墙边推不动时，目标另受 XdY 加 N 倍力量调整值（正的才算）的钝击伤害，攻守双方都收到通知）。traps.2da 另有选填栏 ForkSimple（1：陷阱太简单，破陷阱者不能用近战攻击去破） 需求 453 三栏：`SlotLoss`＝`法术环级:个数@职业等级;…`，从该职业等级起永久少这么多每日法术位；`KnownLoss`＝同格式，已知法术数少这么多（个数空＝1，等级空＝一直）；`UsesAdj`＝`专长行:±数;…`，专长每日（或每周）次数加减（减后至少 1）；专长行写这一串里任何一级都行（feat.2da 的 SUCCESSOR 链，野性变身 305→335…339 每级一个专长、各自带每日次数，写 305 就对整串生效）。基础攻击加值少一点：用 `Bab`＝负数加 `Level`（ALT 从该级起算，累计），不用另栏。只 PnP。；选填 `Pick`（需求 463、453：`DOMAIN` 或 `SPELL:每日次数`，玩家选域／选法术，见「变体的选择」）；`DomainGive` 写 `*` 即待选 |
| `fork_prcsw_pnp` | Switch PnP Rules30（选填 System） | 桌面规则下 PRC 模组开关读成的值（Rules30 `****`＝同 PnP；PnP `****`＝不管）；System 填了就只在那个版本套用（接口 285） |
| `fork_ipprice` | Label Prop SubType Cost Items Kind Amount Base CL Spell | 物品属性照 3.5 DMG 估市价（需求 132，C# `ItemPricing`）。**引擎自带一份**（`ItemPricing.BuiltInText`），放了同名 2da 就整张取代。一种属性第一个对得上的行算：Prop＝itempropdef 行；SubType、Cost＝子类型、费用表值（`\|` 任一，`****` 任何）；Items＝`weapon` `ammo` `armor` `shield` `other`、baseitems 行号或 `****`；Kind：`plus`（Amount `****`＝强化值本身，多条取最高；有数＝特殊能力的等效加值）、`plusper`（等效加值＝floor(Amount×v)）、`gold`、`goldper`（Amount×v）、`square`（Amount×v²）、`slot`（Amount×环²，0 环当 ½）、`spell`（iprp_spells 照次数表）、`factor`（总价×Amount，使用限制）、`free`；v＝属性的值（费用表 Value 或 Amount 栏，没有就是费用表值）减 Base；CL＝最低施法者等级；Spell＝需要的法术，`;` 全要、`\|` 任一，spells.2da 行号或 Label |

原版表里加的栏：`racialtypes` 的 ForkSubtype（亚种 `Fire;Cold`）、ForkNoHead（1＝没头，`appearance` 也有这栏）、ForkNoHands（1＝没有手，见变量 OW_NO_HANDS）、ForkRaceKin、ForkSource、ForkSpeed、ForkSwim、ForkPnpSwim、ForkWaterDays、ForkSeaDays、ForkDarkvision、ForkLowLight、ForkPnpLowLight、ForkBlindsight、ForkPnpBlindWater、ForkPnpBreath、ForkPnpDry、ForkPnpDryDays、ForkPnpAltitude、ForkPnpPowerPoints（天生灵能点）、ForkPsionic（1＝灵能生物）、ForkPnpColdSave、ForkPnpHeatSave、ForkTorchLight、ForkClassSkills、ForkPnpFavored、ForkPnpFavored2（第二个天赋职业，`classes` 行号；两个都不计多职业惩罚）、ForkPnpClimb、ForkPnpReach、ForkPnpSeeEthereal、ForkPnpNoBreath、ForkPnpColdProt、ForkPnpHeatProt、ForkPnpType、ForkPnpLA（PnP 的等级调整，见 Get2DAString 那节）、ForkLangAuto、ForkLangBonus（`fork_language` 行号如 `0;18`；ForkLangBonus 写 `*`＝非秘密语言任选）、ForkLangClassSkill、ForkPnp＋属性＋Adjust；`feat` 的 ForkAllFeats、OW_RulesOnly（`PNP`／`CLASSIC`＝只有这套规则能选，见变量表）、ForkMinManifester（要求的显能者等级，PnP，见 Psionics 那节）、ForkTrack（1＝算「追踪」专长，见追踪那节与 ApiLevel 104）、ForkExclusive（组名，如 `Heritage`：同组专长一个角色最多一个；只挡这些专长本身，以它们为先决的专长照常，ApiLevel 500）、ForkCreatureType（专长只给这些生物类型：`Dragon` 或 `Dragon;MagicalBeast`，类型名同 `fork_creaturetype` 的 Type；看职业／专长改过的类型）；职业先决表（`cls_pres_*`）的新 ReqType：ALIGNMENT（ReqParam1＝允许的阵营 `LG;NG`，或九格位元 LG LN LE NG N NE CG CN CE＝1 2 4 … 256；原版 ALIGN 照旧不挡）、DR（ReqParam1＝减免量，ReqParam2＝要挡得住的武器强度，0＝“/魔法”；算真龙、怪物职业、穿戴、永久效果与 `fork_feat_gift` 的 DR）、ABILITY（ReqParam1＝属性 0–5 力敏体智感魅，ReqParam2＝最低原始值）；来源书 ForkBook。`appearance` 的 ForkIncorporeal（1＝虚体）、ForkWeight（体重，磅，需求 596）；`classes` 的 ForkPnpPreReq、ForkPnpAlignRestrict、ForkPnpAlignRstrctType（PnP 的先决表与阵营限制，见「职业先决表与阵营分 PnP／经典」那节）、ForkPnpBonusFeats（PnP 的奖励专长表，见「职业奖励专长表分 PnP／经典」那节）。`baseitems` 的 ForkMaterial（这类物品预设的材质名，见 OW_MATERIAL）。
原版表里加的栏：`racialtypes` 的 ForkSubtype（亚种 `Fire;Cold`）、ForkNoHead（1＝没头，`appearance` 也有这栏）、ForkNoHands（1＝没有手，见变量 OW_NO_HANDS）、ForkRaceKin、ForkSource、ForkSpeed、ForkSwim、ForkPnpSwim、ForkWaterDays、ForkSeaDays、ForkDarkvision、ForkLowLight、ForkPnpLowLight、ForkBlindsight、ForkPnpBlindWater、ForkPnpBreath、ForkPnpDry、ForkPnpDryDays、ForkPnpAltitude、ForkPnpPowerPoints（天生灵能点）、ForkPsionic（1＝灵能生物）、ForkPnpColdSave、ForkPnpHeatSave、ForkTorchLight、ForkClassSkills、ForkPnpFavored、ForkPnpFavored2（第二个天赋职业，`classes` 行号；两个都不计多职业惩罚）、ForkPnpClimb、ForkPnpReach、ForkPnpSeeEthereal、ForkPnpNoBreath、ForkPnpColdProt、ForkPnpHeatProt、ForkPnpType、ForkPnpLA（PnP 的等级调整，见 Get2DAString 那节）、ForkLangAuto、ForkLangBonus（`fork_language` 行号如 `0;18`；ForkLangBonus 写 `*`＝非秘密语言任选）、ForkLangClassSkill、ForkPnp＋属性＋Adjust；`feat` 的 ForkAllFeats、ForkCountsAs、ForkReqPower（见「专长算作别的专长」那节）、OW_RulesOnly（`PNP`／`CLASSIC`＝只有这套规则能选，见变量表）、ForkMinManifester（要求的显能者等级，PnP，见 Psionics 那节）、ForkTrack（1＝算「追踪」专长，见追踪那节与 ApiLevel 104）、ForkCreatureType（专长只给这些生物类型：`Dragon` 或 `Dragon;MagicalBeast`，类型名同 `fork_creaturetype` 的 Type；看职业／专长改过的类型）；职业先决表（`cls_pres_*`）的新 ReqType：ALIGNMENT（ReqParam1＝允许的阵营 `LG;NG`，或九格位元 LG LN LE NG N NE CG CN CE＝1 2 4 … 256；原版 ALIGN 照旧不挡）、DR（ReqParam1＝减免量，ReqParam2＝要挡得住的武器强度，0＝“/魔法”；算真龙、怪物职业、穿戴、永久效果与 `fork_feat_gift` 的 DR）、ABILITY（ReqParam1＝属性 0–5 力敏体智感魅，ReqParam2＝最低原始值）；来源书 ForkBook。`appearance` 的 ForkIncorporeal（1＝虚体）；`classes` 的 ForkPnpPreReq、ForkPnpAlignRestrict、ForkPnpAlignRstrctType（PnP 的先决表与阵营限制，见「职业先决表与阵营分 PnP／经典」那节）、ForkPnpBonusFeats（PnP 的奖励专长表，见「职业奖励专长表分 PnP／经典」那节）。`baseitems` 的 ForkMaterial（这类物品预设的材质名，见 OW_MATERIAL）。
原版表里加的栏：`racialtypes` 的 ForkSubtype（亚种 `Fire;Cold`）、ForkNoHead（1＝没头，`appearance` 也有这栏）、ForkNoHands（1＝没有手，见变量 OW_NO_HANDS）、ForkRaceKin、ForkSource、ForkSpeed、ForkSwim、ForkPnpSwim、ForkWaterDays、ForkSeaDays、ForkDarkvision、ForkLowLight、ForkPnpLowLight、ForkBlindsight、ForkPnpBlindWater、ForkPnpBreath、ForkPnpDry、ForkPnpDryDays、ForkPnpAltitude、ForkPnpPowerPoints（天生灵能点）、ForkPsionic（1＝灵能生物）、ForkPnpColdSave、ForkPnpHeatSave、ForkTorchLight、ForkClassSkills、ForkPnpFavored、ForkPnpFavored2（第二个天赋职业，`classes` 行号；两个都不计多职业惩罚）、ForkPnpClimb、ForkPnpReach、ForkPnpSeeEthereal、ForkPnpNoBreath、ForkPnpColdProt、ForkPnpHeatProt、ForkPnpType、ForkPnpLA（PnP 的等级调整，见 Get2DAString 那节）、ForkLangAuto、ForkLangBonus（`fork_language` 行号如 `0;18`；ForkLangBonus 写 `*`＝非秘密语言任选）、ForkLangClassSkill、ForkPnp＋属性＋Adjust；`feat` 的 ForkAllFeats、ForkCountsAs、ForkReqPower（见「专长算作别的专长」那节）、ForkPerformConcentration（1＝专注可改掷表演，PnP，ApiLevel 721）、OW_RulesOnly（`PNP`／`CLASSIC`＝只有这套规则能选，见变量表）、ForkMinManifester（要求的显能者等级，PnP，见 Psionics 那节）、ForkTrack（1＝算「追踪」专长，见追踪那节与 ApiLevel 104）、ForkCreatureType（专长只给这些生物类型：`Dragon` 或 `Dragon;MagicalBeast`，类型名同 `fork_creaturetype` 的 Type；看职业／专长改过的类型）；职业先决表（`cls_pres_*`）的新 ReqType：ALIGNMENT（ReqParam1＝允许的阵营 `LG;NG`，或九格位元 LG LN LE NG N NE CG CN CE＝1 2 4 … 256；原版 ALIGN 照旧不挡）、DR（ReqParam1＝减免量，ReqParam2＝要挡得住的武器强度，0＝“/魔法”；算真龙、怪物职业、穿戴、永久效果与 `fork_feat_gift` 的 DR）、ABILITY（ReqParam1＝属性 0–5 力敏体智感魅，ReqParam2＝最低原始值）；来源书 ForkBook。`appearance` 的 ForkIncorporeal（1＝虚体）；`classes` 的 ForkPnpPreReq、ForkPnpAlignRestrict、ForkPnpAlignRstrctType（PnP 的先决表与阵营限制，见「职业先决表与阵营分 PnP／经典」那节）、ForkPnpBonusFeats（PnP 的奖励专长表，见「职业奖励专长表分 PnP／经典」那节）。`baseitems` 的 ForkMaterial（这类物品预设的材质名，见 OW_MATERIAL）。

原版表里加的栏（需求 20，**客户端读**，两种规则都用）：`appearance` 的 ForkKeepBody（1＝部件式外观保留骨架模型自己的身体网格，再把部件装上去；没填＝照旧整个换成部件，适合半人马、蛇尾这类下半身是骨架自带的）、ForkHideParts（不画的部件，`;` 或空格分隔：head neck chest pelvis belt shor shol bicepr bicepl forer forel handr handl legr legl shinr shinl footr footl，另有组名 legs（大腿小腿四个）、feet、arms（肩、上臂、前臂六个）、hands；不认得的名字略过）、ForkOwnParts（需求 310，写法同 ForkHideParts，例如 `feet;shinr;shinl`：这些部位永远画角色自己的身体部件号，穿什么衣甲都不被衣甲部件盖掉，适合只靠腿脚部件表现的爪脚、羽腿；长袍照 `parts_robe` 隐藏，ForkHideParts 里列的仍然不画）。`appearance` 的 ForkPartGender（需求 275、283，`m` 或 `f`：部件式外观不论角色性别都用这个性别的骨架、部件、斗篷、长袍与头盔缩放，创角的头部清单也列这个性别的；角色性别、对话与其他规则不变；没填＝照角色性别。`fork_race_heads` 的限制仍按角色性别查。填了这栏的列视为部件不全的素材包：护甲部件号缺模型时先用生物自己的身体部件号、再用 001（没填的列照旧只退回 001）；这个外观没有穿的那件长袍模型时，`parts_robe` 不藏任何部件）。

原版表里加的栏：`classes` 的 ForkGraftFast（到这一级起移植体每 1000 金币只要一小时）；`racialtypes` 的 ForkNullCone、ForkNullConeFeet（主眼的反魔法锥：种类与长度）、ForkRaceKin、ForkSource、ForkSpeed、ForkSwim、ForkPnpSwim、ForkWaterDays、ForkSeaDays、ForkDarkvision、ForkLowLight、ForkPnpLowLight、ForkBlindsight、ForkPnpBlindWater、ForkPnpBreath、ForkPnpDry、ForkPnpDryDays、ForkPnpAltitude、ForkPnpPowerPoints（天生灵能点）、ForkPsionic（1＝灵能生物）、ForkPnpColdSave、ForkPnpHeatSave、ForkTorchLight、ForkClassSkills、ForkPnpFavored、ForkPnp＋属性＋Adjust；`feat` 的 ForkAllFeats；来源书 ForkBook。`classes` 的 ForkSpellSwap（升级换已知法术）、ForkCastAdvance（`1` 每级只加一个施法职业，`2` 奥术神术各加一个）、ForkDomainList（领域当法术表）、ForkSpellbookSpont（法术书职业自发施法）、ForkBookFirst（1 级法术书的 1 环数）、ForkCasterOthers（加上其他职业的施法者等级÷N）、ForkStalkCast（用法术柄施法）、ForkNoCentralEye（主眼已献出）、ForkArcaneHands（奥法之手）、ForkAtWill（已知法术随意施放，不占法术位）、ForkCompToXP（材料成分改付金额÷N 的经验）；`doortypes`、`genericdoors` 的 ForkDetectBlock（关着时挡侦测类法术）。

客户端自带的小图标（需求 336，**客户端读**，两种规则都用）：2DA 给的图标名（`feat` 的 ICON 等，凡是客户端按 resref 取贴图的地方）在游戏资源与 hak 里都找不到时，名字是 `tm_`／`tmc_` 开头的就改读客户端自带的 PNG：`Assets/ui/template/<名>.png`（不进 hak）；还找不到就照旧（文字或预设图）。游戏资源里有同名贴图时用游戏资源。
- 两套：`tm_<代号>` 单色剪影、`tmc_<代号>` 彩色。2DA 填哪一套都行，显示哪套看玩家设定「彩色小图标」（选项 → 界面；与需求 55 的状态图标同一个设定，默认剪影）；缺彩色退剪影，缺剪影退彩色。改设定后下次画图标就换。
- 尺寸：`<名>.png` 32×32；`<名>_s.png` 16×16 简化形（画在 20 像素以下时用）；`<名>_l.png` 64×64（画在 48 像素以上时用）；缺哪个尺寸退 32×32。2DA 只填不带尺寸的名字。按 resref 取贴图的地方都拿 32×32；知道画多大的介面用 C# `UI.Kit.PackIcons.Get(名, 像素)`。
- 建角「模版」步骤（W007）：`PackIcons.Template(代号, 像素)`＝`tm_<代号>`，代号 celestial、fiendish、halfcelestial、halffiend、halfdragon、lycan、vampire。
- 试新图不用重建：放在 `<OpenWinter.exe 所在资料夹>/ui/template/<名>.png` 的优先于内建的（启动后第一次读到的会留着，换图要重开）。
- 现有用法：模版天生武器专长 ICON 填 `tm_claws`、`tm_bite`、`tm_slam`。

## 原生法术处理器能用的函数（需求 621）

不是脚本函数，是 C# 里登记法术用的。登记：`ForkNativeSpells.Register("系统代码", n => { …; return true; }, 法术号1, 法术号2)`（`Unregister` 取消，`Has(法术号)` 查）。该系统的新版开着（`ForkSystems.On`）而且只在 PnP 规则下，`SpellSystem.RunImpactScript` 在跑脚本前把施放交给处理器：返回 true 表示处理完，不再跑脚本；返回 false 就照旧跑原脚本（所以没做完的法术可以退回 PRC）。处理器造出的效果、伤害都走正常的效果系统，所以持续（Persist）、延长（Extend）、扩大（Widen）、斩击（Smite）、ForkTraces 都照常生效。

`NativeSpell`（处理器的参数）：

| 成员 | 说明 |
|---|---|
| `World`、`Caster`、`Info`、`Meta` | 世界、施法者、`SpellCastInfo`、超魔位（`ForkMetaMagic`） |
| `SpellId`、`CasterLevel`、`Dc` | 法术号、施法者等级、豁免难度（同脚本里的 `GetSpellSaveDC`，含 PRC 难度调整） |
| `Target`、`TargetLocation`、`Targets()` | 第一目标／目标位置／第一目标加施法者另选的额外目标 |
| `Hostile(o)` | o 是施法者的敌人 |
| `Resisted(o)` | 法术抗力、免疫、护罩、法术斗篷：true 表示对 o 无效（会发提示，同 `ResistSpell`） |
| `Save(o, 豁免, 类型, dc)` | 豁免检定：0 失败、1 成功、2 免疫。豁免用 `NativeSpell.Fortitude`／`Reflex`／`Will`；类型为 `SAVING_THROW_TYPE_*` |
| `Touch(o, 远程)` | 接触攻击：0 未中、1 命中、2 重击 |
| `Damage(o, 点数, 伤害类型, 威力)` | 走完整伤害流程（抗性、免疫、减免）；返回实际伤害 |
| `Burst(半径)` | 以目标位置为中心的爆（球形），扩大（Widen）加倍 |
| `Cone(长度)`、`Line(长度)` | 从施法者朝目标位置的锥形、线形（法术圆柱）；塑形（Sculpt）、扩大、平面层、钻地掩体都照脚本里 `GetFirstObjectInShape` 同样处理 |
| `Creatures(形状, 大小, 位置, 起点)` | 以上的通用版 |
| `Chain(再几个, 距离)` | 第一目标加最多「再几个」个离第一目标不超过「距离」米的生物，由近到远，不重复 |

`NativeSpell.PreCast()`：处理器调用前引擎已经先跑过模块施法钩子（见 ApiLevel 332）；处理器里再施一个法术时可手动再跑一次，返回 false＝被钩子拦下。`ImpactScript` 为空（`****`）的法术，只要登记了处理器，也会交给处理器。

## 引擎代码接口（C#）

不是脚本接口，给引擎内别的工程（编辑器、工具）用；测试不检查这一节。

| 接口 | 用途 |
|---|---|
| `Rules.IAgeRules`、`ForkAgeRules.Of(world)`、`AgeInfo`、`ForkAgeRules.Raise(w, c, 事件, 原段, 新段)` | 年龄脚本函数问的契约（需求 157）。年龄系统写一个实现 `IAgeRules` 的世界系统（`Info`、`AgeBy`、`SetAgeless`），引擎自动找到；没有时 `ForkAgeRules.Bare` 只改岁数、年龄段回 −1、`SetAgeless` 只写变量。年龄系统在生物跨年龄段或寿终时叫 `ForkAgeRules.Raise`：模组字符串变量 `OW_AGE_SCRIPT` 指的脚本在该生物身上跑，期间生物带 `OW_AGE_EVENT`（1 跨段、2 寿终）、`OW_AGE_FROM`、`OW_AGE_TO`，跑完清掉。结果与位常数在 `ForkAgeRules`（`Done`、`Refused`、`NotApplicable`；`NoPenalties`、`NoAgeDeath`、`NoMagicalAgeing`；`CategoryChanged`、`DiedOfAge`）。限制：年龄规则本身（G7 的 `ForkAging`）还没并进来，接上之前函数只有 Bare 的答案。 |
| `Rules.IPlaneRules`、`ForkPlaneRules.Of(world)`、`PlaneDestination` | 位面脚本函数问的契约（需求 147、148）。位面系统写一个实现 `IPlaneRules` 的世界系统（`IWorldSystem`，构造函数收 `World`），引擎自动找到；没有时 `ForkPlaneRules.Bare` 只照 `OW_PLANE`／`OW_HOME_PLANE` 回答：没有特性、没有入口、`Travel` 回 -1。结果与旗标常数在 `ForkPlaneRules`（`Done`、`NoSuchPlane`、`Blocked`、`Unwilling`、`BadArgument`；`Precise`、`WithPlayers`、`IgnoreAnchor`） |
| `Rules.ForkPlaneSystem` | 位面系统本身（G8）：随世界自动建立，脚本的位面函数都问它。`OW_PlaneTrait`／`OW_PlaneTraitOf` 的特性编号与值：1 种类（0 物质、1 过渡、2 内层、3 外层、4 半位面）；2 重力（0 正常、1 重、2 轻、3 无、4 客观指向、5 主观指向）；3 时间（0 正常、1 流速不同、2 不稳定、3 静滞）；4 可变性（0 允许变动、1 高度变动、2 魔力变动、3 神力变动、4 静止、5 有知觉）；5 元素主导（0 无、1 气、2 土、3 火、4 水、5 混合、6 散乱（混沌海：每 12 米每轮随机四元素之一）、7 寒冷（巴托凯尼亚层，每轮 3d10 寒冷））；6 能量主导（0 无、1 弱正、2 强正、3 弱负、4 强负、5 混合）；7 善恶、8 守序混乱（0 无、1 弱善／弱守序、2 强善／强守序、3 弱恶／弱混乱、4 强恶／强混乱、5 弱中立、6 强中立）；9 魔法（0 正常、1 狂乱、2 死魔、3 限制）。资料表写了别的值、或编号不在这里＝不知道。“去哪里”清单＝模组有区域或能插入区域的位面，加上只有区域标着的位面（如游戏中造出的半位面），不含所在位面。引擎代码要一块区域的特性（区域自己的 `OW_PLANE_<特性>` 优先，可写单字或编号，没有才看位面）用 `ForkPlaneSystem.TraitOf(w, area, 编号)`；重力专用 `ForkPlanes.GravityCode(w, area)`，不认得当 0（G1 重力系统用） |
| `Text.Encode(string, TextMode)` | 字符串写成字节。`Auto`（默认）：读得出是译文的整串写 UTF-8，否则同 `Mixed`；`Mixed`：能放进 Windows-1252 的字符写单字节、其余写 UTF-8（旧写法）；`Utf8`、`Gbk`、`Big5`、`Windows1252`：整串按该编码，编码里没有的字符写成 `?`。颜色码 `<cRGB>` 的三个字节在各模式下都照原样。GFF 的 `ExoString`、`LocString` 用 `Auto` 写。 |
| `Rules.ForkRaceLooks.PartGender(appearance, row, gender)`、`ResMan.AddOptionalContent`、`Resources.RenamedParts(来源, "y:q")` | 部件式外观实际用哪个性别的部件（'m'／'f'，需求 275）；套用 `fork_optional`（缺的记在 `ResMan.MissingOptional`）；把一个来源的部件资源换种族字母提供 |
| `world.Oracle`（Rules.Oracle）、OracleResult、OracleAnswer | 需求 496：神谕掷骰，Ask(可能性, 在场的人, 显示)、Likelihoods、Label(可能性)。见版本 201。 |
| `ForkEncounterBudget.Budget` `EncounterLevel` `WealthCap` `TreasureCap` `PartyAdjust`、`EncounterBudget.Classify` | 需求 497：公平三道关的查询。见版本 202。 |
| `CombatSystem.GrappleReplaced` | PnP 且 `fork_maneuver` 有 Grapple 列：擒抱由引擎的新系统处理 |
| `CombatSystem.GrappleAttempt(c, target, penalty, swing, grab)`、`ImprovedGrab(attacker, target, weapon)`、`GrabOptions` | 发起擒抱（接触、借机、对抗检定、伤害）；怪物命中后的抓取。`GrabOptions`：NoTouch、NoAoo、HoldOnly、Bonus、SmallerBy、Weapon、Constrict 三栏 |
| `CombatSystem.SpecialAttack(c, label, toward)`、`SpecialAttackByFeat`、`SpecialAttackRowOfFeat`、`KeepsBreath`、`GrappleBreath(c, dc)`；`ForkRaceEnergy.Percent(w, o, damageType)` | 编号 403：区域特殊攻击（碾压、扫尾）、擒抱中还能不能吐息、种族能量免疫；`OpenWinter.SpecialAttack`、`GrappleBreath` 的本体 |
| `CombatSystem.InGrapple` `IsGrappling` `GrapplingWith` `GrapplePartners` `IsPinned` `PinnedBy` `Pinning` `GrappleBonus` `GrappleRefusal` | 查询：是否在擒抱中、跟谁、被谁压制、擒抱加值、为什么不能抓 |
| `CombatSystem.ChooseGrapple(c, GrappleOption, spot, target)`、`GrappleChoice`、`GrappleAct`、`GrappleEscape`、`EndGrapple`、`ReleaseGrapple` | 选这一轮各次攻击要做的事（伤害、武器攻击、挣脱、压制、解压制、移动、用对方武器、拔武器、放开、自动）；立刻做一次；结束擒抱 |
| `CombatSystem.GrappleBegan` `GrapplePinned` `GrappleEnded` | C# 事件；对应的脚本事件在 `接口需求.md` 第 14 项，由 J 线做 |
| `CombatSystem.GrappleBeginning`（回 true＝不让抓）、`GrappleEscaped(holder, escaper, pinOnly)` | C# 事件：擒抱成立前可挡、靠检定挣脱 |
| `CombatSystem.Maneuver(action, c, target, bonus, options)`、`GrappleStateOf(c)` | `OpenWinter.CombatManeuver`、`GrappleState` 的本体；回传常数 `ManeuverOldEngine` 等 |
| `CombatSystem.GrappleBonus(c, escaping, resisting, foe)`、`ImprovedGrab(attacker, target, weapon, hit)`、`GrabHitKind` | 擒抱加值多看对手（体型条件）；命中种类 `HitNatural`／`HitUnarmed`／`HitLight`／`HitOneHanded` |
| `ForkWeapons.ReachFeet` `ExtraReach` `ReachOnly` `NoThreat` `ProvokesLikeAShot` `MeleeInHand` `ReloadCost` | `fork_weaponuse` 新栏位的读法：长兵器触及、鞭、手上可用来威胁的近战武器（一手手弩一手剑时是剑）、装填动作 |
| `CombatSystem.NeedsReload(c, weapon)`、`MarkLoaded(c)` | 手上的弩是否要先装填；脚本或别的系统替它装好 |
| `WeaponAbilities.Of(world, 职业栏, 旧表)`、`WeaponAbilities.Set`（`HasFlag` `Cost` `HitScripts` `Plan` `Row`）、`WeaponAbilities.Fits` `Property` | 读 `fork_weapability` 的共用层：剑圣已改用它；魂弓并进来后只要把读表改成 `WeaponAbilities.Of(w, "Soulbow", "fork_soulbow")` |
| `CreatureCombatRules.Critical` | PnP：射击时弹药上的锐锋（物品属性 Keen）也让重击范围加倍（灵能锐锋术对箭矢）；与武器的锐锋、精通重击不叠加照旧 |
| `CreatureCombatRules.FlanksByPosition(攻击者, 目标)`、`ForkFlanking.Flanks` | PnP 夹击的位置判断；`OW_FLANK_SPOT`、`OW_NO_FLANK`、精通直觉闪避之后再看 |
| `CombatSystem.Feint(佯攻者, 目标, 取10?)`、`FeintPenalty`、`SenseMotive`、`FeintCost` | PnP 佯攻：掷检定、告诉双方、成功写 `OW_FEINT_BY`；不能佯攻时 `FeintPenalty` 回 null |
| `ForkNextAttack.Fits`、`ForkNextAttack.Spend` | 只给下一次攻击的加值（`OW_NEXT_ATTACK`）：算不算、打完移除 |
| `ForkShooting.RangeMultiplier` `IgnoresMeleePenalty` `IgnoresCover` `IgnoresConcealment` `IntoMeleePenalty` `CoverOf` `CoverArmor` | 射击的共用规则：增量倍数、射进近战、掩蔽（墙角 +4、中间隔着生物 +4 软掩蔽）。职业自己的规则接在这里，不另写一套 |
| `SkillSystem.SpotSizeBetween`、`GrappleSystem.SizeModifier` | 体型修正含超巨型（6）、巨像型（7）：擒抱 +12／+16，侦察每差一级 4 |
| `Text.Detect(bytes)` | 判定字节的写法：`Ascii`、`Utf8`（整串合法 UTF-8）、`Mixed`（UTF-8 字符夹着零散字节：旧的混合写法，或双字节编码）、`SingleByte`（没有 UTF-8 字符）。分不出 GBK 与 Big5。 |
| `ClassPanels.Describe(World, Creature)`、`ClassPanels.Wire(World, Creature)` | 职业能力面板：把角色各职业要给玩家看的状态（只读本地变量与专长次数，不改世界）整理成几组列。列有六种：`text`、`bar`（当前／上限）、`timer`（`until` 是结束的世界时间，客户端自己倒数）、`toggle`、`action`（`feat`、`sub` 是按下时使用的专长与子选项，`disabled` 是不能用的原因）、`list`。`label`、`value`、`disabled`、`items` 是英文键，客户端查 `cn.tsv`；`args` 填 `{0}`、`{1}`，原样显示。`Wire` 给出 `{ time, groups: [{ id, title, rows }] }`。新职业只往 `ClassPanels.Sources` 加一个函数。送到客户端：客户端送 `class-panel` 请求后，`ClassPanelFeed` 立刻送一次 `class-panel` 通知（`ClassPanels.NotifyKind`，内容同 `Wire`），之后约每秒比对，组有变才再送；客户端在认得角色时（动作条载入时）请求一次。状态通道 `ForkStatus` 的列还没有文字参数、清单逐行物件与指定目标（接口需求 247），等 J 加上后面板改成它的来源。剑圣力量激涌的难度照 `zh_cl_ks_surge` 在第一次成功 24 游戏小时后归回 15（`ZH_KS_SURGE_AT`）。 已有的来源：龙之邻、超魔咒使、突发超魔、战之歌者、异种武器大师、熊战士、转位者、剑圣、神圣驱魔师、彩虹侍者、冷静观察者、底栖魔鱼专家、盗法者、灵刃、魂弓、亡者猎人、法师杀手、龙裔升华者、奥术大祭司、叠加等级（`fork_stack`，秘法圣秘师等）（`ClassPanels.*.cs`）。`action` 列可带 `arg`：按下时 use-feat 带这个数值，引擎写进 `OW_UI_ARG`（战之歌者的无反顾 -1／+1／最高／不用，送想要的点数＋1；剑圣独门兵器 1 主手、3 徒手、4 起天生武器（左、右、咬的顺序，同种算一个，跳过 PRC 的 prc_unarmed_ 物品，同 `KensaiRules.PrcUnarmed`，改为 internal 供面板用）、2 不用（引擎没有副手独门兵器）；龙之邻交谈选项：心灵连结 27083，arg＝选项号＋1，`zh_cl_dk_link` 转成 `ZH_DK_CHOICE`；脚本 `zh_cl_wc_rview`、`zh_cl_ks_sign`、`zh_cl_dk_link` 读它）。状态通道 `status` 由客户端 `StatusStrip` 接：没有 group 的列画在目标框下的小状态列（两种界面都看得到），有 group 的列并进职业面板成为额外的组（`ClassPanelWindow.SetStatusGroups`）；按下送 use-feat（带 `arg`、照 `target` 瞄准）或 `status-act`。客户端用“Class abilities”键（默认 K）或动作条书本钮打开。进游戏后面板第一次有内容时跳 `ClassPanelNotice` 提示，勾了“以后不再提醒”才不再跳（`Gameplay.HideClassPanelNotice`）。法术书资料多一个 `stolen`（盗法者手上的窃得法术：`feat`、`canCast`、`spells[]` 含 `sub`），法术书多一页，格子拖到动作栏是 `feat` 格子，`sub` 为 `StolenSlots.BySpell`（0x38000000）＋法术号，只在客户端用：按下时 `AbilityBook.StolenFor` 找手上同一法术的那一份，送它真正的 sub（`client/Gameplay/Logic/StolenSlots.cs`）。法术书资料多一个 `arm`（`ClassPanels.ArmMetamagic`：`sudden[]` 含 `feat`、`bit`、`on`、`left`，`instant[]` 含 `choices[].sub`，以及 `instantSub`；`ClassPanels.ArmSignature` 并入签名），法术格拖到动作栏时带 `arg`＝`arm:s<专长>,i<专长>/<sub>`，按下时先送没备好的 use-feat 再施放（`client/Gameplay/Logic/ArmSlots.cs`）。abilities 的每个专长多 `on`、`state`、`stateArgs`（`ClassPanels.FeatState`：战歌、突发超魔、疾风连击、另一端、绊摔丢武器、熊形态、力量激涌），动作栏格子据此亮起并在提示写现况。面板列多一个 `objects`（`list` 列每项对应的物件号，0＝不能点），客户端点了用 `HudState.Select` 选中（底栖魔鱼专家的奴隶）。`action` 列可带 `target`（物件号）：按下直接对它送 use-feat，有子选项就先问（超魔咒使的合作超魔借给相邻盟友、夺取法术对 30 尺内别人的召唤物；`ForkIncantatrix.Adjacent`、`SnatchRange`、`BestCasterLevel`、`AreaReach` 改为 internal 供面板用）。`action` 列也可带 `at`（[x,y,z]）：按下对那个位置送 use-feat（超魔效果套到地上的持续区域）。面板的 `toggle`、`action` 列可拖到快捷栏（`ClassPanelWindow.SlotFor`）：`dragSub` 是格子要记的子选项（盗法者按法术号记），`noDrag` 表示这一列不能拖。格子仍是 `feat` 类：`arg` 为 `panel`（按下时照面板当前那一列处理）或 `arg:<数值>`（直接带数值使用），只在客户端解释；`feat` 格的 `sub` 现在可超过 65535，会随角色保存。窗口缩放：现代界面的 `UiTheme.Window.Create` 一律在标题栏加－／＋（不要的窗口覆写 `CanZoom` 为 false）；经典界面 `ClassicWindow` 用 Ctrl＋滚轮（`Zoom`、`ZoomScale`）；两者记在 ui-layout.json，`UiLayout.ResetAll` 一并还原。 |
| `Gff.Read(bytes)` | 读 GFF。结构的字段索引有两种写法：标准的字节位移，和部分第三方工具写的“第几项”（Shadowlords 1–5 的 `module.ifo`）；读之前按“每个字段恰好被指到一次”判别，只有“第几项”的读法明确更好时才用它，标准文件的结果不变。短于 56 字节读成空结构、不看版本、不认得的字段类型读成 0。 |
| `Gff.ReadStrict(bytes, out GffInfo)` | 同上，但遇到这些就抛 `InvalidDataException`：短于 56 字节、版本不是 `V3.2`、表头六张表有哪张超出文件、没有根结构、字段类型不认得。`GffInfo`：`FileType`、`Version`、`EntryIndexed`（字段索引是“第几项”那种）。`Gff.Write` 一律写标准格式。 |
| `World.ActGates`（`Add` / `Remove` 一个 `Func<GameObject, ActHold>`） | 行动闸：让单个对象这一步不行动。每个世界步开头对每个对象问一次所有的闸，结果取并集。`ActHold.Hold`：不移动（路径保留）、动作队列不跑（队列保留，`ClearAllActions`、新动作照常能改它）、战斗轮不走也不出手；被打、受伤、死亡照常结算，心跳以外的事件照常。`ActHold.Heartbeat`：心跳不发，放开后那一步补发一次。被 `Hold` 的时间不计入它自己的时限：动作等待用 `World.ActionGameTime`（在它行动时已减去被停的秒数；别处要用 `World.ActionClock(o)`），它的战斗计时（轮起点、施法轮、防御轮、敌对时限、每轮次数）跟着顺延。`ActGates.Held(o)` 是累计被停秒数，`Now(o)` 是这一步的结果。没有登记闸时行为不变。存档只留各对象累计被停的秒数，不留闸本身（闸是代码）：读档后 `Count` 为 0，登记的一方要自己再 `Add` 一次（`Asks(闸)` 查自己的闸还在不在）。`ActHold.Commands`：以它为执行者的延迟命令、指派命令（`DelayCommand`、`AssignCommand`）不跑，被停多久就晚多久到期，先后次序不变，照常留在存档的命令队列里；`ActHold.Requests`：它的玩家发来的会立刻做事的请求（换装、丢弃、拾取、使用物品／专长／技能、施法、交易、休息、升级等，名单 `ClientRequests.ActsAtOnce`）一律拒绝并给一行 `ClientRequests.StoppedMessage`，只查资料的请求照常；`ActHold.Everything` ＝ 四个旗标全开（时间停止）。未涵盖：别的对象的脚本直接对被停者做的事、对话进行中的选项。未涵盖：以“最近 6 秒内”判定的冲锋、冲越、协助他人、五尺步记录仍按世界时间过期。 |
| `CombatSystem.CombatEntered(who, foe)` / `CombatLeft(who)` | 事件：生物进入战斗（`GetIsInCombat` 变真）与脱离战斗。`foe` 是已知的对手：攻击目标、打它的人、有害法术或脚本伤害的另一方；不知道时为 null。已在战斗中的生物换了新对手不会再发（要逐次的用 `AttackResolved`）。 |
| `CombatSystem.RoundDriver`、`BeginRound(c)`、`EndRound(c)` | 轮边界交给外部：`RoundDriver` 是 `Func<Creature, bool>`，回 true 的生物不再由 6 秒时钟结束、重开轮；每轮次数（借机、招架、顺势斩等）与 `TurnEconomy.NewRound` 只在 `BeginRound` 刷新，`OnEndCombatRound` 只在 `EndRound` 执行（同时丢掉没打完的攻击、结束施法轮）。有攻击指令时，进入触及范围仍会排一轮攻击并打完，下一次 `BeginRound` 之前不会再排第二轮；轮间绕步不走。null 或回 false：照原来的计时。 |
| `SpellSystem.SpellLanded`（`event Action<GameObject, uint, int, bool>`：目标、施法者、法术号、有害） | 法术的 EventSpellCastAt 送到目标时发一次（目标的 OnSpellCastAt 脚本之前，`GetLastSpellCastAt` 已设好）；不论有没有脚本。PRC 脚本不用改就能让引擎系统知道某法术落在谁身上（医疗术解脱水等）。 |
| `ForkExtraCasterLevels.Providers`（`List<Func<World, Creature, int, int>>`：世界、生物、职业 → 加几级） | 职业等级与进阶职业之外的施法者等级（真龙按年龄的术士施法由引擎自己加，见 fork_castshift）。算进 `CreatureRules.CasterLevel`（每日法术位、法术的施法者等级）、已知法术表的那一列、法术脚本执行中 PRC 的施法者等级；有这种等级的玩家升级时已知法术补到表上的总数。生物要有那个职业至少 1 级（放法术书；纯龙用第 18 列）。 |
| `CombatSystem.SwingGate`（`Func<Creature, int, bool>?`） | 出手前的门（需求 62）：有 `RoundDriver` 的生物在一轮攻击的每一下出手前问一次，第二个参数是这一轮的第几下（从 1 起）。回 false＝这一轮不再出手，攻击指令保留，下一次 `BeginRound` 后重新从第 1 下问起。设了它之后，有驱动者的生物开始一轮攻击时引擎不再自己记标准动作（`TurnEconomy.Note`），由回答的一方记。借机攻击、顺势斩等轮外的出手不经过它。没有驱动者或没设时完全照旧。不进存档，读档后重新挂。 |
| `World.AfterAction(seconds, action, persist)`、`World.ActionTimeNow`、`World.RuleHeld` | 走动作钟的延迟（需求 61）：只是「看得到的等待」用它（挥击到落地、投射物飞行、连锁闪电的跳跃）。`RuleStep` 没设时等同 `After`（同一个队列、同样的先后）；回合制按住规则钟时改在动作钟（`Time`＋跳过的时间）上到期，所以轮到的人这一回合做的事在这一回合落地。引擎里已改用它的：攻击落地、施法投射物、物品施法的飞行、连锁法术。脚本的 `DelayCommand`：规则钟被按住时，延迟大于 0 且小于 6 秒（`ScriptHost.SeenDelayLimit`，一轮）的走动作钟，其余照旧走规则钟；没按住时完全照旧。存档只有一种计时器：存的时候把还剩的等待换算到游戏钟上。 |
| `ForkStatus`（`w.System<ForkStatus>()`）：`Add(source)`、`AddShared(source)`、`Remove`、`Tell(c, row)`、`Clear(c, id)`、`Soon(c)`、`OnAction(act, handler)`、`Rows(pc)`；`StatusRow`、`StatusKind`、`StatusSeverity` | 各新系统报玩家自身状态的唯一通道（需求 38、50、55）。`source` 是 `Func<World, Creature, IEnumerable<StatusRow>>` 的纯函数，没有就回空；客户端送过 `status` 请求后，每秒（或 `Soon` 后 0.1 秒）算一次，有变才用 `status` 通知只送本人。`AddShared` 的列是「相关的人看到同一份」（先攻条），放在通知的 `shared`，里面不能有只该本人知道的东西。`StatusRow` 栏位：`Id`（本人唯一）、`Group`＋`GroupName`（有＝收进该面板，例 `class:dragonkith`；空＝小状态列）、`Kind`（0 文字、1 数值条 `Current`／`Max`、2 倒数 `Until`＝到期的 `World.GameTime`、3 开关 `On`、4 按钮、5 清单 `Lines`）、`Icon`（图示代号）、`Severity`（0 一般、1 警告、2 危险）、`Title`、`Value`、`Detail`（悬停详情行）、`Feat`／`Sub`／`Arg`／`Target`（按下送现有的 `use-feat`；`Target` 0 无、1 生物、2 地点）、`Act`（按下改送 `status-act`，由 `OnAction` 登记的一方处理并自己检查合不合法）、`Disabled`（停用原因键）。所有文字是英文键，走 `cn.tsv`。不进存档；没送过 `status` 的客户端什么都不会收到。通知格式见 `docs/NOTIFY.md`。 需求 247：`StatusRow` 加 `TitleArgs`、`ValueArgs`（客户端翻好键再填 `{0}`…，只放数字和名字）、`Objects`（跟 `Lines` 一一对应的物件，0＝没有，点那一行就选中它）、`TargetId`（按下直接对这个物件送 `use-feat` 的 `target`，不用玩家选）、`At`（x、y、z，按下送 `use-feat` 的 `pos`；两个都给时用 `TargetId`）；`Told(c, id)` 取脚本报过的那一列。 |
| `CombatSystem.Initiative(c)` | 先攻加值：敏捷调整、先攻专长、脚本设的修正、fork 规则加的（属性检定减值、Dervish）。玩家进战斗时显示的先攻骰用的就是它。`InitiativeModifier` 是旧名，结果相同。 |
| `NssCompiler.Analyze(source, name, defs, include, mainOnly = false)` → `NssAnalysis`；`NssCompiler.EngineSymbols(defs)` | 只检查脚本、不产生 NCS（给编辑器用）。`Diagnostics`：`NssDiagnostic(File, Line, Column, Severity, Message)`，行列从 1 起、不知道时为 0，`Message` 与 `Compile` 的英文字样相同；**一次回多个错误**，按发现的先后（先读字、再语法、再类型），每条都有列（类型错误的列是出错的那个参数、运算符或语句的位置）。语法出错后从下一条语句或下一个声明接着查；同一行只留第一条；紧跟在出错行后面、只是被它带出来的那一条不报（例如字符串没收尾）。类型一个函数一个函数查，每个函数最多报它的第一条。**语法错误之后声明的东西不做类型检查**（同一个文件里在它之后的函数体与全局初值；`#include` 进来的文件有语法错误或找不到时，其余文件全部不查），免得一个笔误带出一串假错误；改掉语法错误再查就会出来。声明本身错了（结构、函数签名、全局的类型）只在声明处报一次，用到它的函数不再各报一次（那个函数的检查到用到的地方为止）。没有 `main`（或 `StartingConditional`）的文件不算错，只给一条 `Warning`（文件另有错误时这条照给，排在最后；有语法错误时不给，因为 `main` 可能只是没读到），而且文件里每个有函数体的函数都检查（`Compile` 只检查 `main` 用得到的）。`Symbols`：`NssSymbol(Name, Kind, Type, Signature, File, Line, Column, Engine, Container)`，`Kind` 为 `Function`／`Global`／`Constant`／`Struct`／`Field`／`Parameter`／`Local`；含 `#include` 进来的文件里声明的；函数有原型又有实现时位置取实现；`Container` 是参数、局部变量所属的函数或字段所属的结构；出错的语句、声明之外看到的都会回。`Includes`：`NssInclude(Name, FromFile, Line, Found)`，每条 `#include` 一笔，找不到的 `Found = false`（同时是一条错误）。`EngineSymbols` 是 `nwscript.nss` 的函数与常量（`Engine = true`，文件名 `nwscript`，有行无列），每份 `defs` 只建一次，`Analyze` 的 `Symbols` 不重复带。可在任何线程调用。`Compile` 的行为与输出不变。 |
| `Tileset.Load(rm, name)` → `Tileset?`；`Tileset.Parse(bytes, resRef)`；`rm.Tileset(name)`（`OpenWinter.Aurora.Formats`） | 把地块集 `.set` 读成有类型的数据，不依赖 NWNX 与 `Game`。`Load` 每个 `ResMan` 只解析一次（`ClearCaches`、`Dispose`、对 `.set` 设 `SetOverride` 时丢弃），没有这个文件回 `null`。`Tileset`：`ResRef`、`Name`、`Version`、`UnlocalizedName`、`DisplayNameStrRef`（没写为 -1）、`Interior`、`HasHeightTransition`、`Transition`（没写为 5）、`EnvMap`、`Border`、`Default`、`Floor`、`Grass`、`Terrains`／`Crossers`（`TilesetTerrain(Name, StrRef)`）、`PrimaryRules`（`TilesetRule(Placed, Adjacent, Changed)`，各为 `TileCorner(Terrain, Height)`）、`Tiles`（下标就是地块编号，共 `[TILES] Count` 个；`Tile(id)` 越界回 `null`；`ModelOf(id)` 回那块地块的模型名，`[TILEn]` 超出声明的个数也照读，与原版按编号取模型一致，没有回 `""`）、`Groups`（`TilesetGroup(Name, StrRef, Rows, Columns, Tiles)`，空格为 -1）、`TerrainIndex(name)`／`CrosserIndex(name)`、`Raw`（原 `Ini`，模型没带的键从这里取）。`TilesetTile`：`Id`、`Model`、`WalkMesh`、`ImageMap2D`、`Corners`（`TopLeft`／`TopRight`／`BottomLeft`／`BottomRight`）、`Edges`（`Top`／`Right`／`Bottom`／`Left`，没有为 `""`）、`Doors`（`TileDoor(Type, X, Y, Z, Orientation)`，文件算了数却没写的那扇 `Type = -1`）、`MainLight1/2`、`SourceLight1/2`、`AnimLoop1/2/3`、`Sounds`、`PathNode`、`Orientation`、`VisibilityNode`、`VisibilityOrientation`、`DoorVisibilityNode`、`DoorVisibilityOrientation`；`Rotated(orientation)` 回地块按区域的 `Tile_Orientation` 转过之后四角四边的实际位置（逆时针，每次 90°：原来在右边的转到上边，与区域加载器转模型的方向相同；上＝区域 +Y，右＝+X）。地形、过道名在文件里大小写不一致，比较请用 `Tileset.Names` 或 `TileCorner.Matches`／`TileCorners.Matches`／`TileEdges.Matches`（不分大小写）；`TileCorner.Label` 是 NWNX_Tileset 的写法（每级高度一个 `+`）。读法照 `Ini`（节名键名不分大小写、重复时取最后一个）。服务器读 `.set` 的地方已改用它：载入区域与重建行走网格（`AreaLoader`、`WalkmeshBuilder`）取 `Transition` 与 `ModelOf`；`NWNX_Tileset`、`NWNX_Area GetTileModelResRef` 读同一份的 `Raw`（NWNX 照文件原文回答：超出个数的节照读、没写的键回 0 或 `""`），所以 `.set` 被 `Replace` 之后它们也读到新的（以前插件自己另存一份、不会更新）。回答的内容不变。**客户端（小地图、地块、草）与工具程序还是自己读 `Ini`，没改。** |
| `TalkTable.ReadEntries(table, out language)` → `List<TlkEntry>`；`TalkTable.Write(entries, language = 0, mode = TextMode.Auto)` → `byte[]`（`OpenWinter.Aurora.Formats`） | 对话表（TLK V3.0）的整表读出与写入。`TlkEntry(Text, Sound, SoundLength, Flags, VolumeVariance, PitchVariance)`，下标就是 StrRef（不含 `CustomFlag`）。`Flags` 留 `TlkEntry.Auto` 时写入时自动算（有文字 1、有音效 2、有长度 4）；`ReadEntries` 读来的保留文件原有的旗标，所以 PRC、CEP 那种“有字却没设旗标”的表读进再写不会被改。文字用 `Text.Encode(text, mode)` 写：默认 `Auto`（读得出是 UTF-8 译文的整串写 UTF-8，其余写混合编码），要逐字节保留原文用 `TextMode.Mixed`。音效名超过 16 字节截断。不是 TLK 的数据 `ReadEntries` 抛 `InvalidDataException`。字符串区按条目顺序排。读进再写回保证的是每条的文字、音效、长度、旗标相同（本机 30 个表都验过）；原版 `dialog.tlk` 连字节都相同，PRC／CEP／中文表不一定（同一串字节能读成两种文字的地方，留的是文字不是字节）。`TalkTable` 的读取（`Get`、`Sound`）不变。 |
| `TwoDADocument.Load(bytes)`、`Save()`、`ToTable()`；`TwoDARow`（`OpenWinter.Aurora.Formats`） | 给编辑用的 2DA（V2.0 文本）：保留 `DEFAULT:` 行（`Default`，没有这一行为 `null`）、行标签（`TwoDARow.Label`，原样，不是数字、跳号、重复都照写）、行的先后（`Rows` 是“文件里第几行”，就是游戏用的行号；标签不影响行号）。游戏看到的表用 `ToTable()`（等于 `TwoDA.Parse(Save())`）。`Columns`、`Rows[i].Cells`（`""` 为空格）可直接改；另有 `ColumnIndex(name)`、`AddColumn(name, index = -1, fill = "")`、`RemoveColumn(index)`、`RenameColumn(index, name)`。`Save`：各列用空格对齐，空格写 `****`，含空白的加引号，行的格子不够补 `****`，没有标签的行写它的行序号；换行用文件原来的（`NewLine`，新文档为 CR LF）。不保留：原来的空白与 Tab、空格原来写的是 `****` 还是 `""`。格子里不能有双引号（格式本身写不出）。读写都用混合编码，文字的字节不变。二进制表（V2.b）`Load` 抛 `InvalidDataException`。给游戏用的 `TwoDA` 和原版一样按行的先后编号，行首标签不读（CCOH 等表大量重复标签 `0`）。 |
| `ResMan.ForModule(paths, IResourceSource module)`；`rm.Replace(resref, type, bytes)`、`rm.Invalidate(key)`、`rm.Changed`、`rm.Replaced`、`rm.SetTalk(customTlk)`（`OpenWinter.Aurora.Resources`） | 给内置工具集“试玩”和“改了不重开”用。`ForModule` 的新重载接任何来源（内存里的模组、文件夹、压缩档），查找顺序与路径版完全相同（开发文件夹、补丁 hak、模组 hak、模组、原版、自定义 TLK、选配内容）；来源交给 `ResMan` 管，`Dispose` 时一并释放，找不到 `module.ifo` 抛 `FileNotFoundException` 时也会释放。`Replace`：此后这个资源读到 `bytes`，排在所有来源之前（含引擎的 TEMP: 模板）；`bytes` 传 `null` 拿掉替换、回到原来源；可以是原来没有的名字。`Invalidate`：来源自己变了（例如往模组文件夹写了文件）时叫它。两者都丢掉该名字的 2DA／地块集缓存并发 `Changed(ResKey)`。`SetTalk`：换自定义对话表（`.tlk` 的字节，`null` 为没有），`SetTlkOverride` 改过的字串保留。替换之后：2DA、地块集下次 `rm.TwoDA()`／`rm.Tileset()` 读到新的；脚本（NCS）下次执行用新的（`World.EnableScripts` 已订阅 `Changed`）；对话、蓝图下次开对话、下次生成用新的。**不会跟着变**：已经在场上的生物与物品、已经载入的地区、已经由 2DA 算好的规则数据（与 `NWNX_Administration ReloadRules` 一样只清缓存）；要看这些的新内容得重新载入模组。只能在世界的线程上调用，`Changed` 在调用者的线程上发。内存来源用 `OpenWinter.Game.Persistence.MemorySource`（没有搬位置）。 |
| `CreatureRules.Motion(world, c)`；`Appearance.Motion`；`MotionClips.Candidates(rm, motion)`、`Source(models, rm, motion)`、`Clips(models, model, borrowed)`（`OpenWinter.Aurora.Models`） | 飞行等状态的动作来源：骨架不换，只换动作片段。服务器每次发外观时算出状态（`Appearance.MotionNone/Flying/Swimming/Climbing/Grappled`）放进 `Appearance.Motion`，状态一变就照常发 `AppearanceMessage`，客户端重建模型时换动作库；生物本身不记、存档里没有。飞行以 `OW_FLY`／ForkFlight 的高度为准，只有 Scorn Earth 的一尺悬浮不算；死亡不算。滑翔、俯冲不另分，都是飞行。客户端（`CreatureView.Build`）：只对换得了部件的外观（`MODELTYPE` 为 P）生效，需求 502 起 `fork_motion_app` 里列了的外观（如龙）也生效；`Source` 取清单里第一个装了的模型，`Clips` 把同名片段换成那个模型的，那个模型没有的片段留原来的；清单上的都没装就完全照旧。借来的片段位置轨乘“原骨架到动作链最上层（`a_ba`）的整段比例”（`MotionClips.ScaleToRoot`），手持物的轨、脚步与拔武器事件、武器姿势叠加都照借来的片段走。整模外观不动。**没在游戏里看过**。用本机创意工坊里的 Project Q 实测过数据：`a_flying`（在 `q_race`、`q_race2`、`q_robe`、`q_robe3` 四个 hak 里）找得到，人类男女、矮人的骨架各借到 149 个片段，其余（持盾持剑走跑、`custom*` 等它没有的）留原来的，矮人的比例为 1.03。**只有模块的 hak 清单里带着这些 hak 时客户端才读得到**，没带的模块完全照旧 |
| `FamiliarPossession.ControlCompanion(session, target)`、`Release(session)`、`FamiliarPossession.Companion(session)`；`Creature.IsPC`、`IsControlled`、`HasPlayer`；`PlayerSession.PartyControl` | 队友操作（需求 78）：玩家改去操作一个队友，自己的角色仍是「玩家角色」。`IsPC`＝是不是某位玩家自己的角色（操作队友时本尊仍是，被操作的队友不是；规则、剧情、存档、`GetIsPC` 都看它）；`IsControlled`＝现在有没有连线在操作它（输入、镜头、面板）；`HasPlayer`＝两者任一（发给玩家的提示、玩家式的移动与攻击、视野都看它）。`ControlCompanion` 与魔宠附身不同：本尊受伤不会交还操作、可以从队友 A 直接换到队友 B、被操作的队友能开自己的物品栏、`GetIsPossessedFamiliar` 回 0、目标在别的区域时连线跟过去。谁可以操作谁由调用方判断（引擎只挡：自己、别的玩家角色、已有人操作的、死的、DM、正在附身魔宠时）。`Release` 交还操作。限制：魔宠附身（`Possess`、`PossessCreature`）行为不变；存档读回时不会自动恢复队友操作；本尊没人操作时站着不动，要它跟随、还手就给它 `ForkStandIn`（需求 80，见下一行）；被操作的队友不跑会下动作的 AI 事件（`World.DrivenSkip`：心跳、察觉、被攻击、受伤、回合结束、被挡、被施法、对话、物品栏被动、休息；死亡、生成、自定义事件照跑；需求 79）；每个生物自己的快捷栏还没有（需求 81）。 |
| `FamiliarPossession.CanControl(session, target)`、`ControlGate`（`Func<PlayerSession, Creature, bool>?`） | 队友操作的名单资讯（需求 81）：`CanControl`＝这位玩家现在能不能切过去（`ControlCompanion` 接得下、与她的角色同队、`ControlGate` 同意）；`ControlGate` 由管规则的线挂，null＝同队都行，不进存档、读档后重挂。通知 `party` 的每个成员多三栏：`canControl`、`controlledBy`（正在操作它的玩家名，没有＝空字串；被留下的本尊是空）、`byMe`；换操作对象时会重送。快捷列本来就按生物存（`Creature.QuickbarEdits`）：操作队友时 `quickbar`／`quickbar-set` 读写的是队友自己的，随生物存档（`QBList`），召唤物消失就没了 |
| `ForkStandIn`（`w.System<ForkStandIn>()`）：`Set(c, leader, mode, attack, distance)`、`Clear(c)`、`Has(c)`、`Of(c)`；`StandInMode.Follow`／`Stay` | 没人操作的生物的内建代管（需求 80），不靠模组脚本：`Follow` 跟在 `leader` 后面（`distance` 米，默认 3），`Stay` 原地不动；`attack` 为真时，它自己或 `leader` 进入战斗后，对看得见、离它或 `leader` 15 米内最近的敌人做普通攻击。不放法术、不用物品、不开门开箱。有连线在操作它时什么都不做（所以可以先设好再切走）；它手上别的动作（玩家离开前排的、脚本下的）先做完才跟随，但开打时会清掉队列去攻击。`Clear` 拿掉代管并停掉它开的跟随，已经开始的攻击不打断。写给「玩家去操作队友时的本尊」，但任何生物都能设。限制：不存档；敌人只看阵营与视线，不看威胁高低；目标死了下一次判断（0.5 秒一次）才换；`leader` 在别的区域时等在原地；何时设、何时清由调用方决定（引擎不会在 `ControlCompanion`／`Release` 里自动开关）。 |
| `ForkRandomWeather`（`w.System<ForkRandomWeather>()`）：`Pick(area)`、`WindOf(kind)`、`ForkRandomWeather.Hours(w)`、`Outdoors(area)`、`Climate(area)`、`WavesOf(wind)`、`Weather.*`（天气种类常数）、`Dice` | 随机天气与风（需求 506）：`Pick` 照区域的气候掷一次表 3-23 回天气种类；`WindOf` 回那种天气的风速；`Hours` 回掷的间隔（0＝不做）；`Outdoors` 是不是露天；`Climate` 回 1／2／3；`WavesOf` 风速对应的浪；`Dice` 给测试换骰子。系统自己每秒看一次游戏时间，不用另调；读区域整数就行 |
| `DMCreator.SpawnDoor`、`DMCreator.SpawnTransition`、`DMActions.LinkTransition`、`DMActions.SetSky`、`SetLightDirection`、`SetMusic`、`SetAmbientSound`（`DungeonMaster/`） | 给没有连线的城主（`DmActor`）用的布景与气氛入口（需求 511、512），签名与行为见版本 263、264 两行。 |
| `ForkPartyControl.Resume(session, creature)`、`ForkPartyControl.DrivenBy(owner)`；`WorldSnapshot.Restored.PartyControl`；`GameServer.SwapWorld(next, creatureFor, drivenBy)` | 操作队友的存档与读档（需求 505）。`DrivenBy(owner)`＝这位玩家角色现在操作的队友（没有回 null），存档时写进她那一项的 `control`；`Restored.PartyControl`＝读档读出的「玩家角色→队友」；`SwapWorld` 第三个参数（可不给）按玩家角色回它的队友，全员就位后对每位调 `Resume`。`Resume` 回 true＝接上了；false＝队友不见了、死了或不能再操作，留在主角身上并提示一行（`Resume(session, null)` 一样）。自己写读档流程的，读完存档后用 `SwapWorld` 的这个参数即可，不用另接 |
| `FamiliarPossession.Own(c)`、`Driven(c)`、`Told(c)` | 队友操作中「是不是玩家」的分辨（需求 188）。`Own`＝被操作的队友背后那位玩家自己的角色（不是被操作的队友就回它自己；魔宠附身回魔宠自己）；`Driven`＝是不是队友操作中被操作的那个队友；`Told`＝发给这个生物的通知送到哪条连线（它自己的；队友操作中没人操作的本尊送到操作者那条；魔宠附身的主人不送，与原版相同）。引擎照这个分法改了：①`Notify` 给本尊的通知（经验、HUD、陷阱、潜行可见、取得物品、对话介面、升级结果等）操作中照样送到；②休息按钮操作中改让本尊休息（队友不再走瞬间休息的 NPC 路径）；③升级请求操作中把队友当「她的跟班」处理（`HenchmanChoice` 的模组开关、手动开关、只限跟班照旧把关），不再当成自己升；④猛力攻击／专家／疾风连击／速射的模式加值、九剑回合开始回招，被操作的队友也算；⑤潜行可见度、陷阱显示按「现在操作的那个生物」算，本尊侦测到的陷阱操作队友时仍看得到，检视陷阱成功会开视窗；⑥被操作的队友可以和 NPC 对话（距离按它算），但 `GetPCSpeaker` 回本尊、对话行的任务日志记在本尊（剧情状态留在玩家角色身上）；`GetLastSpeaker` 仍是开口的那个队友；⑦只限玩家的遭遇，被操作的队友踩到也触发；⑧操作中可对自己其他队友下令、开他们的背包换装（以本尊为主人判断）；⑨修会求助（`ForkOrders.Owed`）只挡「现在有人操作的」，留在原地的本尊可以被要求。限制：对话里脚本用 `GetPCSpeaker` 做的技能检定用的是本尊的技能；脚本直接下的 `ActionRest` 对被操作的队友仍是瞬间休息；被操作的队友自己的 HUD 血条不另送；切换操作对象时陷阱、潜行的显示不会立刻重送（下一次变化才更新）；击中变慢半秒的玩家近战节奏仍只算本尊。都没在游戏里看过，只有单元测试。 |
| `FamiliarPossession.DrivableBy(session, target)`、`Dominates(world, session, target)`；`EffectSystem.HeldOnlyByDomination(target)`、`DriveUnlock(c)`、`DriveRelock(c)` | 操作自己支配来的生物（需求 191）。`DrivableBy`＝这条连线切过去之后它听不听她的：本来就可指令，或者挡住它的只有支配、而且它是她的角色（或她队友链上）的受支配同伴（`AssociateType` 5）。`ControlCompanion` 接手这样的生物时解开支配的「不可指令」锁，`Release` 或换去别的队友时，支配还在就锁回去；操作中支配结束照原本规则恢复可指令。晕眩、麻痹、睡眠、石化、倒地、困惑、恐惧、魅惑、驱散等状态照旧锁住（这些状态结束后不会把锁还给支配）；别人下的支配不算。限制：支配之前脚本下的 `SetCommandable(FALSE)` 照旧挡，支配落地之后才下的分不出来（会被当成支配的锁解开）；支配解除后要不要交还操作由调用方判断（引擎不自动 `Release`）。 |
| `WalkmeshBuilder.Refresh(world, placeable, was = null)`；`Walkmesh.RemoveOwner(owner)`；`WalkmeshBuilder.Blocks(placeable)`、`WalkmeshBuilder.NoWalkmesh` | 执行中的摆设自己更新行走网格（需求 190）：`CreateObject` 造出来、`DestroyObject` 删掉、`SetFacing`／`SetFacingPoint`、NWNX `SetPosition`／`SetFacing`／`SetAppearance`／`AddToArea` 之后，引擎只把那一个摆设的阻挡面拿掉再照现在的位置、朝向、外观放回去，不整区重建（地砖、其他摆设、门的几何不重算，只重做索引并重置寻路快取）。没有 PWK 的外观（看不见的物件、特效用摆设）不产生也不花时间。脚本不用再靠原地 `AddToArea` 来重建，删除前也不用先挪到地下。限制：直接改 `Position` 的其他途径（例如别的插件）要自己叫 `Refresh`；已经站在新摆设范围里的生物不会被挤开；没在游戏里看过，只有单元测试。 |
| `Item.WeightOverride`、`Item.BaseValueOverride`（存档栏 `OwWeight`、`OwBaseValue`） | NWNX `Item.SetWeight`、`Item.SetBaseGoldPieceValue` 写的重量与底价跟着物品走（需求 190 第 4 项）：存档、角色档、`CopyItem`／`CopyObject`、拆堆与交易后都还在；没设过的物品不多写栏位。底价照旧在物品属性变动、鉴定状态改变（`Reprice`）时作废重算，重量一直留到再设一次。原版 nwserver 不存这两个数，依赖「读档后恢复原值」的模组要自己再设。 |
| `ForkDomination`（`w.System<ForkDomination>()`）：`Begin(thrall, lord, tag)`、`End(thrall)`、`ForkDomination.Is(c)`、`ForkDomination.Lord(w, c)` | 玩家角色被支配（需求 151，PnP 才有；经典 `Begin` 回 2、什么都不做）。被支配期间：玩家看得到（镜头、面板、查询照常），但移动、点击动作和所有「立刻生效」的请求（`ClientRequests.ActsAtOnce`：攻击、施法、用物品、装备、休息…）都被拒绝并提示；角色自己跟在支配者 3 米内，支配者或它自己进入战斗时，对 15 米内看得见、**支配者的敌人**里最近的一个做普通攻击（支配者是怪物时就是打自己队友）。不放法术、不用物品。结束：支配者死亡或消失、角色死亡、挂靠的效果没了（`tag`＝效果标签：被驱散、被移除、到期都算；`ForkDomination.ByEffect`＝身上有支配者下的 `EffectDominated`；空＝只能由 `End` 结束）、规则切回经典、或 `End`。PnP 下对玩家角色施加 `EffectDominated` 会自动 `Begin(…, ByEffect)`，效果结束就交还。只靠角色身上两个本地变量，所以存档读回后照旧（最多 5 秒后接上）。限制：多人时支配者是玩家也由引擎代管，不是由那位玩家下令（玩家支配者另外照原版成为「被支配的随从」可下随从指令）；不会主动攻击没在战斗中的队友；对话请求不挡；要「移除诅咒能解」就把挂靠效果做成诅咒类或在解咒脚本里叫 `OW_Dominate(oPC, OBJECT_INVALID)`。 |
| `ForkPossession`（`w.System<ForkPossession>()`）：`Begin(possessor, host, dc, spell, tag, leaves, barHours)`、`End(either, barHours)`、`Bar(host, possessor, hours)`、`IsBarred`、`ForkPossession.Possessor(w, c)`、`Host(w, c)`、`IsPossessed`、`IsPossessing`；`CreatureRules.ForkPossessionBonus(w, c)`；`RollSpellSave(…, bonus)` | 附身（需求 98：《玩家手册》p.250 魔魂壶、《怪物图鉴》幽灵恶意附身、《神圣大全》pp.57–58 驱邪；PnP 才有，经典回 2）。跟支配不同，用 `PossessedBy`／`DominatedBy` 分得开。DC 大于 0 先让宿主掷意志豁免（有法术就照那个法术掷，法术加值都算），加 `ForkPossessionBonus`（`OW_POSSESSION_SAVE` 与 Kind `POSSESSION` 行）；成功就不进，并禁这个附身者 `barHours` 小时（幽灵 24）。控制：附身者是玩家→那位玩家像操纵魔宠一样接管宿主（`FamiliarPossession.PossessCreature`；宿主必须是同区域的非玩家生物），自己身体原地瘫着；宿主是玩家角色→照 `ForkDomination` 跟着附身者打它的敌人；其余→宿主阵营换成附身者的（结束换回）。附身者的身体加带标签 `OW_POSSESSION` 的过场瘫痪；`leaves` 且不是玩家时再加虚体与过场幽灵（看不见、碰不到），结束时跳回宿主身旁。结束：任一方死亡或消失、挂靠的效果没了、切回经典、玩家不再操纵宿主、或 `End`（驱邪）。只靠两边的本地变量与带标签的效果，存档读回后照旧（最多 5 秒后接上）。限制：附身期间附身者用宿主的体能属性，自己的智力、感知、魅力、基础攻击加值与基础豁免（魔魂壶，需 OW_POSSESS_MIND）；法术与技能照旧不换，要的话脚本自己处理；不处理「宿主灵魂被关进魔魂壶」。 |
| `ForkPassage`（`w.System<ForkPassage>()`）：`Open(area, from, facing, depth, width, seconds, only)`、`Close(id)`、`Allow(id, creature)`、`At(area, point)`、`AreaOf`、`Left`；`Walkmesh.SetPassageOwner(owner)`、`HasOwner(owner)` | 穿过墙与门的暂时通道（需求 92：《玩家手册》p.261 穿墙术、p.259 相位门；《完美冒险者》p.43 地城探险家；两种规则都有）。一条从起点沿朝向的可走地面（两端各多伸 0.5 米接上地板，远端高度取那里的地面），站在上面时地块的墙与关着的门都不挡（放置物照挡）；行走、`Trace`、寻路一样认（`Walkmesh` 的「通道拥有者」：`GroundHeight` 选到通道的三角形时跳过地块与门的阻挡，`ClosedDoorAt` 在通道上回 0）。`only` 给了：只在其中一个能用的人在通道 2 米内时才开，其余时间关、关时把里面的人送出（限制：行走网格大家共用，开着时别人紧跟也走得过）。到时或 `Close`：里面的人移到较近一端最近的可走点。区域字符串变量存着，存档读回或地块重建后 5 秒内接上。不做：相位门的「用几次」（脚本自己数）、客户端看不见通道（没有画面）。 |
| `ForkFindPath`：`Next(w, c, target, out via, out transitions)`、`Leg(w, c, target)`、`Direction(w, c, target)`、`Traps(w, c, target, reach)` | 寻路（需求 92：《玩家手册》p.225；两种规则都有）。`Next`：同区域回目标，否则照 `AreaRoutes.Plan`（跟原版跨区移动一样穿过最少区域）回第一个门（站门的使用点）或触发器。`Leg`：照生物自己的移动方式（游泳、飞行、攀爬、钻地）的寻路器，到 `Next` 的路径。`Direction`：路径第一个转折的朝向（度，0 东、逆时针）。`Traps`：这段路上已布设的陷阱，近的在前（路径每 0.5 米取点：陷阱触发器包含该点、门与放置物在 `reach` 米内）。显示方向与提示由脚本或介面做（例：`FloatingTextStringOnCreature`、`OW_StatusSet`）。 |
| `fork_splvl_pnp.2da`、`fork_splvl_30.2da`；`ForkSpellLevels.ClassLevel(w, spell, cls)`、`Override(w, cls, spell)`、`ForClass(w, cls)`、`ColumnLevel(w, spell, column)` | 桌面规则下法术在各职业的环级（需求 134）。表只写与 `spells.2da` 不同的地方，三栏：`SpellID`、`Class`、`Level`。`Class` 可写 `classes.2da` 行号、`classes.2da` 的 Label（只那个职业，如 `Sorcerer`）、或 `spells.2da` 的职业栏名（读那一栏的所有职业，如 `Wiz_Sorc`＝法师与术士）；`Level` 写 `****` 表示从该职业的表上拿掉，原本没有的法术写上环级就是加进去；同一法术同一职业写多行时后面的算。`OW_RULES_CLASSIC` 下完全不读，照 2DA；`OW_RULES_30` 下先看 `fork_splvl_30`，没写的再看 `fork_splvl_pnp`。`CreatureRules.SpellLevelForClass`（`GetSpellLevelByClass`、施法 DC、法术槽、转换施法都问它）与 `ProgressionRules.ClassSpells`（升级选法、可准备的法术）都先读这张表，PRC 的 `cls_spell_*` 职业也一样（加进去的法术不必在 `cls_spell_*` 里有行）。按栏问的规则（是不是奥术表上的、龙裔天赋的 Wiz_Sorc 环、卷宗抄录 DC 的 Cleric 环）走 `ColumnLevel`，只有 `Class` 写栏名的行才算。角色已学会或已准备、但表上被拿掉的法术照原来所在的环继续可用（`CreatureRules.SpellLevelFor`），升级选法不再出现。限制：环级改了的已学法术仍记在旧环的清单里（施放时按新环算）；`Innate`（卷轴、魔杖、类法术能力用的环）不在这张表里；表在世界第一次问时读一次；NWN 原版客户端桥（`OpenWinter.Net.Nwn` 的 `NwnAbilities`）自己读 `spells.2da`，还没跟这张表；卷宗目录（`cls_spell_archv`）的奥术／神术判定照 PRC 原表不变。 |
| `fork_dom_pnp.2da`、`fork_dom_30.2da`；`ForkDomainSpells.Spell(w, domain, level)`、`Grants(w, domain1, domain2, level, spell)` | 桌面规则下领域法术（需求 149）。表只写与 `domains.2da` 不同的地方，三栏：`Domain`（`domains.2da` 行号或 Label）、`Level`（1–9）、`SpellID`（`****`＝该环没有）。写了 `spells.2da` 里还没有的法术的那一行当作没写（资料可以先于法术交）。经典规则不读；`OW_RULES_30` 时先读 3.0 表。已走它的：可准备清单、领域法术位的准备与施放、每日次数计数。限制：NWN 原版客户端桥 `NwnAbilities` 还没跟；已准备在领域位里、后来被表换掉的法术不再能从该位施放。`TabletopLine(w, domain)`：桌面规则下与 2DA 不同时给一行「桌面规则实际给的领域法术…」，建角／升级的领域说明（ChargenData）接在 TLK 描述后面（F8-78）。 |
| feat.2da `LABEL` `ZH_DraconicToughness`、`ZH_DraconicFlight`；`ForkDraconicFeats.Count(w, c)`、`HitPoints(w, c)`、`IsOwn(w, feat)`、`w.System<ForkDraconicFeats>().Lifting(id)`；生物整数 `OW_DRAC_FLY_KEPT` | F8-81：《龙之族裔》的龙之健壮（每个龙脉专长 +2 生命值，算进 `CreatureRules.HitPointBonus`）、龙之飞行（自己施法后这一轮 `OW_FLY_SPEED` 至少 10 尺×法术环级，轮末还原；物品与类法术能力不算）。两个都要先有龙之血脉（`ProgressionRules.FeatPrerequisiteErrors`）。找不到那一列就不生效。 |
| `fork_prcsw_pnp.2da`；`ForkPrcSwitches.TryRead(w, name, out value)`；模组变量 `OW_PRCSWITCH_KEEP_<开关名>` | PRC 的模组开关在桌面规则下读成照书的值（需求 136）。PRC 脚本用 `GetLocalInt(GetModule(), "PRC_PNP_…")` 读开关，模组多半没设。表三栏：`Switch`（开关名，区分大小写）、`PnP`（3.5 下读到的值）、`Rules30`（`OW_RULES_30` 下读到的值，`****`＝同 `PnP`）；`PnP` 写 `****`＝这个开关不管。只影响脚本对模组物件的 `GetLocalInt`，模组自己的变量不改；`OW_RULES_CLASSIC` 下不读表，照模组原值。模组想让某个开关照自己的值，设模组变量 `OW_PRCSWITCH_KEEP_<开关名>`＝1。限制：只管整数开关；引擎自己直接读模组变量的地方（不经脚本）不受影响；已在身上的效果不变，之后施放才照新值；表在第一次读时读一次；原有的 `PRC_PNP_RACIAL_SPEED`／`PRC_PNP_ARMOR_SPEED` 特例照旧（不必写进表）。 |
| `fork_ipprice.2da`；`Inventory.ItemPricing.Price(w, baseItem, props, charges = 50)`、`PropertyPrice(w, baseItem, props)`、`PropertyPrice(w, item, added)`、`SpellPrice(w, baseItem, p, charges)`、`KindOf(w, baseItem)`、`Value(w, p)` | 打造武器、护甲、戒指、奇物时照 3.5 DMG pp.282–285 估属性的市价（需求 132）。`Price` 回 `Estimate`：`Gold` 属性的市价（不含物品本身与精制；箭矢类按书上 50 支一组）、`Plus` 等效加值、`CasterLevel` 最低施法者等级（≥3×强化）、`Spells` 需要的法术（每项是「任一即可」的 spells.2da 行号清单）、`Unpriced` 表里没价的属性（不算进 Gold）、`NeedsEnhancement` 武器护甲的特殊能力却没有至少 +1 强化（书上不许）、`OverLimit` 强化超过 +5 或总加值超过 +10；`CraftGold`＝Gold/2、`CraftXp`＝Gold/25。`PropertyPrice(w, item, added)`＝加上去后的市价差额（整体重算减原有）。算法：武器、箭矢 2000×加值²，护甲、盾 1000×加值²，其余固定价直接加；其他物品占身体栏位的，最贵的一项全价、其余每项 ×1.5；不占栏位的，同一种属性 100%／75%／50%，不同种相加；使用限制 ×0.7。施法属性：环（0 环当 ½）×施法者等级 × 单次 50（卷轴 25）；充能：魔杖 750、其他 900，按 50 次与每次耗几次折算；每日 N 次 1800×N/5；无限 1800。经典规则用同一公式。自带表：强化、护甲 AC、护身符天生护甲（2000）、靴子闪避（2500）、其他偏斜（2000）、六项属性、全豁免抗力、额外法术位、技能（护甲 150、其他 100）、法术抗力（护甲按 SR13/15/17/19＝+2～+5，其他 10000×(SR−12)）、能量抗性（护甲盾 18000/42000/66000、其他 12000/28000/44000）、锐利、火焰／冰霜／电击 1d6、阵营 2d6（+2）、种族 2d6（克星 +1）、斩首、创伤、行动自如、黑暗视觉、加速、真知术，光亮与视觉效果、材质、品质免费。没写的（如再生、单一豁免、减益属性）都回在 `Unpriced`。法术材料与 XP 另算（需求 133 `SpellTable.ComponentGold`）。 |
| `Scripting.ScriptDebugger`、`IScriptDebugger`、`ScriptVM.Debugger`、`NcsDebugInfo`、`NssCompiler.Compile(…, out NcsDebugInfo?)` | 脚本调试的引擎侧（需求 267〔原重号 234〕，工具集用）。① 编译器带 `out NcsDebugInfo` 的重载另写调试信息：每段代码的源文件与行（`Lines`，`LineAt`／`IsLineStart`／`BreakpointAt(文件, 行)` 找该行或其后第一个有代码的行的全部位移）、函数（名字、代码范围、参数字节数、返回类型；编译器自己的入口码叫 `#entry`、全局初始化叫 `#globals`）、变量（名字、类型、参数／局部／全局、存活的代码范围、堆栈位置：参数和局部按字节算到所在函数帧底，参数在帧底下方为负；全局按字节算到全局区底）和结构体布局。`ToText()`／`NcsDebugInfo.Parse` 存读本分支自己的文字格式（首行 `OWDB 1`，每行一条以 Tab 分隔的记录），不是原版 .ndb。② `ScriptVM.Debugger` 挂上调试器后，之后开始的脚本都改用解释执行（已 JIT 的也是），每条指令前问 `OnInstruction(thread, 位移)`，回 `Pause` 就叫 `Paused(thread, 位移)`，它返回前脚本和跑它的那一帧游戏逻辑都停着；挂上之前已在跑的脚本不受监视。没挂时只多一次空值判断，JIT 后的脚本完全不经过。③ `ScriptDebugger` 是现成的实现：`AddSymbols(info)` 或 `FindSymbols` 给调试信息；`SetBreakpoint(脚本, 位移)`／`ClearBreakpoint`／`ClearBreakpoints`，或 `SetBreakpointAtLine(脚本, 文件, 行)`（回实际下断的行，0＝没有）／`ClearBreakpointAtLine`；`Break()` 在下一条指令停；停下时在脚本的线程上发 `Stopped(ScriptPause)`，`Current`／`IsPaused` 可随时读；`Resume`、`StepInto`（下一行，会进入调用的函数和 ExecuteScript 的脚本）、`StepOver`（本函数的下一行，函数结束就回调用者）、`StepOut`（本函数返回为止）、`Abort`（脚本以 `ABORTED BY DEBUGGER` 出错结束）可从任何线程叫。单步跟着它开始的那次执行，那次执行跑完就不再停，等下一个断点。`ScriptPause.Frames` 由内到外，跨 ExecuteScript 的外层脚本：每层有脚本名、函数、位移、文件与行、OBJECT_SELF（`DescribeObject` 可在 id 后加说明，例如标签）、该处存活的参数与局部 `Locals`、该脚本的全局 `Globals`；每个值有文字 `Text`、原值 `Raw`，结构体和向量另有 `Fields`。DelayCommand 等存下的动作恢复执行时，底层显示存下它的那个函数的变量。④ 游戏逻辑在 Godot 主线程上跑，界面也在那里：停下时脚本线程卡在 `Paused` 里，`Pump` 设了就每 `PumpInterval` 毫秒（默认 15）在该线程上叫一次，宿主在里面处理窗口事件、重画界面，单步的调用也可以在里面做；停着时 pump 里再跑的脚本不会停。限制：停下时不能改变量的值；没有条件断点（宿主可在 `Stopped` 里自己判断后直接 `Resume`）。 |
| `Rules.ForkTraces`：`Of(w, 物件, 种类, 秒数)`、`RecentTeleports(w, 区域, 秒数)`、`AgeSeconds`、`Add`、`Keep`、`Make`、事件 `Recorded`；`ForkTrace`、`ForkTraceKind`；`World.Jump(o, loc, teleport = true)` | 最近的事（需求 253、254、255）。一份纪录三种问法，见〈最近的事（Trace）〉。`World.Jump` 新参数 `teleport`：false＝不是传送（走门、区域转换、卡住被挪、跳跃落地、遥视感应器、附身、DM 移动），不留传送纪录；引擎自己的这些地方已改传 false，其余（JumpToLocation、ActionJumpToLocation、位面旅行、EffectDisappearAppear、次元跳跃攻击）照默认算传送。 |
| `ProgressionRules.Prerequisites(w, c, cls, player = true, checkVariables = true)` → `List<ClassPrerequisite>`；`ClassPrerequisite`；`PrerequisiteCheck`；`ProgressionRules.Refusals(条件)` | 职业先决条件的结构化资料（需求 199）：`ClassErrors` 现在就是它的 `Refusals`，所以两边不会对不上。每项：`Row`（表的行号；-1＝职业本身的规则 `EXISTS` `PLAYERCLASS` `LEVELCAP` `FIRSTLEVEL` `CLASSCOUNT` `CLASSMAX` `ALIGNMENT`）、`Type`、`Param1`–`Param3`、`Name`（专长／技能／职业／种族等的名字）、`Need`（要多少）、`Have`（现在多少）、`Met`、`Waived`（这次不问：没开变量检查、非玩家的语言列等）、`Check`（`Engine` 引擎判断、`Script` 靠脚本设的变量、`None` 引擎不判断）、`Group` `GroupNeed` `GroupHave` `GroupMet`（「其中之一／其中 N 个」的组）、`Source`（`class` `table` `character` `module`：这项读的是哪里）、`Code`、`Text`（没达成时的英文讯息）、`Blocks`（这项现在挡不挡）。首级角色问进阶职业时只有职业规则那几项会挡（与 `ClassErrors` 相同），表的各项仍列出。`CLASSMAX`（需求 252，DMG 第六章、CAr 传奇进阶职业）：PnP 下 classes.2da MaxLevel＝10 的进阶职业已满 10 级时，这项改成 `Need` 21、`Have`＝升级后的角色总等级，传奇角色（升完 21 级以上）就能继续升；经典规则、MaxLevel 不是 10 的职业照旧挡在 MaxLevel。选角与升级面板都读这一项，所以显示一致。 |
| 客户端 `ClassReasonText.Chinese(讯息)`、`ClassReasonText.Line(讯息, 翻译)` | 职业先决条件的英文讯息（`ClassPrerequisite.Text`、`ClassErrors`）照表换成中文；讯息里的名字已经是中文，数字、阵营缩写、属性缩写、描述符照表换。`Line`（接口 265）给升级确认页的「还要做」框用：是先决讯息就照表，不是就交给界面翻译（`UiLanguage.T`）。新增先决讯息时要在 `ClassReasonText` 补一行，没有的会照英文显示。 |
| `ProgressionRules.SpellsHeld(w, c)` → 法术→最高环级；`SpellsOfDescriptor(w, c, bits)` → `(Count, Highest)`；`HasDeity(c, 格)` | `SPELLDESC`、`DEITY` 先决条件与 `fork_favored` 的 Deity 栏用的读法，别的系统可直接问。 |
| `ProgressionRules.Requirements(w, cls)` 的新 `Kind` | `spelldesc`（Key＝描述符位、Value＝数量）、`notrace`、`modvar`（Key＝变量名、Value＝值）、`domain`、`GENDER`、`DEITY`、`group`（Key＝`组号|成员名…`、Value＝要几个）。旧的不变。 |
| `ProgressionRules.Plan(...).After` 接着再 `Plan` | 规划的复本可以一级接一级算下去，结果与真的升级相同（需求 198）：复本带着等级记录（`LvlStatList`，20 级前的基本攻击加值与豁免靠它）、没用完的技能点（`SkillPoints`）、性别、守护神；同一专长再选只存一份。复本没有的：生命值（要掷骰）、魔宠与动物伙伴的类型选择以外的召唤物状态、物品与效果。复本不是玩家角色，所以只对玩家问的语言类先决条件（`LANG` `UNLIFESCAR` `LANGPICK`）在复本上视为不问。 |
| `ForkFavored.Classes(w, c)`、`ForkFavored.SkillBonus(w, c, skill, 专长)`；`ForkPassive.DeityChanged`（10） | `fork_favored`、`fork_synergy` 的读法（需求 128）；守护神改变时 `fork_passive` 的列以原因 10 再跑一次（需求 123）。 |
| `ForkLevelBoost.Caster(c)`、`ForkLevelBoost.Manifester(c)` | `OW_CL_BONUS`／`OW_PSI_ML_BONUS` 效果标签现在合计加几级（需求 212）。`SpellSlots.Find`、`SpellSlots.CheatCasterLevel`、`ForkPsionics.FindPower` 已经加进去；`SpellSlots.ClassCasterLevel`、`ForkPsionics.ManifesterLevel` 不含。 |
| `ForkFamiliar.Level(w, master)`、`Rows`、`Options`、`Allowed(w, master, group)`、`Pick(w, master, row, on)`、`MasterSaveBonus(w, master, spell)` | `fork_familiar` 的读法（需求 108）：魔宠召唤等级、现在算数的列、可选的列、一组能选几个、选或取消、主人豁免加值。`CreatureRules.SummonAssociate` 召唤魔宠时用 `Level`，并在进场前改种族类型、体型、外观，进场后跑各列的 Script；`CreatureRules.SpellSaveBonus` 已含 `MasterSaveBonus`。`CreatureRules.AssociateLevel` 照旧只算法师、术士。 |
| `ForkPowerTheft.FeatLost(c, feat)`、`PowerTaken(c, spell)`、`Lent(c)`、`Used(w, c, spell)`、`FeatsOfKind(w, c, kinds)`、`Known(w, c)`、`LevelOf(w, c, spell)`、`Forget(w, c, level, count)` | 需求 239：`OW_FEAT_LOSS`／`OW_POWER_LOSS`／`OW_POWER_LENT` 标签的读法，以及已学异能的列举与永久抹除。`CreatureRules.HasFeat` 开头看 `FeatLost`；`ForkPsionics.FindPowerOf` 看 `PowerTaken`；借来的异能经 `ForkPsionics.ExtraPowers`（最高显能者等级的职业 `ForkPsionics.BestClass`）进到可显现清单，`SpellSlot.LentPower` 记是哪个，`ForkPsionics.Publish` 时移除效果。`ForkPsionics.IsBorrowed` 问一个异能是不是暂时有的。 |
| `ForkMetaconcert.Join`、`Leave`、`Pool`、`Count`、`ConductorOf`、`Members`、`Shared`、`SaveBonus`、`Removed` | 需求 244 超能共鸣。成员身上各有一个不显示图示的效果（`Strings[3]` 以 `OW_METACONCERT\|` 开头接指挥的物件号），效果没了＝离开（`EffectSystem.OnRemoved` 叫 `Removed`）。指挥：`ForkPsionics.PointsLeft` 含池、`Spend` 先扣池、`DcBonus` 加成员数、`CreatureRules.SpellSaveBonus` 对 `fork_powers` 里的异能加成员数、成员学会的异能经 `ExtraPowers` 也能显现。谁死了或离指挥超过 20 尺，在问池或扣池时顺便请出去。 |
| `ForkParasite`（世界系统）、`ForkParasite.Act(w, c)`、`Manifested` | 需求 245 人格寄生：每秒看一次、每只带 `OW_PSI_PARASITE` 的生物每 6 秒叫一次 `Act`。`Manifested`（宿主、异能、目标）给测试与观察用。 |
| `ForkRulesInfo`（世界系统）、`ForkRulesInfo.Describe(w, c)` | 需求 414：给该玩家的 `rules-info` 通知（见 docs/NOTIFY.md）的内容；登入、换区域、内容有变、收到 `rules-info` 或 `prc-options`／`handbook` 请求时送。 |
| `Capabilities.IAiDmCapability`、`world.AiCapabilities`（`AiDmCapabilities`）、`AiDmToolSpec`／`AiDmParam`／`AiDmDone`／`AiDmArgs`／`AiDmContext`／`AiDmParty` | 需求 493、499：AI 城主能力卡的契约与收集器，细节见版本 186 那一列。 |
| `Rules.ForkSpellthief` | 盗法者全部能力。无新脚本函数、无新指令；面板用 `use-feat`（专长＋子选项），状态读生物区域变数（见 `遷移/A9.md`）。 |

## 保留

别的分支已经在用、还没并进来的名字（2026-12-01），先占住免得撞名。并进来时移到上面对应的小节。

| 分支 | 名字 |
|---|---|
| zh-rel | `OW_BLINDSIGHT_30` `OW_DEVIL_FAVOR` `OW_FLATFOOTED` `OW_MED_COUNTERS` `OW_MED_COUNTERS_LEFT` `OW_MED_DONE` `OW_MED_LEFT` `OW_MED_META` `OW_MED_USES` `OW_SIGILS_OUT` `OW_TURN_BONUS` `OW_WORDS` `OW_WORD_ARMED` `OW_WORD_EMPTY` `OW_WORD_KEPT` `OW_WORD_LEVEL` `OW_WORD_META` `OW_WORD_REQ` `OW_WORD_SPENT_` `fork_devil` |
| zh-test-1202 | `OW_SAVANT_FORM`（生物：元素专家 10 级的元素形态，值为能量伤害类型）`OW_EARTHGLIDE`（掘地者：在任何区域穿土石而行、不留痕迹）`OW_SIGIL_ENTRY`（`owp_sigil` 里的入口路标）`OW_SIGIL_MAZE_`（每人一张迷宫区域的标签前缀）`OW_SIGIL_MAZED`（生物：已被丢进迷宫） |
| zh-classes-systems2 | `OW_BURROW_HUNTS` `OW_ODOUR` `OW_TREMOR` `OW_CEILING` `OW_CLINGING` `OW_DRAGON_KIN` |
| zh-classes-kensai | `OpenWinter.KensaiQuote` `OpenWinter.KensaiImbue` `OpenWinter.KensaiBaseSave` `OpenWinter.KensaiLawful` `OpenWinter.KensaiFlag` `fork_kensai` |
| zh-classes-soulbow | `OpenWinter.SoulbowPlan` `OpenWinter.SoulbowChoose` `OpenWinter.SoulbowInfo` `OpenWinter.SoulbowSwitch` `fork_soulbow`；物品标签 `prc_sk_mblade_zhbow`（心灵之弓）；变量 `ZH_SB_ABIL` `ZH_SB_BANE` `ZH_SB_PHASE` `ZH_SB_HELD`（收起的能力：1 仁慈、2 幸运）`ZH_SB_DISLOCATE`（脚本设 1＝下一箭带移位；`SoulbowInfo` 5＝今天剩余的移位次数 + 1，6 幸运、7 压制的剩余次数 + 1，8 收起的能力 + 1）；远射灵箭（fork_weaponability 表 Soulbow 栏 Flag 15，`SoulbowRules.Distant`，加进 `ForkShooting.RangeMultiplier`）；相位箭在 `ForkShooting.Phases`／`IgnoresCover`；反灵能场 `SoulbowRules.Nulled`、持弓负等级 `SoulbowWieldingSystem`（效果标签 `OW_SB_WIELD`：破灵／混乱／秩序对灵能／守序／混乱的持弓者各一级，放下就拿掉）、脚本 `zh_cl_sb_null`（订阅 OW_ON_NULL_FIELD 事件，变量 `ZH_SB_NULLOK` `ZH_SB_NULLGEN`）；一般射击专长 27484 远射、27485 精准射击、27486 精通精准射击（`fork_shooting.2da` 各一行）、27487 跑动射击（法术 20187 `zh_cl_sb_run`，`OW_MoveAttack`，变量 `ZH_RUN_N` `ZH_RUN_0` `ZH_RUN_1`）、27488 强化多重射击（法术 20188 `zh_cl_sb_volley`，`OW_Volley` 分开，变量 `ZH_GMS_N` `ZH_GMS_0`–`3` `ZH_GMS_GEN`），读 PRC8 的 `PRC_PSI_SK_PsychisStrike_MainHand` `PRC_PSI_SK_KnifeToTheSoul`；魂刃者：物品标签 `prc_sk_mblade_zhsk`（心灵利刃）、效果标签 `ZH_SOULKNIFE`，专长 27660–27679（`SoulknifeRules`），法术 19983 `zh_cl_sk_blade`、19984 `zh_cl_sk_throw`、19985 `zh_cl_sk_strike`、19986–19989 `zh_cl_sk_knife`、20180–20184 `zh_cl_sk_shape`、20185 `zh_cl_sk_wind`（刃风，用 DoWhirlwindAttack）；`ZH_SK_SHAPE`（塑形：0 短剑、1 长剑、2 重剑、3 双短剑）；变量 `ZH_SK_STRIKE`（灵能打击蓄好＝蓄能时的念刃蚀魂设定 + 1）`ZH_SK_KNIFE`（下次蓄能用的念刃蚀魂：低两位 1 智 2 感 3 魅，其余位放弃的骰数；与 PRC8 编码相同），没有分叉灵能打击专长时改读 PRC8 的；投掷形态是底材 63（投掷斧）的心灵利刃（PnP 射程增量 30 尺：`ForkWeaponRange.Increment(w, 射手, 武器)`；没有多重投掷时掷完就消散 `SoulknifeRules.GoneWhenThrown`）；刃风对持有者近战触及内的敌人；心灵利刃增强：专长 27665、法术 20186 `zh_cl_sk_enh`（事件 `zh_cl_sk_enh_ev`），能力表 `fork_weaponability.2da` 的 Soulknife 栏（Flag 10 幸运、13 压制、15 凶恶、16 防御、17 强力顺劈、18 破坏、19 碎心、20 噬体、21 噬心、22 碎魂），变量 `ZH_SK_ABIL`（选的能力位，生物与皮肤各一份）`ZH_SK_DEFEND`（防御移到防御等级的点数；PnP 战斗中引擎用回合开始时抄下的 `ZH_SK_DEFEND_NOW`）`OW_UNTIL_REST_ZH_SK_LUCKY`（今天用过幸运），效果标签 `ZH_SK_BODYFEEDER`（噬体临时生命）；噬心用 `ForkPsiTemp`（标签 `ZH_SK_MINDFEEDER`），碎魂用 `ForkNegativeLevelSystem`（强韧 18）；自由凝刃：专长 27663（`fork_feataction.2da` 的 LocalFeat 换成自由动作，PerRound 每轮一次）；反灵能场：脚本 `zh_cl_sk_null`（订阅 OW_ON_NULL_FIELD 事件），变量 `ZH_SK_NULLOK` `ZH_SK_NULLGEN`；`OW_UNTIL_REST_ZH_SB_LUCKY` `OW_UNTIL_REST_ZH_SB_SUPP` `OW_UNTIL_REST_ZH_SB_DISL`（今天用过幸运、压制、移位）；移位箭送走用 `World.SendAway`（需求 93，玩家、剧情生物也一样） |
| zh-classes-occult | `OpenWinter.OccultBondQuote` `OpenWinter.OccultBond` `OpenWinter.OccultReady` `fork_sla` |
| zh-classes-martial2 | `OpenWinter.HunterLingering` |
| zh-classes-book | `OpenWinter.DimensionSpring` `OW_CEREBRAL_OPEN` `OW_MASTER_SKILL_` `OW_STAND_TOUGH` |
| zh-classes-loremaster | `fork_extrafeat` `fork_featbonus` `fork_skillfeat` `fork_slotfeat` |


- **魂能面板要的资料**（G9，`Players/ForkIncarnumPanel.cs`；不改规则）：请求 `incarnum-state` 回 `incarnum-state` 通知（职业、魂能池、已塑的灵魂融合、可塑清单）；`incarnum-shape`、`incarnum-invest` 走与脚本相同的检查，回 `incarnum-result` 再回新状态。见 NOTIFY.md。

## 符痕狂战士的符纹（引擎版）

系统开关 `RUNESCARS`（默认开）。开着时放射选单的铭刻符纹（法术 2777）与七个部位专长（2778–2784）不跑 PRC8 脚本，规则照 Unapproachable East（`ForkRunescars`）。请求 `runescar-state`、`runescar-scribe { place, spell, casterLevel }`、`runescar-use { place, form, item }`、`runescar-preset { op }`，回应见 `NOTIFY.md` 的 `runescar-*`。符纹存在生物变量 `OW_RS_<1–7>`（法术号＋1）、`OW_RS_CL_<1–7>`；当天已刻数 `OW_RS_USED_<环>`，完整休息清掉。

## 雜項请求（需求 459 第二批）

给玩家自己的生物和它的同伴（`target`；别人的一律拒绝并给一行讯息）。每个请求之后都回传通知 `ccoh-misc` `{ target, deity, vfx:[特效号], wings, scabbards:[{baseItem, setting}], autoIdentify }`。
- `deity-set { target, name }`：改守护神（空＝清除，最多 64 字）。
- `vfx-toggle { target, vfx, supernatural }`：加上永久视觉效果（visualeffects.2da 号），已有就拿掉；`vfx-clear { target }` 全拿掉（只管玩家自己加的）。
- `scabbard-set { target, baseItem, onEquip, onUnequip, noAmmoEquip, noAmmoUnequip, clear }`：设某种武器（baseItem＝-1 是对所有武器的默认）装备／卸下时翅膀栏换成哪个模型；远程武器没有箭矢时用 noAmmo 两个；-1＝不改；`clear` 为真是清除。设定存在生物上；装备事件由引擎自己套。
- `autoident-set { on }`：捡起东西时是否立刻鉴定（玩家自己的开关；没设过就看模组整数 `OW_AUTOIDENT`）。
- `ccoh-misc-list { target }`：只要状态不改任何东西。

## 变体的选择（需求 463、453）

`fork_variant` 选填栏 `Pick`：留给玩家选的东西（只 PnP，Variants 开）。`DOMAIN`：`DomainGive` 里写 `*` 的那一项是玩家从 domains.2da 里有法术的域中挑的（术士「域能力」）。`SPELL:3`：升到该变体后，玩家从职业已知的、低于职业最高环的法术里选一个，它变成每日 3 次的类法术能力（`TableRow` 标记 −100 减职业号），该环已知法术少 1、该环与高一环各少一个法术位；每开出新的法术环可以改选一次。选择记在生物字串 OW_VPICK_（后接职业号、下划线、变体标签，值是「法术号@当时最高环」或域号，进存档）。
- `variant-pick-list { class }`：问；`variant-pick { class, label, value }`：选（选不了回一行讯息）。两者之后回通知 `variant-picks` `{ class, picks:[{ label, name, kind, uses, chosen, canPick, options:[{ id, name }] }] }`。

## 种族的选择（需求 457）

原书有些种族特性是“建角时从几项里挑”（XPH 蠹灵角质：火、冷、音波、电挑一种 5 点能量抗力，能量射线跟着那种；费伊里的类法术能力；阿瓦瑞刺剑或长剑熟练）。资料表 `fork_race_choice`，一列一个选项：

- Race：racialtypes 行号，分号隔开（亚种、多种族照职业变体 Races 的算法，任一对上就算）。Group：这项属于哪一组（同组的列一起选）。Feat：选了它就有的专长。
- 只看该组（该种族）第一列的：Count 要选几个（空＝1）；Min 最少几个才能定下（空＝Count；0＝可以一个都不选）；NoneLA 一个都不选就定下时等级调整加几（例：费伊里，见下）；Name 组的标题（字串号，否则就是文字；空＝组名）。
- PnP：选到的专长当成角色自己的（像物品给的专长一样，不写进专长表），所以 `fork_resist`、`fork_rays`、类法术能力表等以专长为准的表都会跟着选择走；还没定下的组什么都不给。选满（Count 个）或用 −1 定下就不能再改。一组一个都不选定下且 NoneLA 有填：`LevelAdjustment`（OW 的等级调整，含 `ForkTemplates.TotalLA`）加上它。注意：PRC 脚本从 ecl.2da 读的等级调整只看种族行，看不到这个加值。
- 经典规则：每组所有选项的专长都给（跟以前“固定给／两个都给”一样），不用选，`race-pick` 回经典。
- 请求：`race-pick-list {}` 问；`race-pick { group, feat }` 选一项（feat −1＝就这样定下）；不行时回一行讯息。两者之后回通知 `race-picks` `{ tabletop, groups:[{ group, name, count, min, noneLA, picked:[专长], finished, options:[{ feat, name }] }] }`。建角后（进游戏）或种族页随时可问；未定下的组 finished=false。
- 脚本：OW_RacePick(生物, 组, 专长)、OW_RacePicked(生物, 组)、OW_RacePickFinished(生物, 组)。

## 传奇法术研发（引擎版）
系统开关 `EPICSPELLS`（默认关，等客户端窗口）。开着时手册的传奇法术页由引擎做（`ForkEpicSpells`，《传奇等级手册》p.71）：有传奇施法专长（4073）、会法术要的全部种子（`epicspellseeds.2da`），付金币（难度×9000）、经验（金币÷25）与时间（每 5 万金币 1 天，进位）就研发成功，不掷骰、不需要法术书。开关 `PRC_EPIC_GOLD_MULTIPLIER`、`PRC_EPIC_XP_FRACTION`、`PRC_EPIC_CONVO_LEARNING_DISABLE` 照用。已知法术（`EpicSpellKnown_<行>`）、种子（`EpicSeedKnown_<行>`）、放射选单专长（皮肤上的额外专长，最多 7 个）、名额都存在 PRC8 原来的地方，施放照旧走 `ss_ep_*` 脚本。请求 `epic-state`、`epic-develop { spell }`、`epic-radial { spell, on }`、`epic-release`，回应见 `NOTIFY.md`。
需求 677 C、G（只给 C# 用的接口）：
- 墙结束事件：`world.System<ForkWall>().Ended`（墙, `ForkWall.End` Destroyed／Broken／Expired, 法术行号或 -1）。Broken 是被它的破除法术（`BreakBy`）拆掉（解除、解离）。要挡视线、法术和吐息的力墙用默认的不通行、不透明（Open 位 0 或只加 4 隐形）：挡视线就挡指定目标和带视线检查的范围。
- 门尝试事件：`world.Events.DoorTried`（门, 谁, `DoorAttempt` Open／Unlock／Spell, 法术行号）。回 true 挡下开门或开锁；Spell（敲击术、解除魔法等对门施放）只是通知。从哪一面由处理者按位置判断。
- 推撞：`Movement.Push(world, 生物, 方向, 米, out 阻挡物)` 回实际移动距离；阻挡物是门、墙或别的放置物、生物，地形本身为 null。
- 传讯链接：`ForkMessageLink.Relay(world, 说话者, 文字, 前缀, accepts)`；`accepts(对方)` 回 false 就不送给他，反弹效果在回调里做。
系统开关 `EPICSPELLS`（默认开）。开着时手册的传奇法术页由引擎做（`ForkEpicSpells`，《传奇等级手册》p.71）：有传奇施法专长（4073）、会法术要的全部种子（`epicspellseeds.2da`），付金币（难度×9000）、经验（金币÷25）与时间（每 5 万金币 1 天，进位）就研发成功，不掷骰、不需要法术书。开关 `PRC_EPIC_GOLD_MULTIPLIER`、`PRC_EPIC_XP_FRACTION`、`PRC_EPIC_CONVO_LEARNING_DISABLE` 照用。已知法术（`EpicSpellKnown_<行>`）、种子（`EpicSeedKnown_<行>`）、放射选单专长（皮肤上的额外专长，最多 7 个）、名额都存在 PRC8 原来的地方，施放照旧走 `ss_ep_*` 脚本。请求 `epic-state`、`epic-develop { spell }`、`epic-radial { spell, on }`、`epic-release`，回应见 `NOTIFY.md`。

## 模版的戒备（需求 719）

只 PnP。下面的生物整数由模版 `Locals` 列（如 `OW_MIND_LOCKED=1`）或脚本给。

| 变量 | 作用（原书） |
|---|---|
| `OW_MINDREAD_WIS` N | 对它施侦测思想、心灵控制、心灵感应者受 1dN 感知伤害（FoW 迷雾生物，N＝4） |
| `OW_MINDREAD_TAINT` N | 同上，得 1dN 点污化（HoH 污化狂徒，N＝3）。引擎没有污化系统：点数累加在对方的 `OW_TAINT`，另发事件 `OW_ON_TAINT`（AMOUNT、SOURCE） |
| `OW_MIND_LOCKED` 1 | 以它为目标的预言系法术／异能要过施法者等级检定 DC 20＋HD（SoS 梦育生物） |
| `OW_DC_INT` 1 | 本该按感知或魅力的能力豁免 DC 可改用智力（类法术与无职业的能力；脚本自算的 DC 用 `OW_AbilityDcModifier`） |
| `OW_DC_NECROMANCY` N、`OW_DC_SLA` N | 死灵系法术 DC、类法术与超自然能力 DC 加 N（MM5 奥库斯之血，各 1）。后者算在以能力方式施放的（特殊能力列表、专长直接放出的）；脚本自算或用 cheat 指定的 DC 要脚本自己加 |
| `OW_SECRET_CLOAK` 1 | 寻找它的预言自动失败，它得知施法者名字与所在区域（维克那之血） |
| `OW_CON_DAMAGE_HALF` 1 | 受到的体质伤害减半，至少 1（寇德之血；吸取不减） |
| `OW_SOUL_SPEED` 1 | 自带精魂 1＋HD/6 点和魂能容器 `SoulSpeed`（容量相同）：每投入 1 点所有速度 +10 尺、先攻 +2（MoI 死魂僵尸） |

- 哪些法术算读心：spells.2da 的 Label 含 detectthought、readthought、probethought、mindprobe、dominat、mindcontrol、telepath、mindlink，另可用表 `fork_mindread`（列 Spell）加行。只看直接以该生物为目标的施放。
- `fork_template` 新列 `OnDeath`：生物死亡时在它身上跑的脚本（Imix 之血死亡爆炸）。
- `OW_PP_BONUS`>0 现在在桌面规则的灵能点里也算数，所以这样的生物是灵能生物、满足灵能专长先决（XPH）。
- 活化咒语（ECS）：`OW_LivingSpellReady` 之后下一个有范围形状或可对地面施的法术（召唤除外）不生效，变成一只听命的泥形：HD＝施法者等级；等级 1–6 中型、7 以上大型（用赭冻怪蓝图）；速度按法术射程慢／常／快；偏斜 AC 与豁免加值＝环级；DR 10/魔法；法术抗力 10＋施法者等级；力、体、魅 10＋环级，敏、感 7＋环级；挥击造成伤害时对目标施放该法术（范围法术以目标为中心，旁边的也会波及）；持续 1 游戏小时×HD。包卷（需求 731）：标准动作，触及内不比它大的敌人过反射 DC 10＋环级＋魅调，失败就中该法术；有两个以上可包时每轮自动做，脚本可用 `OW_Engulf`。记在泥形上的 `OW_LIVING_SPELL`（法术行＋1）`OW_LIVING_SPELL_CL` `OW_LIVING_SPELL_DC` `OW_LIVING_SPELL_META` `OW_LIVING_SPELL_UNTIL`，施法者上的 `OW_LIVING_SPELL_READY`（引擎写）。

## 「为什么不能用」查询（需求 744 第 2 项）

空清单＝引擎知道的范围内没有阻碍。键：`dead`、`not-your-turn`、`action`（参数：动作种类）、`no-uses`、`not-owned`、`ability`（属性、要几、现有几）、`prereq`、`no-slots`、`not-known`、`untrained`、`polymorphed`、`mounted`、`slot`、`level`、`proficiency`、`restriction`、`size`、`hands`、`locked`、`ruined`。对话里的技能检定选项用 `skill` 查。脚本自己的限制、模组装备事件的否决不在内。

## 神罚化身的灵魂与旱巫妖（需求 731 第 4、9 项）

- **不能以任何手段复生**：`SetLocalInt(oDead, "OW_SOUL_DESTROYED", 1)`；付了赎价 `DeleteLocalInt` 即可照常复活。DM 仍可复活。神罚化身写法：在 `OW_SOLE_FOE_WON` 指的脚本里对 `GetLocalObject(OBJECT_SELF, "OW_SOLE_FOE")` 设这个整数。
- **卡诺皮克罐**：五个罐子（物件或物品）用同一个标签，例如 `fork_rebirth` 一行 Anchor＝`{tag}_canopic`、Days＝`1d6w`（或 `OW_SetRebirth(oLich, sTag, "1d6w")`）。五个全毁才不再复生。
- **潮湿时快速医疗停止**：把旱巫妖那行 `fork_template_cond` 的 Cond 写成 `!wet`。`wet` 成立：身在水中或还没干、户外下雨、沼泽／水域地形、区域 `OW_HUMID`、或水系效果（带 Water 描述符的法术，或 `fork_spelldesc` 里列了 `Wet` 的法术：命中的那一轮，以及它的区域盖住时）。云雾术、朦胧雾等没有 Water 描述符，要在 `fork_spelldesc` 加 `Wet` 行。

## 传古透视与长效伙伴（需求 718）

- `xray`（WoL／DMG 透视戒指）：命令开、再命令关。开着时每轮看 20 尺内、侦测法术穿得过的地方（1 尺石墙挡住）：发现陷阱与暗门／隐藏物件，看穿潜行，客户端收通知 `map-sense`（`{list:[{id, bearing, distance}]}`）在小地图画圈（墙后的也画；隐形的看不到）。每天（到休息为止）前 10 分钟免费，之后每分钟 1 点体质伤害。
- `companion`（WoL 长效伙伴）：第一次从召唤自然盟友 1／3／5 级名单挑一种，记在物品上不能改；再命令一次解散；被杀后 24 小时才能再召（完好）。召唤法术不会顶掉它。引擎名单只放原版有蓝图的陆地生物：1 级凶暴鼠、猎鹰、狼；3 级凶暴狼、狮、半羊人；5 级极地熊、大型气／土／火／水元素。

## 传古能力（需求 694）

《传古武器》。物品有哪些能力：先看物品本地 `OW_LEG_N`／`OW_LEG_A<i>`／`OW_LEG_L<i>`，没有就按物品 Tag 查 `fork_legacy_item`。能力本身在 `fork_legacy_ability`（Label、Name、List、Kind、Param1、Param2、UsesPerDay、CL、DC、Desc、Prop）。一项能力在角色生命骰到了 LegacyLevel、且做过那一阶的仪式（专长 5300–5302；10 级及以下初级、16 级及以下次级、以上高级）后生效。
- `Kind`：SPELL（Param1＝spells.2da 的 Label；UsesPerDay `****` 常驻、0 随意；类法术能力，DC 取表值与 10＋环级＋魅力调整中高的；Param2 `self`／`self_swift`／`maximized`／`once_ever`）、PROP（enh_weapon、enh_armor、deflect、save_resist、skill、ability、energy_resist、immune_poison、save_mind）、FEAT（给专长）、SCRIPT（发 `OW_ON_LEGACY`）、PRC（PRC8 脚本自己给：只列出、计次、加次数，被换掉时挡掉专长或拿掉 `Prop` 那条属性）。
- 引擎自己做的 SCRIPT 能力（版本 521，按 Param1 认；Param2 是数值）。模块仍收到 `OW_ON_LEGACY`，跳过事件＝模块自己做了，引擎不做。
  - 穿戴着、能力已苏醒就一直有：`never_flatfooted`（不会措手不及）、`darkvision`（黑暗视觉，Param2 尺数）、`concealment`（隐蔽，Param2 百分比，与别的隐蔽取高）、`feather_fall`（坠落、下降按羽落）、`nondetection`（预言系法术要过 11＋施法者等级）、`regeneration_ring`（DMG 再生戒指：每游戏小时回复角色等级点生命，只回穿戴之后受的伤）。
  - 启动：`shock_charge`（Param2 如 `5d6`，下一次造成伤害的命中另加电击）；`moment_prescience`（Param2 加值；下一次攻击、豁免、先攻、技能或属性检定里先到的那一次，攻击／豁免只在加了能转成功时用掉；只 PnP；休息清掉）；`metamagic_empower`／`_maximize`／`_quicken`（同超魔权杖：下一个 Param2 环以下的法术套上，不提高法术位，60 秒内有效）；`metamagic`（当场选延时、默声、定身）；`metapsionic_empower`／`_maximize`／`_quicken`、`metapsionic`（当场选延时、扩距）：下一个 Param2 级以下的异能套上，不加点数、不耗专注。
  - 表里没有次数、随意启动：`gust`（施展 Gust of Wind）；`spell_storing`（DMG 储法戒指：合计 Param2 环；空时启动＝下一个施展的法术存进去不生效，之后启动选施放哪一个或再存；法术留在物品上，放出按存时的施法者等级与 DC）；`creature_insight`（第一次启动选一种生物类别、永久记在物品上，之后穿戴时打这类生物无视伤害减免，启动报 60 尺内有几个）。
  - 还没做、发掘页不能选：`sentient`、`become_mount`、`companion`、`xray`。
- 传古斗士（职业标签 LegacyChampion）：专长 27856／27857＝次级／高级仪式不收金币；27859＝2、5、10 级各可把一项能力永久换成同阶列表 A／D／G 里的一项；27507＝3、6、9 级各给一项每日能力多 1 次。高阶的名额可以用在低阶上。
- 请求：`legacy-open` 回应多 `abilities[{ i,row,name,level,tier,unlocked,uses,max,list,kind,desc,swapped,extra,canSwap,canAdd }]`（max −1 常驻、0 随意）；`legacy-use { i, target?, pos? }`（要穿戴着）；`legacy-swap-list { i }` 回通知 `legacy-swap-list { i, rows[{row,name,kind,uses,desc}] }`；`legacy-swap { i, row }`；`legacy-extra { i }`。做成了回新的 `legacy-open`，做不成回一行讯息。
- 自制传古（K2）：`legacyforge-perform { item, table, picks, save? }` 做初级仪式，回通知 `legacyforge-done { item }`；`legacy-ritual` 对自制传古做次级／高级仪式；`legacy-abandon {}` 放弃（1000 金、24 小时）；`legacy-open` 多 `custom`（自制传古时 `owned` = −1）。`legacy-transfer-list { i }` 回通知 `legacy-transfer-list { i, items[{id,name}] }`（自己的魔法物品与触及距离内队友身上的）。
- 自制传古（K2，续）：已有自制传古时 `legacyforge-open` 多 `owned{id,name,resref,table,abilities[{level,name}]}`，`legacyforge-perform` 对它只追加能力；`legacyforge-specials { item }` 回 `legacyforge-specials { item, rows[{value,name,plus}] }`（增强格可改选的特殊能力，选择值即行号，写物品本地字符串 `OW_LEG_X<i>`）。被毁留残片（`LegacyDiscovery.Broken`），`legacy-open` 多 `remains[{id,name,tier,cost,can,why,needSave}]`，`legacy-reforge { item, save? }` 重铸。
- 自制传古（K2，残片）：`legacy-destroy-remains { item }` 进行该物品的初级传古仪式并支付费用，永久摧毁残片（不需修复、不建立连接）；`legacy-open` 的 `remains[]` 多 `destroyCost`、`canDestroy`。
- 自制传古（K2，研究残片）：非原主人要先 `legacy-study { item }`（知识（历史）或吟游知识，两次检定：来历、初级仪式）才能重铸或永久摧毁；DC 默认 20，物品本地整数 `OW_LEG_DC` 可改。记录在残片本地整数 `OW_LEG_KNOWN_<uuid>`（1 认出、2 知仪式）、`OW_LEG_STUDIED_<uuid>`（失败时的加值）。`legacy-open` 的 `remains[]` 多 `known`、`studyWhy`。
- 护盾守卫指令（K2）：客户端请求 `guardian-open`、`guardian-shield { on }`、`guardian-store { spell }`、`guardian-release { target }`，回 `guardian-open { name, sharing, stored, spells[], targets[] }`；只认佩戴者身上护符绑定的守卫。
- 传古专长（第二章），按 feat.2da 的 LABEL 认：`ZH_LegacyChannel`、`ZH_LegacyCurative`、`ZH_LegacyEmpower`、`ZH_LegacyFocus`、`ZH_LegacyMaster`、`ZH_LegacyQuicken`、`ZH_LegacyTransfer`；可重复选的另加带数字的行（`ZH_LegacyCurative2`…），每多一行多指定一项能力。引导：直觉动作用掉一项次数全满的能力，攻击、豁免、技能 +2／+4／+6 一轮（属性检定没有对应效果）。治愈：启动指定能力时回 5／10／25 生命。强效、瞬发：指定能力各每天 3 次。专注：传古能力 DC +1。大师：每天 1 次，1 小时内按高一级算解锁（仪式仍要做过），新解锁的能力次数用完就结束。转移：标准动作碰另一件魔法物品，24 小时内由它的穿戴者用剩下的次数；每天 1 次，做过次级、高级仪式各多 1 次，每次不同能力。专长的先决条件由专长表自己写。
- 对应请求：`legacy-use` 另收 `empower`、`quicken`；`legacy-feat-pick { i, feat }`、`legacy-channel { i }`、`legacy-master {}`、`legacy-transfer { i, item }`；`legacy-open` 另回 `master`、`masterActive`、`canTransfer`，每项能力回 `lent`（转移来的，i 从 100 起）、`picks`（现在可指定给哪些专长）、`chosen`（已指定给哪些）。
- PRC8 自己启动的能力（Kind＝PRC）：可以引导、治愈，强效、瞬发、转移碰不到。
- `wizardry`（Param2＝环级）：穿戴时奥术职业该环每日法术位加上职业表给的数目（记在 `OW_LEG_WIZ`）。`dr_ranged`：穿戴时对远程攻击的 10／魔法伤害减免（效果标签 `OW_LEGACY_DR`）。`energy_resist` 的制作选择 0–4＝强酸、寒冷、电击、火焰、音波。
- 换掉 PRC8 常驻属性：同一种属性（类型、子类型、数值表）在传古物品和生物皮上的整条与 PRC8 复合加值留下的差额都拿掉，再由引擎补上仍持有的最高那一项。弹药和项链格上的不动；别的来源和它叠成一条时认不出来。客户端传古页的能力栏在 `LegacyWindow.Abilities.cs`；传古转移还没有按钮（`legacy-transfer` 只有服务器端）。

## 传古个人代价（需求 697）

自己发掘的传古物品（K2 的发掘页）用；PRC8 固定传古物品的代价仍由它自己的脚本收。C#：`ForkLegacyCost.Begin(world, 角色, 物品, 表号, 单项豁免)` 回 "" 或原因，当场付到期的各级；`Update` 升级时和传古仪式后引擎会调；`Abandon` 整笔归还（放弃仪式的 24 小时与 1000 金由页面自己收）；`PaidLevel`。
- 到期级数＝角色生命骰，且不超过做过的仪式那一阶（初级到 10、次级到 16、高级到 20；专长 5300–5302）。
- 攻击、豁免、技能检定、施法者／显能者等级是“那一级起的总减值”；生命值、技能点、灵能点逐级累加；法术位在该环位最多的那个职业上少一格。
- 技能点先扣未用的，再从级数最高的技能一级级扣；归还时原样还回。
- 付不出（没有那一环的法术位、技能点或灵能点不够）就停住并告诉玩家，之后能付了再接着付；停住期间更高级的传古能力不苏醒。
- 物品被毁（一秒后世界上已没有同一 UUID 的物品）整笔归还；持有者下线带走物品不算。角色不在线时物品被毁不会自动归还。
- 没做：PRC8 脚本自己算的施法（新版法术书职业）看不到法术位和施法者等级减值；重铸后重新付代价要页面再调 `Begin`。

## 奥术恢复阻止与联系物（需求 734 第 2、3 项）

两套规则都有；经典模式窥视不吃豁免调整（`OW_ScrySaveModifier` 回 0）。

- 梦魇术（PHB：接下来 24 小时无法恢复奥术）：`OW_BlockArcaneRest(目标, 24)`。期间休息照常回生命、神术、类法术能力、异能与专长次数；奥术职业（classes.2da Arcane）用掉的预备法术仍是用掉的，自发施法者用掉的法术位不回。时间按游戏日历的小时算；再次施加取较长的一段；0 解除。记在生物整数 `OW_NO_ARCANE_UNTIL`，随存档。PRC 自带法术书（存在变量里的）不受影响。
- 联系物（PHB 274 页：肖像或画像 -2、所有物或衣物 -4、身体部分 -10）：
  - 所有物：生物穿戴过的装备（生物爪牙与皮不算），或带着之后离手的物品（被偷、给人、丢下、卖掉、被拿走），物品字符串 `OW_OWNED_BY` 记最近 8 个这样的生物（按标签与名字认）。以前的旧物品没有纪录。
  - 画像与身体部分：脚本用 `OW_SetItemConnection(物品, 对象, OW_CONNECTION_LIKENESS／OW_CONNECTION_BODY_PART)` 指定（剪下的头发、指甲、画师画的像等），记在物品整数 `OW_LINK_`＋对象。
  - `OW_ScryConnection(观看者, 目标)` 回观看者身上与包里最强的一种，接着传给 `OW_ScrySaveModifier(观看者, 目标, 联系)`。

## 假象、取最小与场景火（需求 735 第 1、2、6 项）

- 信以为真的危险（只 PnP）：`OW_BelieveHazard(生物, 地点, 半径米, 秒)`。没有玩家操控的生物寻路绕开那个圆，直走也不踏进去；别人什么都看不到。半径 0 忘掉全部。生物已经站在圆里时那个圆不算。
  - 把某人认成同伴：用原版 `SetIsTemporaryFriend(那个人, 受骗者, TRUE, 秒)` 加清掉受骗者的动作。
  - 假的声音：让受骗者 `ActionMoveToLocation` 走过去。
- 取最小（两套规则）：见《下一个可变效果取最小》。属性伤害等只认走法术脚本的那一份（法术编号 ≥ 0），且脚本掷出的超出部分要能放进那个数值里才算它的。
- 场景的火：带整数 `OW_FIRE` 的置放物、触发区、不是法术放的区域。
  - 水系或湿的法术（法术描述符 Water／fork_spelldesc 的 Wet）落点 3 米内的场景火熄灭；法术造的火区不受影响（要解除）。
  - `OW_LightFire(物件, 燃料秒)` 点起来并交给引擎看顾：0＝不会烧完；再叫一次重新添燃料（脚本想让它一直烧就定时叫）。看顾中的火站在水面上或燃料用完也会熄。
  - `OW_PutOutFire`、`OW_IsFireBurning`。熄灭时触发事件 `OW_ON_FIRE_OUT`（物件自己，事件资料 CAUSE＝water／fuel／script），物件上的视觉特效移除；物件整数 `OW_FIRE_TEMP`＝1 的直接销毁。置放物本身的燃烧动画由监听事件的脚本关。

## 污化（需求 731 第 11 项）

《惊骇英雄》第四章。只 PnP。两条轨道：0＝肉体腐败（比体质）、1＝精神堕落（比感知）。

- 门槛（表 4-1，按未加值的属性每 4 点一档）：轻度、中度、重度，超过重度即失去角色。邪恶亚种与不死生物不受任何坏处，有效点数＝魅力/2（不死 +1、异界 +2）。
- 得点 `OW_GainTaint(生物, 轨道, 点数, 豁免DC＝0)`（DC>0 时强韧／意志过了不得）。总点数超过属性调整值时再豁免 DC 15＋总点数：肉体＝恶心／呕吐，精神＝晕眩／震慑 1d4 轮。越过重度：肉体者死亡，两轨都记 `OW_TAINT_LOST` 并发事件（污化仆役、污化狂徒模板由模组或模版线套用）。
- 某阶段保持 24 游戏小时就定型：每轨掷一次 d10 定行，各阶段取同一行（表 4-2、4-3）。数值类症状引擎直接给加减值；每个症状都设 `OW_TAINT_C|D＋阶段＋_＋行`＝1。`fork_taint.2da`（Kind C|D、Row 1–10、Stage 1–3、Grants）可替换数值；Grants 用 `项=值;…`，项同 `OW_Grant`，另有 `StrSkills` 一类（该属性的全部技能）与 `HPPerHD`。
- 减点 `OW_ReduceTaint(生物, 轨道, 点数, 方式)`：0 一般治疗（定型的阶段降不下去）、1 赎罪术、2 愿望／奇迹（降一整个阶段，点数忽略）。移除诅咒、移除疾病、医疗术、复原术、高等复原术落在身上时引擎自动按书减点，每种每天一次；赎罪、愿望、奇迹由脚本叫。
- `OW_TaintPoints`、`OW_TaintStage`（0 无、1 轻、2 中、3 重、4 失去）。专长先决：feat.2da `ForkReqCorruption`、`ForkReqDepravity` 填阶段 1–3。
- 污化吸收物、善行功业、圣泉、邪恶神职者受罚、侦测邪恶显示：由模组脚本按上面的函数做。

## 传说地点通用入口（需求 763）

只 PnP。模组不用放任何东西。

- 请求 `legend-travel {id}`、`legend-return {}`、`legend-travel-state {id}`（只查）；通知 `legend-travel-state {inside, id, canTravel, why}`。why＝空｜classic｜unknown｜dead｜inside｜combat｜enemies｜forbidden｜not-inside。模块整数 `OW_LEGEND_TRAVEL`＝-1 关闭；出发区域禁传送（`PRC_DISABLE_TELEPORTATION_IN_AREA` 的离开位）或被锚住时 forbidden。
- 场景：`fork_legendloc` 的 `Scene`（区域 resref，缺省 ow_leg_buss／crown／thief／frog／heward／spire／wyrm／shell／otyugh）；这九个缺省场景引擎自带（模组有同名区域则用模组的）；`Scene` 指的资源不存在时由引擎铺一块空地。入口路点标签 `OW_LEGEND_ENTRY`。返回时回出发点（出发区域不在了回模组入口），场景没人就销毁；跟随者随主人走。
- 试炼（原本等模组脚本的地点）：`Trial` 欄或内建值，步骤用 `|` 隔开：`skill:技能Label:DC`（没有这个技能时用力量）、`ability:0-5:DC`、`chance:面:坏点`、`fight:champion`（与挑战者同样的对手）、`item:标签`。抵达时自动开始，`legend-loc {action:"trial"}` 重试，失败要过一天。
- 食腐兽洞穴：`legend-loc {action:"endure"}` 一次熬过剩下的时间（推进游戏日历）。`legend-loc` 通知里 `trial`／`endure` 为真时可显示按钮。


## 后天兽化症的治疗与传染（需求 767 第 4、5 项）

只 PnP。依据《怪物图鉴》兽化人条。“后天”＝标签以 `LycanAcq` 开头的模版。

- 治疗（取下还在等待生效的与已套上的模版）：①咬后 1 小时内服颠茄（脚本 `OW_LycanCure(病人, OW_LYCAN_BELLADONNA, 医者)`）：只有一次机会，强韧 DC 20，医者的医疗技能比病人强韧高时取医疗；颠茄本身有毒（强韧 DC 13，失败力量伤害 1d6）。②咬后三天内，12 级以上牧师以牧师法术施展移除疾病或医疗术（引擎自动）。③满月日施展移除诅咒或破除结界（引擎自动），意志 DC 20。
- 传染：`SpreadHit`＝bite 时，咬槽的天生武器才算；爪槽（咬槽另有武器时）与引擎给的 72 号天生武器（模版的双爪）不算。传的是 `LycanAcq…` 时，双方体型差超过一级不传。
- 返回值：1 治好、0 豁免失败、-1 没有后天兽化症、-2 时机不对、-3 颠茄已试过。

## 凝视攻击（需求 771，只 PnP）

依据：怪物图鉴 3.5 名词解释 “Gaze (Su)”。

- 凝视者：`OW_SetGaze(生物, 脚本, 尺数=30)`。范围内、看得见它的生物在**自己回合开始**时各受一次：脚本跑在凝视者身上，读对象变量 `OW_GAZE_TARGET`，豁免与效果由脚本做（豁免种类沿用 `OW_GAZE`）。回合只在战斗中有，战斗外不受。
- 不受：目盲、看不见凝视者（隐形等）、同类（挂同一个凝视脚本）。凝视者睡着、石化、死亡时没有凝视。
- 盟友按移开视线算（一半回合不用豁免）。
- 对手的选择 `OW_GAZE_GUARD`：1 移开视线（一半回合不用豁免；凝视者对它有 20% 隐蔽）、2 闭眼（不用豁免；它等同看不见任何东西）。
- 玩家：一场战斗第一次碰到凝视时跳选单；之后可用快捷栏上方的三个钮随时改（请求 `gaze-guard {mode}`，通知 `gaze-state {gazers, mode}`）。离开所有凝视范围后的下一回合自动睁眼。
- 凝视者花标准动作指定一个目标：能力脚本先用 `OW_GazeReaches(自己, 目标)`，返回 1 才做豁免。

## 角色页资料（需求 772 第 3、6、7 项）

`character-sheet` 另外带：
- `languages[{id, name, source, literate}]`：`source`＝`race`／`feat`／`learned`（智力奖励名额和技能点学的都算 learned，角色资料没有分开记）。经典规则为 null。`languagePicks`＝还能选几种。请求 `learn-languages` 打开模组的学语言窗口（与进场、升级时同一个）。
- `levels[{level, class, className, hp, feats[{id,name}], skillPoints, ability}]`：照升级纪录；`skillPoints` 是这一级加的技能级数；`ability` -1 表示没加属性。
- `favoredClass`（classes.2da 行，-1＝取最高职业）、`xpPenalty`（多职经验惩罚百分比）、`levelAdjustment`、`ecl`（总等级＋等级调整）。
- `resources[{key, feat, name, icon, left, max, per, class}]`：有每日次数的专长能力，一个次数池一行；`per`＝`day`／`week`；`class`＝靠升级给该专长的职业，-1 表示不是。

## 灵光压制与几项模版效果（需求 780，只桌面规则）

- `fork_auraeffect` 新选填列：`SaveImmune`（游戏小时；**只有豁免成功**的生物这么久不再受影响，失败的照 `Period` 再来。旱巫妖绝望灵光填 24，`Cooldown` 留空）；`Suppress`＝1 表示携带者可以按住它；`SuppressCost`（如 `Str:1`：每按住满一分钟受 1 点力量伤害）；`Name`（按钮用的 strref，空＝Label）。
- Target 新词：`notkind`（不含自己也带这个灵光的）、`notimmune`（Effect 是 negative／positive 时不含免疫该能量的；负能量还排除不死生物、构装与免疫负向等级者）。
- 按住：生物整数 `OW_AURA_OFF_<LABEL 大写>`；玩家用快捷栏上方的按钮（请求 `aura-suppress {label, off}`，按住是标准动作、放开免费；通知 `aura-state {auras:[{label,name,off}]}`）；脚本 `OW_SuppressAura`。昏迷、睡着时照样生效。
- 修正：`Cooldown` 的游戏小时现在按模块的小时长度算（原来固定当 3600 秒）。
- `fork_template_cond` 新条件词 `fog`：身在云、烟、雾类区域效果里（迷雾生物躲藏 +8）。
- `fork_template` 的 `BloodDrain` 新词 `cap`：一游戏小时内吸的体质点总数不超过自己的体质调整值（半吸血鬼：`1d4:temp5:cap`）；吸血所得临时生命持续一游戏小时。
- 效果标签以 `OW_KEEP_REST` 开头的，休息不会清掉，仍可被解除（`OW_KeepThroughRest`）。
- `OW_SetWatched(守望者, 对象)`：守望者是玩家时，对象的状况（安然无恙、受伤、无法行动、失去意识、死亡）变化就告诉他连同所在区域（BoED 神圣守望者）。传送过去和观看由模版自己的能力做。
- 生物整数 `OW_SOUL_DEFENSE` 1（MoI 死魂僵尸的魂能防御）：精魂 1＋HD/6 点（与 `OW_SOUL_SPEED` 共用同一池），容器 `SoulDefense` 容量 1＋HD/6，每投 1 点护甲等级与所有豁免 +1 洞察；这样的生物没有魂能职业也能打开精魂分配窗。
