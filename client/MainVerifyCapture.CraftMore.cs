using Godot;
using OpenWinter.Game;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;
using OpenWinter.Net;

namespace OpenWinter.Client;

public partial class Main
{
    /// <summary>
    /// Part of --verify-mcraft with OW_VERIFY_CRAFT_MORE set: brittlebone on a skeleton, embalming fire on a zombie, crackle
    /// powder underfoot, the drugs a minute on, every dragoncraft entry, and voice mimicry.
    /// </summary>
    async Task VerifyCraftMore(string dir, World world, Creature maker)
    {
        foreach (var folder in (System.Environment.GetEnvironmentVariable("OW_VERIFY_EXTRA") ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries))
            world.Resources.AddFirst(new OpenWinter.Aurora.Resources.DirectorySource(folder));
        var area = maker.Area!;
        var at = maker.Position + new System.Numerics.Vector3(5, 0, 0);
        void Tough(Creature c) { if (c.HitPointOffset < 300) c.HitPointOffset = 300; CreatureRules.SyncHitPoints(world, c); c.CurrentHitPoints = c.MaxHitPoints; }
        async Task<Creature> Spawn(string resref, System.Numerics.Vector3 p, bool tough = true)
        {
            var c = VerifySpawn(world, resref, area, p, 0)!;
            c.Faction = 1;
            await Wait(0.5);
            if (tough) Tough(c);
            return c;
        }
        string Gained(Creature c, HashSet<object> had) => string.Join(",", c.Effects.Where(e => !had.Contains(e)).Select(e => $"{e.Type}:{e.Ints[0]}/{e.Ints[1]}").Take(14));
        string Gear(Creature c) => string.Join(" ", world.Inventory.AllItems(c).Select(i => $"{i.ResRef}({i.Properties.Count()})"));
        bool Use(Creature user, string resref, uint target, Location loc)
        {
            world.Inventory.CreateOn(world.Items.FromBlueprint(resref)!, user, 1, "");
            var held = world.Inventory.AllItems(user).First(i => i.ResRef == resref);
            return world.Inventory.UseItemProperty(user, held, held.Properties.First(p => p.Type == OpenWinter.Game.Inventory.ItemRules.PropCastSpell), target, loc, true);
        }
        Tough(maker);

        // brittlebone: the coating, then what the bones do when the skeleton dies
        {
            var bones = await Spawn("nw_skelchief", at, tough: false);
            var by = await Spawn("nw_oldman", at + new System.Numerics.Vector3(0, 1.2f, 0));
            var had = bones.Effects.Cast<object>().ToHashSet();
            string before = Gear(bones);
            Use(maker, "prc_brittlebn", bones.Id, bones.Location);
            await Wait(2.0);
            GD.Print($"[verify] craftmore brittle: effects [{Gained(bones, had)}], gear {before} => {Gear(bones)}");
            GD.Print($"[verify] craftmore brittle locals: {string.Join(";", bones.Locals.Ints.Keys.Concat(bones.Locals.Strings.Keys).Where(k => k.Contains("brtbn") || k.Contains("event")))}");
            int hp = by.CurrentHitPoints;
            OpenWinter.Game.Combat.Death.Kill(world, bones, null);
            await Wait(3.0);
            GD.Print($"[verify] craftmore brittle death: skeleton HD {bones.TotalLevel}, bystander -{hp - by.CurrentHitPoints}");
            world.Destroy(by);
        }
        // embalming fire: coat a zombie, hit it, and see it burn
        {
            var zombie = await Spawn("nw_zombie01", at);
            string before = Gear(zombie);
            Use(maker, "prc_it_emblmfr", zombie.Id, zombie.Location);
            await Wait(2.0);
            GD.Print($"[verify] craftmore embalm: gear {before} => {Gear(zombie)}");
            GD.Print($"[verify] craftmore embalm locals: {string.Join(";", zombie.Locals.Ints.Keys.Concat(zombie.Locals.Strings.Keys).Where(k => k.Contains("embf") || k.Contains("event")))}");
            var hitter = await Spawn("nw_oldman", at + new System.Numerics.Vector3(1, 0, 0));
            hitter.Faction = 2;
            hitter.Abilities[0] = 40;
            var had = zombie.Effects.Cast<object>().ToHashSet();
            int hp = zombie.CurrentHitPoints;
            for (int n = 0; n < 5 && zombie.CurrentHitPoints == hp; n++)
            {
                hitter.Actions.Insert(0, new OpenWinter.Game.Combat.AttackAction { Target = zombie.Id });
                await Wait(6.0);
            }
            await Wait(2.0);
            GD.Print($"[verify] craftmore embalm struck: zombie -{hp - zombie.CurrentHitPoints}, effects [{Gained(zombie, had)}]");
            world.Destroy(hitter);
            world.Destroy(zombie);
        }
        // crackle powder: spread it, walk in
        {
            var spot = new Location(area.Id, maker.Position + new System.Numerics.Vector3(-5, 0, 0), 0);
            Use(maker, "prc_it_crcklpdr", GameObject.InvalidId, spot);
            await Wait(1.5);
            var walker = await Spawn("nw_oldman", maker.Position + new System.Numerics.Vector3(-10, 0, 0));
            var had = walker.Effects.Cast<object>().ToHashSet();
            world.Jump(walker, spot);
            await Wait(3.0);
            GD.Print($"[verify] craftmore crackle inside: [{Gained(walker, had)}] tags {string.Join(",", walker.Effects.Where(e => !had.Contains(e)).Select(e => e.Tag))}");
            GD.Print($"[verify] craftmore crackle: spot {spot.Position}, walker {walker.Position}");
            world.Jump(walker, new Location(area.Id, maker.Position + new System.Numerics.Vector3(3, -4, 0), 0));
            await Wait(7.0);
            GD.Print($"[verify] craftmore crackle: moved to {walker.Position}, {System.Numerics.Vector3.Distance(walker.Position, spot.Position)} m off; areas {string.Join(" ", world.AllObjects.OfType<OpenWinter.Game.Objects.AreaOfEffect>().Select(o => $"{o.Position}"))}");
            GD.Print($"[verify] craftmore crackle outside again: [{Gained(walker, had)}]");
            world.Destroy(walker);
        }
        // the drugs, all at once, read at once and after 75 seconds (OW_VERIFY_CRAFT_MORE=drugs)
        if (System.Environment.GetEnvironmentVariable("OW_VERIFY_CRAFT_MORE") == "drugs")
        {
            string Scores(Creature c) => string.Join("/", Enumerable.Range(0, 6).Select(a => CreatureRules.AbilityScore(world, c, a)));
            var taken = new List<(string Resref, Creature Who, string Scores, HashSet<object> Had)>();
            int n = 0;
            foreach (var drug in new[] { "prc_agony", "prc_baccaran", "prc_devilweed", "prc_luhix", "prc_mshrm_pwdr", "prc_sannish", "prc_terran_brndy", "prc_vodare" })
            {
                var who = await Spawn("nw_oldman", maker.Position + new System.Numerics.Vector3(-3 + 1.5f * n++, 6, 0));
                var had = who.Effects.Cast<object>().ToHashSet();
                taken.Add((drug, who, Scores(who), had));
                Use(who, drug, who.Id, who.Location);
                await Wait(0.5);
                GD.Print($"[verify] craftmore drug {drug} at once: {taken[^1].Scores} -> {Scores(who)} [{Gained(who, had)}]");
            }
            await Wait(75);
            foreach (var t in taken)
            {
                GD.Print($"[verify] craftmore drug {t.Resref} after: {t.Scores} -> {Scores(t.Who)} hp {t.Who.CurrentHitPoints}/{t.Who.MaxHitPoints} [{Gained(t.Who, t.Had)}]");
                world.Destroy(t.Who);
            }
        }
        // dragoncraft: every entry, with the feat
        {
            world.Module.Locals.Ints[ItemCrafting.VarTime] = 0;
            var rows = world.Resources.TwoDA("skills").RowCount;
            if (maker.Skills == null || maker.Skills.Length < rows) { var more = new int[rows]; maker.Skills?.CopyTo(more, 0); maker.Skills = more; }
            for (int i = 0; i < rows; i++) maker.Skills[i] = 90;
            int feat = MundaneDragoncraft.FeatRow(world);
            var entries = MundaneDragoncraft.Entries(world);
            var options = MundaneCraft.Options(world).ToList();
            GD.Print($"[verify] craftmore dragon: feat row {feat}, entries {entries.Count}, own items offered {options.Count(o => o.Part == MundaneCraft.Part.Dragon)}");
            if (feat >= 0 && !maker.Feats.Contains(feat)) maker.Feats.Add(feat);
            foreach (var e in entries)
            {
                var own = MundaneDragoncraft.OwnItems.FirstOrDefault(x => x.Label == e.Label);
                var option = own.Resref != null ? options.FirstOrDefault(o => o.Key == "drg:" + own.Resref)
                    : options.FirstOrDefault(o => MundaneDragoncraft.Eligible(world, o).Any(x => x.Label == e.Label));
                if (option == null) { GD.Print($"[verify] craftmore dragon {e.Label}: nothing to make it from"); continue; }
                maker.Gold = 1000000;
                var had = world.Inventory.AllItems(maker).Select(i => i.Id).ToHashSet();
                var plan = MundaneCraft.Evaluate(world, maker, option.Key, "", false, false, 0, e.Label, "red");
                bool began = plan.Problems.Count == 0 && MundaneCraft.Begin(world, maker, option.Key, "", false, false, 0, e.Label, "red");
                var got = world.Inventory.AllItems(maker).Where(i => !had.Contains(i.Id)).ToList();
                GD.Print($"[verify] craftmore dragon {e.Label} on {option.Key}: began {began} {string.Join(";", plan.Problems)} paid {1000000 - maker.Gold}, got {string.Join(" ", got.Select(i => $"{i.ResRef}[{string.Join(",", i.Locals.Strings.Select(k => k.Key + "=" + k.Value).Concat(i.Locals.Ints.Select(k => k.Key + "=" + k.Value)).Where(k => (k.StartsWith("OW_") || k.StartsWith("ZH_")) && !k.StartsWith("OW_TRACE")))}]"))}");
                foreach (var i in got) world.Inventory.DestroyItem(i);
                await Wait(0.1);
            }
        }
        // acidic fire's next round: it burns, and the one burning can try to put it out (interface 714)
        {
            var fire = world.System<ForkBurning>();
            for (int n = 0; n < 6; n++)
            {
                var burnt = await Spawn("nw_oldman", at);
                Use(maker, "prc_it_acidfire", burnt.Id, burnt.Location);
                await Wait(1.0);
                if (!fire.IsBurning(burnt)) { GD.Print($"[verify] craftmore burn {n}: not burning (missed, or the old script)"); world.Destroy(burnt); continue; }
                int hp = burnt.CurrentHitPoints;
                int result = n % 2 == 0 ? fire.Douse(burnt) : -99;   // every other one tries; the rest are left to themselves
                await Wait(8.0);
                GD.Print($"[verify] craftmore burn {n}: douse {result}, still burning {fire.IsBurning(burnt)}, next round -{hp - burnt.CurrentHitPoints}");
                world.Destroy(burnt);
            }
        }
        // dragon blood elixirs: each kind drunk once
        {
            var entry = MundaneDragoncraft.Find(world, MundaneDragoncraft.Elixir);
            int n = 0;
            foreach (var d in MundaneDragoncraft.Dragons)
            {
                if (entry == null) break;
                var who = await Spawn("nw_oldman", maker.Position + new System.Numerics.Vector3(-6 + 1.5f * n++, 8, 0));
                var item = world.Items.FromBlueprint("zh_dc_elixir")!;
                MundaneDragoncraft.Mark(world, item, entry, d.Energy, d.Kind);
                world.Inventory.CreateOn(item, who, 1, "");
                var held = world.Inventory.AllItems(who).First(i => i.ResRef == "zh_dc_elixir");
                var had = who.Effects.Cast<object>().ToHashSet();
                var prop = held.Properties.FirstOrDefault(p => p.Type == OpenWinter.Game.Inventory.ItemRules.PropCastSpell);
                bool ok = prop != null && world.Inventory.UseItemProperty(who, held, prop, who.Id, who.Location, true);
                await Wait(1.0);
                GD.Print($"[verify] craftmore elixir {d.Kind}: used {ok}, str {CreatureRules.AbilityScore(world, who, 0)} cha {CreatureRules.AbilityScore(world, who, 5)}, [{Gained(who, had)}] temporary powers {ForkTempSpellLike.Count(world, who)} locals {string.Join(",", who.Locals.Ints.Keys.Where(k => k.StartsWith("OW_") || k.StartsWith("ZH_")))}");
                world.Destroy(who);
            }
        }
        // alchemist's fire's next round (the same interface), and what the flask says
        {
            var fire = world.System<ForkBurning>();
            GD.Print($"[verify] craftmore alchfire text: {world.Items.FromBlueprint("x1_wmgrenade002")!.Description}");
            int burned = 0;
            for (int n = 0; n < 8 && burned < 3; n++)
            {
                var burnt = await Spawn("nw_oldman", at);
                var near = await Spawn("nw_oldman", at + new System.Numerics.Vector3(0, 1.2f, 0));
                int h0 = burnt.CurrentHitPoints, n0 = near.CurrentHitPoints;
                Use(maker, "x1_wmgrenade002", burnt.Id, burnt.Location);
                await Wait(1.0);
                bool lit = fire.IsBurning(burnt);
                int h1 = burnt.CurrentHitPoints;
                await Wait(8.0);
                GD.Print($"[verify] craftmore alchfire {n}: hit -{h0 - h1}, burning {lit}, next round -{h1 - burnt.CurrentHitPoints}, still {fire.IsBurning(burnt)}, near -{n0 - near.CurrentHitPoints} burning {fire.IsBurning(near)}");
                if (lit) burned++;
                world.Destroy(burnt);
                world.Destroy(near);
            }
        }
        // voice mimicry: hear someone, take the voice, speak
        {
            var other = await Spawn("nw_shopkeep", maker.Position + new System.Numerics.Vector3(2, 0, 0));
            other.Faction = 2;
            string name = other.Name.Resolve(world.Resources.Talk);
            maker.Locals.Ints[ForkVoiceMimicry.Local] = 1;
            var voices = world.System<ForkVoiceMimicry>();
            world.Speak(other, "hello", 0);
            await Wait(1.0);
            GD.Print($"[verify] craftmore voice heard: {string.Join(",", voices.Heard(maker).Select(h => h.Name))}");
            _session.Send(new ChatSendMessage { Text = "/mimic " + name }.Write());
            await Wait(1.0);
            _session.Send(new ChatSendMessage { Text = "who goes there" }.Write());
            await Wait(1.5);
            GD.Print($"[verify] craftmore voice worn: {voices.Wearing(maker) == other.Id}, a listener sees '{voices.NameFor(maker, other)}'");
            await Shot(dir, "craftmore_voice");
            _session.Send(new ChatSendMessage { Text = "/mimic off" }.Write());
            await Wait(1.0);
            GD.Print($"[verify] craftmore voice off: {voices.Wearing(maker) == 0}");
            world.Destroy(other);
        }
        // the home notice would cover the screenshots
        foreach (var notice in GetTree().Root.FindChildren("Home*Notice*", "", true, false)) notice.QueueFree();
        // the radial's "put out the fire" on oneself, with a Reflex save that can't well fail (a natural 1 still does)
        {
            var fire = world.System<ForkBurning>();
            int dex = maker.Abilities[1];
            maker.Abilities[1] = 60;
            var radial = Inventory.Radial!;
            for (int n = 0; n < 4; n++)
            {
                Tough(maker);
                fire.Ignite(maker, 5, null, 1, 4, 15);
                await Wait(1.0);
                if (!_session.Objects.TryGetValue(maker.Id, out var view)) { GD.Print("[verify] craftmore douse: the player is not shown"); break; }
                radial.Open(view, GetViewport().GetVisibleRect().Size / 2);
                await Wait(1.5);
                GD.Print($"[verify] craftmore douse radial: burning {fire.IsBurning(maker)}, ring {string.Join(" / ", radial.Labels)}");
                if (n == 0) await Shot(dir, "craftmore_douse_ring");
                for (int page = 0; page < 4 && !radial.Labels.Contains("Put out the fire") && radial.Labels.Contains("More"); page++) { radial.Choose("More"); await Wait(0.8); GD.Print($"[verify] craftmore douse radial more: {string.Join(" / ", radial.Labels)}"); }
                foreach (var notice in GetTree().Root.FindChildren("Home*Notice*", "", true, false)) notice.QueueFree();
                await Wait(0.3);
                if (n == 0) await Shot(dir, "craftmore_douse_more");
                bool pressed = radial.Choose("Put out the fire");
                await Wait(1.5);
                bool still = fire.IsBurning(maker);
                GD.Print($"[verify] craftmore douse press: pressed {pressed}, still burning {still}");
                if (n == 0) await Shot(dir, "craftmore_douse_after");
                if (pressed && !still) break;
                fire.Extinguish(maker);
                await Wait(7.0);
            }
            maker.Abilities[1] = dex;
            fire.Extinguish(maker);
        }
        // red, gold and green dragon blood: the player drinks, then uses the power it gave
        {
            var entry = MundaneDragoncraft.Find(world, MundaneDragoncraft.Elixir);
            var spells = world.Resources.TwoDA("spells");
            string Ready(int s) => string.Join("", maker.SpellAbilities.Where(a => a.Spell == s).Select(a => a.Ready ? "+" : "-"));
            // gold's power has forms: they are picked from the radial menu, as a player would (interface 773)
            foreach (var (kind, spell, form) in new[] { ("red", 21502, false), ("green", 2753, false), ("green", 2753, false), ("green", 2753, false), ("gold", 130, true) })
            {
                if (entry == null) break;
                await Wait(7.0);
                Tough(maker);
                ForkTempSpellLike.End(world, maker, "OW_DRAGON_ELIXIR");
                var d = MundaneDragoncraft.Dragons.First(x => x.Kind == kind);
                var item = world.Items.FromBlueprint("zh_dc_elixir")!;
                MundaneDragoncraft.Mark(world, item, entry, d.Energy, d.Kind);
                world.Inventory.CreateOn(item, maker, 1, "");
                var held = world.Inventory.AllItems(maker).First(i => i.ResRef == "zh_dc_elixir");
                world.Inventory.UseItemProperty(maker, held, held.Properties.First(p => p.Type == OpenWinter.Game.Inventory.ItemRules.PropCastSpell), maker.Id, maker.Location, true);
                await Wait(7.0);
                var target = await Spawn("nw_oldman", at);
                target.Abilities[4] = 1;
                target.Abilities[3] = 14;
                var subs = Enumerable.Range(1, 8).Select(i => spells.GetInt(spell, "SubRadSpell" + i, -1)).Where(s => s >= 0).ToList();
                int cast = form && subs.Count > 0 ? subs[0] : spell;
                var hadT = target.Effects.Cast<object>().ToHashSet();
                var hadM = maker.Effects.Cast<object>().ToHashSet();
                int hp = target.CurrentHitPoints, powers = ForkTempSpellLike.Count(world, maker);
                GD.Print($"[verify] craftmore power {kind}: spell {spell} '{spells.Get(spell, "Label")}' script {spells.Get(cast, "ImpactScript")}, choices {string.Join(",", subs)}, powers {powers}, casting {cast}, ready {Ready(spell)}");
                if (!form) _session.Request("cast-spell", new { spell = cast, target = target.Id });
                else if (_session.Objects.TryGetValue(maker.Id, out var self))
                {
                    var radial = Inventory.Radial!;
                    string Name(int s) => world.Resources.TlkString((uint)spells.GetInt(s, "Name", 0));
                    foreach (var notice in GetTree().Root.FindChildren("Home*Notice*", "", true, false)) notice.QueueFree();
                    radial.Open(self, GetViewport().GetVisibleRect().Size / 2);
                    await Wait(1.5);
                    foreach (var step in new[] { "Cast Spell", "Spellcasting Abilities", Name(spell), Name(cast) })
                    {
                        GD.Print($"[verify] craftmore forms ring: {string.Join(" / ", radial.Labels)}");
                        if (step == Name(cast)) await Shot(dir, "craftmore_forms");
                        bool chosen = radial.Choose(step);
                        GD.Print($"[verify] craftmore forms choose '{step}': {chosen}");
                        if (!chosen) break;
                        await Wait(1.0);
                    }
                }
                await Wait(1.5);
                if (kind == "red") await Shot(dir, "craftmore_power_" + kind);
                await Wait(5.0);
                if (kind != "red") await Shot(dir, "craftmore_power_" + kind);
                GD.Print($"[verify] craftmore power {kind} cast: ready now {Ready(spell)}, polymorphed {maker.PolymorphForm != null}, target -{hp - target.CurrentHitPoints} [{Gained(target, hadT)}], player [{Gained(maker, hadM)}]");
                if (maker.PolymorphForm != null) { _session.Request("cancel-polymorph"); await Wait(2.0); }
                GD.Print($"[verify] craftmore power {kind} after: polymorphed {maker.PolymorphForm != null}");
                world.Destroy(target);
            }
        }
        foreach (var notice in GetTree().Root.FindChildren("Home*Notice*", "", true, false)) notice.QueueFree();
        // the craft window's race abilities group, without the feat it asks and with it
        {
            static IEnumerable<Node> All(Node n) => n.GetChildren().SelectMany(c => All(c).Prepend(c));
            var options = MundaneCraft.RaceOptions(world).ToList();
            GD.Print($"[verify] craftmore race options: {options.Count} {string.Join(",", options.Select(o => o.Key))}");
            foreach (var other in All(GetTree().Root).OfType<UI.EnchantWindow>()) other.Visible = false;
            foreach (var (shot, with) in new[] { ("without", false), ("with", true) })
            {
                if (options.Count == 0) break;
                var table = world.Resources.TwoDA(MundaneCraft.RaceTable);
                int feat = table.GetInt(0, "Feat", -1);
                if (feat >= 0) { if (with) maker.Feats.Add(feat); else maker.Feats.Remove(feat); }
                _session.Request("mcraft-open", new { });
                await Wait(2.0);
                var win = All(GetTree().Root).OfType<UI.MundaneCraftWindow>().First();
                win.Visible = true;
                All(win).OfType<Button>().First(b => b.Name.ToString() == "McraftMakeTab" && !b.IsQueuedForDeletion()).EmitSignal(BaseButton.SignalName.Pressed);
                await Wait(1.0);
                var button = All(win).OfType<Button>().FirstOrDefault(b => b.Name.ToString() == "McraftItem" + options[0].Key.Replace(':', '_') && !b.IsQueuedForDeletion());
                GD.Print($"[verify] craftmore race {shot}: button {button != null}, need '{MundaneCraft.RaceNeed(world, maker, options[0])}'");
                if (button == null) break;
                button.EmitSignal(BaseButton.SignalName.Pressed);
                await Wait(1.5);
                button = All(win).OfType<Button>().First(b => b.Name.ToString() == "McraftItem" + options[0].Key.Replace(':', '_') && !b.IsQueuedForDeletion());
                for (Node? p = button.GetParent(); p != null; p = p.GetParent())
                    if (p is ScrollContainer scroll) { scroll.EnsureControlVisible(button); break; }
                await Wait(1.0);
                await Shot(dir, "craftmore_race_" + shot);
                win.Visible = false;
            }
        }
        GD.Print("[verify] craftmore done");
    }
}
