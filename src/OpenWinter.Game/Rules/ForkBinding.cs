using System.Globalization;
using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Scripting;

namespace OpenWinter.Game.Rules;

/// <summary>
/// The engine's pact magic (A14, a fork addition): Tome of Magic's binder (ToM p.8–13) and its vestiges, in place of PRC8's
/// bnd_* scripts and conversations. The system is chosen by itself (<see cref="ForkSystems"/> code <see cref="System"/>,
/// fork_system.2da row, tabletop rules only, PRC8's version by default); while PRC8's is played nothing here does anything.
/// <para>
/// A binder draws a vestige's seal, calls it and makes a binding check (d20 + effective binder level + Charisma modifier,
/// −10 for a rushed binding) against its DC. Either way the vestige's powers are the binder's for 24 hours; a failed check
/// is a poor pact: the vestige's influence holds and its sign can't be hidden. The effective binder level (EBL) decides the
/// highest vestige level (table 1-1) and how many vestiges at once; binder class levels give pact augmentation (2nd, 5th,
/// 10th, 16th, 20th) and the vestige's protection (6th, 9th, 13th, 19th). The DC of a vestige's supernatural abilities is
/// 10 + EBL/2 + Charisma modifier (ToM p.10).
/// </para>
/// Tables (all in the module's haks): <see cref="VestigeTable"/> (Label Name Level DC Spell Req ReqKind),
/// <see cref="AbilityTable"/> (the powers: Vestige Label Name Kind Items Shape Dice Damage Save OnSave Feet Action Cooldown Status Rounds Spell MinLevel),
/// <see cref="AugmentTable"/> (Label Name Item Type Amount), <see cref="SourceTable"/> (what adds to the binder level and the
/// binding feats: Kind Ref Mech Arg). The state is the creature's own locals (<c>OW_BND_*</c>), so a saved game keeps it.
/// </summary>
public static partial class ForkBinding
{
    public const string System = "BINDING";
    public const string VestigeTable = "fork_vestige", AbilityTable = "fork_vestige_ab", AugmentTable = "fork_pact_aug", SourceTable = "fork_binder";
    /// <summary>classes.2da rows of PRC8's binder (and witchborn binder); used when fork_binder has no CLASS rows.</summary>
    public const int BinderClass = 43, WitchbornBinderClass = 198;
    /// <summary>The most vestiges a creature can hold at once (the book's top is 4; feats and classes may add).</summary>
    public const int MaxSlots = 8;

    // Creature locals.
    public const string LocalCount = "OW_BND_N", LocalVestige = "OW_BND_V", LocalGood = "OW_BND_Q", LocalUntil = "OW_BND_T";
    public const string LocalAugments = "OW_BND_AUG", LocalSignHidden = "OW_BND_SIGN", LocalPending = "OW_BND_PEND", LocalExpelled = "OW_BND_EXPEL", LocalAugmentOpen = "OW_BND_AUGOK", LocalRapid = "OW_BND_RAPID", LocalExpelPenalty = "OW_BND_EXPELPEN";
    /// <summary>ForkBonuses source prefix and effect tag of what the pacts give.</summary>
    public const string SourcePrefix = "OW_BND/", EffectTag = "OW_BND_EFFECT", LocalEffects = "OW_BND_EFFECTS";
    /// <summary>Module ints: seconds a normal binding takes (default 126 = 1 min drawing + 1 round calling + 1 min pact) and a rushed one (66).</summary>
    public const string SecondsLocal = "OW_BIND_SECONDS", RushedSecondsLocal = "OW_BIND_RUSH_SECONDS";
    public const int DefaultSeconds = 126, DefaultRushedSeconds = 66, RushPenalty = 10;

    public static bool On(World w) => ForkSystems.On(w, System);

    // ───────────── tables ─────────────

    /// <summary>One row of fork_vestige.</summary>
    public sealed record Vestige(int Row, string Label, string Name, int Level, int Dc, int Spell, string Req, string ReqKind);

    public static Vestige? VestigeOf(World w, int row)
    {
        var t = w.Resources.TwoDA(VestigeTable);
        if (row < 0 || row >= t.RowCount) return null;
        string label = Cell(t, row, "Label");
        if (label.Length == 0) return null;
        return new Vestige(row, label, Cell(t, row, "Name") is { Length: > 0 } n ? n : label, t.GetInt(row, "Level", 0), t.GetInt(row, "DC", 0),
            t.GetInt(row, "Spell", -1), Cell(t, row, "Req"), Cell(t, row, "ReqKind"));
    }

