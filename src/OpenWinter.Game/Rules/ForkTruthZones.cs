using System.Globalization;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Scripting;

namespace OpenWinter.Game.Rules;

/// <summary>
/// 接口 260: who can't lie (PHB zone of truth; Complete Psionic's zone of truth power). A creature with the local
/// int OW_NO_LIE, or an effect tagged OW_NO_LIE, can't tell a lie: its Bluff (<see cref="ForkLies.Bluff"/>) fails
/// without a roll and a player's chat marked as a lie is not said. It may still stay silent or dodge the question.
/// And an area of effect can be a zone of truth: the mark rides on the effect's fourth string as
/// "OW_TRUTH:dc,save,saveType". Whoever is inside when it appears and whoever comes in later rolls the save once
/// (against the zone's maker); those who fail can't lie while they stay inside, and leaving ends it (coming back
/// in rolls again). Both rule sets alike.
/// </summary>
public static class ForkTruthZones
{
    public const string NoLie = "OW_NO_LIE", Mark = "OW_TRUTH:", ResistMark = "OW_TRUTH_SR:";

    /// <summary>Test hook: whether the creature resists the zone by spell resistance (creature, caster level).</summary>
    public static Func<Creature, int, bool>? Resists;

    /// <summary>Test hook: whether the creature makes the zone's save (creature, DC).</summary>
    public static Func<Creature, int, bool>? Check;

    /// <summary>Marks the area-of-effect parts of <paramref name="e"/> a zone of truth; null for no DC or a bad save.</summary>
    public static Effect? Truth(Effect e, int dc, int save, int saveType)
    {
        if (dc <= 0 || save is < 1 or > 3) return null;
        ForkAreaShapes.SetToken(e, Mark, string.Create(CultureInfo.InvariantCulture, $"{dc},{save},{Math.Max(0, saveType)}"));
        return e;
    }

    /// <summary>The zone of truth lets spell resistance (or power resistance, with the spell row) turn it away: each who comes in rolls it first, at this caster level. A zone not marked a zone of truth is left as it was; returns it.</summary>
    public static Effect Resistible(Effect e, int casterLevel, int spell)
    {
        if (casterLevel > 0) ForkAreaShapes.SetToken(e, ResistMark, string.Create(CultureInfo.InvariantCulture, $"{casterLevel},{spell}"));
        return e;
    }

    /// <summary>Makes a new area-of-effect object a zone of truth when its effect says so.</summary>
    public static void Apply(Effect e, AreaOfEffect aoe)
    {
        if (ForkAreaShapes.Token(e, Mark) is not { } v) return;
        var p = v.Split(',');
        if (p.Length < 3 || !int.TryParse(p[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out int dc) || dc <= 0
            || !int.TryParse(p[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out int save) || save is < 1 or > 3
            || !int.TryParse(p[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out int type)) return;
        (aoe.TruthDC, aoe.TruthSave, aoe.TruthSaveType) = (dc, save, type);
        if (ForkAreaShapes.Token(e, ResistMark) is { } r && r.Split(',') is { Length: 2 } q
            && int.TryParse(q[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out int cl) && cl > 0
            && int.TryParse(q[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out int spell)) (aoe.TruthResistLevel, aoe.TruthSpell) = (cl, spell);
    }

    /// <summary>A creature came into the area of effect: it rolls the zone's save once.</summary>
    public static void Entered(World w, AreaOfEffect aoe, uint id)
    {
        if (aoe.TruthDC <= 0 || aoe.TruthHeld.Contains(id) || aoe.TruthFree.Contains(id) || w.Get<Creature>(id) is not { IsDead: false } c) return;
        // Spell resistance first: a creature that resists the zone is not held and rolls no save.
        bool resisted = aoe.TruthResistLevel > 0
            && (Resists?.Invoke(c, aoe.TruthResistLevel) ?? (w.Get(aoe.Creator) is { } maker && Spells.SpellDefense.ResistanceRoll(w, c, maker, aoe.TruthResistLevel, -1, feedback: true, spell: aoe.TruthSpell)));
        bool made = resisted || (Check?.Invoke(c, aoe.TruthDC)
            ?? CreatureRules.RollSave(w, c, aoe.TruthSave, aoe.TruthDC, aoe.TruthSaveType, w.Get(aoe.Creator)) != CreatureRules.SaveFailed);
        (made ? aoe.TruthFree : aoe.TruthHeld).Add(id);
        if (!made && c.IsPC) w.Output?.SendMessage(c, "你感到无法在这片区域里说谎。");
    }

    /// <summary>A creature left the area of effect (or it ended): the zone lets go of it.</summary>
    public static void Left(AreaOfEffect aoe, uint id)
    {
        aoe.TruthHeld.Remove(id);
        aoe.TruthFree.Remove(id);
    }

    /// <summary>Whether a zone of truth holds the creature now: it stands inside one and failed its save.</summary>
    public static bool Held(World w, Creature c)
    {
        if (c.Area is not { } area) return false;
        foreach (var o in area.Objects)
        {
            if (o is not AreaOfEffect { TruthDC: > 0, IsDestroyed: false } aoe || !aoe.Inside.Contains(c.Id)) continue;
            Entered(w, aoe, c.Id);   // after a load nobody has rolled yet
            if (aoe.TruthHeld.Contains(c.Id)) return true;
        }
        return false;
    }

    /// <summary>Whether the creature can't lie: the OW_NO_LIE local or effect tag, or a zone of truth that holds it.</summary>
    public static bool CannotLie(World w, Creature c) => ForkSenses.Named(c, NoLie) > 0 || Held(w, c);
}
