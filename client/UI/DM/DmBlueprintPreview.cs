using System.Linq;
using Godot;
using OpenWinter.Aurora.Formats;
using OpenWinter.Aurora.Resources;
using OpenWinter.Client.Rendering;
using OpenWinter.Client.UI.Kit;
using OpenWinter.Client.Views;
using OpenWinter.Content;
using OpenWinter.Net;

namespace OpenWinter.Client.UI.DM;

/// <summary>
/// One blueprint's own model, drawn in a small 3D viewport so the DM can see what a thing looks
/// like before spawning it. Items go through <see cref="PartBasedBuilder.GroundItem"/> — the very
/// model the original shows when the item lies on the floor — and placeables through their
/// placeables.2da model, so what the preview shows is what the world will draw.
///
/// The viewport is only rendered while it is on screen (WhenParentVisible), and the camera frames
/// the model from its own bounding box, so a ring and a castle gate both fill the box.
/// </summary>
public partial class DmBlueprintPreview : VBoxContainer
{
    public static readonly Vector2 Preferred = new(300, 250);

    /// <summary>The item colours, in ItemVisual.Colors order (the UTI field names).</summary>
    static readonly string[] ColorFields = { "Cloth1Color", "Cloth2Color", "Leather1Color", "Leather2Color", "Metal1Color", "Metal2Color" };

    /// <summary>Armour part fields in ItemVisual.ArmorParts order (body part order, then robe).</summary>
    static readonly string[] ArmorPartFields =
    {
        "", "ArmorPart_Neck", "ArmorPart_Torso", "ArmorPart_Pelvis", "ArmorPart_Belt",
        "ArmorPart_RShoul", "ArmorPart_LShoul", "ArmorPart_RBicep", "ArmorPart_LBicep", "ArmorPart_RFArm",
        "ArmorPart_LFArm", "ArmorPart_RHand", "ArmorPart_LHand", "ArmorPart_RThigh", "ArmorPart_LThigh",
        "ArmorPart_RShin", "ArmorPart_LShin", "ArmorPart_RFoot", "ArmorPart_LFoot", "ArmorPart_Robe",
    };

    ClientContent _content = null!;
    SubViewportContainer _frame = null!;
    SubViewport _viewport = null!;
    Node3D _space = null!;
    Node3D _pivot = null!;
    Camera3D _camera = null!;
    Label _caption = null!;
    Label _measure = null!;
    string _shown = "";

    public static DmBlueprintPreview Make(ClientContent content)
    {
        var p = new DmBlueprintPreview { SizeFlagsVertical = SizeFlags.ExpandFill };
        p._content = content;
        return p;
    }

