using Godot;
using OpenWinter.Client.UI;
using OpenWinter.Client.UI.Kit;
using OpenWinter.Net;

namespace OpenWinter.Client;

public partial class Main
{
    /// <summary>
    /// --module m --character c --capture-turn dir: turn-based combat as a player sees it (tabletop rules, turns on whatever
    /// the settings say). Spawns a hostile goblin, attacks it, waits for the player's turn and shoots the initiative bar with
    /// its "End turn" button, presses the button and shoots again. The log says whether the button showed and whether the
    /// turn passed.
    /// </summary>
    async Task CaptureTurn(string dir)
    {
        System.IO.Directory.CreateDirectory(dir);
        for (int i = 0; i < 600 && (_session.Area == null || _session.Controlled == null); i++) await Wait(0.1);
        if (_session.Area == null || _session.Controlled == null)
        {
            GD.PrintErr("[turn] no area or controlled character after 60 s");
            GetTree().Quit(1);
            return;
        }
        _camera.Distance = 9;
        await Wait(3);
        var before = _session.Objects.Keys.ToHashSet();
        _session.Send(new ChatSendMessage { Text = "/spawn nw_goblina" }.Write());
        await Wait(2);
        var me = _session.Controlled;
        // The one just made: not there before the spawn.
        var goblin = _session.Objects.Values.Where(v => v.Kind == ObjectKind.Creature && v != me && !before.Contains(v.ObjectId))
            .OrderBy(v => v.GlobalPosition.DistanceTo(me.GlobalPosition)).FirstOrDefault();
        if (goblin == null) { GD.PrintErr("[turn] no goblin"); GetTree().Quit(1); return; }
        if (_server?.World is { } sw)
            GD.Print($"[turn] server: OW_TURN_BASED {sw.Module.Locals.Ints.GetValueOrDefault(OpenWinter.Game.Combat.ForkTurnBased.Switch)}, enabled {OpenWinter.Game.Combat.ForkTurnBased.Enabled(sw)}, fixed by module {sw.TurnBasedFixedByModule}, goblin {goblin.DisplayName} {goblin.ObjectId}");
        _input.HudState?.Select(goblin.ObjectId);
        _session.Send(new ActionRequestMessage { Action = ActionKind.Attack, Target = goblin.ObjectId }.Write());

        await Wait(3);
        if (_server?.World is { } w2 && w2.Get<OpenWinter.Game.Objects.Creature>(goblin.ObjectId) is { } g && w2.Get<OpenWinter.Game.Objects.Creature>(_session.ControlledId) is { } pc)
            GD.Print($"[turn] after attacking: me in combat {pc.InCombat}, goblin in combat {g.InCombat}, enemy {w2.Factions.IsEnemy(pc, g)}/{w2.Factions.IsEnemy(g, pc)}, encounter {w2.System<OpenWinter.Game.Combat.ForkTurnBased>().Order != null}");
        if (_server?.World is { } w3 && w3.Get<OpenWinter.Game.Objects.Creature>(_session.ControlledId) is { } pc3)
        {
            var (own, shared) = w3.System<OpenWinter.Game.Players.ForkStatus>().Rows(pc3);
            GD.Print($"[turn] server rows: own [{string.Join(",", own.Select(r => r.Id))}] shared [{string.Join(",", shared.Select(r => r.Id))}], has player {pc3.HasPlayer}");
        }
        if (_server?.World is { } w5 && w5.System<OpenWinter.Game.Combat.ForkTurnBased>().Order is { } order
            && w5.Get<OpenWinter.Game.Objects.Creature>(_session.ControlledId) is { } pc5)
            foreach (var e in order.Entries)
                if (w5.Get<OpenWinter.Game.Objects.Creature>(e.Id) is { } c5)
                    GD.Print($"[turn] in the fight: {c5.Tag} \"{c5.DisplayName(w5.Resources.Talk)}\" {System.Numerics.Vector3.Distance(c5.Position, pc5.Position):0.0} m, enemy {w5.Factions.IsEnemy(pc5, c5)}, friend {w5.Factions.IsFriend(pc5, c5)}, sees me {c5.Society.Seen.Contains(pc5.Id)}, hears me {c5.Society.Heard.Contains(pc5.Id)}, aware {e.Aware}");
        var strip = GetTree().Root.FindChildren("*", "Control", true, false).OfType<StatusStrip>().FirstOrDefault();
        GD.Print($"[turn] client: strip {(strip == null ? "none" : strip.Rows.Count + " rows")}, turn feed {TurnFeed.Rows.Count}");
        bool mine = false;
        for (int i = 0; i < 600 && !mine; i++) { await Wait(0.1); mine = TurnFeed.EndTurn != null; }
        GD.Print($"[turn] encounter: {TurnFeed.Active}, order {TurnFeed.Order.Count()}, end-turn row: {mine}");
        await Wait(1.5);
        // Two standard actions queued at once (as a cast after an attack would be): the turn has one, so a line says no.
        var said = new List<string>();
        _session.ChatReceived += chat => { lock (said) said.Add(chat.Text); };
        if (_server?.World is { } w6 && w6.Get<OpenWinter.Game.Objects.Creature>(_session.ControlledId) is { } pc6)
        {
            pc6.Actions.Add(new CaptureCostly());
            pc6.Actions.Add(new CaptureCostly());
        }
        await Wait(1);
        lock (said) GD.Print($"[turn] said after two standard actions: {string.Join(" | ", said.Where(x => x.Contains("action", StringComparison.OrdinalIgnoreCase)))}");
        var bar = GetTree().Root.FindChildren("*", "Control", true, false).OfType<InitiativeBar>().FirstOrDefault();
        var button = bar?.FindChildren("*", "Button", true, false).OfType<Button>().FirstOrDefault(b => b.Visible);
        if (button != null)
        {
            // The first login's notices (PRC options, languages) stand over the middle of the screen: whatever takes the
            // pointer over the button and is not part of the bar goes (only for this shot).
            var mid = button.GetGlobalRect().GetCenter();
            foreach (var c in GetTree().Root.FindChildren("*", "Control", true, false).OfType<Control>()
                         .Where(c => c.IsVisibleInTree() && c.MouseFilter != Control.MouseFilterEnum.Ignore && c.GetGlobalRect().HasPoint(mid)
                             && !bar!.IsAncestorOf(c) && c != bar && !c.IsAncestorOf(bar!) && c.Size.X >= 300).ToList())
                if (c.IsVisibleInTree()) { GD.Print($"[turn] hiding {c.GetType().Name} {c.Name} {c.Size}"); c.Hide(); }
            await Wait(0.5);
        }
        GD.Print($"[turn] button visible: {button != null && button.IsVisibleInTree()}, text \"{button?.Text}\", rect {button?.GetGlobalRect()}");
        await Shot(dir, "01_my_turn");
        if (button != null)
        {
            // A real click at the button's middle, as the player would.
            var at = button.GetGlobalRect().GetCenter();
            Input.WarpMouse(at);
            await Wait(0.2);
            foreach (bool down in new[] { true, false })
                Input.ParseInputEvent(new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = down, Position = at, GlobalPosition = at });
        }
        // The turn passes: the one acting is no longer the player's (the goblin's turn may be short, so watch closely).
        uint Current() => TurnFeed.Order.Where(e => (e.Arg & TurnFeed.RowCurrent) != 0).Select(e => e.Objects.Length > 0 ? e.Objects[0] : 0).FirstOrDefault();
        bool passed = false;
        for (int i = 0; i < 40 && !passed; i++) { await Wait(0.05); passed = Current() != _session.ControlledId || TurnFeed.EndTurn == null; }
        GD.Print($"[turn] after the press: passed {passed}, acting {Current()}, me {_session.ControlledId}, end-turn row {TurnFeed.EndTurn != null}");
        await Shot(dir, "02_after_end_turn");
        GetTree().Quit();
    }

    // A standard action that is done at once (only its cost matters here).
    sealed class CaptureCostly : OpenWinter.Game.GameAction
    {
        public override int TurnCost => OpenWinter.Game.Combat.TurnEconomy.Standard;
        public override OpenWinter.Game.ActionStatus Step(OpenWinter.Game.World world, OpenWinter.Game.Objects.GameObject owner, float dt) => OpenWinter.Game.ActionStatus.Done;
    }
}
