using OpenWinter.Game.Nwnx;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Scripting;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Request 597 items 3, 5 and 6: shared markers the powers and spells of the XPH and Complete Psionic look at. Both rule sets.
/// <list type="bullet">
/// <item><b>Creature kinds</b> (<see cref="Has"/>, OW_CreatureKind / OW_CreatureKindSet): fork_creaturekind.2da (Kind, then any of Race, Appearance, Feat that picks creatures) or the int local OW_KIND_&lt;kind&gt; on the creature
/// (above 0 yes, below 0 no whatever the table says). <see cref="Sunlight"/>: sunlight-sensitive (vampire, gremlin, drow's light blindness: light and sunlight effects hit it twice as hard, Sunburst);
/// <see cref="UndeadLike"/>: counts as undead for effects that work on the undead (oozes and molds for Sunburst; undead race always).</item>
/// <item><see cref="DispelDarkness"/> (OW_DispelDarkness): every area of effect around a spot whose spell has the Darkness descriptor (0x10) is put out, each after a dispel check (d20 + level against 11 + the darkness's caster level; level 0: no roll).</item>
/// <item><see cref="Inhaled"/> (OW_SpellInhaled): the kind name INHALED of fork_spell_effect.2da, for the gas of monsters' abilities and traps; the kind is also what fork_feat_save, ForkSaveVersus and the plain save bonuses look for. A creature whose int local
/// <see cref="NoInhaleLocal"/> is above 0 (held breath, Hold Breath) is not touched by a spell of that kind whose save it would have rolled (<see cref="Immune"/>).</item>
/// <item><see cref="Stability"/> (OW_Stability): the bonus ForkWeapons.Stability already gives on the checks against trip, bull rush and overrun (fork_stable: four legs or other firm stance), now asked by scripts
/// (Heavy Earth's rule: the target is tripped unless it is stable or has more legs than two).</item>
/// </list>
/// </summary>
public static class ForkCreatureKind
{
    public const string Table = "fork_creaturekind", Prefix = "OW_KIND_", Sunlight = "SUNLIGHT", UndeadLike = "UNDEADLIKE", InhaledKind = "INHALED", NoInhaleLocal = "OW_NO_INHALE";
    const int DescriptorDarkness = 0x10;

    public static bool Has(World w, Creature c, string kind)
    {
        kind = kind.Trim().ToUpperInvariant();
        if (c.Locals.Ints.GetValueOrDefault(Prefix + kind) is var said && said != 0) return said > 0;
        if (kind == UndeadLike && c.Race == NwRules.RacialTypeUndead) return true;
        var t = w.Resources.TwoDA(Table);
        for (int r = 0; r < t.RowCount; r++)
        {
            if (!string.Equals(t.Get(r, "Kind").Trim(), kind, StringComparison.OrdinalIgnoreCase)) continue;
            if (!t.IsEmpty(r, "Race") && t.GetInt(r, "Race", -1) == ForkRaceOverlay.TraitRace(c)
                || !t.IsEmpty(r, "Appearance") && t.GetInt(r, "Appearance", -1) == c.AppearanceType
                || !t.IsEmpty(r, "Feat") && t.GetInt(r, "Feat", -1) is >= 0 and var feat && CreatureRules.HasFeat(w, c, feat, ignoreUses: true)) return true;
        }
        return false;
    }

    /// <summary>Puts the creature in (<paramref name="on"/> 1) or out of (-1) a kind whatever the table says; 0 goes back to the table.</summary>
    public static void Set(Creature c, string kind, int on)
    {
        string key = Prefix + kind.Trim().ToUpperInvariant();
        if (on == 0) c.Locals.Ints.Remove(key); else c.Locals.Ints[key] = on > 0 ? 1 : -1;
        c.Locals.Touch(key);
    }

    /// <summary>Puts out the darkness around a spot; returns how many areas of effect it ended.</summary>
    public static int DispelDarkness(World w, Location at, float radiusMeters, int casterLevel)
    {
        int ended = 0;
        var fx = w.System<EffectSystem>();
        foreach (var aoe in fx.AreasOfEffect.ToList())
        {
            if (aoe.IsDestroyed || aoe.Area?.Id != at.Area || aoe.SpellId < 0 || aoe.EdgeDistance(at.Position) > radiusMeters) continue;
            if ((ForkDescriptorResistance.Descriptors(w, w.Get(aoe.Creator), aoe.SpellId) & DescriptorDarkness) == 0) continue;
            if (casterLevel > 0 && Random.Shared.Next(20) + 1 + casterLevel < 11 + (aoe.LastSpell?.CasterLevel ?? 0)) continue;
            fx.DestroyAreaOfEffect(aoe);
            ended++;
        }
        return ended;
    }

    /// <summary>Whether the spell is of the kind INHALED (a gas).</summary>
    public static bool Inhaled(World w, int spell) => spell >= 0 && CreatureRules.SpellEffects(w, spell).Contains(InhaledKind);

    /// <summary>Whether this creature can't breathe the spell's gas in (held breath).</summary>
    public static bool Immune(World w, Creature c, int spell) => c.Locals.Ints.GetValueOrDefault(NoInhaleLocal) > 0 && Inhaled(w, spell);

    public static int Stability(World w, Creature c, bool overrun) => Combat.ForkWeapons.Stability(w, c, overrun);

    [NwnxFunc("OpenWinter", "CreatureKind")]
    static void KindCall(NwnxCall n)
    {
        string kind = n.PopString();
        n.Push(n.PopObject<Creature>() is { } c && Has(n.World, c, kind) ? 1 : 0);
    }

    [NwnxFunc("OpenWinter", "CreatureKindSet")]
    static void KindSetCall(NwnxCall n)
    {
        int on = n.PopInt();
        string kind = n.PopString();
        if (n.PopObject<Creature>() is { } c) Set(c, kind, on);
    }

    [NwnxFunc("OpenWinter", "DispelDarkness")]
    static void DispelCall(NwnxCall n)
    {
        int level = n.PopInt();
        float radius = n.PopFloat();
        n.Push(DispelDarkness(n.World, n.PopLocation(), radius, level));
    }

    [NwnxFunc("OpenWinter", "SpellInhaled")]
    static void InhaledCall(NwnxCall n) => n.Push(Inhaled(n.World, n.PopInt()) ? 1 : 0);

    [NwnxFunc("OpenWinter", "Stability")]
    static void StabilityCall(NwnxCall n)
    {
        bool overrun = n.PopInt() != 0;
        n.Push(n.PopObject<Creature>() is { } c ? Stability(n.World, c, overrun) : 0);
    }
}
