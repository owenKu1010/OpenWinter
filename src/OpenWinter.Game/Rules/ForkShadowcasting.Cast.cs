using System.Runtime.CompilerServices;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Scripting;
using OpenWinter.Game.Spells;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Mysteries used natively while the native shadow magic is played (request 621; ToM p.108–150). PRC8's real mystery spells
/// (fork_mystery column Spell) are resolved here by the book: the Intelligence a mystery needs (10 + its level), its uses a day by
/// how it is used at the shadowcaster's level (<see cref="ForkShadowcasting.UsesAt"/>: arcane once, spell-like twice, supernatural
/// three times; fundamentals three times, at will from 14th; no bonus uses for Charisma), arcane spell failure while it is arcane,
/// spell resistance unless it is supernatural, the save (10 + mystery level + Charisma; fundamentals 10 + Charisma) and the effect.
/// <para>The row's <c>Target</c> says what it reaches: <c>self</c>, <c>target</c> (a creature), <c>ray</c> (a ranged touch attack).
/// Its <c>Effect</c> is written in <see cref="ForkUtterEffects"/> and <c>Rounds</c> may use L ("10L": a minute a level). A row with no
/// effect is left to PRC8's script, as is any mystery used with a metashadow switched on.</para>
/// <para>Uses are counted in PRC8's caster locals PRC_MystUses + the mystery's master spell, so the rest that clears them works for
/// both versions. PRC8's casting wrapper still checks its own count first (with its Charisma bonus uses, so it lets through what
/// the book allows); a mystery learnt twice gets its second allotment only here (TimesKnown).</para>
/// </summary>
public static class ForkShadowcastingCast
{
    public const string UsesLocal = "PRC_MystUses";
    static readonly string[] MetaLocals = ["PRC_ShadMeta_Empower", "PRC_ShadMeta_Extend", "PRC_ShadMeta_Maximize", "PRC_ShadMeta_Quicken", "PRC_ShadMeta_Still"];

    /// <summary>PRC8's real mystery spells (fundamentals 18521–18530, mysteries 18352–18428) and the fork's own.</summary>
    static readonly int[] Handled = [.. Enumerable.Range(18352, 18428 - 18352 + 1), .. Enumerable.Range(18521, 10), .. Enumerable.Range(21422, 21501 - 21422 + 1)];

    [ModuleInitializer]
    internal static void Register() => ForkNativeSpells.Register(ForkShadowcasting.System, Use, Handled);

    public sealed record Row(string Label, int Level, string Path, int Spell, string Target, string Rounds, string Save, string Effect);

    public static Row? RowOf(World w, int spell)
    {
        if (spell <= 0) return null;
        var t = w.Resources.TwoDA(ForkShadowcasting.MysteryTable);
        for (int r = 0; r < t.RowCount; r++)
        {
            if (t.GetInt(r, "Spell", -1) != spell) continue;
            string Cell(string col) { var s = t.Get(r, col).Trim(); return s == "****" ? "" : s; }
            return new Row(Cell("Label"), t.GetInt(r, "Level", 0), Cell("Path"), spell, Cell("Target"), Cell("Rounds"), Cell("Save"), Cell("Effect"));
        }
        return null;
    }

    /// <summary>The spell PRC8 counts a mystery's uses under: its spells.2da Master, else itself.</summary>
    public static int Master(World w, int spell)
    {
        var s = w.Resources.TwoDA("spells");
        return spell >= 0 && spell < s.RowCount && s.GetInt(spell, "Master", -1) is > 0 and var m ? m : spell;
    }

    /// <summary>A mystery's uses a day for this shadowcaster: by the book, times the times it is known.</summary>
    public static int UsesPerDay(int level, int mysteryLevel, int timesKnown = 1) =>
        mysteryLevel <= 0 ? ForkShadowcasting.FundamentalUses(level) : ForkShadowcasting.UsesAt(level, mysteryLevel) * Math.Max(1, timesKnown);

    static bool Use(NativeSpell n)
    {
        var w = n.World;
        if (n.Caster is not Creature c) return false;
        var row = RowOf(w, n.SpellId);
        if (row == null || row.Effect.Length == 0 || !ForkUtterEffects.Parse(row.Effect, out var parts)) return false;
        if (MetaLocals.Any(m => c.Locals.Ints.GetValueOrDefault(m) != 0)) return false;
        Creature? target = row.Target.ToLowerInvariant() switch
        {
            "self" => c,
            "target" or "ray" => n.Target as Creature,
            _ => null,
        };
        if (target == null) return false;

        int cls = PrcKnownLearning.Level(w, c, ForkShadowcasting.Shadowcaster) > 0 ? ForkShadowcasting.Shadowcaster : ForkShadowcasting.Shadowsmith;
        int level = Math.Max(1, PrcKnownLearning.Level(w, c, cls));
        if (row.Level > 0 && CreatureRules.AbilityScore(w, c, NwRules.AbilityInt) < ForkShadowcasting.MinIntelligence(row.Level))
        {
            Tell(w, c, "Your Intelligence is too low to use this mystery.");
            return true;
        }
        string usesKey = UsesLocal + Master(w, n.SpellId);
        int used = c.Locals.Ints.GetValueOrDefault(usesKey), allowed = UsesPerDay(level, row.Level);
        if (allowed != int.MaxValue && used >= allowed)
        {
            Tell(w, c, "You have used this mystery as many times as you can today.");
            return true;
        }
        var mode = ForkShadowcasting.ModeOf(level, row.Level);
        if (allowed != int.MaxValue) c.Locals.Ints[usesKey] = used + 1;
        if (ForkShadowcasting.HasSomatic(mode) && SpellFailed(w, c)) return true;

        int cha = CreatureRules.AbilityModifier(w, c, NwRules.AbilityCha);
        int dc = row.Level <= 0 ? ForkShadowcasting.FundamentalDc(cha) : ForkShadowcasting.SaveDc(row.Level, cha);
        int cl = ForkShadowcasting.CasterLevel(level);
        if (row.Target.Equals("ray", StringComparison.OrdinalIgnoreCase) && n.Touch(target, true) == 0) return true;
        bool harmful = target != c && n.Hostile(target);
        if (harmful && mode != ForkShadowcasting.Mode.Supernatural && n.Resisted(target)) return true;
        int save = ForkUtterEffects.SaveOf(row.Save);
        if (save != 0 && harmful && n.Save(target, save, ForkUtterEffects.SaveTypeOf(parts), dc) != 0) return true;
        ForkUtterEffects.Apply(n, target, parts, Math.Max(0, ForkUtterEffects.Number(row.Rounds, cl)), cl, dc);
        return true;
    }

    // Arcane spell failure (ToM p.110): a mystery used as an arcane spell has somatic components; the shadowcaster has no armor proficiency.
    static bool SpellFailed(World w, Creature c)
    {
        int chance = CreatureRules.ArcaneSpellFailure(w, c, skipArmour: false);
        if (chance <= 0 || Random.Shared.Next(100) >= chance) return false;
        if (c.IsPC) w.Output?.SendMessage(c, w.Resources.TlkString(52946));
        return true;
    }

    static void Tell(World w, Creature c, string text)
    {
        if (c.IsPC) w.Output?.SendMessage(c, text);
    }
}
