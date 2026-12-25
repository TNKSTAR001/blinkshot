using System.Collections.Generic;
using System.IO;
using System.Linq;
using PrairieStatic.Game.Urp;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace PrairieStatic.Editor
{
    /// <summary>
    /// The scene the game starts in. It holds one object, because the world is built from the scenario when the game runs; everything Unity would
    /// add by itself (sky, ambient light, fog, baked light) is switched off, since the game draws its own.
    /// </summary>
    public static class DemoScene
    {
        public const string Path = "Assets/PrairieStatic/Scenes/BridgeAtDusk.unity";

        [MenuItem("Prairie Static/Assemble Demo Scene", priority = 1)]
        public static void Assemble()
        {
            if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            RenderSettings.skybox = null; RenderSettings.sun = null; RenderSettings.fog = false; RenderSettings.ambientMode = AmbientMode.Flat; RenderSettings.ambientLight = Color.black;
            RenderSettings.defaultReflectionMode = DefaultReflectionMode.Custom; RenderSettings.customReflectionTexture = null; RenderSettings.reflectionIntensity = 0f;
            new GameObject("Prairie Static").AddComponent<GameBootstrap>();
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(Path)); if (!EditorSceneManager.SaveScene(scene, Path)) throw new BuildFailedException("The scene could not be saved to " + Path + ".");
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(Path, true) }; Debug.Log("Assembled " + Path + ".");
        }

        internal static IEnumerable<string> Problems()
        {
            if (!File.Exists(Path)) yield return Path + " is missing. Use Prairie Static > Assemble Demo Scene.";
            else if (!EditorBuildSettings.scenes.Any(s => s.enabled && s.path == Path)) yield return Path + " is not in the build. Use Prairie Static > Assemble Demo Scene.";
        }
    }
}
