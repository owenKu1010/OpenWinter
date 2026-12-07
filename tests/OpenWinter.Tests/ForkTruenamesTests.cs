using OpenWinter.Game.Rules;
using OpenWinter.Game.Spells;
using Xunit;
using Lexicon = OpenWinter.Game.Rules.ForkTruenames.Lexicon;
using Mode = OpenWinter.Game.Rules.ForkShadowcasting.Mode;
using Tier = OpenWinter.Game.Rules.ForkShadowcasting.Tier;

namespace OpenWinter.Tests;

/// <summary>The numbers of the engine's truename and shadow magic, checked against Tome of Magic tables 3-1 and 4-1 and chapters 2–3.</summary>
public class ForkTruenamesTests
{
    [Fact]
    public void Truespeak_dcs_follow_the_book()
    {
        Assert.Equal(15, ForkTruenames.CreatureDc(0));
        Assert.Equal(35, ForkTruenames.CreatureDc(10));
        Assert.Equal(15 + 2 * 7 + 2, ForkTruenames.SelfDc(7));
        Assert.Equal(15, ForkTruenames.ObjectDc(0));
        Assert.Equal(39, ForkTruenames.ObjectDc(12));
        Assert.Equal(30, ForkTruenames.PlaceDc(1));
        Assert.Equal(45, ForkTruenames.PlaceDc(3, magicalArea: true));
    }

    [Fact]
    public void Speak_unto_the_masses_matches_the_books_fire_giants()
    {
        // ToM p.201: four fire giants (CR 10): 15 + 20 + 6 = 41.
        Assert.Equal(41, ForkTruenames.MassDc([10, 10, 10, 10]));
        // Then a marut (CR 15) with the Law of Resistance from that success: 15 + 30 + 2 = 47.
        Assert.Equal(47, ForkTruenames.CheckDc(ForkTruenames.CreatureDc(15), successesToday: 1));
    }

    [Fact]
    public void Check_dc_adds_resistance_and_spell_level()
    {
        Assert.Equal(25 + 4 + 5 + 8, ForkTruenames.CheckDc(25, successesToday: 2, ignoreResistance: true, raisedLevels: 2));
    }

    [Theory]
    [InlineData(1, 3, 13)] [InlineData(5, 3, 15)] [InlineData(20, 5, 25)]
    public void Utterance_save_dc_is_half_level_plus_charisma(int level, int cha, int dc) => Assert.Equal(dc, ForkTruenames.SaveDc(level, cha));

    [Theory]
    [InlineData(1, 1, 0, 0, 1, 0, 0)]
    [InlineData(4, 4, 1, 0, 2, 1, 0)]
    [InlineData(8, 8, 2, 1, 3, 2, 1)]
    [InlineData(12, 12, 3, 2, 4, 3, 2)]
    [InlineData(18, 18, 4, 3, 6, 4, 3)]
    [InlineData(20, 20, 5, 4, 6, 5, 4)]
    public void Table_3_1(int level, int mind, int tool, int map, int mindMax, int toolMax, int mapMax)
    {
        Assert.Equal(mind, ForkTruenames.KnownAt(level, Lexicon.EvolvingMind));
        Assert.Equal(tool, ForkTruenames.KnownAt(level, Lexicon.CraftedTool));
        Assert.Equal(map, ForkTruenames.KnownAt(level, Lexicon.PerfectedMap));
        Assert.Equal(mindMax, ForkTruenames.MaxLevelAt(level, Lexicon.EvolvingMind));
        Assert.Equal(toolMax, ForkTruenames.MaxLevelAt(level, Lexicon.CraftedTool));
        Assert.Equal(mapMax, ForkTruenames.MaxLevelAt(level, Lexicon.PerfectedMap));
    }

    [Fact]
    public void Truenamer_features_by_level()
    {
        Assert.Equal(0, ForkTruenames.KnowledgeFocusCount(1));
        Assert.Equal(4, ForkTruenames.KnowledgeFocusCount(14));
        Assert.Equal(1, ForkTruenames.RecitationFeats(8));
        Assert.Equal(2, ForkTruenames.RecitationFeats(15));
        Assert.True(ForkTruenames.SequenceAllows(false));
        Assert.False(ForkTruenames.SequenceAllows(true));
    }

    [Theory]
    [InlineData(1, 1, Mode.Arcane)] [InlineData(6, 3, Mode.Arcane)] [InlineData(7, 1, Mode.SpellLike)] [InlineData(7, 4, Mode.Arcane)]
    [InlineData(13, 2, Mode.Supernatural)] [InlineData(13, 5, Mode.SpellLike)] [InlineData(13, 7, Mode.Arcane)] [InlineData(20, 9, Mode.Arcane)]
    [InlineData(1, 0, Mode.Supernatural)]
    public void Mystery_mode_by_tier(int level, int mysteryLevel, Mode mode) => Assert.Equal(mode, ForkShadowcasting.ModeOf(level, mysteryLevel));

    [Fact]
    public void Uses_per_day_by_mode()
    {
        Assert.Equal(1, ForkShadowcasting.UsesPerDay(Mode.Arcane));
        Assert.Equal(2, ForkShadowcasting.UsesPerDay(Mode.SpellLike));
        Assert.Equal(3, ForkShadowcasting.UsesPerDay(Mode.Supernatural));
    }

