using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>What a row of a class panel is: the client draws each kind its own way.</summary>
public enum PanelRowKind
{
    /// <summary>A label and a word or two.</summary>
    Text,
    /// <summary>A label and current / max (uses left today, hit points).</summary>
    Bar,
    /// <summary>A label and the world time it ends; the client counts down by itself.</summary>
    Timer,
    /// <summary>A switch that is on or off; pressing it uses the feat.</summary>
    Toggle,
    /// <summary>A button that uses a feat (with a sub-option, perhaps on a target).</summary>
    Action,
    /// <summary>A label and a few short lines.</summary>
    List,
}

/// <summary>How much a row should stand out.</summary>
public enum PanelSeverity { Normal, Good, Warning, Bad }

/// <summary>
/// One row of a class panel. Label, Value, Disabled and the items are English keys the client translates (cn.tsv); Args fill the
/// {0}, {1} of Value and are shown as they are (names from the talk table, numbers).
/// </summary>
public sealed record PanelRow(PanelRowKind Kind, string Label)
{
    public string Value { get; init; } = "";
    public string[] Args { get; init; } = [];
    public int Current { get; init; }
    public int Max { get; init; }
    /// <summary>World time (<see cref="World.Time"/>) a Timer row ends.</summary>
    public double Until { get; init; }
    public bool On { get; init; }
    /// <summary>The feat an Action or Toggle row uses (the client sends "use-feat"), or -1.</summary>
    public int Feat { get; init; } = -1;
    public int Sub { get; init; } = -1;
    /// <summary>Why the row can't be used now ("" when it can).</summary>
    public string Disabled { get; init; } = "";
    public string[] Items { get; init; } = [];
    /// <summary>For a List row: the object each item stands for (0 for none), so the client can select it with a click.</summary>
    public uint[] Objects { get; init; } = [];
    /// <summary>For an Action row: the object the feat is used on (0: the client asks for a target as usual).</summary>
    public uint Target { get; init; }
    /// <summary>For an Action row: the spot the feat is used at ([x, y, z]; empty for none).</summary>
    public float[] At { get; init; } = [];
    /// <summary>For an Action row: a number for the feat's script (use-feat's "arg", the local OW_UI_ARG on the user; 0: none).</summary>
    public int Arg { get; init; }
    /// <summary>The sub a quickbar slot dragged from the row keeps, where <see cref="Sub"/> only means something now (a stolen spell: the spell, not that theft); -1: <see cref="Sub"/>.</summary>
    public int DragSub { get; init; } = -1;
    /// <summary>The row can't be kept on the quickbar: what it sends is worked out from the state now (one point more).</summary>
    public bool NoDrag { get; init; }
    public PanelSeverity Severity { get; init; }

    /// <summary>The row as it goes to the client.</summary>
    public object Wire() => new
    {
        kind = Kind.ToString().ToLowerInvariant(), label = Label, value = Value, args = Args, current = Current, max = Max,
        until = Until, on = On, feat = Feat, sub = Sub, disabled = Disabled, items = Items, objects = Objects, target = Target, at = At,
        arg = Arg, dragSub = DragSub, noDrag = NoDrag, severity = Severity.ToString().ToLowerInvariant(),
    };
}

/// <summary>The rows of one class (or one family of feats), under a title (an English key).</summary>
public sealed record PanelGroup(string Id, string Title, IReadOnlyList<PanelRow> Rows)
{
    /// <summary>The emblem the client draws beside the title: a texture resref ("" for none); see <see cref="ClassPanels.Emblem"/>.</summary>
    public string Icon { get; init; } = "";
    /// <summary>What kind of class the group is ("arcane", "divine", "finesse", "martial"; "" for none): the client tints the seal with it.</summary>
    public string Tone { get; init; } = "";

    public object Wire() => new { id = Id, title = Title, icon = Icon, tone = Tone, rows = Rows.Select(r => r.Wire()).ToArray() };
}

/// <summary>
/// The class panel: what each class has to show its player (the state its scripts and rules keep in local variables, uses left,
/// switches) as plain rows. Each class is one function that only reads; nothing here changes the world. The client draws
/// every group the same way, so a new class only adds a function to <see cref="Sources"/>.
/// </summary>
public static partial class ClassPanels
{
    public delegate PanelGroup? Source(World w, Creature pc);

