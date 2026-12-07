using System.Numerics;
using System.Runtime.CompilerServices;
using OpenWinter.Client.Rendering;
using OpenWinter.Content;
using OpenWinter.Net;

namespace OpenWinter.Client.Views;

/// <summary>
/// Assembles part-based (player-style) creatures: a base skeleton model
/// ("p" + gender + race + phenotype, e.g. pmh0) plus one model per body part,
/// armour parts when armour is worn, robes and cloaks skinned to the skeleton,
/// and weapons, shields and helmets attached to their bones. PLT textures are
/// tinted with the creature's and items' colours.
/// </summary>
public static partial class PartBasedBuilder
{
    /// <summary>Body part names in Appearance.BodyParts order, with the skeleton bone each attaches to.</summary>
    static readonly (string Part, string Bone)[] Parts =
    {
        ("head", "head_g"), ("neck", "neck_g"), ("chest", "torso_g"), ("pelvis", "pelvis_g"), ("belt", "belt_g"),
        ("shor", "Rshoulder_g"), ("shol", "Lshoulder_g"), ("bicepr", "Rbicep_g"), ("bicepl", "Lbicep_g"),
        ("forer", "rforearm_g"), ("forel", "lforearm_g"), ("handr", "rhand_g"), ("handl", "lhand_g"),
        ("legr", "rthigh_g"), ("legl", "lthigh_g"), ("shinr", "rshin_g"), ("shinl", "lshin_g"),
        ("footr", "rfoot_g"), ("footl", "lfoot_g"),
    };

    const int SlotHead = 0x1, SlotChest = 0x2, SlotCloak = 0x40;
    public const int SlotRight = 0x10, SlotLeft = 0x20;