    public static Vestige? VestigeByLabel(World w, string label)
    {
        var t = w.Resources.TwoDA(VestigeTable);
        for (int r = 0; r < t.RowCount; r++)
            if (string.Equals(Cell(t, r, "Label"), label, StringComparison.OrdinalIgnoreCase)) return VestigeOf(w, r);
        return null;
    }

    public static IEnumerable<Vestige> AllVestiges(World w)
    {
        var t = w.Resources.TwoDA(VestigeTable);
        for (int r = 0; r < t.RowCount; r++)
            if (VestigeOf(w, r) is { Level: > 0 } v) yield return v;
    }

    internal static string Cell(Aurora.Formats.TwoDA t, int row, string column) =>
        t.Get(row, column).Trim() is { Length: > 0 } s and not "****" ? s : "";

    // ───────────── levels ─────────────

    /// <summary>What fork_binder says adds to binding: CLASS rows (Ref classes.2da row, Mech FULL, HALF or a list of class levels "1,3,5") and FEAT rows (Ref feat row, Mech below).</summary>
    readonly record struct Source(string Kind, int Ref, string Mech, string Arg);

    static IEnumerable<Source> Sources(World w)
    {
        var t = w.Resources.TwoDA(SourceTable);
        for (int r = 0; r < t.RowCount; r++)
        {
            string kind = Cell(t, r, "Kind").ToUpperInvariant();
            if (kind.Length == 0) continue;
            yield return new Source(kind, t.GetInt(r, "Ref", -1), Cell(t, r, "Mech").ToUpperInvariant(), Cell(t, r, "Arg"));
        }
    }

    static IEnumerable<Source> FeatSources(World w, Creature c, string mech) =>
        Sources(w).Where(s => s.Kind == "FEAT" && s.Mech == mech && s.Ref >= 0 && CreatureRules.HasFeat(w, c, s.Ref, ignoreUses: true));

    /// <summary>Binder class levels: the classes whose levels are the binder's own (fork_binder CLASS rows with Mech BASE; else 43 and 198).</summary>
    public static int BinderClassLevel(World w, Creature c)
    {
        var bases = Sources(w).Where(s => s.Kind == "CLASS" && s.Mech == "BASE").Select(s => s.Ref).ToList();
        if (bases.Count == 0) bases = [BinderClass, WitchbornBinderClass];
        return bases.Distinct().Sum(k => CreatureRules.ClassLevel(c, k));
    }

    /// <summary>
    /// Effective binder level (ToM p.10): binder levels plus what prestige classes add (FULL every level, HALF every other,
    /// or the class levels listed), plus feats (Mech EBL: Arg levels more, not above the hit dice; Practiced Binder and Improved Binding).
    /// A creature with no binder level but a BIND feat (Bind Vestige ToM p.13: Arg = the level it binds at, 1; Improved Bind Vestige 5) binds at the best of those.
    /// </summary>
    public static int BinderLevel(World w, Creature c)
    {
        int level = BinderClassLevel(w, c);
        foreach (var s in Sources(w).Where(s => s.Kind == "CLASS" && s.Mech != "BASE" && s.Ref >= 0))
        {
            int have = CreatureRules.ClassLevel(c, s.Ref);
            if (have <= 0) continue;
            level += s.Mech switch
            {
                "FULL" => have,
                "HALF" => have / 2,
                _ => s.Mech.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Count(x => int.TryParse(x, out int at) && at <= have),
            };
        }
        int hd = Math.Max(1, c.TotalLevel);
        if (level == 0)
            foreach (var s in FeatSources(w, c, "BIND"))
                level = Math.Max(level, Formula(s.Arg, w, c, 1));
        if (level <= 0) return 0;
        foreach (var s in FeatSources(w, c, "EBL"))
            level = Math.Max(level, Math.Min(hd, level + Math.Max(0, Formula(s.Arg, w, c, 0))));
        return level;
    }

