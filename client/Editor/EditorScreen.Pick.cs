using OpenWinter.Editor.Browse;
using OpenWinter.Editor.Storage;
using Godot;
using static OpenWinter.Client.UI.Kit.UiLanguage;

namespace OpenWinter.Client.Editor;

/// <summary>
/// Blueprints to choose from in a form: under a box that takes a blueprint's name, a list of
/// the module's and the game's blueprints of the kind whose name or resource name has what
/// is typed. A click on one puts its resource name into the box.
/// </summary>
public partial class EditorScreen
{
    /// <summary>A blueprint that can be chosen: its resource name, the name it shows, and whether it is the game's.</summary>
    sealed record Pick(string ResRef, string Name, bool Stock);

    readonly Dictionary<AreaObjectKind, (int Module, List<Pick> All)> _picks = new();
    const int PickLimit = 80;

    /// <summary>The name a blueprint of this kind shows, from its fields.</summary>
    string BlueprintName(AreaObjectKind kind, GffStruct root)
    {
        string Loc(string field) => _module!.Text(root.Find(field)?.Value as GffLocString, id => Stage.Read(rm => rm.TlkString(id))).ReplaceLineEndings(" ").Trim();
        return kind switch
        {
            AreaObjectKind.Creature => (Loc("FirstName") + " " + Loc("LastName")).Trim(),
            AreaObjectKind.Item => Loc("LocalizedName"),
            _ => Loc(root.Find("LocName") != null ? "LocName" : "LocalizedName"),
        };
    }

    /// <summary>Every blueprint of a kind: the module's first, by resource name, then the game's by the name they show.</summary>
    List<Pick> Picks(AreaObjectKind kind)
    {
        if (_module == null) return [];
        var of = BlueprintPalette.Of(kind);
        var mine = ModuleBlueprints(of);
        if (_picks.TryGetValue(kind, out var had) && had.Module == mine.Count) return had.All;
        var all = new List<Pick>();
        foreach (var item in mine.OrderBy(i => i.Name, StringComparer.OrdinalIgnoreCase))
        {
            string name = "";
            try { name = BlueprintName(kind, _module.Opened(item)?.Root ?? GffDocument.Load(_module.Archive.Read(item)).Root); }
            catch (Exception e) when (e is GffFormatException or IOException or InvalidDataException or EndOfStreamException) { }
            all.Add(new Pick(item.Name.ToLowerInvariant(), name, false));
        }
        var seen = all.Select(p => p.ResRef).ToHashSet();
        var stock = Stock(of);
        all.AddRange(BlueprintPalette.Blueprints(stock.Tree).Where(b => seen.Add(b.ResRef))
            .Select(b => new Pick(b.ResRef, b.Name, true)).OrderBy(p => p.Name, StringComparer.CurrentCultureIgnoreCase));
        all.AddRange(stock.Unlisted.Where(seen.Add).Select(r => new Pick(r, "", true)));
        _picks[kind] = (mine.Count, all);
        return all;
    }

    /// <summary>
    /// Adds the list of blueprints to choose from under the box that takes the name.
    /// <paramref name="chosen"/> runs after a click has put a name into the box.
    /// </summary>
    ItemList PickList(EditorForm form, LineEdit name, AreaObjectKind kind, Action chosen)
    {
        var list = form.Row("Choose", new ItemList { CustomMinimumSize = new Vector2(280, 168), AutoTranslateMode = AutoTranslateModeEnum.Disabled, AllowReselect = true });
        list.AddThemeFontSizeOverride("font_size", 14);
        list.TooltipText = T("The blueprints of the module and of the game whose name has what is typed. A click takes one.");
        var shown = new List<Pick>();
        void Fill()
        {
            string typed = name.Text.Trim();
            list.Clear();
            shown.Clear();
            foreach (var pick in Picks(kind))
            {
                if (typed.Length > 0 && !pick.ResRef.Contains(typed, StringComparison.OrdinalIgnoreCase) && !pick.Name.Contains(typed, StringComparison.OrdinalIgnoreCase)) continue;
                if (shown.Count == PickLimit) { list.AddItem(F("… more: type more of the name"), null, false); break; }
                shown.Add(pick);
                list.AddItem((pick.Name.Length > 0 ? pick.Name + "  ·  " : "") + pick.ResRef + (pick.Stock ? "" : "  ·  " + T("module")));
            }
        }
        name.TextChanged += _ => Fill();
        list.ItemSelected += at =>
        {
            if (at < 0 || at >= shown.Count) return;
            name.Text = shown[(int)at].ResRef; // the list stays as it is, so a second click can take another
            chosen();
        };
        Fill();
        return list;
    }
}
