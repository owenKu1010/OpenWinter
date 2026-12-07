using OpenWinter.Game.Objects;
using OpenWinter.Game.Progression;
using OpenWinter.Game.Scripting;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Request 533a: what the undead and acquired templates of the Monster Manual (skeleton, zombie, ghost, lich) need beyond the
/// effects fork_template already puts on a creature. More columns of fork_template.2da (tabletop rules only):
/// <list type="bullet">
/// <item>SetAbility ("Con:none;Int:none;Wis:10;Cha:1"): an ability the creature has none of ("none": it counts as 10, a modifier
/// of 0, and nothing adds to it) or has the one value of (Wis 10, Cha 1; effects still add to that value). Where more templates
/// say, the later one counts.</item>
/// <item>SkillMod ("Hide:8;Listen:8"; a skills.2da row or Label): a bonus (or, negative, a penalty) to skills, an effect that goes
/// with the template. NoSkills 1: the creature's skill ranks all count as 0 (untrained checks still work: the ability modifier is
/// there).</item>
/// <item>NatACBySize ("1=0;2=1;3=2;4=2;5=3;6=6;7=10": a size number, the creature size 1 tiny or smaller to 7 colossal, and the
/// natural armour from that size up to the next entry): added to NatAC, and follows the creature when its size changes.</item>
/// <item>HitDie (12): the die of every Hit Die the creature takes from then on, a player's included (its level planner and the legal-character
/// check read it): a level of a d6 class gives a d12. For a creature that isn't a player's it is done at once, for all its Hit Dice:
/// HDDrop 1 takes away the Hit Dice of its levels in player classes (at least one is left; the Hit Dice of its monster classes
/// stay), HDMult (2 for the zombie) multiplies what is left, and the hit points are worked out again from d12 (the expected
/// roll as the planner gives it: a whole die up to the level MIN_LEVEL_FOR_MAX_HP, then the middle); what it had is kept and put back
/// when the template goes. Base attack bonus and saves are the classes' own: the book's (half the Hit Dice; a third, a third, half
/// and 2) come from a monster class in classes.2da that RacialClass/RacialHD give.</item>
/// <item>FeatsReplace 1: the creature loses all its feats and has only those the template's Feats gives; they are given back when the
/// template goes.</item>
/// <item>SingleAction 1 (the zombie): one move or one standard action a round, never both: a round's swings are one and the
/// turn-based action economy refuses a second kind. A charge (a full-round action) still lets it move and attack.</item>
/// </list>
/// Request 536 (the third batch: half-troll, saint, curst, dark creature), more columns:
/// <list type="bullet">
/// <item>Regen may go by Hit Dice like DR ("2@4,5@8"), and RegenPerHD ("0.5": a point for each two Hit Dice, rounded down) adds to it, at most
/// RegenMax when that is set. DRBypass may go by Hit Dice too ("magic@4,evil@8,evil@12": the last band reached counts).</item>
/// <item>ForceAlign names axes, with ";" between: good, evil, neutral (good-evil), lawful, chaotic, balanced (law-chaos); "chaotic;neutral" is always chaotic
/// neutral. The alignment it was is put back when the template goes, only if nothing has moved it since.</item>
/// <item>SpeedAdd (feet): added to the land speed, and to the fly speed of a creature that flies.</item>
/// <item>Rend ("2d6", or a size map "3=2d6;4=2d8") and RendStr (percent of the Strength modifier, 150): the creature's rend (the two-claw
/// damage <see cref="Combat.CombatSystem.RendLocal"/> reads) while the template is on.</item>
/// <item>Madness ("Wis:2:5": at a Wisdom of 2 or less, 5 in 100 each round it is dazed that round).</item>
/// <item>Immune also takes "polymorph" (no creature but itself changes its form) and "petrify" (nor petrifies it, and polymorph too), as
/// <see cref="ForkDragons.KeepsItsForm"/> reads.</item>
/// <item>RemoveDC ("10+HD", "15"): a magic that takes the template off (<see cref="TryRemoveByMagic"/>, called by a remove curse script) has to beat
/// it with a caster level check; no RemoveDC: nothing but a script's <see cref="Remove"/> takes it off.</item>
/// </list>
/// </summary>
public sealed partial class ForkTemplates
{
    /// <summary>Creature local ints the sums of the templates' columns are kept in (<see cref="Sync"/>): <see cref="AbilityLocals"/> per ability (-1 none, else the value), <see cref="NoSkillsLocal"/>, <see cref="SingleActionLocal"/>.</summary>
    public const string NoSkillsLocal = "OW_TEMPLATE_NOSKILLS", SingleActionLocal = "OW_TEMPLATE_SINGLE", AbilityPrefix = "OW_TEMPLATE_ABIL_";
    public static readonly string[] AbilityLocals = Enumerable.Range(0, 6).Select(a => AbilityPrefix + a).ToArray();
    /// <summary>Creature local string: the feats a FeatsReplace template took away (";"), by label. Local ints: how its Hit Dice were before (classes ";"), and its base hit points.</summary>
    /// <summary>Request 536: creature local ints kept from the templates: SpeedAdd's sum; 1 while a template's Rend (OW_REND) or Immune polymorph/petrify (OW_KEEPS_FORM) is what the creature has; the alignment a ForceAlign template found on its law-chaos axis (plus one), by label.</summary>
    public const string SpeedLocal = "OW_TEMPLATE_SPEED", RendOwnLocal = "OW_TEMPLATE_REND", KeepFormOwnLocal = "OW_TEMPLATE_KEEPFORM", AlignLcPrefix = "OW_TEMPLATE_ALC_";
    const string LostFeatsPrefix = "OW_TEMPLATE_LOST_", HdClassesPrefix = "OW_TEMPLATE_HDC_", HdHitPointsPrefix = "OW_TEMPLATE_HDP_";
    static readonly string[] AbilityNames = ["Str", "Dex", "Con", "Int", "Wis", "Cha"];

