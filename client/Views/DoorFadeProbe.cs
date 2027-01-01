using System.Text.Json;
using OpenWinter.Aurora.Resources;
using OpenWinter.Content;
using OpenWinter.Net;
using Godot;

namespace OpenWinter.Client.Views;

/// <summary>
/// Real-render door camera-fade probe. Builds the actual appearance 71 door in an isolated
/// SubViewport world, holds camera and door pose fixed, and only switches UpdateDoorCamera
/// between same-side and opposite-side actors. Visibility and restoration are checked with rendered
/// pixels; separate state and material-binding assertions check ownership and shared-resource isolation.
/// An authored cutout panel also checks actual blending, texture holes, shared-material isolation,
/// highlight ownership and exact restoration across repeated camera-side changes.
/// </summary>
public static class DoorFadeProbe
{
    const int AppearanceRow = 71;
    const string ExpectedModel = "ttd_udoor_03";
    const float SolidThreshold = .06f;
    const float VisibleMinDelta = .01f;
    const float VisibleRelativeDelta = .05f;
    const float MinSolidFraction = .0005f;
    const float MinFadedVisibleFraction = .05f;
    const float MinFadedMeanDelta = .005f;
    const float RestoreMaxDelta = .04f;
    const float RestoreMeanDelta = .002f;
    const float RestoreChangedThreshold = .02f;
    const float RestoreChangedFraction = .002f;

    sealed class FadeStats
    {
        public int Width, Height, TotalPixels, SolidPixels, VisiblePixels;
        public float SolidFraction, OpaqueMeanDelta, TargetMeanDelta, TargetMaxDelta, TargetVsOpaqueMeanDelta, BackgroundMaxDelta;

        public float VisibleFraction => SolidPixels > 0 ? (float)VisiblePixels / SolidPixels : 0f;

        public Dictionary<string, object?> ToJson(string prefix) => new()
        {
            ["width"] = Width,
            ["height"] = Height,
            ["totalPixels"] = TotalPixels,
            ["backgroundMaxDelta"] = BackgroundMaxDelta,
            ["solidPixels"] = SolidPixels,
            ["solidFraction"] = SolidFraction,
            ["opaqueMeanDelta"] = OpaqueMeanDelta,
            [$"{prefix}VisiblePixels"] = VisiblePixels,
            [$"{prefix}VisibleFraction"] = VisibleFraction,
            [$"{prefix}MeanDelta"] = TargetMeanDelta,
            [$"{prefix}MaxDelta"] = TargetMaxDelta,
            [$"{prefix}VsOpaqueMeanDelta"] = TargetVsOpaqueMeanDelta,
        };
    }

    sealed class PoseObservation
    {
        public string Pose = "";
        public bool OpaqueFaded;
        public float OpaqueAlpha;
        public bool Faded;
        public float FadedAlpha;
        public int SolidPixels;
        public float SolidFraction;
        public float BackgroundMaxDelta;
        public int FadedVisiblePixels;
        public float FadedVisibleFraction;
        public float FadedMeanDelta;
        public bool RestoredFaded;
        public float RestoredAlpha;
        public float RestoredMaxDelta;
        public float RestoredMeanDelta;
        public float RestoredChangedFraction;
    }

