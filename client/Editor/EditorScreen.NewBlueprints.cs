using OpenWinter.Editor.Browse;
using OpenWinter.Editor.Commands;
using OpenWinter.Editor.Storage;
using Godot;
using static OpenWinter.Client.UI.Kit.UiLanguage;

namespace OpenWinter.Client.Editor;

/// <summary>
/// A store blueprint and an encounter blueprint made from nothing: a form takes the file
/// name and the name shown; the blueprint is added to the module and its panel opens.
/// </summary>
public partial class EditorScreen
{
    Button _newStore = null!, _newEncounter = null!;

    /// <summary>The buttons under the list of areas that add a store or an encounter blueprint.</summary>
    void NewBlueprintTools(Container row)
    {
        _newStore = Tool(row, "New store…", () => NewBlueprint(true), "Adds a store blueprint with nothing to sell yet to the module. Place it in an area with the blueprint palette.");
        _newEncounter = Tool(row, "New encounter…", () => NewBlueprint(false), "Adds an encounter blueprint with no creatures yet to the module. Place it in an area with the blueprint palette.");
        _newCreature = Tool(row, "New creature…", () => NewFromTemplate(true), "Adds a creature blueprint to the module, made from one of the game's, and opens its sheet.");
        _newItem = Tool(row, "New item…", () => NewFromTemplate(false), "Adds an item blueprint to the module, made from one of the game's, and opens its sheet.");
    }

    Button _newCreature = null!, _newItem = null!;

    /// <summary>A creature or an item of the module, made from a game blueprint chosen from a list; its sheet opens on it.</summary>
    void NewFromTemplate(bool creature)
    {
        if (_module == null || _readOnly || _saving) return;
        var kind = BlueprintPalette.Of(creature ? AreaObjectKind.Creature : AreaObjectKind.Item);
        var stock = Stock(kind);
        var choices = BlueprintPalette.Blueprints(stock.Tree).DistinctBy(b => b.ResRef).Select(b => (b.ResRef, Shown: b.Name)).ToList();
        if (choices.Count == 0) { _status.Text = T("The game has no blueprints of this kind to start from."); return; }
        var form = _form = EditorForm.Show(this, creature ? "New creature" : "New item", "Create");
        var file = form.Row("File name", new LineEdit { PlaceholderText = T("Letters, digits and the underscore, 16 at most"), MaxLength = ResourceEdit.NameSize });
        var shown = form.Row("Name", new LineEdit { AutoTranslateMode = AutoTranslateModeEnum.Disabled, MaxLength = 64 });
        var from = form.Row("Start from", new OptionButton { AutoTranslateMode = AutoTranslateModeEnum.Disabled });
        for (int i = 0; i < choices.Count; i++)
        {
            from.AddItem(choices[i].Shown == choices[i].ResRef ? choices[i].ResRef : $"{choices[i].Shown}  ·  {choices[i].ResRef}");
            if (_blueprint is { Stock: true } b && b.Kind == kind.Kind && b.Name == choices[i].ResRef) from.Selected = i;
        }
        form.Note(T(creature ? "The new creature has the race, classes, abilities and gear of the one it starts from; change them on its sheet."
            : "The new item has the kind, properties and look of the one it starts from; change them on its sheet."));
        file.GrabFocus();
        form.Accept = () =>
        {
            if (_module == null || _readOnly || _saving) return T("The module cannot be changed now.");
            string name = file.Text.Trim().ToLowerInvariant();
            if (BlueprintNew.NameRefusal(_module.Archive, name, kind.Type) is { } refused) return T(refused);
            string template = choices[Math.Max(from.Selected, 0)].ResRef;
            GffDocument doc;
            try
            {
                if (Stage.Read(rm => rm.Read(template, kind.Type)) is not { } bytes) return F("This resource could not be read: {0}", template);
                doc = BlueprintNew.FromTemplate(_module, bytes, name, shown.Text, creature);
            }
            catch (Exception e) when (e is GffFormatException or IOException or InvalidDataException or EndOfStreamException) { return F("This resource could not be read: {0}", template + ": " + e.Message); }
            string fileName = name + "." + kind.Extension;
            _history.Do(new AddResourceCommand(_module, name, kind.Type, doc.Serialize(), (creature ? "New creature\t" : "New item\t") + fileName));
            if (_module.Archive.Find(name, kind.Type) is { } item)
            {
                ShowResource(item, fileName);
                OpenSheet();
            }
            _status.Text = F(creature ? "Creature {0} added, made from {1}. Not saved yet." : "Item {0} added, made from {1}. Not saved yet.", fileName, template);
            return null;
        };
    }

    public void DevNewFromTemplate(bool creature) => NewFromTemplate(creature);

    void RefreshNewBlueprintTools()
    {
        if (_newStore == null) return; // the screen is still being built
        _newStore.Disabled = _newEncounter.Disabled = _newCreature.Disabled = _newItem.Disabled = _module == null || _readOnly || _saving;
    }

    void NewBlueprint(bool store)
    {
        if (_module == null || _readOnly || _saving) return;
        ushort type = store ? StoreEdit.Utm : EncounterEdit.Ute;
        var form = _form = EditorForm.Show(this, store ? "New store" : "New encounter", "Create");
        var file = form.Row("File name", new LineEdit { PlaceholderText = T("Letters, digits and the underscore, 16 at most"), MaxLength = ResourceEdit.NameSize });
        var shown = form.Row("Name", new LineEdit { AutoTranslateMode = AutoTranslateModeEnum.Disabled, MaxLength = 64 });
        form.Note(T(store ? "A store with five empty pages: it sells at the price marked and buys at half. Goods are added in its panel."
            : "A hostile encounter of normal difficulty, two to four creatures. Creatures are added in its panel."));
        file.GrabFocus();
        form.Accept = () =>
        {
            if (_module == null || _readOnly || _saving) return T("The module cannot be changed now.");
            string name = file.Text.Trim().ToLowerInvariant();
            if (BlueprintNew.NameRefusal(_module.Archive, name, type) is { } refused) return T(refused);
            string title = shown.Text.Trim().Length > 0 ? shown.Text.Trim() : name;
            var doc = store ? BlueprintNew.Store(_module, name, title) : BlueprintNew.Encounter(_module, name, title);
            string fileName = name + (store ? ".utm" : ".ute");
            _history.Do(new AddResourceCommand(_module, name, type, doc.Serialize(), (store ? "New store\t" : "New encounter\t") + fileName));
            if (_module.Archive.Find(name, type) is { } item)
            {
                ShowResource(item, fileName);
                if (store) OpenStore(); else OpenEncounter();
            }
            _status.Text = F(store ? "Store {0} added. Not saved yet." : "Encounter {0} added. Not saved yet.", fileName);
            return null;
        };
    }

    public void DevNewBlueprint(bool store) => NewBlueprint(store);
}
