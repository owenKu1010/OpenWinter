using System.Numerics;
using OpenWinter.Aurora.Formats;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Areas;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Scripting;
using OpenWinter.Game.Scripting.Compiler;
using OpenWinter.Net;
using OpenWinter.Game.Conversations;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>PRC8's dynamic conversations of the invoker, truenamer and shadowcaster are shown as the system's rite (PrcRites).</summary>
public class PrcRitesTests
{
    static string Json(object? o) => System.Text.Json.JsonSerializer.Serialize(o);

    [Fact]
    public void TheHandbookRequestIsTheOldOptionsRequestUnderANewNameAndTheTitleSaysSo()
    {
        Assert.Contains("handbook", OpenWinter.Game.Requests.ClientRequests.Kinds);
        Assert.Contains("prc-options", OpenWinter.Game.Requests.ClientRequests.Kinds);          // old clients still send it
        Assert.Equal("Adventurer's handbook", PrcRites.Titles["prc_switchesc"]);
    }

    [Fact]
    public void ARitesStyleIsSentOnceAndClearedAfter()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (session, _) = f.Join("Rite");
        var w = f.Server.World;
        var pc = session.Creature!;
        var convo = new ConversationSession { Pc = pc, Owner = pc, Dialog = new Dialog(), ResRef = PrcRites.Base };

        pc.Locals.Strings[PrcRites.ScriptLocal] = "true_saynam_conv";
        Assert.Equal("{\"kind\":\"utterance\",\"title\":\"Say My Name and I Am There\"}", Json(PrcRites.Style(w, pc, convo, false)));
        Assert.Null(PrcRites.Style(w, pc, convo, false));                              // the next step of the same rite
        Assert.Equal("{\"kind\":\"\",\"title\":\"\"}", Json(PrcRites.Style(w, pc, convo, true)));

        // Scrying is shared: the character's own system decides.
        pc.Classes.Clear();
        pc.Classes.Add(new CreatureClass { Class = PrcKnownLearning.Shadowcaster, Level = 5 });
        pc.Locals.Strings[PrcRites.ScriptLocal] = "prc_scry_conv";
        Assert.Contains("\"kind\":\"mystery\"", Json(PrcRites.Style(w, pc, convo, false)));

