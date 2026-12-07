using System.Text.Json;
using Godot;
using OpenWinter.Client.UI.Kit;

namespace OpenWinter.Client.UI;

/// <summary>The shield guardian's orders: shield other, the spell kept in it and where that goes.</summary>
public partial class EnchantWindow
{
    void ShowGuardian(JsonElement d)
    {
        _mode = "guardian"; _item = 0; _quote = null;
        string name = Str(d, "name"), stored = Str(d, "stored");
        bool sharing = d.TryGetProperty("sharing", out var s) && s.ValueKind == JsonValueKind.True;
        Frame(UiLanguage.T("Shield guardian"), "cog");
        _left.AddChild(BackButton());
        if (name.Length == 0)
        {
            _left.AddChild(Wrapped(UiLanguage.T("Wear your shield guardian's amulet to give it orders.")));
            return;
        }
        _left.AddChild(CraftArt.Heading(name));
        _left.AddChild(Wrapped(UiLanguage.T("Shield other: half of what hurts you goes to the guardian while it is near.")));
        _left.AddChild(Ui.Primary(UiLanguage.T(sharing ? "End shield other" : "Shield me"), () => Session.Request("guardian-shield", new { on = !sharing })));
        if (stored.Length > 0)
        {
            _middle.AddChild(CraftArt.Heading(UiLanguage.F("It holds {0}", stored)));
            _middle.AddChild(Wrapped(UiLanguage.T("Choose whom it casts the spell at.")));
            foreach (var t in d.GetProperty("targets").EnumerateArray())
            {
                uint id = t.GetProperty("id").GetUInt32();
                _middle.AddChild(CraftArt.Line(Str(t, "name"), () => Session.Request("guardian-release", new { target = id })));
            }
            return;
        }
        _middle.AddChild(CraftArt.Heading(UiLanguage.T("Cast a spell into it")));
        _middle.AddChild(Wrapped(UiLanguage.T("One spell of up to 4th level; your casting is used up and the guardian keeps it.")));
        var spells = d.GetProperty("spells").EnumerateArray().Select(x => (Spell: x.GetProperty("spell").GetInt32(), Name: Str(x, "name"))).ToList();
        if (spells.Count == 0) _middle.AddChild(Wrapped(UiLanguage.T("You have no such spell at hand.")));
        foreach (var (spell, spellName) in spells)
            _middle.AddChild(CraftArt.Line(spellName, () => Session.Request("guardian-store", new { spell })));
    }
}