    // ------------------------------------------------------------------ what the sheet reads

    /// <summary>A template says the creature has no such ability score (-1) or only this one (a value above 0); null for neither.</summary>
    public static int? AbilityOverride(Creature c, int ability) =>
        (uint)ability < 6 && c.Locals.Ints.Count > 0 && c.Locals.Ints.TryGetValue(AbilityLocals[ability], out int v) && v != 0 ? v : null;

    /// <summary>Whether a template takes the creature's skill ranks away.</summary>
    public static bool NoSkills(Creature c) => c.Locals.Ints.Count > 0 && c.Locals.Ints.GetValueOrDefault(NoSkillsLocal) != 0;

    /// <summary>Whether a template leaves the creature one move or one standard action a round.</summary>
    public static bool SingleAction(Creature c) => c.Locals.Ints.Count > 0 && c.Locals.Ints.GetValueOrDefault(SingleActionLocal) != 0;

    /// <summary>The die the creature's templates make of every new Hit Die (HitDie), or 0.</summary>
    public static int HitDieOver(World w, Creature c, int cls = -1)
    {
        if (!c.Locals.Strings.ContainsKey(ListLocal) || !On(w)) return 0;
        int die = 0;
        foreach (var label in Of(c))
            if (Row(w, label) is >= 0 and var row && DieApplies(w, row, cls)) die = Math.Max(die, Int(w, row, "HitDie"));
        return die;
    }

    /// <summary>Request 767: a row with HitDieRacial 1 changes only the Hit Dice that are not levels in a player class.</summary>
    static bool DieApplies(World w, int row, int cls) => Int(w, row, "HitDieRacial") != 1 || cls >= 0 && !ProgressionRules.IsPlayerClass(w, cls);

    /// <summary>
    /// What the row's HitDie adds to the hit points of the Hit Dice already taken (each class's own die against the template's,
    /// as the planner expects a roll).
    /// </summary>
    static int DieDifference(World w, Creature c, int row, int die)
    {
        int level = 0, delta = 0;
        foreach (var cc in c.Classes)
            for (int i = 0; i < cc.Level; i++)
            {
                level++;
                if (DieApplies(w, row, cc.Class))
                    delta += LevelApplier.ExpectedHitPoints(w, level, die) - LevelApplier.ExpectedHitPoints(w, level, ProgressionRules.HitDie(w, cc.Class));
            }
        return delta;
    }

