using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Text;

namespace BurnSmith.Core;

/// <summary>
/// Disc images and burning through Windows' own IMAPI2 / IMAPI2FS, so there is no burner to install or bundle.
/// Late-bound COM (dynamic) as in futureburn (MIT, sp00nznet): no interop assembly, no NuGet package.
/// </summary>
public static class Imapi
{
    public sealed record Drive(string Id, string Name, string Letter)
    {
        /// <summary>False for a drive that only reads, such as the virtual one a mounted image gets: never offered for burning.</summary>
        public bool Writes { get; init; } = true;
        /// <summary>What is in it, as the burner list says it (<see cref="Iso.Drives"/>): « BD-R vierge, 25 Go », « pas de disque ».</summary>
        public string State { get; init; } = "";
    }
    public sealed record Media(string Kind, bool Blank, long FreeBytes, long TotalBytes);

    const int Sector = 2048;
    const int FsiUdf = 4; // FsiFileSystemUDF
    static readonly Guid DataEvents = new("2735413C-7F64-5B0F-8F00-5D77AFBE261E"); // DDiscFormat2DataEvents, dispid 0x200 = Update

    static readonly string[] MediaKinds =
    [
        "inconnu", "CD-ROM", "CD-R", "CD-RW", "DVD-ROM", "DVD-RAM", "DVD+R", "DVD+RW", "DVD+R DL", "DVD-R", "DVD-RW", "DVD-R DL",
        "disque", "DVD+RW DL", "HD DVD-ROM", "HD DVD-R", "HD DVD-RAM", "BD-ROM", "BD-R", "BD-RE",
    ];

    static dynamic Create(string progId) =>
        Activator.CreateInstance(Type.GetTypeFromProgID(progId) ?? throw new PlatformNotSupportedException($"{progId} is not available (Windows only)"))!;

    static void Release(object? com) { if (com != null && Marshal.IsComObject(com)) Marshal.FinalReleaseComObject(com); }

    /// <summary>The recorders Windows sees. Empty when no optical burner is connected or the drive is not visible to the system.</summary>
    public static List<Drive> Drives()
    {
        dynamic master = Create("IMAPI2.MsftDiscMaster2");
        var list = new List<Drive>();
        try
        {
            int count = master.Count;
            for (var i = 0; i < count; i++)
            {
                string id = master[i];
                dynamic recorder = Create("IMAPI2.MsftDiscRecorder2");
                try
                {
                    recorder.InitializeDiscRecorder(id);
                    var letters = (recorder.VolumePathNames as Array)?.Cast<string>().ToArray() ?? [];
                    list.Add(new Drive(id, $"{((string)recorder.VendorId).Trim()} {((string)recorder.ProductId).Trim()}", letters.FirstOrDefault()?.TrimEnd('\\') ?? "") { Writes = CanWrite(recorder) });
                }
                finally { Release(recorder); }
            }
        }
        finally { Release(master); }
        return list;
    }

    /// <summary>Whether the drive can write a data disc at all, whatever disc is in it, as IMAPI2's data format judges it.</summary>
    static bool CanWrite(object recorder)
    {
        var format = (IDiscFormat2Data)Create("IMAPI2.MsftDiscFormat2Data");
        try { return format.IsRecorderSupported((IDiscRecorder2)recorder); }
        catch (COMException) { return false; }
        finally { Release(format); }
    }

    /// <summary>Checks, without a drive, that the typed COM views and the progress events can be created on this Windows.</summary>
    public static void SelfTest()
    {
        var format = (IDiscFormat2Data)Create("IMAPI2.MsftDiscFormat2Data");
        var erase = (IDiscFormat2Erase)Create("IMAPI2.MsftDiscFormat2Erase");
        var recorder = (IDiscRecorder2)Create("IMAPI2.MsftDiscRecorder2");
        try
        {
            Action<object, object> noop = (_, _) => { };
            ComEventsHelper.Combine(format, DataEvents, 0x200, noop);
            ComEventsHelper.Remove(format, DataEvents, 0x200, noop);
        }
        finally { Release(format); Release(erase); Release(recorder); }
    }

