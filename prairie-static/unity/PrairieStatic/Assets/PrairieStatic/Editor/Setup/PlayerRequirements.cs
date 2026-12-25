using System.Collections.Generic;
using UnityEditor;
using UnityEditor.Build;
using UnityEngine;
using UnityEngine.Rendering;

namespace PrairieStatic.Editor
{
    /// <summary>
    /// The player settings a build of this game depends on. ProjectSettings.asset already has these values; this puts them back after an accident
    /// and stops a build that would ship something else. Version numbers are left alone, because they are the owner's to raise.
    /// </summary>
    static class PlayerRequirements
    {
        const string ApplicationId = "com.prairiestatic.game";
        /// <summary>A Galaxy S25 is 19.5:9. Some phones are longer, and a lower limit would put black bars on them.</summary>
        const float WidestScreen = 2.4f;
        /// <summary>Active Input Handling, which has no public API: 0 is the old Input Manager, 1 the Input System, 2 both.</summary>
        const int InputSystemOnly = 1;

        public static List<Requirement> All()
        {
            NamedBuildTarget android = NamedBuildTarget.Android; var a = new List<Requirement>();
            a.Add(Requirement.Of("Company Name", "Prairie Static", () => PlayerSettings.companyName, v => PlayerSettings.companyName = v));
            a.Add(Requirement.Of("Product Name", "Prairie Static", () => PlayerSettings.productName, v => PlayerSettings.productName = v));
            a.Add(Requirement.Of("Package Name", ApplicationId, () => PlayerSettings.GetApplicationIdentifier(android), v => PlayerSettings.SetApplicationIdentifier(android, v)));

            a.Add(Requirement.Of("Color Space", ColorSpace.Linear, () => PlayerSettings.colorSpace, v => PlayerSettings.colorSpace = v));
            a.Add(Requirement.Of("Auto Graphics API", false, () => PlayerSettings.GetUseDefaultGraphicsAPIs(BuildTarget.Android), v => PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.Android, v)));
            a.Add(Requirement.Of("Graphics APIs", new[] { GraphicsDeviceType.Vulkan, GraphicsDeviceType.OpenGLES3 }, () => PlayerSettings.GetGraphicsAPIs(BuildTarget.Android), v => PlayerSettings.SetGraphicsAPIs(BuildTarget.Android, v)));
            a.Add(Requirement.Of("Multithreaded Rendering", true, () => PlayerSettings.GetMobileMTRendering(android), v => PlayerSettings.SetMobileMTRendering(android, v)));
            a.Add(Requirement.Of("Frame Timing Stats", true, () => PlayerSettings.enableFrameTimingStats, v => PlayerSettings.enableFrameTimingStats = v)); // dynamic resolution steers by it
            a.Add(Requirement.Of("Optimized Frame Pacing", true, () => PlayerSettings.Android.optimizedFramePacing, v => PlayerSettings.Android.optimizedFramePacing = v));
            a.Add(Requirement.Of("Texture compression formats", new[] { TextureCompressionFormat.ASTC }, () => PlayerSettings.Android.textureCompressionFormats, v => PlayerSettings.Android.textureCompressionFormats = v));

            a.Add(Requirement.Of("Default Orientation", UIOrientation.AutoRotation, () => PlayerSettings.defaultInterfaceOrientation, v => PlayerSettings.defaultInterfaceOrientation = v));
            a.Add(Requirement.Of("Landscape Left", true, () => PlayerSettings.allowedAutorotateToLandscapeLeft, v => PlayerSettings.allowedAutorotateToLandscapeLeft = v));
            a.Add(Requirement.Of("Landscape Right", true, () => PlayerSettings.allowedAutorotateToLandscapeRight, v => PlayerSettings.allowedAutorotateToLandscapeRight = v));
            a.Add(Requirement.Of("Portrait", false, () => PlayerSettings.allowedAutorotateToPortrait, v => PlayerSettings.allowedAutorotateToPortrait = v));
            a.Add(Requirement.Of("Portrait Upside Down", false, () => PlayerSettings.allowedAutorotateToPortraitUpsideDown, v => PlayerSettings.allowedAutorotateToPortraitUpsideDown = v));
            a.Add(Requirement.Of("Resizeable Activity", false, () => PlayerSettings.Android.resizeableActivity, v => PlayerSettings.Android.resizeableActivity = v));
            a.Add(Requirement.Of("Render outside safe area", true, () => PlayerSettings.Android.renderOutsideSafeArea, v => PlayerSettings.Android.renderOutsideSafeArea = v)); // the interface keeps clear of the camera by itself
            a.Add(Requirement.Of("Max Aspect Ratio", WidestScreen, () => PlayerSettings.Android.maxAspectRatio, v => PlayerSettings.Android.maxAspectRatio = v));