    public override void _Ready()
    {
        AddThemeConstantOverride("separation", 4);

        _frame = new SubViewportContainer
        {
            Stretch = true,
            CustomMinimumSize = Preferred,
            SizeFlagsVertical = SizeFlags.ExpandFill,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        AddChild(_frame);

        _viewport = new SubViewport
        {
            OwnWorld3D = true,
            Msaa3D = Viewport.Msaa.Msaa4X,
            RenderTargetUpdateMode = SubViewport.UpdateMode.WhenParentVisible,
            HandleInputLocally = false,
            RenderTargetClearMode = SubViewport.ClearMode.Always,
        };
        _frame.AddChild(_viewport);

        _viewport.AddChild(new WorldEnvironment
        {
            Environment = new Godot.Environment
            {
                BackgroundMode = Godot.Environment.BGMode.Color,
                BackgroundColor = new Color(0.05f, 0.055f, 0.065f),
                AmbientLightSource = Godot.Environment.AmbientSource.Color,
                AmbientLightColor = new Color(0.62f, 0.64f, 0.7f),
                AmbientLightEnergy = 0.9f,
                TonemapMode = Godot.Environment.ToneMapper.Filmic,
            },
        });

        Lamp(1.5f, -34, 40, 0, new Color(1f, 0.96f, 0.9f));
        Lamp(0.55f, -12, -145, 0, new Color(0.72f, 0.8f, 1f));
        Lamp(0.7f, -22, 160, 0, new Color(0.92f, 0.84f, 1f));

        // Aurora models are Z-up; the space node turns them upright for Godot.
        _space = new Node3D { RotationDegrees = new Vector3(-90, 0, 0) };
        _viewport.AddChild(_space);
        _pivot = new Node3D();
        _space.AddChild(_pivot);
        _camera = new Camera3D { Fov = 30, Current = true };
        _space.AddChild(_camera);

        _caption = UiTheme.Label("", 13, UiTheme.Text);
        _caption.ClipText = true;
        AddChild(_caption);
        _measure = UiTheme.Label("", 12, UiTheme.Muted);
        AddChild(_measure);
    }

    void Lamp(float energy, float x, float y, float z, Color color) =>
        _viewport.AddChild(new DirectionalLight3D
        {
            LightEnergy = energy,
            LightColor = color,
            RotationDegrees = new Vector3(x, y, z),
            ShadowEnabled = energy > 1f,
        });

    /// <summary>Shows one blueprint. Re-showing what is already shown does nothing.</summary>
    public void Show(string kind, string resref, string name = "")
    {
        string key = kind + "|" + resref;
        if (key == _shown) return;
        _shown = key;
        Clear();
        string shown = name.Length > 0 ? name : resref;
        _caption.Text = $"{shown}  ({resref})";

        if (ModelOf(kind, resref) is not { } data)
        {
            _measure.Text = kind switch
            {
                "item" => "這個物品藍圖沒有模型",
                "placeable" => "這個可放置物藍圖沒有模型",
                _ => "這個生物藍圖沒有模型（外觀類型不在 appearance.2da，或骨架模型不存在）",
            };
            return;
        }

        var built = ModelBuilder.BuildStatic(data, _content.Materials, shareMeshes: false);
        _pivot.AddChild(built.Root);
        Frame(built.Root);
    }

    public void Clear()
    {
        foreach (var child in _pivot.GetChildren())
        {
            _pivot.RemoveChild(child);
            child.QueueFree();
        }
        _shown = "";
    }

    // ------------------------------------------------------------------ 藍圖 → 模型

    ModelData? ModelOf(string kind, string resref)
    {
        switch (kind)
        {
            case "item":
                if (_content.Resources.ReadGff(resref, ResType.Uti) is not { } uti) return null;
                return PartBasedBuilder.GroundItem(VisualOf(uti), _content);

            case "placeable":
                if (_content.Resources.ReadGff(resref, ResType.Utp) is not { } utp) return null;
                int appearance = (int)utp.GetInt("Appearance");
                string model = _content.Resources.TwoDA("placeables").Get(appearance, "ModelName");
                return string.IsNullOrEmpty(model) ? null : _content.Models.Get(model);

            case "creature":
                // A creature is not one model: the skeleton plus a mesh per body part, plus what it wears and holds.
                // DmCreatureLook rebuilds the look the way the server builds it from a live creature.
                return DmCreatureLook.FromUtc(_content, resref) is { } look
                    ? PartBasedBuilder.Build(look, _content)
                    : null;

            default:
                return null;
        }
    }

    /// <summary>The ItemVisual the ground model is built from (the same fields the server reads).</summary>
    public static ItemVisual VisualOf(GffStruct uti) => new()
    {
        Slot = 0,
        BaseItem = (int)uti.GetInt("BaseItem"),
        ModelParts = new[]
        {
            (ushort)uti.GetInt("ModelPart1"), (ushort)uti.GetInt("ModelPart2"), (ushort)uti.GetInt("ModelPart3"),
        },
        Colors = ColorFields.Select(f => (byte)uti.GetInt(f)).ToArray(),
        ArmorParts = ArmorPartFields.Select(f => f.Length == 0 ? (ushort)0 : (ushort)uti.GetInt(f)).ToArray(),
        LightColor = ItemVisual.NoLight,
    };

    /// <summary>The ItemVisual of an item blueprint by resref, or null when the file is not there.</summary>
    public static ItemVisual? VisualOf(ClientContent content, string resref)
    {
        if (resref.Length == 0) return null;
        return content.Resources.ReadGff(resref, ResType.Uti) is { } uti ? VisualOf(uti) : null;
    }

    // ------------------------------------------------------------------ 取景

    void Frame(Node3D root)
    {
        Aabb? box = null;
        Collect(root, Transform3D.Identity, ref box);
        if (box is not { } b || b.Size.LengthSquared() < 1e-8f)
        {
            _camera.Position = new Vector3(0, 0.35f, 1.8f);
            _camera.LookAt(Vector3.Zero);
            _measure.Text = "";
            return;
        }

        _pivot.Position = -b.GetCenter();
        float radius = Mathf.Max(b.Size.Length() * 0.5f, 0.005f);
        float dist = radius / Mathf.Tan(Mathf.DegToRad(_camera.Fov * 0.5f)) * 1.25f;
        _camera.Position = new Vector3(0, radius * 0.45f, dist);
        _camera.LookAt(Vector3.Zero);
        _measure.Text = $"{b.Size.X:0.00} × {b.Size.Y:0.00} × {b.Size.Z:0.00}（模型座標，公尺）";
    }

    static void Collect(Node3D node, Transform3D parent, ref Aabb? all)
    {
        var here = parent * node.Transform;
        if (node is MeshInstance3D { Mesh: not null } mesh)
        {
            var box = here * mesh.GetAabb();
            all = all is { } have ? have.Merge(box) : box;
        }
        foreach (var child in node.GetChildren())
            if (child is Node3D child3) Collect(child3, here, ref all);
    }
}
