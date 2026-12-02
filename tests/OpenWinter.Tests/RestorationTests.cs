using OpenWinter.Game.Progression;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>The gold "fully / mostly restored" tags in character creation, keyed by 2da label.</summary>
public class RestorationTests
{
    [Fact]
    public void LabelsAreMatchedWithoutCaseAndUnknownOnesAreUntagged()
    {
        Assert.Equal(Restoration.Level.Full, Restoration.OfClass("dervish"));
        Assert.Equal(Restoration.Level.Most, Restoration.OfClass(" DarkwoodStalker "));
        Assert.Equal(Restoration.Level.Most, Restoration.OfClass("Soulbow"));
        Assert.Equal(Restoration.Level.Full, Restoration.OfClass("Spellthief"));
        Assert.Equal(Restoration.Level.None, Restoration.OfClass("Fighter"));
        Assert.Equal(Restoration.Level.Full, Restoration.OfRace("Aquatic_Dwarf"));
        Assert.Equal(Restoration.Level.Full, Restoration.OfRace("Lightfoot_Halfling"));
        Assert.Equal(Restoration.Level.Most, Restoration.OfRace("illumian"));
        Assert.Equal(Restoration.Level.None, Restoration.OfRace(""));
    }
}