    public static ModelData? Build(Appearance a, ClientContent content, int hiddenEquipmentSlots = 0)
    {
        var appearance = content.Resources.TwoDA("appearance");
        string race = appearance.Get(a.Type, "RACE").ToLowerInvariant();
        if (race.Length == 0) return null;
        char sex = OpenWinter.Game.Rules.ForkRaceLooks.PartGender(appearance, a.Type, a.Gender); // request 275
        string prefix = $"p{sex}{race}{a.Phenotype}";
        var baseModel = content.Models.Get(prefix) ?? content.Models.Get($"p{sex}{race}0");
        if (baseModel == null) return null;
        prefix = baseModel.Name.ToLowerInvariant();
        // The mounted and jousting phenotypes are only skeletons: phenotype.2da DefaultPhenoType says whose parts
        // they wear. Without this a mounted rider had no body, only what it held and wore on its head.
        int borrowed = content.Resources.TwoDA("phenotype").GetInt(a.Phenotype, "DefaultPhenoType", 0);
        string spare = $"p{sex}{race}{borrowed}";
        (ModelData? Model, string ResRef) PartOf(string name) =>
            content.Models.Get($"{prefix}_{name}") is { } own ? (own, $"{prefix}_{name}") : (content.Models.Get($"{spare}_{name}"), $"{spare}_{name}");

        var tinter = content.Tinter;
        var model = PltTinter.ShallowCopy(baseModel);
        byte[] creatureColors = a.Colors.Length >= 4 ? a.Colors : new byte[4];
        // The base model is only a skeleton, unless the appearance keeps its own body (request 20: a lion's or a horse's
        // body under the part-built upper body); kept palette meshes take the creature's skin colours.
        bool keepBody = OpenWinter.Game.Rules.ForkRaceLooks.KeepsBody(appearance, a.Type);
        foreach (var p in model.Parts)
        {
            if (!keepBody || p.Mesh == null) { p.Mesh = null; continue; }
            var own = p.Mesh.Clone();
            Texture(own, tinter, Layers(creatureColors, null), own.Texture);
            p.Mesh = own;
        }

        var armor = a.Equipment.FirstOrDefault(e => e.Slot == SlotChest);
        byte[] armorLayers = Layers(creatureColors, armor?.Colors);

        // Robe: replaces whichever parts parts_robe.2da hides; the appearance may hide some for good (request 20).
        bool partial = OpenWinter.Game.Rules.ForkRaceLooks.HasPartialParts(appearance, a.Type); // request 283
        var hidden = OpenWinter.Game.Rules.ForkRaceLooks.HiddenParts(appearance, a.Type);
        var ownParts = OpenWinter.Game.Rules.ForkRaceLooks.OwnParts(appearance, a.Type); // request 310
        // Helmets replace the head mesh at head_g. The separate "head" node is
        // an effect attachment above the skull (pmh0: another 0.193 m higher).
        var helmet = a.Equipment.FirstOrDefault(e => e.Slot == SlotHead && (e.Slot & hiddenEquipmentSlots) == 0);
        if (helmet != null)
        {
            string cls = content.Resources.TwoDA("baseitems").Get(helmet.BaseItem, "ItemClass").ToLowerInvariant();
            int number = helmet.ModelParts.Length > 0 ? helmet.ModelParts[0] : 1;
            if (content.Models.Get($"{cls}_{number:000}") != null) hidden.Add("head");
        }
        int robe = armor != null && armor.ArmorParts.Length > 19 ? armor.ArmorParts[19] : 0;
        if (robe > 0)
        {
            var (robeModel, robeRef) = PartOf($"robe{robe:000}");
            if (robeModel != null || !partial) // a pack without this robe keeps the body under it
            {
                var robes = content.Resources.TwoDA("parts_robe");
                foreach (var (part, _) in Parts)
                    if (robes.GetInt(robe, "HIDE" + part.ToUpperInvariant()) != 0) hidden.Add(part);
            }
            if (robeModel != null) AttachSkinned(model, robeModel, tinter, armorLayers, robeRef);
        }

        for (int i = 0; i < Parts.Length; i++)
        {
            var (part, bone) = Parts[i];
            if (hidden.Contains(part)) continue;
            // Armour part 0 shows the body part underneath (bare skin parts are body parts).
            int body = i < a.BodyParts.Length ? a.BodyParts[i] : 1;
            bool bare = i == 0 || ownParts.Contains(part) || armor == null || i >= armor.ArmorParts.Length || armor.ArmorParts[i] == 0;
            int number = bare ? body : armor!.ArmorParts[i];
            if (number == 0) continue;
            ModelData? partModel = null;
            string resref = "";
            foreach (var n in OpenWinter.Game.Rules.ForkRaceLooks.PartNumbers(partial, number, body))
            {
                (partModel, resref) = PartOf($"{part}{n:000}");
                if (partModel != null) break;
            }
            if (partModel == null) continue;
            var layers = i == 0 ? Layers(creatureColors, null) : armorLayers;
            AttachRigid(model, partModel, bone, tinter, layers, resref, PartTexture(resref, tinter));
        }

        // Wings and tails (wingmodel.2da / tailmodel.2da) hang off their own bones.
        foreach (var (table, index, bone) in new[] { ("wingmodel", a.Wings, "wings"), ("tailmodel", a.Tail, "tail") })
        {
            if (index <= 0) continue;
            var name = content.Resources.TwoDA(table).Get(index, "MODEL");
            if (content.Models.Get(name) is { } extra && model.FindPart(bone) >= 0)
            {
                // Wings and tails move with their own animations; frozen in the model's rest pose, the angel wings
                // came apart (one stood edge-on until its idle animation turned it back).
                if (AnimatedClips(extra, content) is { } clips)
                    AttachAnimated(model, extra, bone, tinter, Layers(creatureColors, null), name, 1, table + "_", clips, "pause1");
                else AttachRigid(model, extra, bone, tinter, Layers(creatureColors, null), name);
            }
        }

        foreach (var item in a.Equipment)
        {
            if ((item.Slot & hiddenEquipmentSlots) != 0) continue;
            switch (item.Slot)
            {
                case SlotRight:
                case SlotLeft:
                    AttachHeld(model, item, content, creatureColors, HeldScale(a, content));
                    break;
                case SlotHead:
                    AttachItem(model, item, content, "head_g", creatureColors, appearance.GetFloat(a.Type, sex == 'f' ? "HELMET_SCALE_F" : "HELMET_SCALE_M", 1));
                    break;
                case SlotCloak:
                    var cloakNumber = item.ModelParts.Length > 0 ? item.ModelParts[0] : 1;
                    if (PartOf($"cloak_{cloakNumber:000}") is ({ } cloak, var cloakRef))
                        AttachSkinned(model, cloak, tinter, Layers(creatureColors, item.Colors), cloakRef);
                    break;
            }
        }
        return model;
    }