        // Another script, or a module's own conversation, is a plain conversation.
        pc.Locals.Strings[PrcRites.ScriptLocal] = "prc_some_other_conv";
        Assert.Equal("{\"kind\":\"\",\"title\":\"\"}", Json(PrcRites.Style(w, pc, convo, false)));
        pc.Locals.Strings[PrcRites.ScriptLocal] = "true_gate_conv";
        Assert.Null(PrcRites.Style(w, pc, new ConversationSession { Pc = pc, Owner = pc, Dialog = new Dialog(), ResRef = "nw_g0_conversat" }, false));
    }

    [Fact]
    public void OneSpellsSingleChoiceIsARiteOfItsSystemAndItsWordsAreInChinese()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (session, _) = f.Join("Choice");
        var w = f.Server.World;
        var pc = session.Creature!;
        var convo = new ConversationSession { Pc = pc, Owner = pc, Dialog = new Dialog(), ResRef = PrcRites.Base };
        foreach (var (script, kind) in new[] { ("cv_limited_wish", "arcane"), ("sp_lw_spellpick", "arcane"), ("psi_psychofeed", "psionic"),
            ("sp_cnv_trures", "divine"), ("prc_domain_conv", "divine"), ("codi_s2_ancdaic", "choice"), ("tob_jpm_spellcon", "maneuver"),
            ("prc_craft", "craft"), ("prc_s_spellb", "spellbook"), ("tob_moveconv", "maneuver"), ("psi_augment_conv", "psionic") })
        {
            pc.Locals.Strings[PrcRites.ScriptLocal] = script;
            Assert.Contains($"\"kind\":\"{kind}\"", Json(PrcRites.Style(w, pc, convo, false)));
        }

        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "localization", "cn.tsv"))) dir = dir.Parent;
        var table = OpenWinter.Content.UiStrings.Parse(File.ReadLines(Path.Combine(dir!.FullName, "localization", "cn.tsv")));
        Assert.Empty(PrcRites.Titles.Values.Where(t => !table.ContainsKey(t)));          // every rite's title has its Chinese
        string T(string k) => table.TryGetValue(k, out var v) ? v : k;
        var before = OpenWinter.Client.Gameplay.ChatPhrases.DialogTemplates;
        try
        {
            OpenWinter.Client.Gameplay.ChatPhrases.DialogTemplates = table.Keys.Where(k => k.Contains("{0}")).OrderByDescending(k => k.Length).ToList();
            // PRC8 builds these lines itself (psi_psychofeed, prc_ur_siphoncnv): the longer template wins over "You have selected {0}."
            Assert.Equal("你选择燃烧力量。\n确定吗？", OpenWinter.Client.Gameplay.ChatPhrases.Dialog("You have selected Strength as the ability to burn.\nIs this correct?", T));
            Assert.Equal("消耗一个 2 环和一个 3 环法术，可以准备一个 4 环法术",
                OpenWinter.Client.Gameplay.ChatPhrases.Dialog("By expending a spell of level 2 and a spell of level 3, you can prepare a spell of 4 level", T));
            // PRC8's ActionString wraps a choice in one colour token: the words inside are looked up, the colour kept.
            Assert.Equal("<cÿÿÿ>返回</c>", OpenWinter.Client.Gameplay.ChatPhrases.Dialog("<cÿÿÿ>Back</c>", T));
        }
        finally { OpenWinter.Client.Gameplay.ChatPhrases.DialogTemplates = before; }
    }

    [Fact]
    public void PrcsResourceWindowIsReadOffItsBinds()
    {
        // What prc_nui_res_inc writes: a class's casts left, power points and epic spells.
        Assert.Equal([(0, 5, 5), (1, 2, 3), (5, 0, 1)], OpenWinter.Client.UI.Nui.Model.PrcResourceText.Slots("L0 5/5   L1 2/3\nL5 0/1"));
        Assert.Equal((12, 20), OpenWinter.Client.UI.Nui.Model.PrcResourceText.Pair("PP 12 / 20"));
        Assert.Equal((2, 3), OpenWinter.Client.UI.Nui.Model.PrcResourceText.Pair("Epic Spells 2 / 3"));
        Assert.Null(OpenWinter.Client.UI.Nui.Model.PrcResourceText.Pair("Focused"));
        // A class row: the class's name beside the label bound to its slots.
        var window = System.Text.Json.Nodes.JsonNode.Parse("""
            {"root":{"type":"col","children":[{"type":"row","children":[
              {"type":"image","value":"ir_sorcerer"},{"type":"text","value":"术士"},{"type":"label","value":{"bind":"resourceSlots_9"}}]}]}}
            """)!.AsObject();
        Assert.Equal([("术士", "resourceSlots_9")], OpenWinter.Client.UI.Nui.Model.PrcResourceText.SlotClasses(window));
    }

    [Fact]
    public void PrcsRunescarScribingWindowIsReadOffItsLayout()
    {
        // prc_nui_rb_view as it builds one state of the draft, cut down: two places, two tiers, the list, the chosen rune.
        var window = System.Text.Json.Nodes.JsonNode.Parse("""
            {"root":{"type":"col","children":[
              {"type":"row","children":[
                {"type":"button","label":"Face","id":"runeScribeLocation_1_g7","enabled":false,"tooltip":"Face already holds Haste (caster level 5)."},
                {"type":"button","label":"L Arm","id":"runeScribeLocation_2_g7","encouraged":true,"tooltip":"Left Arm is empty. Left-click to place the new runescar here."}]},
              {"type":"row","children":[
                {"type":"button","label":"L1  x2","id":"runeScribeTier_1_g7","encouraged":true,"tooltip":"Level 1 runescars: 2 left to scribe today."},
                {"type":"button","label":"L2  x0","id":"runeScribeTier_2_g7","enabled":false,"tooltip":"t","disabled_tooltip":"No level 2 runescars remain to be scribed today."}]},
              {"type":"group","children":[{"type":"list","row_count":{"bind":"rb_sp_count"},"row_template":[[{"type":"button","label":{"bind":"rb_sp_name"},"id":"runeScribeSpell_g7"},0,true]]}]},
              {"type":"group","children":[{"type":"col","children":[
                {"type":"label","value":"所选符痕"},
                {"type":"row","children":[{"type":"image","value":"is_bless"},{"type":"label","value":{"strref":53}}]},
                {"type":"text","value":"Location: Left Arm\nRune tier: 1"},
                {"type":"row","children":[{"type":"label","value":"Caster level"},
                  {"type":"button","label":"-","id":"runeScribeCasterDown_g7","enabled":false,"disabled_tooltip":"The minimum caster level for this tier is 1."},
                  {"type":"label","value":"1"},
                  {"type":"button","label":"+","id":"runeScribeCasterUp_g7"}]},
                {"type":"text","value":"Cost: 5 gp and 0 XP\nScribing damage: 1d6"},
                {"type":"text","value":"Ready to scribe. This change is immediate."}]}]},
              {"type":"row","children":[{"type":"button","label":"Cancel","id":"runeScribeCancel_g7"},{"type":"spacer"},{"type":"button","label":"Scribe Runescar","id":"runeScribeSave_g7"}]}]}}
            """)!.AsObject();
        // The 507 build writes the words translated, the spell names as strrefs: the binds turn those into words.
        var binds = new OpenWinter.Client.UI.Nui.Model.NuiBinds { StrRef = r => r switch { 53 => "祝福术", 54 => "护盾术", _ => "" } };
        var l = OpenWinter.Client.UI.Nui.Model.RunescarScribeLayout.Parse(window, binds);
        Assert.Equal([1, 2], l.Locations.Select(c => c.Value));
        Assert.False(l.Locations[0].Enabled);
        Assert.True(l.Locations[1].Picked);
        Assert.Equal("runeScribeTier_2_g7", l.Tiers[1].Id);
        Assert.Equal("No level 2 runescars remain to be scribed today.", l.Tiers[1].Tooltip);   // the disabled one says why
        Assert.Equal("runeScribeSpell_g7", l.SpellListId);
        Assert.Equal(("is_bless", "祝福术", "1"), (l.SpellIcon, l.SpellName, l.CasterLevel));
        Assert.False(l.CasterDown!.Enabled);
        Assert.Equal(3, l.Notes.Count);
        Assert.Equal("runeScribeSave_g7", l.Save!.Id);
        Assert.Equal(["祝福术", "护盾术"], OpenWinter.Client.UI.Nui.Model.RunescarScribeLayout.SpellNames(System.Text.Json.Nodes.JsonNode.Parse("""[{"strref":53},{"strref":54}]"""), binds));
    }

    [Fact]
    public void PrcsBinderPactWindowIsReadOffItsLayout()
    {
        // prc_nui_bnd_view's home: the status line, two lists of vestiges, Close. Then one step of a pact.
        var home = System.Text.Json.Nodes.JsonNode.Parse("""
            {"root":{"type":"group","children":[{"type":"col","children":[
              {"type":"text","value":"有效灵契师等级 3 | 契灵等级上限 2 | 已结契 0/1"},
              {"type":"row","children":[
                {"type":"group","children":[{"type":"col","children":[{"type":"label","value":"可用契灵"},
                  {"type":"list","row_count":{"bind":"bp_bc"},"row_template":[[{"type":"button","label":{"bind":"bp_bn"},"id":"binderHomeBindList","tooltip":"左键"},0,true]]}]}]},
                {"type":"group","children":[{"type":"col","children":[{"type":"label","value":"当前已结契"},
                  {"type":"list","row_count":{"bind":"bp_xc"},"row_template":[[{"type":"button","label":{"bind":"bp_xn"},"id":"binderHomeBoundList"},0,true]]}]}]}]},
              {"type":"row","children":[{"type":"spacer"},{"type":"button","label":{"strref":1},"id":"binderClose"}]}]}]}}
            """)!.AsObject();
        var binds = new OpenWinter.Client.UI.Nui.Model.NuiBinds { StrRef = r => r == 1 ? "关闭" : "" };
        var h = OpenWinter.Client.UI.Nui.Model.BinderPactsLayout.Parse(home, binds);
        Assert.True(h.Home);
        Assert.Equal([("binderHomeBindList", "可用契灵", "bp_bn"), ("binderHomeBoundList", "当前已结契", "bp_xn")], h.Lists.Select(l => (l.Id, l.Heading, l.NamesBind)));
        Assert.Equal("关闭", h.Buttons["binderClose"].Label);
        Assert.StartsWith("有效灵契师等级 3", h.Lines[0].Text);

        var step = System.Text.Json.Nodes.JsonNode.Parse("""
            {"root":{"type":"group","children":[{"type":"col","children":[
              {"type":"label","value":"契约增益 - 阿蒙"},{"type":"text","value":"请正好选择 1 项增益。"},
              {"type":"list","row_count":{"bind":"bp_cc"},"row_template":[[{"type":"button","label":{"bind":"bp_cn"},"id":"binderChoiceList"},0,true]]},
              {"type":"row","children":[{"type":"button","label":"取消契约","id":"binderCancel"},{"type":"button","label":"重选","id":"binderReset"},{"type":"spacer"},
                {"type":"button","label":"继续","id":"binderContinue","enabled":false}]}]}]}}
            """)!.AsObject();
        var s = OpenWinter.Client.UI.Nui.Model.BinderPactsLayout.Parse(step, binds);
        Assert.False(s.Home);
        Assert.Equal("binderChoiceList", Assert.Single(s.Lists).Id);
        Assert.False(s.Buttons["binderContinue"].Enabled);
        Assert.Equal([("label", "契约增益 - 阿蒙"), ("text", "请正好选择 1 项增益。")], s.Lines);
    }

    [Fact]
    public void TheResourcesButtonShowsASpontaneousCastersSlotsAndNothingForAFighter()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (session, _) = f.Join("Res");
        var w = f.Server.World;
        var pc = session.Creature!;
        pc.Classes.Clear();
        pc.Classes.Add(new CreatureClass { Class = 4, Level = 5 });                 // fighter
        Assert.Null(ClassResources.Summary(w, pc));

        pc.Classes.Clear();
        pc.Classes.Add(new CreatureClass { Class = 9, Level = 5 });                 // sorcerer
        pc.Abilities[NwRules.AbilityCha] = 16;
        Assert.True(CreatureRules.SpellSlots(w, pc, 9, 1) > 0, "the test world has the sorcerer's spell table");
        var json = Json(new { resources = ClassResources.Summary(w, pc) });
        using var doc = System.Text.Json.JsonDocument.Parse(json);
        var sum = OpenWinter.Client.UI.Nui.Model.ResourceSummary.Parse(doc.RootElement)!;
        Assert.Null(sum.Psi);
        Assert.Null(sum.EpicSlots);
        var sorcerer = Assert.Single(sum.Classes);
        Assert.True(sorcerer.Arcane);
        Assert.Equal(CreatureRules.SpellSlots(w, pc, 9, 1), sorcerer.Levels.Single(l => l.Number == 1).Most);
        Assert.All(sorcerer.Levels, l => Assert.InRange(l.Left, 0, l.Most));
    }

    [DataFact]
    public void ARitesChoicesAreOfferedAllAtOnceAndAPickReachesPrcsChoice()
    {
        // dyncov_base as PRC8 has it, cut down: two choice slots, Next, Previous and Exit.
        var memory = new MemorySource("rite paging tests");
        memory.Set(ResKey.Of("riteview", ResType.Are), Gff.Write(new GffStruct().SetString("Tag", "RITE").SetInt("Width", 1).SetInt("Height", 1), "ARE "));
        memory.Set(ResKey.Of("riteview", ResType.Git), Gff.Write(new GffStruct(), "GIT "));
        GffStruct Link(int i) => new GffStruct().SetDWord("Index", (uint)i).SetResRef("Active", "");
        GffStruct Reply(string text, string script) => new GffStruct().SetLocString("Text", new LocString(text)).SetResRef("Script", script);
        memory.Set(ResKey.Of(PrcRites.Base, ResType.Dlg), Gff.Write(new GffStruct()
            .SetList("StartingList", [Link(0)])
            .SetList("EntryList", [new GffStruct().SetLocString("Text", new LocString("Choose.")).SetList("RepliesList", [Link(0), Link(1), Link(2), Link(3), Link(4)])])
            .SetList("ReplyList", [Reply("slot 0", "dynconv_rep0_a"), Reply("slot 1", "dynconv_rep1_a"), Reply("Next", "dynconv_next_a"),
                Reply("Previous", "dynconv_prev_a"), Reply("Exit", "")]), "DLG "));
        var resources = new ResMan(TestData.Paths); resources.Add(memory); resources.AddBaseGame(includeUserOverride: false);
        var w = new World(resources);
        w.Register(w.Module); w.EnableScripts();
        var area = new AreaLoader(w).Load("riteview"); w.Areas.Add(area);
        void Script(string name, string source)
        {
            var bytes = NssCompiler.Compile(source, name, w.Scripts!.Definitions, _ => null, out var error);
            Assert.True(bytes != null, error); w.Scripts.Register(name, new NcsProgram(name, bytes!));
        }
        // What PRC8's GetChoice reads: ChoiceValues[slot + ChoiceOffset].
        for (int k = 0; k < 2; k++)
            Script("dynconv_rep" + k + "_a", "void main(){object p=GetPCSpeaker();SetLocalInt(p,\"picked\",GetLocalInt(p,\"ChoiceOffset\")+" + k + ");}");
        var (_, server) = LoopbackConnection.CreatePair();
        var pc = new Creature { Tag = "PC", Player = new PlayerSession { Connection = server } };
        w.AddToArea(pc, area, new Vector3(5, 5, 0), 0, exact: true);
        pc.Locals.Strings[PrcRites.ScriptLocal] = "shd_smith_craft";
        pc.Locals.Ints["ChoiceTokens"] = 26;                                      // prc_inc_array: the size + 1
        for (int i = 0; i < 25; i++) pc.Locals.Strings["ChoiceTokens_" + i] = "Weapon " + i;

        var convo = w.System<ConversationService>();
        DialogView? shown = null;
        convo.Show += (_, v) => shown = v;
        Assert.True(convo.Start(pc, pc, PrcRites.Base));
        var replies = PrcRites.Unpaged(convo, pc, shown!)!;
        Assert.Equal(26, replies.Count);                                          // every choice, then Exit; no Next or Previous
        Assert.Equal((PrcRites.AllChoices + 17, "Weapon 17"), replies[17]);
        Assert.Equal("Exit", replies[25].Text);

        Assert.True(PrcRites.Pick(convo, pc, PrcRites.AllChoices + 17));
        Assert.Equal(17, pc.Locals.Ints["picked"]);
        Assert.False(PrcRites.Pick(convo, pc, 0));                                 // a plain reply is the conversation's own

        // Not a rite: shown as PRC8 pages it.
        pc.Locals.Strings[PrcRites.ScriptLocal] = "prc_some_other_conv";
        Assert.True(convo.Start(pc, pc, PrcRites.Base));
        Assert.Null(PrcRites.Unpaged(convo, pc, shown!));
    }
}
