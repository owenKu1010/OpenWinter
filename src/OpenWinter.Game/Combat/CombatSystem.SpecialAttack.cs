using System.Globalization;
using System.Numerics;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;

namespace OpenWinter.Game.Combat;

/// <summary>
/// Special attacks that land on an area, not on one target (request 403; Monster Manual 3.5 p.70-71, true dragons): Crush
/// and Tail Sweep. fork_specialatk.2da, one row for each attack of each race or feat:
/// Label (what scripts call it), Race (racialtypes row; **** any) and Feat (feat the user must have; **** none; at least one
/// of the two), Kind (Crush, TailSweep), MinSize (the user's size at least: 5 Huge, 6 Gargantuan, 7 Colossal), TargetSmallerBy
/// (a target must be that many sizes smaller than the user at least), Shape (Body: those within the user's own space, the
/// default for Crush; Semicircle: those within Radius of the middle of the space's edge, in front of it), Radius (feet; a
/// number, or a size map like <c>6=30;7=40</c>; Body without it is the user's own space), Save (Reflex, Fort, Will; default
/// Reflex), DC (Breath: 10 + half the dragon Hit Dice + Constitution modifier, or the creature's integer OW_BREATH_DC if
/// set; Local:NAME the creature's integer of that name; or a number), Dice (a number of dice like 2d8, or a size map like
/// <c>5=2d8;6=4d6;7=4d8</c>), Natural (when Dice is empty: the fork_natural row whose dice, moved along the 3.5 ladder by the
/// user's size when its SizeScale is 1, give the damage), StrMult (the Strength modifier's multiple that is added, rounded
/// down; 1.5), DamageType (DAMAGE_TYPE bits; 1 bludgeoning), Action (TurnEconomy number; empty a standard action), Foes (0
/// = everyone in the area, else those who are not the user's friends), KeepBreath (Crush: 1 = the crush's grapple lets the
/// dragon breathe, as <see cref="KeepsBreath"/>). Crush: the failed save pins the target (the user holds it; the damage is
/// done at once and again every round the pin lasts; keeping the pin is an ordinary grapple check), the pin goes when the
/// user lets go, moves off or is pinned off. Tail Sweep: the save halves the damage (Half 0: a foe that saves takes nothing), and
/// Prone 1 throws down a foe that fails (the two columns request 409's fork_bigattack had; that table is superseded by this one).
/// Tabletop rules only.
/// </summary>
public sealed partial class CombatSystem
{
    public const string SpecialAttackTable = "fork_specialatk", BreathDcLocal = "OW_BREATH_DC";
    /// <summary>SpecialAttack's answers: the number it affected (0 or more), or a refusal.</summary>
    public const int SpecialAttackNoRow = -1, SpecialAttackNotAllowed = -2, SpecialAttackTooSmall = -3, SpecialAttackClassic = -4, SpecialAttackCannot = -5;
    const float FeetToMeters = 0.3048f;
    const int SkillConcentration = 1;

    /// <summary>A crush that keeps going: what it does to the one it pinned each round.</summary>
    sealed class Crush { public int Dice, Die, Flat, Type; public double Next; }

    readonly Dictionary<(uint Holder, uint Held), Crush> _crushes = new();

    /// <summary>The fork_specialatk.2da row of this feat that the creature may use, or -1.</summary>
    public int SpecialAttackRowOfFeat(Creature c, int feat)
    {
        var t = _world.Resources.TwoDA(SpecialAttackTable);
        for (int i = 0; i < t.RowCount; i++)
            if (t.GetInt(i, "Feat", -1) == feat && SpecialAttackMay(t, i, c)) return i;
        return -1;
    }

    bool SpecialAttackMay(OpenWinter.Aurora.Formats.TwoDA t, int row, Creature c)
    {
        int race = t.GetInt(row, "Race", -1), feat = t.GetInt(row, "Feat", -1);
        if (race < 0 && feat < 0) return false;
        if (feat >= 0 && !CreatureRules.HasFeat(_world, c, feat, ignoreUses: true)) return false;
        return race < 0 || c.Race == race || ForkRaceOverlay.TraitRace(c) == race || c.Locals.Ints.GetValueOrDefault(ForkDragons.KinLocal, -2) == race;
    }

