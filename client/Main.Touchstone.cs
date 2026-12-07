namespace OpenWinter.Client;

public partial class Main
{
    int _touchstoneFeat = -2;

    /// <summary>feat.2da's ZH_Touchstone row (A4), -1 when the content has none.</summary>
    int TouchstoneFeat()
    {
        if (_touchstoneFeat != -2 || _session.Content is not { } content) return _touchstoneFeat;
        var t = content.Resources.TwoDA("feat");
        _touchstoneFeat = -1;
        for (int r = 0; r < t.RowCount; r++)
            if (t.Get(r, "LABEL").Equals("ZH_Touchstone", System.StringComparison.OrdinalIgnoreCase)) { _touchstoneFeat = r; break; }
        return _touchstoneFeat;
    }
}
