using System.Numerics;
using OpenWinter.Aurora.Formats;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Areas;
using OpenWinter.Game.Conversations;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Scripting;
using OpenWinter.Game.Scripting.Compiler;
using OpenWinter.Net;
using Xunit;

namespace OpenWinter.Tests;

public sealed class ObjectDialogTests
{
    sealed class Fixture
    {
        public readonly World World;
        public readonly Creature Pc;
        public readonly Area Area;
        public readonly ConversationService Conversations;
        public Fixture()
        {
            var memory = new MemorySource("authored object dialogue tests");
            var area = new GffStruct().SetString("Tag", "OBJECT_DIALOG").SetInt("Width", 1).SetInt("Height", 1);
            GffStruct Instance(string tag) => new GffStruct().SetString("Tag", tag).SetInt("Appearance", -1)
                .SetResRef("OnDialog", "hook").SetResRef("Conversation", "dialog");
            var git = new GffStruct().SetList("Placeable List", [Instance("PLC")]).SetList("Door List", [Instance("DOOR")]);
            memory.Set(ResKey.Of("objectdialog", ResType.Are), Gff.Write(area, "ARE "));
            memory.Set(ResKey.Of("objectdialog", ResType.Git), Gff.Write(git, "GIT "));
            var dialog = new GffStruct()
                .SetList("StartingList", [new GffStruct().SetDWord("Index", 0)])
                // An answer, so it opens a window (a first line with none is spoken as a one-liner).
                .SetList("EntryList", [new GffStruct().SetLocString("Text", new LocString("Object dialogue."))
                    .SetList("RepliesList", [new GffStruct().SetDWord("Index", 0)])])
                .SetList("ReplyList", [new GffStruct().SetLocString("Text", new LocString("Bye."))]);
            memory.Set(ResKey.Of("dialog", ResType.Dlg), Gff.Write(dialog, "DLG "));
            var resources = new ResMan(TestData.Paths); resources.Add(memory); resources.AddBaseGame(includeUserOverride: false);
            World = new World(resources); World.Register(World.Module); World.EnableScripts();
            Area = new AreaLoader(World).Load("objectdialog"); World.Areas.Add(Area);
            Area.Walkmesh.Add(new(0, 0, 0), new(40, 0, 0), new(40, 40, 0), 3, true);
            Area.Walkmesh.Add(new(0, 0, 0), new(40, 40, 0), new(0, 40, 0), 3, true);
            var (_, server) = LoopbackConnection.CreatePair();
            Pc = new Creature { Tag = "PC", Player = new PlayerSession { Connection = server } };
            World.AddToArea(Pc, Area, new Vector3(1, 1, 0), 0, exact: true);
            Conversations = World.System<ConversationService>();
            Script("hook", "void main(){SetLocalInt(OBJECT_SELF,\"count\",GetLocalInt(OBJECT_SELF,\"count\")+1);SetLocalInt(OBJECT_SELF,\"speaker\",GetIsObjectValid(GetLastSpeaker()));SetLocalInt(OBJECT_SELF,\"pcspeaker\",GetIsObjectValid(GetPCSpeaker()));if(GetLocalInt(OBJECT_SELF,\"begin\"))SetLocalInt(OBJECT_SELF,\"began\",BeginConversation());}");
        }
        public void Script(string name, string source)
        {
            var bytes = NssCompiler.Compile(source, name, World.Scripts!.Definitions, _ => null, out var error);
            Assert.True(bytes != null, error); World.Scripts.Register(name, new NcsProgram(name, bytes!));
        }
        public GameObject Target(string tag) => World.ByTag(tag).Single();
    }

    [DataFact]
    public void AreaLoaderReadsEeDoorAndPlaceableDialogHandlers()
    {
        var f = new Fixture();
        Assert.Equal("hook", f.Target("PLC").Script("OnDialog"));
        Assert.Equal("hook", f.Target("DOOR").Script("OnDialog"));
    }

