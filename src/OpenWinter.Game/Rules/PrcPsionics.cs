using System.Runtime.CompilerServices;
using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Progression;

namespace OpenWinter.Game.Rules;

/// <summary>A PRC8 power a character knows: the spell cast, the feat that casts it and its radial choice (0 none).</summary>
public readonly record struct PrcPower(int Spell, int Feat, int Sub, int Level);

/// <summary>
/// PRC8's own psionics, shown in the book in place of PRC8's windows whenever the new psionics aren't played (the classic
/// rules, PRC8's version chosen, or a module without the pack). Nothing of the system is replaced: a power is manifested
/// with PRC8's feat, so its scripts do the costs, augmentation and effects; points, focus and settings are the variables
/// PRC8 keeps. Power points, the augmentation settings and their limits follow psi_inc_ppoints, psi_inc_augment and
/// prc_nui_psi_inc (the PRC sources, which modules don't attach, so they are read here).
/// </summary>
public static class PrcPsionics
{
    public const int Psion = 145, Psywar = 146, Wilder = 148, PsychicRogue = 102, FistOfZuoken = 213, Warmind = 218;
    /// <summary>The classes with powers of their own, in the order PRC adds their points.</summary>
    public static readonly int[] Classes = [Psion, Wilder, Psywar, PsychicRogue, FistOfZuoken, Warmind];

    public const string PointsLocal = "PRC_PowerPoints";
    public const string CurrentLocal = "PRC_Current_Augment_Profile_Index", MaxAugmentLocal = "PRC_Augment_MaxAugment",
        WildSurgeLocal = "PRC_WildSurge_Level", OverchannelLocal = "PRC_Overchannel_Level";
    public const string ProfileVariable = "PRC_Augment_Profile_", QuickVariable = "PRC_Augment_Quickselection_",
        ValueIsPpVariable = "PRC_PLAYER_SWITCH_AUGMENT_IS_PP", AutometaVariable = "PRC_PLAYER_SWITCH_AUTOMETAPSI";
    public const int Profiles = 49, QuickSets = 7, Options = 5, OptionMax = 63;
    public const int FocusFeat = 4818, FocusSub = 2836, OverchannelFeat = 4826;
    const int WildTalent = 4831, HiddenTalent = 25900, PsionicTalent1 = 4835, ImprovedManifestation1 = 4897,
        NaturalPsionic1 = 4796, WarpedMind = 5397, Kalashtar = 148, EmptyVessel = 154, KalashtarPointsFeat = 5205;

    /// <summary>The metapsionic switches, in the order PRC's window lists them: the feat and the variable it toggles.</summary>
    public static readonly (int Feat, string Variable)[] Switches =
    [
        (4939, "PRC_PsiMeta_Extend"), (4938, "PRC_PsiMeta_Empower"), (4940, "PRC_PsiMeta_Maximize"),
        (4944, "PRC_PsiMeta_Quicken"), (4943, "PRC_PsiMeta_Widen"), (4937, "PRC_PsiMeta_Chain"),
        (4942, "PRC_PsiMeta_Twin"), (4941, "PRC_PsiMeta_Split"), (4801, "PsionicEndowmentActive"),
    ];

    // ---- Powers -------------------------------------------------------------------------

    static string Suffix(World w, int cls)
    {
        var feats = w.Resources.TwoDA("classes").Get(cls, "FeatsTable").ToLowerInvariant();
        return feats.Length > 8 ? feats[8..] : "";
    }

    // Weak keys: a world replaced by loading a save must stay collectable.
    static readonly ConditionalWeakTable<World, Dictionary<int, List<PrcPower>>> Cache = [];

