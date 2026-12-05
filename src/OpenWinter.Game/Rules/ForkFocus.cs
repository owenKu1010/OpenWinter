using OpenWinter.Aurora.Formats;
using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Focuses and divine focuses for spell components (G10, PHB 3.5 p.174 and p.130; PnP rules, the new components system).
/// <c>fork_focus.2da</c> (Label Name Desc Tag Cost Weight Kind, optional Only = ARCANE or DIVINE): each row is an item the engine can make (like the spell
/// component pouch, no .uti needed). Kind FOCUS: an item a spell's fork_spellcomp Focus names by its Label (a jade circlet,
/// an ivory statuette…), held and not spent. Kind HOLY, UNHOLY, NATURE: the divine focus of a class, a holy symbol (clerics
/// and paladins), an unholy symbol (evil ones) or holly and mistletoe (druids and rangers). A class's kind is classes.2da
/// <see cref="ClassColumn"/> if it has the column and a value, else NATURE for druids and rangers, else HOLY, which for an
/// evil caster is UNHOLY. A divine focus of the right kind is carried (any item with its tag), else "pouch".
/// </summary>
public static class ForkFocus
{
    public const string Table = "fork_focus", ClassColumn = "ForkFocus";
    public const string Holy = "HOLY", Unholy = "UNHOLY", Nature = "NATURE", Focus = "FOCUS";
    public const string UnholyTag = "OW_UNHOLY_SYMBOL", NatureTag = "OW_NATURE_FOCUS";
    const int BaseItemMiscSmall = 24, ClassDruid = 3, ClassRanger = 7;

    /// <summary>The tag of a divine focus kind: the holy symbol keeps the tag the pouch rule gave it.</summary>
    public static string DivineTag(string kind) => kind switch { Unholy => UnholyTag, Nature => NatureTag, _ => ForkPreCast.HolySymbolTag };

    /// <summary>The row of fork_focus with this Label (case blind), or -1.</summary>
    public static int Find(World w, string label)
    {
        var t = w.Resources.TwoDA(Table);
        for (int row = 0; row < t.RowCount; row++)
            if (t.Get(row, "Label").Equals(label, StringComparison.OrdinalIgnoreCase)) return row;
        return -1;
    }

    /// <summary>The tag a focus named in fork_spellcomp carries: the table row's Tag, else the name as it is (a tag or blueprint).</summary>
    public static string TagOf(World w, string focus)
    {
        int row = Find(w, focus);
        return row >= 0 && w.Resources.TwoDA(Table).Get(row, "Tag") is { Length: > 0 } tag && tag != "****" ? tag : focus;
    }

    /// <summary>The kind of divine focus a spellcasting class uses (see the class summary); alignment decides HOLY or UNHOLY.</summary>
    public static string DivineKind(World w, Creature c, int spellClass)
    {
        string own = spellClass >= 0 ? w.Resources.TwoDA("classes").Get(spellClass, ClassColumn).Trim().ToUpperInvariant() : "";
        if (own is Holy or Unholy or Nature) return own;
        if (spellClass == ClassDruid || spellClass == ClassRanger) return Nature;
        return CreatureRules.GoodEvil(c.GoodEvil) == NwRules.AlignEvil ? Unholy : Holy;
    }

    /// <summary>The name of a divine focus kind, as the player sees it.</summary>
    public static string DivineName(string kind) => kind switch { Unholy => "邪徽", Nature => "冬青与槲寄生", _ => "圣徽" };

    /// <summary>The labels a fork_spellcomp Focus cell lists: "A|B" is two alternatives, any one will do.</summary>
    public static string[] Labels(string focus) => focus.Split('|', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    /// <summary>
    /// The alternatives of a Focus cell this class may use: fork_focus's optional Only column says ARCANE or DIVINE for a row
    /// that only that kind of caster may use (a scrying mirror for the arcane, a font for the divine); empty or **** for any.
    /// spellClass -1 (not known) lets every alternative through.
    /// </summary>
    public static IEnumerable<string> Allowed(World w, string focus, int spellClass, Creature? c = null)
    {
        foreach (var label in Labels(focus))
        {
            string only = Find(w, label) is >= 0 and int row ? w.Resources.TwoDA(Table).Get(row, "Only").Trim().ToUpperInvariant() : "";
            bool divine = spellClass >= 0 && (c != null ? !Progression.ForkVariantEffects.IsArcane(w, c, spellClass) : w.Resources.TwoDA("classes").GetInt(spellClass, "Arcane", 1) == 0);
            if (spellClass < 0 || only is not ("ARCANE" or "DIVINE") || (only == "DIVINE") == divine) yield return label;
        }
    }

    /// <summary>The player-facing name of a focus named in fork_spellcomp: the table's Name, else the name as it is; alternatives are joined with 或.</summary>
    public static string NameOf(World w, string focus, int spellClass = -1) =>
        string.Join("或", Allowed(w, focus, spellClass).Select(l =>
            Find(w, l) is >= 0 and int row && w.Resources.TwoDA(Table).Get(row, "Name") is { Length: > 0 } n ? n : l));

    /// <summary>Whether the caster carries the divine focus its class needs for this spell.</summary>
    public static bool HasDivine(World w, Creature c, int spellClass) =>
        w.Inventory.FindByTag(c, DivineTag(DivineKind(w, c, spellClass))) != null;

    /// <summary>The engine's own item for a fork_focus row (tag, name, price and weight from the row).</summary>
    public static Item? Make(World w, int row)
    {
        var t = w.Resources.TwoDA(Table);
        if (row < 0 || row >= t.RowCount) return null;
        string tag = t.Get(row, "Tag"), name = t.Get(row, "Name"), desc = t.Get(row, "Desc");
        if (tag.Length == 0 || tag == "****") return null;
        var s = new GffStruct()
            .SetString("Tag", tag)
            .SetResRef("TemplateResRef", tag.ToLowerInvariant())
            .SetInt("BaseItem", BaseItemMiscSmall)
            .SetWord("StackSize", 1)
            .SetLocString("LocalizedName", new LocString(name))
            .SetLocString("DescIdentified", new LocString(desc))
            .SetLocString("Description", new LocString(name))
            .SetByte("Identified", 1)
            .SetDWord("Cost", (uint)Math.Max(0, t.GetInt(row, "Cost", 0)))
            .SetByte("ModelPart1", 1)
            .SetByte("Dropable", 1)
            .SetByte("Pickpocketable", 1);
        return w.Items.FromTemplate(s);
    }

    /// <summary>
    /// Buys a focus: the gold comes off, the item is made and carried. False (nothing taken) when the table has no such
    /// row, the caster can't pay, or already carries one. A script or a purchase screen calls it.
    /// </summary>
    public static bool Buy(World w, Creature c, string label)
    {
        int row = Find(w, label);
        if (row < 0) return false;
        var t = w.Resources.TwoDA(Table);
        string tag = t.Get(row, "Tag");
        int cost = Math.Max(0, t.GetInt(row, "Cost", 0));
        if (w.Inventory.FindByTag(c, tag) != null || c.Gold < cost || Make(w, row) is not { } item) return false;
        if (w.Inventory.CreateOn(item, c, 1, tag) is null) return false;
        if (cost > 0) w.Inventory.ChangeGold(c, -cost);
        return true;
    }
}