    public static async Task<int> Run(Node owner, string directory)
    {
        Directory.CreateDirectory(directory);
        var report = new Dictionary<string, object?>
        {
            ["probe"] = "door-fade",
            ["appearance"] = AppearanceRow,
            ["directory"] = directory,
            ["thresholds"] = new Dictionary<string, object?>
            {
                ["solid"] = SolidThreshold,
                ["visibleMinDelta"] = VisibleMinDelta,
                ["visibleRelativeDelta"] = VisibleRelativeDelta,
                ["minSolidFraction"] = MinSolidFraction,
                ["minFadedVisibleFraction"] = MinFadedVisibleFraction,
                ["minFadedMeanDelta"] = MinFadedMeanDelta,
                ["restoreMaxDelta"] = RestoreMaxDelta,
                ["restoreMeanDelta"] = RestoreMeanDelta,
                ["restoreChangedThreshold"] = RestoreChangedThreshold,
                ["restoreChangedFraction"] = RestoreChangedFraction,
            },
        };
        var checks = new List<string>();
        var posesReport = new List<Dictionary<string, object?>>();
        report["checks"] = checks;
        report["poses"] = posesReport;

        void WriteReport() => File.WriteAllText(Path.Combine(directory, "result.json"),
            JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true }));
        void Require(bool condition, string label)
        {
            if (!condition) throw new InvalidOperationException(label);
            checks.Add(label);
        }

        SubViewport? viewport = null;
        try
        {

            var cfg = LocalConfig.Find(ProjectSettings.GlobalizePath("res://"));
            if (cfg == null) throw new InvalidOperationException("local config not found (res:// config/local.json)");
            using var resources = ResMan.ForClient(new GamePaths(cfg.GameRoot, cfg.UserRoot, cfg.Language), [], "");
            var content = new ClientContent(resources);
            string modelName = resources.TwoDA("doortypes").Get(AppearanceRow, "Model");
            var model = content.Models.Get(modelName);
            if (model == null) throw new InvalidOperationException($"appearance {AppearanceRow} model '{modelName}' not found");
            report["model"] = modelName;

            var bounds = ModelBounds(model);
            var center = (bounds.Min + bounds.Max) * .5f;
            float spanX = bounds.Max.X - bounds.Min.X;
            float spanZ = bounds.Max.Z - bounds.Min.Z;
            float extent = Math.Max(Math.Max(spanX, spanZ), .5f);
            float orthoSize = extent * 1.4f + .5f;
            float distance = extent * 3f + 4f;
            report["modelBounds"] = new Dictionary<string, object?>
            {
                ["min"] = new[] { bounds.Min.X, bounds.Min.Y, bounds.Min.Z },
                ["max"] = new[] { bounds.Max.X, bounds.Max.Y, bounds.Max.Z },
                ["orthoSize"] = orthoSize,
                ["cameraDistance"] = distance,
            };

            var view = new SubViewport
            {
                Name = "DoorFadeProbeViewport",
                OwnWorld3D = true,
                TransparentBg = false,
                Size = new Vector2I(512, 512),
                Msaa3D = Viewport.Msaa.Disabled,
                RenderTargetUpdateMode = SubViewport.UpdateMode.Always,
                RenderTargetClearMode = SubViewport.ClearMode.Always,
            };
            viewport = view;
            owner.AddChild(view);

            var environment = new Godot.Environment
            {
                BackgroundMode = Godot.Environment.BGMode.Color,
                BackgroundColor = new Color(.02f, .05f, .14f),
                AmbientLightSource = Godot.Environment.AmbientSource.Color,
                AmbientLightColor = new Color(.88f, .92f, 1f),
                AmbientLightEnergy = .9f,
                TonemapMode = Godot.Environment.ToneMapper.Linear,
            };
            view.AddChild(new WorldEnvironment { Environment = environment });

            var areaRoot = new Node3D { Name = "AreaSpace", RotationDegrees = new Vector3(-90, 0, 0) };
            view.AddChild(areaRoot);

            var camera = new Camera3D
            {
                Name = "DoorFadeCamera",
                Current = true,
                Projection = Camera3D.ProjectionType.Orthogonal,
                Size = orthoSize,
                Near = .05f,
                Far = distance * 4f + extent * 4f + 50f,
            };
            view.AddChild(camera);

            async Task WaitFrames(int count)
            {
                for (int i = 0; i < count; i++)
                    await owner.ToSignal(owner.GetTree(), SceneTree.SignalName.ProcessFrame);
                // The game window may be minimized while the user plays: force the render server
                // to draw and finish this isolated viewport instead of relying on the foreground.
                RenderingServer.ForceSync();
                RenderingServer.ForceDraw();
                RenderingServer.ForceSync();
            }

            await WaitFrames(2);
            var targetWorld = areaRoot.ToGlobal(center);
            var eyeWorld = areaRoot.ToGlobal(new Vector3(center.X, center.Y - distance, center.Z));
            var upWorld = areaRoot.GlobalTransform.Basis * Vector3.Back;
            camera.GlobalPosition = eyeWorld;
            camera.LookAt(targetWorld, upWorld);
            view.AddChild(new OmniLight3D
            {
                Name = "DoorFadeLight",
                Position = eyeWorld + upWorld * (extent * .5f),
                LightColor = Colors.White,
                LightEnergy = 1.6f,
                OmniRange = distance * 2.5f + extent * 3f,
                ShadowEnabled = false,
            });
            await WaitFrames(2);

            Image Grab()
            {
                var image = view.GetTexture().GetImage();
                if (image.GetFormat() != Image.Format.Rgba8) image.Convert(Image.Format.Rgba8);
                return image;
            }
            async Task<Image> Capture(string fileName)
            {
                await WaitFrames(4);
                var image = Grab();
                image.SavePng(Path.Combine(directory, fileName));
                return image;
            }

            var poses = new (string Name, ObjectFlags Flags)[]
            {
                ("closed", ObjectFlags.Selectable),
                ("opened2", ObjectFlags.Selectable | ObjectFlags.Open | ObjectFlags.OpenSide2),
            };
            var observations = new List<PoseObservation>();
            uint objectId = 1;
            foreach (var (poseName, flags) in poses)
            {
                var poseReport = new Dictionary<string, object?>
                {
                    ["pose"] = poseName,
                    ["flags"] = flags.ToString(),
                    ["files"] = new Dictionary<string, object?>(),
                };
                posesReport.Add(poseReport);
                var files = (Dictionary<string, object?>)poseReport["files"]!;
                string prefix = $"appearance{AppearanceRow}_{poseName}";
                string FileName(string suffix) => $"{prefix}_{suffix}.png";

                var spawn = new SpawnMessage
                {
                    ObjectId = objectId++,
                    Kind = ObjectKind.Door,
                    Flags = flags,
                    Appearance = new Appearance { Type = AppearanceRow },
                };
                var door = StaticObjectView.Create(spawn, content);
                if (door == null)
                    throw new InvalidOperationException($"{poseName}: StaticObjectView.Create returned null for appearance {AppearanceRow} ({modelName})");
                areaRoot.AddChild(door);
                door.Position = Vector3.Zero;
                door.Rotation = Vector3.Zero;
                var animation = door.GetNodeOrNull<AnimationPlayer>("AnimationPlayer");
                animation?.Advance(.1);
                animation?.Pause();
                await WaitFrames(4);
                poseReport["animation"] = animation == null ? "" : $"{animation.CurrentAnimation}/{animation.AssignedAnimation}";

                // 1. Hidden door: pure environment background.
                door.Visible = false;
                var backgroundImage = await Capture(FileName("background"));
                files["background"] = FileName("background");
                door.Visible = true;

                var actorY = Math.Max(2f, extent * .5f);
                var sameActor = door.ToGlobal(new Vector3(center.X, center.Y - actorY, center.Z));
                var oppositeActor = door.ToGlobal(new Vector3(center.X, center.Y + actorY, center.Z));
                var eye = camera.GlobalPosition;

                // 2. Opaque same-side door.
                door.UpdateDoorCamera(eye, sameActor);
                bool opaqueFaded = door.CameraFaded;
                float opaqueAlpha = door.PresentationAlpha;
                poseReport["opaqueCameraFaded"] = opaqueFaded;
                poseReport["opaquePresentationAlpha"] = opaqueAlpha;
                var opaqueImage = await Capture(FileName("opaque"));
                files["opaque"] = FileName("opaque");

                // 3. Opposite-side actor makes UpdateDoorCamera fade the door to 0.25.
                door.UpdateDoorCamera(eye, oppositeActor);
                bool faded = door.CameraFaded;
                float fadedAlpha = door.PresentationAlpha;
                poseReport["fadedCameraFaded"] = faded;
                poseReport["fadedPresentationAlpha"] = fadedAlpha;
                var fadedImage = await Capture(FileName("faded"));
                files["faded"] = FileName("faded");


                int width = backgroundImage.GetWidth();
                int height = backgroundImage.GetHeight();
                byte[] backgroundBytes = backgroundImage.GetData();
                byte[] opaqueBytes = opaqueImage.GetData();
                byte[] fadedBytes = fadedImage.GetData();
                var stats = Measure(backgroundBytes, opaqueBytes, fadedBytes, width, height);
                poseReport["stats"] = stats.ToJson("faded");
                GD.Print($"[door-fade] {poseName}: solid={stats.SolidPixels}px ({stats.SolidFraction:P1}), fadedVisible={stats.VisibleFraction:P1} ({stats.VisiblePixels}/{stats.SolidPixels}), fadedMeanDelta={stats.TargetMeanDelta:F4}, bgMaxDelta={stats.BackgroundMaxDelta:F4}");

                // 4. Same-side again must restore opacity to the original opaque image; wait for the frame.
                door.UpdateDoorCamera(eye, sameActor);
                bool restoredFaded = door.CameraFaded;
                float restoredAlpha = door.PresentationAlpha;
                Image? restoredImage = null;
                float restoredMax = 0f, restoredMean = 0f, restoredChanged = 0f;
                int restoredAttempts = 0;
                for (int attempt = 1; attempt <= 40; attempt++)
                {
                    await WaitFrames(2);
                    var image = Grab();
                    var diff = Diff(opaqueBytes, image.GetData(), width, height, RestoreChangedThreshold);
                    restoredMean = diff.Mean;
                    restoredMax = diff.Max;
                    restoredChanged = diff.Changed;
                    restoredImage = image;
                    restoredAttempts = attempt;
                    if (restoredMax <= RestoreMaxDelta && restoredMean <= RestoreMeanDelta && restoredChanged <= RestoreChangedFraction) break;
                }
                restoredImage!.SavePng(Path.Combine(directory, FileName("restored")));
                files["restored"] = FileName("restored");
                poseReport["restore"] = new Dictionary<string, object?>
                {
                    ["cameraFaded"] = restoredFaded,
                    ["presentationAlpha"] = restoredAlpha,
                    ["waitAttempts"] = restoredAttempts,
                    ["meanDeltaVsOpaque"] = restoredMean,
                    ["maxDeltaVsOpaque"] = restoredMax,
                    ["changedFractionThreshold"] = RestoreChangedThreshold,
                    ["changedFraction"] = restoredChanged,
                };
                observations.Add(new PoseObservation
                {
                    Pose = poseName,
                    OpaqueFaded = opaqueFaded,
                    OpaqueAlpha = opaqueAlpha,
                    Faded = faded,
                    FadedAlpha = fadedAlpha,
                    SolidPixels = stats.SolidPixels,
                    SolidFraction = stats.SolidFraction,
                    BackgroundMaxDelta = stats.BackgroundMaxDelta,
                    FadedVisiblePixels = stats.VisiblePixels,
                    FadedVisibleFraction = stats.VisibleFraction,
                    FadedMeanDelta = stats.TargetMeanDelta,
                    RestoredFaded = restoredFaded,
                    RestoredAlpha = restoredAlpha,
                    RestoredMaxDelta = restoredMax,
                    RestoredMeanDelta = restoredMean,
                    RestoredChangedFraction = restoredChanged,
                });
                door.QueueFree();
                await WaitFrames(1);
                GD.Print($"[door-fade] {poseName}: restored wait={restoredAttempts} maxDelta={restoredMax:F4} mean={restoredMean:F4} changed={restoredChanged:P2}");
            }

            await CheckCutoutBlend(owner, Require);

            Require(modelName.Equals(ExpectedModel, StringComparison.OrdinalIgnoreCase),
                $"appearance {AppearanceRow} resolves to {ExpectedModel} (got '{modelName}')");
            foreach (var obs in observations)
            {
                string p = obs.Pose;
                Require(obs.SolidPixels >= 50 && obs.SolidFraction >= MinSolidFraction,
                    $"{p}: real door renders against background ({obs.SolidPixels} solid px, {obs.SolidFraction:P2})");
                Require(obs.BackgroundMaxDelta <= .02f,
                    $"{p}: hidden-door background is uniform (max delta {obs.BackgroundMaxDelta:F4})");
                Require(!obs.OpaqueFaded && Math.Abs(obs.OpaqueAlpha - 1f) < .001f,
                    $"{p}: same-side UpdateDoorCamera keeps PresentationAlpha 1");
                Require(obs.Faded && Math.Abs(obs.FadedAlpha - .25f) < .001f,
                    $"{p}: opposite-side UpdateDoorCamera sets PresentationAlpha .25");
                Require(obs.FadedVisibleFraction > MinFadedVisibleFraction,
                    $"{p}: faded door retains visible pixels (> {MinFadedVisibleFraction:P0} of solid mask; got {obs.FadedVisibleFraction:P2}, {obs.FadedVisiblePixels}/{obs.SolidPixels})");
                Require(obs.FadedMeanDelta > MinFadedMeanDelta,
                    $"{p}: faded door differs from background on solid pixels (mean {obs.FadedMeanDelta:F4} > {MinFadedMeanDelta:F4})");
                Require(!obs.RestoredFaded && Math.Abs(obs.RestoredAlpha - 1f) < .001f,
                    $"{p}: restoring same-side UpdateDoorCamera returns PresentationAlpha 1");
                Require(obs.RestoredMaxDelta <= RestoreMaxDelta && obs.RestoredMeanDelta <= RestoreMeanDelta && obs.RestoredChangedFraction <= RestoreChangedFraction,
                    $"{p}: opaque screenshot restored near original (max {obs.RestoredMaxDelta:F4}, mean {obs.RestoredMeanDelta:F4}, changed {obs.RestoredChangedFraction:P2})");
            }
            report["passed"] = true;
            WriteReport();
            GD.Print($"[door-fade] {checks.Count} checks passed");
            return 0;
        }
        catch (Exception e)
        {
            report["passed"] = false;
            report["error"] = e.ToString();
            try { WriteReport(); }
            catch (Exception writeError) { GD.PushError($"[door-fade] could not write result.json: {writeError}"); }
            try { File.WriteAllText(Path.Combine(directory, "failure.txt"), e.ToString()); }
            catch (Exception writeError) { GD.PushError($"[door-fade] could not write failure.txt: {writeError}"); }
            GD.PushError(e.ToString());
            return 1;
        }
        finally
        {
            if (viewport != null && GodotObject.IsInstanceValid(viewport)) viewport.QueueFree();
        }
    }

    // Authored red/transparent control separates real blending from merely disabling the cutoff.
    static async Task CheckCutoutBlend(Node owner, Action<bool, string> require)
    {
        var viewport = new SubViewport
        {
            OwnWorld3D = true, Size = new Vector2I(128, 128),
            RenderTargetUpdateMode = SubViewport.UpdateMode.Always,
            RenderTargetClearMode = SubViewport.ClearMode.Always,
        };
        owner.AddChild(viewport);
        try
        {
            viewport.AddChild(new WorldEnvironment { Environment = new Godot.Environment
            { BackgroundMode = Godot.Environment.BGMode.Color, BackgroundColor = Colors.Black,
              TonemapMode = Godot.Environment.ToneMapper.Linear } });
            var camera = new Camera3D { Current = true, Projection = Camera3D.ProjectionType.Orthogonal,
                Size = 2f, Position = new Vector3(0, 0, 3) };
            viewport.AddChild(camera);
            using var pixels = Image.CreateEmpty(2, 1, false, Image.Format.Rgba8);
            pixels.SetPixel(0, 0, new Color(1, 0, 0, 0));
            pixels.SetPixel(1, 0, new Color(1, 0, 0, 1));
            var source = new StandardMaterial3D
            {
                AlbedoTexture = ImageTexture.CreateFromImage(pixels),
                ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
                TextureFilter = BaseMaterial3D.TextureFilterEnum.Nearest,
                Transparency = BaseMaterial3D.TransparencyEnum.AlphaScissor,
                AlphaScissorThreshold = .5f, CullMode = BaseMaterial3D.CullModeEnum.Disabled,
            };
            var mesh = new QuadMesh { Size = new Vector2(2, 2), Material = source };
            var door = new StaticObjectView();
            door.Init(new SpawnMessage { ObjectId = 999, Kind = ObjectKind.Door, Flags = ObjectFlags.Selectable });
            viewport.AddChild(door);
            var panel = new MeshInstance3D { Mesh = mesh };
            door.AddChild(panel);
            var peer = new MeshInstance3D { Mesh = mesh, Visible = false };
            viewport.AddChild(peer);
            var eye = new Vector3(0, -3, 0);
            var same = new Vector3(0, -2, 0);
            var opposite = new Vector3(0, 2, 0);
            async Task<Image> Grab()
            {
                for (int i = 0; i < 4; i++)
                    await owner.ToSignal(owner.GetTree(), SceneTree.SignalName.ProcessFrame);
                RenderingServer.ForceSync(); RenderingServer.ForceDraw(); RenderingServer.ForceSync();
                return viewport.GetTexture().GetImage();
            }
            door.UpdateDoorCamera(eye, same);
            using var opaque = await Grab();
            require(opaque.GetPixel(96, 64).R > .95f, "cutout control: opaque red half renders");
            require(opaque.GetPixel(32, 64).R < .01f, "cutout control: original texture hole is empty");
            Material? firstBlend = null;
            for (int cycle = 0; cycle < 3; cycle++)
            {
                door.UpdateDoorCamera(eye, opposite);
                firstBlend ??= panel.GetActiveMaterial(0);
                require(panel.GetActiveMaterial(0) == firstBlend, $"cutout cycle {cycle}: repeated camera switches reuse the private blend");
                using var faded = await Grab();
                float red = faded.GetPixel(96, 64).R;
                require(red > .1f && red < .85f, $"cutout cycle {cycle}: fades instead of disappearing or staying opaque ({red:F3})");
                require(faded.GetPixel(32, 64).R < .01f, $"cutout cycle {cycle}: texture hole stays empty while faded");
                require(source.Transparency == BaseMaterial3D.TransparencyEnum.AlphaScissor && source.AlphaScissorThreshold == .5f,
                    $"cutout cycle {cycle}: shared source material is unchanged");
                require(peer.GetActiveMaterial(0) == source && peer.Transparency == 0,
                    $"cutout cycle {cycle}: another instance sharing the material stays untouched");
                door.UpdateDoorCamera(eye, same);
                using var restored = await Grab();
                require(restored.GetPixel(96, 64).R > .95f && restored.GetPixel(32, 64).R < .01f,
                    $"cutout cycle {cycle}: opaque shape and hole restore");
                require(panel.GetActiveMaterial(0) == source && panel.GetSurfaceOverrideMaterial(0) == null,
                    $"cutout cycle {cycle}: original material binding restores");
            }
            // Highlight copies must never be captured as the material to restore.
            Rendering.Hilite.Apply(door, Colors.Cyan);
            door.UpdateDoorCamera(eye, opposite);
            Rendering.Hilite.Remove(door);
            require(panel.GetActiveMaterial(0) == firstBlend, "highlight before fade restores the private blend, not a stale highlight");
            Rendering.Hilite.Apply(door, Colors.Cyan);
            door.UpdateDoorCamera(eye, same);
            Rendering.Hilite.Remove(door);
            require(panel.GetActiveMaterial(0) == source && panel.GetSurfaceOverrideMaterial(0) == null,
                "highlight during fade restores the original scissor binding when opacity returns");
            // Duration glow and pointer highlighting have independent owners.
            Rendering.Hilite.SetEffectGlow(door, Colors.Green);
            Rendering.Hilite.Apply(door, Colors.Cyan);
            door.UpdateDoorCamera(eye, opposite);
            Rendering.Hilite.Remove(door);
            Rendering.Hilite.SetEffectGlow(door, null);
            require(panel.GetActiveMaterial(0) == firstBlend, "pointer and duration glow survive a base-material change without stale copies");
            door.UpdateDoorCamera(eye, same);
            // Existing surface overrides and whole-mesh overrides retain their exact bindings.
            panel.SetSurfaceOverrideMaterial(0, source);
            door.UpdateDoorCamera(eye, opposite);
            door.UpdateDoorCamera(eye, same);
            require(panel.GetSurfaceOverrideMaterial(0) == source, "an existing non-null surface override is restored");
            panel.SetSurfaceOverrideMaterial(0, null);
            panel.MaterialOverride = source;
            door.UpdateDoorCamera(eye, opposite);
            using var overrideFade = await Grab();
            require(overrideFade.GetPixel(96, 64).R > .1f && overrideFade.GetPixel(96, 64).R < .85f
                && overrideFade.GetPixel(32, 64).R < .01f, "whole-mesh cutout override blends with empty holes");
            door.UpdateDoorCamera(eye, same);
            require(panel.MaterialOverride == source, "whole-mesh override is restored exactly");
            panel.MaterialOverride = null;
            // Removing a skin while still on the far side must reveal a blended cutout,
            // even when the skin was already present when camera fading began.
            door.SetEffectLook(1000, new ObjectView.EffectLook { Skin = source.AlbedoTexture });
            door.UpdateDoorCamera(eye, opposite);
            door.SetEffectLook(1000, null);
            using var clearedSkinFade = await Grab();
            float clearedSkinRed = clearedSkinFade.GetPixel(96, 64).R;
            require(clearedSkinRed > .1f && clearedSkinRed < .85f
                && clearedSkinFade.GetPixel(32, 64).R < .01f,
                "skin before fade: clearing skin keeps the faded cutout visible with empty holes");
            door.UpdateDoorCamera(eye, same);
            require(panel.MaterialOverride == null && panel.GetSurfaceOverrideMaterial(0) == null
                && panel.GetActiveMaterial(0) == source,
                "skin before fade: clearing skin and ending fade restores original bindings");
            // Ordinary opaque materials must keep their existing instance-alpha path.
            var plain = new StandardMaterial3D { AlbedoColor = Colors.Red,
                ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded };
            panel.SetSurfaceOverrideMaterial(0, plain);
            door.UpdateDoorCamera(eye, opposite);
            using var plainFade = await Grab();
            require(panel.GetActiveMaterial(0) == plain && plain.Transparency == BaseMaterial3D.TransparencyEnum.Disabled,
                "opaque material is not replaced by cutout handling");
            require(plainFade.GetPixel(96, 64).R > .1f && plainFade.GetPixel(96, 64).R < .85f,
                "ordinary opaque door still fades");
            door.UpdateDoorCamera(eye, same);
        }
        finally
        {
            viewport.QueueFree();
        }
    }

    static (Vector3 Min, Vector3 Max) ModelBounds(ModelData model)
    {
        var rest = model.RestGlobals();
        var min = new Vector3(float.MaxValue, float.MaxValue, float.MaxValue);
        var max = new Vector3(float.MinValue, float.MinValue, float.MinValue);
        bool any = false;
        for (int i = 0; i < model.Parts.Count; i++)
        {
            var mesh = model.Parts[i].Mesh;
            if (mesh == null || !Rendering.ModelBuilder.Drawable(mesh)) continue;
            var transform = Rendering.Convert.T(rest[i]);
            foreach (var vertex in mesh.Vertices)
            {
                var p = transform * Rendering.Convert.V(vertex);
                min = new Vector3(MathF.Min(min.X, p.X), MathF.Min(min.Y, p.Y), MathF.Min(min.Z, p.Z));
                max = new Vector3(MathF.Max(max.X, p.X), MathF.Max(max.Y, p.Y), MathF.Max(max.Z, p.Z));
                any = true;
            }
        }
        if (!any) throw new InvalidOperationException($"model {model.Name} has no drawable vertices for framing");
        return (min, max);
    }

    static float Delta(byte[] a, byte[] b, int pixel)
    {
        int o = pixel * 4;
        return Math.Max(Math.Abs(a[o] - b[o]), Math.Max(Math.Abs(a[o + 1] - b[o + 1]), Math.Abs(a[o + 2] - b[o + 2]))) / 255f;
    }

    static FadeStats Measure(byte[] background, byte[] opaque, byte[] target, int width, int height)
    {
        int total = width * height;
        if (background.Length < total * 4 || opaque.Length < total * 4 || target.Length < total * 4)
            throw new InvalidOperationException($"unexpected image data lengths bg={background.Length} opaque={opaque.Length} target={target.Length} for {width}x{height}");
        int solid = 0, visible = 0;
        double opaqueSum = 0, targetSum = 0, crossSum = 0;
        float targetMax = 0f, backgroundMax = 0f;
        for (int i = 0; i < total; i++)
        {
            int o = i * 4;
            float bgDelta = Math.Max(Math.Abs(background[o] - background[0]),
                Math.Max(Math.Abs(background[o + 1] - background[1]), Math.Abs(background[o + 2] - background[2]))) / 255f;
            if (bgDelta > backgroundMax) backgroundMax = bgDelta;
            float opaqueDelta = Delta(opaque, background, i);
            if (opaqueDelta <= SolidThreshold) continue;
            solid++;
            float targetDelta = Delta(target, background, i);
            float crossDelta = Delta(target, opaque, i);
            opaqueSum += opaqueDelta;
            targetSum += targetDelta;
            crossSum += crossDelta;
            if (targetDelta > targetMax) targetMax = targetDelta;
            if (targetDelta > Math.Max(VisibleMinDelta, VisibleRelativeDelta * opaqueDelta)) visible++;
        }
        return new FadeStats
        {
            Width = width,
            Height = height,
            TotalPixels = total,
            BackgroundMaxDelta = backgroundMax,
            SolidPixels = solid,
            VisiblePixels = visible,
            SolidFraction = (float)solid / total,
            OpaqueMeanDelta = solid > 0 ? (float)(opaqueSum / solid) : 0f,
            TargetMeanDelta = solid > 0 ? (float)(targetSum / solid) : 0f,
            TargetMaxDelta = targetMax,
            TargetVsOpaqueMeanDelta = solid > 0 ? (float)(crossSum / solid) : 0f,
        };
    }

    static (float Mean, float Max, float Changed) Diff(byte[] a, byte[] b, int width, int height, float changedThreshold)
    {
        int total = width * height;
        if (a.Length < total * 4 || b.Length < total * 4)
            throw new InvalidOperationException($"unexpected image data lengths a={a.Length} b={b.Length} for {width}x{height}");
        double sum = 0;
        float max = 0f;
        int changed = 0;
        for (int i = 0; i < total; i++)
        {
            float d = Delta(a, b, i);
            sum += d;
            if (d > max) max = d;
            if (d > changedThreshold) changed++;
        }
        return ((float)(sum / total), max, (float)changed / total);
    }
}
