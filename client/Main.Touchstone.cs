namespace OpenWinter.Client;

public partial class Main
{
    int _touchstoneFeat = -2;

    /// <summary>The handbook's relic page (K2; Magic Item Compendium, Complete Divine), in our own words.</summary>
    const string RelicRules =
        "A relic is a magic item of one god, made at caster level 20; it is never sold in shops.\n\n"
        + "Its base effect works for a believer whose alignment is the god's or one step from it; anyone else holds a plain item of its kind.\n\n"
        + "Its relic powers need a divine link: a divine caster gives up one spell slot of the level named until the next rest, or a character with True Believer and enough levels (twice the slot level, less one) has it for free.\n\n"
        + "Lore DC 20 identifies a relic (+5 for your own god's). With Sanctify Relic and any item creation feat you can make one of your god's relics, or make one of your own items a relic.";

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
