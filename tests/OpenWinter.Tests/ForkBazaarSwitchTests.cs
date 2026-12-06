using System.Text.Json;
using OpenWinter.Aurora.Formats;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game.Inventory;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Requests;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Request 482: the switches a player ticks in the bazaar (fork_bazaar_switch.2da, the request bazaar-switch, switches in store-open).</summary>
public class ForkBazaarSwitchTests
{
    static ForkManeuversTests.Scene Setup(string? switchTable = null)
    {
        var s = new ForkManeuversTests.Scene();
        var source = new MemorySource("bazaar switch");
        source.Set(ResKey.Of(ForkBazaar.Table, ResType.TwoDA), System.Text.Encoding.ASCII.GetBytes(
            "2DA V2.0\r\n\r\n   ResRef Shelf Price Source Rules MinLevel Switch\r\n" +
            "0  @pouch SYSTEM 7 Test **** **** ****\r\n" +
            "1  @unholy WEAPON 9 Tech **** **** OW_BAZAAR_TECH\r\n"));
        if (switchTable != null) source.Set(ResKey.Of(ForkBazaarSwitch.Table, ResType.TwoDA), System.Text.Encoding.ASCII.GetBytes(switchTable));
        s.W.Resources.AddFirst(source); s.W.Resources.ClearCaches();
        return s;
    }

    static JsonElement View(ForkManeuversTests.Scene s) =>
        JsonSerializer.SerializeToElement(s.W.Inventory.StoreView(ForkBazaar.Of(s.W)!, s.Pc));

    static void Ask(ForkManeuversTests.Scene s, string name, bool on) =>
        ClientRequests.Handle(s.W, s.Pc, "bazaar-switch", JsonSerializer.Serialize(new { name, on }));

    [DataFact]
    public void TheTechWeaponsAreNotOfferedUntilThePlayerTicksTheBuiltInSwitch()
    {
        using var s = Setup();
        var view = View(s);
        Assert.Single(view.GetProperty("items").EnumerateArray());                  // off by default
        var sw = Assert.Single(view.GetProperty("switches").EnumerateArray());
        Assert.Equal("OW_BAZAAR_TECH", sw.GetProperty("name").GetString());
        Assert.False(sw.GetProperty("on").GetBoolean());
        Assert.True(sw.GetProperty("canSet").GetBoolean());
        Assert.False(string.IsNullOrEmpty(sw.GetProperty("label").GetString()));

        Ask(s, "OW_BAZAAR_TECH", true);
        Assert.Equal(1, s.W.Module.Locals.Ints["OW_BAZAAR_TECH"]);                  // a module integer: the save carries it
        Assert.Equal(2, View(s).GetProperty("items").GetArrayLength());
        Assert.True(View(s).GetProperty("switches")[0].GetProperty("on").GetBoolean());
        Ask(s, "OW_BAZAAR_TECH", false);
        Assert.Single(View(s).GetProperty("items").EnumerateArray());
    }

    [DataFact]
    public void ANameThatIsNotInTheTableIsRefusedAndTheTablesDefaultHoldsUntilItIsSet()
    {
        using var s = Setup("2DA V2.0\r\n\r\n   Name Label Default\r\n0  OW_BAZAAR_TECH Tech 1\r\n1  OW_OTHER Other 0\r\n");
        Assert.Equal(2, View(s).GetProperty("items").GetArrayLength());             // Default 1 and never set: on
        Assert.Equal(2, View(s).GetProperty("switches").GetArrayLength());
        Ask(s, "OW_NOT_LISTED", true);
        Assert.False(s.W.Module.Locals.Ints.ContainsKey("OW_NOT_LISTED"));          // only what the table lists can be changed
        Ask(s, "OW_BAZAAR_TECH", false);
        Assert.Single(View(s).GetProperty("items").EnumerateArray());              // set off: it stays off whatever the Default
    }

    [DataFact]
    public void OnlyTheHostMayTickAmongSeveralPlayers()
    {
        using var s = Setup();
        var (other, _) = s.F.Join("Cleric");
        var guest = other.Creature!;
        var asGuest = JsonSerializer.SerializeToElement(s.W.Inventory.StoreView(ForkBazaar.Of(s.W)!, guest));
        Assert.False(asGuest.GetProperty("switches")[0].GetProperty("canSet").GetBoolean());
        ClientRequests.Handle(s.W, guest, "bazaar-switch", JsonSerializer.Serialize(new { name = "OW_BAZAAR_TECH", on = true }));
        Assert.False(s.W.Module.Locals.Ints.ContainsKey("OW_BAZAAR_TECH"));          // refused
    }
}
