using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace PrairieStatic.Editor
{
    /// <summary>
    /// Makes a fresh copy of the project ready to play and to build: creates the text assets, puts settings back that differ from what the game
    /// needs, and says what is still wrong. Safe to run at any time. From a command line: -executeMethod PrairieStatic.Editor.ProjectSetup.Run
    /// </summary>
    public static class ProjectSetup
    {
        const string AlreadyTried = "PrairieStatic.FirstOpen";

        /// <summary>Opening the project for the first time finishes it, so that Play works without reading a manual. Tried once per editor session.</summary>
        [InitializeOnLoadMethod]
        static void OnOpen()
        {
            if (Application.isBatchMode || SessionState.GetBool(AlreadyTried, false)) return;
            SessionState.SetBool(AlreadyTried, true); EditorApplication.delayCall += FirstOpen;
        }

        static void FirstOpen()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;
            if (TextAssets.Problems().Count > 0) Run();
            UnityEngine.SceneManagement.Scene open = EditorSceneManager.GetActiveScene();
            if (string.IsNullOrEmpty(open.path) && !open.isDirty && EditorSceneManager.sceneCount == 1 && System.IO.File.Exists(DemoScene.Path)) EditorSceneManager.OpenScene(DemoScene.Path);
        }

        [MenuItem("Prairie Static/Set Up Project", priority = 0)]
        public static void Run()
        {
            TextAssets.Apply(); int changed = 0;
            foreach (Requirement r in Requirements()) if (!r.Met) { r.Apply(); changed++; }
            AssetDatabase.SaveAssets();
            List<string> problems = Problems(); if (problems.Count > 0) throw new BuildFailedException("The project is not ready:\n" + string.Join("\n", problems));
            Debug.Log("Prairie Static is set up. " + (changed == 0 ? "Every setting was already right." : changed + " settings were put right."));
        }

        /// <summary>Everything that keeps the game from building or looking as intended, one sentence each. Empty when the project is ready.</summary>
        public static List<string> Problems() => PictureRequirements.MissingFiles().Concat(TextAssets.Problems()).Concat(DemoScene.Problems()).Concat(Requirements().Where(r => !r.Met).Select(r => r.Problem)).ToList();

        static IEnumerable<Requirement> Requirements() => PlayerRequirements.All().Concat(PictureRequirements.All());
    }
}