    /// <summary>Every class that has a panel; each returns null for a character it has nothing to show.</summary>
    public static readonly List<Source> Sources =
    [
        Dragonkith, Incantatrix, SuddenMetamagic, WarChanter, ExoticWeaponMaster, BearWarrior, Lycanthrope, Elocater, Kensai,
        SacredExorcist, RainbowServant, DispassionateWatcher, SavantAboleth, Spellthief, Soulknife, Soulbow, HunterOfTheDead, OccultSlayer, DragonAscendant, TrueDragon, Hierophant, Bowman, BloodArcher, Alaghar, Vigilant, ClassQuests, ClassDeeds, Switches, StackedLevels,
    ];

    /// <summary>
    /// The classes that have something in the panel, a section of their own or a switch in the overview (English names): the
    /// reminder on entering the game lists them. Add a class here when its panel is made.
    /// </summary>
    public static readonly string[] CoveredClasses =
    [
        "Dragonkith", "Incantatrix", "War Chanter", "Exotic Weapon Master", "Bear Warrior", "Lycanthropy", "Elocater", "Kensai", "Sacred Exorcist",
        "Rainbow Servant", "Dispassionate Watcher", "Savant Aboleth", "Spellthief", "Soulknife", "Soulbow", "Hunter of the Dead",
        "Occult Slayer", "Dragon Ascendant", "True Dragon", "Arcane Hierophant", "Invisible Blade", "Man-at-Arms", "Elemental Savant (earth)",
        "Rimefire Witch", "Illithid Slayer", "Anti-Paladin", "Streetfighter", "Bowman", "Blood Archer", "Alaghar", "Vigilant",
    ];

    /// <summary>Whether a button of the panel now offers the feat to use (what "use-feat" lets through for a feat the character doesn't own).</summary>
    public static bool Offers(World w, Creature pc, int feat) =>
        Describe(w, pc).Any(g => g.Rows.Any(r => r.Kind == PanelRowKind.Action && r.Feat == feat && r.Disabled.Length == 0));

    public static List<PanelGroup> Describe(World w, Creature pc)
    {
        CreatureRules.EnsureInit(w, pc);
        var groups = new List<PanelGroup>();
        foreach (var source in Sources)
            if (source(w, pc) is { Rows.Count: > 0 } g) { g = WithMissing(w, pc, g); groups.Add(g.Icon.Length > 0 ? g : g with { Icon = Emblem(w, g) }); }
        AddLocked(w, pc, groups);
        AddGeneric(w, pc, groups);
        return groups;
    }

    /// <summary>The id prefix of a locked group: a class of the character that has a panel but nothing to show yet (the client greys it).</summary>
    public const string LockedPrefix = "locked:";
    public const string LockedHint = "Locked: this class's panel fills in as soon as you gain its special abilities.";

    /// <summary>The covered classes that only have a switch in the overview, not a section of their own.</summary>
    static readonly HashSet<string> SwitchClasses = new[] { "Invisible Blade", "Man-at-Arms", "Elemental Savant (earth)", "Rimefire Witch", "Illithid Slayer", "Anti-Paladin", "Streetfighter" }.Select(NameKey).ToHashSet();

    static string NameKey(string s) => new([.. s.ToLowerInvariant().Where(char.IsLetterOrDigit)]);
    static bool SameName(string label, string title) => label.Length > 0 && (label == title || (label.Length >= 8 && title.Length >= 8 && (label.StartsWith(title) || title.StartsWith(label))));

    /// <summary>For each class the character has that is covered by the panel but shows no group yet, a greyed group that says what is missing.</summary>
    static void AddLocked(World w, Creature pc, List<PanelGroup> groups)
    {
        var classes = w.Resources.TwoDA("classes");
        var covered = CoveredClasses.Select(NameKey).ToArray();
        var shown = groups.Select(g => NameKey(g.Title)).ToList();
        bool switchOnly = groups.Any(g => g.Id == "class:switches");
        foreach (var c in pc.Classes)
        {
            if (c.Level <= 0 || c.Class < 0 || c.Class >= classes.RowCount) continue;
            string label = NameKey(classes.Get(c.Class, "Label")), name = Tlk(w, classes.GetInt(c.Class, "Name", -1), classes.Get(c.Class, "Label"));
            string key = NameKey(name);
            var match = covered.FirstOrDefault(k => SameName(label, k) || SameName(key, k));
            if (match == null) continue;
            if (switchOnly && SwitchClasses.Contains(match)) continue;   // its switch is in the Switches group: not locked
            if (shown.Any(k => SameName(label, k) || SameName(key, k) || SameName(k, key))) continue;
            shown.Add(key);
            var g = new PanelGroup(LockedPrefix + key, name, MissingRows(w, match) ?? [Text("Locked", LockedHint, PanelSeverity.Normal)]);
            groups.Add(g with { Icon = Emblem(w, g) });
        }
    }

