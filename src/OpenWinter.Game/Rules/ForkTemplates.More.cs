using OpenWinter.Game.Objects;
using OpenWinter.Game.Scripting;
using OpenWinter.Game.Society;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Requests 550 and 571 (the fourth batch of fork_template columns; tabletop rules only, like the rest of the table):
/// <list type="bullet">
/// <item>HPBonus (a fixed number), HPPerHD (for each Hit Die), HPBySize ("1=0;2=10;3=20;4=30;5=40;6=60;7=80", the size map of NatACBySize) and
/// HPPerHDCha (1: the Charisma modifier for each Hit Die, at least 1 in all): extra hit points that are not rolled, summed over the
/// templates (<see cref="HitPoints"/>, which <see cref="CreatureRules.HitPointBonus"/> adds) and gone with the template.</item>
/// <item>Vuln ("fire:50"): damage taken more of, in percent (a damage immunity effect of the opposite sign).</item>
/// <item>AbilityMin ("Int:3;Cha:3"): the creature's score in that ability is not less than this once everything has been added
/// (<see cref="AbilityFloor"/>); the 3 the game never goes below stays, so this is mostly a statement for the book's 3s above a lower stat.</item>
/// <item>Locals ("OW_RUN_FEAT=1;OW_COMBAT_REFLEXES=1"): creature integers the template sets while it is on (<see cref="SyncLocals"/>): what was there is put
/// back, or the integer taken away, when the template goes. A later template's value beats an earlier one's.</item>
/// </list>
/// </summary>
public sealed partial class ForkTemplates
{
    /// <summary>Creature local int: the extra hit points the templates give (summed by <see cref="Sync"/>).</summary>
    public const string HitPointsLocal = "OW_TEMPLATE_HP";
    /// <summary>Creature local ints, one for each ability: its AbilityMin; and a string, the integers Locals set ("NAME=was;..." was: a number, or - for none).</summary>
    public const string AbilityMinPrefix = "OW_TEMPLATE_ABMIN_", AbilityMaxPrefix = "OW_TEMPLATE_ABMAX_", LocalsSetLocal = "OW_TEMPLATE_LOCALS";

    /// <summary>Creature local int: the percent the creature's templates scale its fly speed by (FlySpeedMul), 0 for none.</summary>
    public const string FlyMulLocal = "OW_TEMPLATE_FLYMUL", Take10Local = "OW_TAKE10", Take10WasLocal = "OW_TEMPLATE_T10WAS";
    static readonly (string Column, string Local)[] SpeedColumns = [("SwimSpeed", "OW_SWIM"), ("ClimbSpeed", CreatureRules.ClimbSpeedLocal), ("BurrowSpeed", CreatureRules.BurrowSpeedLocal)];

    /// <summary>A speed cell of SwimSpeed, ClimbSpeed or BurrowSpeed: feet, land (the fastest ground speed) or half (half of it); 0 for none.</summary>
    static int SpeedFeet(World w, Creature c, string cell) => cell.ToLowerInvariant() switch
    {
        "" or "****" => 0,
        "land" => CreatureRules.LandSpeedFeet(w, c),
        "half" => CreatureRules.LandSpeedFeet(w, c) / 2,
        var s => int.TryParse(s, out int feet) ? feet : 0,
    };

    /// <summary>What the creature had in an integer before a template's Locals or speed put its own there.</summary>
    static int WasValue(Creature c, string name)
    {
        foreach (var piece in List(c.Locals.Strings.GetValueOrDefault(LocalsSetLocal) ?? ""))
            if (piece.StartsWith(name + "=", StringComparison.Ordinal)) return int.TryParse(piece[(name.Length + 1)..], out int was) ? was : 0;
        return c.Locals.Ints.GetValueOrDefault(name);
    }