    /// <summary>Every power of the class's list (cls_psipw_*), a radial power as its choices.</summary>
    public static List<PrcPower> Catalog(World w, int cls)
    {
        var cache = Cache.GetValue(w, _ => []);
        if (cache.TryGetValue(cls, out var have)) return have;
        var list = new List<PrcPower>();
        var suffix = Suffix(w, cls);
        if (suffix.Length > 0 && Classes.Contains(cls))
        {
            var t = w.Resources.TwoDA("cls_psipw" + suffix);
            var spells = w.Resources.TwoDA("spells");
            var seen = new HashSet<int>();
            for (int row = 0; row < t.RowCount; row++)
            {
                int spell = t.GetInt(row, "SpellID", -1);
                if (spell <= 0 || spell >= spells.RowCount || spells.GetInt(spell, "SubRadSpell1", 0) > 0 || !seen.Add(spell)) continue;
                int level = spells.GetInt(spell, "Innate", -1);
                int master = spells.GetInt(spell, "Master", -1);
                int cast = master > 0 ? master : spell;
                int feat = FeatCasting(w, cast, spells.GetInt(cast, "FeatID", -1), t.GetInt(row, "FeatID", -1), t.GetInt(row, "IPFeatID", -1));
                if (level is < 1 or > 9 || feat <= 0) continue;
                list.Add(new PrcPower(spell, feat, master > 0 ? spell : 0, level));
            }
        }
        cache[cls] = list;
        return list;
    }

    /// <summary>
    /// The feat that casts a power's spell: the one the spell or the list names whose feat.2da row casts it. A list row
    /// can name the wrong feat (Fist of Zuoken's Grip of Iron), where the one it grants by item property is right.
    /// </summary>
    static int FeatCasting(World w, int spell, params int[] candidates)
    {
        var feats = w.Resources.TwoDA("feat");
        foreach (int f in candidates)
            if (f > 0 && f < feats.RowCount && feats.GetInt(f, "SPELLID", -1) == spell) return f;
        return -1;
    }

    /// <summary>Whether the book shows this class as PRC8's psionics: a psionic class while the new psionics aren't played.</summary>
    public static bool Active(World w, int cls) => Classes.Contains(cls) && ForkPsionics.BookOf(w, cls) == null && Catalog(w, cls).Count > 0;

    public static List<PrcPower> Known(World w, Creature c, int cls)
    {
        var owned = CreatureRules.AllFeats(w, c).ToHashSet(); // one pass: a list has hundreds of powers
        return Catalog(w, cls).Where(p => owned.Contains(p.Feat)).ToList();
    }

    /// <summary>The ability a class manifests with.</summary>
    public static int Ability(int cls) => cls switch
    {
        Psion or PsychicRogue => NwRules.AbilityInt,
        Wilder => NwRules.AbilityCha,
        _ => NwRules.AbilityWis,
    };

    /// <summary>What the book shows beside the powers: points, focus, the metapsionic switches and the augmentation settings.</summary>
    public static object State(World w, Creature c)
    {
        var names = Enumerable.Range(1, Profiles).Select(i => Variable(false, i)).ToList();
        var quicks = Enumerable.Range(1, QuickSets).Select(i => Variable(true, i)).ToList();
        var stored = Read(w, c, names.Concat(quicks).Append(ValueIsPpVariable).Append(AutometaVariable));
        int Local(string name) => c.Locals.Ints.GetValueOrDefault(name);
        return new
        {
            points = Points(c), maxPoints = MaxPoints(w, c),
            focused = PsionicFocus.Has(c), canFocus = CreatureRules.OwnsFeat(w, c, FocusFeat), focusFeat = FocusFeat, focusSub = FocusSub,
            switches = Switches.Where(s => CreatureRules.OwnsFeat(w, c, s.Feat))
                .Select(s => new { feat = s.Feat, name = FeatName(w, s.Feat), icon = w.Resources.TwoDA("feat").Get(s.Feat, "ICON").ToLowerInvariant(), on = Local(s.Variable) != 0 }).ToArray(),
            current = Local(CurrentLocal),
            profiles = names.Select(n => stored.GetValueOrDefault(n)).ToArray(),
            quick = quicks.Select(n => stored.GetValueOrDefault(n)).ToArray(),
            valueIsPp = stored.GetValueOrDefault(ValueIsPpVariable) != 0,
            autometa = stored.GetValueOrDefault(AutometaVariable) != 0,
            maxAugment = Local(MaxAugmentLocal) != 0,
            wildSurge = Local(WildSurgeLocal), wildSurgeMax = WildSurgeMax(c),
            overchannel = Local(OverchannelLocal), hasOverchannel = CreatureRules.OwnsFeat(w, c, OverchannelFeat),
            hitDice = c.TotalLevel,
        };
    }

    static string FeatName(World w, int feat) => Tlk(w, w.Resources.TwoDA("feat").GetInt(feat, "FEAT", 0));

