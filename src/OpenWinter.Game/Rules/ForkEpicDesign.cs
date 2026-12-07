using System.Text.Json;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Skills;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Epic spells of the caster's own making (Epic Level Handbook, "Developing Unique Epic Spells"; SRD epic spells): seeds
/// and factors add up to the Spellcraft DC, and the DC sets the price. Seed numbers are the rows of epicspellseeds.2da.
/// <para>
/// Seeds and spells the game can only act out with stand-ins are offered while <see cref="PnpRule.EpicCompromise"/> is on
/// (<see cref="Compromise"/>). Factors left out: ritual participants, stone tablets, contingent triggers, costly components.
/// </para>
/// </summary>
public static class ForkEpicDesign
{
    public const int Afflict = 0, AnimateDead = 1, Animate = 2, Armor = 3, Banish = 4, Compel = 5, Conceal = 6, Conjure = 7, Contact = 8, Delude = 9, Destroy = 10, Dispel = 11,
        Energy = 12, Foresee = 13, Fortify = 14, Heal = 15, Life = 16, Reflect = 19, Reveal = 20, Slay = 22, Summon = 23,
        Transform = 25, Transport = 26, Ward = 27;

    /// <summary>The book's kinds of undead for the animate dead seed: DC modifier and the blueprint that stands for each
    /// (the game has no ghost).</summary>
    public static readonly IReadOnlyDictionary<string, (int Dc, string ResRef)> Undead = new Dictionary<string, (int, string)>
    {
        ["skeleton"] = (-12, "nw_skeleton"), ["zombie"] = (-12, "nw_zombie01"), ["ghoul"] = (-10, "nw_ghoul"), ["shadow"] = (-8, "nw_shadow"),
        ["ghast"] = (-6, "nw_ghoullord"), ["wight"] = (-4, "nw_wight"), ["wraith"] = (-2, "nw_wraith"), ["mummy"] = (0, "nw_mummy"),
        ["spectre"] = (2, "nw_spectre"), ["mohrg"] = (4, "nw_mohrg"), ["vampire"] = (6, "nw_vampire001"),
    };

    /// <summary>The forms of the transform seed: rows of polymorph.2da.</summary>
    public static int Form(string choice) => choice switch { "" or "chicken" => 40, "penguin" => 26, "cow" => 27, _ => -1 };

    /// <summary>Base DC of a seed the engine can act out (the book's table), 0 for the others.</summary>
    public static int Seed(int seed) => seed switch
    {
        Afflict => 14, AnimateDead => 23, Animate => 25, Armor => 14, Banish => 27, Compel => 19, Conceal => 17, Destroy => 29,
        Conjure => 21, Contact => 23, Delude => 14, Dispel => 19, Energy => 19, Foresee => 17, Fortify => 17, Heal => 25, Life => 27, Reflect => 27,
        Reveal => 25,                                                                // only the use that pierces illusions
        Slay => 25, Summon => 14, Transform => 21, Transport => 27, Ward => 14, _ => 0,
    };

    public const int MaxDesigns = 20, MaxParts = 8, MaxCount = 500, KnowledgeForLife = 24;
    public const string Variable = "OW_EPIC_DESIGN_";

    /// <summary>One seed of a design. <paramref name="Choice"/> says which way the seed is used (see <see cref="PartDc"/>),
    /// <paramref name="Extra"/> how many steps above its base, <paramref name="Options"/> the seed's named add-ons.</summary>
    public sealed record Part(int Seed, string Choice = "", int Extra = 0, string[]? Options = null)
    {
        public bool Has(string option) => Options?.Contains(option) == true;
    }