    /// <summary>The fly speed with the templates' multiplier (FlySpeedMul).</summary>
    public static int FlySpeedMul(Creature c, int feet)
    {
        if (c.Locals.Ints.Count == 0 || c.Locals.Ints.GetValueOrDefault(FlyMulLocal) is not (> 0 and var percent)) return feet;
        int made = feet * percent / 100;
        // request 780, 4: FlyMax stops the multiplier there (a faster speed of its own stays)
        return c.Locals.Ints.GetValueOrDefault(FlyMaxLocal) is > 0 and var top ? Math.Max(feet, Math.Min(made, top)) : made;
    }

    public const string FlyMaxLocal = "OW_TEMPLATE_FLYMAX", GrabBonusLocal = "OW_TEMPLATE_GRABBONUS";

    public const string NoOldNaturalLocal = "OW_TEMPLATE_NOOLDNAT", NoSwimLocal = "OW_NO_SWIM", DrSwapLocal = "OW_TEMPLATE_DRSWAP",
        NoPsiPoolLocal = "OW_TEMPLATE_NOPSIPOOL", SkillPoolLocal = "OW_TEMPLATE_SKILLPOOL";

    static bool Flag(Creature c, string local) => c.Locals.Ints.Count > 0 && c.Locals.Ints.GetValueOrDefault(local) != 0;

    /// <summary>NoOldNatural: the natural weapons of its blueprint and race are gone (a template's own, by feat, stay).</summary>
    public static bool NoOldNatural(Creature c) => Flag(c, NoOldNaturalLocal);

    /// <summary>NoPsiPool: no power points of its own; only what it takes from elsewhere.</summary>
    public static bool NoPsiPool(Creature c) => Flag(c, NoPsiPoolLocal);

    /// <summary>DRSwap good:evil: a reduction that good overcomes is overcome by evil instead.</summary>
    public static ReductionBlow SwapReduction(GameObject target, ReductionBlow blow) =>
        blow.Tabletop && target is Creature c && Flag(c, DrSwapLocal)
            ? blow with { Traits = (blow.Traits & ~BlowTraits.Good) | ((blow.Traits & BlowTraits.Evil) != 0 ? BlowTraits.Good : BlowTraits.None) }
            : blow;

    /// <summary>
    /// SkillPool (skill labels, with NoSkills): the class skill points are gone and (2 + Int modifier) x 4 points replace them, shared out evenly:
    /// each listed skill counts that many ranks.
    /// </summary>
    static void SyncSkillPool(World w, Creature c, List<string> skills)
    {
        string text = string.Join(";", skills.Select(s => SkillRow(w, s)).Where(r => r >= 0).Distinct());
        if (text.Length == 0) { if (c.Locals.Strings.ContainsKey(SkillPoolLocal)) Forget(c, SkillPoolLocal); return; }
        string value = Math.Max(1, 2 + CreatureRules.AbilityModifier(w, c, NwRules.AbilityInt)) + ":" + text;
        if (c.Locals.Strings.GetValueOrDefault(SkillPoolLocal) != value) { c.Locals.Strings[SkillPoolLocal] = value; c.Locals.Touch(SkillPoolLocal); }
    }

    /// <summary>The ranks a SkillPool gives the creature in a skill.</summary>
    public static int PoolRanks(Creature c, int skill)
    {
        if (c.Locals.Strings.Count == 0 || c.Locals.Strings.GetValueOrDefault(SkillPoolLocal) is not { } value) return 0;
        var parts = value.Split(':', 2);
        return parts.Length == 2 && parts[1].Split(';').Contains(skill.ToString()) && int.TryParse(parts[0], out int ranks) ? ranks : 0;
    }

    /// <summary>FeatBan (feat rows or ranges, ";"): feats a creature of the template can't take.</summary>
    public static bool FeatBanned(World w, Creature c, int feat)
    {
        if (!c.Locals.Strings.ContainsKey(ListLocal)) return false;
        foreach (var label in Of(c))
            if (Row(w, label) is >= 0 and var row)
                foreach (var part in List(Cell(w, row, "FeatBan")))
                {
                    var ends = part.Split('-', 2);
                    if (int.TryParse(ends[0], out int from) && feat >= from && feat <= (ends.Length == 2 && int.TryParse(ends[1], out int to) ? to : from)) return true;
                }
        return false;
    }

