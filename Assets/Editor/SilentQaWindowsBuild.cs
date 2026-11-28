using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;

internal sealed class SilentQaWindowsBuild : BuildPlayerProcessor, IPostprocessBuildWithReport
{
    const string Define = "TCG_SILENT_QA";
    const string Pending = "TCG.SilentQaWindowsBuild.Output";
    const string Stamp = "tcg-silent-qa=1";
    const string NativeMute = "disableaudio=1";

    public override int callbackOrder => int.MaxValue;

    public override void PrepareForBuild(BuildPlayerContext context)
    {
        var options = context.BuildPlayerOptions;
        SessionState.EraseString(Pending);
        if (options.target == BuildTarget.StandaloneWindows64 &&
            Array.IndexOf(options.extraScriptingDefines ?? Array.Empty<string>(), Define) >= 0)
            SessionState.SetString(Pending, Path.GetFullPath(options.locationPathName));
    }

    public void OnPostprocessBuild(BuildReport report)
    {
        if (report.summary.platform != BuildTarget.StandaloneWindows64) return;
        string exe = Path.GetFullPath(report.summary.outputPath);
        bool silent = string.Equals(exe, SessionState.GetString(Pending, ""), StringComparison.OrdinalIgnoreCase);
        SessionState.EraseString(Pending);
        string config = Path.Combine(Path.GetDirectoryName(exe), Path.GetFileNameWithoutExtension(exe) + "_Data", "boot.config");
        if (!File.Exists(config))
        {
            if (silent) throw new BuildFailedException("Missing boot.config in the silent QA player: " + config);
            return;
        }

        var lines = new List<string>(File.ReadAllLines(config));
        bool previouslyStamped = lines.Remove(Stamp);
        if (!silent && !previouslyStamped) return;
        if (previouslyStamped) lines.Remove(NativeMute);
        if (silent)
        {
            // Unity 6000.6 Windows configures FMOD's silent output when this key is present.
            lines.Add(Stamp);
            lines.Add(NativeMute);
        }
        File.WriteAllLines(config, lines, new UTF8Encoding(false));
        if (silent && Array.IndexOf(File.ReadAllLines(config), NativeMute) < 0)
            throw new BuildFailedException("The silent QA player did not retain its native audio setting.");
    }
}
