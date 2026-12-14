using System.Buffers.Binary;

namespace BurnSmith.Core;

/// <summary>Finish an UHD mux on the transport clock without changing elementary audio data.</summary>
internal static class UhdCutTiming
{
    const int Packet = 192;
    static ReadOnlySpan<byte> EndOfSequence => [0, 0, 1, 0x48, 1, 0x80];

    public static void EndLayer(string path)
    {
        // tsMuxeR needs another boundary to flush the last reordered picture into its own PES.
        using var output = new FileStream(path, FileMode.Append, FileAccess.Write);
        output.Write(EndOfSequence);
    }

    // Only used on our private FFmpeg transport in the work folder. Continue
    // the unbounded video PES on PID 256, even if audio was the last packet.
    // Avoid a second elementary copy of the entire movie.
    internal static void MuxTransport(string transport, Action mux)
    {
        const int size = 188;
        long original = -1;
        try
        {
            using (var file = File.Open(transport, FileMode.Open, FileAccess.ReadWrite))
            {
                if (file.Length % size != 0) throw new InvalidDataException("Transport HEVC tronqué.");
                var buffer = new byte[size * 512];
                int cc = -1;
                for (long end = file.Length; end > 0 && cc < 0;)
                {
                    Tools.Cancellation.ThrowIfCancellationRequested();
                    int bytes = (int)Math.Min(end, buffer.Length);
                    end -= bytes;
                    file.Position = end;
                    file.ReadExactly(buffer, 0, bytes);
                    for (int i = bytes - size; i >= 0; i -= size)
                    {
                        if (buffer[i] != 0x47) throw new InvalidDataException("Paquet TS invalide.");
                        if ((buffer[i + 1] & 31) != 1 || buffer[i + 2] != 0 || (buffer[i + 3] & 16) == 0) continue;
                        cc = (buffer[i + 3] + 1) & 15;
                        break;
                    }
                }
                if (cc < 0) throw new InvalidDataException("PID HEVC 256 absent.");
                Span<byte> packet = stackalloc byte[size];
                packet.Fill(0xff);
                packet[0] = 0x47;
                packet[1] = 1;
                packet[2] = 0;
                packet[3] = (byte)(0x30 | cc);
                packet[4] = (byte)(size - 5 - EndOfSequence.Length);
                packet[5] = 0;
                EndOfSequence.CopyTo(packet[^EndOfSequence.Length..]);
                original = file.Length;
                file.Position = original;
                file.Write(packet);
            }
            mux();
        }
        finally
        {
            if (original >= 0)
            {
                using var file = File.Open(transport, FileMode.Open, FileAccess.Write);
                file.SetLength(original);
            }
        }
    }

    internal static void ShiftTimestamp(Span<byte> data, int ticks)
    {
        if ((data[0] & data[2] & data[4] & 1) == 0)
            throw new InvalidDataException("Horodatage PES invalide.");
        long pts = ((long)(data[0] & 14) << 29) | (long)(BinaryPrimitives.ReadUInt16BigEndian(data[1..]) >> 1) << 15
            | (uint)(BinaryPrimitives.ReadUInt16BigEndian(data[3..]) >> 1);
        pts = (pts + ticks) & ((1L << 33) - 1);
        data[0] = (byte)((data[0] & 0xf1) | (int)(pts >> 29 & 14));
        BinaryPrimitives.WriteUInt16BigEndian(data[1..], (ushort)((pts >> 14 & 0xfffe) | 1));
        BinaryPrimitives.WriteUInt16BigEndian(data[3..], (ushort)((pts << 1 & 0xfffe) | 1));
    }