    /// <summary>
    /// A feat was used: if it is the feat of a fork_specialatk.2da row, the attack is made (a sweep opens towards
    /// <paramref name="target"/>) and true is returned; otherwise false and the feat is left to its script.
    /// </summary>
    public bool SpecialAttackByFeat(Creature c, int feat, uint target)
    {
        if (!ForkClassRules.Pnp(_world) || SpecialAttackRowOfFeat(c, feat) is not (>= 0 and var row)) return false;
        string label = _world.Resources.TwoDA(SpecialAttackTable).Get(row, "Label");
        string text = SpecialAttack(c, label, _world.Get(target)) switch
        {
            SpecialAttackTooSmall => "You are too small for that.",
            SpecialAttackCannot => "You can't do that now.",
            _ => "",
        };
        if (text.Length > 0) ForkManeuvers.Tell(_world, c, text);
        return true;
    }

    /// <summary>
    /// <paramref name="c"/> makes the special attack <paramref name="label"/>, a standard action (or the row's Action).
    /// <paramref name="toward"/> is where a semicircle opens (default: behind it, where the tail is). Returns how many creatures
    /// it affected (failed the save, or were swept), or a negative refusal: -1 no such row, -2 the creature may not use it, -3
    /// too small, -4 the classic rules are in use, -5 dead or can't act.
    /// </summary>
    public int SpecialAttack(Creature c, string label, GameObject? toward = null)
    {
        if (!ForkClassRules.Pnp(_world)) return SpecialAttackClassic;
        var t = _world.Resources.TwoDA(SpecialAttackTable);
        int row = -1;
        bool listed = false;
        for (int i = 0; i < t.RowCount && row < 0; i++)
            if (string.Equals(t.Get(i, "Label"), label, StringComparison.OrdinalIgnoreCase)) { listed = true; if (SpecialAttackMay(t, i, c)) row = i; }
        if (row < 0) return listed ? SpecialAttackNotAllowed : SpecialAttackNoRow;
        if (c.Area == null || HitPoints.IsDead(c) || !CanAttack(c)) return SpecialAttackCannot;
        int size = CreatureRules.CreatureSize(_world, c);
        if (size < t.GetInt(row, "MinSize", 0)) return SpecialAttackTooSmall;
        bool crush = string.Equals(t.Get(row, "Kind"), "Crush", StringComparison.OrdinalIgnoreCase);
        string shape = t.Get(row, "Shape");
        bool body = string.Equals(shape, "Body", StringComparison.OrdinalIgnoreCase) || crush && !string.Equals(shape, "Semicircle", StringComparison.OrdinalIgnoreCase);
        float space = SpecialSpace(size) * FeetToMeters / 2, radius = space;
        if (SizeMap(t.Get(row, "Radius"), size) is { } feet && int.TryParse(feet, out int ft)) radius = ft * FeetToMeters;
        var spot = new Vector2(c.Position.X, c.Position.Y);
        var dir = Vector2.Zero;
        if (!body)
        {
            double angle = c.Facing * Math.PI / 180;
            var way = toward != null && toward != c ? new Vector2(toward.Position.X, toward.Position.Y) - spot : Vector2.Zero;
            dir = way.LengthSquared() > 0.01f ? Vector2.Normalize(way) : new Vector2(-(float)Math.Cos(angle), -(float)Math.Sin(angle));
            spot += dir * space;
        }
        int smaller = t.GetInt(row, "TargetSmallerBy", 0), dc = SpecialDc(c, t.Get(row, "DC"));
        int save = t.Get(row, "Save").ToLowerInvariant() switch { "fort" or "fortitude" => NwRules.SaveFort, "will" => NwRules.SaveWill, _ => NwRules.SaveReflex };
        bool foesOnly = t.GetInt(row, "Foes", 1) != 0;
        int type = t.GetInt(row, "DamageType", DamageBludgeoning);
        TurnEconomy.Note(_world, c, t.GetInt(row, "Action", TurnEconomy.Standard));
        int affected = 0;
        foreach (var o in c.Area.Objects.ToArray())
        {
            if (o is not Creature foe || foe == c || HitPoints.IsDead(foe) || foe.Area != c.Area) continue;
            if (foesOnly && _world.Factions.IsFriendOf(c, foe)) continue;
            if (CreatureRules.CreatureSize(_world, foe) > size - smaller) continue;
            var at = new Vector2(foe.Position.X, foe.Position.Y);
            if (Vector2.Distance(at, spot) > radius) continue;
            if (!body && Vector2.Dot(at - spot, dir) < -0.001f) continue;
            if (_crushes.ContainsKey((c.Id, foe.Id))) continue;
            BeginHostility(c, foe);
            int result = SavingThrow(foe, save, dc, NwRules.SaveTypeAll, c);
            if (crush)
            {
                if (result != 0) { ForkManeuvers.Tell(_world, foe, "Crush: you dodge out of the way."); continue; }
                Crushed(c, foe, t, row, size);
                affected++;
            }
            else
            {
                int damage = SpecialDamage(c, t, row, size, out _, out _, out _);
                if (result != 0) damage = t.GetInt(row, "Half", 1) != 0 ? damage / 2 : 0;
                else if (t.GetInt(row, "Prone", 0) != 0) KnockProne(c, foe);
                if (damage > 0) HitPoints.Damage(_world, foe, c.Id, new Dictionary<int, int> { [type] = damage }, 0, combat: true);
                TellBoth(c, foe, $"Tail sweep: {damage} damage{(result != 0 ? " (saved)" : "")}.");
                affected++;
            }
        }
        return affected;
    }

