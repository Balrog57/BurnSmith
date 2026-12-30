using System.Diagnostics;
using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using BurnSmith.Core;
using NAudio.Wave;

namespace BurnSmith.App;

/// <summary>Decodes a source passage directly to the preview monitor and the Windows audio device.</summary>
internal static class DiscPreviewMedia
{
    const int Width = 640, Height = 360, Fps = 25;
    static readonly WaveFormat Stereo = new(48000, 16, 2);

    internal sealed record Video(string File, double Start, string Hdr, bool Loop = false, int? SubtitlePid=null);
    internal sealed record Audio(string File, double Start, int Index, string Filter, bool Loop = false, int? Pid=null);

    internal static async Task Play(Video? video, Audio? audio, double duration, Action<BitmapSource, double, bool> frame,
        Action<string> audioError, CancellationToken token)
    {
        using var picture = video == null ? null : Start(Input(video.File, video.Start, video.Loop),
            [.. PictureArgs(video), "-an", "-c:v", "rawvideo", "-threads", "1",
             "-pix_fmt", "bgr24", "-f", "rawvideo", "pipe:1"], duration, token);
        using var sound = audio == null ? null : Start(Input(audio.File, audio.Start, audio.Loop),
            ["-map", audio.Pid is int pid ? $"0:i:{pid}" : $"0:a:{audio.Index}", "-vn", "-af",
             string.Join(",", new[] { audio.Pid!=null ? "aresample=48000:async=1" : "aresample=48000:async=1:first_pts=0", audio.Filter, "apad" }.Where(f => f.Length > 0)),
             "-ac", "2", "-ar", "48000", "-f", "s16le", "pipe:1"], duration, token);
        using var device = sound == null ? null : new WaveOut { BufferMilliseconds = 60 };
        var image = picture == null ? null : new WriteableBitmap(Width, Height, 96, 96, PixelFormats.Bgr24, null);
        var bytes = picture == null ? [] : new byte[Width * Height * 3];
        var reader = picture?.Output;
        var audioData = sound == null ? null : new PcmPipe(sound.Output);
        var clock = new Stopwatch();
        bool audible = false;
        try
        {
            if (reader != null && !await ReadFrame(reader, bytes, token))
            {
                await picture!.CheckExit(token);
                throw new InvalidOperationException(Loc.T("La vidéo n’a fourni aucune image."));
            }

            if (device != null && audioData != null)
            {
                try
                {
                    await audioData.Prime(token);
                    device.Init(audioData);
                    device.Play();
                    audible = true;
                }
                catch (Exception ex) when (ex is not OperationCanceledException and not OutOfMemoryException)
                {
                    token.ThrowIfCancellationRequested();
                    sound!.Stop();
                    audioError(ex.Message);
                }
            }
            clock.Start();
            if (reader == null)
            {
                if (!audible) throw new InvalidOperationException(Loc.T("La piste audio est indisponible."));
                await Task.Delay(TimeSpan.FromSeconds(duration), token);
            }
            else
            {
                for (int n = 0; ; n++)
                {
                    double at = (double)n / Fps;
                    var audioPosition = audible && device!.PlaybackState == PlaybackState.Playing ? device.GetPosition() : 0;
                    double elapsed = audioPosition > 0 ? audioPosition / (double)Stereo.AverageBytesPerSecond : clock.Elapsed.TotalSeconds;
                    if (at > elapsed) await Task.Delay(TimeSpan.FromSeconds(at - elapsed), token);
                    token.ThrowIfCancellationRequested();
                    image!.WritePixels(new Int32Rect(0, 0, Width, Height), bytes, Width * 3, 0);
                    frame(image, at, audioPosition > 0);
                    if (!await ReadFrame(reader, bytes, token)) break;
                }
                // The last frame stays until its own display interval has elapsed.
                await Task.Delay(TimeSpan.FromMilliseconds(1000d / Fps), token);
            }
            if (picture != null) await picture.CheckExit(token);
            if (audible && sound!.ExitedWithError) await sound.CheckExit(token);
        }
        finally
        {
            sound?.Stop(); // release any blocking read before WaveOut is disposed
            picture?.Stop();
        }
    }

