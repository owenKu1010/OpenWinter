using OpenWinter.Aurora.Resources;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>A repository module's Chinese name and description, from the translated copy in the modules folder.</summary>
public class NwSyncLocalTests
{
    static readonly NwSyncLocal.Local[] Locals =
    [
        new("Shadowlords 1 - The Message [PRC8][CN]", "暗影领主 1 - 讯息", "暗影领主第一部：讯息"),
        new("Shadowlords 2 - Hills Edge [PRC8][CN]", "暗影领主 2 - 山丘边缘", "暗影领主第二部"),
        new("Prophet - CH0 - It Cannot Be Denied [PRC8][CN]", "Prophet - Prologue PRC8CN", "《先知》——序章——不可违逆\n\n作者：Baldecaran"),
        new("Prophet - CH1 - By the Will of Kings and Mortals [PRC8][CN]", "Prophet - Chapter I PRC8CN", "《先知》——第一章——凭君王与凡人之志\n\n本模组"),
        new("The Aielund Saga Act I - Nature Abhors a Vacuum [PRC8]", "Nature Abhors a Vacuum [PRC8]", "艾露恩传奇 - 第一幕：自然厌恶真空 [PRC8]\n\n初始"),
        new("Honor Among Thieves CN", "盗亦有道", "《盗亦有道》 (Honor Among Thieves)"),
        new("Kingmaker [PRC8]", "Neverwinter Nights - Kingmaker", "The BioWare Community Live Team presents"),
    ];

    [Theory]
    [InlineData("The Message", "Shadowlords", "暗影领主 1 - 讯息")]
    [InlineData("Hill's Edge", "Shadowlords", "暗影领主 2 - 山丘边缘")]
    [InlineData("Prophet - Prologue", "Prophet", "《先知》——序章——不可违逆")]
    [InlineData("Prophet - Chapter 1", "Prophet", "《先知》——第一章——凭君王与凡人之志")]
    [InlineData("Nature Abhors a Vacuum", "The Aielund Saga", "艾露恩传奇 - 第一幕：自然厌恶真空")]
    [InlineData("Honor Among Thieves", "", "盗亦有道")]
    public void ATranslatedCopyGivesItsNameAndDescription(string name, string campaign, string title)
    {
        var text = NwSyncLocal.For(name, campaign, Locals);
        Assert.NotNull(text);
        Assert.Equal(title, text.Title);
        Assert.True(NwSyncLocal.HasChinese(text.Description));
    }

    [Fact]
    public void ACampaignIsNamedByWhatItsTranslatedModulesStartWith()
    {
        Assert.Equal("暗影领主", NwSyncLocal.Campaign(["暗影领主 1 - 讯息", "暗影领主 2 - 山丘边缘", "Skull Gorge"]));
        Assert.Equal("先知", NwSyncLocal.Campaign(["《先知》——序章——不可违逆", "《先知》——第一章——凭君王与凡人之志"]));
        Assert.Equal("艾露恩传奇", NwSyncLocal.Campaign(["艾露恩传奇 - 第一幕：自然厌恶真空"]));
        Assert.Null(NwSyncLocal.Campaign(["The Message"]));
        Assert.Null(NwSyncLocal.Campaign(["暗影领主 1 - 讯息", "《先知》——序章"]));
    }

    [Theory]
    [InlineData("Prologue", "Dreamcatcher")]   // not Prophet's
    [InlineData("Kingmaker", "")]              // a copy, but not translated
    [InlineData("Tortured Hearts I", "")]
    public void NoTranslatedCopyNoText(string name, string campaign) => Assert.Null(NwSyncLocal.For(name, campaign, Locals));
}
