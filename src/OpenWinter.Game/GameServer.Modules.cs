using OpenWinter.Aurora.Formats;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game.DungeonMaster;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Net;

namespace OpenWinter.Game;

public sealed partial class GameServer
{
    ResMan? _ownedModuleResources;

    string? FindModule(string name)
    {
        // StartNewModule accepts a module name, never an arbitrary script-supplied path.
        if (string.IsNullOrWhiteSpace(name) || name.Contains('/') || name.Contains('\\')
            || name.Contains("..") || name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0) return null;
        var paths = World.Resources.Paths;
        var current = _options.ModulePath is { } running ? Path.GetDirectoryName(Path.GetFullPath(running)) : null;
        var folders = new[] { paths.UserFolder("modules"), current,
            Path.Combine(paths.GameRoot, "data", "nwm"), Path.Combine(paths.GameRoot, "data", "mod") };
        // A pack edition's chapters bear their originals' names: the copy beside this one comes first.
        if (current != null && string.Equals(Path.GetFileName(Path.GetDirectoryName(current)), GamePaths.PackEditionFolder, StringComparison.OrdinalIgnoreCase))
            (folders[0], folders[1]) = (current, folders[0]);
        foreach (var folder in folders.OfType<string>().Distinct(StringComparer.OrdinalIgnoreCase))
            foreach (var suffix in Path.HasExtension(name) ? new[] { "" } : new[] { ".mod", ".nwm" })
            {
                if (GamePaths.Find(folder, name + suffix) is { } path) return path;
            }
        return null;
    }

    /// <summary>Apply StartNewModule between ticks, after preparing a complete replacement.</summary>
    void StartModule(string name)
    {
        var old = World;
        World? next = null;
        ResMan? resources = null;
        try
        {
            var path = FindModule(name) ?? throw new FileNotFoundException("Module not found.");
            var transfers = _sessions.Where(s => s.Creature != null).Select(s =>
            {
                var actor = s.IsDM ? old.System<DungeonMasterSystem>().Avatar(s) ?? s.Creature! : s.PlayerCreature!;
                var bic = ObjectSerializer.CreatureGff(old, actor, 0xFFFFFFFF, asCharacter: true);
                // Native cross-module transfer uses character persistence: inventory locals survive,
                // while the PC's module locals, effects and action queue do not.
                // A race laid over it stays, so do the soulmelds it has shaped, and the rule of the familiar it has is the character's own, as its type is.
                bic.SetList("VarTable", Rules.ForkRaceOverlay.Carried(actor).Concat(Rules.ForkReincarnate.Carried(actor)).Concat(Rules.ForkIncarnum.Carried(actor)).Concat(Rules.ForkCarryAssociates.Pack(old, actor)).Concat(Rules.ForkOwnedMounts.Carried(old, actor)).Concat(bic.GetList("VarTable").Where(v => v.GetString("Name") == Rules.FamiliarTables.PnpLocal)).ToList());
                return (Session: s, Bic: bic, actor.VaultFile);
            }).ToList();
            if (transfers.Count == 0) throw new InvalidOperationException("No player characters to transfer.");
            resources = ResMan.ForModule(old.Resources.Paths, path);
            next = new World(resources)
            {
                GameDifficulty = old.GameDifficulty,
                UnlimitedCantrips = old.UnlimitedCantrips,
                EpicAttackProgression = old.EpicAttackProgression,
                ArchvAllSpells = old.ArchvAllSpells,
                FiveESpellPrep = old.FiveESpellPrep,
                // the campaign keeps its rules; a module that had fixed them doesn't pass them on
                ClassicChoice = old.RulesFixedByModule ? old.ClassicChoice : old.ClassicRules,
                TurnBasedChoice = old.TurnBasedFixedByModule ? old.TurnBasedChoice : old.TurnBasedWanted,
                BuffInstant = old.BuffInstant,
                NeutralClericsInflict = old.NeutralClericsInflict,
                PnpOffChoice = old.PnpOffChoice,
                PnpOff2Choice = old.PnpOff2Choice,
                PnpOff3Choice = old.PnpOff3Choice,
                CharGenRoll = old.CharGenRoll,
                CampaignFrom = (old.Clock.DayNumber, old.Clock.HourOfDay, old.CampaignHours),
            };
            old.CarrySystems(next);
            foreach (var (k, v) in old.PrcSwitchChoices) next.PrcSwitchChoices[k] = v;
            old.CarryBooks(next);
            next.RacialHitDiceChoice = old.RacialHitDiceFixedByModule ? old.RacialHitDiceChoice : old.RacialHitDiceMode;
            next.System<PersistenceSystem>().RootOverride = old.System<PersistenceSystem>().RootOverride;
            if (old.Scripts != null)
            {
                next.EnableScripts();
                next.Scripts!.Log = old.Scripts.Log;
            }
            next.LoadModule();
            Players.ForkPartyControl.Carry(old, next);
            Rules.ForkTemplates.CarryFree(old, next);   // F8-82
            if (next.FindArea(next.Module.EntryArea) == null)
                throw new InvalidDataException("Module has no valid entry area.");
            var characters = transfers.Select(t => (t.Session,
                Actor: next.Creatures.FromTemplate(t.Bic), t.VaultFile)).ToList();
            var content = _options.ServeContent ? new Distribution.ContentServer(next) : null;
            // Nothing above changes connections or the live world. A failed load leaves it playable.
            foreach (var s in _sessions)
            {
                if (s.Creature is not { } pc) continue;
                foreach (var owner in new[] { pc, s.PlayerCreature }.OfType<Creature>().Distinct())   // 接口 315
                    old.System<Players.NuiService>().CloseAll(owner);
                s.Send(new DialogMessage { Ended = true }.Write());
                old.Output?.Notify("pause", pc, new { state = 0 }, pc);
                old.Output?.Notify("cutscene", pc, new { enabled = false, leftClick = false }, pc);
            }
            var previousResources = _ownedModuleResources;
            ResetWorld(next);
            _ownedModuleResources = resources;
            Content = content;
            _options.ModulePath = path;
            _options.StartArea = null;
            _exportTimer = 0;
            foreach (var s in _sessions)
                s.Send(new WelcomeMessage
                {
                    ModuleName = next.Module.Name.Resolve(next.Resources.Talk),
                    CustomTlk = ResMan.ModuleTlk(next.Module.Ifo),
                    Haks = ResMan.ModuleHaks(next.Module.Ifo).ToList(),
                    Files = Content?.Files.ToList() ?? [],
                }.Write());
            foreach (var (session, actor, vaultFile) in characters)
            {
                actor.VaultFile = vaultFile;
                SetPlayerSpeeds(actor);
                EnterWorld(session, actor);
                Rules.ForkCarryAssociates.Restore(next, actor);   // request 454: the henchmen the player made
                Rules.ForkOwnedMounts.Arrived(next, actor);       // request 705: the mounts it owns
            }
            old.System<PersistenceSystem>().Dispose();
            previousResources?.Dispose();
        }
        // Any failure before the swap (a corrupt GFF can throw IndexOutOfRangeException and the like) must not
        // escape into Tick and stop the server; the current module keeps running.
        catch (Exception e) when (World != next)
        {
            if (next != null && World != next) next.System<PersistenceSystem>().Dispose();
            resources?.Dispose();
            Console.WriteLine($"[server] StartNewModule({name}) failed: {e.Message}");
        }
    }
}
