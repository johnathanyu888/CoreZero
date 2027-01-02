using System.Collections.Generic;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.Rendering;
using UnityEngine;
using UnityEngine.Rendering;

namespace CoreZero.EditorTools
{
    public static class BuildPlayer
    {
        [MenuItem("CoreZero/Build Quest APK")]
        public static void Quest() => Build(BuildTarget.Android, "Builds/Quest/CoreZero.apk");

        [MenuItem("CoreZero/Build PCVR (Windows)")]
        public static void Windows() => Build(BuildTarget.StandaloneWindows64, "Builds/Windows/CoreZero.exe");

        static void Build(BuildTarget target, string path)
        {
            // URP strips shaders for the active platform, not the one being built, so the two must match.
            if (EditorUserBuildSettings.activeBuildTarget != target && !EditorUserBuildSettings.SwitchActiveBuildTarget(BuildPipeline.GetBuildTargetGroup(target), target))
                throw new System.Exception($"could not switch to {target}");
            var report = BuildPipeline.BuildPlayer(new[] { ArenaBuilder.ScenePath }, path, target, BuildOptions.None);
            if (report.summary.result != BuildResult.Succeeded)
                throw new System.Exception($"{target} build failed with {report.summary.totalErrors} errors");
            // The licences of the downloaded models ask for their notice to travel with the game.
            System.IO.File.Copy("Assets/external/CREDITS.md", System.IO.Path.Combine(System.IO.Path.GetDirectoryName(path), "CREDITS.md"), true);
        }
    }

    /// <summary>Unity calls a build a success even when stripping leaves a shader with nothing to draw. Ours then fails.</summary>
    class HullSurvives : IPreprocessShaders
    {
        public int callbackOrder => int.MaxValue; // after URP has stripped

        public void OnProcessShader(Shader shader, ShaderSnippetData snippet, IList<ShaderCompilerData> variants)
        {
            if (shader.name == "CoreZero/Hull" && snippet.passType == PassType.ScriptableRenderPipeline && variants.Count == 0)
                throw new BuildFailedException("every variant of the Hull shader's main pass was stripped: models would not draw");
        }
    }
}
