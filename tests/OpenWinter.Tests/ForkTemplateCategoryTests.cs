using System.Text.Json;
using OpenWinter.Game.Rules;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Request 782: the category and "not all in" mark of a template reach the lists.</summary>
public class ForkTemplateCategoryTests
{
    [DataFact]
    public void CategoryAndPartialAreReadFromTheTable()
    {
        var (f, w, pc) = ForkTemplateMoreTests.Setup("  Label Kind Category Partial\n0 One 1 \"龙与元素\" 1\n1 Two 1 **** ****\n");
        using (f)
        {
            Assert.Equal("龙与元素", ForkTemplates.Category(w, 0));
            Assert.True(ForkTemplates.Partial(w, 0));
            Assert.Equal("", ForkTemplates.Category(w, 1));
            Assert.False(ForkTemplates.Partial(w, 1));
            if (ForkTemplates.On(w))
            {
                var first = JsonSerializer.SerializeToElement(ForkTemplates.Catalog(w, pc))[0];
                Assert.Equal("龙与元素", first.GetProperty("category").GetString());
                Assert.True(first.GetProperty("partial").GetBoolean());
            }
        }
    }
}