    /// <summary>ItemBan "psionic": a creature of the template can't use psionic items (ForkPsionicItem).</summary>
    public static bool ItemBanned(World w, Creature c, Item item)
    {
        if (!c.Locals.Strings.ContainsKey(ListLocal) || ForkPsionicItem.Level(w, item) <= 0) return false;
        foreach (var label in Of(c))
            if (Row(w, label) is >= 0 and var row && List(Cell(w, row, "ItemBan")).Any(s => s.Equals("psionic", StringComparison.OrdinalIgnoreCase))) return true;
        return false;
    }

    static bool AbilityNeedMet(World w, Creature c, int row, int ability)
    {
        // request 780, 4: AbilityNeed "Int:3", that ability's modifier only for a creature whose own score is that much
        foreach (var (a, least) in AbilityPairs(Cell(w, row, "AbilityNeed")))
            if (a == ability && c.Abilities[a] < least) return false;
        return true;
    }

    static IEnumerable<(int Ability, int Value)> AbilityPairs(string cell)
    {
        foreach (var pair in List(cell))
        {
            var parts = pair.Split(':', StringSplitOptions.TrimEntries);
            int a = parts.Length == 2 ? Array.FindIndex(AbilityNames, n => string.Equals(n, parts[0], StringComparison.OrdinalIgnoreCase)) : -1;
            if (a >= 0 && int.TryParse(parts[1], out int value)) yield return (a, value);
        }
    }

    /// <summary>Take10: the skills (OW_TAKE10) the templates let the creature take 10 in; what the creature had is put back when none does.</summary>
    static void SyncTake10(Creature c, List<string>? skills)
    {
        if (skills != null)
        {
            if (!c.Locals.Ints.ContainsKey(Take10WasLocal)) { SetInt(c, Take10WasLocal, 1); SetString(c, Take10WasLocal, c.Locals.Strings.GetValueOrDefault(Take10Local) ?? ""); }
            var all = List(c.Locals.Strings.GetValueOrDefault(Take10WasLocal) ?? "").Concat(skills).Distinct(StringComparer.OrdinalIgnoreCase);
            string text = string.Join(';', all);
            if (c.Locals.Strings.GetValueOrDefault(Take10Local) != text) SetString(c, Take10Local, text);
        }
        else if (c.Locals.Ints.ContainsKey(Take10WasLocal))
        {
            string was = c.Locals.Strings.GetValueOrDefault(Take10WasLocal) ?? "";
            if (was.Length > 0) SetString(c, Take10Local, was); else Forget(c, Take10Local);
            ForgetInt(c, Take10WasLocal); Forget(c, Take10WasLocal);
        }
    }

    /// <summary>The extra hit points the creature's templates give.</summary>
    public static int HitPoints(Creature c) => c.Locals.Ints.Count > 0 ? c.Locals.Ints.GetValueOrDefault(HitPointsLocal) : 0;

    /// <summary>The lowest score the creature's templates leave an ability (0: they say nothing).</summary>
    /// <summary>AbilityMax (request 731): the score can't be higher than this, whatever raises it; int.MaxValue for no limit.</summary>
    public static int AbilityCeiling(Creature c, int ability) =>
        (uint)ability < 6 && c.Locals.Ints.Count > 0 && c.Locals.Ints.GetValueOrDefault(AbilityMaxPrefix + ability) is > 0 and var max ? max : int.MaxValue;

    public static int AbilityFloor(Creature c, int ability) =>
        (uint)ability < 6 && c.Locals.Ints.Count > 0 ? c.Locals.Ints.GetValueOrDefault(AbilityMinPrefix + ability) : 0;

