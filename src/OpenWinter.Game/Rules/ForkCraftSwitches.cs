using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>PRC8's crafting switches, honored by the game's own crafting window as PRC8's conversation honors them (prc_craft.nss).</summary>
public static class ForkCraftSwitches
{
    public const string Disable = "PRC_DISABLE_CRAFT", AreaDisable = "PRC_AREA_DISABLE_CRAFTING", Invert = "PRC_AREA_DISABLE_CRAFTING_INVERT", Scale = "PRC_CRAFTING_MUNDANE_COST_SCALE";

    /// <summary>Why this maker may not craft here and now; null when nothing forbids it.</summary>
    public static string? Refusal(World w, Creature maker)
    {
        var module = w.Module.Locals.Ints;
        if (module.GetValueOrDefault(Disable) != 0) return "Crafting is turned off.";
        int area = maker.Area?.Locals.Ints.GetValueOrDefault(AreaDisable) ?? 0;
        return area != module.GetValueOrDefault(Invert) ? "Crafting is turned off in this area." : null;
    }

    /// <summary>The raw materials' gold under the mundane price scale (percent; 0 or unset is 100).</summary>
    public static int Scaled(World w, int gold)
    {
        int percent = w.Module.Locals.Ints.GetValueOrDefault(Scale);
        return percent <= 0 ? gold : (int)Math.Ceiling(gold * (percent / 100m));
    }
}
