using System;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;

public static class CoopShopQaBuild
{
    const string Company = "OddForge QA Lab";
    const string Product = "CoopShopTestQA";

    [MenuItem("Tools/Co-op QA/Build isolated Windows player")]
    public static void Build()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
            throw new BuildFailedException("Exit Play mode before building the QA player.");

        EditorUtility.audioMasterMute = true;
        var directory = Path.Combine(Path.GetTempPath(), "TCGCoopShopQA", "player");
        var exe = Path.Combine(directory, "CoopShopQA.exe");
        var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions {
            target = BuildTarget.StandaloneWindows64,
            scenes = EditorBuildSettings.scenes.Where(scene => scene.enabled).Select(scene => scene.path).ToArray(),
            locationPathName = exe,
            options = BuildOptions.Development,
            extraScriptingDefines = new[] { "TCG_COOP_SIMULATION", "TCG_SILENT_QA" }
        });
        if (report == null || report.summary.result != BuildResult.Succeeded)
            throw new BuildFailedException("Could not build the co-op QA player. See the Unity Console.");

        // Isolate PlayerPrefs and all save slots in the generated player without editing project settings.
        var data = Path.Combine(directory, "CoopShopQA_Data");
        var settings = Path.Combine(data, "globalgamemanagers");
        var bytes = File.ReadAllBytes(settings);
        ReplaceSerializedName(bytes, PlayerSettings.companyName, Company);
        ReplaceSerializedName(bytes, PlayerSettings.productName, Product);
        File.WriteAllBytes(settings, bytes);
        File.WriteAllLines(Path.Combine(data, "app.info"), new[] { Company, Product });
        if (!File.ReadAllLines(Path.Combine(data, "boot.config")).Contains("disableaudio=1"))
            throw new BuildFailedException("Native audio mute missing from QA player.");
        File.WriteAllText(Path.Combine(data, "background-qa.version"), "1");
        UnityEngine.Debug.Log("Isolated co-op QA player built at " + exe);
    }

    static void ReplaceSerializedName(byte[] bytes, string original, string replacement)
    {
        var label = Encoding.ASCII.GetBytes(original);
        var target = Encoding.ASCII.GetBytes(replacement);
        if (target.Length != label.Length || original.Any(c => c > 127))
            throw new BuildFailedException("QA identity must fit the serialized player settings.");
        string contents = Encoding.ASCII.GetString(bytes);
        int Index(string value)
        {
            int from = 0;
            while (from < contents.Length)
            {
                int next = contents.IndexOf(value, from, StringComparison.Ordinal);
                if (next < 0) break;
                if (next >= 4 && BitConverter.ToInt32(bytes, next - 4) == label.Length) return next;
                from = next + value.Length;
            }
            return -1;
        }
        int position = Index(original);
        if (position < 0)
        {
            if (Index(replacement) >= 0) return;
            throw new BuildFailedException("Could not isolate QA player identity " + original);
        }
        Array.Copy(target, 0, bytes, position, target.Length);
    }
}
