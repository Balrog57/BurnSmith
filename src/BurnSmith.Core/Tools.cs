using System.Collections.Concurrent;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace BurnSmith.Core;

/// <summary>Finds and runs the external authoring tools (ffmpeg, tsMuxeR, ...). No tool path is hardwired.</summary>
public static class Tools
{
    /// <summary>Seek a little early on transport streams so the decoder gets a complete GOP.
    /// JPEG needs full range even when the input explicitly declares studio swing.</summary>
    public static void Thumbnail(string source,double time,string output,string filter,int quality=2)
    {
        static string Seconds(double value) => value.ToString("0.######",System.Globalization.CultureInfo.InvariantCulture);
        var at=Math.Max(0,time);
        var lead=Path.GetExtension(source).ToLowerInvariant() is ".ts" or ".m2ts" or ".mpg" or ".vob" ? Math.Min(at,10) : 0;
        var args=new List<string>{"-y","-v","error"};
        if(at>lead) args.AddRange(["-ss",Seconds(at-lead)]);
        args.AddRange(["-i",source]);
        if(lead>0) args.AddRange(["-ss",Seconds(lead)]);
        args.AddRange(["-frames:v","1","-q:v",quality.ToString(),"-vf",filter+",format=yuvj420p","-color_range","pc","-update","1",output]);
        Run(Find("ffmpeg.exe"),args);
        if(SizeOf(output)==0) throw new InvalidOperationException("Aucune image décodée.");
    }

    static readonly ConcurrentDictionary<string, string> cache = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>As <see cref="SearchOption.AllDirectories"/> does, nothing skipped, except that a locked sub-folder does not end the search.</summary>
    static readonly EnumerationOptions Everywhere = new() { RecurseSubdirectories = true, IgnoreInaccessible = true, AttributesToSkip = 0 };

    /// <summary>
    /// Folders searched recursively, in order: BURNSMITH_TOOLS, then a "tools" folder next to the app and, in a development build only, in any parent:
    /// an installed app must not run what a normal user can drop in C:\tools. Lazy, so a tool found early does not wait for the unpack behind <see cref="BundledDir"/>.
    /// </summary>
    public static IEnumerable<string> SearchRoots()
    {
        if (Environment.GetEnvironmentVariable("BURNSMITH_TOOLS") is { Length: > 0 } env && Directory.Exists(env)) yield return env;
        for (var d = new DirectoryInfo(AppContext.BaseDirectory); d != null; d = BundledDir() == null ? d.Parent : null)
            if (Directory.Exists(Path.Combine(d.FullName, "tools"))) yield return Path.Combine(d.FullName, "tools");
    }

    /// <summary>Opens the zip of tools the exe carries (tsMuxeR); set by the app, null in a development build.</summary>
    public static Func<Stream?>? Payload { get; set; }

    /// <summary>Opens the zip of menu template pictures the exe carries (made by publish.ps1 from this PC's template folders); null when none.</summary>
    public static Func<Stream?>? TemplatePayload { get; set; }

    static string? bundledDir, templatesDir;
    static readonly object bundledLock = new();

    /// <summary>The zip's contents unpacked under <see cref="AppFiles"/> (a few seconds when it carries something new); null when this exe carries none.</summary>
    static string? UnpackZip(string name, Func<Stream?>? open, bool inLibrary = false)
    {
        if (open == null) return null;
        using var stream = open();
        if (stream == null) return null;
        return AppFiles.Unpack(name, AppFiles.Stamp(stream), dir => System.IO.Compression.ZipFile.ExtractToDirectory(stream, dir), inLibrary);
    }

    /// <summary>
    /// The command line installed next to BurnSmith.exe carries no zip (the templates alone weigh 180 MB): it uses what the app unpacked,
    /// so the app must have been started once. Null anywhere else, and when nothing is unpacked yet.
    /// </summary>
    static string? Unpacked(string name, bool inLibrary = false) =>
        File.Exists(Path.Combine(AppContext.BaseDirectory, "BurnSmith.exe"))
        && Path.Combine(inLibrary ? AppFiles.Library() : AppFiles.Root(), name) is var dir && File.Exists(Path.Combine(dir, ".ready")) ? dir : null;

    /// <summary>tsMuxeR carried by the exe, unpacked to a <c>tools</c> folder under <see cref="AppFiles.Root"/>; null when this exe carries none.</summary>
    public static string? BundledDir() { lock (bundledLock) return bundledDir ??= UnpackZip("tools", Payload) ?? Unpacked("tools"); }