    static Drive FindDrive(string letter)
    {
        if (letter.Length < 2 || !char.IsAsciiLetter(letter[0]) || letter[1] != ':') throw new ArgumentException("drive must look like F:", nameof(letter));
        return Drives().FirstOrDefault(d => d.Letter.StartsWith(letter[..2], StringComparison.OrdinalIgnoreCase))
            ?? throw new ArgumentException($"{letter[..2]} is not a disc burner that Windows can see");
    }

    static IDiscRecorder2 OpenRecorder(Drive drive)
    {
        var recorder = (IDiscRecorder2)Create("IMAPI2.MsftDiscRecorder2");
        recorder.InitializeDiscRecorder(drive.Id);
        return recorder;
    }

    /// <summary>What is in the drive (null when it is empty or Windows cannot read it).</summary>
    public static Media? Inspect(string letter)
    {
        var recorder = OpenRecorder(FindDrive(letter));
        var format = (IDiscFormat2Data)Create("IMAPI2.MsftDiscFormat2Data");
        try
        {
            format.put_Recorder(recorder);
            if (!format.IsCurrentMediaSupported(recorder)) return null;
            var kind = format.get_CurrentPhysicalMediaType();
            return new Media(kind >= 0 && kind < MediaKinds.Length ? MediaKinds[kind] : $"type {kind}", format.get_MediaHeuristicallyBlank(),
                             (long)format.get_FreeSectorsOnMedia() * Sector, (long)format.get_TotalSectorsOnMedia() * Sector);
        }
        catch (COMException) { return null; }
        finally { Release(format); Release(recorder); }
    }

