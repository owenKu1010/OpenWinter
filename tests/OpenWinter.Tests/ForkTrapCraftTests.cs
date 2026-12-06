using System.Text.Json;
using OpenWinter.Game;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Requests;
using OpenWinter.Game.Skills;
using OpenWinter.Net;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Request 500: the trap-making list and the making (Craft Trap, the original's 40 kits).</summary>
public class ForkTrapCraftTests
{
    static int Count(World w, Creature c, string tag) => ForkTrapCraft.Have(w, c, tag);

    static void Strip(World w, Creature c)
    {
        foreach (var e in ForkTrapCraft.Entries(w))
            foreach (var item in w.Inventory.Items(c).Where(i => i.Tag.Equals(e.Component, StringComparison.OrdinalIgnoreCase)).ToList()) w.Inventory.DestroyItem(item);
    }

    [DataFact]
    public void TheListHoldsTheOriginalsFortyKitsAndGreysOutWhatCannotBeMade()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var w = f.Server.World;
        var (session, _) = f.Join("Trapper");
        var pc = session.Creature!;
        Strip(w, pc);
        pc.Skills[SkillIds.CraftTrap] = 0;

        var entries = ForkTrapCraft.Entries(w);
        Assert.Equal(40, entries.Count);
        Assert.Equal(40, entries.Select(e => e.Id).Distinct().Count());
        var spike = entries.Single(e => e.Id == "spike_minor");
        Assert.Equal((5, 1, "X1_WMGRENADE003", "nw_it_trap001"), (spike.Dc, spike.Count, spike.Component, spike.Kit));
        var gas = entries.Single(e => e.Id == "gas_deadly");
        Assert.Equal((45, 7, "nw_it_trap028"), (gas.Dc, gas.Count, gas.Kit));
        Assert.Equal(new[] { 1, 3, 5, 7 }, entries.Where(e => e.Type == "acid").Select(e => e.Count));
        Assert.Equal(new[] { 15, 25, 30, 35 }, entries.Where(e => e.Type == "acid").Select(e => e.Dc));

        // no skill: every trap says so, whatever is in the pack
        w.Inventory.CreateOn("x1_wmgrenade002", pc, 7, "");
        var json = JsonSerializer.SerializeToElement(ForkTrapCraft.Listing(w, pc));
        Assert.Equal(40, json.GetProperty("traps").GetArrayLength());
        Assert.All(json.GetProperty("traps").EnumerateArray(), t => Assert.Equal("no-skill", t.GetProperty("why").GetString()));
        Assert.False(json.GetProperty("usable").GetBoolean());

        // with the skill: only the missing components hold a trap back
        pc.Skills[SkillIds.CraftTrap] = 12;
        json = JsonSerializer.SerializeToElement(ForkTrapCraft.Listing(w, pc));
        var fire = json.GetProperty("traps").EnumerateArray().Where(t => t.GetProperty("type").GetString() == "fire").ToList();
        Assert.Equal(new[] { "", "", "", "" }, fire.Select(t => t.GetProperty("why").GetString()));      // 7 alchemist's fire: all four
        var tangle = json.GetProperty("traps").EnumerateArray().First(t => t.GetProperty("id").GetString() == "tangle_minor");
        Assert.Equal("components", tangle.GetProperty("why").GetString());
        Assert.False(tangle.GetProperty("can").GetBoolean());
        var c0 = tangle.GetProperty("components")[0];
        Assert.Equal((1, 0, "x1_wmgrenade006"), (c0.GetProperty("need").GetInt32(), c0.GetProperty("have").GetInt32(), c0.GetProperty("resref").GetString()));
        Assert.True(c0.GetProperty("name").GetString()!.Length > 0);
        Assert.True(fire[0].GetProperty("name").GetString()!.Length > 0);

        // odds: d20 + modifier against the DC, 100 when taking 10 already does it
        int mod = json.GetProperty("modifier").GetInt32();
        Assert.Equal(12, json.GetProperty("ranks").GetInt32());
        var deadly = fire[3];
        Assert.Equal(Math.Clamp((mod + 21 - 35) * 5, 0, 100), deadly.GetProperty("chance").GetInt32());
        Assert.Equal((100 - deadly.GetProperty("chance").GetInt32()) / 10, deadly.GetProperty("critFail").GetInt32());
        pc.Skills[SkillIds.CraftTrap] = 40;
        Assert.Equal(0, ForkTrapCraft.Chance(w, pc, 500));
        Assert.Equal(100, ForkTrapCraft.Chance(w, pc, 20));                    // a +40 modifier leaves nothing to chance
    }

    [DataFact]
    public void MakingRollsTakesTheComponentsAndGivesTheKit()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var w = f.Server.World;
        var (session, _) = f.Join("Trapper");
        var pc = session.Creature!;
        Strip(w, pc);
        pc.Skills[SkillIds.CraftTrap] = 10;
        var skills = w.System<SkillSystem>();
        w.Inventory.CreateOn("x1_wmgrenade002", pc, 5, "");

        Assert.Equal("no-such-trap", ForkTrapCraft.Make(w, pc, "nothing").Why);
        Assert.Equal("components", ForkTrapCraft.Make(w, pc, "tangle_minor").Why);
        Assert.Equal(5, Count(w, pc, "X1_WMGRENADE002"));                      // a refusal costs nothing

        // success: the kit, three of the five components
        skills.Dice = _ => 20;
        var made = ForkTrapCraft.Make(w, pc, "fire_average");
        Assert.True(made.Ok);
        Assert.False(made.CritFail);
        Assert.Equal("nw_it_trap018", made.Item);
        Assert.Equal(2, Count(w, pc, "X1_WMGRENADE002"));
        Assert.Equal(1, w.Inventory.Items(pc).Count(i => i.Tag.Equals("NW_IT_TRAP018", StringComparison.OrdinalIgnoreCase)));

        // failure, nine times in ten the components stay
        skills.Dice = _ => 1;
        ForkTrapCraft.Percent = () => 89;
        try
        {
            made = ForkTrapCraft.Make(w, pc, "fire_minor");
            Assert.False(made.Ok);
            Assert.False(made.CritFail);
            Assert.Equal("", made.Item);
            Assert.Equal(2, Count(w, pc, "X1_WMGRENADE002"));
            // and the tenth time they are gone, with no kit
            ForkTrapCraft.Percent = () => 90;
            made = ForkTrapCraft.Make(w, pc, "fire_minor");
            Assert.False(made.Ok);
            Assert.True(made.CritFail);
            Assert.Equal("", made.Item);
            Assert.Equal(1, Count(w, pc, "X1_WMGRENADE002"));
        }
        finally { ForkTrapCraft.Percent = () => Random.Shared.Next(100); }
        Assert.Equal(1, w.Inventory.Items(pc).Count(i => i.Tag.Equals("NW_IT_TRAP018", StringComparison.OrdinalIgnoreCase)));

        // components kept in several stacks are used up one stack after another
        w.Inventory.CreateOn("x1_wmgrenade003", pc, 2, "");
        pc.Skills[SkillIds.CraftTrap] = 0;
        Assert.Equal("no-skill", ForkTrapCraft.Make(w, pc, "spike_minor").Why);
        Assert.Equal(2, Count(w, pc, "X1_WMGRENADE003"));
    }

    [DataFact]
    public void TheRequestsAnswerWithTheTrapCraftNotice()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var w = f.Server.World;
        var (session, client) = f.Join("Trapper");
        var pc = session.Creature!;
        Strip(w, pc);
        pc.Skills[SkillIds.CraftTrap] = 10;
        w.Inventory.CreateOn("x1_wmgrenade002", pc, 1, "");
        w.System<SkillSystem>().Dice = _ => 20;

        static List<JsonElement> Notices(LoopbackConnection client)
        {
            var list = new List<JsonElement>();
            while (client.TryReceive(out var m))
            {
                var r = new MessageReader(m);
                if (r.Type != MessageType.Notify) continue;
                var n = NotifyMessage.Read(r);
                if (n.Kind == "trap-craft") list.Add(JsonDocument.Parse(n.Json).RootElement);
            }
            return list;
        }

        client.Send(new ClientRequestMessage { Kind = "trap-craft-list", Json = "{}" }.Write());
        f.Server.Tick(1f / 30);
        var listed = Assert.Single(Notices(client));
        Assert.Equal(22, listed.GetProperty("skill").GetInt32());
        Assert.Equal(40, listed.GetProperty("traps").GetArrayLength());
        Assert.Equal(JsonValueKind.Null, listed.GetProperty("result").ValueKind);

        client.Send(new ClientRequestMessage { Kind = "trap-craft", Json = "{\"id\":\"fire_minor\"}" }.Write());
        f.Server.Tick(1f / 30);
        var done = Assert.Single(Notices(client));
        var result = done.GetProperty("result");
        Assert.True(result.GetProperty("ok").GetBoolean());
        Assert.Equal("fire_minor", result.GetProperty("id").GetString());
        Assert.Equal("nw_it_trap017", result.GetProperty("item").GetString());
        Assert.False(result.GetProperty("critFail").GetBoolean());
        var fireMinor = done.GetProperty("traps").EnumerateArray().First(t => t.GetProperty("id").GetString() == "fire_minor");
        Assert.Equal(0, fireMinor.GetProperty("components")[0].GetProperty("have").GetInt32());   // the list is the updated one
        Assert.Equal("components", fireMinor.GetProperty("why").GetString());
        Assert.Contains("trap-craft", ClientRequests.ActsAtOnce);
        Assert.DoesNotContain("trap-craft-list", ClientRequests.ActsAtOnce);
    }
}
