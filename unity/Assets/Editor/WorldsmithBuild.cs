#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

/// <summary>
/// Reproducible APK build for judges and CI:
///   unity build unity --target Android --execute-method WorldsmithBuild.BuildAndroid -o Builds/Worldsmith.apk
/// or, with the Editor directly:
///   Unity -batchmode -quit -projectPath unity -buildTarget Android -executeMethod WorldsmithBuild.BuildAndroid -outputPath Builds/Worldsmith.apk
/// One arm64 APK for the PICO headset. Unity 6.6 removed the x86_64 Android target, so the PICO Emulator
/// runs this same arm64 build.
/// </summary>
public static class WorldsmithBuild
{
    public static void BuildAndroid()
    {
        // The Unity CLI forwards `unity build -o <path>` as -buildOutput; -outputPath is for direct Editor runs;
        // GameCI's unity-builder (the GitHub Actions APK workflow) passes -customBuildPath.
        var output = Arg("-buildOutput") ?? Arg("-outputPath") ?? Arg("-customBuildPath") ?? Path.Combine("Builds", "Worldsmith.apk");
        var dir = Path.GetDirectoryName(Path.GetFullPath(output));
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

        var scenes = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToArray();
        if (scenes.Length == 0) throw new Exception("No scenes in Build Settings. Run WorldsmithSceneBuilder.Build first.");

        EditorUserBuildSettings.buildAppBundle = false;
        PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;

        var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
        {
            scenes = scenes,
            locationPathName = output,
            target = BuildTarget.Android,
            targetGroup = BuildTargetGroup.Android,
            options = BuildOptions.None,
        });

        var s = report.summary;
        var apk = new FileInfo(output);
        Debug.Log($"[WorldsmithBuild] {s.result}: {apk.FullName} ({(apk.Exists ? apk.Length / (1024 * 1024) : 0)} MB APK, {s.totalErrors} errors, {s.totalTime.TotalSeconds:0} s)");
        if (s.result != BuildResult.Succeeded) throw new Exception($"Android build {s.result} with {s.totalErrors} errors.");
    }

    private static string Arg(string name)
    {
        var args = Environment.GetCommandLineArgs();
        var i = Array.IndexOf(args, name);
        return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
    }
}
#endif
