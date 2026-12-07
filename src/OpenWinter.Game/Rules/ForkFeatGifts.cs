using OpenWinter.Game.Objects;
using OpenWinter.Game.Scripting;

namespace OpenWinter.Game.Rules;

/// <summary>
/// What a feat adds to the body (a fork addition, both rule sets): fork_feat_gift.2da, one row per feat — Feat, Land, Fly,
/// Swim, Climb (feet added to a speed the creature has; Land always), DR (damage reduction x/– that stacks with the
/// creature's other damage reduction). Rows for the same feat, or several feats, add up. The Draconomicon's Improved
/// Speed is "Land 10, Fly 20, Swim 10, Climb 10"; Endure Blows "DR 2".
/// </summary>
public static class ForkFeatGifts
{
    public const string Table = "fork_feat_gift", RegenTag = "OW_FEATREGEN", GivenSuffix = "_FEATGIVEN";

    /// <summary>
    /// Request 677 A: an effect tagged "OW_MOVE:fly=60,man=4,climb=20,swim=30,glide=40,burrow=10" gives those movement modes (feet; man is the
    /// manoeuvrability 1-5) for as long as it is on the creature; when it ends or is dispelled they go. Tabletop rules.
    /// </summary>
    public const string MoveTag = "OW_MOVE:";