    static bool IsShield(int baseItem, ClientContent content) =>
        content.Resources.TwoDA("baseitems").GetInt(baseItem, "BaseAC") > 0;

    /// <summary>
    /// Whole-body models (appearance.2da MODELTYPE F) hold weapons, shields and torches too: the original shows
    /// them in the hands of NPCs such as the bandits and elf mages (parity/visual, scene torch). They have the
    /// skeleton's rhand, lhand and lforearm nodes. Simple models (S) show none, whatever nodes they have, and the
    /// others scale them by WEAPONSCALE (nwn.wiki, appearance.2da). Returns a copy when something is attached.
    /// </summary>
    public static ModelData WithHeldItems(ModelData model, Appearance a, ClientContent content, int hiddenEquipmentSlots = 0)
    {
        var held = a.Equipment.Where(e => (e.Slot is SlotRight or SlotLeft or SlotRight2 or SlotLeft2) && (e.Slot & hiddenEquipmentSlots) == 0).ToList();
        if (held.Count == 0) return model;
        if (content.Resources.TwoDA("appearance").Get(a.Type, "MODELTYPE").StartsWith("S", StringComparison.OrdinalIgnoreCase)) return model;
        float scale = HeldScale(a, content);
        var copy = PltTinter.ShallowCopy(model);
        byte[] creatureColors = a.Colors.Length >= 4 ? a.Colors : new byte[4];
        foreach (var item in held) AttachHeld(copy, item, content, creatureColors, scale);
        return copy;
    }

    /// <summary>The size of what an appearance holds (appearance.2da WEAPONSCALE): halfling 0.8, half-orc 1.3, most 1.</summary>
    static float HeldScale(Appearance a, ClientContent content) =>
        content.Resources.TwoDA("appearance").GetFloat(a.Type, "WEAPONSCALE", 1) is var scale and > 0 ? scale : 1;

    /// <summary>The weapon slots of a four-armed creature (request 553, second level: slots 20 and 21), held in the second pair of hands (rhand2, lhand2).</summary>
    const int SlotRight2 = 0x100000, SlotLeft2 = 0x200000;

    static void AttachHeld(ModelData model, ItemVisual item, ClientContent content, byte[] creatureColors, float scale)
    {
        string bone = item.Slot switch
        {
            SlotRight => "rhand", SlotRight2 => "rhand2", SlotLeft2 => "lhand2",
            _ => IsShield(item.BaseItem, content) ? "lforearm" : "lhand",
        };
        // A model without the node (c_fairy) draws no item there: Bone() would fall back to the root, and the item
        // would lie at the model's origin, on the ground under a body that stands above it.
        if (model.FindPart(bone) < 0) return;
        AttachItem(model, item, content, bone, creatureColors, scale);
    }

