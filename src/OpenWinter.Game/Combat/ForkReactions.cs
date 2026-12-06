using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Spells;

namespace OpenWinter.Game.Combat;

/// <summary>Request 429: the moments an immediate action may answer (RC "Immediate Actions", CAd, ToB counters; the names fork_reaction.2da Event uses).</summary>
public enum ReactionEvent { Any, AttackDeclared, AttackHit, BeforeDamage, BeforeSave, ProvokesOpportunity, FoeMoves, HitPointsZero, FoeCasts, AllyAttacked }

/// <summary>One thing the creature could do in answer: a spell or a feat, the action it costs and why not when it can't.</summary>
public readonly record struct ReactionOption(string Kind, int Id, int Cost, TurnRefusal Refusal)
{
    public bool Allowed => Refusal == TurnRefusal.None;
}

/// <summary>
/// The registry of immediate-action abilities (request 429, tabletop rules only): fork_reaction.2da (Event, Kind, Id, Cost) says which spell (Kind Spell,
/// a spells.2da row) or feat (Kind Feat, a feat.2da row) answers which moment; Event is a <see cref="ReactionEvent"/> name, Cost an action name as
/// fork_feataction writes it (empty: Immediate). <see cref="For"/> lists, for a creature and a moment, those it has (a spell it can cast now, a feat it holds with
/// uses left) and each with the answer of the turn rules (a flat-footed creature may not take an immediate action: "surprise"). The turn-based layer asks it at the
/// moment itself (an attack declared, a blow that hit, damage about to be dealt, a save to be rolled, an attack of opportunity drawn, a foe moving, hit
/// points falling to 0, a foe casting); this class only answers, it takes no action.
/// </summary>
public static class ForkReactions
{
    public const string Table = "fork_reaction";

    /// <summary>The module event (script OBJECT_SELF the ally, ATTACKER and VICTIM) an attack on a creature raises for each friend within <see cref="AllyReach"/> that has a fork_reaction row for <see cref="ReactionEvent.AllyAttacked"/> (request 451, the psion's justice).</summary>
    public const string AllyEvent = "OW_ON_ALLY_ATTACKED";
    public const float AllyReach = 18.288f;   // 60 feet

    /// <summary>Whether this creature could answer an attack on a friend (it has a spell or feat row for it, a cheap test).</summary>
    public static bool Watches(World w, Creature c) => For(w, c, ReactionEvent.AllyAttacked).Count > 0;

    /// <summary>Raises <see cref="AllyEvent"/> for the friends of the victim who could answer; tabletop rules only.</summary>
    public static void AllyAttacked(World w, Creature attacker, Creature victim)
    {
        if (!ForkClassRules.Pnp(w) || victim.Area == null) return;
        foreach (var o in victim.Area.Objects.OfType<Creature>().ToList())
        {
            if (o == victim || o == attacker || o.IsDead || (o.Position - victim.Position).Length() > AllyReach || !w.Factions.IsFriendOf(o, victim)) continue;
            if (!Watches(w, o)) continue;
            Nwnx.NwnxEvent.Begin(w, AllyEvent, o)?.AddObject("ATTACKER", attacker.Id).AddObject("VICTIM", victim.Id).Fire();
        }
    }

    public static List<ReactionOption> For(World w, Creature c, ReactionEvent ev)
    {
        var list = new List<ReactionOption>();
        if (!ForkClassRules.Pnp(w)) return list;
        var t = w.Resources.TwoDA(Table);
        var turns = w.System<ForkTurnBased>();
        for (int r = 0; r < t.RowCount; r++)
        {
            if (!Enum.TryParse<ReactionEvent>(t.Get(r, "Event").Trim(), true, out var row) || row != ev && row != ReactionEvent.Any && ev != ReactionEvent.Any) continue;
            int id = t.GetInt(r, "Id", -1);
            if (id < 0) continue;
            string kind = t.Get(r, "Kind").Trim();
            bool spell = kind.Equals("Spell", StringComparison.OrdinalIgnoreCase);
            if (!spell && !kind.Equals("Feat", StringComparison.OrdinalIgnoreCase)) continue;
            bool has = spell ? SpellSlots.Find(w, c, id, SpellSlots.MetaAny, -1, 0, false, anyMetaInClass: true) != null : CreatureRules.HasFeat(w, c, id);
            if (!has) continue;
            int cost = ForkFeatActions.CostNamed(t.Get(r, "Cost")) is not TurnEconomy.None and var named ? named : TurnEconomy.Immediate;
            list.Add(new(spell ? "Spell" : "Feat", id, cost, turns.Can(c, TurnActionKind.Feat, cost)));
        }
        return list;
    }
}