    /// <summary>Appends what changes the book's PRC psionic pages without changing the class's own lists.</summary>
    public static void Sign(World w, Creature c, System.Text.StringBuilder sb)
    {
        if (!c.Classes.Any(k => Active(w, k.Class))) return;
        sb.Append("psi:");
        foreach (var name in new[] { PointsLocal, ForkClassRules.PsionicFocusLocal, CurrentLocal, MaxAugmentLocal, WildSurgeLocal, OverchannelLocal }
            .Concat(Switches.Select(s => s.Variable)))
            sb.Append(c.Locals.Ints.GetValueOrDefault(name)).Append(',');
        foreach (var k in c.Classes)
            if (Active(w, k.Class)) sb.Append(Known(w, c, k.Class).Count).Append('/');
        sb.Append(MaxPoints(w, c)).Append(';');
    }

    public static bool IsPsionicCharacter(World w, Creature c) =>
        ForkPsionics.IsPsionic(w, c) || c.Locals.Ints.GetValueOrDefault(BonusPointsLocal) > 0
        || Classes.Any(k => CreatureRules.ClassLevel(c, k) > 0)
        || new[] { WildTalent, HiddenTalent, KalashtarPointsFeat, NaturalPsionic1, NaturalPsionic1 + 1, NaturalPsionic1 + 2 }
            .Concat(Enumerable.Range(25903, 44)) // the hidden talents, one per power
            .Any(f => CreatureRules.OwnsFeat(w, c, f));

    // ---- Manifester levels and power points ---------------------------------------------

    static readonly int[] Prestige = [211, 251, 219, 210, 220, 209, 125]; // cerebremancer, diamond dragon, iron mind, psychic theurge, sanctified mind, shadowmind, soulcaster
    const int Thrallherd = 212, ThrallherdFeat = 18144;

    /// <summary>The first of a base class's seven "manifest" feats, one per class of <see cref="Prestige"/>.</summary>
    static int ManifestFeats(int cls) => cls switch
    {
        FistOfZuoken => 18130, Psion => 18137, PsychicRogue => 18145, Psywar => 18152, Warmind => 18159, Wilder => 18166, _ => -1,
    };

    static int Progress(int prestige, int level) => prestige switch
    {
        251 or 219 => level - 1 - (level >= 6 ? 1 : 0),
        220 => level - 1,
        209 => level - (level >= 2 ? 1 : 0) - (level >= 5 ? 1 : 0) - (level >= 8 ? 1 : 0),
        Thrallherd => level - 1 - (level >= 10 ? 1 : 0),
        _ => level,
    };

    /// <summary>GetPsionicPRCLevels: the levels prestige classes add to this class, as the character chose them.</summary>
    public static int PrestigeLevels(World w, Creature c, int cls)
    {
        int first = ManifestFeats(cls), sum = 0;
        if (first < 0) return 0;
        for (int i = 0; i < Prestige.Length; i++)
            if (CreatureRules.ClassLevel(c, Prestige[i]) is > 0 and var level && CreatureRules.OwnsFeat(w, c, first + i))
                sum += Progress(Prestige[i], level);
        if (cls == Psion && CreatureRules.ClassLevel(c, Thrallherd) is > 0 and var thrall && CreatureRules.OwnsFeat(w, c, ThrallherdFeat))
            sum += Progress(Thrallherd, thrall);
        return sum;
    }

    public static int ManifesterLevel(World w, Creature c, int cls)
    {
        int own = CreatureRules.ClassLevel(c, cls);
        if (own <= 0) return 0;
        int level = own + PrestigeLevels(w, c, cls);
        level += ForkPsionics.PracticedManifester(w, c, cls, level);   // psi_inc_core PracticedManifesting (player report 12-07)
        return Math.Max(1, level - ForkLegacyCost.ManifesterLevel(c));
    }

