using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Combat;
using OpenWinter.Game.Nwnx.Plugins;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Scripting;
using OpenWinter.Game.Scripting.Compiler;
using OpenWinter.Game.Spells;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>The numbered casts scripts ask about (ForkCasts; CurrentCast, CastInfo and CastDC of the script interface).</summary>
public class ForkCastsTests
{
    const int MagicMissile = 107, Fireball = 58, Grease = 66, Wizard = 10;

    static (World, Creature) Make()
    {
        var w = new World(ResMan.ForModule(TestData.Paths, Path.Combine(TestData.Config!.GameRoot, "data/nwm/Prelude.nwm")));
        w.Register(w.Module);
        w.EnableScripts();
        var area = new OpenWinter.Game.Areas.AreaLoader(w).Load("m0q1b");
        w.Areas.Add(area);
        var c = new Creature { RulesInitialised = true, CurrentHitPoints = 10, MaxHitPoints = 10 };
        for (int i = 0; i < 6; i++) c.Abilities[i] = 10;
        c.Abilities[NwRules.AbilityInt] = 18;
        c.Classes.Add(new CreatureClass { Class = Wizard, Level = 9 });
        w.AddToArea(c, area, new(45, 15, 0), 0, exact: true, enterEvent: false);
        return (w, c);
    }