    /// <summary>The factors, each the number of times it is applied (a flag is 0 or 1).</summary>
    public sealed record Factors(
        int FasterRounds = 0, bool OneAction = false, bool Quickened = false, int Duration = 0, bool Permanent = false,
        bool Dismissible = false, int Range = 0, int ExtraTargets = 0, string Area = "", int AreaSize = 0, int SaveDc = 0,
        int SpellResistance = 0, int DispelCheck = 0, int DieUp = 0,
        bool NoVerbal = false, bool NoSomatic = false,
        // mitigating
        int Backlash = 0, int BurnXp = 0, int SlowerMinutes = 0, bool Personal = false, int DieDown = 0, int Days = 0,
        // slot levels of the other casters (10: an epic slot); a costly material component; goes off when the caster is badly hurt
        int[]? Helpers = null, bool Material = false, bool Contingent = false);

    /// <summary>A design with <paramref name="Book"/> set is one of <see cref="ForkEpicBookSpells"/>: no parts or factors.</summary>
    public sealed record Design(string Name, Part[] Parts, Factors? Factors = null, string Book = "");

    public enum Error { None, Off, NotCaster, Disabled, Empty, Seed, UnknownSeed, Knowledge, Factor, Full, Gold, Experience, InCombat, NoDesign, StandIn }

    public static string Text(Error e) => e switch
    {
        Error.Off => "The engine's epic spell development is switched off.",
        Error.NotCaster => "You need Epic Spellcasting to develop epic spells.",
        Error.Disabled => "This module does not allow developing epic spells.",
        Error.Empty => "Give the spell a name and at least one seed.",
        Error.Seed => "The engine cannot act out one of those seeds yet.",
        Error.UnknownSeed => "You don't have all of the spell's seeds.",
        Error.Knowledge => "The heal and life seeds need 24 ranks of Lore.",
        Error.Factor => "Those factors don't go together.",
        Error.Full => "You can keep no more spells of your own.",
        Error.Gold => "You don't have the gold to develop it.",
        Error.Experience => "Developing it would cost you a level.",
        Error.InCombat => "You can't do that while fighting.",
        Error.NoDesign => "You have no such spell.",
        Error.StandIn => "The game can only act that spell out in part, and the rules page has that switched off.",
        _ => "",
    };

