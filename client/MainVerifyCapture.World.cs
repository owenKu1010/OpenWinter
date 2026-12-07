using System.Reflection;
using Godot;
using OpenWinter.Client.Preferences;
using OpenWinter.Client.UI;
using OpenWinter.Client.UI.CharGen;
using OpenWinter.Client.UI.Kit;
using OpenWinter.Game;
using OpenWinter.Game.Objects;
using OpenWinter.Net;
using NVec3 = System.Numerics.Vector3;

namespace OpenWinter.Client;

public partial class Main
{
    /// <summary>A real left press in the middle of a control, scrolled into view first.</summary>
    async Task VerifyPress(Control c)
    {
        for (Node? n = c.GetParent(); n != null; n = n.GetParent()) if (n is ScrollContainer s) { s.EnsureControlVisible(c); break; }
        await Wait(0.3);
        var at = c.GetGlobalRect().GetCenter();
        var v = c.GetViewport();
        v.PushInput(new InputEventMouseMotion { Position = at, GlobalPosition = at }, true);
        v.PushInput(new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = true, Position = at, GlobalPosition = at, ButtonMask = MouseButtonMask.Left }, true);
        await Wait(0.1);
        v.PushInput(new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = false, Position = at, GlobalPosition = at }, true);
        await Wait(0.8);
    }

    /// <summary>--verify-vfx 813,814,...: plays /vfx on the player one row at a time with a close camera, shots at 0.4, 2 and 6 s.</summary>
    async Task VerifyVfx(string dir, string rows, bool cast = false)
    {
        _camera.Target = _session.Controlled;
        _camera.Distance = 3.2f; _camera.Pitch = Mathf.DegToRad(-12); _camera.HeightOffset = 1.2f; _camera.Yaw = 0.5f;
        _camera.Snap();
        await Wait(1.5);
        foreach (var r in rows.Split(',', StringSplitOptions.RemoveEmptyEntries))
        {
            await Shot(dir, $"vfx{r}_0_before");
            if (cast)
            {
                _session.Send(new ChatSendMessage { Text = $"/cast {r}" }.Write());
                foreach (var t in new[] { 0.4, 0.7, 0.8, 0.9, 1.0 }) { await Wait(t); await Shot(dir, $"cast{r}_t{t:0.0}"); }
                GD.Print($"[verify] cast {r} sampled");
                await Wait(2.0);
                continue;
            }
            _session.Send(new ChatSendMessage { Text = $"/vfx {r}" }.Write());
            if (_args.ContainsKey("verify-dense"))
            {
                for (int i = 1; i <= 15; i++) { await Wait(0.2); await Shot(dir, $"vfx{r}_d{i:00}"); }
                GD.Print($"[verify] vfx {r} dense");
                await Wait(2.0);
                continue;
            }
            await Wait(0.4); await Shot(dir, $"vfx{r}_1");
            await Wait(1.6); await Shot(dir, $"vfx{r}_2");
            await Wait(4.0); await Shot(dir, $"vfx{r}_3_late");
            GD.Print($"[verify] vfx {r} played");
            await Wait(2.0);
        }
    }

    static IEnumerable<T> VerifyVisible<T>(Node root) where T : Control => root.FindChildren("*", "", true, false).OfType<T>().Where(c => GodotObject.IsInstanceValid(c) && !c.IsQueuedForDeletion() && c.IsVisibleInTree());

    /// <summary>
    /// --verify-classtabs: the class step's three tabs, starring two prestige classes and a base class with the mouse, a prestige
    /// card's description, the requirements popup, a press on a starred class, and one star too many.
    /// </summary>
    async Task VerifyClassTabs(string dir, CharGenWindow gen)
    {
        List<SelectCard> Cards() => VerifyVisible<SelectCard>(gen).ToList();
        Button? Star(SelectCard card) => VerifyVisible<Button>(card).FirstOrDefault(b => b.Text is "★" or "☆");
        async Task Tab(string which)
        {
            var b = VerifyVisible<Button>(gen).FirstOrDefault(x => x.Name.ToString().StartsWith(which + "Tab"));
            if (b == null) { GD.PrintErr($"[verify] no tab {which}"); return; }
            string text = b.Text;
            await VerifyPress(b);
            GD.Print($"[verify] tab {which} '{text}': {Cards().Count} cards, of them {Cards().Count(c => c.Disabled)} not choosable");
            await Shot(dir, "03_tab_" + which.ToLowerInvariant());
        }
        await Wait(1);
        Settings.Update(s => s.Interface.FavoriteClasses.Clear());
        await Tab("Base");
        await Tab("Prestige");
        await Tab("All");
        var names = new List<string>();
        foreach (bool prestige in new[] { true, true, false })
        {
            var card = Cards().FirstOrDefault(c => c.Disabled == prestige && Star(c)?.Text == "☆");
            if (card == null || Star(card) is not { } star) { GD.PrintErr("[verify] no card to star"); continue; }
            names.Add(card.TitleLabel.Text);
            await VerifyPress(star);
        }
        GD.Print($"[verify] starred {string.Join(" / ", names)}; kept {string.Join(',', Settings.Current.Interface.FavoriteClasses)}");
        await Shot(dir, "03_starred");
        if (Cards().FirstOrDefault(c => c.Disabled) is { } locked)
        {
            string title = locked.TitleLabel.Text;
            await VerifyPress(locked);
            GD.Print($"[verify] pressed the prestige card {title}; chosen class is still {gen.Character.Level.Class}");
            await Shot(dir, "03_prestige_card");
        }
        if (VerifyVisible<Button>(gen).FirstOrDefault(b => b.Text == UiLanguage.T("Their requirements")) is { } ask)
        {
            await VerifyPress(ask);
            await Wait(1.2);
            await Shot(dir, "03_requirements");
            foreach (var p in gen.FindChildren("*", "PopupPanel", true, false).OfType<PopupPanel>().Where(p => p.Visible))
            {
                GD.Print("[verify] requirements: " + string.Join(" | ", p.FindChildren("*", "Label", true, false).OfType<Label>().Select(l => l.Text)));
                p.Hide();
            }
        }
        else GD.PrintErr("[verify] no requirements button");
        await Tab("Base");
        foreach (var name in names)
        {
            if (VerifyVisible<Button>(gen).FirstOrDefault(b => b.Text == "★ " + name) is not { } fav) { GD.PrintErr($"[verify] {name} is not in the bar"); continue; }
            await VerifyPress(fav);
            GD.Print($"[verify] pressed starred {name}; chosen class {gen.Character.Level.Class}, tab with {Cards().Count} cards");
            await Shot(dir, "03_fav_" + names.IndexOf(name));
        }
        await Tab("All");
        for (int i = Settings.Current.Interface.FavoriteClasses.Count; i < Preferences.InterfaceSettings.MaxFavoriteClasses; i++)
            if (Cards().Select(Star).FirstOrDefault(s => s is { Text: "☆", Disabled: false }) is { } s) await VerifyPress(s);
        GD.Print($"[verify] stars used {Settings.Current.Interface.FavoriteClasses.Count}; empty stars still enabled: {Cards().Count(c => Star(c) is { Text: "☆", Disabled: false })}");
        await Shot(dir, "03_stars_full");
        if (VerifyVisible<Button>(gen).FirstOrDefault(b => b.Text == "★") is { } off)
        {
            await VerifyPress(off);
            GD.Print($"[verify] one star taken away: {Settings.Current.Interface.FavoriteClasses.Count} left");
        }
    }

    /// <summary>--verify-langs N: the creation's language step, with N cards pressed.</summary>
    async Task VerifyLanguages(string dir, CharGenWindow gen)
    {
        gen.GoTo(CharGenWindow.Step.Languages);
        await Wait(1.2);
        await Shot(dir, "08b_languages");
        int n = int.TryParse(_args.GetValueOrDefault("verify-langs"), out var x) ? x : 1;
        var names = VerifyVisible<SelectCard>(gen).Select(c => c.TitleLabel.Text).ToList();
        GD.Print($"[verify] languages offered: {string.Join(" / ", names)}");
        for (int i = 0; i < n && i < names.Count; i++)
        {
            if (VerifyVisible<SelectCard>(gen).FirstOrDefault(c => c.TitleLabel.Text == names[i]) is not { } card) continue;
            await VerifyPress(card);
            GD.Print($"[verify] pressed {names[i]}: chosen ids {string.Join(',', gen.Character.Level.Languages)}");
        }
        GD.Print("[verify] language step text: " + string.Join(" | ", VerifyVisible<Label>(gen).Select(l => l.Text).Where(t => t.Contains("语言") || t.Contains('/'))));
        await Shot(dir, "08c_languages_chosen");
    }

    /// <summary>
    /// --verify-relief: raised and lowered ground (request 146). Lays a round mound, a pit and a long bank near the player on the
    /// local server (ForkHeight, what HeightPatch does), hands them to the client as the ground-heights notify would, and shoots
    /// the ground, then the player standing on the mound and in the pit.
    /// </summary>
    async Task VerifyRelief(string dir)
    {
        if (_server?.World.Get<Creature>(_session.ControlledId) is not { Area: { } area } pc || _session.Relief is not { } relief) { GD.PrintErr("[verify] relief: no creature"); return; }
        var at = pc.Position;
        OpenWinter.Game.Rules.ForkHeight.Add(area, new System.Numerics.Vector2(at.X + 5, at.Y), 2.5f, 1.5f);
        OpenWinter.Game.Rules.ForkHeight.Add(area, new System.Numerics.Vector2(at.X - 5, at.Y), 2f, -1.2f);
        OpenWinter.Game.Rules.ForkHeight.Add(area, new System.Numerics.Vector2(at.X - 3, at.Y + 4), new System.Numerics.Vector2(at.X + 3, at.Y + 5.5f), 0.8f);
        // A ground patch (OW_RaiseGround): the server moves the walkmesh and z itself, so the client only draws it.
        OpenWinter.Game.Rules.ForkTerrain.RaiseGround(area, new System.Numerics.Vector2(at.X, at.Y - 6), 2f, 1f);
        // What OW_HeightPatch / OW_RaiseGround do next (request 399): tell the area's players; the client draws from that notify.
        int got = 0;
        _session.NotifyReceived += n => { if (n.Kind == "ground-heights") got++; };
        GD.Print($"[verify] relief: tabletop environment {_server.World.Pnp(OpenWinter.Game.PnpRule.Environment)}");
        OpenWinter.Game.Rules.ForkHeight.Announce(_server.World, area);
        await Wait(1.0);
        GD.Print($"[verify] relief: {got} ground-heights notices, {relief.GetChildCount()} meshes; rise at the mound {relief.Rise(at.X + 5, at.Y):0.00}, in the pit {relief.Rise(at.X - 5, at.Y):0.00}, on the raised ground {relief.Rise(at.X, at.Y - 6):0.00} (want 0, drawn only), here {relief.Rise(at.X, at.Y):0.00}");
        await Wait(1.5);
        await Shot(dir, "47_relief");
        async Task Stand(string name, float dx, float dy)
        {
            _server.World.Jump(pc, new Location(area.Id, at + new System.Numerics.Vector3(dx, dy, 0), 0));
            await Wait(2.5);
            var view = _session.Objects.GetValueOrDefault(pc.Id);
            GD.Print($"[verify] relief {name}: server z {pc.Position.Z:0.00}, drawn z {view?.Position.Z:0.00}, lift {relief.Lift(pc.Position.X, pc.Position.Y):0.00}");
            await Shot(dir, "47_relief_" + name);
        }
        await Stand("mound", 5, 0);
        await Stand("pit", -5, 0);
        await Stand("bank", 0, 4.7f);
        await Stand("ground", 0, -6);
        _server.World.Jump(pc, new Location(area.Id, at, 0));
        await Wait(1.5);
    }

    /// <summary>A creature from a blueprint put in an area, as a script's CreateObject does.</summary>
    static Creature? VerifySpawn(World world, string resref, Game.Areas.Area area, NVec3 at, float facing)
    {
        if (world.Creatures.FromBlueprint(resref) is not { } c) return null;
        c.IdleStance = false;
        if (area.Walkmesh.GroundHeight(at.X, at.Y, at.Z, 2f) is { } z) at.Z = z;
        world.Inventory.FireSpawnAcquires(c);
        world.AddToArea(c, area, at, facing);
        world.QueueSpawn(c);
        return c;
    }

    /// <summary>A straight walkable lane in the area nearest the player, with room to the sides.</summary>
    static (NVec3 From, NVec3 To)? VerifyLane(Game.Areas.Area area, Creature pc, float length)
    {
        var wm = area.Walkmesh;
        (NVec3, NVec3)? best = null;
        float bestDist = float.MaxValue;
        for (float x = 4; x < area.Width * 10 - 4; x += 3)
            for (float y = 4; y < area.Height * 10 - 4; y += 3)
                for (int d = 0; d < 8; d++)
                {
                    if (wm.HighestGround(x, y) is not { } z) continue;
                    float a = d * MathF.PI / 4;
                    var dir = new NVec3(MathF.Cos(a), MathF.Sin(a), 0);
                    var side = new NVec3(-dir.Y, dir.X, 0);
                    var from = new NVec3(x, y, z);
                    float dist = NVec3.Distance(from, pc.Position);
                    if (dist >= bestDist) continue;
                    bool clear = true;
                    for (int s = -2; s <= 2 && clear; s++)
                    {
                        var p = from + side * (s * 1.5f);
                        if (wm.HighestGround(p.X, p.Y) is not { } pz) { clear = false; break; }
                        p.Z = pz;
                        clear = wm.Trace(p, p + dir * length) >= 0.999f;
                    }
                    if (clear) (best, bestDist) = ((from, from + dir * length), dist);
                }
        return best;
    }

    /// <summary>
    /// --verify-walk [--verify-npc blueprint]: in a clear lane, the player walks past a busy creature planned for (8 m off), one
    /// too far off to plan for (18 m), and a row of three; then a creature nobody plays walks past a busy one and past the
    /// player. Prints where each ended, how far it strayed from the line and how close it came.
    /// </summary>
    async Task<bool> VerifyWalk(string dir)
    {
        var world = _server!.World;
        var pc = world.Get<Creature>(_session.ControlledId)!;
        var area = pc.Area!;
        if (VerifyLane(area, pc, 27) is not { } lane) { GD.PrintErr("[verify] no clear lane"); return false; }
        var dirv = NVec3.Normalize(lane.To - lane.From);
        var side = new NVec3(-dirv.Y, dirv.X, 0);
        float facing = MathF.Atan2(dirv.Y, dirv.X);
        GD.Print($"[verify] lane {lane.From} -> {lane.To}");
        string template = _args.GetValueOrDefault("verify-npc", "nw_bartender");
        var made = new List<Creature>();
        Creature? Make(NVec3 at)
        {
            if (VerifySpawn(world, template, area, at, facing) is not { } c) { GD.PrintErr($"[verify] cannot create {template}"); return null; }
            made.Add(c);
            return c;
        }
        // obstacle: the player itself stands in the way; otherwise creatures at the offsets (along, aside).
        async Task<bool> Run(string name, bool playerWalks, bool playerBlocks, params (float Along, float Aside)[] blockers)
        {
            NVec3 At((float Along, float Aside) o) => lane.From + dirv * o.Along + side * o.Aside;
            world.Jump(pc, new Location(area.Id, playerWalks ? lane.From : playerBlocks ? At(blockers[0]) : lane.From - dirv * 0.5f + side * 2.5f, facing * 180 / MathF.PI));
            await Wait(2);
            var walker = playerWalks ? pc : Make(lane.From);
            if (walker == null) return false;
            var standing = new List<Creature>();
            if (playerBlocks) standing.Add(pc);
            else foreach (var b in blockers) if (Make(At(b)) is { } c) standing.Add(c);
            await Wait(2); // spawn scripts run first
            foreach (var s in standing.Where(s => s != pc))
            {
                s.Actions.Clear();
                Movement.Stop(s);
                s.Actions.Add(new WaitAction { Remaining = 300 });
            }
            await Wait(0.5);
            var at = standing.Select(s => s.Position).ToList();
            var from = walker.Position;
            GD.Print($"[verify] walk {name}: from {from}, seen at the start {standing.Count(s => walker.Society.Seen.Contains(s.Id))}/{standing.Count}");
            if (playerWalks) _session.Send(new ActionRequestMessage { Action = ActionKind.MoveTo, Position = lane.To, Run = true }.Write());
            else { walker.Actions.Clear(); walker.Actions.Add(new MoveAction { Target = lane.To, Run = true, Range = 0.3f }); }
            float stray = 0, closest = float.MaxValue;
            bool shot = false, arrived = false;
            double t = 0;
            for (; t < 20 && !arrived; t += 0.05)
            {
                await Wait(0.05);
                stray = MathF.Max(stray, MathF.Abs(NVec3.Dot(walker.Position - lane.From, side)));
                foreach (var s in standing) closest = MathF.Min(closest, NVec3.Distance(s.Position with { Z = 0 }, walker.Position with { Z = 0 }));
                if (!shot && standing.Count > 0 && NVec3.Dot(walker.Position - standing[0].Position, dirv) > -1.2f) { shot = true; await Shot(dir, "60_" + name); }
                arrived = NVec3.Distance(walker.Position with { Z = 0 }, lane.To with { Z = 0 }) < 0.6f;
                if (t > 2 && walker.Actions.Count == 0) break;
            }
            GD.Print($"[verify] walk {name}: {(arrived ? "arrived" : "STOPPED")} at {walker.Position}, strayed {stray:0.00} m, closest {closest:0.00} m, blockers moved {string.Join('/', standing.Select((s, i) => NVec3.Distance(s.Position, at[i]).ToString("0.00")))}");
            await Wait(0.5);
            await Shot(dir, "61_" + name + "_end");
            foreach (var c in made) world.Destroy(c);
            made.Clear();
            await Wait(1);
            return arrived;
        }
        bool ok = await Run("pc_clear", true, false);
        ok &= await Run("pc_near8m", true, false, (8, 0));
        ok &= await Run("pc_far18m", true, false, (18, 0));
        ok &= await Run("pc_row18m", true, false, (18, 0), (18, 0.9f), (18, -0.9f));
        ok &= await Run("npc_far18m", false, false, (18, 0));
        ok &= await Run("npc_round_player", false, true, (18, 0));
        return ok;
    }

    /// <summary>
    /// --verify-hench blueprint [--verify-hench-class N] [--verify-ring Label_with_underscores]: the creature joins the player with
    /// experience for two levels; its radial menu, the switch to choosing its levels, the level-up window through every step,
    /// and what it ends at.
    /// </summary>
    async Task<bool> VerifyHench(string dir, LevelUpWindow lvl)
    {
        var world = _server!.World;
        var pc = world.Get<Creature>(_session.ControlledId)!;
        string template = _args.GetValueOrDefault("verify-hench", "nw_bartender");
        Creature? made = null;
        foreach (var t in template.Split(','))
        {
            made = VerifySpawn(world, t, pc.Area!, pc.Position + new NVec3(2, 0, 0), 0);
            GD.Print($"[verify] blueprint {t}: {(made == null ? "not found" : "made")}");
            if (made != null) break;
        }
        if (made is not { } h) return false;
        await Wait(1);
        Game.Society.AssociateService.Add(world, pc, h, Game.Society.AssociateService.Henchman);
        int start = h.TotalLevel;
        h.Experience = Game.Rules.CreatureRules.XPForLevel(world, start + 2);
        world.MarkChanged(h);
        await Wait(2);
        string ClassList() => string.Join(", ", h.Classes.Select(c => $"{c.Class}:{c.Level}"));
        GD.Print($"[verify] henchman {h.Name.Resolve(world.Resources.Talk)} level {start} ({ClassList()}), xp {h.Experience}, feats {h.Feats.Count}, max hp {h.MaxHitPoints}");
        Character.Close();
        var radial = Inventory.Radial!;
        async Task OpenRing(string name)
        {
            if (!_session.Objects.TryGetValue(h.Id, out var view)) { GD.PrintErr("[verify] the henchman is not shown"); return; }
            radial.Open(view, GetViewport().GetVisibleRect().Size / 2);
            await Wait(1.2);
            GD.Print($"[verify] radial {name}: {string.Join(" / ", radial.Labels)}");
            await Shot(dir, "70_" + name);
        }
        async Task<bool> Enter(string label)
        {
            for (int page = 0; page < 4 && !radial.Labels.Contains(label) && radial.Labels.Contains("More"); page++) { radial.Choose("More"); await Wait(0.6); }
            bool ok = radial.Choose(label);
            await Wait(0.8);
            GD.Print($"[verify] radial '{label}': {(ok ? "ok" : "missing or greyed")}; now {string.Join(" / ", radial.Labels)}");
            return ok;
        }
        await OpenRing("root");
        // Where eight-slot rings keep the level entries (RadialMenu.AssociateAbilities); --verify-ring names another.
        string sub = _args.GetValueOrDefault("verify-ring")?.Replace('_', ' ') ?? "Special Abilities";
        await Enter(sub);
        await Shot(dir, "71_actions");
        await Enter("Choose henchman's levels");
        await Wait(1);
        GD.Print($"[verify] manual now {Game.Progression.HenchmanChoice.IsManual(h)}");
        await OpenRing("root2");
        await Enter(sub);
        for (int i = 0; i < radial.Labels.Count; i++)
            if (radial.Labels[i] is "Level up" or "Henchman levels itself") { radial.CaptureHover(i); await Wait(0.4); await Shot(dir, $"72_hover_{i}"); }
        if (!await Enter("Level up")) { lvl.Open(h.Id); GD.PrintErr("[verify] the radial gave no level-up; opened directly"); }
        await Wait(5);
        await Shot(dir, "73_levelup");
        int cls = int.TryParse(_args.GetValueOrDefault("verify-hench-class"), out var wanted) ? wanted : h.Classes[0].Class;
        for (int round = 1; round <= 2; round++)
        {
            if (round == 2) { lvl.Open(h.Id); await Wait(3); cls = h.Classes[0].Class; }
            lvl.SetClass(cls);
            await Wait(1.5);
            if (round == 1) await Shot(dir, "74_class");
            lvl.Recommend("all");
            await Wait(2.5);
            foreach (var step in new[] { LevelUpWindow.Step.Skills, LevelUpWindow.Step.Feats, LevelUpWindow.Step.Spells, LevelUpWindow.Step.Confirm })
            {
                lvl.GoTo(step);
                await Wait(1);
                await Shot(dir, $"75_{round}_{step.ToString().ToLowerInvariant()}");
            }
            lvl.Apply();
            await Wait(4);
            GD.Print($"[verify] henchman round {round} class {cls}: level {h.TotalLevel} ({ClassList()}), feats {h.Feats.Count}, max hp {h.MaxHitPoints}, window {(lvl.Visible ? "STILL OPEN" : "closed")}");
            await Shot(dir, $"76_{round}_after");
        }
        await OpenRing("root3");
        await Enter(sub);
        await Shot(dir, "77_noxp");
        radial.Close();
        return h.TotalLevel == start + 2;
    }
    /// <summary>
    /// --verify-step [--verify-npc blueprint]: the 5-foot step beside an enemy. Logs the chat and the player's position and
    /// health each second: step away (feat 27076 toward a point 1.5 m off), the fight must go on and no extra swing be drawn,
    /// a walk in the same round must be refused, a second step refused, and after 6 s a walk and a step must work.
    /// </summary>
    async Task<bool> VerifyStep(string dir)
    {
        var world = _server!.World;
        var pc = world.Get<Creature>(_session.ControlledId)!;
        var area = pc.Area!;
        world.PnpOffChoice = 0;
        GD.Print($"[verify] pnp 5-foot step on: {world.Pnp(Game.PnpRule.FiveFootStep)}, feat owned: {Game.Rules.CreatureRules.OwnsFeat(world, pc, Game.Combat.FiveFootStep.Feat)}");
        _session.ChatReceived += m => GD.Print($"[verify] chat t={world.Time:0.0}: {m.SpeakerName}: {m.Text}");
        if (VerifyLane(area, pc, 12) is not { } lane) { GD.PrintErr("[verify] no clear lane"); return false; }
        var dirv = NVec3.Normalize(lane.To - lane.From);
        float facing = MathF.Atan2(dirv.Y, dirv.X);
        world.Jump(pc, new Location(area.Id, lane.From, facing * 180 / MathF.PI));
        await Wait(2);
        var foe = VerifySpawn(world, _args.GetValueOrDefault("verify-npc", "nw_goblina"), area, lane.From + dirv * 1.5f, facing + MathF.PI);
        if (foe == null) { GD.PrintErr("[verify] cannot create the enemy"); return false; }
        await Wait(2);
        foe.BaseHitPoints = 300; foe.MaxHitPoints = 300; foe.CurrentHitPoints = 300; world.MarkChanged(foe); GD.Print($"[verify] foe hp set: {foe.CurrentHitPoints}/{foe.MaxHitPoints}");
        string Where() => $"pos {pc.Position.X:0.00},{pc.Position.Y:0.00} (from lane start {NVec3.Distance(pc.Position, lane.From):0.00} m, from foe {NVec3.Distance(pc.Position, foe.Position):0.00} m) hp {pc.CurrentHitPoints}/{pc.MaxHitPoints} foe hp {foe.CurrentHitPoints} incombat {pc.InCombat} rootUntil {pc.StepRootUntil:0.0} now {world.Time:0.0}";
        void Step(string what, NVec3 to)
        {
            _session.Request("use-feat", new { feat = Game.Combat.FiveFootStep.Feat, pos = new[] { to.X, to.Y, to.Z } });
            GD.Print($"[verify] {what}: asked step to {to.X:0.0},{to.Y:0.0}");
        }
        _session.Send(new ActionRequestMessage { Action = ActionKind.Talk, Target = foe.Id }.Write());
        await Wait(3);
        GD.Print("[verify] fighting: " + Where());
        await Shot(dir, "80_fighting");
        var back = lane.From - dirv * 1.5f;
        Step("step 1 away", pc.Position - dirv * 1.5f);
        for (int i = 0; i < 2; i++) { await Wait(1); GD.Print($"[verify] +{i + 1}s after step 1: {Where()}"); if (i == 0) await Shot(dir, "81_stepped"); }
        Step("step 2 (same round?)", pc.Position - dirv * 1.5f);
        await Wait(1);
        GD.Print("[verify] after step 2: " + Where());
        _session.Send(new ActionRequestMessage { Action = ActionKind.MoveTo, Position = pc.Position - dirv * 4, Run = true }.Write());
        await Wait(2);
        GD.Print("[verify] after a walk right after the step: " + Where());
        await Wait(7);
        _session.Send(new ActionRequestMessage { Action = ActionKind.MoveTo, Position = pc.Position - dirv * 2, Run = true }.Write());
        await Wait(3);
        GD.Print("[verify] after a walk 7 s later: " + Where());
        await Shot(dir, "82_walked");
        await Wait(7);
        { var away = dirv; Step("step 3 after a walk, away from the foe", pc.Position + away * 1.5f); }
        await Wait(1);
        GD.Print("[verify] after step 3: " + Where());
        return true;
    }
    /// <summary>
    /// --verify-dragon colourSpellId (19737-19746, gold 19741): the dragon companion of a Dragonkith. Gives the feats and a
    /// matching alignment, then: choose the colour, go to the lair (trial: three intruders), save and load inside, leave and
    /// see the player is back where it was. Chat, area and position are logged at each step.
    /// </summary>
    async Task<bool> VerifyDragon(string dir)
    {
        var world = _server!.World;
        var pc = world.Get<Creature>(_session.ControlledId)!;
        int colour = int.Parse(_args["verify-dragon"]);
        _session.ChatReceived += m => { if (!m.Text.Contains("<c")) GD.Print($"[verify] chat t={world.Time:0.0}: {m.Text}"); };
        pc.LawfulChaotic = colour is 19737 or 19738 or 19742 or 19744 or 19746 ? 10 : 90;
        pc.GoodEvil = colour <= 19741 ? 90 : 10;
        foreach (var f in new[] { 27081, 27082 }) if (!pc.Feats.Contains(f)) pc.Feats.Add(f);
        world.MarkChanged(pc);
        string Where() => $"area {pc.Area?.ResRef ?? "?"} pos {pc.Position.X:0.0},{pc.Position.Y:0.0} incombat {pc.InCombat} dragon {pc.Locals.Objects.GetValueOrDefault("ZH_DK_DRAGON", 0u)} trial {pc.Locals.Ints.GetValueOrDefault("ZH_DK_TRIAL")} hostiles {pc.Area?.Objects.OfType<Creature>().Count(c => c != pc && !c.IsDead)}";
        int feat = colour >= 19742 && colour <= 19746 ? 27082 : 27081;
        async Task Use(string what)
        {
            _session.Request("use-feat", new { feat, sub = colour });
            GD.Print($"[verify] {what}: used feat {feat}/{colour}");
            await Wait(4);
            GD.Print($"[verify]   -> {Where()}");
        }
        GD.Print("[verify] start: " + Where());
        var home = pc.Position; string homeArea = pc.Area!.ResRef;
        await Use("choose colour");
        await Use("first use (go to the lair?)");
        await Shot(dir, "90_lair");
        GD.Print($"[verify] in lair creatures: {string.Join(", ", pc.Area!.Objects.OfType<Creature>().Where(c => c != pc).Select(c => c.Name.Resolve(world.Resources.Talk) + (c.IsDead ? "(dead)" : "")))}");
        _saves!.SaveAs("verify-dragon"); await Wait(3);
        _saves.Open(SaveLoadPanel.Mode.Load); await Wait(2);
        if (!_saves.LoadNamed("verify-dragon")) GD.PrintErr("[verify] no save verify-dragon");
        await Wait(12);
        pc = _server!.World.Get<Creature>(_session.ControlledId)!; world = _server.World;
        GD.Print("[verify] after load in lair: " + Where());
        GD.Print($"[verify] after load creatures: {string.Join(", ", pc.Area!.Objects.OfType<Creature>().Where(c => c != pc).Select(c => c.Name.Resolve(world.Resources.Talk) + (c.IsDead ? "(dead)" : "") + "#" + c.Id))}");
        await Shot(dir, "91_loaded");
        if (_args.ContainsKey("verify-kill"))
        {
            foreach (var c in pc.Area!.Objects.OfType<Creature>().Where(c => c != pc && !c.IsDead && !c.Name.Resolve(world.Resources.Talk).Contains("龙")).ToList()) { c.CurrentHitPoints = -20; world.MarkChanged(c); }
            await Wait(3);
            GD.Print("[verify] after killing the intruders: " + Where());
        }
        await Use("use inside the lair (bond or leave)");
        await Use("use again");
        GD.Print($"[verify] home was {homeArea} {home.X:0.0},{home.Y:0.0}; now: " + Where());
        await Shot(dir, "92_back");
        return true;
    }

    /// <summary>Test entry: spend this level's skill points on the named skills first (by display name), within each skill's cap.</summary>
    static void PutSkills(UI.CharGen.LevelUpWindow lvl, string[] names)
    {
        var f = BindingFlags.Instance | BindingFlags.NonPublic;
        var plan = typeof(UI.CharGen.LevelUpWindow).GetField("_plan", f)?.GetValue(lvl);
        var model = (UI.CharGen.ChargenModel)typeof(UI.CharGen.LevelUpWindow).GetField("_model", f)?.GetValue(lvl);
        if (plan == null || model == null) { GD.Print("[verify] skills: no plan"); return; }
        dynamic p = plan;
        lvl.Choice.Skills.Clear();
        int left = (int)p.SkillAvailable;
        // names are skill ids here (the command line mangles non-ASCII); class skills (cost 1) first
        var ids = names.Select(n => int.Parse(n.Trim())).ToHashSet();
        foreach (var sk in ((System.Collections.IEnumerable)p.Skills).Cast<dynamic>().Where(k => ids.Contains((int)k.Item1)).OrderBy(k => (int)k.Item2))
        {
            int room = (int)sk.Item3 - (int)sk.Item4;
            int take = Math.Min(room, left / Math.Max(1, (int)sk.Item2));
            if (take <= 0) continue;
            lvl.Choice.Skills[(int)sk.Item1] = take;
            left -= take * (int)sk.Item2;
        }
        GD.Print("[verify] skills put: " + string.Join(", ", lvl.Choice.Skills.Select(k => model.SkillName(k.Key) + "+" + k.Value)) + $" (left {left})");
    }

    /// <summary>Test entry: puts armour and shields on the character one by one and prints the reply text, spell failure and a sheet shot.</summary>
    async Task VerifyEquip(string dir, string list)
    {
        var world = _server!.World;
        var pc = world.Get<Creature>(_session.ControlledId)!;
        _session.ChatReceived += m => { GD.Print($"[verify] chat: {m.Text}"); var shown = OpenWinter.Client.Gameplay.ChatPhrases.Line(m.Text, OpenWinter.Client.UI.Kit.UiLanguage.T); if (shown != m.Text) GD.Print($"[verify] chat shown: {shown}"); };
        _session.NotifyReceived += n => { if (n.Kind is "message" or "float-text") GD.Print($"[verify] notify {n.Kind}: {n.Json}"); };
        int step = 0;
        foreach (var entry in list.Split(','))
        {
            var parts = entry.Split(':');           // resref[:slot]  (slot 1 chest, 5 left hand); "-" takes slot off
            string resref = parts[0];
            int slot = parts.Length > 1 ? int.Parse(parts[1]) : 1;
            step++;
            if (resref.StartsWith("cs="))
            {
                // cast a spell by label part (spells.2da Label), through the same request the HUD uses, at yourself
                var tbl = world.Resources.TwoDA("spells");
                int id = -1;
                for (int r0 = 0; r0 < tbl.RowCount && id < 0; r0++) if (tbl.Get(r0, "Label").Contains(resref[3..], StringComparison.OrdinalIgnoreCase)) id = r0;
                GD.Print($"[verify] eq{step}: cast {resref[3..]} = spell {id}");
                if (id >= 0) _session.Request("cast-spell", new { spell = id, target = pc.Id });
                await Wait(4);
                await Shot(dir, $"30_eq{step}");
                continue;
            }
            if (resref == "drop")
            {
                // Request 448: the right-hand weapon dropped, its visual effects lying with it on the ground; a close shot from above.
                var held = pc.Equipment.TryGetValue(EquipSlot.Bit(4), out var r1) ? r1 : null;
                GD.Print($"[verify] eq{step}: drop {(held == null ? "nothing (no weapon in the right hand)" : held.Name.Resolve(world.Resources.Talk) + " fx " + string.Join("/", held.Properties.Where(p => p.Type == OpenWinter.Game.Objects.ItemFactory.PropertyVisualEffect).Select(p => p.SubType)))}");
                if (held != null) _session.Request("drop", new { item = held.Id });
                await Wait(3);
                _camera.Distance = 2.0f;
                _camera.HeightOffset = 0.2f;
                _camera.Pitch = Mathf.DegToRad(-50);
                _camera.Snap();
                await Wait(2);
                await Shot(dir, $"30_eq{step}");
                continue;
            }
            if (resref.StartsWith("vfx="))
            {
                // Request 448: a visual effect property (iprp_visualfx row) laid on the right-hand weapon for a minute, as a
                // spell would; "vfx=-" takes them all off. The server sends the wearer's look again.
                var held = pc.Equipment.TryGetValue(EquipSlot.Bit(4), out var r0) ? r0 : null;
                var fxs = world.System<OpenWinter.Game.Rules.EffectSystem>();
                if (held == null) GD.Print($"[verify] eq{step}: no weapon in the right hand");
                else if (resref == "vfx=-")
                {
                    held.Properties.RemoveAll(p => p.Type == OpenWinter.Game.Objects.ItemFactory.PropertyVisualEffect);
                    world.MarkChanged(pc);
                    GD.Print($"[verify] eq{step}: visual effects off");
                }
                else
                {
                    int row = int.Parse(resref[4..]);
                    held.Properties.RemoveAll(p => p.Type == OpenWinter.Game.Objects.ItemFactory.PropertyVisualEffect);
                    fxs.AddItemProperty(held, new OpenWinter.Game.Scripting.ItemProperty { Type = OpenWinter.Game.Objects.ItemFactory.PropertyVisualEffect, SubType = row }, 1, 60);
                    GD.Print($"[verify] eq{step}: visual effect {row} on {held.Name.Resolve(world.Resources.Talk)}");
                }
                // The notice off the screen and the camera close in front, so the blade is seen.
                foreach (var notice in GetTree().Root.FindChildren("HandbookNotice", "", true, false)) notice.QueueFree();
                _camera.Yaw = (_session.Controlled?.Rotation.Z ?? 0) + Mathf.Pi;
                _camera.Distance = 2.4f;
                _camera.HeightOffset = 1.1f;
                _camera.Pitch = Mathf.DegToRad(-8);
                _camera.Snap();
                await Wait(3);
                await Shot(dir, $"30_eq{step}");
                continue;
            }
            if (resref == "info")
            {
                // feats that matter here, with the uses the server says are left
                var feats = world.Resources.TwoDA("feat");
                foreach (int f in pc.Feats.Concat(OpenWinter.Game.Rules.CreatureRules.BonusFeats(world, pc)).Distinct())
                {
                    int max = OpenWinter.Game.Rules.CreatureRules.MaxFeatUses(world, pc, f);
                    string label = feats.Get(f, "LABEL");
                    if (max > 0 || label.Contains("Familiar", StringComparison.OrdinalIgnoreCase) || label.Contains("Armor", StringComparison.OrdinalIgnoreCase) || label.Contains("ZH_", StringComparison.OrdinalIgnoreCase))
                        GD.Print($"[verify] eq{step}: feat {f} {label} = {world.Resources.Talk.Get((uint)feats.GetInt(f, "FEAT", 0))} uses {OpenWinter.Game.Rules.CreatureRules.RemainingFeatUses(world, pc, f)}/{max}");
                }
                GD.Print($"[verify] eq{step}: {CasterLevels()}");
                GD.Print($"[verify] eq{step}: companions {OpenWinter.Game.Society.AssociateService.Count(world, pc, OpenWinter.Game.Society.AssociateService.AnimalCompanion)}, lost mark {pc.Locals.Ints.GetValueOrDefault("OW_COMPANION_LOST")}, long cast left {pc.Locals.Ints.GetValueOrDefault("OW_LONGCAST_LEFT")} s");
                continue;
            }
            if (resref is "kill" or "dismiss" or "restore")
            {
                var friend = OpenWinter.Game.Society.AssociateService.AllAssociates(world, pc).FirstOrDefault(a => a.AssociateType == OpenWinter.Game.Society.AssociateService.AnimalCompanion);
                if (resref == "restore") OpenWinter.Game.Rules.CreatureRules.RestoreFeatUses(world, pc);
                else if (friend == null) GD.Print($"[verify] eq{step}: no animal companion");
                else if (resref == "kill") OpenWinter.Game.Combat.Death.Kill(world, friend, null);
                else OpenWinter.Game.Society.AssociateService.Command(world, pc, friend, OpenWinter.Game.Society.AssociateService.CommandUnsummonCompanion);
                GD.Print($"[verify] eq{step}: {resref}");
                await Wait(4);
                await Shot(dir, $"30_eq{step}");
                continue;
            }
            if (resref.StartsWith("use=") || resref.StartsWith("cast="))
            {
                var kv = resref.Split('=');
                var args = kv[1].Split('/');
                if (kv[0] == "use") _session.Request("use-feat", args.Length > 1 ? new { feat = int.Parse(args[0]), sub = int.Parse(args[1]) } : new { feat = int.Parse(args[0]), sub = 0 });
                else _session.Send(new ChatSendMessage { Text = "/cast " + args[0] }.Write());
                GD.Print($"[verify] eq{step}: {resref}");
                await Wait(4);
                await Shot(dir, $"30_eq{step}");
                continue;
            }
            if (resref == "-")
            {
                var worn = pc.Equipment.TryGetValue(EquipSlot.Bit(slot), out var w0) ? w0 : null;
                if (worn != null) { world.Inventory.Unequip(pc, worn); }
                GD.Print($"[verify] eq{step}: took slot {slot} off ({worn?.Name.Resolve(world.Resources.Talk) ?? "nothing"})");
            }
            else
            {
                var item = world.Inventory.CreateOn(resref, pc, 1, "");
                if (item == null) { GD.Print($"[verify] eq{step}: no blueprint {resref}"); continue; }
                bool ok = world.Inventory.Equip(pc, item, slot);
                GD.Print($"[verify] eq{step}: {resref} = {item.Name.Resolve(world.Resources.Talk)} slot {slot} equipped {ok}");
            }
            await Wait(1.5);
            GD.Print($"[verify]   -> arcane failure {OpenWinter.Game.Rules.CreatureRules.ArcaneSpellFailure(world, pc)}, ac {OpenWinter.Game.Rules.CreatureRules.ArmorClass(world, pc)}");
            await Shot(dir, $"30_eq{step}");
        }
    }

    string CasterLevels()
    {
        var world = _server!.World;
        var pc = world.Get<Creature>(_session.ControlledId)!;
        return string.Join(", ", new[] { 3, 10, 9, 263 }.Select(c => $"class {c}: CL {OpenWinter.Game.Rules.CreatureRules.CasterLevel(world, pc, c)} slots " + string.Join("/", Enumerable.Range(0, 5).Select(l => OpenWinter.Game.Rules.CreatureRules.SpellSlotBreakdown(world, pc, c, l).Total.ToString()))));
    }

    /// <summary>Test entry: picks the spells the plan still wants for a class (first choices), then asks the server to judge again.</summary>
    static void FillSpells(UI.CharGen.LevelUpWindow lvl, int cls)
    {
        var f = BindingFlags.Instance | BindingFlags.NonPublic;
        dynamic plan = typeof(UI.CharGen.LevelUpWindow).GetField("_plan", f)?.GetValue(lvl);
        if (plan == null) return;
        foreach (var pick in ((System.Collections.IEnumerable)plan.Spells).Cast<dynamic>())
        {
            GD.Print($"[verify] pick class {(int)pick.Class} any {(int)pick.AnyLevel} max {(int)pick.MaxLevel} perLevel {string.Join(",", ((System.Collections.IEnumerable)pick.PerLevel).Cast<dynamic>().Select(k => $"{(int)k.Key}:{(int)k.Value}"))}");
            if ((int)pick.Class != cls) continue;
            foreach (var kv in ((System.Collections.IEnumerable)pick.PerLevel).Cast<dynamic>())
            {
                int level = (int)kv.Key, need = (int)kv.Value;
                if (need <= 0) continue;
                var have = lvl.Choice.Spells.TryGetValue(level, out var l0) ? l0 : (lvl.Choice.Spells[level] = new List<int>());
                var choices = (List<int>)pick.Choices[level];
                foreach (int sp in choices.Where(c => !have.Contains(c)).Take(need)) have.Add(sp);
                GD.Print($"[verify] spells level {level}: now {string.Join(",", have)}");
            }
        }
        typeof(UI.CharGen.LevelUpWindow).GetMethod("Validate", f)?.Invoke(lvl, new object[] { false });
    }
}