    public static int MaxPoints(World w, Creature c)
    {
        int sum = 0;
        foreach (int cls in Classes)
        {
            int level = CreatureRules.ClassLevel(c, cls) + PrestigeLevels(w, c, cls);
            if (level <= 0) continue;
            var suffix = Suffix(w, cls);
            if (suffix.Length == 0) continue;
            var t = w.Resources.TwoDA("cls_psbk" + suffix);
            if (level <= t.RowCount) sum += t.GetInt(level - 1, "PowerPoints", 0);
            var (ability, cap) = cls switch
            {
                Psion or PsychicRogue => (NwRules.AbilityInt, 20),
                Psywar => (NwRules.AbilityWis, 20),
                Wilder => (NwRules.AbilityCha, 20),
                _ => (NwRules.AbilityWis, 10),
            };
            sum += Math.Min(level, cap) * CreatureRules.AbilityModifier(w, c, ability) / 2;
        }
        return Math.Max(0, sum + BonusPoints(w, c) - ForkLegacyCost.PowerPoints(c));   // 697
    }

    /// <summary>Creature local int: power points beyond what classes and feats give.</summary>
    public const string BonusPointsLocal = "OW_PP_BONUS";

    static int BonusPoints(World w, Creature c)
    {
        bool Has(int feat) => CreatureRules.OwnsFeat(w, c, feat);
        int sum = 0;
        sum += c.Locals.Ints.GetValueOrDefault(BonusPointsLocal);   // request 696: a template's Locals
        if (Has(WildTalent)) sum += 2;
        if (Has(HiddenTalent)) sum += 2;
        int talents = Enumerable.Range(PsionicTalent1, 10).Count(Has);
        sum += talents * (2 + talents + 1) / 2;
        int improved = Enumerable.Range(ImprovedManifestation1, 10).Count(Has);
        sum += improved * (18 + improved);
        for (int i = 0; i < 3; i++) if (Has(NaturalPsionic1 + i)) sum += i + 1;
        if (c.Race is Kalashtar or EmptyVessel) sum += c.TotalLevel;
        if (Has(WarpedMind)) sum += Enumerable.Range(5387, 12).Count(Has);
        return sum;
    }

    public static int Points(Creature c) => c.Locals.Ints.GetValueOrDefault(PointsLocal);

    // ---- Settings PRC keeps for the character -------------------------------------------

    // PRC's persistent variables of a player's own character live in its database (inc_persistsql), others in locals.
    static bool InDatabase(Creature c) => c.IsPC && c.Master == GameObject.InvalidId && !c.IsDMPossessed;
    const string Store = "sqlocalsplayer_table";

    static bool HasStore(SqlDb db)
    {
        using var q = db.PrepareInternal($"SELECT 1 FROM sqlite_master WHERE type='table' AND name='{Store}'");
        return q.Step() == SQLitePCL.raw.SQLITE_ROW;
    }

    /// <summary>GetPersistantLocalInt for several variables at once; the ones never set are left out.</summary>
    public static Dictionary<string, int> Read(World w, Creature c, IEnumerable<string> names)
    {
        var found = new Dictionary<string, int>(StringComparer.Ordinal);
        if (!InDatabase(c))
        {
            foreach (var name in names)
                if (c.Locals.Ints.TryGetValue(name, out int v)) found[name] = v;
            return found;
        }
        if (c.Database is not { IsOpen: true } && c.Template.GetStruct("SQLite") == null) return found;
        var db = w.System<PersistenceSystem>().CharacterDb(c);
        if (!HasStore(db)) return found;
        var wanted = names.ToHashSet(StringComparer.Ordinal);
        using var q = db.PrepareInternal($"SELECT varname, value FROM {Store} WHERE type=1");
        while (q.Step() == SQLitePCL.raw.SQLITE_ROW)
            if (wanted.Contains(q.Text(0)) && int.TryParse(q.Text(1), out int v)) found[q.Text(0)] = v;
        return found;
    }

    public static int Read(World w, Creature c, string name) => Read(w, c, [name]).GetValueOrDefault(name);

    public static void Write(World w, Creature c, string name, int value)
    {
        if (!InDatabase(c)) { SetLocal(c, name, value); return; }
        var db = w.System<PersistenceSystem>().CharacterDb(c);
        db.Exec($"CREATE TABLE IF NOT EXISTS {Store} (type INTEGER, varname TEXT, value TEXT, timestamp INTEGER, PRIMARY KEY(type, varname))");
        using var q = db.PrepareInternal($"INSERT INTO {Store} (type, varname, value, timestamp) VALUES (1, @name, @value, strftime('%s','now')) "
            + "ON CONFLICT (type, varname) DO UPDATE SET value=@value, timestamp=strftime('%s','now')");
        q.BindText(q.ParameterIndex("@name"), name);
        q.BindInt(q.ParameterIndex("@value"), value);
        q.Step();
    }