    /// <summary>Whether the creature binds only through a feat (Bind Vestige): one vestige, one power (Practiced Binder: two), no class features.</summary>
    public static bool FeatBinder(World w, Creature c) => BinderClassLevel(w, c) == 0 && Sources(w).All(s => s.Kind != "CLASS" || s.Mech == "BASE" || CreatureRules.ClassLevel(c, s.Ref) == 0)
        && FeatSources(w, c, "BIND").Any();

    /// <summary>How many of a vestige's powers a feat binder gets (ToM table 1-9): 1, Practiced Binder (Mech FEATABIL) 2. 0 = all (a binder).</summary>
    public static int FeatPowers(World w, Creature c) => !FeatBinder(w, c) ? 0 : FeatSources(w, c, "FEATABIL").Any() ? 2 : 1;

    /// <summary>The EBL a vestige's powers work at: Favored Vestige (Mech FAVORED, Arg its Label) +1 for that vestige (ToM p.14).</summary>
    public static int PowerLevel(World w, Creature c, string vestigeLabel) =>
        BinderLevel(w, c) + (FeatSources(w, c, "FAVORED").Any(s => string.Equals(s.Arg, vestigeLabel, StringComparison.OrdinalIgnoreCase)) ? 1 : 0);

    /// <summary>Whether the creature makes pacts at all.</summary>
    public static bool IsBinder(World w, Creature c) => BinderLevel(w, c) > 0;

    /// <summary>The highest vestige level at an effective binder level (table 1-1).</summary>
    public static int MaxVestigeLevel(int ebl) => ebl <= 0 ? 0 : LevelTable[Math.Min(ebl, 20) - 1];
    static readonly int[] LevelTable = [1, 1, 2, 2, 3, 3, 4, 4, 4, 5, 5, 6, 6, 6, 7, 7, 8, 8, 8, 8];

    /// <summary>Vestiges bound at once (table 1-1): 1, 2 at 8th, 3 at 14th, 4 at 20th; feats and classes (Mech COUNT) add.</summary>
    public static int MaxVestiges(int ebl) => ebl <= 0 ? 0 : ebl >= 20 ? 4 : ebl >= 14 ? 3 : ebl >= 8 ? 2 : 1;

    public static int MaxVestiges(World w, Creature c)
    {
        int ebl = BinderLevel(w, c);
        if (ebl <= 0) return 0;
        if (FeatBinder(w, c)) return 1;
        return Math.Min(MaxSlots, MaxVestiges(ebl) + FeatSources(w, c, "COUNT").Sum(s => Math.Max(0, Formula(s.Arg, w, c, 1))));
    }

    /// <summary>The highest vestige the creature may call: Improved Binding (Mech LEVELEBL, Arg 2) counts the EBL that much higher for this only (ToM p.14).</summary>
    public static int MaxVestigeLevel(World w, Creature c)
    {
        int ebl = BinderLevel(w, c);
        if (ebl <= 0) return 0;
        int more = FeatSources(w, c, "LEVELEBL").Select(s => Math.Max(0, Formula(s.Arg, w, c, 2))).DefaultIfEmpty(0).Max();
        return Math.Min(9, MaxVestigeLevel(ebl + more) + FeatSources(w, c, "MAXLEVEL").Sum(s => Math.Max(0, Formula(s.Arg, w, c, 1))));
    }

    /// <summary>Pact augmentation picks at a binder class level (ToM p.10): 1 at 2nd, 2 at 5th, 3 at 10th, 4 at 16th, 5 at 20th.</summary>
    public static int Augmentations(int binderLevel) => binderLevel switch { >= 20 => 5, >= 16 => 4, >= 10 => 3, >= 5 => 2, >= 2 => 1, _ => 0 };

    /// <summary>The vestige's protection a binder class level gives while bound (ToM p.10).</summary>
    [Flags] public enum Protection { None = 0, Fear = 1, SlipperyMind = 2, LevelDrain = 4, Mind = 8 }

    public static Protection ProtectionAt(int binderLevel) =>
        (binderLevel >= 6 ? Protection.Fear : 0) | (binderLevel >= 9 ? Protection.SlipperyMind : 0)
        | (binderLevel >= 13 ? Protection.LevelDrain : 0) | (binderLevel >= 19 ? Protection.Mind : 0);

