using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Progression;

namespace OpenWinter.Game.Rules;

/// <summary>
/// A system of PRC8's that the fork replaces, chosen by itself (request 285): its code, the name and text the options
/// show, and whether a game starts with the new version.
/// </summary>
public sealed record ForkSystem(string Code, string Name, string Description, bool DefaultNew);

/// <summary>
/// The replaced systems (a fork addition, request 285): under the tabletop rules the host picks, system by system, PRC8's
/// version or the fork's new one; the classic rules always play PRC8's. The choice is the module variable
/// <see cref="Variable"/> (<see cref="New"/> or <see cref="Prc"/>; unset: the system's default), kept as the rules choice
/// is: a module that sets it itself decides, saved games and the campaign's later chapters keep it. It is fixed once a
/// character has entered the game.
///
/// Psionics and incarnum are built in; <c>fork_system.2da</c> (Code, Name, Desc, Default) adds systems and renames or
/// re-defaults those. A class belongs to a system by classes.2da <see cref="ClassColumn"/> (psionics also by
/// fork_psionics and PsiCastProg). A character remembers the version it took such a class under, and in a game with the
/// other version it can't raise that system's classes. <see cref="OnlyColumn"/> on classes.2da, feat.2da and spells.2da
/// shows a row under one version only: <c>PSIONICS</c> the new one, <c>!PSIONICS</c> PRC8's (the classic rules included).
/// </summary>
public static class ForkSystems
{
    public const string Table = "fork_system", Psionics = "PSIONICS", Incarnum = "INCARNUM", Templates = "TEMPLATES", Variants = "VARIANTS", Components = "COMPONENTS", ChoiceSpells = "CHOICESPELLS", Runescars = "RUNESCARS", LaBuyoff = "LABUYOFF", EpicSpells = "EPICSPELLS";
    public const string VariablePrefix = "OW_SYS_", RecordPrefix = "OW_SYSVER_", LockedVariable = "OW_SYS_LOCKED";
    public const string ClassColumn = "ForkSystem", OnlyColumn = "ForkSystemOnly";
    /// <summary>The values of a system's module variable and of a character's record.</summary>
    public const int New = 1, Prc = 2;

    public static readonly IReadOnlyList<ForkSystem> BuiltIn =
    [
        new(Psionics, "New psionics", "Power points, powers and psionic classes by the Expanded Psionics Handbook. Off: PRC8's psionics.", true),
        new(Incarnum, "New incarnum", "Magic of Incarnum in the engine: essentia, soulmelds, chakras and incarnum feats. Some soulmelds and class abilities are not finished yet. Off: PRC8's incarnum.", false),
        new(Templates, "New templates", "Templates (celestial, fiendish, half-dragon, lycanthrope...) by the engine's fork_template: they change what the creature is, and their level adjustment counts. Off: PRC8's templates.", true),
        new(Components, "New spell components", "Spell components by the engine's fork_spellcomp (PHB 3.5): costly materials and XP, focuses, divine focuses, Eschew Materials. Off: PRC8's material components (its own module switch, off unless a module sets it).", true),
        new(Combat.ForkCombatFocus.System, "New combat form feats", "Combat Focus and the combat form feats (Player's Handbook II) in the engine: Will, Combat Stability, Combat Defense, Combat Vigor and Combat Awareness's blindsight. Combat Strike. Off: PRC8's scripts.", false),
        new(ForkCohortTalk.System, "New cohort window", "Talking to a cohort opens the game's own window (identify, tactics, parting) instead of PRC8's conversation. Spells, feats and items are ordered from its radial menu. Off: PRC8's conversation.", true),
        new(Runescars, "New runescars", "The runescarred berserker's runescars in the engine, by Unapproachable East. Off: PRC8's scripts.", true),
        new(ForkMartial.System, "New martial choices", "Tome of Battle's choices that PRC8 asked in conversations, by the engine: Sudden Recovery, Psychic Renewal, the warblade's Weapon Aptitude, the eternal blade's Eternal Training and the jade phoenix mage's Arcane Wrath and turned stances. Off: PRC8's conversations.", true),
        new(ForkCraftTalk.System, "New crafting windows", "PRC8's crafting power opens the game's own windows: the craftsman's window (used on yourself) and the enchanting page (used on an item). Off: PRC8's conversation.", true),
        new(EpicSpells, "New epic spell development", "The handbook's epic spell page in the engine, by the Epic Level Handbook: a spell whose seeds you have is developed for its gold, experience and time, with no roll and no book. Casting is unchanged. Off: PRC8's page.", false),
        new(Variants, "New class variants", "Class variants, alternate class features and substitution levels (Unearthed Arcana, the Complete books, the race books): a variant takes the place of some of a class's features, and variants that replace different features stack. Off: the standard classes only.", true),
        new(ChoiceSpells, "New spell choices", "True Resurrection, Gate, Blood of the Martyr and Limited Wish ask in the engine's own windows and work by the 3.5 books (Gate costs 1000 XP). Off: PRC8's conversations.", true),
        new(LaBuyoff, "New level adjustment buy-off", "Buying off level adjustment by Unearthed Arcana, in the engine: class levels equal to three times the adjustment (racial Hit Dice don't count) lower it by one; no experience is paid. Off: PRC8's page.", true),
    ];