    /// <summary>The value a size map ("1=0;2=1;3=2") gives for a size: the entry of the biggest size up to it; 0 when none is.</summary>
    public static int BySize(string cell, int size)
    {
        int value = 0, at = int.MinValue;
        foreach (var part in List(cell))
        {
            int eq = part.IndexOf('=');
            if (eq <= 0 || !int.TryParse(part[..eq], out int from) || !int.TryParse(part[(eq + 1)..], out int v)) continue;
            if (from <= size && from >= at) { value = v; at = from; }
        }
        return value;
    }

    /// <summary>A skill's row from a skills.2da row number or Label (blanks and underscores ignored, any case); -1 when there is none.</summary>
    internal static int SkillRow(World w, string name)
    {
        if (int.TryParse(name, out int row)) return row;
        var t = w.Resources.TwoDA("skills");
        string Plain(string s) => s.Replace("_", "").Replace(" ", "").ToLowerInvariant();
        string want = Plain(name);
        for (int r = 0; r < t.RowCount; r++)
            if (Plain(t.Get(r, "Label")) == want) return r;
        return -1;
    }

    /// <summary>The skill bonuses and penalties a row's SkillMod names, as (skill row, amount).</summary>
    static IEnumerable<(int Skill, int Amount)> SkillMods(World w, int row)
    {
        foreach (var pair in List(Cell(w, row, "SkillMod")))
        {
            var parts = pair.Split(':', StringSplitOptions.TrimEntries);
            if (parts.Length == 2 && int.TryParse(parts[1], out int amount) && amount != 0 && SkillRow(w, parts[0]) is >= 0 and var skill)
                yield return (skill, amount);
        }
    }

    // ------------------------------------------------------------------ keeping the sums

    /// <summary>
    /// Puts the creature's locals right with what its templates say now (SetAbility, NoSkills, SingleAction): called as one
    /// goes on or off and every few seconds with the effects. Hit points follow an ability that changed.
    /// </summary>
    public static void Sync(World w, Creature c)
    {
        var abilities = new int[6];
        bool noSkills = false, single = false;
        foreach (var label in Of(c))
        {
            if (Row(w, label) is not (>= 0 and var row)) continue;
            foreach (var pair in List(Cell(w, row, "SetAbility")))
            {
                var parts = pair.Split(':', StringSplitOptions.TrimEntries);
                int a = parts.Length == 2 ? Array.FindIndex(AbilityNames, n => string.Equals(n, parts[0], StringComparison.OrdinalIgnoreCase)) : -1;
                if (a < 0) continue;
                if (string.Equals(parts[1], "none", StringComparison.OrdinalIgnoreCase)) abilities[a] = -1;
                else if (int.TryParse(parts[1], out int value) && value > 0) abilities[a] = value;
            }
            if (Int(w, row, "NoSkills") == 1) noSkills = true;
            if (Int(w, row, "SingleAction") == 1) single = true;
        }
        bool changed = false;
        for (int a = 0; a < 6; a++) changed |= Put(c, AbilityLocals[a], abilities[a]);
        Put(c, NoSkillsLocal, noSkills ? 1 : 0);
        Put(c, SingleActionLocal, single ? 1 : 0);
        if (changed) CreatureRules.SyncHitPoints(w, c);
        SyncRequest536(w, c);
        SyncMore(w, c);                                           // requests 550, 571
    }

