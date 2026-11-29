using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.U2D.Sprites;
using UnityEngine;
using Object = UnityEngine.Object;

/// <summary>Builds the Reaper review sheets and Animator assets without changing source PNGs or game data.</summary>
public static class ReaperVisualBuilder
{
    private const string ManifestPath = "art/production/graphics-remake/wave-b/reaper/2026-10-03/manifest.json";
    private const string ProposalPath = "art/production/graphics-remake/wave-b/reaper/2026-10-03/import-proposal.json";
    private const string OutputRoot = "Assets/Resources/RemakeV1/Enemies/Reaper/";
    private const string AnimatorRoot = "Assets/Resources/Animators/Enemies/Reaper/";
    private const string PortraitSourcePath = "art/review/2026-09-13-reaper-animation/production-drafts/reaper/rgba_v4_scythe/frames/01.png";
    private const int CellWidth = 384, CellHeight = 512, SheetWidth = 1536, SheetHeight = 1024, FrameCount = 8;

    [Serializable] private sealed class Manifest { public Clip reference; public Clip[] animations; }
    [Serializable] private sealed class Clip
    {
        public string id, label, sheet, status; public int[] cell; public int cols, rows, frameCount; public int[] durations; public bool loop; public string[] notes; public Alignment alignment;
    }
    [Serializable] private sealed class Alignment { [NonSerialized] public int[][] anchors; public float scale; public int[] target; public bool useIdleBookends; }
    [Serializable] private sealed class Proposal { public ProposalClip[] clips; }
    [Serializable] private sealed class ProposalClip { public string id; public float pixelsPerUnit; public ProposalFrame[] frames; }
    [Serializable] private sealed class ProposalFrame { public int index; public float[] pivot; }
    [Serializable] private sealed class Report
    {
        public string unityVersion, completedUtc, manifest, proposal; public bool passed; public int importedSheets, importedSprites; public bool controllerValidated; public List<string> errors = new List<string>(); public List<SheetReport> sheets = new List<SheetReport>(); public List<ClipReport> clips = new List<ClipReport>();
    }
    [Serializable] private sealed class SheetReport { public string path; public int sprites; public float pixelsPerUnit; public bool pivotsValid; }
    [Serializable] private sealed class ClipReport { public string id, path; public float duration; public bool loop, curveValid, statesValid; public string[] sprites; }

    private sealed class SheetResult { public string path; public Sprite[] sprites; public float ppu; }

    [MenuItem("Tools/Graphics Remake/Build Reaper Visuals")]
    public static void BuildMenu() { BuildAndValidate(); }

    public static bool BuildAndValidate()
    {
        var report = new Report { unityVersion = Application.unityVersion, manifest = ManifestPath, proposal = ProposalPath };
        try
        {
            string root = ProjectRoot();
            string manifestFile = Absolute(root, ManifestPath), proposalFile = Absolute(root, ProposalPath);
            Require(File.Exists(manifestFile), "Missing manifest: " + manifestFile);
            Require(File.Exists(proposalFile), "Missing import proposal: " + proposalFile);
            var manifest = JsonUtility.FromJson<Manifest>(File.ReadAllText(manifestFile));
            var proposal = JsonUtility.FromJson<Proposal>(File.ReadAllText(proposalFile));
            Require(manifest != null && manifest.reference != null && manifest.animations != null && manifest.animations.Length == 4, "Manifest must contain reference and four animations.");
            Require(manifest.reference.cell != null && manifest.reference.cell.Length == 2 && manifest.reference.cell[0] == CellWidth && manifest.reference.cell[1] == CellHeight, "Reference cell must be 384x512.");
            Require(manifest.reference.frameCount == FrameCount, "Reference must contain eight frames.");
            Require(manifest.reference.alignment != null, "Reference alignment is required.");
            ApplyProposalAlignment(manifest, proposal);
            foreach (var clip in manifest.animations) ValidateManifestClip(clip);
            Require(manifest.animations.Select(clip => clip.id).Distinct(StringComparer.Ordinal).Count() == 4, "Animation IDs must be unique.");
            string referenceSource = ResolveSheet(root, manifest.reference.sheet, manifestFile);
            SheetResult idle = ImportSheet(referenceSource, OutputRoot + "Idle.png", "Reaper_Idle", 180f, manifest.reference.alignment, report);
            var actions = new Dictionary<string, SheetResult>(StringComparer.Ordinal);
            foreach (var clip in manifest.animations)
            {
                string actionName = ActionName(clip.id); Require(!actions.ContainsKey(clip.id), "Duplicate action ID: " + clip.id);
                actions.Add(clip.id, ImportSheet(ResolveSheet(root, clip.sheet, manifestFile), OutputRoot + actionName + ".png", "Reaper_" + actionName, 180f / clip.alignment.scale, clip.alignment, report));
            }
            CreatePortrait(Absolute(root, PortraitSourcePath), OutputRoot + "Portrait.png", manifest.reference.alignment, report);
            var clips = BuildController(idle.sprites, actions, manifest, report);
            ValidateResources(idle, actions, clips, report);
            AssetDatabase.SaveAssets(); AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            report.importedSheets = 5; report.importedSprites = 40; report.passed = true;
            Debug.Log("[ReaperVisualBuilder] PASS: imported five sheets, 40 sprites, controller and four action clips.");
        }
        catch (Exception exception)
        {
            report.errors.Add(exception.ToString()); Debug.LogException(exception);
        }
        finally
        {
            report.completedUtc = DateTime.UtcNow.ToString("O"); WriteReport(report);
        }
        return report.passed;
    }