    /// <summary>The module variable of a system's choice (incarnum keeps the one it had before there were others).</summary>
    public static string Variable(string code) => code == Incarnum ? ForkIncarnum.Switch : VariablePrefix + code;

    /// <summary>Every system there is: the built-in ones and fork_system.2da's.</summary>
    public static List<ForkSystem> All(World w)
    {
        var list = BuiltIn.ToList();   // the options screen, which has no module, offers these
        var t = w.Resources.TwoDA(Table);
        for (int row = 0; row < t.RowCount; row++)
        {
            string code = t.Get(row, "Code").Trim().ToUpperInvariant();
            if (code.Length == 0) continue;
            int at = list.FindIndex(s => s.Code == code);
            var was = at >= 0 ? list[at] : new ForkSystem(code, code, "", false);
            var now = new ForkSystem(code, Text(w, t.Get(row, "Name"), was.Name), Text(w, t.Get(row, "Desc"), was.Description),
                t.GetInt(row, "Default", was.DefaultNew ? 1 : 0) != 0);
            if (at >= 0) list[at] = now; else list.Add(now);
        }
        return list;

        static string Text(World w, string cell, string otherwise) =>
            cell.Length == 0 ? otherwise
            : int.TryParse(cell, out int strref) ? ProgressionRules.StripColors(w.Resources.TlkString(unchecked((uint)strref))) : cell.Replace('_', ' ');
    }