    [DataFact]
    public void PlayerTalkHookCanDeclineOrBeginWithoutExposingConversationSpeakerEarly()
    {
        var f = new Fixture();
        foreach (var tag in new[] { "PLC", "DOOR" })
        {
            var target = f.Target(tag);
            var action = new InteractAction { Target = target.Id, Talk = true };
            Assert.Equal(ActionStatus.Done, action.Step(f.World, f.Pc, 0.1f));
            Assert.False(f.Conversations.IsInConversation(f.Pc));
            Assert.Equal(1, target.Locals.Ints["count"]);
            Assert.Equal(0, target.Locals.Ints["speaker"]);
            Assert.Equal(0, target.Locals.Ints["pcspeaker"]);
            target.Locals.Ints["begin"] = 1;
            action.Step(f.World, f.Pc, 0.1f);
            Assert.Equal(1, target.Locals.Ints["began"]);
            Assert.Equal(target, f.Conversations.SessionOf(f.Pc)!.Owner);
            Assert.Equal("dialog", f.Conversations.SessionOf(f.Pc)!.ResRef);
            f.Conversations.Choose(f.Pc, -1);
        }
    }

    [DataFact]
    public void BeginConversationDefaultsToTheRequestedDialogAndInitiatingPlayer()
    {
        var f = new Fixture();
        var plc = (Placeable)f.Target("PLC");
        plc.Template.SetResRef("Conversation", "");
        plc.Locals.Ints["begin"] = 1;
        f.Script("request", "void main(){ActionStartConversation(GetObjectByTag(\"PLC\"),\"dialog\",FALSE,FALSE);}");
        f.World.Scripts!.Run("request", f.Pc.Id);
        for (int step = 0; step < 5; step++) f.World.Step(0.1f);
        Assert.Equal(1, plc.Locals.Ints["began"]);
        Assert.Equal("dialog", f.Conversations.SessionOf(f.Pc)!.ResRef);
        Assert.Equal(plc, f.Conversations.SessionOf(f.Pc)!.Owner);
    }

    [DataFact]
    public void ScriptedTalkUsesObjectHookEvenWithExplicitDialogAndUseStaysSeparate()
    {
        var f = new Fixture();
        f.Script("talk", "void main(){ActionStartConversation(GetObjectByTag(GetLocalString(OBJECT_SELF,\"tag\")),\"dialog\",FALSE,FALSE);}");
        foreach (var tag in new[] { "PLC", "DOOR" })
        {
            var target = f.Target(tag);
            f.Pc.Locals.Strings["tag"] = tag;
            f.World.Scripts!.Run("talk", f.Pc.Id);
            for (int step = 0; step < 5; step++) f.World.Step(0.1f);
            Assert.Equal(1, target.Locals.Ints["count"]);
            Assert.False(f.Conversations.IsInConversation(f.Pc));
        }
        var plc = (Placeable)f.Target("PLC"); plc.Useable = true;
        plc.Template.SetResRef("Conversation", "");
        f.Script("used", "void main(){SetLocalInt(OBJECT_SELF,\"used\",1);}");
        plc.Scripts["OnUsed"] = "used";
        new InteractAction { Target = plc.Id }.Step(f.World, f.Pc, 0.1f);
        Assert.Equal(1, plc.Locals.Ints["used"]);
        Assert.Equal(1, plc.Locals.Ints["count"]);
    }

    [DataFact]
    public void UsingADialogContainerRunsItsUseScriptWithoutOpeningLoot()
    {
        foreach (bool clicked in new[] { false, true })
        {
            var f = new Fixture();
            var urn = (Placeable)f.Target("PLC"); urn.Useable = true; urn.HasInventory = true;
            f.Script("urn_use", """void main(){SetLocalInt(OBJECT_SELF,"used",GetLocalInt(OBJECT_SELF,"used")+1);BeginConversation("",GetLastUsedBy());}""");
            urn.Scripts["OnUsed"] = "urn_use";
            var action = new InteractAction { Target = urn.Id, Clicked = clicked };
            Assert.Equal(ActionStatus.Done, action.Step(f.World, f.Pc, 0.1f));
            Assert.Equal(1, urn.Locals.Ints["used"]);
            Assert.Equal(f.Pc.Id, urn.LastUsedBy);
            Assert.Equal(urn, f.Conversations.SessionOf(f.Pc)!.Owner);
            Assert.Equal("dialog", f.Conversations.SessionOf(f.Pc)!.ResRef);
            Assert.False(urn.IsOpen);
            Assert.Null(f.World.System<OpenWinter.Game.Requests.ContainerService>().OpenFor(f.Pc));
            Assert.Equal(0, urn.Locals.Ints.GetValueOrDefault("count")); // Use is not the EE OnDialog hook.
        }
    }