    public static void Finish(string clip, Dictionary<int, int> residual, bool endedLayers, bool singleLayer = false)
    {
        if (residual.Count == 0 && !endedLayers) return;
        using var file = new FileStream(clip, FileMode.Open, FileAccess.ReadWrite, FileShare.None, 1);
        var handle = file.SafeFileHandle;
        var buffer = new byte[Packet * 4096];
        var seen = new HashSet<int>();
        // Keep the positions of the last six payload bytes even across a TS packet boundary.
        var lengths = new Dictionary<int, long>();
        var tails = new Dictionary<int, Queue<long>>();
        if (endedLayers) tails[0x1011] = new();
        if (endedLayers && !singleLayer) tails[0x1015] = new();
        if (file.Length % Packet != 0) throw new InvalidDataException("M2TS tronqué.");
        // Without audio shifts only the final PES of each video layer is needed.
        long start = 0;
        if (residual.Count == 0)
        {
            var pending = tails.Keys.ToHashSet();
            start = file.Length;
            while (start > 0 && pending.Count > 0)
            {
                Tools.Cancellation.ThrowIfCancellationRequested();
                int bytes = (int)Math.Min(start, buffer.Length);
                start -= bytes;
                if (RandomAccess.Read(handle, buffer.AsSpan(0, bytes), start) != bytes) throw new EndOfStreamException();
                for (int i = bytes - Packet; i >= 0 && pending.Count > 0; i -= Packet)
                    if ((buffer[i + 5] & 64) != 0 && (buffer[i + 7] & 16) != 0)
                        pending.Remove(((buffer[i + 5] & 31) << 8) | buffer[i + 6]);
            }
        }
        for (long block = start; block < file.Length; block += buffer.Length)
        {
            Tools.Cancellation.ThrowIfCancellationRequested();
            var size = (int)Math.Min(file.Length - block, buffer.Length);
            if (RandomAccess.Read(handle, buffer.AsSpan(0, size), block) != size) throw new EndOfStreamException();
            for (int i = 0; i < size; i += Packet)
            {
                var p = buffer.AsSpan(i, Packet);
                if (p[4] != 0x47) throw new InvalidDataException("Paquet M2TS invalide.");
                if ((p[7] & 0x10) == 0) continue;
                var pid = ((p[5] & 31) << 8) | p[6];
                int pos = (p[7] & 32) == 0 ? 8 : 9 + p[8];
                if (tails.TryGetValue(pid, out var tail))
                {
                    if ((p[5] & 64) != 0)
                    {
                        if (pos + 6 > Packet || p[pos] != 0 || p[pos+1] != 0 || p[pos+2] != 1)
                            throw new InvalidDataException("En-tête PES vidéo incomplet.");
                        lengths[pid] = block + i + pos + 4;
                        tail.Clear();
                    }
                    for (int k = Math.Max(pos, Packet - 6); k < Packet; k++)
                    {
                        if (tail.Count == 6) tail.Dequeue();
                        tail.Enqueue(block + i + k);
                    }
                }
                if ((p[5] & 64) == 0 || !residual.TryGetValue(pid, out var ticks)) continue;
                if (pos + 14 > Packet || p[pos] != 0 || p[pos+1] != 0 || p[pos+2] != 1 || (p[pos+7] & 128) == 0)
                    throw new InvalidDataException($"Horodatage audio absent sur PID {pid:X}.");
                var count = (p[pos+7] & 64) == 0 ? 5 : 10;
                if (p[pos+8] < count || pos + 9 + count > Packet) throw new InvalidDataException("PES audio tronqué.");
                var times = p.Slice(pos + 9, count);
                ShiftTimestamp(times, ticks);
                if (count == 10) ShiftTimestamp(times[5..], ticks);
                RandomAccess.Write(handle, times, block + i + pos + 9);
                seen.Add(pid);
            }
        }
        if (seen.Count != residual.Count) throw new InvalidDataException("Piste AC-3 absente du M2TS.");
        // Remove the temporary delimiter using adaptation stuffing. A standalone EOS
        // confuses some demuxers, and filler after an RPU can conceal that RPU.
        foreach (var (pid, tail) in tails)
            if (lengths.TryGetValue(pid, out var lengthAt)) RemoveEnd(handle, lengthAt, tail.ToArray());
            else throw new InvalidDataException($"PID HEVC {pid:X} absent.");
    }

    static void RemoveEnd(Microsoft.Win32.SafeHandles.SafeFileHandle handle, long lengthAt, long[] offsets)
    {
        if (offsets.Length != EndOfSequence.Length) throw new InvalidDataException("Couche UHD incomplète.");
        Span<byte> p = stackalloc byte[Packet];
        int index = 0;
        foreach (var group in offsets.GroupBy(offset => offset / Packet * Packet))
        {
            var n = group.Count();
            if (RandomAccess.Read(handle, p, group.Key) != Packet ||
                !p[(Packet - n)..].SequenceEqual(EndOfSequence.Slice(index, n)))
                throw new InvalidDataException("Fin de couche HEVC inattendue.");
            index += n;
            var pos = (p[7] & 32) == 0 ? 8 : 9 + p[8];
            var remaining = Packet - pos - n;
            if (remaining < 0) throw new InvalidDataException("Fin de paquet HEVC invalide.");
            p.Slice(pos, remaining).CopyTo(p[(pos + n)..]);
            p.Slice(pos, n).Fill(0xff);
            if (pos <= 9 && pos + n > 9) p[9] = 0;
            p[8] = (byte)(pos + n - 9);
            p[7] |= 32;
            if (remaining == 0) // adaptation only, so the continuity counter does not advance
                p[7] = (byte)((p[7] & 0xe0) | ((p[7] - 1) & 15));
            RandomAccess.Write(handle, p, group.Key);
        }
        if (RandomAccess.Read(handle, p[..2], lengthAt) != 2) throw new EndOfStreamException();
        int length = BinaryPrimitives.ReadUInt16BigEndian(p);
        if (length == 0) return; // unbounded video PES
        BinaryPrimitives.WriteUInt16BigEndian(p, checked((ushort)(length - offsets.Length)));
        RandomAccess.Write(handle, p[..2], lengthAt);
    }
}
