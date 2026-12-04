using System.Text;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Progression;
using OpenWinter.Game.Rules;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>
/// Request 400: under the classic rules character creation lists PRC8's templates.2da, records the chosen rows in
/// OW_PRC_TEMPLATE and never touches fork_template. Laying them on (ApplyTemplateToObject, PRC's scripts) needs the PRC
/// module and is not run here.
/// </summary>
public class ForkPrcTemplateTests
{
    const int Human = 6, Fighter = 4;

    // PRC8 rows: Celestial has strrefs, Vampire has no MaintainScript and an LA of ****, row 3 is an acquired lich-like one
    const string Prc =
        "2DA V2.0\n\n   Label Name Description LA Type TestScript SetupScript MaintainScript\n" +
        "0 Fiendish 6717 16847223 2 1 tmp_t_fiend **** tmp_m_fiend\n" +
        "1 Celestial 6716 16847220 2 1 tmp_t_celest **** tmp_m_celest\n" +
        "2 LycanNatBear **** **** **** 1 **** **** ****\n" +
        "3 Lich **** **** 4 2 tmp_t_lich **** tmp_m_lich\n" +
        "4 Vampire **** **** **** **** **** **** ****\n";

    static World Make(bool classic)
    {
        var rm = new ResMan(TestData.Paths);
        rm.AddBaseGame(includeUserOverride: false);
        var w = new World(rm);
        var src = new MemorySource("prc templates 400");
        src.Set(ResKey.Of("templates", ResType.TwoDA), Encoding.Latin1.GetBytes(Prc));
        w.Resources.AddFirst(src); w.Resources.ClearCaches();
        if (classic) w.Module.Locals.Ints[OpenWinter.Game.Skills.SkillSystem.ClassicRulesVariable] = 1;
        return w;
    }

    static System.Text.Json.JsonElement Templates(World w)
    {
        var doc = System.Text.Json.JsonDocument.Parse(System.Text.Json.JsonSerializer.Serialize(ChargenData.Static(w)));
        return doc.RootElement.GetProperty("templates").Clone();
    }

    [DataFact]
    public void ClassicListsThePrcRowsThatHaveAMaintainScript()
    {
        var w = Make(classic: true);
        var list = Templates(w).EnumerateArray().ToList();
        Assert.Equal(new[] { 0, 1, 3 }, list.Select(t => t.GetProperty("row").GetInt32()).ToArray());   // no LycanNatBear, no Vampire
        var cel = list[1];
        Assert.Equal("1", cel.GetProperty("label").GetString());
        Assert.Equal("Celestial", cel.GetProperty("prcLabel").GetString());
        Assert.Equal(2, cel.GetProperty("la").GetInt32());
        Assert.Equal(1, cel.GetProperty("kind").GetInt32());
        Assert.True(cel.GetProperty("prc").GetBoolean());
        Assert.Equal("Lich", list[2].GetProperty("name").GetString());      // no Name strref: the label
        Assert.Equal(2, list[2].GetProperty("kind").GetInt32());
    }

    [DataFact]
    public void PnpNeverListsPrcTemplates()
    {
        var w = Make(classic: false);
        Assert.DoesNotContain(Templates(w).EnumerateArray(), t => t.TryGetProperty("prc", out _));
    }

    [DataFact]
    public void ClassicCreationRecordsTheChosenRowsAndLeavesForkTemplatesAlone()
    {
        var w = Make(classic: true);
        var n = ProgressionTests.Spec(w, Human, Fighter);
        n.Templates.Add("1");                       // Celestial, by row
        var r = CharacterFactory.Build(w, n);
        Assert.True(r.Ok, string.Join("; ", r.Errors));
        var c = w.Creatures.FromTemplate(r.Bic!);
        Assert.Equal("1", c.Locals.Strings[ForkTemplates.PrcPendingLocal]);
        Assert.False(c.Locals.Strings.ContainsKey(ForkTemplates.ListLocal));          // fork_template's OW_TEMPLATES stays empty
        Assert.False(c.Locals.Strings.ContainsKey(ForkTemplates.PrcPendingLocal + "x"));
    }

    [DataFact]
    public void ClassicCreationRefusesARowPrcDoesNotList()
    {
        var w = Make(classic: true);
        var n = ProgressionTests.Spec(w, Human, Fighter);
        n.Templates.Add("2");                       // LycanNatBear: no MaintainScript
        Assert.Contains(CharacterFactory.Build(w, n).Errors, e => e.Code == "template");
        n.Templates.Clear(); n.Templates.Add("Celestial"); n.Templates.Add("1");           // by Label, and the same row twice
        Assert.Contains(CharacterFactory.Build(w, n).Errors, e => e.Code == "template");
    }

    [DataFact]
    public void TheRowsStayUntilPrcIsReadyAndTheScriptExists()
    {
        var w = Make(classic: true);
        var n = ProgressionTests.Spec(w, Human, Fighter);
        n.Templates.Add("0");
        var c = w.Creatures.FromTemplate(CharacterFactory.Build(w, n).Bic!);
        ForkTemplates.LayPrc(w, c);                  // the test module has no ow_prc_templ: nothing runs, the list stays
        Assert.Equal("0", c.Locals.Strings[ForkTemplates.PrcPendingLocal]);
    }
}
