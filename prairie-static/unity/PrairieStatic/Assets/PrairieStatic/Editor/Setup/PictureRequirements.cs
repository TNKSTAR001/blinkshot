using System;
using System.Collections.Generic;
using System.Linq;
using PrairieStatic.Game;
using PrairieStatic.Game.Urp;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using QualityLevel = PrairieStatic.Game.QualityLevel;

namespace PrairieStatic.Editor
{
    /// <summary>
    /// Ties the game's quality levels to Unity's: one Unity quality level and one pipeline asset per QualityLevel, same order, same names, with the
    /// numbers from Quality.For. The assets are part of the project; what can be derived is put right here, what cannot is reported.
    /// </summary>
    static class PictureRequirements
    {
        const string Folder = "Assets/PrairieStatic/Settings/", ShaderFolder = "Assets/PrairieStatic/Shaders";
        public static string PipelinePath(QualityLevel level) => Folder + "PrairieStatic_" + level + ".asset";
        static readonly QualityLevel[] Levels = (QualityLevel[])Enum.GetValues(typeof(QualityLevel));

        public static UniversalRenderPipelineAsset Pipeline(QualityLevel level) => AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(PipelinePath(level));

        /// <summary>Files that have to come back from version control before anything else can be checked.</summary>
        public static IEnumerable<string> MissingFiles() => Levels.Where(l => Pipeline(l) == null).Select(l => PipelinePath(l) + " is missing or has lost its script. Restore it from version control.");

        public static List<Requirement> All()
        {
            var a = new List<Requirement>();
            foreach (QualityLevel level in Levels)
            {
                UniversalRenderPipelineAsset p = Pipeline(level); if (p == null) continue;
                Quality q = Quality.For(level); string name = p.name + ": ";
                void Need<T>(string what, T wanted, Func<T> get, Action<T> set) => a.Add(Requirement.Of(name + what, wanted, get, v => { set(v); EditorUtility.SetDirty(p); }));
                Need("Render Scale", q.RenderScale, () => p.renderScale, v => p.renderScale = v);
                Need("Main light shadow resolution", q.ShadowSize, () => p.mainLightShadowmapResolution, v => p.mainLightShadowmapResolution = v);
                Need("Shadow cascade count", q.ShadowCascades, () => p.shadowCascadeCount, v => p.shadowCascadeCount = v);
                Need("Shadow distance", q.ShadowDistance, () => p.shadowDistance, v => p.shadowDistance = v);
                Need("HDR", true, () => p.supportsHDR, v => p.supportsHDR = v);
                Need("Anti Aliasing (MSAA)", 1, () => p.msaaSampleCount, v => p.msaaSampleCount = v); // the finish pass smooths edges
                Need("Depth Texture", true, () => p.supportsCameraDepthTexture, v => p.supportsCameraDepthTexture = v);
                Need("Opaque Texture", false, () => p.supportsCameraOpaqueTexture, v => p.supportsCameraOpaqueTexture = v);
                Need("SRP Batcher", true, () => p.useSRPBatcher, v => p.useSRPBatcher = v);
                foreach (ScriptableRendererData renderer in p.rendererDataList.ToArray().Where(r => r != null).Distinct())
                    a.Add(Requirement.Of(renderer.name + ": game render passes", 1, () => renderer.rendererFeatures.Count(f => f is PsRendererFeature && f.isActive), _ => AddFeature(renderer)));
                a.Add(Requirement.Of("Quality level " + (int)level, level + " with " + p.name, () => UnityLevel((int)level), _ => SetUnityLevel((int)level, p, q)));
            }
            a.Add(Requirement.Of("Default Render Pipeline", PipelinePath(QualityLevel.High), () => AssetDatabase.GetAssetPath(GraphicsSettings.defaultRenderPipeline), v => GraphicsSettings.defaultRenderPipeline = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(v)));
            a.Add(Requirement.Of("Always Included Shaders: missing shaders of the game", "", () => string.Join(", ", ShadersLeftOut().Select(s => s.name)), _ => IncludeShaders()));
            return a;
        }

        static void AddFeature(ScriptableRendererData renderer)
        {
            PsRendererFeature found = renderer.rendererFeatures.OfType<PsRendererFeature>().FirstOrDefault();
            if (found != null) { found.SetActive(true); EditorUtility.SetDirty(found); return; }
            var feature = ScriptableObject.CreateInstance<PsRendererFeature>(); feature.name = "Prairie Static Frame"; AssetDatabase.AddObjectToAsset(feature, renderer);
            AssetDatabase.TryGetGUIDAndLocalFileIdentifier(feature, out _, out long id);
            var data = new SerializedObject(renderer); SerializedProperty list = data.FindProperty("m_RendererFeatures"), map = data.FindProperty("m_RendererFeatureMap");
            list.arraySize++; list.GetArrayElementAtIndex(list.arraySize - 1).objectReferenceValue = feature; map.arraySize++; map.GetArrayElementAtIndex(map.arraySize - 1).longValue = id;
            data.ApplyModifiedProperties(); renderer.SetDirty();
        }

        static SerializedProperty UnityLevels() => new SerializedObject(QualitySettings.GetQualitySettings()).FindProperty("m_QualitySettings");

        static string UnityLevel(int index)
        {
            SerializedProperty levels = UnityLevels(); if (index >= levels.arraySize) return "nothing";
            SerializedProperty level = levels.GetArrayElementAtIndex(index); UnityEngine.Object pipeline = level.FindPropertyRelative("customRenderPipeline").objectReferenceValue;
            return level.FindPropertyRelative("name").stringValue + " with " + (pipeline != null ? pipeline.name : "no pipeline asset");
        }

        static void SetUnityLevel(int index, UniversalRenderPipelineAsset pipeline, Quality quality)
        {
            SerializedProperty levels = UnityLevels(); while (levels.arraySize <= index) levels.InsertArrayElementAtIndex(levels.arraySize);
            SerializedProperty level = levels.GetArrayElementAtIndex(index); level.FindPropertyRelative("name").stringValue = quality.Level.ToString(); level.FindPropertyRelative("customRenderPipeline").objectReferenceValue = pipeline;
            level.FindPropertyRelative("globalTextureMipmapLimit").intValue = quality.TextureLimit; level.serializedObject.ApplyModifiedProperties();
        }

        /// <summary>The game finds its shaders by name while it runs, which a build cannot see, so every one of them has to be on Unity's list.</summary>
        static List<Shader> ShadersLeftOut()
        {
            SerializedProperty list = IncludedShaders(); var included = new HashSet<UnityEngine.Object>(Enumerable.Range(0, list.arraySize).Select(i => list.GetArrayElementAtIndex(i).objectReferenceValue));
            return AssetDatabase.FindAssets("t:Shader", new[] { ShaderFolder }).Select(g => AssetDatabase.LoadAssetAtPath<Shader>(AssetDatabase.GUIDToAssetPath(g))).Where(s => s != null && !included.Contains(s)).ToList();
        }

        static SerializedProperty IncludedShaders() => new SerializedObject(GraphicsSettings.GetGraphicsSettings()).FindProperty("m_AlwaysIncludedShaders");

        static void IncludeShaders()
        {
            List<Shader> missing = ShadersLeftOut(); SerializedProperty list = IncludedShaders();
            foreach (Shader shader in missing) { list.arraySize++; list.GetArrayElementAtIndex(list.arraySize - 1).objectReferenceValue = shader; }
            list.serializedObject.ApplyModifiedProperties();
        }
    }
}
