using OpenWinter.Game.Objects;
using OpenWinter.Game.Spells;
using System.Text.Json;

namespace OpenWinter.Game.Requests;

/// <summary>Client requests for casting spells, counterspelling and resting.</summary>
static class SpellRequests
{
    /// <summary>
    /// The player casts a spell: {spell, target (object id) or pos [x,y,z], class (-1 any), meta (255 any),
    /// domain (0), spontaneous (bool)}. Uses the player's own slots (never a cheat cast).
    /// </summary>
    [ClientRequest("cast-spell")]
    static void CastSpell(Request r)
    {
        int spell = r.Int("spell", -1);
        if (!SpellTable.Exists(r.World, spell) || r.Player.Area == null) return;
        bool pnp = r.Bool("pnp");
        Rules.ForkCastTargets.Picked(r.Player, null);   // a list left by a feat that never cast its rays
        var action = new CastSpellAction
        {
            Spell = spell, MetaMagic = r.Int("meta", SpellSlots.MetaAny), Class = r.Int("class", -1),
            DomainLevel = r.Int("domain", 0), Spontaneous = r.Bool("spontaneous"), FromPlayer = true,
            FormAbility = r.Bool("form"),
        };
        // 玩家多挑的目标（灼热射线各道、分裂射线、连锁法术次要目标）；有带清单才算，空清单 = 其余都打第一个
        if (r.Element("targets") is { ValueKind: System.Text.Json.JsonValueKind.Array } extra)
            action.ExtraTargets = extra.EnumerateArray().Take(Rules.ForkCastTargets.Max).Select(e => e.TryGetUInt32(out uint u) ? u : GameObject.InvalidId).ToList();
        // Current classic/modern HUD requests omit the domain argument. Resolve
        // that UI choice against the player's own prepared slots only; script
        // ActionCastSpell and an explicit domain=0 retain native exact semantics.
        if (r.Element("domain") == null && !action.Spontaneous)
            action.DomainLevel = SpellSlots.InferDomainLevel(r.World, r.Player, spell, action.MetaMagic, action.Class, anyMetaInClass: true);
        var target = r.World.Get(r.Id("target"));
        if (target != null)
        {
            // An item target is the player's own or one lying on the ground nearby, never another's inventory.
            if (target is Item item && (item.Area == null ? !r.Owns(item) : item.Area != r.Player.Area)) return;
            if (target is not Item && target.Area != r.Player.Area) return;
            action.Target = target.Id;
        }
        else if (r.Element("pos") != null) action.TargetLocation = new Location(r.Player.Area.Id, r.Vec("pos"), 0);
        else action.Target = r.Player.Id;
        // A swift or immediate psionic power is not queued: it happens now (fork_powers.2da Action).
        if (!action.FormAbility && Rules.ForkPsionics.ManifestAtOnce(r.World, r.Player, spell, action.Class, action.Target, action.TargetLocation)) return;
        // 法术柄施法（眼魔法师）：自由动作，不排队、不占标准动作；每柄每轮一次与同方向三个由动作自己把关
        if (!action.FormAbility && action.WouldUseStalk(r.World, r.Player))
        {
            action.TurnCostOverride = Combat.TurnEconomy.Free;
            if (r.World.ActGates.Ask(r.Player).HasFlag(ActHold.Hold)) { r.World.Output?.SendMessage(r.Player, "It is not your turn."); return; }
            if (action.Queued(r.World, r.Player)) CastSpellAction.RunAtOnce(r.World, r.Player, action);
            return;
        }
        // PnP 回合选项：一轮一个标准动作；瞬发（法术位自带、自动瞬发或突发瞬发）算迅捷动作；全力攻击中途不能再施法
        int castCost = action.WouldQuicken(r.World, r.Player) ? Combat.TurnEconomy.Swift : Combat.TurnEconomy.Standard;
        // A 20th-level Spellthief may pay with stolen energy as an immediate action.
        bool immediate = Rules.ForkSpellthief.PaysImmediately(r.World, r.Player, action);
        if (immediate) castCost = Combat.TurnEconomy.Immediate;
        else if (Rules.ForkSpellActions.Cost(r.World, r.Player, spell) is not Combat.TurnEconomy.None and var byFeat) castCost = byFeat;   // fork_spellaction
        action.TurnCostOverride = castCost;
        bool queued = false;
        string? why = null;
        if (pnp && action.MultitaskRefusal(r.World, r.Player, castCost) is { } multi) { r.World.Output?.SendMessage(r.Player, multi); return; }
        if (!action.RidesBonus(r.World, r.Player, castCost) && Combat.TurnEconomy.Check(r.World, r.Player, castCost, pnp) is { } blocked)
        {
            // 本轮动作已用完 → 不拒绝，排队等下一轮开始再放（主人指定的口径）
            if (!pnp) { r.World.Output?.SendMessage(r.Player, blocked); return; }
            queued = true;
            why = blocked;
        }
        if (immediate && !queued) { Rules.ForkSpellthief.CastNow(r.World, r.Player, action); return; }
        if (action.Queued(r.World, r.Player))
        {
            if (queued)
            {
                ActionQueues.EnqueuePlayerTask(r.World, r.Player, new WaitForNextRoundAction { Inner = action });
                r.World.Output?.SendMessage(r.Player, (why ?? "") + " spell queued; it is cast when the next round starts.");
            }
            else ActionQueues.EnqueuePlayerTask(r.World, r.Player, action);
        }
    }