    [DataFact]
    public void ScriptedUseOfADialogContainerFallsBackToItsAuthoredConversation()
    {
        var f = new Fixture();
        var urn = (Placeable)f.Target("PLC"); urn.Useable = true; urn.HasInventory = true;
        Assert.True(OpenWinter.Game.WorldObjects.DoorService.Use(f.World, urn, f.Pc));
        Assert.Equal("dialog", f.Conversations.SessionOf(f.Pc)!.ResRef);
        Assert.Equal(f.Pc.Id, urn.LastUsedBy);
        Assert.False(urn.IsOpen);
        Assert.Null(f.World.System<OpenWinter.Game.Requests.ContainerService>().OpenFor(f.Pc));
    }

    [DataFact]
    public void OrdinaryContainersStillOpenAndLockedDialogContainersStayLocked()
    {
        var f = new Fixture();
        var chest = (Placeable)f.Target("PLC"); chest.Useable = true; chest.HasInventory = true;
        chest.Template.SetResRef("Conversation", "");
        Assert.True(OpenWinter.Game.WorldObjects.DoorService.Use(f.World, chest, f.Pc));
        Assert.Equal(chest, f.World.System<OpenWinter.Game.Requests.ContainerService>().OpenFor(f.Pc));
        Assert.False(f.Conversations.IsInConversation(f.Pc));
        f.World.System<OpenWinter.Game.Requests.ContainerService>().Close(f.Pc);
        chest.Template.SetResRef("Conversation", "dialog");
        chest.Locked = true;
        Assert.False(OpenWinter.Game.WorldObjects.DoorService.Use(f.World, chest, f.Pc));
        Assert.False(f.Conversations.IsInConversation(f.Pc));
        Assert.Null(f.World.System<OpenWinter.Game.Requests.ContainerService>().OpenFor(f.Pc));
    }

    /// <summary>
    /// The engine keeps who last used a placeable on the placeable: its conversation's scripts read GetLastUsedBy()
    /// long after the use (Swordflight's chapter start: "begin the module" jumps GetLastUsedBy()).
    /// </summary>
    [DataFact]
    public void LastUsedByStaysOnThePlaceableAfterTheUse()
    {
        var f = new Fixture();
        var plc = (Placeable)f.Target("PLC"); plc.Useable = true;
        f.Script("later", "void main(){SetLocalObject(OBJECT_SELF,\"by\",GetLastUsedBy());}");
        f.World.Scripts!.Run("later", plc.Id);
        Assert.Equal(GameObject.InvalidId, plc.Locals.Objects.GetValueOrDefault("by", GameObject.InvalidId));
        // Used with its conversation (no OnUsed script at all), then a conversation script asks.
        new InteractAction { Target = plc.Id }.Step(f.World, f.Pc, 0.1f);
        f.World.Scripts.Run("later", plc.Id);
        Assert.Equal(f.Pc.Id, plc.Locals.Objects.GetValueOrDefault("by", GameObject.InvalidId));
    }