    static void Script(World w, string name, string source)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "OpenWinter.slnx"))) dir = dir.Parent;
        string include = File.ReadAllText(Path.Combine(dir!.FullName, "tools", "nwscript", "ow_inc.nss"));
        var code = NssCompiler.Compile("#include \"ow_inc\"\n" + source, name, w.Scripts!.Definitions, n => n == "ow_inc" ? include : null, out var error);
        Assert.True(code != null, error);
        w.Scripts.Register(name, new NcsProgram(name, code!));
    }

    static SpellCastInfo Spell(Creature c, int spell, int casterLevel, int level = 1) => new()
    {
        SpellId = spell, CasterLevel = casterLevel, ClassType = Wizard, SpellLevel = level, Target = c.Id, TargetLocation = c.Location,
    };

    static void Step(World w, float seconds) { for (float t = 0; t < seconds; t += 0.1f) w.Step(0.1f); }

    /// <summary>Stores the running cast's number in the module: cast1, cast2 ...</summary>
    const string Note = "void main(){ object o = GetModule(); int n = GetLocalInt(o, \"n\") + 1; SetLocalInt(o, \"n\", n); SetLocalInt(o, \"cast\" + IntToString(n), OW_CurrentCast()); }";

    [DataFact]
    public void ADelayedCommandStillKnowsItsOwnSpell() => Delayed(0);

    [DataFact]
    public void TheClassicRulesKnowItToo() => Delayed(1);

    static void Delayed(int classic)
    {
        var (w, c) = Make(); using var _ = w.Resources;
        w.Module.Locals.Ints["OW_RULES_CLASSIC"] = classic;
        Script(w, "ow_late", """
            void Late(int nCast, string sKey)
            {
                object o = GetModule();
                SetLocalInt(o, sKey + "level", OW_CastInfo(nCast, "CasterLevel", -9));
                SetLocalInt(o, sKey + "spell", OW_CastInfo(nCast, "spell", -9));
                SetLocalInt(o, sKey + "dc", OW_CastDC(nCast, OBJECT_SELF, -9));
                SetLocalInt(o, sKey + "base", OW_CastInfo(nCast, "BaseDC", -9));
                SetLocalInt(o, sKey + "native", GetCasterLevel(OBJECT_SELF));
                SetLocalInt(o, sKey + "inside", OW_CurrentCast());
            }
            void main()
            {
                SetLocalInt(GetModule(), IntToString(GetSpellId()) + "then", GetSpellSaveDC());
                int nCast = OW_CurrentCast();                     // not inside DelayCommand: that asks when the delay is over
                string sKey = IntToString(GetSpellId());
                DelayCommand(1.0, Late(nCast, sKey));
            }
            """);
        var spells = w.System<SpellSystem>();
        spells.RunImpact(c, Spell(c, MagicMissile, 5), null, "ow_late");
        spells.RunImpact(c, Spell(c, Fireball, 9, 3), null, "ow_late");
        Step(w, 1.5f);
        var m = w.Module.Locals.Ints;
        Assert.Equal((5, MagicMissile), (m["107level"], m["107spell"]));
        Assert.Equal((9, Fireball), (m["58level"], m["58spell"]));
        Assert.Equal(9, m["107native"]);                          // the native function: the caster's last spell
        Assert.Equal((m["107then"], m["58then"]), (m["107dc"], m["58dc"]));
        Assert.Equal((m["107then"], m["58then"]), (m["107base"], m["58base"]));
        Assert.Equal(m["107dc"] + 2, m["58dc"]);                   // level 1 and level 3
        Assert.Equal((-1, -1), (m["107inside"], m["58inside"]));   // a delayed command is no impact
    }

    [DataFact]
    public void EveryNameIsWhatTheSpellWasCastWith()
    {
        var (w, c) = Make(); using var _ = w.Resources;
        Script(w, "ow_note", Note);
        var info = Spell(c, Fireball, 7, 3);
        info.MetaMagic = NwRules.MetaEmpower; info.FeatId = 12; info.DomainLevel = 4; info.Spontaneous = true; info.PowerPoints = 6; info.SaveDC = 23;
        w.System<SpellSystem>().RunImpact(c, info, null, "ow_note");
        var casts = w.System<ForkCasts>();
        info.CasterLevel = 99;                                    // a kept cast doesn't change
        var cast = casts.Find(w.Module.Locals.Ints["cast1"])!;
        Assert.Equal((Fireball, 7, 3, Wizard, NwRules.MetaEmpower), (cast.Spell, cast.CasterLevel, cast.SpellLevel, cast.Class, cast.MetaMagic));
        Assert.Equal((23, 12, 4, 6, false, true), (cast.BaseDC, cast.Feat, cast.DomainLevel, cast.PowerPoints, cast.FromItem, cast.Spontaneous));
        Script(w, "ow_ask", "void main(){ object o = GetModule(); SetLocalInt(o, \"answer\", OW_CastInfo(1, GetLocalString(o, \"name\"), -9)); }");
        foreach (var name in OpenWinterPlugin.CastInfoNames)
        {
            w.Module.Locals.Strings["name"] = name;
            w.Scripts!.Run("ow_ask", w.Module.Id);
            Assert.NotEqual(-9, w.Module.Locals.Ints["answer"]);
        }
    }

    [DataFact]
    public void WhatIsNotThereAnswersTheDefault()
    {
        var (w, c) = Make(); using var _ = w.Resources;
        Script(w, "ow_note", Note);
        Script(w, "ow_ask", """
            void main()
            {
                object o = GetModule();
                SetLocalInt(o, "none", OW_CurrentCast());
                SetLocalInt(o, "unknown", OW_CastInfo(1, "NoSuchName", -9));
                SetLocalInt(o, "gone", OW_CastInfo(1000, "Spell", -9));
                SetLocalInt(o, "minus", OW_CastDC(-1, OBJECT_SELF, -9));
                SetLocalInt(o, "nobody", OW_CastDC(1, OBJECT_INVALID, -9));
                NWNXPushInt(7); NWNXPushObject(o); NWNXCall("NWNX_OpenWinter", "NotThere");
                SetLocalInt(o, "old", NWNXPopInt() + 10);
            }
            """);
        w.System<SpellSystem>().RunImpact(c, Spell(c, Fireball, 7, 3), null, "ow_note");
        w.Scripts!.Run("ow_ask", c.Id);
        var m = w.Module.Locals.Ints;
        Assert.Equal((-1, -9, -9, -9, 10), (m["none"], m["unknown"], m["gone"], m["minus"], m["old"]));
        Assert.Equal(w.System<ForkCasts>().Find(1)!.BaseDC, m["nobody"]);
    }

    [DataFact]
    public void AScriptTheImpactExecutesIsTheSameCastAndAnotherSpellIsNot()
    {
        var (w, c) = Make(); using var _ = w.Resources;
        Script(w, "ow_outer", """
            void main()
            {
                object o = GetModule();
                SetLocalInt(o, "before", OW_CurrentCast());
                ExecuteScript("ow_sub", OBJECT_SELF);
                SetLocalInt(o, "after", OW_CurrentCast());
            }
            """);
        Script(w, "ow_sub", Note);
        var spells = w.System<SpellSystem>();
        var m = w.Module.Locals.Ints;
        spells.RunImpact(c, Spell(c, Fireball, 7, 3), null, "ow_outer");
        Assert.Equal((1, 1, 1), (m["before"], m["cast1"], m["after"]));
        spells.RunImpact(c, Spell(c, Fireball, 7, 3), null, "ow_outer");
        Assert.Equal((2, 2, 2), (m["before"], m["cast2"], m["after"]));
    }

    [DataFact]
    public void EachRunOfATwinnedSpellIsACast()
    {
        var (w, c) = Make(); using var _ = w.Resources;
        string impact = SpellTable.ImpactScript(w, Fireball).ToLowerInvariant();
        Script(w, impact, Note);
        var info = Spell(c, Fireball, 7, 3);
        info.MetaMagic = ForkMetaMagic.Twin;
        w.System<SpellSystem>().RunImpact(c, info);
        var m = w.Module.Locals.Ints;
        Assert.Equal((1, 2), (m["cast1"], m["cast2"]));
        Assert.Equal(ForkMetaMagic.Twin, w.System<ForkCasts>().Find(2)!.MetaMagic);   // the bits a script isn't shown, too
    }

    [DataFact]
    public void ItemsAndWeaponsThatCastOnHitHaveNumbers()
    {
        var (w, c) = Make(); using var _ = w.Resources;
        Script(w, SpellTable.ImpactScript(w, Fireball).ToLowerInvariant(), Note);
        var item = new Item();
        w.Register(item);
        var info = new SpellCastInfo { SpellId = Fireball, CasterLevel = 5, SaveDC = 14, Target = c.Id, TargetLocation = c.Location };
        w.System<SpellSystem>().RunImpact(c, info, item);
        CombatHooks.CastOnHitSpell(w, c, c, item, Fireball, 3);
        var casts = w.System<ForkCasts>();
        var m = w.Module.Locals.Ints;
        Assert.Equal((1, 2), (m["cast1"], m["cast2"]));
        Assert.Equal((true, 5, 14, 255), (casts.Find(1)!.FromItem, casts.Find(1)!.CasterLevel, casts.Find(1)!.BaseDC, casts.Find(1)!.Class));
        Assert.Equal((true, 3), (casts.Find(2)!.FromItem, casts.Find(2)!.CasterLevel));
    }

    [DataFact]
    public void AnAreaOfEffectKeepsTheCastThatMadeIt()
    {
        var (w, c) = Make(); using var _ = w.Resources;
        Script(w, "ow_area", "void main(){ ApplyEffectAtLocation(DURATION_TYPE_TEMPORARY, EffectAreaOfEffect(AOE_PER_GREASE, \"ow_note\", \"ow_note\", \"ow_note\"), GetSpellTargetLocation(), 60.0); }");
        Script(w, "ow_note", Note);
        Script(w, "ow_empty", "void main(){}");
        var spells = w.System<SpellSystem>();
        spells.RunImpact(c, Spell(c, Grease, 7), null, "ow_area");
        Step(w, 0.5f);
        var m = w.Module.Locals.Ints;
        for (int i = 0; i < ForkCasts.KeptPerCaster * 2; i++) spells.RunImpact(c, Spell(c, Fireball, 9, 3), null, "ow_empty");
        Step(w, 8f);                                              // a heartbeat
        int n = m["n"];
        Assert.True(n >= 2, $"{n} runs");
        for (int i = 1; i <= n; i++) Assert.Equal(1, m["cast" + i]);
        var casts = w.System<ForkCasts>();
        Assert.Equal(7, casts.Find(1)!.CasterLevel);              // in use: the casts since didn't push it out
        Assert.Null(casts.Find(2));
        Assert.NotNull(casts.Find(casts.Last));
        Assert.Equal(ForkCasts.KeptPerCaster - 1, Enumerable.Range(2, casts.Last).Count(i => casts.Find(i) != null));
        w.Destroy(c);                                             // the caster is gone, its casts are still known
        Assert.Equal(7, casts.Find(1)!.CasterLevel);
    }

    [DataFact]
    public void OldCastsAreForgotten()
    {
        var (w, c) = Make(); using var _ = w.Resources;
        Script(w, "ow_empty", "void main(){}");
        var spells = w.System<SpellSystem>();
        var casts = w.System<ForkCasts>();
        spells.RunImpact(c, Spell(c, Fireball, 9, 3), null, "ow_empty");
        casts.Find(1)!.At = -ForkCasts.KeptSeconds - 1;
        var other = new Creature { RulesInitialised = true, CurrentHitPoints = 10, MaxHitPoints = 10 };
        w.Register(other);
        while (casts.Last < ForkCasts.SweepEvery) spells.RunImpact(other, Spell(other, Fireball, 9, 3), null, "ow_empty");
        Assert.Null(casts.Find(1));
        Assert.NotNull(casts.Find(casts.Last));
    }

    [DataFact]
    public void TheCasterCanPickTheFurtherTargetsAndTheRestHitTheFirst()
    {
        var (w, c) = Make(); using var _ = w.Resources;
        Creature Near(float x) { var o = new Creature { RulesInitialised = true, CurrentHitPoints = 10, MaxHitPoints = 10 }; w.AddToArea(o, c.Area!, new(x, 15, 0), 0, exact: true, enterEvent: false); return o; }
        var first = Near(47); var second = Near(50); var far = Near(70);   // 3 m and 23 m from the first
        Script(w, "ow_note", Note);

        // the list kept with the cast (a cast action checks it first: PnpCastingTests)
        var info = Spell(c, MagicMissile, 5); info.Target = first.Id; info.ExtraTargets = [second.Id, far.Id];
        w.System<SpellSystem>().RunImpact(c, info, null, "ow_note");
        var casts = w.System<ForkCasts>();
        var cast = casts.Find(casts.Last)!;
        Assert.Equal(second.Id, ForkCastTargets.Pick(w, cast, 0, 30));
        Assert.Equal(first.Id, ForkCastTargets.Pick(w, cast, 1, 30));     // more than 30 ft from the first
        Assert.Equal(far.Id, ForkCastTargets.Pick(w, cast, 1));
        Assert.Equal(first.Id, ForkCastTargets.Pick(w, cast, 2));         // the list ran out (Esc): the first

        // a script names them before the cast; the impact script reads them back
        Script(w, "ow_pick", """
            void main()
            {
                object o = GetModule(); int n = OW_CurrentCast();
                SetLocalInt(o, "count", OW_CastTargetCount(n));
                SetLocalObject(o, "t0", OW_CastTarget(n, 0, 30.0));
                SetLocalObject(o, "t1", OW_CastTarget(n, 1, 30.0));
            }
            """);
        Script(w, "ow_queue", "void main(){ OW_QueueCastTarget(OBJECT_SELF, GetLocalObject(OBJECT_SELF, \"a\")); OW_QueueCastTarget(OBJECT_SELF, GetLocalObject(OBJECT_SELF, \"b\")); }");
        c.Locals.Objects["a"] = far.Id; c.Locals.Objects["b"] = second.Id;
        w.Scripts!.Run("ow_queue", c.Id);
        Assert.Equal($"{far.Id}|{second.Id}", c.Locals.Strings[ForkCastTargets.LocalNext]);
        Assert.Equal(new uint[] { far.Id, second.Id }, ForkCastTargets.TakeQueued(c));
        Assert.False(c.Locals.Strings.ContainsKey(ForkCastTargets.LocalNext));
        info = Spell(c, MagicMissile, 5); info.Target = first.Id; info.ExtraTargets = [far.Id, second.Id];
        w.System<SpellSystem>().RunImpact(c, info, null, "ow_pick");
        var m = w.Module.Locals;
        Assert.Equal((2, first.Id, second.Id), (m.Ints["count"], m.Objects["t0"], m.Objects["t1"]));

        // without a list the script picks as before
        info = Spell(c, MagicMissile, 5);
        w.System<SpellSystem>().RunImpact(c, info, null, "ow_pick");
        Assert.Equal((-1, GameObject.InvalidId), (m.Ints["count"], m.Objects["t0"]));
    }

    [DataFact]
    public void TheImpactScriptKnowsTheEngineAskedThePreCastChecks()
    {
        var (w, c) = Make(); using var _ = w.Resources;
        Script(w, "ow_done", "void main(){ SetLocalInt(GetModule(), \"done\", OW_PreCastDone()); }");
        var info = Spell(c, MagicMissile, 5);
        w.System<SpellSystem>().RunImpact(c, info, null, "ow_done");
        Assert.Equal(0, w.Module.Locals.Ints["done"]);
        info = Spell(c, MagicMissile, 5); info.PreCastDone = true;
        w.System<SpellSystem>().RunImpact(c, info, null, "ow_done");
        Assert.Equal(1, w.Module.Locals.Ints["done"]);
        Assert.False(c.Locals.Ints.ContainsKey(ForkPreCast.DoneLocal));    // only while it runs
    }
}
