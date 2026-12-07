using OpenWinter.Game.Nwnx;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Spells;

namespace OpenWinter.Game.Rules;

/// <summary>
/// fork_casttime.2da: spells and feats whose casting takes longer than a round (PHB 3.5 ch.10: Identify 1 hour,
/// Planar Binding 10 minutes, Speak with Dead 10 minutes...), a fork addition under the tabletop rules only. Columns:
/// Spell (a spells.2da row) or Feat (a feat whose spell it is), Seconds (the casting time), Skip (1: the time may be
/// passed at once in a safe place) and the optional Local (the row counts only while the caster's int local of that name isn't 0), and Class with MinLevel and MaxLevel (request 461, 6: the row counts only for a caster with that many levels of the class, so an hour's casting can end at a level), and Per (request 706: the Seconds are for each of what the caster's int local of that name says, at least one; a volume or other amount a script set before the cast).
/// <para>
/// The caster conjures as ever, then keeps casting for the rest of the time: the slot is spent as the long casting
/// begins, the script runs only at its end, and anything that takes the cast out of the action queue (moving,
/// attacking, another order) or a failed Concentration check on damage loses the spell. An item's spell, a faked
/// cast and an instant one (a swift feat, a contingency going off) take their usual time.
/// </para>
/// <para>
/// Passing the time (<see cref="Skip"/>): only for a row with Skip, a caster where it could rest (no enemy near, nothing forbidding rest: the rest check) and a game with one
/// player in it; the module's clock moves on by what was left and the spell goes off. It is asked for by script
/// (OW_LongCastSkip), or happens by itself for a caster, or in a module, with the local int OW_LONGCAST_AUTO.
/// </para>
/// While it lasts the caster carries OW_LONGCAST_LEFT (seconds left, rounded up) and OW_LONGCAST_SPELL. A cast under
/// way is not saved: after a load the casting is gone and its slot with it.
/// </summary>
public static class ForkCastTimes
{
    public const string Table = "fork_casttime";
    public const string LocalLeft = "OW_LONGCAST_LEFT", LocalSpell = "OW_LONGCAST_SPELL", LocalAuto = "OW_LONGCAST_AUTO";
    /// <summary>NWNX event on the caster as a long casting begins: SPELL_ID, FEAT_ID, SECONDS, CAN_SKIP. Skipping it casts the spell in its usual time.</summary>
    public const string Event = "OW_ON_LONG_CAST";

    /// <summary>The casting time the table gives the spell (or the feat it comes from), and whether it may be passed at once; 0 seconds with no row or under the classic rules.</summary>
    /// <remarks>A row whose optional Local column is filled counts only for a caster whose int local of that name isn't 0
    /// (the druid's animal companion called back after it was lost: Local OW_COMPANION_LOST); without one, never.</remarks>
    public static (float Seconds, bool Skip) Of(World w, int spell, int feat, GameObject? caster = null)
    {
        if (!Combat.ForkClassRules.Pnp(w)) return default;
        var t = w.Resources.TwoDA(Table);
        int bySpell = -1;
        for (int i = 0; i < t.RowCount; i++)
        {
            if (t.Get(i, "Local").Trim() is { Length: > 0 } local and not "****"
                && (caster == null || caster.Locals.Ints.GetValueOrDefault(local) == 0)) continue;
            if (caster is Creature lc && t.GetInt(i, "Class", -1) is >= 0 and var cls
                && (CreatureRules.ClassLevel(lc, cls) < t.GetInt(i, "MinLevel", 0) || t.GetInt(i, "MaxLevel", 0) is > 0 and var most && CreatureRules.ClassLevel(lc, cls) > most)) continue;   // request 461, 6
            if (feat >= 0 && t.GetInt(i, "Feat", -1) == feat) return Row(t, i, caster);
            if (bySpell < 0 && spell >= 0 && t.GetInt(i, "Spell", -1) == spell && t.GetInt(i, "Feat", -1) < 0) bySpell = i;
        }
        return bySpell >= 0 ? Row(t, bySpell, caster) : ForkEpicSpells.BookCastTime(w, spell);
    }