    static void SyncMore(World w, Creature c)
    {
        int hp = 0, hd = Math.Max(1, c.TotalLevel);
        var floor = new int[6];
        var ceiling = new int[6];
        var locals = new Dictionary<string, int>();
        int flyMul = 0, burrow = 0;
        bool noFly = false;
        var speeds = new Dictionary<string, int>();
        var take10 = new List<string>();
        int grapple = 0, tremor = 0, flyStep = 0, flyMax = 0, grabBonus = 0;
        int noNatural = 0, noSwim = 0, swap = 0, noPool = 0;      // request 780, 5
        var skillPool = new List<string>();
        foreach (var label in Of(c))
        {
            if (Row(w, label) is not (>= 0 and var row)) continue;
            // request 590: speeds and breathing
            if (Int(w, row, "FlySpeedMul") is > 0 and var fm && fm != 100) flyMul = flyMul == 0 ? fm : flyMul * fm / 100;
            if (string.Equals(Cell(w, row, "FlySpeed"), "none", StringComparison.OrdinalIgnoreCase)) noFly = true;
            foreach (var (column, local) in SpeedColumns)
                if (SpeedFeet(w, c, Cell(w, row, column)) is > 0 and var feet)
                {
                    speeds[local] = Math.Max(speeds.GetValueOrDefault(local), feet);
                    if (column == "BurrowSpeed") { noFly = true; burrow = Math.Max(burrow, feet); }
                }
            if (Int(w, row, "Amphibious") == 1) locals["OW_WATERBREATH"] = 1;
            take10.AddRange(List(Cell(w, row, "Take10")));
            Traits685(w, row, locals);                               // request 685: AlsoRace, Vision, Untrained
            grapple += Int(w, row, "Grapple");                       // request 649
            flyStep += Int(w, row, "FlyManeuverStep");               // request 663
            grabBonus += Int(w, row, "GrabBonus");                   // request 780, 4
            if (Int(w, row, "NoOldNatural") == 1) noNatural = 1;     // request 780, 5
            if (string.Equals(Cell(w, row, "SwimSpeed"), "none", StringComparison.OrdinalIgnoreCase)) noSwim = 1;
            if (string.Equals(Cell(w, row, "DRSwap"), "good:evil", StringComparison.OrdinalIgnoreCase)) swap = 1;
            if (Int(w, row, "NoPsiPool") == 1) noPool = 1;
            skillPool.AddRange(List(Cell(w, row, "SkillPool")));
            if (Int(w, row, "FlyMax") is > 0 and var cap) flyMax = flyMax == 0 ? cap : Math.Min(flyMax, cap);
            tremor = Math.Max(tremor, Int(w, row, "Tremor"));
            hp += Int(w, row, "HPBonus") + Int(w, row, "HPPerHD") * hd + BySize(Cell(w, row, "HPBySize"), c.Size);
            if (Int(w, row, "HPPerHDCha") != 0)
                hp += Math.Max(1, CreatureRules.AbilityModifier(w, c, NwRules.AbilityCha) * hd);
            foreach (var pair in List(Cell(w, row, "AbilityMin")))
            {
                var parts = pair.Split(':', StringSplitOptions.TrimEntries);
                int a = parts.Length == 2 ? Array.FindIndex(AbilityNames, n => string.Equals(n, parts[0], StringComparison.OrdinalIgnoreCase)) : -1;
                if (a >= 0 && int.TryParse(parts[1], out int min)) floor[a] = Math.Max(floor[a], min);
            }
            foreach (var pair in List(Cell(w, row, "AbilityMax")))   // request 731, 5
            {
                var parts = pair.Split(':', StringSplitOptions.TrimEntries);
                int a = parts.Length == 2 ? Array.FindIndex(AbilityNames, n => string.Equals(n, parts[0], StringComparison.OrdinalIgnoreCase)) : -1;
                if (a >= 0 && int.TryParse(parts[1], out int max) && max > 0) ceiling[a] = ceiling[a] == 0 ? max : Math.Min(ceiling[a], max);
            }
            foreach (var pair in List(Cell(w, row, "Locals")))
            {
                int eq = pair.IndexOf('=');
                string name = eq > 0 ? pair[..eq].Trim() : pair;
                if (name.Length > 0 && int.TryParse(eq > 0 ? pair[(eq + 1)..] : "1", out int value)) locals[name] = value;
            }
        }
        foreach (var (local, feet) in speeds) locals[local] = Math.Max(feet, WasValue(c, local));   // never below what the creature had
        if (noFly) locals[ForkFlight.SpeedLocal] = 0;
        if (grapple != 0) locals[Combat.CombatSystem.BonusLocal] = WasValue(c, Combat.CombatSystem.BonusLocal) + grapple;
        if (tremor > 0) locals[ForkBurrow.TremorLocal] = Math.Max(tremor, WasValue(c, ForkBurrow.TremorLocal));
        SyncBonuses(w, c);
        Put(c, FlyStepLocal, flyStep);
        if (take10.Count > 0) SyncTake10(c, take10); else SyncTake10(c, null);
        bool changed = Put(c, HitPointsLocal, hp);
        changed |= Put(c, FlyMulLocal, flyMul);
        Put(c, FlyMaxLocal, flyMax);
        Put(c, GrabBonusLocal, grabBonus);
        Put(c, NoOldNaturalLocal, noNatural);
        Put(c, NoSwimLocal, noSwim);
        Put(c, DrSwapLocal, swap);
        Put(c, NoPsiPoolLocal, noPool);
        SyncSkillPool(w, c, skillPool);
        for (int a = 0; a < 6; a++) changed |= Put(c, AbilityMinPrefix + a, floor[a]) | Put(c, AbilityMaxPrefix + a, ceiling[a]);
        SyncLocals(c, locals);
        SyncMasters(w, c);
        ForkTemplatePick.AutoPick(w, c);
        if (changed) CreatureRules.SyncHitPoints(w, c);
    }