    static int FromEffects(Creature c, string column)
    {
        string key = column switch { "GrantFly" => "fly", "GrantFlyMan" => "man", "GrantClimb" => "climb", "GrantSwim" => "swim", "GrantGlide" => "glide", "GrantBurrow" => "burrow", _ => "" };
        int best = 0;
        if (key.Length == 0) return 0;
        foreach (var e in c.Effects)
            if (e.Tag.StartsWith(MoveTag, StringComparison.OrdinalIgnoreCase))
                foreach (var part in e.Tag[MoveTag.Length..].Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                    if (part.Split('=') is [var name, var value] && name.Trim().Equals(key, StringComparison.OrdinalIgnoreCase) && int.TryParse(value, out int n))
                        best = Math.Max(best, n);
        return best;
    }

    /// <summary>Something here that <see cref="Sync"/> has to look at even where no table gives anything.</summary>
    public static bool Moves(Creature c) => c.Effects.Any(e => e.Tag.StartsWith(MoveTag, StringComparison.OrdinalIgnoreCase))
        || c.Locals.Ints.Keys.Any(k => k.EndsWith(GivenSuffix, StringComparison.Ordinal));

    /// <summary>Min: the smallest number wins (Hit Dice needed), not the largest.</summary>
    static readonly (string Column, string Local, bool Min)[] Grants =
    [
        ("GrantFly", ForkFlight.SpeedLocal, false), ("GrantClimb", CreatureRules.ClimbSpeedLocal, false), ("GrantSwim", "OW_SWIM", false), ("GrantBurrow", CreatureRules.BurrowSpeedLocal, false),
        // request 426: the rest of a winged feat's flight (Dragon Aspect, wings): manoeuvrability 1-5, glide speed, Hit Dice to fly, Hit Dice from which flying doesn't tire
        ("GrantFlyMan", ForkFlight.ManeuverLocal, false), ("GrantGlide", ForkFlight.GlideLocal, false),
        ("GrantFlyHD", ForkFlight.HitDiceLocal, true), ("GrantFlyFreeHD", ForkFlight.TirelessLocal, true),
        // request 609: tremorsense and telepathy (feet) a feat gives
        ("GrantTremor", ForkBurrow.TremorLocal, false), ("GrantTelepathy", Progression.ForkLanguages.TelepathyName, false),
    ];

    static int Best(World w, Creature c, string column, bool min = false)
    {
        var t = w.Resources.TwoDA(Table);
        int best = 0;
        for (int r = 0; r < t.RowCount; r++)
            if (t.GetInt(r, column, 0) is > 0 and var feet && (best == 0 || (min ? feet < best : feet > best)) && c.Feats.Contains(t.GetInt(r, "Feat", -1))) best = feet;
        return best;
    }

    /// <summary>Looks at what the feats give that a speed local or an effect holds (request 380); called about once a second.</summary>
    public static void Sync(World w, Creature c)
    {
        var t = w.Resources.TwoDA(Table);
        if (c.IsDestroyed) return;
        ForkMonsterClass.SyncFeats(w, c);   // request 561: the feats a monster class level lists
        bool on = Combat.ForkClassRules.Pnp(w);
        var ints = c.Locals.Ints;
        foreach (var (column, local, min) in Grants)
        {
            int want = on ? Best(w, c, column, min) : 0;
            if (on && !min) want = Math.Max(want, FromEffects(c, column));                     // 677 A
            string marker = local + GivenSuffix;
            int given = ints.GetValueOrDefault(marker), now = ints.GetValueOrDefault(local);
            if (want == given) continue;
            if ((min ? now == 0 || want > 0 && want < now : want > now) || given > 0 && now == given)
            {
                if (want > 0) ints[local] = want; else ints.Remove(local);
                c.Locals.Touch(local);
                if (local == CreatureRules.ClimbSpeedLocal && c.Locals.Ints.GetValueOrDefault(CreatureRules.ClimbLocal) == 0 && want > 0) { ints[CreatureRules.ClimbLocal] = 1; c.Locals.Touch(CreatureRules.ClimbLocal); }
                else if (local == CreatureRules.ClimbSpeedLocal && want == 0 && ints.GetValueOrDefault(CreatureRules.ClimbLocal) == 1) { ints.Remove(CreatureRules.ClimbLocal); c.Locals.Touch(CreatureRules.ClimbLocal); }
                if (want > 0) ints[marker] = want; else ints.Remove(marker);
            }
            else if (want == 0) ints.Remove(marker);
            c.Locals.Touch(marker);
        }
        int regen = Math.Max(on ? Best(w, c, "Regen") : 0, ForkMonsterClass.Regeneration(w, c));   // request 461, 1: a monster class's Regen column too
        var have = c.Effects.FirstOrDefault(e => e.Tag == RegenTag);
        if (have != null && (regen == 0 || have.Ints[0] != regen)) { w.System<EffectSystem>().RemoveWhere(c, e => e.Tag == RegenTag, includeHidden: true); have = null; }
        if (regen > 0 && have == null)
        {
            var k = EffectConstants.Of(w);
            var e = new Effect { Type = k["EFFECT_TYPE_REGENERATE"], SubType = k.Supernatural, Creator = c.Id, SpellId = -1, Tag = RegenTag };
            e.Ints[0] = regen;
            e.Floats[0] = World.HeartbeatInterval;
            w.System<EffectSystem>().Apply(e, k.Permanent, c, 0);
        }
    }

    static int Sum(World w, Creature c, string column)
    {
        var t = w.Resources.TwoDA(Table);
        int total = 0;
        for (int r = 0; r < t.RowCount; r++)
            if (t.GetInt(r, column, 0) is not 0 and var add && t.GetInt(r, "Feat", -1) is >= 0 and var feat && CreatureRules.HasFeat(w, c, feat, ignoreUses: true))
                total += add;
        return total;
    }

    public static int Land(World w, Creature c) => Sum(w, c, "Land") + LegacyAbilities.Speed(c, 0) + 10 * ForkIncarnum.SoulSpeedPoints(c);
    public static int Fly(World w, Creature c) => Sum(w, c, "Fly") + LegacyAbilities.Speed(c, 2) + 10 * ForkIncarnum.SoulSpeedPoints(c);
    public static int Swim(World w, Creature c) => Sum(w, c, "Swim") + LegacyAbilities.Speed(c, 1) + 10 * ForkIncarnum.SoulSpeedPoints(c);
    public static int Climb(World w, Creature c) => Sum(w, c, "Climb") + LegacyAbilities.Speed(c, 3) + 10 * ForkIncarnum.SoulSpeedPoints(c);
    /// <summary>Added to the running multiple, and keeps the Dexterity bonus while running (the Run feat: 1).</summary>
    /// <summary>接口 344: a creature's own local int OW_RUN_FEAT (1: it has Run, as a monster's feat line says) adds to the sum.</summary>
    public const string RunFeatLocal = "OW_RUN_FEAT", RunCheckLocal = "OW_RUN_CHECK";

    public static int Run(World w, Creature c) => Sum(w, c, "Run") + Math.Max(0, c.Locals.Ints.GetValueOrDefault(RunFeatLocal));
    /// <summary>Bonus to the Constitution checks to keep running (Endurance: 4); 接口 344: plus the creature's own local int OW_RUN_CHECK.</summary>
    public static int RunCheck(World w, Creature c) => Sum(w, c, "RunCheck") + c.Locals.Ints.GetValueOrDefault(RunCheckLocal);

    /// <summary>Damage reduction x/– from feats, added on top of the best other reduction.</summary>
    public static int StackedReduction(World w, GameObject o) => o is Creature c ? Math.Max(0, Sum(w, c, "DR")) : 0;

    /// <summary>
    /// The damage reduction the creature has against a hit of this power, for a prerequisite: a true dragon's, a monster
    /// class's, what it wears, effects that never run out, and feats' x/– on top. "5/magic" is power 0 (a weapon that isn't magic).
    /// </summary>
    public static int Reduction(World w, Creature c, int power)
    {
        int best = ItemPropertyRules.ItemDamageReduction(w, c, power);
        var k = EffectConstants.Of(w);
        foreach (var e in c.Effects)
            if (e.Type == k.DamageReduction && e.DurationType == k.Permanent && power < e.Ints[1] && e.Ints[2] <= 0)
                best = Math.Max(best, e.Ints[0]);
        return best + StackedReduction(w, c);
    }
}