    /// <summary>
    /// 快速增益（一键 buff）：按客户端给的清单排入施法。
    /// 清单每一条都走 <see cref="SpellSlots.Find"/>，挑不到法术位就跳过——与手点法术书同一条路。
    /// party = true 时对队友各放一次；自身型法术（Range 为 P）只对自己放，不给队友空耗法术位。
    /// </summary>
    [ClientRequest("cast-buff-set")]
    static void CastBuffSet(Request r)
    {
        if (r.Player.Area == null) return;
        if (r.Element("spells") is not { ValueKind: JsonValueKind.Array } list) return;
        // 只在周围没有敌人时可用：自己正在交战，或者附近（30 米内）还有敌对生物，都拒绝
        if (r.Player.InCombat || EnemyNearby(r, r.Player))
        {
            r.World.Output?.SendMessage(r.Player, "Quick buff can only be used with no enemies nearby.");
            return;
        }
        // 瞬间施放：一口气加在身上，省掉吟唱时间与动画；法术位、CL、超魔照常。
        // 主机（World.BuffInstant）开了才算；客户端的 instant 只能用来不要它。
        bool instant = r.World.BuffInstant && r.Bool("instant");
        // 目标：0 表示自己；否则必须是同区域、还活着、且确实在队伍/随从里的生物，其余一律回落为对自己。
        var ally = r.Id("target") is var tid && tid != 0 && tid != r.Player.Id ? r.World.Get<Creature>(tid) : null;
        if (ally != null && (ally.Area != r.Player.Area || ally.IsDead
            || !Society.AssociateService.AllAssociates(r.World, r.Player).Any(a => a.Id == ally.Id)))
            ally = null;

        int queued = 0;
        foreach (var e in list.EnumerateArray())
        {
            int spell = e.TryGetProperty("spell", out var sp) && sp.TryGetInt32(out int s) ? s : -1;
            if (!SpellTable.Exists(r.World, spell)) continue;
            int cls = e.TryGetProperty("class", out var c) && c.TryGetInt32(out int ci) ? ci : -1;
            int meta = e.TryGetProperty("meta", out var m) && m.TryGetInt32(out int mi) ? mi : SpellSlots.MetaAny;
            if (SpellSlots.Find(r.World, r.Player, spell, meta, cls, 0, spontaneous: false, anyMetaInClass: true) == null) continue;
            // 范围是「自身」的法术不管选了谁都只对自己放，不给别人空耗法术位
            var who = SpellTable.IsPersonal(r.World, spell) || ally == null ? r.Player : ally;
            ActionQueues.EnqueuePlayerTask(r.World, r.Player, new CastSpellAction
            {
                Spell = spell, Target = who.Id, MetaMagic = meta, Class = cls, FromPlayer = true, Instant = instant,
            });
            queued++;
        }
        // 成功、以及"没有能放的法术"都不提示；只有被敌人挡住才在聊天栏说一句（在方法开头处理）
        _ = queued;
    }

    /// <summary>同区域内 30 米内还有活着的敌对生物。</summary>
    static bool EnemyNearby(Request r, Creature pc)
    {
        if (pc.Area is not { } area) return false;
        foreach (var c in area.Objects.OfType<Creature>())
        {
            if (c == pc || c.IsDead || c.Area != area) continue;
            if (System.Numerics.Vector3.Distance(c.Position, pc.Position) > 30f) continue;
            if (r.World.Factions.ReputationOf(c, pc) <= FactionTable.HostileTo) return true;
        }
        return false;
    }
    [ClientRequest("counterspell")]
    static void Counterspell(Request r)
    {
        if (!ActionQueues.Accepts(r.Player) || r.World.Get<Creature>(r.Id("target")) is not { } target || target.Area != r.Player.Area) return;
        ActionQueues.Clear(r.World, r.Player);
        r.Player.Actions.Add(new CounterSpellAction { Target = target.Id });
    }

    /// <summary>The rest button.</summary>
    [ClientRequest("rest")]
    static void Rest(Request r)
    {
        // Not while the player may not act (dying, dazed, a script's SetCommandable).
        // Driving a companion, the button rests her own character: the companion would rest as creatures do, at
        // once and past the module's rest script, the no-rest areas and the hours between rests.
        var who = OpenWinter.Game.Players.FamiliarPossession.Own(r.Player);
        if (!ActionQueues.Accepts(who) || who.IsDying) return;
        ActionQueues.Clear(r.World, who);
        who.Actions.Add(new RestAction());
    }
}