    /// <summary>
    /// The texture a body or armour part is drawn with. The original ignores the part model's own bitmap when there
    /// is a PLT named after the part: pmh0_chest012's mesh names pmh0_chest013 (a studded leather vest), yet Pavel's
    /// academy uniform (chest 12) shows chest012's blue coat. Other races and phenotypes have no part PLTs of
    /// their own (only heads) and wear the human ones of their gender: the same coat on an elf or a dwarf is the
    /// blue coat too, though their models name pmh0_chest013 (parity/visual, scene pavel). Null keeps the bitmap.
    /// </summary>
    public static string? PartTexture(string partModel, PltTinter tinter)
    {
        if (tinter.IsPalette(partModel)) return partModel;
        // p{gender}{race}{phenotype}_{part}{number} -> p{gender}h0_{part}{number}
        int us = partModel.IndexOf('_');
        if (us == 4 && partModel[0] is 'p' or 'P')
        {
            string human = partModel[..2] + "h0" + partModel[us..];
            if (tinter.IsPalette(human)) return human;
        }
        return null;
    }

    /// <summary>
    /// An item model's emitters as its "equip" animation leaves them: a torch's flame and smoke have no birthrate
    /// until it is equipped (it_torch_000: equip keys Flame02 to 9 and the smoke to 12 particles a second).
    /// </summary>
    static EmitterData? Equipped(ModelData item, ModelPart part)
    {
        if (part.Emitter is not { } e) return null;
        if (!item.Animations.TryGetValue("equip", out var equip) || !equip.Tracks.TryGetValue(part.Name, out var track) || track.EmitterKeys.Count == 0)
            return e;
        var copy = e.Clone();
        foreach (var (param, keys) in track.EmitterKeys)
            for (int c = 0; c < keys.Width && c < 3; c++) copy.Set(param, keys.Sample(equip.Length, c), c);
        return copy;
    }

    /// <summary>PLT layer colours from creature colours (skin, hair, tattoo 1, tattoo 2) and item colours (cloth 1/2, leather 1/2, metal 1/2).</summary>
    public static byte[] Layers(byte[] creature, byte[]? item)
    {
        byte C(int i) => item != null && i < item.Length ? item[i] : (byte)0;
        return new[]
        {
            creature.Length > 0 ? creature[0] : (byte)0, creature.Length > 1 ? creature[1] : (byte)0,
            C(4), C(5), C(0), C(1), C(2), C(3),
            creature.Length > 2 ? creature[2] : (byte)0, creature.Length > 3 ? creature[3] : (byte)0,
        };
    }

    static int Bone(ModelData model, string name)
    {
        int b = model.FindPart(name);
        return b >= 0 ? b : 0;
    }

    /// <summary>Adds a part model's meshes under a skeleton bone, keeping their offsets from the part model's root.</summary>
    /// <param name="texture">Replaces the palette (PLT) meshes' bitmap (body parts, <see cref="PartTexture"/>).</param>
    /// <param name="equipped">An item: its emitters as its equip animation leaves them.</param>
    static void AttachRigid(ModelData model, ModelData part, string bone, PltTinter tinter, byte[] layers, string fallbackTexture,
        string? texture = null, bool equipped = false, float scale = 1)
    {
        int parent = Bone(model, bone);
        var globals = part.RestGlobals();
        for (int i = 0; i < part.Parts.Count; i++)
        {
            var src = part.Parts[i];
            if (src.Mesh == null && src.Emitter == null) continue;
            Matrix4x4.Decompose(globals[i], out _, out var rot, out var pos);
            var mesh = src.Mesh?.Clone();
            if (mesh != null)
            {
                if (scale != 1) mesh.Vertices = mesh.Vertices.Select(v => v * scale).ToArray();
                // Palette meshes, and meshes whose bitmap names no texture at all (right hand 186's "hand": the original
                // draws its part PLT, scene handbitmap); a part's plain-textured pieces (glows, gems) keep their own.
                if (texture != null && tinter.IsMissing(mesh.Texture))
                {
                    if (mesh.Texture.Length > 0) mesh.Bitmap = mesh.Texture;
                    mesh.Texture = texture;
                }
                else if (texture != null && tinter.IsPalette(mesh.Texture) && !WorldFx.Logic.PartTextureNames.KeepsBitmap(fallbackTexture, mesh.Texture, texture)) mesh.Texture = texture;
                Texture(mesh, tinter, layers, fallbackTexture);
            }
            var emitter = equipped ? Equipped(part, src) : src.Emitter;
            model.Parts.Add(new ModelPart { Name = src.Name, Parent = parent, Position = pos * scale, Rotation = rot, Mesh = mesh, Emitter = emitter });
        }
    }

