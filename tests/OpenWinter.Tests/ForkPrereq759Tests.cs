using OpenWinter.Game.Progression;
using OpenWinter.Game.Rules;
using Xunit;

namespace OpenWinter.Tests;

public class ForkPrereq759Tests
{
    [DataFact]
    public void TheNewPrerequisiteKindsAreChecked()                                      // request 759
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (session, _) = f.Join("Applicant");
        var w = f.Server.World;
        var pc = session.Creature!;
        // a class of the game's own with a prerequisite table, its table replaced
        var classes = w.Resources.TwoDA("classes");
        int cls = Enumerable.Range(0, classes.RowCount).First(r => ProgressionRules.ClassExists(w, r) && ForkPnpClassTables.PreReqTable(w, r).Length > 0);
        ForkBeholderTests.Table(w, ForkPnpClassTables.PreReqTable(w, cls).ToLowerInvariant(),
            "  ReqType ReqParam1 ReqParam2\n0 SIZE 4 ****\n1 CASTERLEVEL 5 1\n2 NODEITY **** ****\n3 DARKVISION **** ****\n4 FLY **** ****\n5 NOTTYPE Dragon ****\n");
        pc.Size = 3; pc.Deity = "Pelor";
        var list = ProgressionRules.Prerequisites(w, pc, cls);
        Assert.False(list.Single(p => p.Type == "SIZE").Met);
        Assert.False(list.Single(p => p.Type == "NODEITY").Met);
        Assert.False(list.Single(p => p.Type == "FLY").Met);
        Assert.False(list.Single(p => p.Type == "CASTERLEVEL").Met);
        Assert.True(list.Single(p => p.Type == "NOTTYPE").Met);
        pc.Size = 4; pc.Deity = "";
        list = ProgressionRules.Prerequisites(w, pc, cls);
        Assert.True(list.Single(p => p.Type == "SIZE").Met);
        Assert.True(list.Single(p => p.Type == "NODEITY").Met);
    }
}