    /// <summary>
    /// Builds a UDF image of <paramref name="folder"/>'s contents: UDF 2.50 for Blu-ray (IMAPI2FS, in Windows); for DVD-Video, UDF 1.02 with an ISO 9660 bridge,
    /// files in the standard's order (<see cref="Disc.UdfImage"/>).
    /// </summary>
    public static void BuildImage(string folder, string isoFile, string label, bool dvd, Action<string>? log = null, IProgress<double>? progress = null, CancellationToken cancel = default)
    {
        folder = Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder));
        if (!Directory.Exists(Path.Combine(folder, dvd ? "VIDEO_TS" : "BDMV")))
            throw new DirectoryNotFoundException($"'{folder}' does not contain a {(dvd ? "VIDEO_TS" : "BDMV")} folder.");
        label = string.Concat(label.Where(c => !char.IsControl(c))).Trim();
        if (label.Length == 0) label = "BURNSMITH";
        if (label.Length > 32) label = label[..32];

        log?.Invoke(dvd ? "iso: UDF 1.02 + ISO 9660, files in DVD-Video order" : "iso: IMAPI2FS (UDF 2.50)");
        // written beside it, then renamed once whole and checked: half an image (cancelled, disk full, FAT32's 4 GB) never bears the name that gets burnt, and an older one stays until then
        var part = isoFile + "." + Guid.NewGuid().ToString("N") + ".part";
        try
        {
            if (!dvd) WriteImage(folder, part, label, false, progress, cancel);
            // IMAPI2 sorts files by size (each .BUP before its .IFO): the sectors the IFOs give would point elsewhere on a living-room player
            else foreach (var problem in Disc.UdfImage.Write(folder, part, label, progress, cancel)) log?.Invoke("warning: " + problem + " (a player that follows the IFOs may not find it)");
        }
        catch (Exception) { File.Delete(part); throw; }
        if (UdfRevision(part) is not { } rev) { File.Delete(part); throw new IOException("The image written by Windows has no UDF volume."); }
        File.Move(part, isoFile, true);
        log?.Invoke($"done: {isoFile} (UDF {rev.Major}.{rev.Minor:00}, {new FileInfo(isoFile).Length / 1e9:0.00} GB)");
    }

    static void WriteImage(string folder, string part, string label, bool dvd, IProgress<double>? progress, CancellationToken cancel)
    {
        dynamic fsi = Create("IMAPI2FS.MsftFileSystemImage");
        try
        {
            fsi.FileSystemsToCreate = FsiUdf;
            fsi.UDFRevision = dvd ? 0x102 : 0x250;
            fsi.FreeMediaBlocks = 60_000_000; // its default is a CD's size; the real capacity is checked when burning
            fsi.VolumeName = label;
            dynamic tree = fsi.Root;
            try { tree.AddTree(folder, false); }
            finally { Release(tree); }
            dynamic result = fsi.CreateResultImage();
            try
            {
                long total = Convert.ToInt64(result.TotalBlocks) * Convert.ToInt32(result.BlockSize);
                if (Path.GetPathRoot(part) is { Length: 3 } root && new DriveInfo(root).AvailableFreeSpace < total)
                    throw new IOException($"pas assez de place sur {root} pour l'image : il faut {total / 1e9:0.0} Go");
                var stream = (IStream)result.ImageStream;
                try
                {
                    using var output = File.Create(part);
                    var buffer = new byte[1 << 20];
                    var read = Marshal.AllocHGlobal(sizeof(int));
                    try
                    {
                        long done = 0;
                        while (true)
                        {
                            cancel.ThrowIfCancellationRequested();
                            stream.Read(buffer, buffer.Length, read);
                            var n = Marshal.ReadInt32(read);
                            if (n == 0) break;
                            output.Write(buffer, 0, n);
                            done += n;
                            progress?.Report(Math.Min(1, (double)done / total));
                        }
                    }
                    finally { Marshal.FreeHGlobal(read); }
                }
                finally { Release(stream); }
            }
            finally { Release(result); }
        }
        finally { Release(fsi); }
    }

    /// <summary>The UDF revision recorded in an image (looked up in its first 4 MiB), or null when it has none.</summary>
    public static (int Major, int Minor)? UdfRevision(string isoFile)
    {
        var head = new byte[4 << 20];
        using var f = File.OpenRead(isoFile);
        var n = f.Read(head, 0, head.Length);
        var at = head.AsSpan(0, n).IndexOf("*OSTA UDF Compliant"u8);
        if (at < 0 || at + 25 > n) return null;
        var rev = head[at + 24] << 8 | head[at + 23]; // 2 bytes after the 23-byte identifier, little-endian, BCD: 0x0250 = 2.50
        return (rev >> 8, (rev >> 4 & 0xF) * 10 + (rev & 0xF));
    }

    [DllImport("shlwapi.dll", CharSet = CharSet.Unicode, PreserveSig = false)]
    static extern IStream SHCreateStreamOnFileEx(string file, uint mode, uint attributes, [MarshalAs(UnmanagedType.Bool)] bool create, IntPtr template);

    /// <summary>
    /// Writes an image to the blank disc in <paramref name="letter"/> ("F:"), closes the disc and, with <paramref name="verify"/>, reads it back.
    /// <paramref name="speed"/> is × the disc's 1x (0 = the drive's choice); the drive takes the nearest speed it supports.
    /// shortcut: not tried on real media in this project's test PC (no burner visible there).
    /// </summary>
    public static void Burn(string isoFile, string letter, Action<string>? log = null, IProgress<double>? progress = null,
                            bool verify = true, CancellationToken cancel = default, int speed = 0)
    {
        if (!File.Exists(isoFile)) throw new FileNotFoundException("image not found", isoFile);
        var size = new FileInfo(isoFile).Length;
        if (size == 0 || size % Sector != 0) throw new InvalidDataException("not a disc image (size is not a multiple of 2048 bytes)");
        var drive = FindDrive(letter);
        var media = Inspect(letter) ?? throw new InvalidOperationException($"No disc Windows can write to in {letter} (insert a blank disc).");
        if (!media.Blank) throw new InvalidOperationException($"The {media.Kind} in {letter} is not blank: erase it first (rewritable) or insert a blank disc.");
        if (media.Kind is "CD-ROM" or "DVD-ROM" or "BD-ROM") throw new InvalidOperationException($"{media.Kind} cannot be written.");
        if (size > media.FreeBytes) throw new InvalidOperationException($"The image ({size / 1e9:0.00} GB) does not fit on the {media.Kind} ({media.FreeBytes / 1e9:0.00} GB free).");

        log?.Invoke($"burn: {Path.GetFileName(isoFile)} -> {letter} ({media.Kind}, {size / 1e9:0.00} GB)");
        var recorder = OpenRecorder(drive);
        var format = (IDiscFormat2Data)Create("IMAPI2.MsftDiscFormat2Data");
        IStream? source = null;
        try
        {
            format.put_Recorder(recorder);
            format.put_ClientName("BurnSmith");
            format.put_ForceMediaToBeClosed(true);
            // 1x in 2048-byte sectors per second: CD 150 kB/s, DVD 1385 kB/s, Blu-ray 4495 kB/s
            if (speed > 0) format.SetWriteSpeed(speed * (media.Kind.StartsWith("BD") ? 2195 : media.Kind.StartsWith("CD") ? 75 : 676), false);
            var start = Environment.TickCount64;
            Action<object, object> update = (_, args) =>
            {
                try
                {
                    if (cancel.IsCancellationRequested) format.CancelWrite(); // Microsoft's documentation allows this call only from this event
                    dynamic a = args;
                    long count = Convert.ToInt64(a.SectorCount), written = Convert.ToInt64(a.LastWrittenLba) - Convert.ToInt64(a.StartLba);
                    var action = Convert.ToInt32(a.CurrentAction); // 0 checking, 1 formatting, 2 initialising, 3 calibrating, 4 writing, 5 finalising, 6 done
                    if (action == 4 && count > 0) progress?.Report(Math.Clamp((double)written / count, 0, 1));
                    else if (action == 5) log?.Invoke("burn: finalisation du disque…");
                }
                catch (Exception e) when (e is COMException or Microsoft.CSharp.RuntimeBinder.RuntimeBinderException) { }
            };
            ComEventsHelper.Combine(format, DataEvents, 0x200, update);
            source = SHCreateStreamOnFileEx(Path.GetFullPath(isoFile), 0x20, 0, false, IntPtr.Zero); // STGM_READ | STGM_SHARE_DENY_WRITE
            try { format.Write(source); }
            catch (COMException e) when (cancel.IsCancellationRequested) { throw new OperationCanceledException("Gravure annulée.", e, cancel); }
            finally { ComEventsHelper.Remove(format, DataEvents, 0x200, update); }
            log?.Invoke($"burn: écrit en {(Environment.TickCount64 - start) / 1000} s");
        }
        finally { Release(source); Release(format); Release(recorder); }

        if (verify) Verify(isoFile, letter, log, progress, cancel);
        log?.Invoke(verify ? "done: disc written" : "done: disc written, without verification (as asked)");
    }

    /// <summary>Reads the disc back through its drive and compares every byte with the image.</summary>
    public static void Verify(string isoFile, string letter, Action<string>? log = null, IProgress<double>? progress = null, CancellationToken cancel = default)
    {
        // an open or empty tray: File.OpenHandle would throw "Le périphérique n'est pas prêt"
        if (!new DriveInfo(letter[..1]).IsReady) throw new IOException($"pas de disque dans {letter[..2].ToUpperInvariant()} (tiroir ouvert ou vide) : rien à vérifier");
        log?.Invoke("verify: lecture du disque…");
        using var image = File.OpenRead(isoFile);
        using var disc = File.OpenHandle($@"\\.\{letter[..2]}", FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        // The mounted UDF volume may end before the final anchor/padding of the ISO.
        // Relax the filesystem boundary on this read-only handle only. Never shorten the comparison.
        const uint FSCTL_ALLOW_EXTENDED_DASD_IO = 0x90083;
        CompareDisc(image, () => DeviceIoControl(disc, FSCTL_ALLOW_EXTENDED_DASD_IO, IntPtr.Zero, 0, IntPtr.Zero, 0, out _, IntPtr.Zero),
            (buffer, offset) => RandomAccess.Read(disc, buffer, offset), log, progress, cancel);
        log?.Invoke($"verify: identique à l'image ({image.Length / 2048} secteurs, {image.Length} octets)");
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool DeviceIoControl(Microsoft.Win32.SafeHandles.SafeFileHandle handle, uint code,
        IntPtr input, int inputSize, IntPtr output, int outputSize, out int returned, IntPtr overlapped);

    delegate int ReadAt(Span<byte> buffer, long offset);

    static void CompareDisc(Stream image, Func<bool> allowExtended, ReadAt read, Action<string>? log = null,
        IProgress<double>? progress = null, CancellationToken cancel = default)
    {
        if (!allowExtended())
            log?.Invoke($"Lecture étendue indisponible (Windows {Marshal.GetLastWin32Error()}). Vérification intégrale en lecture standard.");
        CompareImage(image, read, progress, cancel);
    }

    static void CompareImage(Stream image, ReadAt read, IProgress<double>? progress = null, CancellationToken cancel = default)
    {
        const int chunk = 1 << 20;
        var a = new byte[chunk];
        var b = new byte[chunk];
        long offset = 0, total = image.Length;
        if (total == 0) throw new IOException("Verification failed: the reference image is empty.");
        while (offset < total)
        {
            cancel.ThrowIfCancellationRequested();
            var n = (int)Math.Min(chunk, total - offset);
            image.ReadExactly(a, 0, n);
            for (var compared = 0; compared < n;)
            {
                cancel.ThrowIfCancellationRequested();
                var got = read(b.AsSpan(0, n - compared), offset + compared);
                if (got == 0)
                    throw new IOException($"Verification failed: the disc ends at byte {offset + compared:N0}, the image at {total:N0}.");
                if (!a.AsSpan(compared, got).SequenceEqual(b.AsSpan(0, got)))
                {
                    var first = a.AsSpan(compared, got).CommonPrefixLength(b.AsSpan(0, got));
                    var at = offset + compared + first;
                    throw new IOException($"Verification failed at sector {at / 2048}, byte {at}: the disc does not match the image.");
                }
                compared += got;
            }
            offset += n;
            progress?.Report((double)offset / total);
        }
    }

    /// <summary>Exercises the sector comparison with a reader that returns short reads, without a drive.</summary>
    public static bool CheckVerifyReads()
    {
        byte[] reference = [7, 6, 5, 4, 3];
        byte[] actual = [.. reference];
        var length = actual.Length;
        int Read(Span<byte> buffer, long offset)
        {
            var count = Math.Min(2, Math.Min(buffer.Length, length - (int)offset));
            actual.AsSpan((int)offset, count).CopyTo(buffer);
            return count;
        }

        bool Passes()
        {
            using var image = new MemoryStream(reference);
            try { CompareImage(image, Read); return true; }
            catch (IOException) { return false; }
        }
        if (!Passes()) return false;
        length--;
        if (Passes()) return false;
        length++;
        actual[^1]++;
        if (Passes()) return false;

        const int size = 14400 * 2048, mounted = (14400 - 288) * 2048;
        var iso = new byte[size];
        iso[^1] = 0x5a;
        bool VerifyVolume(bool extended, bool corrupt)
        {
            using var image = new MemoryStream(iso);
            int limit = mounted;
            int ReadVolume(Span<byte> buffer, long offset)
            {
                var count = Math.Min(buffer.Length, limit - (int)offset);
                iso.AsSpan((int)offset, count).CopyTo(buffer);
                if (corrupt && offset + count == size) buffer[count - 1] ^= 1;
                return count;
            }
            try
            {
                CompareDisc(image, () => { if (extended) limit = size; return extended; }, ReadVolume);
                return true;
            }
            catch (IOException) { return false; }
        }
        return !VerifyVolume(false, false) && VerifyVolume(true, false) && !VerifyVolume(true, true);
    }

    /// <summary>Opens the tray of the drive.</summary>
    public static void Eject(string letter)
    {
        var recorder = OpenRecorder(FindDrive(letter));
        try { recorder.EjectMedia(); }
        finally { Release(recorder); }
    }

    /// <summary>Erases a rewritable disc (BD-RE, DVD±RW) quickly.</summary>
    public static void Erase(string letter, Action<string>? log = null)
    {
        var recorder = OpenRecorder(FindDrive(letter));
        var erase = (IDiscFormat2Erase)Create("IMAPI2.MsftDiscFormat2Erase");
        try
        {
            erase.put_Recorder(recorder);
            erase.put_ClientName("BurnSmith");
            erase.put_FullErase(false);
            log?.Invoke($"erase: {letter}");
            erase.EraseMedia();
        }
        finally { Release(erase); Release(recorder); }
    }
}