    /// <summary>The notify (and the request that asks for it) the panel goes out on; <see cref="ClassPanelFeed"/> sends it.</summary>
    public const string NotifyKind = "class-panel";

    /// <summary>The whole panel as it goes to the client.</summary>
    public static object Wire(World w, Creature pc) =>
        new { time = w.Time, groups = Describe(w, pc).Select(g => g.Wire()).ToArray() };

    /// <summary>
    /// A group's emblem from the game's own art: the icon of the class whose label or name is the group's title (classes.2da), else
    /// the icon of the first feat the group uses (feat.2da), else none.
    /// </summary>
    public static string Emblem(World w, PanelGroup g)
    {
        static string Key(string s) => new([.. s.ToLowerInvariant().Where(char.IsLetterOrDigit)]);
        static bool Same(string label, string title) => label.Length > 0 && (label == title || (label.Length >= 8 && title.Length >= 8 && (label.StartsWith(title) || title.StartsWith(label))));   // "DispassionateWatcherOfChrone" is the "Dispassionate Watcher" panel
        static string Art(string s) => s.Length > 0 && s != "****" ? s : "";
        string title = Key(g.Title);
        var classes = w.Resources.TwoDA("classes");
        for (int i = 0; i < classes.RowCount; i++)
        {
            if (!Same(Key(classes.Get(i, "Label")), title) && !Same(Key(Tlk(w, classes.GetInt(i, "Name", -1), "")), title)) continue;
            if (Art(classes.Get(i, "Icon")) is { Length: > 0 } icon) return icon;
        }
        var feats = w.Resources.TwoDA("feat");
        foreach (var r in g.Rows)
            if (r.Feat >= 0 && Art(feats.Get(r.Feat, "ICON")) is { Length: > 0 } icon) return icon;
        return "";
    }

    // ---------------------------------------------------------------- what the sources share

    public const string NotInClassic = "The classic rules don't have this ability.", NoUsesLeft = "You have no uses of it left.";

    static bool Has(World w, Creature c, int feat) => CreatureRules.HasFeat(w, c, feat, ignoreUses: true);

    static PanelRow Text(string label, string value, PanelSeverity severity = PanelSeverity.Normal, params string[] args) =>
        new(PanelRowKind.Text, label) { Value = value, Args = args, Severity = severity };

    /// <summary>The uses left today of a feat as a bar; null when the creature lacks it or it has no limit.</summary>
    static PanelRow? Uses(World w, Creature c, int feat, string label)
    {
        if (!Has(w, c, feat)) return null;
        int max = CreatureRules.MaxFeatUses(w, c, feat);
        if (max < 0) return null;
        return new(PanelRowKind.Bar, label) { Current = Math.Min(max, CreatureRules.RemainingFeatUses(w, c, feat)), Max = max, Feat = feat };
    }

    /// <summary>A button that uses a feat; greyed with the reason when its uses are gone.</summary>
    static PanelRow Action(World w, Creature c, int feat, string label, int sub = -1, string disabled = "")
    {
        if (disabled.Length == 0 && CreatureRules.MaxFeatUses(w, c, feat) >= 0 && CreatureRules.RemainingFeatUses(w, c, feat) <= 0) disabled = NoUsesLeft;
        return new(PanelRowKind.Action, label) { Feat = feat, Sub = sub, Disabled = disabled };
    }

    static string FeatName(World w, int feat)
    {
        var feats = w.Resources.TwoDA("feat");
        return Tlk(w, feats.GetInt(feat, "FEAT", -1), feats.Get(feat, "LABEL"));
    }

    static string SpellName(World w, int spell)
    {
        var spells = w.Resources.TwoDA("spells");
        return Tlk(w, spells.GetInt(spell, "Name", -1), spells.Get(spell, "Label"));
    }

    static string Tlk(World w, int strref, string fallback)
    {
        if (strref < 0) return fallback;
        var s = w.Resources.TlkString(unchecked((uint)strref));
        return s.Length > 0 ? s : fallback;
    }
}