    static (float, bool) Row(OpenWinter.Aurora.Formats.TwoDA t, int row, GameObject? caster)
    {
        float seconds = Math.Max(0f, t.GetFloat(row, "Seconds", 0f));
        if (t.Get(row, "Per").Trim() is { Length: > 0 } per and not "****") seconds *= Math.Max(1, caster?.Locals.Ints.GetValueOrDefault(per) ?? 1);
        return (seconds, t.GetInt(row, "Skip", 0) != 0);
    }

    /// <summary>A long casting begins: the seconds it takes beyond the usual, or 0 when a script kept it short.</summary>
    public static float Begin(World w, GameObject caster, int spell, int feat, float usual)
    {
        var (seconds, skip) = Of(w, spell, feat, caster);
        float extra = seconds - usual;
        if (extra <= 0) return 0;
        var ev = NwnxEvent.Begin(w, Event, caster);
        if (ev != null && ev.Add("SPELL_ID", spell).Add("FEAT_ID", feat).Add("SECONDS", seconds).Add("CAN_SKIP", skip).Fire()) return 0;
        Note(caster, spell, extra);
        if (caster is Creature { IsPC: true } pc)
            w.Output?.SendMessage(pc, $"You begin a long casting: {Span(seconds)}. Doing anything else loses the spell.");
        return extra;
    }

    public static void Note(GameObject caster, int spell, float left)
    {
        if (left <= 0) { caster.Locals.Ints.Remove(LocalLeft); caster.Locals.Ints.Remove(LocalSpell); return; }
        caster.Locals.Ints[LocalLeft] = (int)MathF.Ceiling(left);
        caster.Locals.Ints[LocalSpell] = spell;
    }

    static string Span(float seconds) => seconds >= 3600 ? $"{seconds / 3600:0.#} hour(s)" : seconds >= 60 ? $"{seconds / 60:0.#} minute(s)" : $"{seconds:0} seconds";

    /// <summary>Why the caster's long casting cannot be passed at once, or null when it can. force: a game master's word, whatever the table and the players.</summary>
    public static string? SkipRefusal(World w, GameObject caster, bool force = false)
    {
        if (caster is not Creature c || Casting(c) is not { } cast) return "No long casting is under way.";
        if (force) return null;
        if (!Of(w, cast.Spell, cast.FeatId, c).Skip) return "That casting cannot be hurried.";
        if (c.InCombat || !Spells.RestAction.CanRest(w, c, true, out _)) return "Not while enemies are near, or where you can't rest.";   // request 563 item 19: the same test as resting
        if (Players.FamiliarPossession.Players(w).Count() > 1) return "Not with other players in the game.";
        return null;
    }

    /// <summary>The long cast the creature is in the middle of.</summary>
    public static CastSpellAction? Casting(Creature c) => c.Actions.FirstOrDefault() is CastSpellAction { LongLeft: > 0 } cast ? cast : null;

    /// <summary>Passes the rest of the caster's long casting at once: the clock moves on and the spell goes off. False when refused.</summary>
    public static bool Skip(World w, GameObject caster, bool force = false)
    {
        if (SkipRefusal(w, caster, force) != null || caster is not Creature c || Casting(c) is not { } cast) return false;
        float left = cast.LongLeft;
        cast.LongLeft = 0.001f;         // its next step ends the wait
        w.SkipTime(left);
        w.Clock.Advance(left);
        return true;
    }

    /// <summary>The caster, or the module, asks for long castings to be passed whenever they may be.</summary>
    public static bool Auto(World w, GameObject caster) =>
        caster.Locals.Ints.GetValueOrDefault(LocalAuto) != 0 || w.Module.Locals.Ints.GetValueOrDefault(LocalAuto) != 0;
}
