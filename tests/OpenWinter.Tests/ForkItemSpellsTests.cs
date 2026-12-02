using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Scripting;
using OpenWinter.Game.Scripting.Compiler;
using OpenWinter.Game.Spells;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>The spells lying on an item (ForkItemSpells; ItemSpellInfo, ItemSpellCaster and ItemSpellRemove of the script interface).</summary>
public class ForkItemSpellsTests
{
    const int MagicWeapon = 544, Wizard = 10, Longsword = 1;

    static (World, Creature, Item) Make()
    {
        var w = new World(ResMan.ForModule(TestData.Paths, Path.Combine(TestData.Config!.GameRoot, "data/nwm/Prelude.nwm")));
        w.Register(w.Module);
        w.EnableScripts();
        var area = new OpenWinter.Game.Areas.AreaLoader(w).Load("m0q1b");
        w.Areas.Add(area);
        var c = new Creature { RulesInitialised = true, CurrentHitPoints = 10, MaxHitPoints = 10 };
        c.Name = new OpenWinter.Aurora.Formats.LocString("Mira");
        for (int i = 0; i < 6; i++) c.Abilities[i] = 10;
        c.Classes.Add(new CreatureClass { Class = Wizard, Level = 9 });
        w.AddToArea(c, area, new(45, 15, 0), 0, exact: true, enterEvent: false);
        var sword = new Item { BaseItem = Longsword, StackSize = 1, ResRef = "is_sword", Tag = "is_sword" };
        w.Register(sword);
        w.Module.Locals.Objects["item"] = sword.Id;
        return (w, c, sword);
    }

    static void Script(World w, string name, string source)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "OpenWinter.slnx"))) dir = dir.Parent;
        string include = File.ReadAllText(Path.Combine(dir!.FullName, "tools", "nwscript", "ow_inc.nss"));
        var code = NssCompiler.Compile("#include \"ow_inc\"\n" + source, name, w.Scripts!.Definitions, n => n == "ow_inc" ? include : null, out var error);
        Assert.True(code != null, error);
        w.Scripts.Register(name, new NcsProgram(name, code!));
    }

    const string Enchant = """
        void main()
        {
            object oItem = GetLocalObject(GetModule(), "item");
            AddItemProperty(DURATION_TYPE_TEMPORARY, ItemPropertyEnhancementBonus(1), oItem, 60.0);
            AddItemProperty(DURATION_TYPE_TEMPORARY, ItemPropertyVisualEffect(ITEM_VISUAL_HOLY), oItem, 120.0);
        }
        """;

    static void Cast(World w, Creature c, int level)
    {
        Script(w, "is_enchant", Enchant);
        w.System<SpellSystem>().RunImpact(c, new SpellCastInfo { SpellId = MagicWeapon, CasterLevel = level, ClassType = Wizard, SpellLevel = 1, Target = c.Id, TargetLocation = c.Location }, null, "is_enchant");
    }

    [DataFact]
    public void WhatASpellAddsRemembersTheSpellItsLevelAndItsCaster()
    {
        var (w, c, sword) = Make(); using var _ = w.Resources;
        Cast(w, c, 7);
        var list = ForkItemSpells.List(w, sword);
        var spell = Assert.Single(list);
        Assert.Equal((MagicWeapon, 7, c.Id, "Mira", 2), (spell.Spell, spell.CasterLevel, spell.Caster, spell.CasterName, spell.Properties.Count));
        Assert.InRange(spell.Remaining, 119, 120);                 // as long as the last of what it left
        Cast(w, c, 9);                                             // another cast is another spell
        Assert.Equal(new[] { 7, 9 }, ForkItemSpells.List(w, sword).Select(e => e.CasterLevel));
    }

    [DataFact]
    public void ScriptsAskAndDispel()
    {
        var (w, c, sword) = Make(); using var _ = w.Resources;
        Cast(w, c, 7);
        Script(w, "is_ask", """
            void main()
            {
                object o = GetModule(); object oItem = GetLocalObject(o, "item");
                SetLocalInt(o, "count", OW_ItemSpellInfo(oItem, 0, "Count", -9));
                SetLocalInt(o, "spell", OW_ItemSpellInfo(oItem, 0, "Spell", -9));
                SetLocalInt(o, "level", OW_ItemSpellInfo(oItem, 0, "CasterLevel", -9));
                SetLocalInt(o, "left", OW_ItemSpellInfo(oItem, 0, "Remaining", -9));
                SetLocalInt(o, "none", OW_ItemSpellInfo(oItem, 3, "Spell", -9));
                SetLocalInt(o, "own", OW_ItemSpellInfo(oItem, 0, "ItemCasterLevel", -9));
                SetLocalString(o, "who", OW_ItemSpellCasterName(oItem, 0));
                SetLocalObject(o, "caster", OW_ItemSpellCaster(oItem, 0));
                SetLocalInt(o, "bad", OW_ItemSpellRemove(oItem, 3));
                SetLocalInt(o, "gone", OW_ItemSpellRemove(oItem, 0));
            }
            """);
        w.Scripts!.Run("is_ask", w.Module.Id);
        var m = w.Module.Locals;
        Assert.Equal((1, MagicWeapon, 7, -9, 0), (m.Ints["count"], m.Ints["spell"], m.Ints["level"], m.Ints["none"], m.Ints["own"]));
        Assert.InRange(m.Ints["left"], 119, 120);
        Assert.Equal(("Mira", c.Id), (m.Strings["who"], m.Objects["caster"]));
        Assert.Equal((2, 1), (m.Ints["bad"], m.Ints["gone"]));
        Assert.Empty(sword.Properties);
    }

    [DataFact]
    public void AnItemsOwnLevelIsWrittenOrWorkedOut()
    {
        var (w, c, sword) = Make(); using var _ = w.Resources;
        Assert.Equal(0, ForkItemSpells.ItemCasterLevel(w, sword));
        sword.Properties.Add(new ItemProperty { Type = 6, CostTable = 2, CostTableValue = 2, DurationType = 2, OnItem = true });
        Assert.Equal(6, ForkItemSpells.ItemCasterLevel(w, sword));   // +2: three times the bonus
        Cast(w, c, 15);
        Assert.Equal(6, ForkItemSpells.ItemCasterLevel(w, sword));   // a spell on it isn't the item's own
        sword.Locals.Ints[ForkItemSpells.LocalItemLevel] = 11;
        Assert.Equal(11, ForkItemSpells.ItemCasterLevel(w, sword));
    }

    [DataFact]
    public void ASavedItemKeepsIt()
    {
        var (w, c, sword) = Make(); using var _ = w.Resources;
        Cast(w, c, 7);
        var gff = OpenWinter.Game.Persistence.ObjectSerializer.ItemGff(w, sword, 0);
        var back = new ItemFactory(w).FromTemplate(gff);
        Assert.Contains(back.Properties, p => p.SpellId == MagicWeapon && p.CasterLevel == 7 && p.CreatorName == "Mira");
    }
}
