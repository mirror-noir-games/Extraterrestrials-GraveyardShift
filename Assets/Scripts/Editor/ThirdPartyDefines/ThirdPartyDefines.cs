using System.IO;
using UnityEditor;
using UnityEditor.Compilation;

namespace GraveyardShift.Editor
{
    /// <summary>
    /// Defines a symbol for each optional third-party asset that is imported (SEMAPYRUS_WEATHER, ASTAR_PATHFINDING),
    /// so code using it can be wrapped in #if and a fresh clone without the asset still compiles (see
    /// docs/third-party-assets.md). The defines live in Assets/csc.rsp, which is generated here and not in git. This
    /// assembly has no references, so it compiles and runs even when the game's scripts don't.
    /// </summary>
    [InitializeOnLoad]
    static class ThirdPartyDefines
    {
        static readonly (string define, string folder)[] Assets =
        {
            ("SEMAPYRUS_WEATHER", "Assets/SemaPyrus/SemaPyrus-TopDown-WeatherSystem"),
            ("ASTAR_PATHFINDING", "Assets/AstarPathfindingProject"),
        };
        const string RspPath = "Assets/csc.rsp";

        static ThirdPartyDefines()
        {
            string wanted = "";
            foreach (var (define, folder) in Assets)
            {
                if (Directory.Exists(folder))
                {
                    wanted += $"-define:{define}\n";
                }
            }
            if (wanted.Length == 0)
            {
                wanted = null;
            }
            string current = File.Exists(RspPath) ? File.ReadAllText(RspPath) : null;
            if (wanted == current)
            {
                return;
            }

            if (wanted == null)
            {
                File.Delete(RspPath);
                File.Delete(RspPath + ".meta");
            }
            else
            {
                File.WriteAllText(RspPath, wanted);
            }
            AssetDatabase.Refresh();
            CompilationPipeline.RequestScriptCompilation();
        }
    }
}
