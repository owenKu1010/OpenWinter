namespace OpenWinter.Client.Views.WorldFx.Logic;

/// <summary>Which palette texture a body or armour part wears, by its names (no Godot types, so tests can use it).</summary>
public static class PartTextureNames
{
    /// <summary>
    /// Whether a part with no PLT of its own keeps its model's bitmap instead of the human part's PLT
    /// (<paramref name="chosen"/>): when the bitmap is a part PLT of the part's own gender and race, made for its
    /// shape. The stock heads of the large phenotype name their race's normal heads (pmo2_head001 names pmo0_head001);
    /// drawn with the human head's PLT they had a human's face, and the HD art pack's, whose heads are laid out
    /// differently, were torn. Human parts keep the rule as measured (a bitmap of another number loses, scene pavel).
    /// </summary>
    public static bool KeepsBitmap(string part, string bitmap, string chosen)
    {
        part = part.ToLowerInvariant();
        bitmap = bitmap.ToLowerInvariant();
        chosen = chosen.ToLowerInvariant();
        if (chosen == part || part.IndexOf('_') != 4 || part[0] != 'p' || part[2] == 'h') return false;
        return bitmap.Length > 5 && bitmap[4] == '_' && bitmap.StartsWith(part[..3], StringComparison.Ordinal);
    }
}