    public static void RunBatch() { EditorApplication.Exit(BuildAndValidate() ? 0 : 1); }

    private static void ApplyProposalAlignment(Manifest manifest, Proposal proposal)
    {
        Require(proposal != null && proposal.clips != null, "Import proposal clips are required.");
        ApplyProposalClip(manifest.reference, proposal.clips.SingleOrDefault(clip => clip.id == "idle"));
        foreach (var clip in manifest.animations) ApplyProposalClip(clip, proposal.clips.SingleOrDefault(candidate => candidate.id == clip.id));
    }

    private static void ApplyProposalClip(Clip clip, ProposalClip proposal)
    {
        Require(proposal != null && proposal.frames != null && proposal.frames.Length == FrameCount, "Proposal frame list is incomplete: " + (clip.id ?? "reference"));
        float expectedPpu = 180f / clip.alignment.scale;
        Require(Mathf.Abs(proposal.pixelsPerUnit - expectedPpu) < 0.01f, "Proposal PPU does not match alignment scale: " + clip.id);
        clip.alignment.anchors = new int[FrameCount][];
        foreach (var frame in proposal.frames)
        {
            Require(frame.pivot != null && frame.pivot.Length == 2 && frame.index >= 0 && frame.index < FrameCount, "Invalid proposal pivot: " + clip.id);
            clip.alignment.anchors[frame.index] = new[] { Mathf.RoundToInt(frame.pivot[0] * CellWidth), Mathf.RoundToInt((1f - frame.pivot[1]) * CellHeight) };
        }
        Require(clip.alignment.anchors.All(anchor => anchor != null), "Proposal frame indices are incomplete: " + clip.id);
    }

    private static void ValidateManifestClip(Clip clip)
    {
        Require(clip != null && !string.IsNullOrEmpty(clip.id) && !string.IsNullOrEmpty(clip.sheet), "Animation entry is incomplete.");
        Require(clip.cell != null && clip.cell.Length == 2 && clip.cell[0] == CellWidth && clip.cell[1] == CellHeight, "Animation cell must be 384x512: " + clip.id);
        Require(clip.cols == 4 && clip.rows == 2 && clip.frameCount == FrameCount, "Animation grid must be 4x2 with eight frames: " + clip.id);
        Require(clip.durations != null && clip.durations.Length == FrameCount, "Animation durations must contain eight values: " + clip.id);
        Require(clip.alignment != null && clip.alignment.scale > 0 && clip.alignment.anchors != null && clip.alignment.anchors.Length == FrameCount, "Animation alignment must contain eight anchors: " + clip.id);
        for (int i = 0; i < FrameCount; i++) Require(clip.alignment.anchors[i] != null && clip.alignment.anchors[i].Length == 2, "Invalid alignment anchor: " + clip.id + "/" + i);
    }