    /// <summary>Supernatural ability DC (ToM p.10): 10 + EBL/2 + Charisma modifier (Favored Vestige's EBL); Favored Vestige Focus (Mech FOCUS, Arg the vestige's Label) +1.</summary>
    public static int AbilityDc(World w, Creature c, string vestigeLabel = "")
    {
        int dc = 10 + (vestigeLabel.Length > 0 ? PowerLevel(w, c, vestigeLabel) : BinderLevel(w, c)) / 2 + CreatureRules.AbilityModifier(w, c, NwRules.AbilityCha);
        if (vestigeLabel.Length > 0)
            dc += FeatSources(w, c, "FOCUS").Count(s => string.Equals(s.Arg, vestigeLabel, StringComparison.OrdinalIgnoreCase)) > 0 ? 1 : 0;
        return dc;
    }

    /// <summary>The binding check's bonus: EBL + Charisma modifier + feats (Mech CHECK, Skilled Pact Making +4).</summary>
    public static int CheckBonus(World w, Creature c)
    {
        int bonus = BinderLevel(w, c) + CreatureRules.AbilityModifier(w, c, NwRules.AbilityCha);
        bonus += FeatSources(w, c, "CHECK").Sum(s => Formula(s.Arg, w, c, 4));
        return bonus;
    }

    // ───────────── formulas ─────────────

    /// <summary>
    /// A number of the tables: an integer, or a sum and product of integers and EBL, CHA, CON, WIS, INT, STR, DEX, HD, CLS
    /// (binder class levels), max(a,b), min(a,b), e.g. "EBL/2", "EBL/5+1", "5*EBL", "CHA", "3+max(0,(EBL-5)/3)"; " max:N" at the end caps it.
    /// Integer division; empty or unreadable is the fallback.
    /// </summary>
    public static int Formula(string text, World w, Creature c, int fallback)
    {
        int cap = int.MaxValue;
        if (text.IndexOf(" max:", StringComparison.OrdinalIgnoreCase) is > 0 and var m)
        {
            if (int.TryParse(text[(m + 5)..].Trim(), out int x)) cap = x;
            text = text[..m];
        }
        text = text.Replace(" ", "");
        if (text.Length == 0 || text == "****") return fallback;
        try
        {
            int pos = 0;
            int v = Sum(text, ref pos, w, c);
            return pos == text.Length ? Math.Min(cap, v) : fallback;
        }
        catch (FormatException) { return fallback; }

        static int Sum(string s, ref int i, World w, Creature c)
        {
            int v = Product(s, ref i, w, c);
            while (i < s.Length && s[i] is '+' or '-')
            {
                char op = s[i++];
                int r = Product(s, ref i, w, c);
                v = op == '+' ? v + r : v - r;
            }
            return v;
        }
        static int Product(string s, ref int i, World w, Creature c)
        {
            int v = Atom(s, ref i, w, c);
            while (i < s.Length && s[i] is '*' or '/')
            {
                char op = s[i++];
                int r = Atom(s, ref i, w, c);
                v = op == '*' ? v * r : r == 0 ? 0 : v / r;
            }
            return v;
        }
        static int Atom(string s, ref int i, World w, Creature c)
        {
            if (i < s.Length && s[i] == '(')
            {
                i++;
                int v = Sum(s, ref i, w, c);
                if (i >= s.Length || s[i] != ')') throw new FormatException();
                i++;
                return v;
            }
            int start = i;
            while (i < s.Length && char.IsAsciiLetterOrDigit(s[i])) i++;
            string tok = s[start..i].ToUpperInvariant();
            if (tok.Length == 0) throw new FormatException();
            if (tok is "MAX" or "MIN" && i < s.Length && s[i] == '(')
            {
                i++;
                int a = Sum(s, ref i, w, c);
                if (i >= s.Length || s[i] != ',') throw new FormatException();
                i++;
                int b = Sum(s, ref i, w, c);
                if (i >= s.Length || s[i] != ')') throw new FormatException();
                i++;
                return tok == "MAX" ? Math.Max(a, b) : Math.Min(a, b);
            }
            if (int.TryParse(tok, NumberStyles.None, CultureInfo.InvariantCulture, out int n)) return n;
            return tok switch
            {
                "EBL" => BinderLevel(w, c),
                "CLS" => BinderClassLevel(w, c),
                "HD" => Math.Max(1, c.TotalLevel),
                "STR" => CreatureRules.AbilityModifier(w, c, NwRules.AbilityStr),
                "DEX" => CreatureRules.AbilityModifier(w, c, NwRules.AbilityDex),
                "CON" => CreatureRules.AbilityModifier(w, c, NwRules.AbilityCon),
                "INT" => CreatureRules.AbilityModifier(w, c, NwRules.AbilityInt),
                "WIS" => CreatureRules.AbilityModifier(w, c, NwRules.AbilityWis),
                "CHA" => CreatureRules.AbilityModifier(w, c, NwRules.AbilityCha),
                _ => throw new FormatException(),
            };
        }
    }