    public static ForkSystem? Find(World w, string code) => All(w).FirstOrDefault(s => s.Code.Equals(code, StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// Whether the new version of a system is played: only under the tabletop rules, by the game's choice. While a
    /// character's levels are being checked again, its own record stands in for the choice.
    /// </summary>
    public static bool On(World w, string code)
    {
        if (!ForkClassRules.Pnp(w)) return false;
        if (w.SystemReplay != null && w.SystemReplay.TryGetValue(code, out bool recorded)) return recorded;
        return w.SystemWanted(code);
    }

    /// <summary>
    /// Request 535: fork_system.2da's optional column <c>PrcScripts</c> (script names separated by ';') lists PRC8 scripts
    /// that the system's new version does by itself; while that version is played the engine doesn't run them (ExecuteScript,
    /// feat and spell scripts alike: any run by name). Case ignored. Under the classic rules, or with PRC8's version, they run.
    /// </summary>
    public static bool ReplacesScript(World w, string script)
    {
        var t = w.Resources.TwoDA(Table);
        if (t.RowCount == 0 || t.ColumnIndex(PrcScriptsColumn) < 0) return false;
        var map = Replaced.GetValue(t, BuildReplaced);
        return map.TryGetValue(script, out var codes) && codes.Any(code => On(w, code));
    }

    public const string PrcScriptsColumn = "PrcScripts";
    static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Aurora.Formats.TwoDA, Dictionary<string, List<string>>> Replaced = new();

    static Dictionary<string, List<string>> BuildReplaced(Aurora.Formats.TwoDA t)
    {
        var map = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
        for (int row = 0; row < t.RowCount; row++)
        {
            string code = t.Get(row, "Code").Trim().ToUpperInvariant();
            if (code.Length == 0) continue;
            foreach (string name in t.Get(row, PrcScriptsColumn).Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                if (name == "****") continue;
                if (!map.TryGetValue(name, out var codes)) map[name] = codes = new();
                codes.Add(code);
            }
        }
        return map;
    }

    /// <summary>The system a class belongs to, or null.</summary>
    public static string? OfClass(World w, int cls)
    {
        if (cls < 0) return null;
        var classes = w.Resources.TwoDA("classes");
        if (classes.Get(cls, ClassColumn).Trim() is { Length: > 0 } code) return code.ToUpperInvariant();
        if (cls == ForkRunescars.Class && classes.Get(cls, "Label") == "Runescarred_Berserker") return Runescars;
        if (classes.Get(cls, "PsiCastProg").Contains('1')) return Psionics;
        var books = w.Resources.TwoDA("fork_psionics");
        for (int row = 0; row < books.RowCount; row++)
            if (books.GetInt(row, "Class", -1) == cls) return Psionics;
        return null;
    }

    /// <summary>False for a class of a system whose new version isn't played: its tabletop-only columns are PRC8's then.</summary>
    public static bool ClassOn(World w, int cls) => OfClass(w, cls) is not { } code || On(w, code);

    /// <summary>Whether a ForkSystemOnly cell lets the row be offered: "" always, "CODE" new version only, "!CODE" PRC8's only.</summary>
    public static bool Allows(World w, string cell)
    {
        cell = cell.Trim().ToUpperInvariant();
        if (cell.Length == 0) return true;
        return cell[0] == '!' ? !On(w, cell[1..]) : On(w, cell);
    }

    /// <summary>Whether a row of classes, feat or spells .2da is offered under the versions played.</summary>
    public static bool Offers(World w, string table, int row)
    {
        var t = w.Resources.TwoDA(table);
        int column = t.ColumnIndex(OnlyColumn);
        return column < 0 || Allows(w, t.Get(row, column));
    }

    /// <summary>The version of a system the creature recorded: true new, false PRC8's, null none yet.</summary>
    public static bool? Record(Creature c, string code) => c.Locals.Ints.GetValueOrDefault(RecordPrefix + code) switch
    {
        New => true,
        Prc => false,
        _ => null,
    };

    /// <summary>Every version the creature recorded.</summary>
    public static Dictionary<string, bool> Records(Creature c)
    {
        var records = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
        foreach (var (name, value) in c.Locals.Ints)
            if (name.StartsWith(RecordPrefix, StringComparison.Ordinal) && value is New or Prc)
                records[name[RecordPrefix.Length..]] = value == New;
        return records;
    }

    static bool HasLevels(World w, Creature c, string code) => c.Classes.Any(k => k.Level > 0 && OfClass(w, k.Class) == code);

    /// <summary>Why the creature can't take a level of the class because of its system's version, or null.</summary>
    public static string? Refusal(World w, Creature c, int cls)
    {
        if (w.SystemReplay != null || OfClass(w, cls) is not { } code || Record(c, code) is not { } had || !HasLevels(w, c, code)) return null;
        if (had == On(w, code)) return null;
        string name = Find(w, code)?.Name ?? code;
        return had ? $"the character's levels are in the new version of {name}; this game plays PRC8's."
            : $"the character's levels are in PRC8's version of {name}; this game plays the new one.";
    }

    /// <summary>Called as a level of the class is about to be added: remembers the version with the system's first one.</summary>
    public static void Remember(World w, Creature c, int cls)
    {
        if (OfClass(w, cls) is not { } code || Record(c, code) != null && HasLevels(w, c, code)) return;
        string name = RecordPrefix + code;
        c.Locals.Ints[name] = On(w, code) ? New : Prc;
        c.Locals.Touch(name);
    }
}