    /// <summary>GetPersistantLocalString: an entry of PRC's persistent arrays ("" when not set).</summary>
    public static string ReadText(World w, Creature c, string name)
    {
        if (!InDatabase(c) || c.Database is not { IsOpen: true } && c.Template.GetStruct("SQLite") == null)
            return c.Locals.Strings.GetValueOrDefault(name) ?? "";
        var db = w.System<PersistenceSystem>().CharacterDb(c);
        if (!HasStore(db)) return c.Locals.Strings.GetValueOrDefault(name) ?? "";
        using var q = db.PrepareInternal($"SELECT value FROM {Store} WHERE type=4 AND varname=@name");
        q.BindText(q.ParameterIndex("@name"), name);
        return q.Step() == SQLitePCL.raw.SQLITE_ROW ? q.Text(0) : "";
    }

    /// <summary>SetPersistantLocalString, for the entries of PRC's persistent arrays.</summary>
    public static void WriteText(World w, Creature c, string name, string value)
    {
        if (!InDatabase(c)) { c.Locals.Strings[name] = value; c.Locals.Touch(name); return; }
        var db = w.System<PersistenceSystem>().CharacterDb(c);
        db.Exec($"CREATE TABLE IF NOT EXISTS {Store} (type INTEGER, varname TEXT, value TEXT, timestamp INTEGER, PRIMARY KEY(type, varname))");
        using var q = db.PrepareInternal($"INSERT INTO {Store} (type, varname, value, timestamp) VALUES (4, @name, @value, strftime('%s','now')) "
            + "ON CONFLICT (type, varname) DO UPDATE SET value=@value, timestamp=strftime('%s','now')");
        q.BindText(q.ParameterIndex("@name"), name);
        q.BindText(q.ParameterIndex("@value"), value);
        q.Step();
    }

    static void SetLocal(Creature c, string name, int value)
    {
        c.Locals.Ints[name] = value;
        c.Locals.Touch(name);
    }

    /// <summary>The five augmentation values of a stored profile: six bits each, option 1 lowest.</summary>
    public static int[] Decode(int packed) => Enumerable.Range(0, Options).Select(i => packed >>> 6 * i & OptionMax).ToArray();

    public static int Encode(IReadOnlyList<int> values)
    {
        int packed = 0;
        for (int i = 0; i < Options && i < values.Count; i++) packed |= Math.Clamp(values[i], 0, OptionMax) << 6 * i;
        return packed;
    }

    public static int WildSurgeMax(Creature c)
    {
        int level = CreatureRules.ClassLevel(c, Wilder);
        return level <= 0 ? 0 : level < 3 ? 1 : Math.Min(11, (level + 1) / 4 + 1);
    }

    static string Tlk(World w, int strref) => ProgressionRules.StripColors(w.Resources.TlkString((uint)strref));
    static void Say(World w, Creature c, string text) => w.Output?.SendMessage(c, text);
    static void Float(World w, Creature c, string text) => w.Output?.FloatingText(c, text, false);

    static bool May(World w, Creature c, string refusal)
    {
        if (c.IsPC && IsPsionicCharacter(w, c)) return true;
        Say(w, c, refusal);
        return false;
    }

    /// <summary>Chooses the augmentation used from now on: a profile (1..49), a quick set (-1..-7), or none (0).</summary>
    public static void Use(World w, Creature c, int selection)
    {
        if (!May(w, c, "只有能显能的角色才能修改增幅设置。")) return;
        if (selection < -QuickSets || selection > Profiles) { Say(w, c, "该增幅配置无效。"); return; }
        SetLocal(c, CurrentLocal, selection);
        if (selection == 0)
        {
            SetLocal(c, MaxAugmentLocal, 0);
            Float(w, c, Tlk(w, 16823588));
            return;
        }
        var values = Decode(Read(w, c, Variable(selection < 0, Math.Abs(selection))));
        string unit = Read(w, c, ValueIsPpVariable) != 0 ? "PP" : Tlk(w, 16823499);
        Float(w, c, Tlk(w, 16823589) + " - " + string.Join("; ", values.Select((v, i) => $"{Tlk(w, 16823498)} {i + 1}: {v} {unit}")));
    }