    /// <summary>Creature local ints from the templates (request 685): it also counts as other races (AlsoRacePrefix + racialtypes row), its special sight is only low-light, and skills it may use untrained (UntrainedPrefix + skills row).</summary>
    public const string AlsoRaceLocal = "OW_ALSO_RACE", AlsoRacePrefix = "OW_ALSO_RACE_", LowLightOnlyLocal = "OW_VISION_LOWLIGHT", UntrainedPrefix = "OW_UNTRAINED_";

    static void Traits685(World w, int row, Dictionary<string, int> locals)
    {
        var races = w.Resources.TwoDA("racialtypes");
        foreach (var name in List(Cell(w, row, "AlsoRace")))
        {
            int race = int.TryParse(name, out int n) ? n : Enumerable.Range(0, races.RowCount).FirstOrDefault(r => races.Get(r, "Label").Equals(name, StringComparison.OrdinalIgnoreCase), -1);
            if (race < 0) continue;
            locals[AlsoRaceLocal] = 1;
            locals[AlsoRacePrefix + race] = 1;
        }
        if (Int(w, row, "GhostGear") == 1) locals[Combat.ForkIncorporeal.GhostGearLocal] = 1;   // request 672
        if (Cell(w, row, "Vision").Equals("lowlight", StringComparison.OrdinalIgnoreCase)) locals[LowLightOnlyLocal] = 1;
        foreach (var name in List(Cell(w, row, "Untrained")))
            if (SkillRow(w, name) is >= 0 and var skill) locals[UntrainedPrefix + skill] = 1;
    }

    /// <summary>Sets the integers the templates ask for and puts back the ones no template asks for any more (what was there, or nothing).</summary>
    static void SyncLocals(Creature c, Dictionary<string, int> want)
    {
        var kept = new Dictionary<string, string>();
        foreach (var piece in List(c.Locals.Strings.GetValueOrDefault(LocalsSetLocal) ?? ""))
        {
            int eq = piece.IndexOf('=');
            if (eq > 0) kept[piece[..eq]] = piece[(eq + 1)..];
        }
        if (kept.Count == 0 && want.Count == 0) return;
        bool noted = false;
        foreach (var (name, value) in want)
        {
            if (!kept.ContainsKey(name)) { kept[name] = c.Locals.Ints.TryGetValue(name, out int was) ? was.ToString() : "-"; noted = true; }
            if (c.Locals.Ints.GetValueOrDefault(name, int.MinValue) != value) SetInt(c, name, value);
        }
        foreach (var name in kept.Keys.Where(n => !want.ContainsKey(n)).ToList())
        {
            if (int.TryParse(kept[name], out int was)) SetInt(c, name, was); else ForgetInt(c, name);
            kept.Remove(name); noted = true;
        }
        if (!noted) return;
        if (kept.Count == 0) Forget(c, LocalsSetLocal);
        else SetString(c, LocalsSetLocal, string.Join(';', kept.Select(p => p.Key + "=" + p.Value)));
    }