    /// <summary>Feet of the space a creature takes up on a side, by the size number: Medium 5, Large 10, Huge 15, Gargantuan 20, Colossal 30.</summary>
    static float SpecialSpace(int size) => size switch { <= 1 => 2.5f, 2 or 3 => 5, 4 => 10, 5 => 15, 6 => 20, _ => 30 };

    /// <summary>The value a size map ("5=2d8;6=4d6") gives for a size: the entry for the largest size up to it; a bare value is for all.</summary>
    static string? SizeMap(string spec, int size)
    {
        spec = spec.Trim();
        if (spec.Length == 0 || spec == "****") return null;
        if (!spec.Contains('=')) return spec;
        string? best = null;
        int at = int.MinValue;
        foreach (var part in spec.Split(';', StringSplitOptions.RemoveEmptyEntries))
        {
            var pair = part.Split('=', 2);
            if (pair.Length == 2 && int.TryParse(pair[0].Trim(), out int from) && from <= size && from > at) (best, at) = (pair[1].Trim(), from);
        }
        return best;
    }

    /// <summary>The save DC of a special attack: the breath weapon's (10 + half the dragon Hit Dice + Constitution), a creature local, or a number.</summary>
    int SpecialDc(Creature c, string spec)
    {
        spec = spec.Trim();
        var ints = c.Locals.Ints;
        if (spec.StartsWith("Local:", StringComparison.OrdinalIgnoreCase)) return ints.GetValueOrDefault(spec[6..].Trim());
        if (int.TryParse(spec, out int fixedDc)) return fixedDc;
        if (ints.GetValueOrDefault(BreathDcLocal) is > 0 and var set) return set;
        int hd = CreatureRules.ClassLevel(c, ForkDragons.DragonClass);
        if (hd <= 0) hd = c.TotalLevel;
        int ability = ForkTemplates.BreathDcAbility(_world, c);   // request 696
        return 10 + hd / 2 + CreatureRules.AbilityModifier(_world, c, ability >= 0 ? ability : NwRules.AbilityCon);
    }

