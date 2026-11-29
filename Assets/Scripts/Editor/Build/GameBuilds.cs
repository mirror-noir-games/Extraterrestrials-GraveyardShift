using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace GraveyardShift.Editor
{
    /// <summary>
    /// Player builds for the jam targets, from the menu or the command line:
    /// <c>unity build . --target WebGL --execute-method GraveyardShift.Editor.GameBuilds.WebGL -o Builds/WebGL</c>.
    /// Output goes to -buildOutput if given, otherwise to Builds/&lt;platform&gt;.
    /// </summary>
    public static class GameBuilds
    {
        const string Menu = "Tools/Graveyard Shift/Build/";

        [MenuItem(Menu + "WebGL")]
        public static void WebGL()
        {
            // Gzip with decompression fallback runs on any web host (itch.io, a local server) without special headers.
            PlayerSettings.WebGL.compressionFormat = WebGLCompressionFormat.Gzip;
            PlayerSettings.WebGL.decompressionFallback = true;
            // Our copy of Unity's Default page (Assets/WebGLTemplates/GraveyardShift), with a reload screen for when the
            // browser loses the graphics (a GPU driver crash) instead of a blank canvas.
            PlayerSettings.WebGL.template = "PROJECT:GraveyardShift";
            Build(BuildTarget.WebGL, "Builds/WebGL", null);
        }

        [MenuItem(Menu + "Windows")]
        public static void Windows() => Build(BuildTarget.StandaloneWindows64, "Builds/Windows", "GraveyardShift.exe");

        [MenuItem(Menu + "Linux")]
        public static void Linux() => Build(BuildTarget.StandaloneLinux64, "Builds/Linux", "GraveyardShift.x86_64");

        /// <summary>
        /// The headless campaign simulation: Dev_Sandbox only, in Builds/Sim (not shipped). Run it with
        /// <c>Builds/Sim/GraveyardShiftSim.x86_64 -batchmode -nographics -simcampaign -simdiff 0,1,2 -simreps 3 -simout campaign.csv</c>
        /// (see CampaignSim and SimOptions).
        /// </summary>
        [MenuItem(Menu + "Linux Balance Sim")]
        public static void LinuxSim()
        {
            var options = new BuildPlayerOptions
            {
                scenes = new[] { "Assets/Scenes/Dev/Dev_Sandbox.unity" },
                target = BuildTarget.StandaloneLinux64,
                locationPathName = "Builds/Sim/GraveyardShiftSim.x86_64",
            };
            var summary = BuildFromEmptyScene(options);
            Debug.Log($"Build balance sim: {summary.result}, {summary.totalErrors} errors -> {summary.outputPath}");
        }

        /// <summary>
        /// Empties a release folder before its build, so files left from an older build (a renamed executable, an old
        /// data folder) don't end up in the itch.io zip. Only folders inside Builds/.
        /// </summary>
        static void ClearOutput(string folder)
        {
            string full = Path.GetFullPath(folder);
            string builds = Path.GetFullPath("Builds") + Path.DirectorySeparatorChar;
            if (full.StartsWith(builds) && Directory.Exists(full))
            {
                Directory.Delete(full, true);
            }
        }

        static void Build(BuildTarget target, string defaultFolder, string executable)
        {
            SetIcon();
            string folder = CommandLineValue("-buildOutput") ?? defaultFolder;
            ClearOutput(folder);
            var options = new BuildPlayerOptions
            {
                scenes = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToArray(),
                target = target,
                locationPathName = executable == null ? folder : Path.Combine(folder, executable),
            };
            var summary = BuildFromEmptyScene(options);
            if (summary.result == BuildResult.Succeeded && executable != null)
            {
                WriteDesktopFiles(target, folder);
            }
            Debug.Log($"Build {target}: {summary.result}, {summary.totalErrors} errors, {summary.totalSize / (1024f * 1024f):0.0} MB, {summary.totalTime:mm\\:ss} -> {summary.outputPath}");
            if (Application.isBatchMode && summary.result != BuildResult.Succeeded)
            {
                EditorApplication.Exit(1);
            }
        }

        /// <summary>
        /// Builds from an empty editor scene: with a scene open that has its own Global Light 2D, URP logs "More than
        /// one global light" while the build loads its scenes.
        /// </summary>
        static BuildSummary BuildFromEmptyScene(BuildPlayerOptions options)
        {
            // Unsaved changes keep the open scenes as they are (nothing is closed or lost); the open scenes come back
            // afterwards.
            var open = Enumerable.Range(0, EditorSceneManager.sceneCount).Select(EditorSceneManager.GetSceneAt).ToArray();
            // Paths, not the Scene handles: those go invalid once the empty scene replaces them.
            string[] reopen = open.Select(scene => scene.path).ToArray();
            bool switched = !Application.isBatchMode && open.All(scene => !scene.isDirty && !string.IsNullOrEmpty(scene.path));
            if (switched)
            {
                EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            }
            var summary = BuildPipeline.BuildPlayer(options).summary;
            if (switched)
            {
                for (int i = 0; i < reopen.Length; i++)
                {
                    EditorSceneManager.OpenScene(reopen[i], i == 0 ? OpenSceneMode.Single : OpenSceneMode.Additive);
                }
            }
            return summary;
        }

        const string IconPath = "Assets/Art/UI/icon.png";

        /// <summary>The app icon (Tools/Art/make_branding.py) as the Player settings' default icon.</summary>
        static void SetIcon()
        {
            var icon = AssetDatabase.LoadAssetAtPath<Texture2D>(IconPath);
            if (icon == null)
            {
                return;
            }
            var icons = PlayerSettings.GetIcons(UnityEditor.Build.NamedBuildTarget.Unknown, IconKind.Any);
            if (icons.Length == 0 || icons[0] != icon)
            {
                PlayerSettings.SetIcons(UnityEditor.Build.NamedBuildTarget.Unknown, new[] { icon }, IconKind.Any);
            }
        }

        /// <summary>
        /// Next to a desktop build's executable: README.txt (from Tools/Itch, with the product, version and company
        /// filled in) and the font licences.
        /// </summary>
        static void WriteDesktopFiles(BuildTarget target, string folder)
        {
            string readme = File.ReadAllText("Tools/Itch/README.txt")
                .Replace("{product}", PlayerSettings.productName)
                .Replace("{version}", PlayerSettings.bundleVersion)
                .Replace("{company}", PlayerSettings.companyName);
            bool windows = target == BuildTarget.StandaloneWindows64;
            File.WriteAllText(Path.Combine(folder, "README.txt"), windows ? readme.Replace("\n", "\r\n") : readme);
            Directory.CreateDirectory(Path.Combine(folder, "licenses"));
            File.Copy("Assets/Resources/Fonts/PressStart2P-OFL.txt", Path.Combine(folder, "licenses", "PressStart2P-OFL.txt"), true);
            File.Copy("Assets/Resources/Fonts/Jost-OFL.txt", Path.Combine(folder, "licenses", "Jost-OFL.txt"), true);
        }

        static string CommandLineValue(string name)
        {
            string[] args = Environment.GetCommandLineArgs();
            int index = Array.IndexOf(args, name);
            return index >= 0 && index + 1 < args.Length ? args[index + 1] : null;
        }
    }
}
