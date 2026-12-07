using System.Runtime.CompilerServices;
using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Request 740 (9): a script of the caster's run after a spell it casts (Deity's Favor and the like). Which scripts: the rows of
/// fork_aftercast.2da (Feat, Script) whose feat the caster has, and the names in its string local OW_AFTERCAST ("a;b").
/// The allies are the creatures the spell reached (its EventSpellCastAt, not harmful) and its target, none of them hostile to the
/// caster; they are gathered for a second, as the spell scripts delay their effects. The script runs with OBJECT_SELF the caster.
/// </summary>
public static class ForkAfterCast
{
    public const string Table = "fork_aftercast", ScriptLocal = "OW_AFTERCAST";
    public const string SpellLocal = "OW_CAST_SPELL", LevelLocal = "OW_CAST_LEVEL", ClassLocal = "OW_CAST_CLASS", TargetLocal = "OW_CAST_TARGET",
        CountLocal = "OW_CAST_ALLIES", AllyLocal = "OW_CAST_ALLY_";
    public const double Gather = 1.0;

    sealed class Cast
    {
        public uint Caster;
        public int Spell, Level, Class;
        public uint Target;
        public List<string> Scripts = new();
        public List<uint> Allies = new();
    }

    static readonly ConditionalWeakTable<World, List<Cast>> Open = new();

    public static List<string> Scripts(World w, Creature c)
    {
        var result = c.Locals.Strings.GetValueOrDefault(ScriptLocal, "").Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();
        var t = w.Resources.TwoDA(Table);
        for (int i = 0; i < t.RowCount; i++)
            if (t.GetInt(i, "Feat", -1) is >= 0 and var feat && t.Get(i, "Script") is { Length: > 0 } script && script != "****"
                && CreatureRules.HasFeat(w, c, feat, ignoreUses: true))
                result.Add(script);
        return result.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
    }

    static bool Ally(World w, Creature caster, GameObject? o) => o is Creature other && (other == caster || !w.Factions.IsEnemy(caster, other));

    /// <summary>Called as a spell goes off, before its script. <paramref name="level"/> is the spell level it was cast at.</summary>
    public static void Begin(World w, Creature caster, int spell, int level, int cls, uint target, bool harmful)
    {
        var scripts = Scripts(w, caster);
        if (scripts.Count == 0) return;
        var cast = new Cast { Caster = caster.Id, Spell = spell, Level = level, Class = cls, Target = target, Scripts = scripts };
        if (!harmful && Ally(w, caster, w.Get(target))) cast.Allies.Add(target);
        Open.GetOrCreateValue(w).Add(cast);
        w.AfterAction(Gather, () => Finish(w, cast), persist: false);
    }

    /// <summary>A spell's EventSpellCastAt reached a creature.</summary>
    public static void Landed(World w, GameObject target, uint caster, int spell, bool harmful)
    {
        if (harmful || !Open.TryGetValue(w, out var open) || open.Count == 0) return;
        if (open.FindLast(c => c.Caster == caster && c.Spell == spell) is not { } cast) return;
        if (w.Get(caster) is Creature by && Ally(w, by, target) && !cast.Allies.Contains(target.Id)) cast.Allies.Add(target.Id);
    }

    static void Finish(World w, Cast cast)
    {
        if (Open.TryGetValue(w, out var open)) open.Remove(cast);
        if (w.Get(cast.Caster) is not Creature { IsDestroyed: false } caster) return;
        foreach (var script in cast.Scripts)
        {
            caster.Locals.Ints[SpellLocal] = cast.Spell;
            caster.Locals.Ints[LevelLocal] = cast.Level;
            caster.Locals.Ints[ClassLocal] = cast.Class;
            caster.Locals.Objects[TargetLocal] = cast.Target;
            caster.Locals.Ints[CountLocal] = cast.Allies.Count;
            for (int i = 0; i < cast.Allies.Count; i++) caster.Locals.Objects[AllyLocal + i] = cast.Allies[i];
            w.Scripts?.Run(script, caster.Id);
        }
    }
}