    [Theory]
    // Table 2-2 uses a day of each mystery by level (ToM p.110; 3R calls it table 4-1): rows 1, 3, 5, 7, 9, 11, 13, 15, 17, 20.
    [InlineData(1, "100000000")] [InlineData(2, "100000000")] [InlineData(3, "110000000")] [InlineData(5, "111000000")]
    [InlineData(7, "222100000")] [InlineData(9, "222110000")] [InlineData(11, "222111000")] [InlineData(13, "333222100")]
    [InlineData(15, "333222110")] [InlineData(17, "333222111")] [InlineData(20, "333222111")]
    public void Table_2_2_uses_per_day(int level, string row)
    {
        for (int m = 1; m <= 9; m++) Assert.Equal(row[m - 1] - '0', ForkShadowcasting.UsesAt(level, m));
    }

    [Fact]
    public void Shadowcaster_counts_and_dcs()
    {
        Assert.Equal(3, ForkShadowcasting.FundamentalsAt(1));
        Assert.Equal(4, ForkShadowcasting.FundamentalsAt(4));
        Assert.Equal(8, ForkShadowcasting.FundamentalsAt(20));
        Assert.Equal(3, ForkShadowcasting.FundamentalUses(13));
        Assert.Equal(int.MaxValue, ForkShadowcasting.FundamentalUses(14));
        Assert.Equal(13, ForkShadowcasting.FundamentalDc(3));
        Assert.Equal(17, ForkShadowcasting.SaveDc(4, 3));
        Assert.Equal(15, ForkShadowcasting.MinIntelligence(5));
        Assert.Equal(Tier.Initiate, ForkShadowcasting.MaxTier(7));
        Assert.Equal(30, ForkShadowcasting.DarkvisionFeet(3));
        Assert.Equal(60, ForkShadowcasting.DarkvisionFeet(11));
        Assert.Equal(2, ForkShadowcasting.BonusFeats(4, 4));
        Assert.Equal(0, ForkShadowcasting.BonusFeats(1, 2));
    }

    [Fact]
    public void Path_rule_for_learning()
    {
        // The first of any open tier's path at once (an initiate path at 7th with no 3rd-level mystery).
        Assert.True(ForkShadowcasting.CanLearn(7, 4, 1, false, 0));
        Assert.False(ForkShadowcasting.CanLearn(8, 5, 1, false, 0));   // 5th-level mysteries open at 9th
        Assert.Equal(9, ForkShadowcasting.MaxMysteryLevel(17));
        Assert.Equal(1, ForkShadowcasting.MaxMysteryLevel(2));
        Assert.False(ForkShadowcasting.CanLearn(6, 4, 1, false, 0));
        // ToM's example: Shadow's council (2nd) needs two 1st-level mysteries, one the path's first.
        Assert.True(ForkShadowcasting.CanLearn(3, 2, 2, true, 2));
        Assert.False(ForkShadowcasting.CanLearn(3, 2, 2, true, 1));
        Assert.False(ForkShadowcasting.CanLearn(3, 2, 2, false, 2));
    }

    [Fact]
    public void Effect_cells_parse_or_refuse()
    {
        Assert.True(ForkUtterEffects.Parse("removefear;immune:fear", out var parts));
        Assert.Equal(2, parts.Count);
        Assert.True(ForkUtterEffects.Parse("resist:fire:10", out _));
        Assert.False(ForkUtterEffects.Parse("resist:fire", out _));
        Assert.True(ForkUtterEffects.Parse("acarmor:3;acshield:3;temphp:5H:75;cl:-2;freedom;hold;sanctuary", out var more));
        Assert.Equal(7, more.Count);
        Assert.False(ForkUtterEffects.Parse("pull:40", out _));   // not known: the row goes to PRC8's script
        Assert.False(ForkUtterEffects.Parse("", out _));
        Assert.Equal(16, ForkUtterEffects.Number("11+L", 5));
        Assert.Equal(-3, ForkUtterEffects.Number("2-L", 5));
        Assert.Equal((4, 6, 2), ForkUtterEffects.Dice("4d6x2"));
        Assert.Equal((3, 1, 1), ForkUtterEffects.Dice("3"));
        Assert.Equal(NwRules.SaveTypeFear, ForkUtterEffects.SaveTypeOf(parts.Append(new("frighten", "", ""))));
        Assert.Equal(NativeSpell.Will, ForkUtterEffects.SaveOf("will"));
    }

    [Fact]
    public void Mystery_durations_and_uses()
    {
        Assert.Equal(70, ForkUtterEffects.Number("10L", 7));
        Assert.Equal(3, ForkUtterEffects.Number("L/2", 7));
        Assert.Equal(1, ForkShadowcastingCast.UsesPerDay(5, 2));
        Assert.Equal(4, ForkShadowcastingCast.UsesPerDay(7, 1, timesKnown: 2));
        Assert.Equal(0, ForkShadowcastingCast.UsesPerDay(6, 4));   // not open yet
        Assert.Equal(3, ForkShadowcastingCast.UsesPerDay(3, 0));   // a fundamental
        Assert.Equal(int.MaxValue, ForkShadowcastingCast.UsesPerDay(14, 0));
    }
}