    /// <summary>
    /// The default AI hands a perception to the user-defined event with SignalEvent; that script still asks
    /// GetLastPerceived / GetLastPerceptionSeen, which the original keeps on the creature.
    /// </summary>
    [DataFact]
    public void PerceptionAndSpeakerStayOnTheCreatureForItsUserDefinedEvent()
    {
        var f = new Fixture();
        var plc = f.Target("PLC");
        f.Script("ud", "void main(){SetLocalObject(OBJECT_SELF,\"seen\",GetLastPerceived());SetLocalInt(OBJECT_SELF,\"flag\",GetLastPerceptionSeen());"
            + "SetLocalObject(OBJECT_SELF,\"spk\",GetLastSpeaker());SetLocalInt(OBJECT_SELF,\"pat\",GetListenPatternNumber());}");
        f.Pc.Scripts["ScriptUserDefine"] = "ud";
        f.Script("sig", "void main(){SignalEvent(OBJECT_SELF,EventUserDefined(1002));}");
        f.World.Scripts!.Run("ud", f.Pc.Id);
        Assert.Equal(GameObject.InvalidId, f.Pc.Locals.Objects.GetValueOrDefault("seen", GameObject.InvalidId));
        Assert.Equal(-1, f.Pc.Locals.Ints.GetValueOrDefault("pat"));
        f.Pc.Scripts["ScriptOnNotice"] = "sig";
        f.World.RunEvent(f.Pc, "ScriptOnNotice", new EventContext().Set("Perceived", plc.Id).Set("PerceptionSeen", 1));
        f.World.RunEvent(f.Pc, "ScriptDialogue", new EventContext().Set("Speaker", plc.Id).Set("ListenPatternNumber", 7));
        f.World.Step(0.1f);
        f.World.Scripts.Run("ud", f.Pc.Id);
        Assert.Equal(plc.Id, f.Pc.Locals.Objects.GetValueOrDefault("seen", GameObject.InvalidId));
        Assert.Equal(1, f.Pc.Locals.Ints.GetValueOrDefault("flag"));
        Assert.Equal(plc.Id, f.Pc.Locals.Objects.GetValueOrDefault("spk", GameObject.InvalidId));
        Assert.Equal(7, f.Pc.Locals.Ints.GetValueOrDefault("pat"));
    }

    /// <summary>
    /// A door's click script may ask GetEnteringObject (nwscript: identical to GetClickingObject), and a delayed
    /// command still gets the answer after the event is over. A used placeable answers GetClickingObject with its user.
    /// </summary>
    [DataFact]
    public void ClickerEntererAndOpenerAnswerAfterTheEvent()
    {
        var f = new Fixture();
        var door = f.Target("DOOR");
        var plc = (Placeable)f.Target("PLC"); plc.Useable = true;
        f.Script("click", "void Later(){SetLocalObject(OBJECT_SELF,\"late\",GetEnteringObject());}"
            + "void main(){SetLocalObject(OBJECT_SELF,\"now\",GetEnteringObject());DelayCommand(0.2,Later());}");
        door.Scripts["OnClick"] = "click";
        f.World.RunEvent(door, "OnClick", new EventContext().Set("Clicking", f.Pc.Id));
        Assert.Equal(f.Pc.Id, door.Locals.Objects.GetValueOrDefault("now", GameObject.InvalidId));
        for (int i = 0; i < 5; i++) f.World.Step(0.1f);
        Assert.Equal(f.Pc.Id, door.Locals.Objects.GetValueOrDefault("late", GameObject.InvalidId));

        f.Script("used", "void main(){SetLocalObject(OBJECT_SELF,\"clk\",GetClickingObject());}");
        plc.Scripts["OnUsed"] = "used";
        f.World.RunEvent(plc, "OnUsed", new EventContext().Set("UsedBy", f.Pc.Id));
        Assert.Equal(f.Pc.Id, plc.Locals.Objects.GetValueOrDefault("clk", GameObject.InvalidId));

        // Opened once; a script on another object and the object's other events still learn who.
        f.World.RunEvent(door, "OnOpen", new EventContext().Set("OpenedBy", f.Pc.Id));
        f.Script("ask", "void main(){SetLocalObject(OBJECT_SELF,\"opener\",GetLastOpenedBy(GetObjectByTag(\"DOOR\")));"
            + "SetLocalObject(OBJECT_SELF,\"act\",GetItemActivator());}");
        f.World.RunEvent(f.World.Module, "Mod_OnActvtItem", new EventContext().Set("Activator", f.Pc.Id));
        f.World.Scripts!.Run("ask", plc.Id);
        Assert.Equal(f.Pc.Id, plc.Locals.Objects.GetValueOrDefault("opener", GameObject.InvalidId));
        Assert.Equal(f.Pc.Id, plc.Locals.Objects.GetValueOrDefault("act", GameObject.InvalidId));
    }
}
