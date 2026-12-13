using System;
using System.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEngine;

// Called by GameCI in batch mode (no editor window): BuildScript.BuildIOS
// It sets the iOS settings, then builds the Xcode project.
public static class BuildScript
{
    public static void BuildIOS()
    {
        // ---- Settings (applied every build, so they can't be forgotten) ----
        PlayerSettings.companyName = "YamanKinanGames";
        PlayerSettings.productName = "BambBOMB";
        PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.iOS, "com.yamankinangames.bambbomb");
        PlayerSettings.SetScriptingBackend(NamedBuildTarget.iOS, ScriptingImplementation.IL2CPP);
        PlayerSettings.SetArchitecture(NamedBuildTarget.iOS, 1);          // 1 = ARM64
        PlayerSettings.iOS.targetOSVersionString = "15.0";
        PlayerSettings.iOS.targetDevice = iOSTargetDevice.iPhoneAndiPad;
        PlayerSettings.iOS.sdkVersion = iOSSdkVersion.DeviceSDK;           // real device, not simulator
        PlayerSettings.defaultInterfaceOrientation = UIOrientation.Portrait;
        // Portrait ONLY: switch every other orientation off so the iPad can never rotate the game.
        PlayerSettings.allowedAutorotateToPortrait = true;
        PlayerSettings.allowedAutorotateToPortraitUpsideDown = false;
        PlayerSettings.allowedAutorotateToLandscapeLeft = false;
        PlayerSettings.allowedAutorotateToLandscapeRight = false;
        PlayerSettings.statusBarHidden = true;
        PlayerSettings.iOS.requiresFullScreen = true;   // on iPad this keeps the game portrait-only (no rotating, no split view)

        // ---- Where to put the Xcode project ----
        // GameCI passes -customBuildPath; fall back to build/iOS if it is missing.
        string outputPath = GetArg("-customBuildPath") ?? "build/iOS";

        // ---- Scenes: everything ticked in Build Profiles / Build Settings ----
        string[] scenes = EditorBuildSettings.scenes
            .Where(s => s.enabled)
            .Select(s => s.path)
            .ToArray();

        if (scenes.Length == 0)
        {
            Debug.LogError("No scenes in the Scene List. Add your scene in Build Profiles.");
            EditorApplication.Exit(1);
            return;
        }

        var options = new BuildPlayerOptions
        {
            scenes = scenes,
            locationPathName = outputPath,
            target = BuildTarget.iOS,
            options = BuildOptions.None
        };

        var report = BuildPipeline.BuildPlayer(options);
        if (report.summary.result != UnityEditor.Build.Reporting.BuildResult.Succeeded)
        {
            Debug.LogError("iOS build failed: " + report.summary.result);
            EditorApplication.Exit(1);
        }
    }

    // Reads a "-name value" pair from the command line.
    private static string GetArg(string name)
    {
        string[] args = Environment.GetCommandLineArgs();
        for (int i = 0; i < args.Length - 1; i++)
            if (args[i] == name) return args[i + 1];
        return null;
    }
}