    public static string Variable(bool quick, int index) => (quick ? QuickVariable : ProfileVariable) + index;

    static bool ValidSet(bool quick, int index) => index >= 1 && index <= (quick ? QuickSets : Profiles);

    /// <summary>Sets one option (1..5) of a profile or quick set.</summary>
    public static void SetOption(World w, Creature c, bool quick, int index, int option, int value)
    {
        if (!May(w, c, "只有能显能的角色才能修改增幅设置。")) return;
        if (!ValidSet(quick, index) || option < 1 || option > Options) { Say(w, c, "该增幅配置无效。"); return; }
        var values = Decode(Read(w, c, Variable(quick, index)));
        values[option - 1] = Math.Clamp(value, 0, OptionMax);
        Write(w, c, Variable(quick, index), Encode(values));
    }

    public static void Clear(World w, Creature c, bool quick, int index)
    {
        if (!May(w, c, "只有能显能的角色才能修改增幅设置。")) return;
        if (!ValidSet(quick, index)) { Say(w, c, "该增幅配置无效。"); return; }
        Write(w, c, Variable(quick, index), 0);
    }

    /// <summary>Profiles 1..49 become n/0/0/0/0; quick sets are left alone.</summary>
    public static void SimpleDefaults(World w, Creature c)
    {
        if (!May(w, c, "只有能显能的角色才能修改增幅设置。")) return;
        for (int i = 1; i <= Profiles; i++) Write(w, c, ProfileVariable + i, i);
    }

    public static void SetValueIsPp(World w, Creature c, bool pp)
    {
        if (May(w, c, "只有能显能的角色才能修改增幅设置。")) Write(w, c, ValueIsPpVariable, pp ? 1 : 0);
    }

    public static void SetAutometa(World w, Creature c, bool on)
    {
        if (May(w, c, "只有能显能的角色才能修改增幅设置。")) Write(w, c, AutometaVariable, on ? 1 : 0);
    }

    public static void SetMaxAugment(World w, Creature c, bool on)
    {
        if (!May(w, c, "只有能显能的角色才能修改增幅设置。")) return;
        SetLocal(c, MaxAugmentLocal, on ? 1 : 0);
        Float(w, c, Tlk(w, 16823677) + " " + Tlk(w, on ? 63798 : 63799));
    }

    public static void SetWildSurge(World w, Creature c, int level)
    {
        if (!May(w, c, "只有能显能的角色才能修改狂野冲动。")) return;
        if (level is < 0 or > 11) { Say(w, c, "该狂野冲动等级无效。"); return; }
        if (level > 0)
        {
            if (level > WildSurgeMax(c)) { Say(w, c, Tlk(w, 16824027)); return; }
            if (c.Locals.Ints.GetValueOrDefault(OverchannelLocal) != 0) { Say(w, c, Tlk(w, 16824026)); return; }
        }
        SetLocal(c, WildSurgeLocal, level);
        Float(w, c, level == 0 ? Tlk(w, 16823612) : Tlk(w, w.Resources.TwoDA("spells").GetInt(2379 + level, "Name", 0)));
    }

    public static void SetOverchannel(World w, Creature c, int level)
    {
        if (!May(w, c, "只有能显能的角色才能修改过载导能。")) return;
        if (level is < 0 or > 3) { Say(w, c, "该过载导能等级无效。"); return; }
        if (level > 0)
        {
            if (!CreatureRules.OwnsFeat(w, c, OverchannelFeat)) { Say(w, c, "你没有过载导能专长。"); return; }
            if (c.Locals.Ints.GetValueOrDefault(WildSurgeLocal) != 0) { Say(w, c, Tlk(w, 16824029)); return; }
            if (level == 2 && c.TotalLevel < 8) { Say(w, c, Tlk(w, 16824031)); return; }
            if (level == 3 && c.TotalLevel < 15) { Say(w, c, Tlk(w, 16824033)); return; }
        }
        SetLocal(c, OverchannelLocal, level);
        Float(w, c, Tlk(w, level switch { 0 => 16824034, 1 => 16824028, 2 => 16824030, _ => 16824032 }));
    }
}