    /// <summary>The damage of a row for this user (dice rolled, plus the Strength part), and the dice and the flat part for a crush that goes on.</summary>
    int SpecialDamage(Creature c, OpenWinter.Aurora.Formats.TwoDA t, int row, int size, out int n, out int die, out int flat)
    {
        n = die = 1;
        if (SizeMap(t.Get(row, "Dice"), size) is { } spec && ConstrictOf(spec) is var (count, sides)) (n, die) = (count, sides);
        else if (t.GetInt(row, "Natural", -1) is >= 0 and var natural)
        {
            var nat = _world.Resources.TwoDA(NaturalWeapons.Table);
            int steps = nat.GetInt(natural, "SizeScale", 0) != 0 ? size - MediumSize : 0;
            (n, die) = NaturalWeapons.Scaled(nat.GetInt(natural, "NumDice", 1), nat.GetInt(natural, "Die", 3), steps);
        }
        double mult = double.TryParse(t.Get(row, "StrMult"), NumberStyles.Float, CultureInfo.InvariantCulture, out var m) ? m : 0;
        flat = (int)Math.Floor(mult * CreatureRules.AbilityModifier(_world, c, NwRules.AbilityStr));
        return Math.Max(1, Dice.Roll(n, die) + flat);
    }

    /// <summary>A crush that took: the target is pinned and takes the damage now and every round it stays pinned.</summary>
    void Crushed(Creature c, Creature foe, OpenWinter.Aurora.Formats.TwoDA t, int row, int size)
    {
        int first = SpecialDamage(c, t, row, size, out int n, out int die, out int flat);
        var grab = new GrabOptions { NoTouch = true, NoAoo = true, KeepBreath = t.GetInt(row, "KeepBreath", 0) == 1 };
        Link(c, foe, grab);
        var hold = _grapples[foe.Id];
        hold.PinnedBy = c.Id;
        hold.PinUntil = _world.Time + RoundSeconds + 0.5;
        int type = t.GetInt(row, "DamageType", DamageBludgeoning);
        _crushes[(c.Id, foe.Id)] = new Crush { Dice = n, Die = die, Flat = flat, Type = type, Next = _world.Time + RoundSeconds };
        if (first > 0) HitPoints.Damage(_world, foe, c.Id, new Dictionary<int, int> { [type] = first }, 0, combat: true);
        TellBoth(c, foe, $"Crush: pinned, {first} damage.");
        GrapplePinned?.Invoke(c, foe);
        GrappleEvent("OW_ON_GRAPPLE_PIN", c, foe)?.Fire();
    }

    /// <summary>The clock of crushes: the pinned are hurt each round; a crush whose pin or grapple has ended is forgotten.</summary>
    void CrushStep()
    {
        if (_crushes.Count == 0) return;
        foreach (var (key, crush) in _crushes.ToList())
        {
            if (_world.Get(key.Holder) is not Creature holder || _world.Get(key.Held) is not Creature held || HitPoints.IsDead(holder) || HitPoints.IsDead(held)
                || !GrapplingWith(holder, held) || PinnedBy(held) != holder)
            {
                _crushes.Remove(key);
                continue;
            }
            if (_world.Time < crush.Next) continue;
            crush.Next += RoundSeconds;
            int damage = Math.Max(1, Dice.Roll(crush.Dice, crush.Die) + crush.Flat);
            HitPoints.Damage(_world, held, holder.Id, new Dictionary<int, int> { [crush.Type] = damage }, 0, combat: true);
            TellBoth(holder, held, $"Crush: {damage} damage.");
        }
    }

    /// <summary>
    /// Whether the creature may breathe and use its spell-like and supernatural abilities while in a grapple (a dragon's bite
    /// counts as a grapple but it still breathes if it passes a Concentration check, MM 3.5 p.71): it holds someone through a
    /// fork_grab row or a fork_specialatk row whose KeepBreath is 1.
    /// </summary>
    public bool KeepsBreath(Creature c) => _grapples.TryGetValue(c.Id, out var g) && g.Partners.Count > 0 && g.Grab?.KeepBreath == true;

    /// <summary>
    /// May the creature breathe, or use a spell-like or supernatural ability, now: 1 yes (it isn't grappling, or it keeps its
    /// breath and passed the Concentration check of DC <paramref name="dc"/>, 20 when 0), 0 no.
    /// </summary>
    public int GrappleBreath(Creature c, int dc = 0)
    {
        if (!GrappleReplaced || !InGrapple(c)) return 1;
        if (!KeepsBreath(c)) return 0;
        return CreatureRules.SkillCheck(_world, c, SkillConcentration, dc > 0 ? dc : 20) ? 1 : 0;
    }
}
