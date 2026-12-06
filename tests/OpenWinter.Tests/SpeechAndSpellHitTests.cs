using System.Text;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Players;
using OpenWinter.Game.Progression;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Scripting;
using OpenWinter.Game.Skills;
using OpenWinter.Game.Spells;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Requests 404 (the module's ow_spellhit script) and 405 (the speech notice for the chat bar).</summary>
public class SpeechAndSpellHitTests
{
    static World Languages(ModuleTransitionTests.Fixture f)
    {
        var w = f.Server.World;
        var source = new MemorySource("speech");
        source.Set(ResKey.Of("fork_language", ResType.TwoDA), Encoding.UTF8.GetBytes(("2DA V2.0||   Label Name Bonus Auto Classes Secret Syllables Opener Closer Laugh Gesture|"
            + "0 Orc **** 0 0 0 0 gar **** **** **** ****|1 Common **** 0 0 0 0 la **** **** **** ****|2 Druidic **** 0 0 0 1 rust **** **** **** ****|").Replace("|", "\r\n")));
        w.Resources.AddFirst(source);
        w.Resources.ClearCaches();
        return w;
    }

    static List<int> Rows(object data) =>
        System.Text.Json.JsonDocument.Parse(System.Text.Json.JsonSerializer.Serialize(data)).RootElement.GetProperty("languages")
            .EnumerateArray().Select(e => e.GetProperty("row").GetInt32()).ToList();

    [DataFact]
    public void TheSpeechNoticeListsWhatTheCharacterCanSpeak()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var w = Languages(f);
        var (session, _) = f.Join("Talker");
        var pc = session.Creature!;
        pc.Locals.Ints[ForkLanguages.Local] = 1 << 1;
        var json = System.Text.Json.JsonDocument.Parse(System.Text.Json.JsonSerializer.Serialize(SpeechFeed.Data(w, pc))).RootElement;
        Assert.True(json.GetProperty("on").GetBoolean());
        Assert.Equal(1, json.GetProperty("usual").GetInt32());
        Assert.Equal([1], Rows(SpeechFeed.Data(w, pc)));
        Assert.True(json.GetProperty("lie").GetBoolean());

        pc.Effects.Add(new Effect { Tag = ForkLanguages.AllName, Type = 1 });          // tongues: every one
        Assert.Equal([0, 1, 2], Rows(SpeechFeed.Data(w, pc)));
        pc.Effects.Clear();
        Assert.Equal([1], Rows(SpeechFeed.Data(w, pc)));

        w.Module.Locals.Ints[SkillSystem.ClassicRulesVariable] = 1;                   // classic: no menu
        json = System.Text.Json.JsonDocument.Parse(System.Text.Json.JsonSerializer.Serialize(SpeechFeed.Data(w, pc))).RootElement;
        Assert.False(json.GetProperty("on").GetBoolean());
        Assert.Equal(-1, json.GetProperty("usual").GetInt32());
        Assert.Empty(Rows(SpeechFeed.Data(w, pc)));
    }

    static void Script(World world, string name, string source)
    {
        var bytes = OpenWinter.Game.Scripting.Compiler.NssCompiler.Compile(source, name, world.Scripts!.Definitions, _ => null, out var error);
        Assert.True(bytes != null, error);
        world.Scripts.Register(name, new OpenWinter.Game.Scripting.NcsProgram(name, bytes!));
    }

    [DataFact]
    public void ASpellThatTookEffectCallsTheModulesScriptOncePerTarget()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var w = f.Server.World;
        var (session, _) = f.Join("Target");
        var pc = session.Creature!;
        Script(w, "ow_spellhit", """
            void main()
            {
                SetLocalInt(GetModule(), "hits", GetLocalInt(GetModule(), "hits") + 1);
                SetLocalInt(GetModule(), "id", GetLocalInt(OBJECT_SELF, "OW_SPELLHIT_ID"));
                SetLocalInt(GetModule(), "cl", GetLocalInt(OBJECT_SELF, "OW_SPELLHIT_CL"));
                SetLocalInt(GetModule(), "by", GetLocalObject(OBJECT_SELF, "OW_SPELLHIT_BY") == OBJECT_SELF);
            }
            """);
        var info = new SpellCastInfo { SpellId = 33, CasterLevel = 9 };
        var fx = w.System<EffectSystem>();
        Effect Make() => new() { Type = NwRules.EffectAbilityIncrease, DurationType = 1, SpellId = 33, SpellCast = info, Creator = pc.Id };
        Make().Ints[0] = NwRules.AbilityStr;
        fx.Apply(Make(), 1, pc, 10); fx.Apply(Make(), 1, pc, 10);
        f.Server.Tick(.05f);
        Assert.Equal(1, w.Module.Locals.Ints.GetValueOrDefault("hits"));
        Assert.Equal(33, w.Module.Locals.Ints["id"]);
        Assert.Equal(9, w.Module.Locals.Ints["cl"]);
        Assert.Equal(1, w.Module.Locals.Ints["by"]);

        var resisted = new SpellCastInfo { SpellId = 34, CasterLevel = 5 };             // resisted: not called
        ForkSpellHit.Resisted(resisted, pc);
        fx.Apply(new Effect { Type = NwRules.EffectAbilityIncrease, DurationType = 1, SpellId = 34, SpellCast = resisted, Creator = pc.Id }, 1, pc, 10);
        f.Server.Tick(.05f);
        Assert.Equal(1, w.Module.Locals.Ints["hits"]);

        w.Module.Locals.Ints[SkillSystem.ClassicRulesVariable] = 1;                     // classic: never called
        fx.Apply(new Effect { Type = NwRules.EffectAbilityIncrease, DurationType = 1, SpellId = 35, SpellCast = new SpellCastInfo { SpellId = 35 }, Creator = pc.Id }, 1, pc, 10);
        f.Server.Tick(.05f);
        Assert.Equal(1, w.Module.Locals.Ints["hits"]);
    }
}