    /// <summary>The menu template folders carried by the exe, unpacked to <c>Documents\BurnSmith\Templates\carried</c>; null when this exe carries none.</summary>
    public static string? TemplatesDir() { lock (bundledLock) return templatesDir ??= UnpackZip("carried", TemplatePayload, true) ?? Unpacked("carried", true); }

    public static string Find(string exe)
    {
        if (cache.TryGetValue(exe, out var hit)) return hit;
        foreach (var root in SearchRoots())
        {
            var found = Directory.EnumerateFiles(root, exe, Everywhere).FirstOrDefault();
            if (found != null) return cache[exe] = found;
        }
        if (BundledDir() is { } bundled && Directory.EnumerateFiles(bundled, exe, Everywhere).FirstOrDefault() is { } inside)
            return cache[exe] = inside;
        foreach (var dir in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)) // an empty entry would mean the current folder
        {
            var p = Path.Combine(dir, exe);
            if (File.Exists(p)) return cache[exe] = p;
        }
        var installer = exe is "ffmpeg.exe" or "ffprobe.exe" ? "réinstallez BurnSmith, dont l'installateur les contient. Sinon, "
            : Payload == null && File.Exists(Path.Combine(AppContext.BaseDirectory, "BurnSmith.exe")) ? "ouvrez BurnSmith une fois, qui le déballe. Sinon, " : ""; // first: the journal does not wrap, the end of a long line is off screen
        throw new FileNotFoundException($"{exe} introuvable : {installer}indiquez son dossier dans la variable d'environnement BURNSMITH_TOOLS, ajoutez-le au PATH ou placez-le dans un dossier tools à côté de BurnSmith.");
    }

    /// <summary>
    /// Refuses a build that reads a file from a folder it is about to empty: a DVD backup (…\Film\VIDEO_TS\VTS_01_1.VOB) built into …\Film would lose its source for good,
    /// Directory.Delete skipping the Recycle Bin. Called first, before anything is probed or deleted.
    /// </summary>
    public static void KeepInputs(IEnumerable<string?> inputs, params string[] dirs)
    {
        foreach (var file in inputs.OfType<string>().Where(f => f.Length > 0))
            foreach (var dir in dirs)
                if (Path.GetFullPath(file).StartsWith(Path.GetFullPath(dir).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                    throw new IOException($"« {file} » est dans le dossier « {dir} », que la création vide : choisissez un autre dossier de sortie.");
    }

    /// <summary>
    /// Empties <paramref name="dir"/> before a build, but only when it is missing, empty, or holds nothing but an earlier disc
    /// (BDMV, CERTIFICATE, VIDEO_TS, AUDIO_TS). Anything else is refused so a wrongly picked folder is never wiped.
    /// </summary>
    public static void PrepareOutput(string dir)
    {
        if (ValidateOutput(dir))
            Directory.Delete(dir, true);
    }

    // True only when there is a previous disc to replace.
    internal static bool ValidateOutput(string dir)
    {
        if (!Directory.Exists(dir)) return false;
        var kind = Directory.EnumerateFileSystemEntries(dir).Select(Path.GetFileName).ToList();
        if (kind.Count == 0) return false;
        if (!kind.All(n => n is "BDMV" or "VIDEO_TS" or "CERTIFICATE" or "AUDIO_TS"))
            throw new IOException($"'{dir}' is not empty and is not just a disc folder: choose a new or empty folder.");
        return true;
    }

    /// <summary>A work folder of ours, created empty: what a crashed build left there must never be reused, so unlike <see cref="TryDelete"/> this one fails on a locked file.</summary>
    public static void FreshFolder(string dir)
    {
        if (Directory.Exists(dir)) Directory.Delete(dir, true);
        Directory.CreateDirectory(dir);
    }

    /// <summary>Removes a temporary folder of ours; a locked file must not fail a build that already succeeded.</summary>
    public static void TryDelete(string dir)
    {
        if (Environment.GetEnvironmentVariable("BURNSMITH_KEEP_WORK") == "1") return; // debugging aid
        try { Directory.Delete(dir, true); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    /// <summary>The size of a source file, 0 when it is gone (a USB drive unplugged): what the window shows must survive that.</summary>
    public static long SizeOf(string file) => new FileInfo(file) is { Exists: true } f ? f.Length : 0;

    static readonly AsyncLocal<CancellationToken> ambient = new();
    internal static CancellationToken Cancellation => ambient.Value;
    static readonly HashSet<Process> running = [];
    static bool killedAll;

    /// <summary>
    /// Every <see cref="Run"/> made by <paramref name="work"/>, on whatever thread, ends with an <see cref="OperationCanceledException"/> when <paramref name="cancel"/> fires, its process tree killed.
    /// Ambient, not a parameter: a build reaches the tools through some thirty calls, and one that forgot the token could not be stopped.
    /// </summary>
    public static void WithCancel(CancellationToken cancel, Action work, IProgress<double>? progress = null)
    {
        var (before, shareBefore) = (ambient.Value, share.Value);
        ambient.Value = cancel;
        share.Value = (progress, 0, 1);
        try { work(); }
        finally { (ambient.Value, share.Value) = (before, shareBefore); }
    }

    // the progress given to WithCancel, and the part of it [From, From + Size] the next conversions fill
    static readonly AsyncLocal<(IProgress<double>? Report, double From, double Size)> share = new();

    /// <summary>« Éteindre le PC à la fin »: Windows shuts down in <paramref name="seconds"/>, time enough to stop it (`shutdown /a`, <see cref="CancelShutdown"/>).</summary>
    public static void ShutdownSoon(int seconds = 60) =>
        Process.Start(new ProcessStartInfo("shutdown.exe", ["/s", "/t", seconds.ToString(System.Globalization.CultureInfo.InvariantCulture), "/c", "BurnSmith : travail terminé, le PC s'éteint."]) { UseShellExecute = false, CreateNoWindow = true })?.WaitForExit();

    public static void CancelShutdown() => Process.Start(new ProcessStartInfo("shutdown.exe", ["/a"]) { UseShellExecute = false, CreateNoWindow = true })?.WaitForExit();

    /// <summary>A build tells, before converting a video, which part of the whole job that conversion is (its length over the videos' total length).</summary>
    public static void Converting(double from, double size) => share.Value = (share.Value.Report, from, size);

    /// <summary>
    /// Puts a started process in the app's job: Windows ends it when the app's last handle on the job closes, which <see cref="KillAll"/> cannot do when the app
    /// crashes or is ended from the Task Manager (an ffmpeg would go on encoding, hidden, its files locked).
    /// </summary>
    public static void TieToApp(Process p)
    {
        if (AppJob.Value != IntPtr.Zero) AssignProcessToJobObject(AppJob.Value, p.Handle); // false when it already ended: nothing left to tie
    }

    static readonly Lazy<IntPtr> AppJob = new(() =>
    {
        var job = CreateJobObject(IntPtr.Zero, null);
        if (job == IntPtr.Zero) return IntPtr.Zero;
        var limits = new ExtendedLimits { Basic = new BasicLimits { Flags = 0x2000 } }; // JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE
        var size = Marshal.SizeOf<ExtendedLimits>();
        var ptr = Marshal.AllocHGlobal(size);
        try
        {
            Marshal.StructureToPtr(limits, ptr, false);
            return SetInformationJobObject(job, 9, ptr, (uint)size) ? job : IntPtr.Zero; // 9 = JobObjectExtendedLimitInformation
        }
        finally { Marshal.FreeHGlobal(ptr); }
    });

    [StructLayout(LayoutKind.Sequential)]
    struct BasicLimits { public long PerProcessUserTime, PerJobUserTime; public uint Flags; public UIntPtr MinWorkingSet, MaxWorkingSet; public uint ActiveProcesses; public UIntPtr Affinity; public uint PriorityClass, SchedulingClass; }

    [StructLayout(LayoutKind.Sequential)]
    struct ExtendedLimits { public BasicLimits Basic; public ulong ReadOps, WriteOps, OtherOps, ReadBytes, WriteBytes, OtherBytes; public UIntPtr ProcessMemory, JobMemory, PeakProcessMemory, PeakJobMemory; }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern IntPtr CreateJobObject(IntPtr attributes, string? name);
    [DllImport("kernel32.dll")] static extern bool SetInformationJobObject(IntPtr job, int infoClass, IntPtr info, uint length);
    [DllImport("kernel32.dll")] static extern bool AssignProcessToJobObject(IntPtr job, IntPtr process);

    static void Kill(Process p)
    {
        try { p.Kill(true); }
        catch (Exception) { } // it just ended, or Windows refuses: this runs inside Cancel() and while exiting, where nothing can be done about it
    }

    /// <summary>For an app that is closing: ends every tool still running and refuses to start another, so none outlives the app.</summary>
    public static void KillAll()
    {
        lock (running)
        {
            killedAll = true;
            foreach (var p in running)
            {
                Kill(p);
                try { p.WaitForExit(2000); } // its files can then be deleted
                catch (Exception) { }
            }
        }
    }

    /// <summary>
    /// Runs a tool and returns its stdout; throws with the output tail when the exit code is not 0, <see cref="OperationCanceledException"/> when cancelled (see <see cref="WithCancel"/>).
    /// The tool ends with the app, even one that crashes or is ended by force (<see cref="TieToApp"/>), unless <paramref name="outlivesApp"/>.
    /// </summary>
    /// <param name="seconds">For an ffmpeg conversion writing that many seconds: it reports how far it is to the progress given to <see cref="WithCancel"/>, in the part <see cref="Converting"/> set.</param>
    public static string Run(string exe, IEnumerable<string> args, Action<string>? onLine = null, string? workDir = null,
                             IReadOnlyDictionary<string, string>? env = null, bool outlivesApp = false, double seconds = 0, Action<string>? consumeStdout = null)
    {
        var cancel = ambient.Value;
        var (report, from, size) = share.Value;
        if (report == null || seconds <= 0) report = null;
        // -progress pipe:1: "key=value" lines on stdout, out_time_us among them, whatever the log level
        if (report != null) args = ["-progress", "pipe:1", "-nostats", .. args];
        cancel.ThrowIfCancellationRequested();
        var psi = new ProcessStartInfo(exe)
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
        };
        if (workDir != null) psi.WorkingDirectory = workDir;
        foreach (var (k, v) in env ?? new Dictionary<string, string>()) psi.Environment[k] = v;
        foreach (var a in args) psi.ArgumentList.Add(a);

        var all = new StringBuilder();
        var stdout = new StringBuilder();
        using var p = new Process { StartInfo = psi };
        void Line(string? l, bool isOut)
        {
            if (l == null) return;
            if (report != null && isOut && l.Contains('='))
            {
                if (l.StartsWith("out_time_us=") && long.TryParse(l.AsSpan(12), out var us) && us >= 0) report.Report(from + size * Math.Min(1, us / 1e6 / seconds));
                return;
            }
            if (isOut && consumeStdout != null) { consumeStdout(l); return; }
            lock (all) { all.AppendLine(l); if (isOut) stdout.AppendLine(l); }
            onLine?.Invoke(l);
        }
        p.OutputDataReceived += (_, e) => Line(e.Data, true);
        p.ErrorDataReceived += (_, e) => Line(e.Data, false);
        lock (running)
        {
            if (killedAll) throw new OperationCanceledException();
            p.Start();
            running.Add(p);
            if (!outlivesApp) TieToApp(p);
        }
        try
        {
            using var stop = cancel.Register(() => Kill(p));
            p.BeginOutputReadLine();
            p.BeginErrorReadLine();
            p.WaitForExit();
        }
        finally { lock (running) running.Remove(p); }
        cancel.ThrowIfCancellationRequested(); // before the exit code: a killed tool did not fail
        if (p.ExitCode != 0)
        {
            var tail = string.Join('\n', all.ToString().Split('\n').TakeLast(15));
            throw new InvalidOperationException($"{Path.GetFileName(exe)} failed (exit {p.ExitCode}):\n{tail}");
        }
        return stdout.ToString();
    }

    /// <summary>Short TS clips can have no second keyframe. Seek after opening for the first few seconds.</summary>
    public static void FrameJpeg(string input, double seconds, string file, int w, int h, string prefix = "", bool fill = true, int quality = 2)
    {
        var time = Math.Max(0, seconds).ToString("0.###", System.Globalization.CultureInfo.InvariantCulture);
        var args = new List<string> { "-y", "-v", "error" };
        if (seconds > 10) args.AddRange(["-ss", time]);
        args.AddRange(["-i", input]);
        if (seconds is > 0 and <= 10) args.AddRange(["-ss", time]);
        // Explicit full range for FFmpeg's MJPEG encoder, even for limited-range video.
        var fit = fill ? $"increase:out_range=full,crop={w}:{h}" : "decrease:out_range=full";
        args.AddRange(["-frames:v", "1", "-q:v", quality.ToString(), "-vf",
            $"{prefix}scale={w}:{h}:force_original_aspect_ratio={fit},format=yuvj420p", file]);
        Run(Find("ffmpeg.exe"), args);
    }
}