    // ------------------------------------------------------------------ request 594: a template's master

    /// <summary>Creature local objects (by the template's upper-case label): who laid the template on (ByPrefix) and the master it serves now (MasterPrefix); a local int (DonePrefix): the master has died and the script has run.</summary>
    public const string ByPrefix = "OW_TEMPLATE_BY_", MasterPrefix = "OW_TEMPLATE_MASTER_", DonePrefix = "OW_TEMPLATE_MDONE_";
    public static Func<int, int> CommandDice = sides => Random.Shared.Next(1, sides + 1);

    /// <summary>
    /// Master (type:NAME, the nearest creature of that creature type in the area; tag:TAG; creator, the one that laid the template on): the creature serves that master as a
    /// dominated associate of it from when it is found, as long as the template is on. OnMasterDeath: a script run (the creature is OBJECT_SELF) when that master dies; the
    /// service ends with it. CommandLimit (words): <see cref="Understands"/>.
    /// </summary>
    static void SyncMasters(World w, Creature c)
    {
        foreach (var label in Of(c))
        {
            if (Row(w, label) is not (>= 0 and var row) || Cell(w, row, "Master") is not { Length: > 0 } rule) continue;
            string key = label.ToUpperInvariant();
            if (c.Locals.Ints.ContainsKey(DonePrefix + key)) continue;
            uint stored = c.Locals.Objects.GetValueOrDefault(MasterPrefix + key, GameObject.InvalidId);
            if (stored != GameObject.InvalidId)
            {
                if (w.Get<Creature>(stored) is { IsDead: false, IsDestroyed: false }) continue;
                if (Cell(w, row, "OnMasterDeath") is { Length: > 0 } script) w.Scripts?.Run(script, c.Id);
                if (c.Master == stored) { c.Master = GameObject.InvalidId; c.AssociateType = AssociateService.None; }
                c.Locals.Objects.Remove(MasterPrefix + key);
                SetInt(c, DonePrefix + key, 1);
                continue;
            }
            if (c.Master != GameObject.InvalidId || FindMaster(w, c, key, rule) is not { } master) continue;
            AssociateService.Add(w, master, c, AssociateService.Dominated);
            c.Locals.Objects[MasterPrefix + key] = master.Id;
        }
    }

    static Creature? FindMaster(World w, Creature c, string key, string rule)
    {
        int colon = rule.IndexOf(':');
        string kind = (colon >= 0 ? rule[..colon] : rule).Trim().ToLowerInvariant(), arg = colon >= 0 ? rule[(colon + 1)..].Trim() : "";
        bool Alive(Creature x) => x != c && !x.IsDead && !x.IsDestroyed;
        switch (kind)
        {
            case "creator": return w.Get<Creature>(c.Locals.Objects.GetValueOrDefault(ByPrefix + key, GameObject.InvalidId)) is { } by && Alive(by) ? by : null;
            case "tag": return w.ByTag(arg).OfType<Creature>().FirstOrDefault(Alive);
            case "type":
                if (c.Area == null) return null;
                return w.AllObjects.OfType<Creature>().Where(x => Alive(x) && x.Area == c.Area && CreatureRules.CreatureType(w, x).Equals(arg, StringComparison.OrdinalIgnoreCase))
                    .OrderBy(x => System.Numerics.Vector3.Distance(x.Position, c.Position)).FirstOrDefault();
        }
        return null;
    }