            a.Add(Requirement.Of("Minimum API Level", AndroidSdkVersions.AndroidApiLevel29, () => PlayerSettings.Android.minSdkVersion, v => PlayerSettings.Android.minSdkVersion = v));
            a.Add(Requirement.Of("Target API Level", AndroidSdkVersions.AndroidApiLevel36, () => PlayerSettings.Android.targetSdkVersion, v => PlayerSettings.Android.targetSdkVersion = v));
            a.Add(Requirement.Of("Target Architectures", AndroidArchitecture.ARM64, () => PlayerSettings.Android.targetArchitectures, v => PlayerSettings.Android.targetArchitectures = v));
            a.Add(Requirement.Of("Application Entry Point", AndroidApplicationEntry.Activity, () => PlayerSettings.Android.applicationEntry, v => PlayerSettings.Android.applicationEntry = v));
            a.Add(Requirement.Of("Predictive Back Support", true, () => PlayerSettings.Android.predictiveBackSupport, v => PlayerSettings.Android.predictiveBackSupport = v)); // without it Android 16 never tells the game about Back
            a.Add(Requirement.Of("Force Internet Permission", false, () => PlayerSettings.Android.forceInternetPermission, v => PlayerSettings.Android.forceInternetPermission = v));
            a.Add(Requirement.Of("Write Permission outside the app", false, () => PlayerSettings.Android.forceSDCardPermission, v => PlayerSettings.Android.forceSDCardPermission = v));
            a.Add(Requirement.Of("Preferred Data Location", AndroidPreferredDataLocation.ForceInternal, () => PlayerSettings.Android.preferredDataLocation, v => PlayerSettings.Android.preferredDataLocation = v));
            a.Add(Requirement.Of("Custom Keystore", false, () => PlayerSettings.Android.useCustomKeystore, v => PlayerSettings.Android.useCustomKeystore = v)); // release builds take the key from the environment

            a.Add(Requirement.Of("Scripting Backend", ScriptingImplementation.IL2CPP, () => PlayerSettings.GetScriptingBackend(android), v => PlayerSettings.SetScriptingBackend(android, v)));
            a.Add(Requirement.Of("Managed Stripping Level", ManagedStrippingLevel.Medium, () => PlayerSettings.GetManagedStrippingLevel(android), v => PlayerSettings.SetManagedStrippingLevel(android, v)));
            a.Add(Requirement.Of("Strip Engine Code", true, () => PlayerSettings.stripEngineCode, v => PlayerSettings.stripEngineCode = v));
            a.Add(Requirement.Of("Incremental GC", true, () => PlayerSettings.gcIncremental, v => PlayerSettings.gcIncremental = v));
            a.Add(Requirement.Of("Allow downloads over HTTP", InsecureHttpOption.NotAllowed, () => PlayerSettings.insecureHttpOption, v => PlayerSettings.insecureHttpOption = v));
            a.Add(Requirement.Of("Active Input Handling", InputSystemOnly, () => InputHandling().intValue, v => { SerializedProperty p = InputHandling(); p.intValue = v; p.serializedObject.ApplyModifiedProperties(); }));
            return a;
        }

        static SerializedProperty InputHandling() => new SerializedObject(AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/ProjectSettings.asset")[0]).FindProperty("activeInputHandler");
    }
}
