using OpenWinter.Game;
using OpenWinter.Game.Players;
using OpenWinter.Game.Requests;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Request 618: the client opens PRC's rune scribe and binder windows by name; nothing else runs.</summary>
public class PrcWindowRequestTests
{
    [DataFact]
    public void OnlyTheNamedWindowsRunAndTheRuneScribeSessionIsClearedFirst()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var pc = f.Join("Scribe").Item1.Creature!;
        var w = f.Server.World;
        w.EnableScripts();
        ForkCombatApiTests.Script(w, "prc_nui_rb_view", "void main() { SetLocalInt(OBJECT_SELF, \"rb\", 10 + GetLocalInt(OBJECT_SELF, \"PRC_RuneScribe_ActiveSession\")); }");
        ForkCombatApiTests.Script(w, "prc_nui_bnd_open", "void main() { SetLocalInt(OBJECT_SELF, \"bnd\", 1); }");
        ForkCombatApiTests.Script(w, "evil_script", "void main() { SetLocalInt(OBJECT_SELF, \"evil\", 1); }");

        pc.Locals.Ints[PrcWindowRequest.RuneScribeSession] = 5;
        Assert.True(ClientRequests.Handle(w, pc, "prc-window", "{\"name\":\"runescar\"}"));
        Assert.Equal(10, pc.Locals.Ints["rb"]);                                          // the old session was dropped first
        Assert.True(ClientRequests.Handle(w, pc, "prc-window", "{\"name\":\"binder\"}"));
        Assert.Equal(1, pc.Locals.Ints["bnd"]);
        ClientRequests.Handle(w, pc, "prc-window", "{\"name\":\"evil_script\"}");
        ClientRequests.Handle(w, pc, "prc-window", "{\"name\":\"prc_nui_bnd_open\"}");   // a script name is not a window name
        Assert.False(pc.Locals.Ints.ContainsKey("evil"));
        pc.Locals.Ints.Remove("bnd");
        ClientRequests.Handle(w, pc, "prc-window", "{\"name\":\"prc_nui_bnd_open\"}");
        Assert.False(pc.Locals.Ints.ContainsKey("bnd"));
    }
}