    private static SheetResult ImportSheet(string source, string destination, string prefix, float ppu, Alignment alignment, Report report)
    {
        Require(File.Exists(source), "Missing source PNG: " + source);
        Directory.CreateDirectory(Path.GetDirectoryName(destination)); File.Copy(source, destination, true); AssetDatabase.ImportAsset(destination, ImportAssetOptions.ForceSynchronousImport);
        var importer = (TextureImporter)AssetImporter.GetAtPath(destination); ConfigureImporter(importer, ppu); var texture = ReadTexture(source);
        Require(texture.width == SheetWidth && texture.height == SheetHeight, "Expected 1536x1024 sheet: " + source); Object.DestroyImmediate(texture);
        var factories = new SpriteDataProviderFactories(); factories.Init(); var provider = factories.GetSpriteEditorDataProviderFromObject(importer); provider.InitSpriteEditorDataProvider();
        var oldRects = provider.GetSpriteRects(); var rects = new SpriteRect[FrameCount];
        for (int i = 0; i < FrameCount; i++)
        {
            int col = i % 4, rowTop = i / 4; var prior = oldRects.FirstOrDefault(rect => rect.name == prefix + "_" + (i + 1).ToString("00")); int[] anchor = alignment.anchors[Mathf.Min(i, alignment.anchors.Length - 1)];
            rects[i] = new SpriteRect { name = prefix + "_" + (i + 1).ToString("00"), rect = new Rect(col * CellWidth, SheetHeight - (rowTop + 1) * CellHeight, CellWidth, CellHeight), alignment = SpriteAlignment.Custom, pivot = new Vector2(anchor[0] / (float)CellWidth, 1f - anchor[1] / (float)CellHeight), spriteID = prior != null ? prior.spriteID : GUID.Generate() };
        }
        provider.SetSpriteRects(rects); provider.GetDataProvider<ISpriteNameFileIdDataProvider>().SetNameFileIdPairs(rects.Select(rect => new SpriteNameFileIdPair(rect.name, rect.spriteID))); provider.Apply(); importer.SaveAndReimport();
        var sprites = AssetDatabase.LoadAllAssetsAtPath(destination).OfType<Sprite>().OrderBy(sprite => sprite.name, StringComparer.Ordinal).ToArray(); Require(sprites.Length == FrameCount, "Expected eight sprites: " + destination);
        bool pivotsValid = sprites.All(sprite => Mathf.Abs(sprite.pixelsPerUnit - ppu) < 0.01f && sprite.rect.width == CellWidth && sprite.rect.height == CellHeight);
        for (int i = 0; i < FrameCount && pivotsValid; i++) { int[] anchor = alignment.anchors[Mathf.Min(i, alignment.anchors.Length - 1)]; pivotsValid = Mathf.Abs(sprites[i].pivot.x - anchor[0]) < 0.01f && Mathf.Abs(sprites[i].pivot.y - (CellHeight - anchor[1])) < 0.01f; }
        report.sheets.Add(new SheetReport { path = destination, sprites = sprites.Length, pixelsPerUnit = ppu, pivotsValid = pivotsValid }); Require(pivotsValid, "Sprite cell or pivot validation failed: " + destination);
        return new SheetResult { path = destination, sprites = sprites, ppu = ppu };
    }

    private static void ConfigureImporter(TextureImporter importer, float ppu)
    {
        importer.textureType = TextureImporterType.Sprite; importer.spriteImportMode = SpriteImportMode.Multiple; importer.spritePixelsPerUnit = ppu; importer.filterMode = FilterMode.Point; importer.mipmapEnabled = false; importer.textureCompression = TextureImporterCompression.Uncompressed; importer.alphaIsTransparency = true; importer.npotScale = TextureImporterNPOTScale.None; importer.maxTextureSize = 2048; importer.wrapMode = TextureWrapMode.Clamp;
        var settings = new TextureImporterSettings(); importer.ReadTextureSettings(settings); settings.spriteMeshType = SpriteMeshType.FullRect; settings.spriteGenerateFallbackPhysicsShape = false; importer.SetTextureSettings(settings);
    }

