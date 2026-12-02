using System.Globalization;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Scripting;
using OpenWinter.Game.WorldObjects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// 接口 142: an area of effect that can't be seen until a Search check finds it (PHB 3.5 spike stones: hard to see
/// on the ground, found like a magic trap). The DC rides on the effect's fourth string as "OW_HIDE:dc" (next to
/// 接口 140's OW_SHAPE). Its maker and the players on its side know it from the start; everyone else on a player's
/// side searches it like a trap (the engine's trap search: every round within reach, half the skill outside detect
/// mode, DCs over MAX_NON_ROGUE_DETECT_LEVEL rogues only). A player is told of it once they or their associates find
/// it. What it does to those inside is unchanged. The classic rules: always seen.
/// </summary>
public static class ForkHiddenAreas
{
    public const string Mark = "OW_HIDE:";

    /// <summary>Test hook: the Search check (creature, DC).</summary>
    public static Func<Creature, int, bool>? Check;

    /// <summary>Marks the area-of-effect parts of <paramref name="e"/> hidden behind Search DC <paramref name="dc"/>; null for no DC.</summary>
    public static Effect? Hide(Effect e, int dc)
    {
        if (dc <= 0) return null;
        ForkAreaShapes.SetToken(e, Mark, dc.ToString(CultureInfo.InvariantCulture));
        return e;
    }

    /// <summary>Makes a new area-of-effect object hidden when its effect says so (PnP rules only): its maker's side knows it.</summary>
    public static void Apply(World w, Effect e, AreaOfEffect aoe)
    {
        if (ForkAreaShapes.Token(e, Mark) is not { } v || !int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out int dc)
            || dc <= 0 || !Combat.ForkClassRules.Pnp(w)) return;
        aoe.HideDC = dc;
        if (w.Get<Creature>(aoe.Creator) is { } maker)
        {
            aoe.FoundBy.Add(maker.Id);
            if (TrapSystem.PlayerOf(w, maker) is { } pc) aoe.FoundBy.Add(pc.Id);
        }
    }

    /// <summary>Whether the creature's player knows the area of effect is there.</summary>
    public static bool Known(World w, AreaOfEffect aoe, Creature c) =>
        aoe.HideDC <= 0 || aoe.FoundBy.Contains(c.Id) || SameSide(w, aoe, c);

    /// <summary>The maker's party (a player's faction) knows it too.</summary>
    static bool SameSide(World w, AreaOfEffect aoe, Creature c)
    {
        if (w.Get<Creature>(aoe.Creator) is not { } maker) return false;
        var mine = TrapSystem.PlayerOf(w, maker) ?? maker;
        var theirs = TrapSystem.PlayerOf(w, c) ?? c;
        return mine == theirs || (w.Factions.FactionOf(mine) is int f && f == w.Factions.FactionOf(theirs) && mine.IsPC && theirs.IsPC);
    }

    /// <summary>Tells the players in <paramref name="area"/> who know the area of effect (everyone when it isn't hidden).</summary>
    public static void Notify(World w, string kind, AreaOfEffect aoe, Areas.Area area, object data)
    {
        if (w.Output is not { } output) return;
        if (aoe.HideDC <= 0) { output.Notify(kind, area, data); return; }
        foreach (var o in area.Objects.ToArray())
            if (o is Creature { IsPC: true } pc && Known(w, aoe, pc)) output.Notify(kind, area, data, pc);
    }

    /// <summary>Every round each searcher on a player's side within reach gets a Search check against each hidden area.</summary>
    public static void Search(World w, IEnumerable<AreaOfEffect> aoes)
    {
        Skills.SkillSystem? skills = null;
        foreach (var aoe in aoes)
        {
            if (aoe.HideDC <= 0 || aoe.IsDestroyed || aoe.Area is not { } area) continue;
            foreach (var o in area.Objects.ToArray())
            {
                if (o is not Creature { IsDead: false } c || Known(w, aoe, c) || !TrapSystem.IsPlayerSide(w, c)) continue;
                if (aoe.NextSearch.TryGetValue(c.Id, out double next) && w.Time < next) continue;
                skills ??= w.System<Skills.SkillSystem>();
                float reach = Skills.SkillSystem.ActiveDetect(w, c) ? skills.ActiveSearchRange : skills.PassiveSearchRange;
                if (aoe.EdgeDistance(c.Position) > reach) continue;
                aoe.NextSearch[c.Id] = w.Time + Skills.SkillSystem.RoundSeconds;
                if (Check?.Invoke(c, aoe.HideDC) ?? skills.SearchCheck(c, aoe.HideDC)) Found(w, aoe, c);
            }
        }
    }

    /// <summary>
    /// The creature found the hidden area (or a script showed it to it: a detect magic): it, its player and the
    /// player's associates know it, and the player is shown it. False when it already knew.
    /// </summary>
    public static bool Found(World w, AreaOfEffect aoe, Creature c)
    {
        if (Known(w, aoe, c)) return false;
        var pc = TrapSystem.PlayerOf(w, c);
        bool told = pc != null && Known(w, aoe, pc);
        aoe.FoundBy.Add(c.Id);
        if (pc == null) return true;
        aoe.FoundBy.Add(pc.Id);
        if (!told && pc.Area == aoe.Area && aoe.CreatedData != null && w.Output is { } output)
        {
            output.Notify("aoe-created", aoe.Area!, aoe.CreatedData, pc);
            output.SendFeedback(pc, "发现了一处隐藏的魔法区域。", FeedbackKind.UseSkill);
        }
        return true;
    }
}
