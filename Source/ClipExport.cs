using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;

namespace ShadowClip
{
    // One foreground request per instance. Run on a worker; Cancel from the UI.
    internal sealed class ClipExport
    {
        private readonly object gate = new object();
        private Process active;
        private volatile bool cancelled;
        private bool committed;
        private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

        public void Cancel()
        {
            lock (gate)
            {
                if (committed) return;
                cancelled = true;
                Kill(active);
            }
        }

        private static void Kill(Process p)
        {
            if (p == null) return;
            try { if (!p.HasExited) p.Kill(); } catch { }
        }

        private void CheckCancelled()
        {
            if (cancelled) throw new OperationCanceledException("Экспорт отменён.");
        }

        private static string LocalPath(string name)
        {
            if (String.IsNullOrWhiteSpace(name) || name.IndexOf('"') >= 0)
                throw new InvalidDataException("Укажите допустимое имя файла.");
            string s = Path.GetFullPath(name);
            if (s.Length < 4 || s[1] != ':' || s[2] != '\\' || s.IndexOf(':', 2) >= 0)
                throw new InvalidDataException("Выберите файл на локальном диске.");
            DriveType drive = new DriveInfo(s.Substring(0, 3)).DriveType;
            if (drive != DriveType.Fixed && drive != DriveType.Removable && drive != DriveType.Ram)
                throw new InvalidDataException("Для работы с клипами нужен локальный диск.");
            return s;
        }

        // Pin demuxers to avoid interpreting a renamed playlist as a media file.
        private static string Demuxer(string path)
        {
            switch (Path.GetExtension(path).ToLowerInvariant())
            {
                case ".mp4": case ".mov": case ".m4v": return "mov";
                case ".webm": case ".mkv": return "matroska";
                case ".avi": return "avi";
                default: throw new InvalidDataException("Поддерживаются MP4, MOV, M4V, MKV, WebM и AVI.");
            }
        }

        private static string Seconds(double value)
        {
            return value.ToString("0.######", Inv);
        }

        // Keep each atempo stage in [0.5, 2] so fast playback avoids sample skipping.
        private static string Tempo(double speed)
        {
            string filters = "";
            while (speed > 2) { filters += ",atempo=2"; speed /= 2; }
            while (speed < .5) { filters += ",atempo=0.5"; speed *= 2; }
            return filters + ",atempo=" + Seconds(speed);
        }