    private static void CreatePortrait(string source, string destination, Alignment alignment, Report report)
    {
        Require(File.Exists(source), "Missing portrait source: " + source); Directory.CreateDirectory(Path.GetDirectoryName(destination)); File.Copy(source, destination, true); AssetDatabase.ImportAsset(destination, ImportAssetOptions.ForceSynchronousImport);
        var importer = (TextureImporter)AssetImporter.GetAtPath(destination); importer.textureType = TextureImporterType.Sprite; importer.spriteImportMode = SpriteImportMode.Single; importer.spritePixelsPerUnit = 180f; importer.spritePivot = new Vector2(alignment.anchors[0][0] / (float)CellWidth, 1f - alignment.anchors[0][1] / (float)CellHeight); importer.filterMode = FilterMode.Point; importer.mipmapEnabled = false; importer.textureCompression = TextureImporterCompression.Uncompressed; importer.alphaIsTransparency = true; importer.wrapMode = TextureWrapMode.Clamp; var settings = new TextureImporterSettings(); importer.ReadTextureSettings(settings); settings.spriteMeshType = SpriteMeshType.FullRect; settings.spriteAlignment = (int)SpriteAlignment.Custom; settings.spritePivot = importer.spritePivot; importer.SetTextureSettings(settings); importer.SaveAndReimport(); var portrait = AssetDatabase.LoadAssetAtPath<Sprite>(destination); Require(portrait != null && portrait.rect.width == CellWidth && portrait.rect.height == CellHeight, "Portrait import failed."); Require(Mathf.Abs(portrait.pixelsPerUnit - 180f) < .01f && Mathf.Abs(portrait.pivot.x - alignment.anchors[0][0]) < .01f && Mathf.Abs(portrait.pivot.y - (CellHeight - alignment.anchors[0][1])) < .01f, "Portrait pivot or PPU mismatch.");
    }

    private static List<AnimationClip> BuildController(Sprite[] idle, Dictionary<string, SheetResult> actions, Manifest manifest, Report report)
    {
        Directory.CreateDirectory(AnimatorRoot); string controllerPath = AnimatorRoot + "Reaper.controller"; var controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(controllerPath);
        if (controller == null) { controller = AnimatorController.CreateAnimatorControllerAtPath(controllerPath); }
        var machine = controller.layers[0].stateMachine; foreach (var transition in machine.anyStateTransitions) machine.RemoveAnyStateTransition(transition); foreach (var state in machine.states) machine.RemoveState(state.state); foreach (var child in machine.stateMachines) machine.RemoveStateMachine(child.stateMachine); for (int index = controller.parameters.Length - 1; index >= 0; index--) controller.RemoveParameter(index);
        var built = new List<AnimationClip>(); var idleClip = CreateClip(AnimatorRoot + "Idle.anim", idle, null, manifest.reference, true); built.Add(idleClip); var idleState = machine.AddState("Idle"); idleState.motion = idleClip; machine.defaultState = idleState;
        foreach (var data in manifest.animations) { string trigger = ActionSlot(data.id); controller.AddParameter(trigger, AnimatorControllerParameterType.Trigger); var clip = CreateClip(AnimatorRoot + trigger + ".anim", idle, actions[data.id].sprites, data, false); built.Add(clip); var state = machine.AddState(trigger); state.motion = clip; var any = machine.AddAnyStateTransition(state); any.hasExitTime = false; any.duration = 0; any.canTransitionToSelf = false; any.AddCondition(AnimatorConditionMode.If, 0, trigger); var back = state.AddTransition(idleState); back.hasExitTime = true; back.exitTime = 1f; back.duration = 0; back.hasFixedDuration = true; }
        EditorUtility.SetDirty(controller); AssetDatabase.SaveAssets(); ValidateController(controller, built, report); return built;
    }

