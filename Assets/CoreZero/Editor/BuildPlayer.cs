using UnityEditor;
using UnityEditor.Build.Reporting;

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
            var report = BuildPipeline.BuildPlayer(new[] { ArenaBuilder.ScenePath }, path, target, BuildOptions.None);
            if (report.summary.result != BuildResult.Succeeded)
                throw new System.Exception($"{target} build failed with {report.summary.totalErrors} errors");
        }
    }
}