    /// <summary>SpeedAdd, Rend and the polymorph and petrification immunities, from the creature's templates.</summary>
    static void SyncRequest536(World w, Creature c)
    {
        int speed = 0, keep = 0, rendStr = 0, one = 0;
        string? rend = null;
        foreach (var label in Of(c))
        {
            if (Row(w, label) is not (>= 0 and var row)) continue;
            if (Int(w, row, "SpeedAddOne") == 1) one += Int(w, row, "SpeedAdd");   // request 780, 4: to one way of moving only
            else speed += Int(w, row, "SpeedAdd");
            speed += SizeSpeed(w, c, label, row);
            if (Cell(w, row, "Rend") is { Length: > 0 } dice) { rend = BySizeText(dice, c.Size); rendStr = Int(w, row, "RendStr"); }
            foreach (var name in List(Cell(w, row, "Immune")))
                if (string.Equals(name, "petrify", StringComparison.OrdinalIgnoreCase)) keep = 2;
                else if (string.Equals(name, "polymorph", StringComparison.OrdinalIgnoreCase)) keep = Math.Max(keep, 1);
        }
        Put(c, SpeedLocal, speed);
        SyncFlight(w, c);
        Put(c, SpeedOneLocal, one);
        // the one way: its flight when that is faster than it walks, or as OW_SPEEDADD_MODE says (1 land, 2 flight)
        Put(c, SpeedOneFlyLocal, one != 0 && c.Locals.Ints.GetValueOrDefault(SpeedModeLocal) is var mode
            && (mode == 2 || mode == 0 && ForkFlight.WingSpeed(w, c) > CreatureRules.RaceSpeedFeet(w, c)) ? 1 : 0);
        // The creature's own OW_REND and OW_KEEPS_FORM are left alone while no template says; a template's are taken back when it goes.
        if (rend != null && rend.Length > 0)
        {
            c.Locals.Strings[Combat.CombatSystem.RendLocal] = rend; c.Locals.Touch(Combat.CombatSystem.RendLocal);
            Put(c, Combat.CombatSystem.RendStrLocal, rendStr);
            Put(c, RendOwnLocal, 1);
        }
        else if (c.Locals.Ints.ContainsKey(RendOwnLocal))
        {
            Forget(c, Combat.CombatSystem.RendLocal); ForgetInt(c, Combat.CombatSystem.RendStrLocal); ForgetInt(c, RendOwnLocal);
        }
        if (keep > 0) { Put(c, ForkDragons.KeepFormLocal, keep); Put(c, KeepFormOwnLocal, 1); }
        else if (c.Locals.Ints.ContainsKey(KeepFormOwnLocal)) { ForgetInt(c, ForkDragons.KeepFormLocal); ForgetInt(c, KeepFormOwnLocal); }
    }

    public const string FlyOwnLocal = "OW_TEMPLATE_FLY", FlyWasPrefix = "OW_TEMPLATE_FLYWAS_";
    static readonly string[] ManeuverNames = ["clumsy", "poor", "average", "good", "perfect"];

    /// <summary>
    /// 需求 539 FlySpeed (feet, or "land": its land speed) and FlyManeuver (clumsy to perfect, or 1 to 5): the creature flies at that speed
    /// and handles that well, if better than what it had (OW_FLY_SPEED, OW_FLY_MAN); what it had is kept and put back when no template gives it.
    /// </summary>
    static void SyncFlight(World w, Creature c)
    {
        int speed = 0, man = 0;
        foreach (var label in Of(c))
        {
            if (Row(w, label) is not (>= 0 and var row)) continue;
            if (!WingsGrow(w, c, row)) continue;   // request 672: WingsMinSize
            string fly = Cell(w, row, "FlySpeed");
            int given = string.Equals(fly, "land", StringComparison.OrdinalIgnoreCase) ? CreatureRules.LandSpeedFeet(w, c) : int.TryParse(fly, out int f) ? f : 0;
            if (Int(w, row, "FlyMax") is > 0 and var top) given = Math.Min(given, top);   // request 780, 4
            speed = Math.Max(speed, given);
            string m = Cell(w, row, "FlyManeuver");
            int at = Array.FindIndex(ManeuverNames, n => string.Equals(n, m, StringComparison.OrdinalIgnoreCase)) + 1;
            man = Math.Max(man, at > 0 ? at : int.TryParse(m, out int n2) ? Math.Clamp(n2, 1, 5) : 0);
        }
        string wasSpeed = FlyWasPrefix + "SPEED", wasMan = FlyWasPrefix + "MAN";
        if (speed > 0)
        {
            if (!c.Locals.Ints.ContainsKey(FlyOwnLocal))
            {
                SetInt(c, wasSpeed, c.Locals.Ints.GetValueOrDefault(ForkFlight.SpeedLocal) + 1);
                SetInt(c, wasMan, c.Locals.Ints.GetValueOrDefault(ForkFlight.ManeuverLocal) + 1);
                SetInt(c, FlyOwnLocal, 1);
            }
            SetInt(c, ForkFlight.SpeedLocal, Math.Max(c.Locals.Ints[wasSpeed] - 1, speed));
            int hadMan = c.Locals.Ints[wasMan] - 1;
            if (man > 0 || hadMan > 0) SetInt(c, ForkFlight.ManeuverLocal, Math.Max(hadMan, man));
        }
        else if (c.Locals.Ints.ContainsKey(FlyOwnLocal))
        {
            int s = c.Locals.Ints.GetValueOrDefault(wasSpeed) - 1, m2 = c.Locals.Ints.GetValueOrDefault(wasMan) - 1;
            if (s > 0) SetInt(c, ForkFlight.SpeedLocal, s); else ForgetInt(c, ForkFlight.SpeedLocal);
            if (m2 > 0) SetInt(c, ForkFlight.ManeuverLocal, m2); else ForgetInt(c, ForkFlight.ManeuverLocal);
            ForgetInt(c, wasSpeed); ForgetInt(c, wasMan); ForgetInt(c, FlyOwnLocal);
        }
    }