    // ───────────── the pacts ─────────────

    /// <summary>A vestige the creature is bound to: its fork_vestige row, whether the pact is good, and when it ends (clock ms).</summary>
    public readonly record struct Pact(int Vestige, bool Good, long Until);

    public static List<Pact> Pacts(Creature c)
    {
        var list = new List<Pact>();
        int n = Math.Clamp(c.Locals.Ints.GetValueOrDefault(LocalCount), 0, MaxSlots);
        for (int i = 0; i < n; i++)
            list.Add(new Pact(c.Locals.Ints.GetValueOrDefault(LocalVestige + i, -1), c.Locals.Ints.GetValueOrDefault(LocalGood + i) != 0,
                long.TryParse(c.Locals.Strings.GetValueOrDefault(LocalUntil + i), NumberStyles.Integer, CultureInfo.InvariantCulture, out long u) ? u : 0));
        return list;
    }

    static void Store(Creature c, List<Pact> pacts)
    {
        int old = c.Locals.Ints.GetValueOrDefault(LocalCount);
        for (int i = 0; i < Math.Max(old, pacts.Count); i++)
        {
            if (i < pacts.Count)
            {
                c.Locals.Ints[LocalVestige + i] = pacts[i].Vestige;
                c.Locals.Ints[LocalGood + i] = pacts[i].Good ? 1 : 0;
                c.Locals.Strings[LocalUntil + i] = pacts[i].Until.ToString(CultureInfo.InvariantCulture);
            }
            else
            {
                c.Locals.Ints.Remove(LocalVestige + i); c.Locals.Ints.Remove(LocalGood + i); c.Locals.Strings.Remove(LocalUntil + i);
            }
        }
        if (pacts.Count == 0) c.Locals.Ints.Remove(LocalCount); else c.Locals.Ints[LocalCount] = pacts.Count;
    }

    public static bool IsBound(Creature c, int vestige) => Pacts(c).Any(p => p.Vestige == vestige);

    /// <summary>A pact lasts 24 hours of game time (ToM p.10).</summary>
    public static long PactLength(World w) => 24L * w.Clock.HourMs;

    public enum BindError
    {
        None, Off, NotBinder, NoSuchVestige, TooHigh, AlreadyBound, Full, Busy, Silenced, Requirement, Augments,
        NotBound, NoExpel, ExpelUsed, NoPending, Moved,
    }

    /// <summary>A binding under way: the vestige, rushed or not, when it is done (game time) and where the binder stood.</summary>
    public readonly record struct Pending(int Vestige, bool Rushed, double Done, float X, float Y, string Augments);

    public static Pending? PendingOf(Creature c)
    {
        var parts = (c.Locals.Strings.GetValueOrDefault(LocalPending) ?? "").Split('|');
        if (parts.Length < 5 || !int.TryParse(parts[0], out int v)) return null;
        return new Pending(v, parts[1] == "1", double.Parse(parts[2], CultureInfo.InvariantCulture),
            float.Parse(parts[3], CultureInfo.InvariantCulture), float.Parse(parts[4], CultureInfo.InvariantCulture), parts.Length > 5 ? parts[5] : "");
    }