    /// <summary>The seed's base DC plus its own adjustments. -1 when the part makes no sense.</summary>
    public static int PartDc(Part p)
    {
        int dc = Seed(p.Seed), n = p.Extra;
        if (dc == 0 || n < 0 || n > MaxCount) return -1;
        switch (p.Seed)
        {
            case Destroy: return dc + 2 * n;                                         // 20d6, +1d6 a step
            case Energy:                                                             // 10d6 bolt of one energy
                return IsEnergy(p.Choice) ? dc + 2 * n : -1;
            case Slay:
                // "levels": 2d4 negative levels, +1d4 a step; else death (80 HD), +80 HD or one creature a step.
                return p.Choice == "levels" ? dc + 4 * n : p.Choice is "" or "death" ? dc + 8 * n : -1;
            case Armor:                                                              // +4 armour or natural armour
                if (p.Choice is "" or "armor" or "natural") return dc + 2 * n;
                return p.Choice is "deflection" or "dodge" ? dc + 10 * n : -1;       // +1 of another type, +10 a step
            case Fortify:
                if (p.Choice == "sr") return 27 + (n >= 0 ? 4 * n : 0);              // spell resistance 25
                if (p.Choice == "dr") return dc + 2 * n + (p.Has("epic") ? 15 : 0);
                return IsAbility(p.Choice) || p.Choice is "fort" or "ref" or "will" or "natural" or "temphp"
                    || p.Choice.StartsWith("resist-") && IsEnergy(p.Choice[7..]) ? dc + 2 * n : -1;
            case Afflict:
                if (p.Choice is "" or "attack" or "save" or "skill") return dc + 2 * n;   // -2, +2 a further -1
                return IsAbility(p.Choice) || p.Choice is "sr" ? dc + 4 * n : -1;         // -1, +4 a further -1
            case Heal: return dc + (p.Has("drain") ? 6 : 0) + (p.Has("levels") ? 2 : 0);
            case Life: return dc;
            case Ward:                                                               // absorbs the first 5 damage a round
                if (IsEnergy(p.Choice)) return dc + n;
                if (p.Choice == "magic") return n <= 8 ? dc + 20 * n : -1;           // shuts out spells up to 1st level, +1 a step
                if (p.Choice == "creature") return n == 0 ? dc : -1;                 // hedges out the kind of the creature aimed at
                return p.Choice is "" or "physical" ? dc + 2 * n + (p.Has("all") ? 4 : 0) : -1;
            case Conjure: return Conjured.ContainsKey(p.Choice) ? dc + 2 * n : -1;
            case Contact: return n <= 20 ? dc + n + (p.Has("tongues") ? 4 : 0) : -1;
            case Delude: return n <= 20 ? dc + n + (p.Has("sound") ? 2 : 0) : -1;     // one more image a step
            case Dispel: return dc + n;                                              // d20+10, +1 a step
            case Conceal: return dc + (p.Has("displacement") ? 2 : p.Has("lasting") ? 4 : 0);
            case AnimateDead:                                                        // 20 HD; +2 HD made and controlled a step
                return Undead.TryGetValue(p.Choice == "" ? "skeleton" : p.Choice, out var kind) ? dc + kind.Dc + 3 * n : -1;
            case Banish:                                                             // 14 HD of outsiders; +2 HD a step
                return p.Choice == "" ? dc + n : p.Choice == "other" ? dc + n + 20 : -1;
            case Compel: return n > 0 ? -1 : p.Choice is "" or "charm" ? dc : p.Choice == "dominate" ? dc + 10 : -1;
            case Foresee: return dc + 2 * n;                                         // one fact, one more a step
            case Reflect:                                                            // spells up to 1st level, +1 level a step; or 5 attacks, +1 a step
                if (p.Choice is "" or "spells") return n <= 9 ? dc + 20 * n : -1;
                return p.Choice is "melee" or "ranged" ? dc + 4 * n : -1;
            case Summon: return dc + 2 * n;                                          // an outsider of CR 2, +1 CR a step
            case Transform: return n == 0 && Form(p.Choice) >= 0 ? dc + 5 : -1;      // +5: a change of creature type
            case Transport: return n > 0 ? -1 : p.Choice == "" ? dc : p.Choice == "timestop" ? dc + 8 : -1;
            case Animate or Reveal: return n == 0 ? dc : -1;
            default: return dc;
        }
    }

    /// <summary>What the conjure seed can make here: a blueprint that stands for the object.</summary>
    public static readonly IReadOnlyDictionary<string, string> Conjured = new Dictionary<string, string>
    {
        [""] = "nw_it_torch001", ["torch"] = "nw_it_torch001", ["longsword"] = "nw_wswls001", ["dagger"] = "nw_wswdg001",
        ["shield"] = "nw_ashsw001", ["armor"] = "nw_aarcl004", ["bow"] = "nw_wbwln001", ["arrows"] = "nw_wamar001",
    };

    /// <summary>Whether the game can only act the design out with stand-ins (<see cref="PnpRule.EpicCompromise"/>).</summary>
    public static bool Compromise(Design d) => ForkEpicBookSpells.Get(d.Book) is { } book ? book.StandIn
        : d.Parts.Any(p => p.Seed is Animate or Banish or Conjure or Contact or Delude or Summon or Transform);

    public static bool IsEnergy(string s) => s is "acid" or "cold" or "electrical" or "fire" or "sonic";
    public static bool IsAbility(string s) => s is "str" or "dex" or "con" or "int" or "wis" or "cha";

