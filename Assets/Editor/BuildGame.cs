// Editor-only helper: Tools > Build Windows Game
// Builds the game for Windows and zips it to Download/BubbleSortSea-Windows.zip
#if UNITY_EDITOR
using System.IO;
using System.IO.Compression;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

public static class BuildGame
{
    [MenuItem("Tools/Build Windows Game")]
    public static void BuildWindows()
    {
        string root = Directory.GetParent(Application.dataPath).FullName;
        string outDir = Path.Combine(root, "Builds", "Windows");
        string zipDir = Path.Combine(root, "Download");
        string log = Path.Combine(zipDir, "build_log.txt");
        Directory.CreateDirectory(zipDir);
        try
        {
            if (Directory.Exists(outDir)) Directory.Delete(outDir, true);
            Directory.CreateDirectory(outDir);

            PlayerSettings.productName = "Bubble Sort Sea";
            PlayerSettings.companyName = "Moon";
            PlayerSettings.fullScreenMode = FullScreenMode.Windowed;
            PlayerSettings.defaultScreenWidth = 1280;
            PlayerSettings.defaultScreenHeight = 720;
            PlayerSettings.resizableWindow = true;

            var opts = new BuildPlayerOptions
            {
                scenes = new[] { "Assets/Scenes/SampleScene.unity" },
                locationPathName = Path.Combine(outDir, "Bubble Sort Sea.exe"),
                target = BuildTarget.StandaloneWindows64,
                options = BuildOptions.None
            };
            BuildReport rep = BuildPipeline.BuildPlayer(opts);
            if (rep.summary.result != BuildResult.Succeeded)
            {
                File.WriteAllText(log, "FAILED: " + rep.summary.result + " errors=" + rep.summary.totalErrors);
                Debug.LogError("Build failed: " + rep.summary.result);
                return;
            }
            foreach (var d in Directory.GetDirectories(outDir, "*DoNotShip*")) Directory.Delete(d, true);

            string zip = Path.Combine(zipDir, "BubbleSortSea-Windows.zip");
            if (File.Exists(zip)) File.Delete(zip);
            ZipFile.CreateFromDirectory(outDir, zip, System.IO.Compression.CompressionLevel.Optimal, false);
            float mb = new FileInfo(zip).Length / 1048576f;
            File.WriteAllText(log, "OK " + mb.ToString("0.0") + " MB");
            Debug.Log("Build done: " + zip + " (" + mb.ToString("0.0") + " MB)");
        }
        catch (System.Exception ex)
        {
            File.WriteAllText(log, "ERROR: " + ex);
            Debug.LogException(ex);
        }
    }
}
#endif