    /// <summary>Why the creature may not call this vestige now (None: it may).</summary>
    public static BindError MayBind(World w, Creature c, int vestige)
    {
        if (!On(w)) return BindError.Off;
        int ebl = BinderLevel(w, c);
        if (ebl <= 0) return BindError.NotBinder;
        if (VestigeOf(w, vestige) is not { Level: > 0 } v) return BindError.NoSuchVestige;
        if (v.Level > MaxVestigeLevel(w, c)) return BindError.TooHigh;
        if (IsBound(c, vestige)) return BindError.AlreadyBound;
        if (Pacts(c).Count >= MaxVestiges(w, c)) return BindError.Full;
        if (PendingOf(c) != null) return BindError.Busy;
        if (EffectQueries.Has(c, EffectConstants.Of(w)["EFFECT_TYPE_SILENCE"])) return BindError.Silenced;
        if (!FeatSources(w, c, "IGNOREREQ").Any() && !Requirements(w, c, v)) return BindError.Requirement;
        return BindError.None;
    }

    /// <summary>
    /// The checkable part of a vestige's requirement (ReqKind, ';' = all of them, '|' = one of them): DARK, LIGHT, OUTDOORS,
    /// UNDERGROUND, NIGHT, DAY, NOTBOUND:&lt;Label&gt; (no pact with that vestige). Anything else (RP, ITEM:…, WATER)
    /// is the player's to keep and isn't checked; the window shows the book's words (Req).
    /// </summary>
    public static bool Requirements(World w, Creature c, Vestige v)
    {
        foreach (string all in v.ReqKind.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            if (!all.Split('|', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Any(one => Holds(w, c, one))) return false;
        return true;

        static bool Holds(World w, Creature c, string kind)
        {
            bool day = w.Clock.Hour >= w.Clock.DawnHour && w.Clock.Hour < w.Clock.DuskHour;
            bool outside = c.Area is { } a && ForkRandomWeather.Outdoors(a);
            bool underground = c.Area is { IsUnderground: true };
            string up = kind.ToUpperInvariant();
            if (up.StartsWith("NOTBOUND:", StringComparison.Ordinal))
                return VestigeByLabel(w, kind[9..]) is not { } other || !IsBound(c, other.Row);
            return up switch
            {
                "NIGHT" => !day,
                "DAY" => day,
                "OUTDOORS" => outside,
                "UNDERGROUND" => underground,
                "DARK" => !(outside && day),
                "LIGHT" => outside && day,
                _ => true,
            };
        }
    }

    /// <summary>
    /// Starts calling a vestige (ToM p.10): the seal, the call and the pact take <see cref="SecondsLocal"/> (a rushed pact
    /// <see cref="RushedSecondsLocal"/>, with −10 on the check); the binder must stay where it is. <paramref name="augments"/> are the
    /// pact augmentation picks (fork_pact_aug Labels, ';' between; a pick may repeat), kept for all its pacts.
    /// </summary>
    public static BindError Begin(World w, Creature c, int vestige, bool rushed, string augments = "")
    {
        var why = MayBind(w, c, vestige);
        if (why != BindError.None) return why;
        if (augments.Length > 0 && !AugmentsFit(w, c, augments)) return BindError.Augments;
        // Rapid Pact Making (ToM p.14): once a day the fast binding without the penalty.
        bool rapid = false;
        if (rushed && FeatSources(w, c, "RAPID").Any() && c.Locals.Ints.GetValueOrDefault(LocalRapid) == 0)
        {
            c.Locals.Ints[LocalRapid] = 1;
            rapid = true;
        }
        int seconds = rushed ? Seconds(w, RushedSecondsLocal, DefaultRushedSeconds) : Seconds(w, SecondsLocal, DefaultSeconds);
        c.Locals.Strings[LocalPending] = string.Join('|', vestige, rushed && !rapid ? 1 : 0, (w.GameTime + seconds).ToString(CultureInfo.InvariantCulture),
            c.Position.X.ToString(CultureInfo.InvariantCulture), c.Position.Y.ToString(CultureInfo.InvariantCulture), augments);
        w.System<ForkBindingTick>().Watch(c);
        w.Output?.SendMessage(c, $"你开始绘制{VestigeOf(w, vestige)!.Name}的徽记（约 {seconds} 秒，期间不要移动）。");
        w.MarkChanged(c);
        return BindError.None;
    }

    static int Seconds(World w, string local, int fallback) =>
        w.Module.Locals.Ints.GetValueOrDefault(local) is > 0 and var s ? s : fallback;

    /// <summary>Stops a binding under way.</summary>
    public static bool Cancel(World w, Creature c)
    {
        if (!c.Locals.Strings.Remove(LocalPending)) return false;
        w.MarkChanged(c);
        return true;
    }

    /// <summary>The binding is done: the check is rolled and the pact made (or the call spoiled when the binder moved). Returns the error, None when bound.</summary>
    public static BindError Finish(World w, Creature c, int? roll = null)
    {
        if (PendingOf(c) is not { } p) return BindError.NoPending;
        c.Locals.Strings.Remove(LocalPending);
        if (Math.Abs(c.Position.X - p.X) > 1.5f || Math.Abs(c.Position.Y - p.Y) > 1.5f)
        {
            w.Output?.SendMessage(c, "你离开了徽记，召唤失败。");
            return BindError.Moved;
        }
        var why = MayBind(w, c, p.Vestige);
        if (why != BindError.None) return why;
        var v = VestigeOf(w, p.Vestige)!;
        int d20 = roll ?? w.System<Combat.CombatSystem>().Dice.Roll(1, 20);
        // Expel Vestige leaves −10 on the next binding, whatever came of the expelling (ToM p.14).
        bool afterExpel = c.Locals.Ints.Remove(LocalExpelPenalty);
        int total = d20 + CheckBonus(w, c) - (p.Rushed ? RushPenalty : 0) - (afterExpel ? RushPenalty : 0);
        bool good = total >= v.Dc;
        var pacts = Pacts(c);
        pacts.Add(new Pact(p.Vestige, good, w.Clock.TotalMs + PactLength(w)));
        Store(c, pacts);
        if (p.Augments.Length > 0) c.Locals.Strings[LocalAugments] = p.Augments;
        else c.Locals.Ints[LocalAugmentOpen] = 1;   // no picks sent with the binding: they may be made once now
        w.Output?.SendMessage(c, $"立契检定：{d20}+{total - d20}={total}（DC {v.Dc}）——{(good ? "有益契约" : "有害契约：契灵的影响生效，表征无法隐藏")}。{v.Name}的力量归你所有，持续 24 小时。");
        Apply(w, c);
        w.MarkChanged(c);
        return BindError.None;
    }

    /// <summary>
    /// Expel Vestige (ToM p.14, a feat: Mech EXPEL, Arg uses a day, 1 by default): once a day a binding check against the vestige's DC
    /// ends its pact early (the seal and call are taken as done here; the book has the whole calling again). Win or lose, the next
    /// binding check is at −10. Uses come back with rest. Returns None when the vestige went, Requirement when the check failed.
    /// </summary>
    public static BindError Expel(World w, Creature c, int vestige, int? roll = null)
    {
        if (!On(w)) return BindError.Off;
        var pacts = Pacts(c);
        int at = pacts.FindIndex(p => p.Vestige == vestige);
        if (at < 0) return BindError.NotBound;
        int uses = FeatSources(w, c, "EXPEL").Sum(s => Math.Max(0, Formula(s.Arg, w, c, 1)));
        if (uses <= 0) return BindError.NoExpel;
        if (c.Locals.Ints.GetValueOrDefault(LocalExpelled) >= uses) return BindError.ExpelUsed;
        c.Locals.Ints[LocalExpelled] = c.Locals.Ints.GetValueOrDefault(LocalExpelled) + 1;
        c.Locals.Ints[LocalExpelPenalty] = 1;
        var v = VestigeOf(w, vestige);
        int d20 = roll ?? w.System<Combat.CombatSystem>().Dice.Roll(1, 20), total = d20 + CheckBonus(w, c);
        if (v != null && total < v.Dc)
        {
            w.Output?.SendMessage(c, $"驱逐{v.Name}：立契检定 {d20}+{total - d20}={total}（DC {v.Dc}）失败，契灵不肯离去。下次立契检定 -10。");
            w.MarkChanged(c);
            return BindError.Requirement;
        }
        pacts.RemoveAt(at);
        Store(c, pacts);
        w.Output?.SendMessage(c, $"你驱逐了{v?.Name}（立契检定 {total}）。下次立契检定 -10。");
        Apply(w, c);
        w.MarkChanged(c);
        return BindError.None;
    }

    public static int ExpelsLeft(World w, Creature c) =>
        Math.Max(0, FeatSources(w, c, "EXPEL").Sum(s => Math.Max(0, Formula(s.Arg, w, c, 1))) - c.Locals.Ints.GetValueOrDefault(LocalExpelled));

    /// <summary>Suppress Sign (ToM p.10, binder 2nd, a swift action): hides the signs of the good pacts. Poor pacts' signs always show.</summary>
    public static bool SetSignHidden(World w, Creature c, bool hidden)
    {
        if (!On(w) || BinderClassLevel(w, c) < 2) return false;
        if (hidden) c.Locals.Ints[LocalSignHidden] = 1; else c.Locals.Ints.Remove(LocalSignHidden);
        Apply(w, c);
        w.MarkChanged(c);
        return true;
    }

    /// <summary>Whether a pact's sign shows: always for a poor pact, else unless hidden.</summary>
    public static bool SignShows(World w, Creature c, Pact p) => !p.Good || BinderClassLevel(w, c) < 2 || c.Locals.Ints.GetValueOrDefault(LocalSignHidden) == 0;

    /// <summary>A rest has finished: Expel Vestige's uses come back (pacts last their 24 hours regardless).</summary>
    public static void Rested(World w, Creature c)
    {
        if (c.Locals.Ints.Remove(LocalExpelled) | c.Locals.Ints.Remove(LocalRapid)) w.MarkChanged(c);
        ActsRested(c);
    }

    /// <summary>Ends the pacts whose 24 hours are over and finishes a binding that is due. Called by <see cref="ForkBindingTick"/>.</summary>
    public static void Tick(World w, Creature c)
    {
        if (PendingOf(c) is { } p && w.GameTime >= p.Done) Finish(w, c);
        var pacts = Pacts(c);
        if (pacts.Count == 0) return;
        long now = w.Clock.TotalMs;
        var left = pacts.Where(x => x.Until > now).ToList();
        if (left.Count == pacts.Count) return;
        foreach (var gone in pacts.Except(left)) w.Output?.SendMessage(c, $"与{VestigeOf(w, gone.Vestige)?.Name}的契约已满 24 小时，契灵离去。");
        Store(c, left);
        Apply(w, c);
        w.MarkChanged(c);
    }

    // ───────────── pact augmentation ─────────────

    /// <summary>One row of fork_pact_aug: an augmentation pick (ToM p.10).</summary>
    public sealed record Augment(int Row, string Label, string Name, string Item, string Type, string Amount);

    public static IEnumerable<Augment> AllAugments(World w)
    {
        var t = w.Resources.TwoDA(AugmentTable);
        for (int r = 0; r < t.RowCount; r++)
            if (Cell(t, r, "Label") is { Length: > 0 } label)
                yield return new Augment(r, label, Cell(t, r, "Name") is { Length: > 0 } n ? n : label, Cell(t, r, "Item"), Cell(t, r, "Type"), Cell(t, r, "Amount"));
    }

    public static List<string> ChosenAugments(Creature c) =>
        (c.Locals.Strings.GetValueOrDefault(LocalAugments) ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();

    static bool AugmentsFit(World w, Creature c, string augments)
    {
        var picks = augments.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var known = AllAugments(w).Select(a => a.Label).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return picks.Length <= Augmentations(BinderClassLevel(w, c)) && picks.All(known.Contains);
    }

    /// <summary>Whether the augmentations may be picked now: once after each binding made without picks (ToM p.10: they are chosen anew at each binding), or while none are chosen.</summary>
    public static bool MayChooseAugments(World w, Creature c) =>
        On(w) && Augmentations(BinderClassLevel(w, c)) > 0 && Pacts(c).Count > 0 && (c.Locals.Ints.GetValueOrDefault(LocalAugmentOpen) != 0 || ChosenAugments(c).Count == 0);

    /// <summary>Picks the augmentations (see <see cref="MayChooseAugments"/>; picks sent with <see cref="Begin"/> count as made then).</summary>
    public static BindError ChooseAugments(World w, Creature c, string augments)
    {
        if (!On(w)) return BindError.Off;
        if (!MayChooseAugments(w, c)) return BindError.Augments;
        c.Locals.Ints.Remove(LocalAugmentOpen);
        if (!AugmentsFit(w, c, augments)) return BindError.Augments;
        c.Locals.Strings[LocalAugments] = augments;
        Apply(w, c);
        w.MarkChanged(c);
        return BindError.None;
    }
}
