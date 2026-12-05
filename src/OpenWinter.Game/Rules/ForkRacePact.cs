using OpenWinter.Game.Objects;
using OpenWinter.Game.Scripting;

namespace OpenWinter.Game.Rules;

/// <summary>
/// A race's pact (fork_race_pact.2da): one of the race who attacks or tries to harm a kind of creature pays for it
/// for a while. Columns: Race, VsRace, VsAppearance (rows with ';' between), VsSubtype, Hours (24 when empty),
/// Attack, Save, Caster (what comes off attack rolls, saves and caster level), Manifester (optional: what comes off the manifester
/// level; empty = the Caster number) and LoseFeats (feats it can't use
/// meanwhile, ';' between). The Vs columns that are filled all have to fit. Tabletop rules only.
/// The price is kept as effects tagged OW_PACT_&lt;row&gt;; harming again starts the time over.
/// </summary>
public static class ForkRacePact
{
    public const string Table = "fork_race_pact";
    public const string TagPrefix = "OW_PACT_";
    /// <summary>Set on a creature that has paid at some time: only those are looked at closely.</summary>
    const string MarkLocal = "OW_PACT";

    static IEnumerable<int> Parts(string list)
    {
        foreach (var part in list.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            if (int.TryParse(part, out int n)) yield return n;
    }

    static bool Fits(World w, Aurora.Formats.TwoDA t, int r, Creature victim)
    {
        bool any = false;
        if (t.GetInt(r, "VsRace", -1) is >= 0 and var race) { any = true; if (!victim.CountsAsRace(race) && victim.Race != race) return false; }
        if (t.Get(r, "VsAppearance") is { Length: > 0 } looks) { any = true; if (!Parts(looks).Contains(victim.AppearanceType)) return false; }
        if (t.Get(r, "VsSubtype") is { Length: > 0 } sub) { any = true; if (!ForkRaceGaps.HasSubtype(w, victim, sub)) return false; }
        return any;
    }

    /// <summary>The hook where one creature does another harm (an attack, a harmful spell).</summary>
    public static void Harmed(World w, Creature actor, Creature victim)
    {
        if (actor == victim || !ForkRaceGaps.Tabletop(w)) return;
        var t = w.Resources.TwoDA(Table);
        for (int r = 0; r < t.RowCount; r++)
        {
            if (t.Get(r, "Race").Length == 0 || t.GetInt(r, "Race", -1) != actor.Race || !Fits(w, t, r, victim)) continue;
            Pay(w, actor, t, r);
        }
    }

    static void Pay(World w, Creature c, Aurora.Formats.TwoDA t, int r)
    {
        var fx = w.System<EffectSystem>();
        var k = EffectConstants.Of(w);
        string tag = TagPrefix + r;
        bool already = c.Effects.Any(e => e.Tag == tag);
        fx.RemoveWhere(c, e => e.Tag == tag);
        int hours = t.GetInt(r, "Hours", 0) is > 0 and var h ? h : 24;
        float seconds = hours * w.Clock.HourMs / 1000f;
        void Add(int type, params int[] ints)
        {
            var e = new Effect { Type = type, SubType = k.Supernatural, Creator = c.Id, Tag = tag, IgnoreImmunity = true };
            for (int i = 0; i < ints.Length; i++) e.Ints[i] = ints[i];
            fx.Apply(e, k.Temporary, c, seconds);
        }
        // The first effect always goes on: it is what says the price is being paid, whatever the price is.
        Add(NwRules.EffectAttackDecrease, Math.Max(0, t.GetInt(r, "Attack", 0)), 0);
        if (t.GetInt(r, "Save", 0) is > 0 and var save) Add(NwRules.EffectSavingThrowDecrease, NwRules.SaveAll, save, NwRules.SaveTypeAll);
        c.Locals.Ints[MarkLocal] = 1;
        if (!already) w.Output?.SendMessage(c, $"你违背了族人的古老盟约，接下来 {hours} 小时要承受惩罚。");
    }

    /// <summary>The table rows the creature is paying for now.</summary>
    static IEnumerable<int> Paying(Creature c)
    {
        if (c.Locals.Ints.GetValueOrDefault(MarkLocal) == 0) yield break;
        bool any = false;
        var seen = new HashSet<int>();
        foreach (var e in c.Effects)
            if (e.Tag is { } tag && tag.StartsWith(TagPrefix, StringComparison.Ordinal) && int.TryParse(tag.AsSpan(TagPrefix.Length), out int row) && seen.Add(row))
            {
                any = true;
                yield return row;
            }
        if (!any) c.Locals.Ints.Remove(MarkLocal);
    }

    /// <summary>What comes off the creature's caster level while it pays.</summary>
    public static int CasterPenalty(World w, Creature c)
    {
        if (c.Locals.Ints.GetValueOrDefault(MarkLocal) == 0) return 0;
        var t = w.Resources.TwoDA(Table);
        return Paying(c).ToList().Sum(r => Math.Max(0, t.GetInt(r, "Caster", 0)));
    }

    /// <summary>
    /// What comes off the creature's manifester level while it pays (request 452: Dragon Magic takes "caster level or manifester
    /// level"). The optional column Manifester says it; left empty the Caster number counts here too.
    /// </summary>
    public static int ManifesterPenalty(World w, Creature c)
    {
        if (c.Locals.Ints.GetValueOrDefault(MarkLocal) == 0) return 0;
        var t = w.Resources.TwoDA(Table);
        return Paying(c).ToList().Sum(r => Math.Max(0, t.Get(r, "Manifester").Length > 0 ? t.GetInt(r, "Manifester", 0) : t.GetInt(r, "Caster", 0)));
    }

    /// <summary>Whether the creature can't use the feat while it pays.</summary>
    public static bool Lost(World w, Creature c, int feat)
    {
        if (c.Locals.Ints.GetValueOrDefault(MarkLocal) == 0) return false;
        var t = w.Resources.TwoDA(Table);
        return Paying(c).ToList().Any(r => Parts(t.Get(r, "LoseFeats")).Contains(feat));
    }

    /// <summary>Whether the creature is paying for any pact now.</summary>
    public static bool IsPaying(Creature c) => Paying(c).ToList().Count > 0;
}