    static string[] PictureArgs(Video video)
    {
        var filter=PictureFilter(video.Hdr);
        return video.SubtitlePid is int pid
            ? ["-filter_complex_threads","1","-filter_complex",$"[0:v:0]{filter}[base];[0:i:{pid}]scale={Width}:{Height}[sub];[base][sub]overlay=eof_action=pass[out]","-map","[out]"]
            : ["-map","0:v:0","-vf",filter];
    }

    static string PictureFilter(string hdr)
    {
        var fit = BluRay.Fit(Width, Height);
        var tone = BluRay.ToSdr(hdr);
        return string.Join(",", new[] { $"fps={Fps}", fit, tone }.Where(f => f.Length > 0));
    }

    static string[] Input(string file, double start, bool loop) =>
        file.StartsWith("subfile,") || file.StartsWith("concat:subfile,")
            ? ["-copyts","-i",file,"-ss",Number(start)]
            : [.. loop ? new[] { "-stream_loop", "-1" } : Array.Empty<string>(), "-ss", Number(start), "-i", file];

    static string Number(double value) => value.ToString("0.######", CultureInfo.InvariantCulture);

    static Decoder Start(string[] input, string[] output, double duration, CancellationToken token)
    {
        var psi = new ProcessStartInfo(Tools.Find("ffmpeg.exe"))
        {
            UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardOutput = true, RedirectStandardError = true,
        };
        foreach (var arg in new[] { "-nostdin", "-v", "error", "-filter_threads", "1" }.Concat(input)
                     .Concat(["-t", Number(duration), "-sn", "-dn"]).Concat(output))
            psi.ArgumentList.Add(arg);
        return new Decoder(Process.Start(psi) ?? throw new InvalidOperationException("FFmpeg"), token);
    }

    static async Task<bool> ReadFrame(Stream stream, byte[] buffer, CancellationToken token) =>
        await stream.ReadAtLeastAsync(buffer, buffer.Length, throwOnEndOfStream: false, token) == buffer.Length;

    sealed class Decoder : IDisposable
    {
        readonly Process process;
        readonly Task<string> errors;
        readonly CancellationTokenRegistration cancellation;

        public Decoder(Process process, CancellationToken token)
        {
            this.process = process;
            Tools.TieToApp(process);
            errors = process.StandardError.ReadToEndAsync();
            cancellation = token.Register(Stop);
        }

        public Stream Output => process.StandardOutput.BaseStream;
        public bool ExitedWithError => process.HasExited && process.ExitCode != 0;

        public async Task CheckExit(CancellationToken token)
        {
            await process.WaitForExitAsync(token);
            if (ExitedWithError) throw new InvalidOperationException((await errors.WaitAsync(token)).Trim());
        }

        public void Stop()
        {
            try { if (!process.HasExited) process.Kill(); }
            catch (InvalidOperationException) { }
            catch (System.ComponentModel.Win32Exception) { }
        }

        public void Dispose()
        {
            cancellation.Dispose();
            Stop();
            process.Dispose();
        }
    }

    sealed class PcmPipe(Stream stream) : IWaveProvider
    {
        readonly byte[] initial = new byte[Stereo.AverageBytesPerSecond / 10];
        int length, offset;
        public WaveFormat WaveFormat => Stereo;

        public async Task Prime(CancellationToken token)
        {
            length = await stream.ReadAtLeastAsync(initial, initial.Length, false, token);
            if (length == 0) throw new InvalidOperationException(Loc.T("La piste audio est indisponible."));
        }

        public int Read(Span<byte> buffer)
        {
            int count = Math.Min(buffer.Length, length - offset);
            initial.AsSpan(offset, count).CopyTo(buffer);
            offset += count;
            return count + stream.ReadAtLeast(buffer[count..], buffer.Length - count, throwOnEndOfStream: false);
        }
    }
}