    /// <summary>The template is gone: the creature stops serving the master it gave (a master the template did not give is left alone).</summary>
    static void ReleaseMaster(World w, Creature c, string label)
    {
        string key = label.ToUpperInvariant();
        uint stored = c.Locals.Objects.GetValueOrDefault(MasterPrefix + key, GameObject.InvalidId);
        if (stored != GameObject.InvalidId && c.Master == stored)
        {
            if (w.Get<Creature>(stored) is { } master) AssociateService.Remove(w, master, c);
            else { c.Master = GameObject.InvalidId; c.AssociateType = AssociateService.None; }
        }
        c.Locals.Objects.Remove(MasterPrefix + key); c.Locals.Objects.Remove(ByPrefix + key);
        ForgetInt(c, DonePrefix + key);
    }

    /// <summary>
    /// A creature of a template with CommandLimit (words) is told something of that many words: it understands it (true) up to the limit; each word over costs CommandStep (10) in 100 (at most 90)
    /// of being confused for a round. The engine's own orders carry no words, so scripts and dialogues ask.
    /// </summary>
    public static bool Understands(World w, Creature c, int words)
    {
        int limit = 0, step = 10;
        foreach (var label in Of(c))
            if (Row(w, label) is >= 0 and var row && Int(w, row, "CommandLimit") is > 0 and var l && (limit == 0 || l < limit))
            {
                limit = l;
                step = Int(w, row, "CommandStep") is > 0 and var s ? s : 10;   // request 780, 4
            }
        if (limit == 0 || words <= limit) return true;
        if (CommandDice(100) > Math.Min(90, (words - limit) * step)) return true;
        var k = EffectConstants.Of(w);
        w.System<EffectSystem>().Apply(new Effect { Type = k["EFFECT_TYPE_CONFUSED"], SubType = k.Extraordinary, Creator = c.Id, SpellId = -1 }, k.Temporary, c, 6f);
        return false;
    }
}

// Request 622: LAIf, a level adjustment that depends on a score when the template is laid on.
public sealed partial class ForkTemplates
{
    public const string LaIfPrefix = "OW_TEMPLATE_LAX_";
    static readonly string[] LaIfAbilities = ["Str", "Dex", "Con", "Int", "Wis", "Cha"];

    /// <summary>
    /// fork_template's optional LAIf: "Cha>18:+1;Str>=20:+2". Each part is an ability, a comparison (&gt; &gt;= &lt; &lt;= =), a number,
    /// ':' and the level adjustment added when the creature's score (everything the template gave included) meets it, as measured once
    /// the template is laid on; the sum is kept and goes with the template (<see cref="TemplateLA"/> adds it). Tabletop rules only.
    /// </summary>
    static int LaIf(World w, Creature c, int row)
    {
        int sum = 0;
        foreach (var part in List(Cell(w, row, "LAIf")))
        {
            var m = System.Text.RegularExpressions.Regex.Match(part.Replace(" ", ""), @"^([A-Za-z]{3})(>=|<=|>|<|=)(-?\d+):([+-]?\d+)$");
            if (!m.Success) continue;
            int a = Array.FindIndex(LaIfAbilities, n => n.Equals(m.Groups[1].Value, StringComparison.OrdinalIgnoreCase));
            if (a < 0) continue;
            int score = CreatureRules.AbilityScore(w, c, a), limit = int.Parse(m.Groups[3].Value);
            bool met = m.Groups[2].Value switch { ">" => score > limit, ">=" => score >= limit, "<" => score < limit, "<=" => score <= limit, _ => score == limit };
            if (met) sum += int.Parse(m.Groups[4].Value);
        }
        return sum;
    }

    static void LayLaIf(World w, Creature c, int row, string own)
    {
        string key = LaIfPrefix + own.ToUpperInvariant();
        int extra = Cell(w, row, "LAIf").Length > 0 ? LaIf(w, c, row) : 0;
        if (c.Locals.Ints.GetValueOrDefault(SizeLocalPrefix + own.ToUpperInvariant()) > 0) extra += Int(w, row, "SizeLA");   // request 685
        if (extra != 0) SetInt(c, key, extra); else ForgetInt(c, key);
    }

    static int LaIfOf(Creature c, string label) => c.Locals.Ints.GetValueOrDefault(LaIfPrefix + label.ToUpperInvariant());
}
