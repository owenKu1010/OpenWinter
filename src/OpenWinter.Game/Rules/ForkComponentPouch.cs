using OpenWinter.Aurora.Formats;
using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Request 333: while the PnP rule <see cref="PnpRule.ComponentPouch"/> is played, a caster who pays for its components
/// (<see cref="ForkPreCast.Pays"/>: a player, one a player controls, a player's henchman) is given a spell component pouch,
/// and a divine caster (classes.2da SpellCaster, Arcane 0) a holy symbol, once each: a new character as it comes into
/// the world, an older one as its save is played with the rule on. Creature int <see cref="GivenLocal"/> remembers it
/// (bit 1 the pouch, bit 2 the symbol), so one thrown away is not given again. Nothing is given while the rule is off.
/// The items are made by the engine (<see cref="Make"/>); a module blueprint of the same name takes their place.
/// </summary>
public sealed class ForkComponentPouch(World world) : IWorldSystem
{
    public const string GivenLocal = "OW_POUCH_GIVEN";
    /// <summary>Blueprint names: a module's or hak's .uti of that name is used if there is one.</summary>
    public const string PouchBlueprint = "ow_comppouch", SymbolBlueprint = "ow_holysymbol";
    const int BaseItemMiscSmall = 24, Interval = 3;
    float _wait;

    public void Step(float dt)
    {
        if ((_wait += dt) < Interval) return;
        _wait = 0;
        if (!world.Pnp(PnpRule.ComponentPouch) || !ForkPreCast.On(world)) return;
        foreach (var c in world.AllObjects.OfType<Creature>().Where(x => x.Area != null && !x.IsDead).ToList())
            Give(world, c);
    }

    /// <summary>Gives what the creature should carry and hasn't been given; nothing while the rule is off.</summary>
    public static void Give(World w, Creature c)
    {
        if (!w.Pnp(PnpRule.ComponentPouch) || !ForkPreCast.Pays(w, c)) return;
        var (caster, divine) = Casts(w, c);
        if (caster) Once(w, c, 1, ForkPreCast.PouchTag, PouchBlueprint);
        if (!divine) return;
        // The divine focus of each of its divine classes' kinds: a holy symbol (bit 2), an unholy symbol (4), holly and mistletoe (8).
        foreach (var kind in DivineKinds(w, c))
            Once(w, c, kind switch { ForkFocus.Unholy => 4, ForkFocus.Nature => 8, _ => 2 }, ForkFocus.DivineTag(kind),
                kind == ForkFocus.Holy ? SymbolBlueprint : null);
    }

    /// <summary>The kinds of divine focus the creature's divine classes use.</summary>
    public static IEnumerable<string> DivineKinds(World w, Creature c)
    {
        var classes = w.Resources.TwoDA("classes");
        return c.Classes.Where(cc => cc.Level > 0 && classes.GetInt(cc.Class, "SpellCaster", 0) != 0 && !Progression.ForkVariantEffects.IsArcane(w, c, cc.Class))
            .Select(cc => ForkFocus.DivineKind(w, c, cc.Class)).Distinct().ToList();
    }

    static void Once(World w, Creature c, int bit, string tag, string? blueprint)
    {
        int given = c.Locals.Ints.GetValueOrDefault(GivenLocal);
        if ((given & bit) != 0) return;
        if (w.Inventory.FindByTag(c, tag) == null)
        {
            var item = (blueprint != null ? w.Items.FromBlueprint(blueprint) : null) ?? Make(w, tag);
            if (w.Inventory.CreateOn(item, c, 1, tag) is null) return;
        }
        c.Locals.Ints[GivenLocal] = given | bit;
        c.Locals.Touch(GivenLocal);
    }

    /// <summary>Whether the creature has a spellcasting class, and a divine one.</summary>
    public static (bool Caster, bool Divine) Casts(World w, Creature c)
    {
        var classes = w.Resources.TwoDA("classes");
        bool any = false, divine = false;
        foreach (var cc in c.Classes)
        {
            if (cc.Level <= 0 || classes.GetInt(cc.Class, "SpellCaster", 0) == 0) continue;
            any = true;
            if (!Progression.ForkVariantEffects.IsArcane(w, c, cc.Class)) divine = true;
        }
        return (any, divine);
    }

    /// <summary>The engine's own spell component pouch (5 gp) or holy symbol (1 gp), PHB 3.5 p.129.</summary>
    public static Item Make(World w, string tag)
    {
        bool pouch = tag == ForkPreCast.PouchTag;
        if (tag == ForkFocus.UnholyTag || tag == ForkFocus.NatureTag)
        {
            bool unholy = tag == ForkFocus.UnholyTag;
            return w.Items.FromTemplate(new GffStruct()
                .SetString("Tag", tag).SetResRef("TemplateResRef", tag.ToLowerInvariant()).SetInt("BaseItem", BaseItemMiscSmall).SetWord("StackSize", 1)
                .SetLocString("LocalizedName", new LocString(unholy ? "邪徽" : "冬青与槲寄生"))
                .SetLocString("DescIdentified", new LocString(unholy
                    ? "刻着负能量符记的护符，邪恶牧师与邪恶圣武士施放有神术法器成分的法术时要带着（PnP 子规则“施法材料包”开着时）。"
                    : "冬青与槲寄生的嫩枝，德鲁伊与游侠施放有神术法器成分的法术时要带着（PnP 子规则“施法材料包”开着时）。林地里可以免费采到。"))
                .SetLocString("Description", new LocString(unholy ? "邪徽" : "冬青与槲寄生"))
                .SetByte("Identified", 1).SetDWord("Cost", unholy ? 1u : 0u).SetByte("ModelPart1", 1).SetByte("Dropable", 1).SetByte("Pickpocketable", 1));
        }
        var t = new GffStruct()
            .SetString("Tag", tag)
            .SetResRef("TemplateResRef", pouch ? PouchBlueprint : SymbolBlueprint)
            .SetInt("BaseItem", BaseItemMiscSmall)
            .SetWord("StackSize", 1)
            .SetLocString("LocalizedName", new LocString(pouch ? "施法材料包" : "圣徽"))
            .SetLocString("DescIdentified", new LocString(pouch
                ? "一只小皮袋，装着施法常用的各种材料。施放有未标价材料成分或法器的法术时要带着（PnP 子规则“施法材料包”开着时）。有标价的材料不在里面，另外要付。"
                : "刻着所信神祇圣徽的护符。神术施法者施放有神术法器成分的法术时要带着（PnP 子规则“施法材料包”开着时）。"))
            .SetLocString("Description", new LocString(pouch ? "施法材料包" : "圣徽"))
            .SetByte("Identified", 1)
            .SetDWord("Cost", pouch ? 5u : 1u)
            .SetByte("ModelPart1", 1)
            .SetByte("Dropable", 1)
            .SetByte("Pickpocketable", 1);
        return w.Items.FromTemplate(t);
    }
}