    /// <summary>Adds a skinned part model (robe, cloak): its bones are copies of skeleton nodes, matched by name.</summary>
    static void AttachSkinned(ModelData model, ModelData part, PltTinter tinter, byte[] layers, string fallbackTexture)
    {
        var map = new int[part.Parts.Count];
        for (int i = 0; i < part.Parts.Count; i++)
        {
            int b = model.FindPart(part.Parts[i].Name);
            map[i] = b;
        }
        var globals = part.RestGlobals();
        for (int i = 0; i < part.Parts.Count; i++)
        {
            var src = part.Parts[i];
            if (src.Mesh is not { Render: true } || src.Mesh.Indices.Length == 0) continue;
            var mesh = src.Mesh.Clone();
            Texture(mesh, tinter, layers, fallbackTexture);
            int parent = map[i] >= 0 ? map[i] : 0;
            if (mesh.IsSkinned)
            {
                var bones = new int[mesh.BoneParts.Length];
                for (int k = 0; k < bones.Length; k++)
                    bones[k] = mesh.BoneParts[k] >= 0 && mesh.BoneParts[k] < map.Length ? map[mesh.BoneParts[k]] : -1;
                mesh.BoneParts = bones;
                // Skin vertices live in the skin node's space; place the node at its rest pose under the root.
                Matrix4x4.Decompose(globals[i], out _, out var r, out var p);
                model.Parts.Add(new ModelPart { Name = src.Name + "_skin", Parent = 0, Position = p, Rotation = r, Mesh = mesh });
            }
            else
            {
                // A mesh on a node the skeleton lacks (a robe's belt pieces) rides its nearest ancestor that the skeleton
                // has, keeping its offset from it (scene robenode).
                var (bone, offset) = WorldFx.Logic.PartPlacement.RigidPlace(part, map, globals, i);
                Matrix4x4.Decompose(offset, out _, out var r, out var p);
                model.Parts.Add(new ModelPart { Name = src.Name + "_part", Parent = bone, Position = p, Rotation = r, Mesh = mesh });
            }
        }
    }

    static void AttachItem(ModelData model, ItemVisual item, ClientContent content, string bone, byte[] creatureColors, float scale = 1)
    {
        var items = content.Resources.TwoDA("baseitems");
        string cls = items.Get(item.BaseItem, "ItemClass").ToLowerInvariant();
        int type = items.GetInt(item.BaseItem, "ModelType");
        if (cls.Length == 0) return;
        var layers = Layers(creatureColors, item.Colors);
        int P(int i) => item.ModelParts.Length > i ? item.ModelParts[i] : 1;
        bool weapon = items.GetInt(item.BaseItem, "WeaponType", 0) > 0;
        string hand = item.Slot == SlotRight ? "R" : "L";
        if (type == 2)
        {
            foreach (var (piece, n) in new[] { ("b", P(0)), ("m", P(1)), ("t", P(2)) })
                if (content.Models.Get($"{cls}_{piece}_{n:000}") is { } m)
                    Attach(m, $"{cls}_{piece}_{n:000}", hand + piece);
        }
        else if (content.Models.Get($"{cls}_{P(0):000}") is { } m)
        {
            Attach(m, $"{cls}_{P(0):000}", hand);
        }

        // Request 448: a weapon's visual effect properties (fire, frost, lightning, acid, sonic, holy, negative; the
        // item's own and those a spell lays on it), as the original draws them: the weapon class's effect model,
        // {class}_fx{iprp_visualfx ModelSuffix} (wblfh_fxfire, wswls_fxholy), held in the same hand.
        // The effect models have no animations and no chain or lash nodes (wblfh_fxfire, wwhip_fxfire: two emitters at
        // the grip), so the original holds them still in the hand for flails and whips too.
        if (weapon) AttachWeaponEffects(model, item, content, cls, bone, layers, scale);

        void Attach(ModelData m, string resref, string tag)
        {
            // Weapons whose part models (through their supermodels) carry animations keep their node hierarchy, and
            // play the creature's clip of the same name: the morning star's and flails' chain (wblfh_t_001: 1hslashl,
            // 1hreadyr ... and default), the bows' limbs (bowshot), the crossbows' arms (xbowshot), the sling and whip.
            var clips = weapon ? AnimatedClips(m, content) : null;
            if (clips != null) AttachAnimated(model, m, bone, content.Tinter, layers, resref, scale, tag + "_", clips);
            else AttachRigid(model, m, bone, content.Tinter, layers, resref, equipped: true, scale: scale);
        }
    }