    /// <summary>The final Spellcraft DC: seeds, then factors, then permanence (x5), then the mitigating factors. -1 when invalid.</summary>
    public static int Dc(Design d, int casterHitDice = 100)
    {
        if (!string.IsNullOrEmpty(d.Book))
            return d.Parts is { Length: 0 } && d.Factors == null && ForkEpicBookSpells.Get(d.Book) is { } book ? book.Dc : -1;
        if (d.Parts is not { Length: > 0 and <= MaxParts }) return -1;
        var f = d.Factors ?? new Factors();
        int[] counts = [f.FasterRounds, f.Duration, f.Range, f.ExtraTargets, f.AreaSize, f.SaveDc, f.SpellResistance, f.DispelCheck,
            f.DieUp, f.Backlash, f.BurnXp, f.SlowerMinutes, f.DieDown, f.Days];
        if (counts.Any(n => n < 0 || n > MaxCount)) return -1;
        if (f.Helpers is { } helpers && (helpers.Length > ForkEpicRitual.MostHelpers || helpers.Any(h => h is < 1 or > ForkEpicRitual.Epic))) return -1;
        if (f.FasterRounds > 9 || f.SlowerMinutes > 10 || f.BurnXp > 200 || f.Backlash > 2 * casterHitDice) return -1;
        // one casting time, one die step each way (d20 at most, d4 at least), and a permanent spell has no duration to double
        if ((f.OneAction || f.Quickened) && (f.FasterRounds > 0 || f.SlowerMinutes > 0 || f.Days > 0) || f.OneAction && f.Quickened) return -1;
        if (f.DieUp > 3 || f.DieDown > 1 || f.DieUp > 0 && f.DieDown > 0) return -1;
        if (f.Permanent && f.Duration > 0) return -1;
        if (f.Area is not ("" or "bolt" or "cylinder" or "cone" or "radius") || f.Personal && (f.Area != "" || f.ExtraTargets > 0)) return -1;
        // The caster's own seeds can't be spread over an area or other targets.
        if (d.Parts.Any(p => p.Seed is Reflect or Reveal or Transport or Summon or Animate or AnimateDead)
            && (f.Area != "" || f.ExtraTargets > 0)) return -1;
        if ((f.Duration > 0 || f.Permanent) && d.Parts.All(p => Instant(p.Seed))) return -1;
        long dc = 0;
        foreach (var p in d.Parts)
        {
            int part = PartDc(p);
            if (part < 0) return -1;
            dc += part;
        }
        dc += 2 * f.FasterRounds + (f.OneAction ? 20 : 0) + (f.Quickened ? 28 : 0) + 2 * f.Duration + (f.Dismissible ? 2 : 0)
            + 2 * f.Range + 10 * f.ExtraTargets + 4 * f.AreaSize + 2 * f.SaveDc + 2 * f.SpellResistance + 2 * f.DispelCheck + 10 * f.DieUp
            + (f.NoVerbal ? 2 : 0) + (f.NoSomatic ? 2 : 0) + (f.Contingent ? 25 : 0);
        // An area: turning a targeted seed into one costs 10; reshaping an energy seed's own area costs 2.
        if (f.Area != "") dc += d.Parts[0].Seed == Energy ? 2 : 10;
        if (f.Permanent) dc *= 5;
        dc -= f.Backlash + f.BurnXp + 2 * f.SlowerMinutes + 2 * f.Days + (f.Personal ? 2 : 0) + 5 * f.DieDown
            + (f.Material ? 4 : 0) + (f.Helpers?.Sum(ForkEpicRitual.Discount) ?? 0);
        return (int)Math.Clamp(dc, 0, 100_000);
    }

    /// <summary>Seeds whose effect is over at once.</summary>
    public static bool Instant(int seed) =>
        seed is Destroy or Energy or Slay or Heal or Life or Dispel or AnimateDead or Banish or Foresee or Transform or Transport;

    static int Switch(World w, string name, int otherwise) =>
        w.Module.Locals.Ints.GetValueOrDefault(name) is > 0 and var v ? v : otherwise;

    public static long GoldCost(World w, int dc) => (long)dc * Switch(w, "PRC_EPIC_GOLD_MULTIPLIER", ForkEpicSpells.GoldPerDc);
    public static long XpCost(World w, int dc) => GoldCost(w, dc) / Switch(w, "PRC_EPIC_XP_FRACTION", ForkEpicSpells.GoldPerXp);
    public static long Days(World w, int dc) => (GoldCost(w, dc) + ForkEpicSpells.GoldPerDay - 1) / ForkEpicSpells.GoldPerDay;