    /// <summary>The land speed (and fly speed) feet the creature's templates add (SpeedAdd).</summary>
    public static int SpeedAdd(Creature c, bool flying = false) => c.Locals.Ints.Count > 0 ? c.Locals.Ints.GetValueOrDefault(SpeedLocal)
        + (c.Locals.Ints.GetValueOrDefault(SpeedOneFlyLocal) == (flying ? 1 : 0) ? c.Locals.Ints.GetValueOrDefault(SpeedOneLocal) : 0) : 0;
    public const string SpeedOneLocal = "OW_TEMPLATE_SPEED_ONE", SpeedOneFlyLocal = "OW_TEMPLATE_SPEED_ONEFLY", SpeedModeLocal = "OW_SPEEDADD_MODE";

    /// <summary>The text a size map ("3=2d6;4=2d8") gives for a size: the entry of the biggest size up to it; a bare text is for all sizes; "" when none is.</summary>
    public static string BySizeText(string cell, int size)
    {
        if (!cell.Contains('=')) return cell.Trim();
        string value = "";
        int at = int.MinValue;
        foreach (var part in List(cell))
        {
            int eq = part.IndexOf('=');
            if (eq <= 0 || !int.TryParse(part[..eq], out int from)) continue;
            if (from <= size && from >= at) { value = part[(eq + 1)..].Trim(); at = from; }
        }
        return value;
    }

    /// <summary>A text that goes by Hit Dice ("magic@4,evil@8,evil@12": the band last reached counts); a text with no "@" is for all.</summary>
    public static string BandedText(string cell, int hitDice)
    {
        if (!cell.Contains('@') && !cell.Contains('＠')) return cell.Trim();
        string value = "";
        int reached = int.MinValue;
        foreach (var piece in cell.Replace('＠', '@').Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var parts = piece.Split('@', StringSplitOptions.TrimEntries);
            int from = parts.Length > 1 && int.TryParse(parts[1], out int f) ? f : 0;
            if (from <= hitDice && from >= reached) { value = parts[0]; reached = from; }
        }
        return value;
    }

    /// <summary>需求 539 TypeUnless: the creature is of a type the row names (";" apart): the template's Type doesn't change its type.</summary>
    static bool TypeUnless(World w, Creature c, int row) =>
        List(Cell(w, row, "TypeUnless")).Any(t => string.Equals(t, CreatureRules.CreatureType(w, c), StringComparison.OrdinalIgnoreCase));