    /// <summary>A weapon's visual effect properties (request 448): {class}_fx{iprp_visualfx ModelSuffix} under <paramref name="bone"/>.</summary>
    static void AttachWeaponEffects(ModelData model, ItemVisual item, ClientContent content, string cls, string bone, byte[] layers, float scale = 1)
    {
        if (item.VisualEffects.Length == 0 || cls.Length == 0) return;
        var fx = content.Resources.TwoDA("iprp_visualfx");
        foreach (var row in item.VisualEffects.Distinct())
        {
            string suffix = fx.Get(row, "ModelSuffix").ToLowerInvariant();
            if (suffix.Length == 0 || suffix == "****") continue;
            string name = $"{cls}_fx{suffix}";
            if (content.Models.Get(name) is { } effect)
                AttachRigid(model, effect, bone, content.Tinter, layers, name, equipped: true, scale: scale);
        }
    }

    /// <summary>An item part model's animations through its supermodel chain that key its own nodes; null when none.</summary>
    static Dictionary<string, ModelAnimation>? AnimatedClips(ModelData part, ClientContent content)
    {
        Dictionary<string, ModelAnimation>? clips = null;
        foreach (var (name, anim, _) in content.Models.AllAnimations(part))
            if (anim.Tracks.Any(t => (t.Value.RotationTimes.Length > 0 || t.Value.PositionTimes.Length > 0) && part.FindPart(t.Key) >= 0))
                (clips ??= new(StringComparer.OrdinalIgnoreCase))[name] = anim;
        return clips;
    }

    /// <summary>An animated item attached to a creature: its renamed nodes and its clips by name.</summary>
    sealed record ItemRig(string Prefix, Dictionary<string, string> Nodes, Dictionary<string, ModelAnimation> Clips, float Scale, string Fallback);

    /// <summary>
    /// Whether the item in a hand (<paramref name="slot"/> SlotRight or SlotLeft) animates itself while held, with a
    /// pose of its own ("default"): the flails' chain, the whip's lash, the sling's strap.
    /// </summary>
    public static bool HoldsAnimatedItem(ModelData model, int slot) =>
        Rigs.TryGetValue(model, out var rigs) && rigs.Any(r => r.Prefix.StartsWith(slot == SlotRight ? "R" : "L") && r.Clips.ContainsKey("default"));

    static readonly ConditionalWeakTable<ModelData, List<ItemRig>> Rigs = new();

