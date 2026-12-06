using System.Numerics;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Scripting.Functions;
using OpenWinter.Net;

namespace OpenWinter.Game.DungeonMaster;

/// <summary>
/// Request 487: the DM commands an NPC without possessing it (emote, move-to, follow, attack, stop). Like a script's Action* call but the order
/// takes the place of what the creature was doing. Each raises NWNX_ON_DM_&lt;VERB&gt;_BEFORE/_AFTER (NUM_TARGETS, TARGET_1 and the verb's keys;
/// a skip cancels it) and returns false when the order does not apply: the target must be a living non-player creature that is not a DM's
/// avatar and takes orders (not SetCommandable(FALSE)).
/// </summary>
public static partial class DMActions
{
    /// <summary>Whether <paramref name="target"/> can be ordered about by the DM.</summary>
    public static bool CanCommand(GameObject target) =>
        target is Creature { IsPC: false, DMOwner: null, IsDead: false, IsDestroyed: false } && ActionQueues.Accepts(target);

    /// <summary>Emote: plays animation <paramref name="animation"/> (ANIMATION_*; looping ones for <paramref name="seconds"/>), in place of the current actions.</summary>
    public static bool Emote(World w, DmActor s, GameObject target, int animation, float seconds)
    {
        if (!CanCommand(target) || animation < 0) return false;
        var data = DungeonMasterSystem.Targets(target); data["ANIMATION"] = I(animation); data["DURATION"] = F(seconds);
        return Single(w, s, "EMOTE", data, () =>
        {
            Order(w, target);
            target.Actions.Add(new AnimationAction { Animation = animation, Speed = 1, Duration = Math.Max(0, seconds) });
            return true;
        });
    }

    /// <summary>Move-to: walks (or runs) to a point of the creature's own area.</summary>
    public static bool MoveTo(World w, DmActor s, GameObject target, Vector3 pos, bool run)
    {
        if (!CanCommand(target) || target.Area == null) return false;
        if (target.Area.Walkmesh.HighestGround(pos.X, pos.Y) is { } z) pos.Z = z;
        var data = DungeonMasterSystem.Targets(target);
        data["POS_X"] = F(pos.X); data["POS_Y"] = F(pos.Y); data["POS_Z"] = F(pos.Z); data["RUN"] = run ? "1" : "0";
        return Single(w, s, "MOVE_TO", data, () =>
        {
            Order(w, target);
            target.Actions.Add(new MoveAction { Target = pos, Run = run, PassClosedDoors = true });
            return true;
        });
    }

    /// <summary>Follow: keeps close to another object (<c>ActionForceFollowObject</c>, 2 m) until it is told to stop or do something else.</summary>
    public static bool Follow(World w, DmActor s, GameObject target, GameObject leader)
    {
        if (!CanCommand(target) || leader == target || leader.IsDestroyed || leader is Areas.Area or Module) return false;
        var data = DungeonMasterSystem.Targets(target); data["LEADER"] = DungeonMasterSystem.Hex(leader.Id);
        return Single(w, s, "FOLLOW", data, () =>
        {
            Order(w, target);
            target.Actions.Add(new CommandFunctions.FollowAction { Leader = leader.Id, Distance = 2f });
            return true;
        });
    }

    /// <summary>Attack: goes for another object (<c>ActionAttack</c>); a creature, door or placeable in the same area that is not already dead.</summary>
    public static bool Attack(World w, DmActor s, GameObject target, GameObject victim)
    {
        if (!CanCommand(target) || victim == target || victim.IsDestroyed || victim.Area != target.Area || victim.Area == null
            || victim is not (Creature or Door or Placeable) || Rules.HitPoints.IsDead(victim)) return false;
        var data = DungeonMasterSystem.Targets(target); data["VICTIM"] = DungeonMasterSystem.Hex(victim.Id);
        return Single(w, s, "ATTACK", data, () =>
        {
            Order(w, target);
            CombatFunctions.OrderAttack(w, target, victim, passive: false);
            return true;
        });
    }

    /// <summary>Stop: clears the creature's actions and halts it.</summary>
    public static bool Stop(World w, DmActor s, GameObject target) => CanCommand(target) && Group(w, s, "STOP", target, () =>
    {
        Order(w, target);
        return true;
    });

    /// <summary>A DM's order takes the place of what the creature was doing.</summary>
    static void Order(World w, GameObject target)
    {
        ActionQueues.Clear(w, target);
        if (target is Creature c) c.MoveDirection = Vector3.Zero;
    }

    /// <summary>
    /// Request 488: narration from the DM. <paramref name="target"/> a player's creature: to that player; an area: to the players in it; null: to
    /// the players of the actor's own area (a system without a body: everyone). <paramref name="style"/> 0 plain, 1 scene title, 2 whisper;
    /// <paramref name="from"/> the name shown (empty: "城主"). Event NWNX_ON_DM_NARRATE (TEXT, STYLE, FROM; NUM_TARGETS and TARGET_1 when aimed).
    /// </summary>
    public static bool Narrate(World w, DmActor s, string text, GameObject? target, int style, string from = "")
    {
        if (text.Trim().Length == 0) return false;
        NarrateScope scope;
        if (target == null) scope = s.Creature?.Area is { } here ? NarrateScope.Of(here) : NarrateScope.All;
        else if (target is Creature { HasPlayer: true } pc) scope = NarrateScope.Of(pc);
        else if (target is Areas.Area area) scope = NarrateScope.Of(area);
        else return false;                                                  // an object that cannot be told anything
        var data = target != null ? DungeonMasterSystem.Targets(target) : new Dictionary<string, string>();
        data["TEXT"] = text; data["STYLE"] = I(style); data["FROM"] = from;
        return Single(w, s, "NARRATE", data, () => w.Narrate(text, scope, style, from) > 0);
    }

    /// <summary>
    /// Request 491: the DM has a creature roll a check — <paramref name="kind"/> "skill" (id: a skills.2da row), "save" (1 Fortitude, 2 Reflex, 3 Will) or "ability" (0–5) — against
    /// <paramref name="dc"/>; the players see it in their combat log with <paramref name="reason"/> and the DM's connection gets the numbers as a message.
    /// Event NWNX_ON_DM_CHECK (TYPE, ID, DC, REASON). Server-side systems use <see cref="Rules.ForkChecks.Request"/> directly for the result.
    /// </summary>
    public static bool Check(World w, DmActor s, GameObject target, string kind, int id, int dc, string reason)
    {
        int k = kind.ToLowerInvariant() switch { "skill" => Rules.ForkChecks.Skill, "save" => Rules.ForkChecks.Save, "ability" => Rules.ForkChecks.Ability, _ => -1 };
        if (target is not Creature { IsDead: false } c || !Rules.ForkChecks.Valid(w, k, id)) return false;
        var data = DungeonMasterSystem.Targets(target); data["TYPE"] = kind.ToLowerInvariant(); data["ID"] = I(id); data["DC"] = I(dc); data["REASON"] = reason;
        return Single(w, s, "CHECK", data, () =>
        {
            if (Rules.ForkChecks.Request(w, c, k, id, dc, reason) is not { } r) return false;
            if (s.Session?.Creature is { } me)
                w.Output?.SendMessage(me, $"{c.Name.Resolve(w.Resources.Talk)}: {kind} {id} — {r.Roll} + {r.Bonus} = {r.Total} vs DC {r.Dc}: {(r.Success ? "success" : "failure")}{(r.Immune ? " (immune)" : "")}");
            return true;
        });
    }
}