    public static Design? Get(Creature c, int slot) => Parse(c.Locals.Strings.GetValueOrDefault(Variable + slot));

    public static IEnumerable<(int Slot, Design Design)> All(Creature c)
    {
        for (int slot = 0; slot < MaxDesigns; slot++)
            if (Get(c, slot) is { } d) yield return (slot, d);
    }

    static readonly JsonSerializerOptions Json = new() { PropertyNameCaseInsensitive = true, PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    public static Design? Parse(string? json)
    {
        if (string.IsNullOrEmpty(json) || json.Length > 4000) return null;
        try { return JsonSerializer.Deserialize<Design>(json, Json) is { Parts: not null } d && d.Parts.All(p => p != null) ? d : null; }
        catch (JsonException) { return null; }
    }

    /// <summary>Whether the character could develop the design now.</summary>
    public static Error Check(World w, Creature c, Design? d)
    {
        if (!ForkEpicSpells.Enabled(w)) return Error.Off;
        if (!ForkEpicSpells.Caster(w, c) || c.IsDead) return Error.NotCaster;
        if (!ForkEpicSpells.LearningAllowed(w)) return Error.Disabled;
        if (d == null || string.IsNullOrWhiteSpace(d.Name) || d.Name.Length > 40 || d.Parts == null) return Error.Empty;
        int[] seeds;
        if (!string.IsNullOrEmpty(d.Book))
        {
            if (ForkEpicBookSpells.Get(d.Book) is not { } book) return Error.NoDesign;
            seeds = book.Seeds;
        }
        else
        {
            if (d.Parts.Length == 0) return Error.Empty;
            if (d.Parts.Any(p => Seed(p.Seed) == 0)) return Error.Seed;
            seeds = d.Parts.Select(p => p.Seed).ToArray();
        }
        if (Compromise(d) && !w.Pnp(PnpRule.EpicCompromise)) return Error.StandIn;
        if (!seeds.All(s => ForkEpicSpells.KnowsSeed(w, c, s))) return Error.UnknownSeed;
        if (seeds.Any(s => s is Heal or Life) && CreatureRules.SkillRankBase(c, 7) < KnowledgeForLife) return Error.Knowledge;
        int dc = Dc(d, c.Classes.Sum(k => k.Level));
        if (dc < 0) return Error.Factor;
        if (All(c).Count() >= MaxDesigns) return Error.Full;
        if (c.Gold < GoldCost(w, dc)) return Error.Gold;
        if (c.Experience - XpCost(w, dc) < ItemCrafting.XpFloor(w, c)) return Error.Experience;
        if (w.System<SkillSystem>().InCombat(c)) return Error.InCombat;
        return Error.None;
    }

    /// <summary>Pays, lets the days pass (only where one player plays) and keeps the design; its slot is returned.</summary>
    public static (Error Error, int Slot) Develop(World w, Creature c, Design? d)
    {
        var error = Check(w, c, d);
        if (error != Error.None) return (error, -1);
        int dc = Dc(d!, c.Classes.Sum(k => k.Level));
        int slot = Enumerable.Range(0, MaxDesigns).First(i => Get(c, i) == null);
        long days = Days(w, dc);
        if (!w.Inventory.ChangeGold(c, -(int)GoldCost(w, dc))) return (Error.Gold, -1);
        CreatureRules.SetXP(w, c, c.Experience - (int)XpCost(w, dc));
        if (w.AllObjects.OfType<Creature>().Count(p => p is { IsPC: true, HasPlayer: true }) <= 1) w.Clock.AddHours(24 * (int)days);
        c.Locals.Strings[Variable + slot] = JsonSerializer.Serialize(d, Json);
        return (Error.None, slot);
    }

    public static Error Forget(World w, Creature c, int slot)
    {
        if (!ForkEpicSpells.Enabled(w)) return Error.Off;
        return slot is >= 0 and < MaxDesigns && c.Locals.Strings.Remove(Variable + slot) ? Error.None : Error.NoDesign;
    }
}