    private static AnimationClip CreateClip(string path, Sprite[] idle, Sprite[] action, Clip data, bool loop)
    {
        var clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(path); if (clip == null) { clip = new AnimationClip(); AssetDatabase.CreateAsset(clip, path); }
        clip.name = Path.GetFileNameWithoutExtension(path); clip.frameRate = 100f; foreach (var existingBinding in AnimationUtility.GetObjectReferenceCurveBindings(clip)) AnimationUtility.SetObjectReferenceCurve(clip, existingBinding, null); var binding = EditorCurveBinding.PPtrCurve(string.Empty, typeof(SpriteRenderer), "m_Sprite");
        // A sprite key holds for one sample beyond its timestamp.
        var keys = new List<ObjectReferenceKeyframe>(); if (loop) { for (int i = 0; i < FrameCount; i++) keys.Add(new ObjectReferenceKeyframe { time = i * .2f, value = idle[i] }); keys.Add(new ObjectReferenceKeyframe { time = 1.6f - 1f / clip.frameRate, value = idle[FrameCount - 1] }); }
        else { float[] times = Timing(data.id); for (int i = 0; i < FrameCount; i++) keys.Add(new ObjectReferenceKeyframe { time = times[i], value = i == 0 || i == FrameCount - 1 ? idle[0] : action[i] }); keys.Add(new ObjectReferenceKeyframe { time = Total(data.id) - 1f / clip.frameRate, value = idle[0] }); }
        AnimationUtility.SetObjectReferenceCurve(clip, binding, keys.ToArray()); var settings = AnimationUtility.GetAnimationClipSettings(clip); settings.loopTime = loop; AnimationUtility.SetAnimationClipSettings(clip, settings); EditorUtility.SetDirty(clip); return clip;
    }

    private static float[] Timing(string id) { switch (id) { case "swing": return new[] { 0f, .05f, .12f, .20f, .28f, .45f, .65f, .85f }; case "summon": return new[] { 0f, .15f, .3f, .55f, .8f, 1.05f, 1.15f, 1.25f }; case "harvest": return new[] { 0f, .1f, .25f, .4f, .53f, .7f, .8f, .9f }; case "teleport": return new[] { 0f, .06f, .12f, .2f, .3f, .38f, .48f, .58f }; default: throw new InvalidDataException("Unknown Reaper clip id: " + id); } }
    private static float Total(string id) { switch (id) { case "swing": return 1f; case "summon": return 1.35f; case "harvest": return 1f; case "teleport": return .65f; default: throw new InvalidDataException("Unknown Reaper clip id: " + id); } }

    private static void ValidateController(AnimatorController controller, List<AnimationClip> clips, Report report)
    {
        Require(controller.layers.Length > 0, "Controller has no layer."); var machine = controller.layers[0].stateMachine; Require(machine.defaultState != null && machine.defaultState.name == "Idle", "Idle is not the default state."); Require(machine.states.Length == 5, "Reaper controller must contain Idle and four attack states.");
        foreach (string trigger in new[] { "Attack1", "Attack2", "Attack3", "Attack4" }) Require(controller.parameters.Any(parameter => parameter.name == trigger && parameter.type == AnimatorControllerParameterType.Trigger), "Missing trigger: " + trigger);
        foreach (var clip in clips)
        {
            var bindings = AnimationUtility.GetObjectReferenceCurveBindings(clip).Where(binding => binding.type == typeof(SpriteRenderer) && binding.propertyName == "m_Sprite" && binding.path == string.Empty).ToArray(); Require(bindings.Length == 1, "Expected one root SpriteRenderer curve: " + clip.name);
            var keys = AnimationUtility.GetObjectReferenceCurve(clip, bindings[0]); Require(keys.Length == 9, "Expected eight frame keys and final Idle key: " + clip.name); Require(keys.All(key => key.value is Sprite), "Sprite curve contains a non-sprite value: " + clip.name);
            var settings = AnimationUtility.GetAnimationClipSettings(clip); bool isIdle = clip.name == "Idle"; float expectedDuration = isIdle ? 1.6f : Total(ActionIdForSlot(clip.name)); Require(settings.loopTime == isIdle, "Loop flag mismatch: " + clip.name); Require(Mathf.Abs(clip.length - expectedDuration) < .001f, "Timing length mismatch: " + clip.name); Require(((Sprite)keys[0].value).name == "Reaper_Idle_01" && ((Sprite)keys[8].value).name == (isIdle ? "Reaper_Idle_08" : "Reaper_Idle_01"), "First/last sprite mismatch: " + clip.name);
            if (!isIdle) { string prefix = "Reaper_" + ActionName(ActionIdForSlot(clip.name)) + "_"; for (int i = 1; i <= 6; i++) Require(((Sprite)keys[i].value).name == prefix + (i + 1).ToString("00"), "Action frame mapping mismatch: " + clip.name + "/" + i); }
            var state = machine.states.SingleOrDefault(candidate => candidate.state.motion == clip); Require(state.state != null, "Missing state for clip: " + clip.name); if (!isIdle) { string trigger = clip.name; var incoming = machine.anyStateTransitions.Where(transition => transition.destinationState == state.state).ToArray(); Require(incoming.Length == 1 && incoming[0].conditions.Length == 1 && incoming[0].conditions[0].parameter == trigger && incoming[0].duration == 0 && !incoming[0].canTransitionToSelf, "AnyState trigger mapping mismatch: " + trigger); var outgoing = state.state.transitions.Where(transition => transition.destinationState == machine.defaultState).ToArray(); Require(outgoing.Length == 1 && outgoing[0].hasExitTime && Mathf.Abs(outgoing[0].exitTime - 1f) < .001f && outgoing[0].duration == 0, "Idle return transition mismatch: " + trigger); }
            report.clips.Add(new ClipReport { id = clip.name, path = AssetDatabase.GetAssetPath(clip), duration = clip.length, loop = settings.loopTime, curveValid = true, statesValid = true, sprites = keys.Select(key => ((Sprite)key.value).name).ToArray() });
        }
        report.controllerValidated = true;
    }