    /// <summary>The fast healing a row gives at that many Hit Dice: Regen (which may go by Hit Dice), plus RegenPerHD of them, at most RegenMax.</summary>
    static int RegenAt(World w, int row, int hitDice, Creature? c = null)
    {
        // 需求 539 RegenBelow (percent): it heals only while the creature's hit points are under that part of its most (the half-vampire's).
        if (c != null && Int(w, row, "RegenBelow") is > 0 and var below && c.CurrentHitPoints * 100 >= below * CreatureRules.MaxHitPoints(w, c)) return 0;
        int regen = Banded(Cell(w, row, "Regen"), hitDice);
        if (double.TryParse(Cell(w, row, "RegenPerHD"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double per) && per > 0)
            regen += (int)Math.Floor(per * hitDice);
        return Int(w, row, "RegenMax") is > 0 and var most ? Math.Min(regen, most) : regen;
    }

    // ------------------------------------------------------------------ alignment

    /// <summary>ForceAlign as the (good-evil, law-chaos) values it fixes (100 good or lawful, 0 evil or chaotic, 50 between); null for an axis it leaves alone.</summary>
    public static (int? GoodEvil, int? LawChaos) ForcedAxes(string cell)
    {
        int? ge = null, lc = null;
        foreach (var word in cell.Split([';', '+', ' '], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            switch (word.ToLowerInvariant())
            {
                case "good": ge = 100; break;
                case "evil": ge = 0; break;
                case "neutral": ge = 50; break;
                case "lawful": lc = 100; break;
                case "chaotic": lc = 0; break;
                case "balanced": lc = 50; break;
            }
        return (ge, lc);
    }

    /// <summary>A ForceAlign template goes on: the axes it names are fixed, what they were noted to put back.</summary>
    static void ForceAlignment(World w, Creature c, string label, int row)
    {
        var (ge, lc) = ForcedAxes(Cell(w, row, "ForceAlign"));
        string key = AlignGivenPrefix + label.ToUpperInvariant(), lcKey = AlignLcPrefix + label.ToUpperInvariant();
        if (ge == null && lc == null) return;
        if (ge is { } g)
        {
            // 需求 393: the template fixes the good-evil axis; the value it was is noted to put back
            if (!c.Locals.Ints.ContainsKey(key)) SetInt(c, key, c.GoodEvil + 1);
            c.GoodEvil = g;
        }
        if (lc is { } l)
        {
            if (!c.Locals.Ints.ContainsKey(lcKey)) SetInt(c, lcKey, c.LawfulChaotic + 1);
            c.LawfulChaotic = l;
        }
    }

    /// <summary>A ForceAlign template comes off: each axis it fixed goes back to what it was, if nothing has moved it since and no other template fixes it.</summary>
    static void ReleaseAlignment(World w, Creature c, string label, int row, List<string> others)
    {
        string key = AlignGivenPrefix + label.ToUpperInvariant(), lcKey = AlignLcPrefix + label.ToUpperInvariant();
        var (ge, lc) = row >= 0 ? ForcedAxes(Cell(w, row, "ForceAlign")) : (null, null);
        var rest = others.Select(l => Row(w, l)).Where(r => r >= 0).Select(r => ForcedAxes(Cell(w, r, "ForceAlign"))).ToList();
        if (c.Locals.Ints.TryGetValue(key, out int was))
        {
            ForgetInt(c, key);
            if (rest.All(x => x.GoodEvil == null) && ge is { } g && c.GoodEvil == g) c.GoodEvil = Math.Clamp(was - 1, 0, 100);
        }
        if (c.Locals.Ints.TryGetValue(lcKey, out int wasLc))
        {
            ForgetInt(c, lcKey);
            if (rest.All(x => x.LawChaos == null) && lc is { } l && c.LawfulChaotic == l) c.LawfulChaotic = Math.Clamp(wasLc - 1, 0, 100);
        }
    }

    // ------------------------------------------------------------------ madness, and a magic that takes a template off

    const string MadnessTagPrefix = "OW_TMPLMAD_";
    float _madness;

    /// <summary>Madness ("Wis:2:5"): each round a creature whose score is that low or lower is dazed for the round with that chance in 100.</summary>
    void MadnessStep(float dt)
    {
        if ((_madness += dt) < 6f) return;
        _madness = 0;
        var k = EffectConstants.Of(world);
        foreach (var c in world.AllObjects.OfType<Creature>().Where(x => !x.IsDead && x.Area != null && x.Locals.Strings.ContainsKey(ListLocal)).ToList())
            foreach (var label in Of(c))
            {
                if (Row(world, label) is not (>= 0 and var row)) continue;
                var parts = Cell(world, row, "Madness").Split(':', StringSplitOptions.TrimEntries);
                int a = parts.Length == 3 ? Array.FindIndex(AbilityNames, n => string.Equals(n, parts[0], StringComparison.OrdinalIgnoreCase)) : -1;
                if (a < 0 || !int.TryParse(parts[1], out int atMost) || !int.TryParse(parts[2], out int percent)) continue;
                if (CreatureRules.AbilityScore(world, c, a) > atMost || Dice(100) > percent) continue;
                world.System<EffectSystem>().Apply(new Effect { Type = Combat.CombatK.EffectDazed, SubType = k.Supernatural, Creator = c.Id, SpellId = -1, Tag = MadnessTagPrefix + label.ToUpperInvariant() }, k.Temporary, c, 6f);   // not the template tag: Refresh would take it off at once
                break;
            }
    }

    /// <summary>The roll of a die with that many sides (a test sets it).</summary>
    public Func<int, int> Dice = sides => Random.Shared.Next(1, sides + 1);

    /// <summary>
    /// A magic that takes the template off (remove curse): with RemoveDC ("10+HD", "15") it has to beat it with a caster level check, a d20 and the
    /// caster level against the Difficulty Class, else the template stays. Returns 1 it was taken off, 0 the check failed, -1 it hadn't the
    /// template, -2 the template can't be taken off by magic (no RemoveDC).
    /// </summary>
    public static int TryRemoveByMagic(World w, Creature c, string label, int casterLevel, int d20 = 0)
    {
        if (!Has(c, label)) return -1;
        int row = Row(w, label);
        string cell = row < 0 ? "" : Cell(w, row, "RemoveDC").Replace(" ", "").ToUpperInvariant();
        if (cell.Length == 0) return -2;
        int dc = 0;
        foreach (var part in cell.Split('+', StringSplitOptions.RemoveEmptyEntries))
            dc += part == "HD" ? Math.Max(1, c.TotalLevel) : int.TryParse(part, out int n) ? n : 0;
        int roll = d20 > 0 ? d20 : w.System<ForkTemplates>().Dice(20);
        return roll + casterLevel >= dc && Remove(w, c, Label(w, row)) == 1 ? 1 : 0;
    }

    /// <summary>Sets a creature local int (0 takes it away); true when that changed anything.</summary>
    static bool Put(Creature c, string name, int value)
    {
        int now = c.Locals.Ints.GetValueOrDefault(name);
        if (now == value) return false;
        if (value == 0) ForgetInt(c, name); else SetInt(c, name, value);
        return true;
    }

    // ------------------------------------------------------------------ feats

    /// <summary>FeatsReplace: the feats the creature has that the row's own Feats doesn't give are taken away, and remembered.</summary>
    static void ReplaceFeats(World w, Creature c, string label, int row)
    {
        string key = LostFeatsPrefix + label.ToUpperInvariant();
        if (Int(w, row, "FeatsReplace") != 1 || c.Locals.Strings.ContainsKey(key)) return;
        var keep = List(Cell(w, row, "Feats")).Select(s => int.TryParse(s, out int f) ? f : -1).ToHashSet();
        keep.UnionWith(Proficiencies(w));                         // request 767: it still knows its weapons
        var lost = c.Feats.Where(f => !keep.Contains(f)).Distinct().ToList();
        if (lost.Count == 0) return;
        c.Feats.RemoveAll(f => !keep.Contains(f));
        SetString(c, key, string.Join(';', lost));
    }

    /// <summary>The proficiency feats: those baseitems.2da asks for to use an item (ReqFeat0-4).</summary>
    static IEnumerable<int> Proficiencies(World w)
    {
        var t = w.Resources.TwoDA("baseitems");
        for (int r = 0; r < t.RowCount; r++)
            for (int i = 0; i < 5; i++)
                if (t.GetInt(r, "ReqFeat" + i, -1) is >= 0 and var feat) yield return feat;
    }

    /// <summary>What <see cref="ReplaceFeats"/> took away comes back (the ones the creature has again are not doubled).</summary>
    static void RestoreFeats(Creature c, string label)
    {
        string key = LostFeatsPrefix + label.ToUpperInvariant();
        foreach (var s in List(c.Locals.Strings.GetValueOrDefault(key) ?? ""))
            if (int.TryParse(s, out int feat) && !c.Feats.Contains(feat)) c.Feats.Add(feat);
        Forget(c, key);
    }

    // ------------------------------------------------------------------ Hit Dice of a creature that isn't a player's

    /// <summary>
    /// HitDie, HDDrop and HDMult for a creature that isn't a player's (a player's levels were chosen; only its new ones take the
    /// die, <see cref="HitDieOver"/>): done once, remembered so <see cref="RestoreHitDice"/> can put it back.
    /// </summary>
    static void RebuildHitDice(World w, Creature c, string label, int row)
    {
        int die = Int(w, row, "HitDie");
        string key = HdClassesPrefix + label.ToUpperInvariant();
        string gained = HdHitPointsPrefix + "PC_" + label.ToUpperInvariant();
        if (die <= 0 || c.Locals.Strings.ContainsKey(key) || c.Locals.Ints.ContainsKey(gained)) return;
        if (c.IsPC || Int(w, row, "HitDieRacial") == 1)
        {
            // Request 767: a player's dice already taken change too (undead: every Hit Die is a d12); a racial-only die leaves class levels.
            CreatureRules.EnsureInit(w, c);
            int delta = DieDifference(w, c, row, die);
            if (delta == 0) return;
            delta = Math.Max(delta, 1 - c.BaseHitPoints);
            c.BaseHitPoints += delta;
            SetInt(c, gained, delta);
            CreatureRules.SyncHitPoints(w, c);
            w.MarkChanged(c);
            return;
        }
        CreatureRules.EnsureInit(w, c);
        if (c.Classes.Count == 0) return;
        SetString(c, key, string.Join(';', c.Classes.Select(x => x.Class + ":" + x.Level)));
        SetInt(c, HdHitPointsPrefix + label.ToUpperInvariant(), c.BaseHitPoints);

        if (Int(w, row, "HDDrop") == 1)
        {
            // The levels of player classes go; the monster classes' (the creature's own Hit Dice) stay. One is always left.
            bool racial = c.Classes.Any(x => !ProgressionRules.IsPlayerClass(w, x.Class));
            var keepOne = racial ? null : c.Classes.OrderByDescending(x => x.Level).First();
            foreach (var cc in c.Classes.Where(x => ProgressionRules.IsPlayerClass(w, x.Class)).ToList())
            {
                if (cc == keepOne) cc.Level = 1;
                else c.Classes.Remove(cc);
            }
        }
        int mult = Math.Max(1, Int(w, row, "HDMult"));
        if (mult > 1)
        {
            // The Hit Dice that are left, times mult, are all of the class with most of them (a monster's own first).
            var most = c.Classes.OrderByDescending(x => !ProgressionRules.IsPlayerClass(w, x.Class)).ThenByDescending(x => x.Level).First();
            most.Level += c.TotalLevel * (mult - 1);
        }
        int hp = 0;
        for (int i = 1; i <= c.TotalLevel; i++) hp += LevelApplier.ExpectedHitPoints(w, i, die);
        c.BaseHitPoints = hp;
        CreatureRules.SyncHitPoints(w, c);
        w.MarkChanged(c);
    }

    /// <summary>Puts the Hit Dice and base hit points back that <see cref="RebuildHitDice"/> changed.</summary>
    static void RestoreHitDice(World w, Creature c, string label)
    {
        string key = HdClassesPrefix + label.ToUpperInvariant(), hpKey = HdHitPointsPrefix + label.ToUpperInvariant();
        string gained = HdHitPointsPrefix + "PC_" + label.ToUpperInvariant();
        if (c.Locals.Ints.TryGetValue(gained, out int delta))
        {
            c.BaseHitPoints -= delta;
            ForgetInt(c, gained);
            CreatureRules.SyncHitPoints(w, c);
            w.MarkChanged(c);
        }
        if (!c.Locals.Strings.TryGetValue(key, out var saved)) return;
        var was = new Dictionary<int, int>();
        foreach (var pair in List(saved))
        {
            var parts = pair.Split(':');
            if (parts.Length == 2 && int.TryParse(parts[0], out int cls) && int.TryParse(parts[1], out int level)) was[cls] = level;
        }
        foreach (var (cls, level) in was)
        {
            var cc = c.Classes.FirstOrDefault(x => x.Class == cls);
            if (cc == null) c.Classes.Add(new CreatureClass { Class = cls, Level = level });
            else cc.Level = level;
        }
        if (c.Locals.Ints.TryGetValue(hpKey, out int hp)) c.BaseHitPoints = hp;
        Forget(c, key);
        ForgetInt(c, hpKey);
        CreatureRules.SyncHitPoints(w, c);
        w.MarkChanged(c);
    }
}