        public void Run(string source, string destination, double startSeconds, double endSeconds,
                        Action<int> progress, double speed = 1)
        {
            string temp = null;
            EncoderChoice.BeginExport();
            try
            {
                CheckCancelled();
                if (!(startSeconds >= 0 && endSeconds > startSeconds) || Double.IsInfinity(endSeconds))
                    throw new InvalidDataException("Конец клипа должен быть позже начала.");
                string src = LocalPath(source), dst = LocalPath(destination);
                string format = Demuxer(src);
                if (!File.Exists(src)) throw new InvalidDataException("Не найден исходный файл.");
                if (!String.Equals(Path.GetExtension(dst), ".mp4", StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("Укажите расширение .mp4 для нового клипа.");
                if (File.Exists(dst) || Directory.Exists(dst))
                    throw new InvalidDataException("Такое имя уже занято. Выберите другое имя клипа.");
                string folder = Path.GetDirectoryName(dst);
                if (!Directory.Exists(folder)) throw new InvalidDataException("Папка для экспорта не найдена.");
                string exe = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "ffmpeg.exe");
                if (!File.Exists(exe)) throw new InvalidDataException("Не найден ffmpeg.exe рядом с программой.");
                string unique = Path.Combine(folder, ".sc-" + Guid.NewGuid().ToString("N") + ".mp4");
                if (File.Exists(unique)) throw new IOException();
                temp = unique;
                if (!(speed >= .25 && speed <= 8))
                    throw new InvalidDataException("Скорость должна быть от 0,25 до 8.");
                double inputLength = endSeconds - startSeconds;
                double length = speed == 1 ? inputLength : Math.Max(1.0/30, inputLength/speed);

                // Input seeking decodes from the previous sync point and discards
                // frames before the requested timestamp. The output duration is relative.
                string prefix = "-nostdin -hide_banner -loglevel error -n -nostats -progress pipe:1 -filter_threads 1 -threads 2" +
                    " -protocol_whitelist file -f " + format + " -ss " + Seconds(startSeconds) +
                    " -accurate_seek -i \"" + src + "\" -t " + Seconds(length) +
                    " -map 0:V:0 -map 0:a:0? -map_metadata -1 -map_chapters -1";
                string suffix = " -fps_mode passthrough -c:a aac -b:a 192k -ar 48000 -ac 2" +
                    " -movflags +faststart -f mp4 \"" + temp + "\"";
                string timing = "setpts=PTS-STARTPTS";
                if (speed != 1)
                {
                    // Cut on the source timeline before retiming. Pad only inside the output limit.
                    timing = "trim=end=" + Seconds(inputLength) + ",settb=AVTB,setpts=(PTS-STARTPTS)/" +
                        Seconds(speed) + ",tpad=stop_mode=clone:stop_duration=0.25,fps=30";
                    suffix = " -af atrim=end=" + Seconds(inputLength) +
                        ",aresample=async=1:first_pts=0,apad=pad_dur=0.1" + Tempo(speed) +
                        ",apad=whole_dur=" + Seconds(length) + ",atrim=end=" + Seconds(length) + suffix;
                }
                string id = EncoderChoice.Select(true);
                CheckCancelled();
                if (!TryExport(exe, prefix+EncoderChoice.ExportArgs(id,timing)+suffix, temp, length, progress))
                {
                    // Hardware may be busy since the probe, or reject a particular resolution.
                    CheckCancelled();
                    File.Delete(temp);
                    EncoderChoice.Invalidate();
                    id=EncoderChoice.SoftwareExport(id);
                    if (!TryExport(exe,prefix+EncoderChoice.ExportArgs(id,timing)+suffix,temp,length,progress))
                        throw new InvalidDataException("Не удалось создать клип. Проверьте видеокодек и доступ к файлу.");
                }
                lock (gate)
                {
                    CheckCancelled();
                    // Same volume, no replacement, even if a different writer won the race.
                    File.Move(temp, dst);
                    committed = true;
                    temp = null;
                }
            }
            catch (OperationCanceledException) { throw; }
            catch (InvalidDataException) { CheckCancelled(); throw; }
            catch (Exception ex)
            {
                CheckCancelled();
                throw new IOException("Не удалось сохранить клип. Проверьте путь, имя и доступ к папке.", ex);
            }
            finally
            {
                EncoderChoice.EndExport();
                if (temp != null) try { File.Delete(temp); } catch { }
            }
            if (progress != null) progress(100);
        }

        private bool TryExport(string exe, string args, string temp, double length, Action<int> progress)
        {
                var errors = new StringBuilder();
                using (var p = new Process())
                {
                    p.StartInfo = new ProcessStartInfo(exe, args)
                    {
                        UseShellExecute = false, CreateNoWindow = true,
                        RedirectStandardOutput = true, RedirectStandardError = true
                    };
                    p.ErrorDataReceived += delegate(object sender, DataReceivedEventArgs e)
                    {
                        if (e.Data != null && errors.Length < 4000) errors.AppendLine(e.Data);
                    };
                    if (progress != null) progress(0);
                    lock (gate)
                    {
                        CheckCancelled();
                        p.Start();
                        active = p;
                    }
                    try
                    {
                        try { p.PriorityClass = ProcessPriorityClass.BelowNormal; } catch { }
                        p.BeginErrorReadLine();
                        int last = 0;
                        bool hasVideo = false;
                        string line;
                        while ((line = p.StandardOutput.ReadLine()) != null)
                        {
                            CheckCancelled();
                            long value;
                            if (line.StartsWith("frame=", StringComparison.Ordinal) &&
                                Int64.TryParse(line.Substring(6), NumberStyles.Integer, Inv, out value) && value > 0)
                                hasVideo = true;
                            if (line.StartsWith("out_time_us=", StringComparison.Ordinal) &&
                                Int64.TryParse(line.Substring(12), NumberStyles.Integer, Inv, out value))
                            {
                                int percent = (int)Math.Min(99.0, value / (10000.0 * length));
                                if (percent > last && progress != null) progress(percent);
                                last = Math.Max(last, percent);
                            }
                        }
                        p.WaitForExit();
                        CheckCancelled();
                        if (p.ExitCode != 0)
                        {
                            string message = errors.ToString().ToLowerInvariant();
                            if (message.Contains("no space left")) throw new InvalidDataException("Недостаточно места для клипа.");
                            if (message.Contains("permission denied")) throw new InvalidDataException("Нет доступа к файлу.");
                            return false;
                        }
                        if (!hasVideo || !File.Exists(temp) || new FileInfo(temp).Length == 0)
                            throw new InvalidDataException("В выбранном интервале нет кадров.");
                        return true;
                    }
                    finally
                    {
                        lock (gate) active = null;
                        Kill(p);
                        try { p.WaitForExit(3000); } catch { }
                    }
                }
        }
    }
}