    private static void ValidateResources(SheetResult idle, Dictionary<string, SheetResult> actions, List<AnimationClip> clips, Report report)
    {
        Require(Resources.LoadAll<Sprite>("RemakeV1/Enemies/Reaper/Idle").Length == FrameCount, "Idle Resources load failed."); Require(Resources.Load<Sprite>("RemakeV1/Enemies/Reaper/Portrait") != null, "Portrait Resources load failed."); foreach (var action in new[] { "Swing", "Summon", "Harvest", "Teleport" }) Require(Resources.LoadAll<Sprite>("RemakeV1/Enemies/Reaper/" + action).Length == FrameCount, "Action Resources load failed: " + action); Require(idle.sprites.Length == FrameCount && actions.Count == 4 && actions.Values.All(action => action.sprites.Length == FrameCount), "Sprite count validation failed.");
    }

    private static string ActionName(string id) { switch (id) { case "swing": return "Swing"; case "summon": return "Summon"; case "harvest": return "Harvest"; case "teleport": return "Teleport"; default: throw new InvalidDataException("Unknown Reaper action ID: " + id); } }
    private static string ActionSlot(string id) { switch (id) { case "swing": return "Attack1"; case "summon": return "Attack2"; case "teleport": return "Attack3"; case "harvest": return "Attack4"; default: throw new InvalidDataException("Unknown Reaper action ID: " + id); } }
    private static string ActionIdForSlot(string slot) { switch (slot) { case "Attack1": return "swing"; case "Attack2": return "summon"; case "Attack3": return "teleport"; case "Attack4": return "harvest"; default: throw new InvalidDataException("Unknown Reaper action slot: " + slot); } }
    private static string ProjectRoot() { return Directory.GetParent(Application.dataPath).FullName; }
    private static string Absolute(string root, string path) { return Path.GetFullPath(Path.Combine(root, path)); }
    private static string ResolveSheet(string root, string sheet, string manifestFile) { return Path.GetFullPath(Path.Combine(Path.GetDirectoryName(manifestFile), sheet.Replace('/', Path.DirectorySeparatorChar))); }
    private static Texture2D ReadTexture(string path) { var texture = new Texture2D(2, 2, TextureFormat.RGBA32, false); Require(ImageConversion.LoadImage(texture, File.ReadAllBytes(path)), "Could not decode PNG: " + path); return texture; }
    private static void WriteReport(Report report) { string root = ProjectRoot(); string configured = Environment.GetEnvironmentVariable("INSPECTOR_REAPER_BUILD_REPORT"); string path = string.IsNullOrEmpty(configured) ? Absolute(root, "art/review/2026-10-03-reaper-actions/evidence/reaper-build-report.json") : configured; Directory.CreateDirectory(Path.GetDirectoryName(path)); File.WriteAllText(path, JsonUtility.ToJson(report, true)); }
    private static void Require(bool condition, string message) { if (!condition) throw new InvalidDataException(message); }
}
