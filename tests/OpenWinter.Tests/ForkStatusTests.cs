using System.Text.Json;
using OpenWinter.Game;
using OpenWinter.Game.Nwnx;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Players;
using OpenWinter.Game.Requests;
using OpenWinter.Net;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>接口 247: a status row's text arguments, the object behind each line of a list, and a set target.</summary>
public class ForkStatusTests
{
    static List<JsonElement> Got(LoopbackConnection client) =>
        ModuleTransitionTests.Fixture.Drain(client).Select(x => new MessageReader(x)).Where(r => r.Type == MessageType.Notify)
            .Select(NotifyMessage.Read).Where(n => n.Kind == "status").Select(n => JsonDocument.Parse(n.Json).RootElement).ToList();

    static void Run(World w, double seconds) { for (int i = 0; i < (int)(seconds * 10); i++) w.Step(0.1f); }

    static int Call(World w, string function, params NwnxValue[] args)
    {
        var reg = w.System<NwnxRegistry>();
        foreach (var a in args) reg.Stack.Push(a);
        Assert.True(reg.Call("OpenWinter", function));
        return (int)reg.Stack.Pop()!.Value.Value!;
    }

    [DataFact]
    public void ARowCarriesItsArgumentsTheObjectsOfItsLinesAndItsTarget()
    {
        using var f = new ModuleTransitionTests.Fixture(); var (s, client) = f.Join("Alice");
        var w = f.Server.World; var pc = s.Creature!;
        var status = w.System<ForkStatus>();
        int dc = 17;
        status.Add((_, c) => c == pc
            ?
            [
                new StatusRow { Id = "class:x/check", Group = "class:x", Title = "Concentration check DC {0}", TitleArgs = [dc.ToString()], Value = "{0} from {1}", ValueArgs = ["3", "Bob"] },
                new StatusRow { Id = "class:x/thralls", Group = "class:x", Kind = StatusKind.List, Lines = ["Thrall A", "Thrall B", "None"], Objects = [pc.Id, 0] },
                new StatusRow { Id = "class:x/lend", Group = "class:x", Kind = StatusKind.Action, Feat = 12, Sub = 2, Arg = 5, TargetId = pc.Id },
                new StatusRow { Id = "class:x/area", Group = "class:x", Kind = StatusKind.Action, Feat = 13, At = [1.5f, 2f, 0.25f] },
            ]
            : []);
        Assert.True(ClientRequests.Handle(w, pc, "status", "{}"));
        var rows = Assert.Single(Got(client)).GetProperty("rows");
        Assert.Equal(4, rows.GetArrayLength());

        // The keys stay untouched; what fills them goes beside them.
        Assert.Equal("Concentration check DC {0}", rows[0].GetProperty("title").GetString());
        Assert.Equal(["17"], rows[0].GetProperty("titleArgs").EnumerateArray().Select(x => x.GetString()));
        Assert.Equal(["3", "Bob"], rows[0].GetProperty("valueArgs").EnumerateArray().Select(x => x.GetString()));
        Assert.Equal(0u, rows[0].GetProperty("targetId").GetUInt32());
        Assert.Equal(JsonValueKind.Null, rows[0].GetProperty("at").ValueKind);
        Assert.Empty(rows[0].GetProperty("objects").EnumerateArray());

        // A list's lines and their objects, one for one; the last line has none.
        Assert.Equal(3, rows[1].GetProperty("lines").GetArrayLength());
        Assert.Equal([pc.Id, 0u], rows[1].GetProperty("objects").EnumerateArray().Select(x => x.GetUInt32()));

        // A press aimed at one creature, and one aimed at a place.
        Assert.Equal(pc.Id, rows[2].GetProperty("targetId").GetUInt32());
        Assert.Equal(12, rows[2].GetProperty("feat").GetInt32());
        Assert.Equal([1.5f, 2f, 0.25f], rows[3].GetProperty("at").EnumerateArray().Select(x => x.GetSingle()));

        // An argument that changed is a change: the row goes out again.
        Run(w, 3);
        Assert.Empty(Got(client));
        dc = 19;
        Run(w, 1.5);
        Assert.Equal("19", Assert.Single(Got(client)).GetProperty("rows")[0].GetProperty("titleArgs")[0].GetString());
    }

    [DataFact]
    public void AScriptFillsARowsArgumentsAndAimsIt()
    {
        using var f = new ModuleTransitionTests.Fixture(); var (s, client) = f.Join("Alice");
        var w = f.Server.World; var pc = s.Creature!;
        var status = w.System<ForkStatus>();
        Assert.True(ClientRequests.Handle(w, pc, "status", "{}"));
        Got(client);

        // No such row yet.
        Assert.Equal(3, Call(w, "StatusArgs", NwnxValue.Object(pc.Id), NwnxValue.String("lend"), NwnxValue.String("1"), NwnxValue.String("")));
        Assert.Equal(3, Call(w, "StatusAim", NwnxValue.Object(pc.Id), NwnxValue.String("lend"), NwnxValue.Int(12), NwnxValue.Int(0), NwnxValue.Int(0), NwnxValue.Object(pc.Id)));
        Assert.Equal(2, Call(w, "StatusArgs", NwnxValue.Object(GameObject.InvalidId), NwnxValue.String("lend"), NwnxValue.String("1"), NwnxValue.String("")));

        status.Tell(pc, new StatusRow { Id = "lend", Title = "Lend {0} to {1}", Value = "{0} left" });
        Assert.Equal(1, Call(w, "StatusArgs", NwnxValue.Object(pc.Id), NwnxValue.String("lend"), NwnxValue.String("Empower|Bob"), NwnxValue.String("2")));
        Assert.Equal(1, Call(w, "StatusAim", NwnxValue.Object(pc.Id), NwnxValue.String("lend"), NwnxValue.Int(12), NwnxValue.Int(2), NwnxValue.Int(5), NwnxValue.Object(pc.Id)));
        var told = status.Told(pc, "lend")!;
        Assert.Equal(["Empower", "Bob"], told.TitleArgs);
        Assert.Equal(["2"], told.ValueArgs);
        Assert.Equal((StatusKind.Action, 12, 2, 5, pc.Id, 1), (told.Kind, told.Feat, told.Sub, told.Arg, told.TargetId, told.Target));

        Run(w, 0.5);
        var row = Got(client).Last().GetProperty("rows")[0];
        Assert.Equal("Lend {0} to {1}", row.GetProperty("title").GetString());
        Assert.Equal("Bob", row.GetProperty("titleArgs")[1].GetString());
        Assert.Equal(pc.Id, row.GetProperty("targetId").GetUInt32());

        // Aimed at nothing: the target goes.
        Assert.Equal(1, Call(w, "StatusAim", NwnxValue.Object(pc.Id), NwnxValue.String("lend"), NwnxValue.Int(12), NwnxValue.Int(0), NwnxValue.Int(0), NwnxValue.Object(GameObject.InvalidId)));
        Assert.Equal((0u, 0), (status.Told(pc, "lend")!.TargetId, status.Told(pc, "lend")!.Target));
    }
}
