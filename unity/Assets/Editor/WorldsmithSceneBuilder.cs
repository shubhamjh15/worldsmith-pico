#if UNITY_EDITOR
using System;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using Worldsmith.App;

/// <summary>
/// One-shot setup step from docs/SETUP.md (Step 2.2): builds Assets/Scenes/Worldsmith.unity from the
/// PICOXR template rig. Run once with:
///   Unity -batchmode -quit -projectPath unity -executeMethod WorldsmithSceneBuilder.Build
/// Follows the PICO SDK "Video Seethrough" building block: transparent camera clear, videoSeeThrough on,
/// HDR off, PXR_CameraEffectBlock on the XR Origin. Hand tracking with controllers allowed too
/// ("Controllers and Hands"): hands lead, and ControllerHandSource reads the controllers through Unity XR
/// input when the player picks them up, so there are no controller prefabs in the rig.
/// </summary>
public static class WorldsmithSceneBuilder
{
    const string TemplateScene = "Assets/Scenes/SampleScene.unity";
    const string ScenePath = "Assets/Scenes/Worldsmith.unity";

    /// <summary>
    /// TextMeshPro's settings, default font and SDF shaders live in Assets/TextMesh Pro (committed,
    /// unpacked from the ugui package's TMP Essential Resources with their original GUIDs). Without
    /// them every TextMeshPro text throws on device, so refuse to build a scene without them.
    /// </summary>
    public static void RequireTextEssentials()
    {
        if (!AssetDatabase.IsValidFolder("Assets/TextMesh Pro"))
            throw new Exception("Assets/TextMesh Pro is missing. Window > TextMeshPro > Import TMP Essential Resources, then run again.");
    }

    public static void Build()
    {
        RequireTextEssentials();
        var scene = EditorSceneManager.OpenScene(TemplateScene, OpenSceneMode.Single);

        var roots = scene.GetRootGameObjects();
        var origin = roots.FirstOrDefault(g => g.name.StartsWith("XR Origin"))
                     ?? throw new Exception("XR Origin not found in " + TemplateScene);
        var light = roots.Select(g => g.GetComponent<Light>()).FirstOrDefault(l => l != null && l.type == LightType.Directional)
                    ?? throw new Exception("Directional Light not found in " + TemplateScene);

        // Passthrough, per the PICO SDK Video Seethrough building block.
        var cam = origin.GetComponentInChildren<Camera>(true) ?? throw new Exception("XR camera not found");
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = new Color(0f, 0f, 0f, 0f);
        cam.allowHDR = false;
        // Eye tracking for gaze (GazeInput falls back to head direction on headsets without it): the project
        // setting enables it in the loader and manifest, PXR_Manager's own flag gates PICO's eye data.
        var manager = FindType("ByteDance.PICO.XR.PXR_Manager");
        var managerOnOrigin = manager != null ? origin.GetComponent(manager) : null;
        if (managerOnOrigin != null) manager.GetField("eyeTracking")?.SetValue(managerOnOrigin, true);
        else Debug.LogWarning("[WorldsmithSceneBuilder] PXR_Manager not found on the XR Origin; eye tracking stays off there.");
        var effectBlock = FindType("ByteDance.PICO.XR.PXR_CameraEffectBlock");
        if (effectBlock != null && origin.GetComponent(effectBlock) == null) origin.AddComponent(effectBlock);
        if (effectBlock == null) Debug.LogWarning("[WorldsmithSceneBuilder] PXR_CameraEffectBlock not found; passthrough relies on project setting only.");

        // The Worldsmith anchor: ~0.75 m in front of the player, table height ~0.8 m.
        var ws = new GameObject("Worldsmith");
        ws.transform.SetPositionAndRotation(origin.transform.position + new Vector3(0f, 0.8f, 0.75f), Quaternion.identity);
        var boot = ws.AddComponent<WorldsmithBootstrap>();
        boot.xrOrigin = origin.transform;
        boot.sun = light;

        EditorSceneManager.MarkSceneDirty(scene);
        if (!EditorSceneManager.SaveScene(scene, ScenePath)) throw new Exception("Could not save " + ScenePath);

        EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };

        DisableHdrOnPipelines();
        EnablePicoHandsAndPassthrough();

        AssetDatabase.SaveAssets();
        Debug.Log("[WorldsmithSceneBuilder] Built " + ScenePath + " (only scene in Build Settings).");
    }

    static void DisableHdrOnPipelines()
    {
        foreach (var guid in AssetDatabase.FindAssets("t:RenderPipelineAsset"))
        {
            var asset = AssetDatabase.LoadAssetAtPath<RenderPipelineAsset>(AssetDatabase.GUIDToAssetPath(guid));
            var prop = asset == null ? null : asset.GetType().GetProperty("supportsHDR");
            if (prop != null && prop.CanWrite) { prop.SetValue(asset, false); EditorUtility.SetDirty(asset); }
        }
    }

    static void EnablePicoHandsAndPassthrough()
    {
        var settingType = FindType("ByteDance.PICO.XR.PXR_ProjectSetting");
        var get = settingType?.GetMethod("GetProjectConfig");
        var cfg = get?.Invoke(null, null) as ScriptableObject;
        if (cfg == null) { Debug.LogWarning("[WorldsmithSceneBuilder] PXR_ProjectSetting not found."); return; }
        settingType.GetField("videoSeeThrough").SetValue(cfg, true);
        settingType.GetField("handTracking").SetValue(cfg, true);
        settingType.GetField("sceneCapture")?.SetValue(cfg, true); // read the captured room so the village can grow into it
        settingType.GetField("eyeTracking")?.SetValue(cfg, true); // gaze from the eyes where the headset has eye tracking
        // "HandsOnly" would drop the controller flag from the manifest and let PICO OS set the controllers
        // aside; the controllers are the documented fallback when hand tracking struggles, so keep both.
        var support = settingType.GetField("handTrackingSupportType");
        support.SetValue(cfg, Enum.Parse(support.FieldType, "ControllersAndHands"));
        EditorUtility.SetDirty(cfg);
        settingType.GetMethod("SaveAssets")?.Invoke(null, null);
    }

    static Type FindType(string fullName) =>
        AppDomain.CurrentDomain.GetAssemblies().Select(a => a.GetType(fullName)).FirstOrDefault(t => t != null);
}
#endif