    /// <summary>
    /// Adds an animated item part model under a skeleton bone with its node hierarchy, its nodes renamed with
    /// <paramref name="prefix"/> (the hand and part: a dual-wielded pair of flails has the same node names twice).
    /// </summary>
    static void AttachAnimated(ModelData model, ModelData part, string bone, PltTinter tinter, byte[] layers, string fallbackTexture,
        float scale, string prefix, Dictionary<string, ModelAnimation> clips, string fallback = "default")
    {
        int hand = Bone(model, bone);
        var map = new int[part.Parts.Count];
        var nodes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < part.Parts.Count; i++)
        {
            var src = part.Parts[i];
            var mesh = src.Mesh?.Clone();
            if (mesh != null)
            {
                if (scale != 1) mesh.Vertices = mesh.Vertices.Select(v => v * scale).ToArray();
                Texture(mesh, tinter, layers, fallbackTexture);
            }
            int parent = src.Parent >= 0 && src.Parent < i ? map[src.Parent] : hand;
            string name = prefix + src.Name;
            model.Parts.Add(new ModelPart { Name = name, Parent = parent, Position = src.Position * scale, Rotation = src.Rotation, Mesh = mesh, Emitter = Equipped(part, src) });
            map[i] = model.Parts.Count - 1;
            nodes[src.Name] = name;
        }
        // A skinned mesh (the wings) names its bones by their number in the part model; give it their numbers here.
        // Left as they were, it bound to whatever creature bones had those numbers and was torn apart by them.
        for (int i = 0; i < part.Parts.Count; i++)
            if (model.Parts[map[i]].Mesh is { IsSkinned: true } skinned)
                skinned.BoneParts = skinned.BoneParts.Select(b => b >= 0 && b < map.Length ? map[b] : -1).ToArray();
        Rigs.GetOrCreateValue(model).Add(new ItemRig(prefix, nodes, clips, scale, fallback));
    }

    /// <summary>
    /// A creature clip with the tracks of its animated held items added: each item plays its clip of the same
    /// name, else its "default" pose (the morning star's chain hangs from the haft while walking). Item positions
    /// are divided by <paramref name="positionScale"/>, which the creature's clips are built with.
    /// </summary>
    public static ModelAnimation WithItemTracks(ModelData model, string clip, ModelAnimation anim, float positionScale)
    {
        if (!Rigs.TryGetValue(model, out var rigs) || rigs.Count == 0) return anim;
        ModelAnimation? merged = null;
        foreach (var rig in rigs)
        {
            if (!rig.Clips.TryGetValue(clip, out var source) && !rig.Clips.TryGetValue(rig.Fallback, out source)) continue;
            if (merged == null)
            {
                merged = new ModelAnimation { Name = anim.Name, Length = anim.Length, Transition = anim.Transition, Root = anim.Root };
                merged.Events.AddRange(anim.Events);
                foreach (var kv in anim.Tracks) merged.Tracks[kv.Key] = kv.Value;
            }
            float factor = positionScale > 0 ? rig.Scale / positionScale : 1f;
            foreach (var (node, track) in source.Tracks)
                if (rig.Nodes.TryGetValue(node, out var name) && (track.RotationTimes.Length > 0 || track.PositionTimes.Length > 0))
                    merged.Tracks[name] = new AnimationTrack
                    {
                        RotationTimes = track.RotationTimes, Rotations = track.Rotations,
                        PositionTimes = track.PositionTimes,
                        Positions = factor == 1 ? track.Positions : track.Positions.Select(v => v * factor).ToArray(),
                    };
        }
        return merged ?? anim;
    }

    /// <summary>Body part meshes without a texture use the PLT named after the part model.</summary>
    static void Texture(MeshData mesh, PltTinter tinter, byte[] layers, string fallback)
    {
        if (mesh.Texture.Length == 0) mesh.Texture = fallback;
        if (tinter.IsPalette(mesh.Texture) && tinter.Tint(mesh.Texture, layers) is { } key) mesh.Texture = key;
    }

    /// <summary>The model whose animation chain a creature uses.</summary>
    public static ModelData AnimationSource(ModelData model, ClientContent content) => model;
}
