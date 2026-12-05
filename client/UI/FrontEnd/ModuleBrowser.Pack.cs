using OpenWinter.Aurora.Resources;
using OpenWinter.Client.UI.Kit;
using OpenWinter.Editor.Conversion;
using Godot;

namespace OpenWinter.Client.UI.FrontEnd;

/// <summary>
/// New Game's "use the expansion pack" box: ticked, Play starts a copy of the chosen module (and of
/// the other chapters of its campaign) with the class and race expansion pack, made on first use.
/// The originals are only read. See docs/MODULE_CONVERTER.zh.md.
/// </summary>
public partial class ModuleBrowser
{
    /// <summary>Show the box: only a list that starts games has it.</summary>
    public bool OfferPack;

    /// <summary>
    /// The box stays as the player left it while the game runs; ticked to begin with, for every module, the original
    /// campaign and the NWSync library's included (the user, 12-05: "讓種族職業擴充包預設是打勾吧 原版也是 全部都預設打勾").
    /// </summary>
    static bool _packWanted = true;

    CheckBox? _packBox, _dmBox;
    bool _making;

    /// <summary>New Game's "start as Dungeon Master" box: single player gets the DM toolbar and the DM board (Ctrl+D).
    /// Remembered in the settings; Main.FrontEnd turns it into --dm.</summary>
    void AddDmChoice(HBoxContainer actions)
    {
        if (!OfferPack) return;
        _dmBox = new CheckBox
        {
            Text = "Start as Dungeon Master (DM tools, Ctrl+D)", ButtonPressed = Settings.Current.Gameplay.StartAsDm, FocusMode = FocusModeEnum.All,
            TooltipText = "The same as starting with --dm: you play as a Dungeon Master with the DM toolbar and the DM board.",
        };
        _dmBox.Toggled += on => Settings.Update(s => s.Gameplay.StartAsDm = on);
        actions.AddChild(_dmBox);
    }

    void AddPackChoice(HBoxContainer actions)
    {
        if (!OfferPack) return;
        _packBox = new CheckBox
        {
            Text = "Use the class and race expansion pack", ButtonPressed = _packWanted, FocusMode = FocusModeEnum.All,
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
        };
        _packBox.Toggled += on => _packWanted = on;
        actions.AddChild(_packBox);
    }

    /// <summary>Takes the chosen module: as it is, or with the box ticked its pack edition.</summary>
    async void Launch(FrontEndContent.ModuleInfo m)
    {
        if (_making) return;
        if (NwSyncLaunch(m)) return;
        if (_packBox is not { ButtonPressed: true }) { Play?.Invoke(m); return; }
        if (System.IO.Directory.Exists(m.Path))
        {
            Select(m);
            _description.Text = UiLanguage.T("A module folder can't take the expansion pack: pack it into a .mod file first.");
            return;
        }
        Select(m);
        _making = true;
        _play.Disabled = _packBox.Disabled = true;
        _description.Text = UiLanguage.T("Preparing the expansion pack edition. The first time takes a while…");
        var paths = Paths.Paths;
        var result = await Task.Run(() => MakeEdition(paths, m.Path));
        if (!IsInstanceValid(this)) return;
        _making = false;
        _play.Disabled = _packBox.Disabled = false;
        if (result.Play == null) _description.Text = result.Problem ?? "";
        else if (result.Warnings.Count > 0)
            // Once, when the copies are made: the next Play starts the game.
            _description.Text = UiLanguage.T("The expansion pack edition is ready. Read this, then press Play again.") + "\n\n" + string.Join("\n\n", result.Warnings);
        else Play?.Invoke(new FrontEndContent.ModuleInfo { Path = result.Play, Group = m.Group });
    }

    static EditionResult MakeEdition(GamePaths paths, string module)
    {
        ResMan? baseGame = null;
        try
        {
            var files = new InstalledFiles(
                name => paths.Hak(name) is { Length: > 0 } p && File.Exists(p) ? p : null,
                name => paths.Tlk(name) is { } p && File.Exists(p) ? p : null,
                name => GamePaths.Find(paths.UserFolder("erf"), name + ".erf"),
                name =>
                {
                    if (baseGame == null)
                    {
                        baseGame = new ResMan(paths);
                        baseGame.AddBaseGame(includeUserOverride: false);
                    }
                    return baseGame.Read(name, 2017);
                });
            return PackEdition.Build(paths.UserFolder, PackEdition.Plan(paths.UserFolder("modules"), paths.GameRoot, module, files), files);
        }
        catch (Exception e)
        {
            // Nothing may escape into the menu: what went wrong is shown instead.
            GD.PrintErr("[ui] pack edition: " + e);
            return new EditionResult(null, 0, [], "没有生成拓展包版：" + e.Message);
        }
        finally { baseGame?.Dispose(); }
    }
}
