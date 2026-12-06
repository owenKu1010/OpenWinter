using System.Text;
using System.Text.Json;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Progression;
using Xunit;

namespace OpenWinter.Tests;

public sealed class ChargenPortraitTests
{
    /// <summary>
    /// A server that leaves only races without portraits of their own playable (an NWSync world with nothing but
    /// drow: every face belongs to a race it switched off) still gets a list; it used to be empty, and the portrait
    /// step waited for one for good.
    /// </summary>
    [Fact]
    public void ARaceWithNoPortraitsOnAServerWithoutOtherPlayableRacesStillGetsFaces()
    {
        var resources = new ResMan(TestData.Paths);
        var tables = new MemorySource("tables");
        tables.Set(ResKey.Of("racialtypes", ResType.TwoDA), Encoding.UTF8.GetBytes(
            "2DA V2.0\n\nLabel PlayerRace\n0 Dwarf 0\n1 Elf 0\n2 Drow 1\n3 Duergar 1\n"));
        tables.Set(ResKey.Of("portraits", ResType.TwoDA), Encoding.UTF8.GetBytes(
            "2DA V2.0\n\nBaseResRef Sex Race InanimateType Plot LowGore\n0 dw_m_01_ 0 0 **** 0 ****\n1 el_f_01_ 1 1 **** 0 ****\n" +
            "2 el_m_01_ 0 1 **** 0 ****\n3 chest_ 0 0 1 0 ****\n4 du_m_01_ 0 3 **** 0 ****\n"));
        resources.Add(tables);
        var w = new World(resources);

        string[] Faces(int race, int gender) => JsonSerializer.SerializeToElement(ChargenData.Portraits(w, race, gender))
            .GetProperty("portraits").EnumerateArray().Select(p => p.GetProperty("resref").GetString()!).ToArray();

        // Nothing of its own, and the one other playable race has no woman's face: every woman's face there is.
        Assert.Equal(["po_el_f_01_"], Faces(2, 1));
        // While another playable race has faces, those are the list, as before.
        Assert.Equal(["po_du_m_01_"], Faces(2, 0));
        Assert.Equal(["po_du_m_01_"], Faces(3, 0));
    }
}
