using Godot;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;

namespace OpenWinter.Client;

public partial class Main
{
    /// <summary>
    /// Part of --verify-mcraft: uses every alchemical item once on a fresh creature (thrown things at one, with another
    /// 1.5 m off for the splash; the rest by it on itself) and prints what it did: hit points lost and effects gained.
    /// </summary>
    async Task VerifyCraftUse(OpenWinter.Game.World world, Creature maker)
    {
        // data not yet packed (A's rebuild): OW_VERIFY_EXTRA lists folders to try it from
        foreach (var folder in (System.Environment.GetEnvironmentVariable("OW_VERIFY_EXTRA") ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries))
            world.Resources.AddFirst(new OpenWinter.Aurora.Resources.DirectorySource(folder));
        var area = maker.Area!;
        var spells = world.Resources.TwoDA("spells");
        var iprp = world.Resources.TwoDA("iprp_spells");
        var at = maker.Position + new System.Numerics.Vector3(5, 0, 0);
        // room to take every blow: hit points are worked out again from this
        void Tough(Creature c) { if (c.HitPointOffset < 300) c.HitPointOffset = 300; CreatureRules.SyncHitPoints(world, c); c.CurrentHitPoints = c.MaxHitPoints; }
        Creature? Subject(System.Numerics.Vector3 p)
        {
            var c = VerifySpawn(world, "nw_oldman", area, p, 0);
            if (c != null) { c.Faction = 1; Tough(c); }   // hostile, so grenades may hurt it
            return c;
        }
        int Hp(Creature c) => CreatureRules.CurrentHitPoints(world, c);
        string Gained(Creature c, HashSet<object> had) =>
            string.Join(",", c.Effects.Where(e => !had.Contains(e)).Select(e => $"{e.Type}:{e.Ints[0]}/{e.Ints[1]}").Take(12));

        var all = MundaneCraft.Alchemical.Concat(MundaneCraft.OldAlchemical).ToList();
        foreach (var entry in all)
        {
            var probe = world.Items.FromBlueprint(entry.Resref);
            var prop = probe?.Properties.FirstOrDefault(p => p.Type == OpenWinter.Game.Inventory.ItemRules.PropCastSpell);
            if (probe == null || prop == null) { GD.Print($"[verify] craftuse {entry.Resref}: no item or no cast property"); continue; }
            int spell = iprp.GetInt(prop.SubType, "SpellIndex", -1);
            string script = spell >= 0 ? spells.Get(spell, "ImpactScript") : "";
            bool thrown = probe.BaseItem is 81 or 79 && entry.Resref != "prc_it_antitox";
            int tries = thrown ? 4 : 1;
            string best = "";
            int bestScore = -1;
            for (int n = 0; n < tries; n++)
            {
                var target = Subject(at);
                var near = Subject(at + new System.Numerics.Vector3(0, 1.2f, 0));
                var user = thrown ? maker : target;
                if (target == null || near == null || user == null) break;
                await Wait(0.5);
                Tough(target); Tough(near); Tough(maker);
                var item = world.Items.FromBlueprint(entry.Resref)!;
                world.Inventory.CreateOn(item, user, 1, "");
                var held = world.Inventory.AllItems(user).FirstOrDefault(i => i.ResRef == entry.Resref) ?? item;
                var use = held.Properties.First(p => p.Type == OpenWinter.Game.Inventory.ItemRules.PropCastSpell);
                var hadT = target.Effects.Cast<object>().ToHashSet();
                var hadN = near.Effects.Cast<object>().ToHashSet();
                int t0 = Hp(target), n0 = Hp(near), u0 = Hp(maker);
                GD.Print($"[verify] craftuse begin {entry.Resref} spell {spell} {script} base {held.BaseItem}");
                bool ok = world.Inventory.UseItemProperty(user, held, use, target.Id, target.Location, true);
                await Wait(1.2);
                int t1 = Hp(target), n1 = Hp(near);
                var gt = Gained(target, hadT);
                var gn = Gained(near, hadN);
                bool overTime = thrown && n == 0;
                if (overTime) await Wait(7.0);
                string line = $"ok {ok}, hp {t0}>{t1} near {n0}>{n1}, target -{t0 - t1} later -{t0 - Hp(target)}{(overTime ? "" : "(not waited)")} [{gt}], near -{n0 - n1} [{gn}], maker -{u0 - Hp(maker)}";
                int score = (t0 - t1) * 10 + gt.Length + (overTime ? 1000 : 0);
                GD.Print($"[verify] craftuse {entry.Resref} try {n}: {line}");
                if (score > bestScore) { bestScore = score; best = line; }
                world.Destroy(target);
                world.Destroy(near);
                foreach (var left in world.Inventory.AllItems(maker).Where(i => i.ResRef == entry.Resref).ToList()) world.Inventory.DestroyItem(left);
                await Wait(0.2);
                if (thrown && t0 - t1 > 1 && n >= 1) break;
            }
        }
        // one poison of each kind (vial thrown, put on a weapon, an item, food)
        var seen = new HashSet<int>();
        foreach (var o in MundaneCraft.PoisonOptions(world).ToList())
        {
            int row = int.Parse(o.Resref), type = world.Resources.TwoDA("prc_craft_poison").GetInt(row, "PoisonType", -1);
            if (!seen.Add(type)) continue;
            maker.Gold = 1000000;
            var had = world.Inventory.AllItems(maker).Select(i => i.Id).ToHashSet();
            MundaneCraft.Begin(world, maker, o.Key, "", false, false);
            var dose = world.Inventory.AllItems(maker).FirstOrDefault(i => !had.Contains(i.Id));
            var prop = dose?.Properties.FirstOrDefault(p => p.Type == OpenWinter.Game.Inventory.ItemRules.PropCastSpell);
            if (dose == null || prop == null) { GD.Print($"[verify] craftuse poison type {type}: {o.Name} not made or no property"); continue; }
            var target = Subject(at);
            if (target == null) break;
            var sword = world.Items.FromBlueprint("nw_wswls001")!;
            world.Inventory.CreateOn(sword, maker, 1, "u_pois_target");
            var weapon = world.Inventory.AllItems(maker).First(i => i.Tag == "u_pois_target");
            int spell = iprp.GetInt(prop.SubType, "SpellIndex", -1);
            string script = spells.Get(spell, "ImpactScript");
            bool vial = script.Equals("poison_vialthrow", StringComparison.OrdinalIgnoreCase);
            await Wait(0.5);
            Tough(target); Tough(maker);
            var hadT = target.Effects.Cast<object>().ToHashSet();
            int t0 = Hp(target), propsBefore = weapon.Properties.Count();
            GD.Print($"[verify] craftuse begin poison {o.Name} {script}");
            bool ok = world.Inventory.UseItemProperty(maker, dose, prop, vial ? target.Id : weapon.Id, target.Location, true);
            await Wait(4.0);
            GD.Print($"[verify] craftuse poison type {type} {script}: ok {ok}, target -{t0 - Hp(target)} [{Gained(target, hadT)}], weapon props {propsBefore} -> {weapon.Properties.Count()}, weapon ints {string.Join(",", weapon.Locals.Ints.Select(k => k.Key + "=" + k.Value))}");
            world.Destroy(target);
            world.Inventory.DestroyItem(weapon);
        }
        // acidic fire on a melee weapon, and what the item calls itself
        {
            var flask = world.Items.FromBlueprint("prc_it_acidfire")!;
            world.Inventory.CreateOn(flask, maker, 1, "");
            var held = world.Inventory.AllItems(maker).First(i => i.ResRef == "prc_it_acidfire");
            world.Inventory.CreateOn(world.Items.FromBlueprint("nw_wswls001")!, maker, 1, "u_coat_target");
            var weapon = world.Inventory.AllItems(maker).First(i => i.Tag == "u_coat_target");
            int before = weapon.Properties.Count();
            GD.Print($"[verify] craftuse coat name {held.Name.Resolve(world.Resources.Talk)}: {held.Description}");
            world.Inventory.UseItemProperty(maker, held, held.Properties.First(p => p.Type == OpenWinter.Game.Inventory.ItemRules.PropCastSpell), weapon.Id, maker.Location, true);
            await Wait(1.5);
            GD.Print($"[verify] craftuse coat: weapon props {before} -> {weapon.Properties.Count()}");
        }
        GD.Print("[verify] craftuse done");
    }
}
