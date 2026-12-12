using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;

public sealed class Scene
{
    public string Narration { get; set; }
    public string Media { get; set; }
    public string Arabic { get; set; }
    public string German { get; set; }
    public string Prompt { get; set; }
    public bool Wan { get; set; }
    public string English { get; set; }
    public int Seconds { get; set; }
    public string Characters { get; set; }
}

public sealed class Project
{
    public string Title { get; set; }
    public string Description { get; set; }
    public string Language { get; set; }
    public string SourceLanguage { get; set; }
    public string MusicPath { get; set; }
    public string Style { get; set; }
    public string CustomStyle { get; set; }
    public int Duration { get; set; }
    public int Resolution { get; set; }
    public int Fps { get; set; }
    public string Aspect { get; set; }
    public bool Interpolate { get; set; }
    public bool Upscale { get; set; }
    public bool GenerateArt { get; set; }
    public int ThermalLimit { get; set; }
    public decimal ElectricityPrice { get; set; }
    public List<FilmCharacter> Library { get; set; }
    public List<Scene> Scenes { get; set; }
}

internal static class Production
{
    internal static readonly string Root = Directory.GetParent(AppDomain.CurrentDomain.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar)).FullName;
    internal static readonly JavaScriptSerializer Json = new JavaScriptSerializer();
    private static readonly UTF8Encoding Utf8 = new UTF8Encoding(false);
    internal static readonly Dictionary<string, string> Styles = new Dictionary<string, string> {
        { "Cinematic landscape", "cinematic realism, detailed film still, atmospheric lighting, restrained color grading" },
        { "Photorealistic", "photorealistic photography, physically plausible material and light" },
        { "Cinema lighting", "cinematic frame, motivated lighting, foreground and background depth" },
        { "Documentary", "documentary cinematography, candid framing, natural light and muted colors" },
        { "Anime palette", "hand-drawn anime, detailed painted background" },
        { "2D cartoon", "flat graphic colors, hand-drawn outlines, cel animation illustration" },
        { "3D cartoon palette", "stylized 3D animated film, soft lighting, expressive shapes" },
        { "3D animation", "rendered 3D environment, volumetric light, detailed surfaces" },
        { "Children's animation", "friendly shapes, bright clean colors, soft lighting" },
        { "Fantasy", "fantasy illustration, atmospheric perspective, golden light" },
        { "Dark fantasy", "dark fantasy illustration, dense haze, deep burgundy and slate palette" },
        { "Science fiction", "grounded science fiction, cool metal, directional practical lighting" },
        { "Cyberpunk", "rain-slick streets, magenta and cyan neon, deep black shadows" },
        { "Horror", "low-key lighting, unsettling silhouettes, carefully framed negative space" },
        { "Historical", "period-appropriate production design, muted natural dyes, warm practical light" },
        { "Adventure", "wide establishing shot, vivid terrain, dramatic sunlight" },
        { "Action", "dynamic composition, diagonal framing, bright directional light" },
        { "Comedy", "bright high-key light, expressive staging, readable composition" },
        { "Educational", "clear subject isolation, legible composition, neutral lighting" },
        { "Pixel art", "pixel art, deliberate pixel clusters, limited palette, crisp sprite edges" },
        { "Comic book", "graphic novel illustration, ink outlines, bold color blocks" },
        { "Watercolor", "watercolor on grainy paper, translucent pigment washes and softened edges" },
        { "Stop motion", "stop-motion miniature set, handmade textures, practical lights" },
        { "Custom", "" }
    };

    [StructLayout(LayoutKind.Sequential)]
    private struct MemoryStatus
    {
        internal uint Length, Load;
        internal ulong Total, Available, TotalPage, AvailablePage, TotalVirtual, AvailableVirtual, AvailableExtended;
    }

    [DllImport("kernel32.dll")]
    private static extern bool GlobalMemoryStatusEx(ref MemoryStatus status);

    [DllImport("kernel32.dll")]
    private static extern bool GetSystemTimes(out ulong idle, out ulong kernel, out ulong user);

    private static string MemorySample()
    {
        var status = new MemoryStatus { Length = (uint)Marshal.SizeOf(typeof(MemoryStatus)) };
        if (!GlobalMemoryStatusEx(ref status)) return "";
        return "  RAM used " + ((status.Total - status.Available) / 1073741824.0).ToString("F2") + " GiB";
    }

    internal static string Tool(string name)
    {
        string file = name + ".exe";
        string path = Path.Combine(Root, "dependencies");
        if (Directory.Exists(path))
        {
            string first = Directory.GetFiles(path, file, SearchOption.AllDirectories)
                .FirstOrDefault(candidate => new FileInfo(candidate).Length > 4096);
            if (first != null) return first;
        }
        foreach (string dir in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(';'))
        {
            if (String.IsNullOrWhiteSpace(dir)) continue;
            string candidate = Path.Combine(dir.Trim('"'), file);
            if (File.Exists(candidate)) return candidate;
        }
        throw new FileNotFoundException(name + " is missing. Place its Windows binaries in the dependencies folder.");
    }

    private static string Quote(string value)
    {
        return "\"" + System.Text.RegularExpressions.Regex.Replace(value, "(\\\\*)(\"|$)", m =>
            new string('\\', m.Groups[1].Length * 2 + (m.Groups[2].Length == 0 ? 0 : 1)) + m.Groups[2].Value) + "\"";
    }

    private sealed class ThermalPauseException : Exception { }

    internal static string Run(string exe, IEnumerable<string> args, string dir, CancellationToken token,
        int temperatureLimit = 0, Action<string> sample = null, bool includeErrors = true)
    {
        var start = new ProcessStartInfo(exe, String.Join(" ", args.Select(Quote))) {
            WorkingDirectory = dir, UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardError = true, RedirectStandardOutput = true,
            StandardErrorEncoding = Utf8, StandardOutputEncoding = Utf8
        };
        token.ThrowIfCancellationRequested();
        using (var process = Process.Start(start))
        {
            var output = process.StandardOutput.ReadToEndAsync();
            var errors = process.StandardError.ReadToEndAsync();
            var elapsed = Stopwatch.StartNew();
            long nextSample = 0;
            while (!process.WaitForExit(200))
            {
                if (token.IsCancellationRequested)
                {
                    Stop(process);
                    token.ThrowIfCancellationRequested();
                }
                if (temperatureLimit == 0 || elapsed.ElapsedMilliseconds < nextSample) continue;
                nextSample = elapsed.ElapsedMilliseconds + 1000;
                string reading = TryHardware(token);
                if (reading.Length == 0) continue;
                if (sample != null) sample("During " + Path.GetFileNameWithoutExtension(exe) + "  " + reading + MemorySample());
                if (IsHot(reading, temperatureLimit))
                {
                    Stop(process);
                    throw new ThermalPauseException();
                }
            }
            if (process.ExitCode != 0) throw new InvalidOperationException(Path.GetFileName(exe) + " failed. " + errors.Result.Trim());
            return includeErrors ? output.Result + errors.Result : output.Result;
        }
    }

    private static void Stop(Process process)
    {
        try { process.Kill(); } catch (InvalidOperationException) { }
        process.WaitForExit();
    }

    private static string RunGpu(string exe, IEnumerable<string> args, string dir, int limit,
        Action<string> status, Action<string> sample, CancellationToken token)
    {
        // A thermally interrupted tool is restarted from the caller's last completed scene.
        WaitForHardware(limit, status, token);
        try { return Run(exe, args, dir, token, limit, sample); }
        catch (ThermalPauseException)
        {
            WaitForHardware(limit - 4, status, token);
            throw new InvalidOperationException("GPU temperature interrupted the current scene. Generate again to resume from completed scenes.");
        }
    }

    internal static string Hardware(CancellationToken token)
    {
        return Run(Tool("nvidia-smi"), new[] { "--query-gpu=temperature.gpu,utilization.gpu,memory.used,memory.total,power.draw",
            "--format=csv,noheader,nounits" }, Root, token).Trim();
    }

    internal static string HardwareOverview()
    {
        ulong idleBefore, kernelBefore, userBefore, idleAfter, kernelAfter, userAfter;
        var overview = new StringBuilder();
        using (var processor = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\CentralProcessor\0"))
            if (processor != null) overview.AppendLine(Convert.ToString(processor.GetValue("ProcessorNameString")));
        if (GetSystemTimes(out idleBefore, out kernelBefore, out userBefore))
        {
            Thread.Sleep(200);
            if (GetSystemTimes(out idleAfter, out kernelAfter, out userAfter))
            {
                ulong total = kernelAfter - kernelBefore + userAfter - userBefore;
                if (total > 0) overview.AppendLine("CPU load  " + (100 * (1 - (idleAfter - idleBefore) / (double)total)).ToString("F0") + "%");
            }
        }
        var memory = new MemoryStatus { Length = (uint)Marshal.SizeOf(typeof(MemoryStatus)) };
        if (GlobalMemoryStatusEx(ref memory))
            overview.AppendLine("RAM available  " + (memory.Available / 1073741824.0).ToString("F2") + " of " +
                (memory.Total / 1073741824.0).ToString("F2") + " GiB");
        overview.AppendLine("Workspace disk free  " + (new DriveInfo(Path.GetPathRoot(Root)).AvailableFreeSpace / 1073741824.0).ToString("F2") + " GiB");
        string gpu = TryHardware(CancellationToken.None);
        if (gpu.Length != 0) overview.AppendLine("\nGPU °C, utilization %, VRAM used MiB, total VRAM MiB, power W\n" + gpu);
        return overview.ToString().Trim();
    }

    internal static TimeSpan Estimate(Project project)
    {
        int[] lengths = SceneLengths(project);
        double pixels = Math.Pow(project.Resolution / 1080.0, 2) * project.Fps / 24;
        double seconds = 2 + project.Duration * (0.18 + 0.13 * pixels);
        for (int i = 0; i < project.Scenes.Count; i++)
        {
            var scene = project.Scenes[i];
            bool still = String.IsNullOrWhiteSpace(scene.Media) || IsStill(scene.Media);
            if (scene.Wan) seconds += 170;
            else if (project.GenerateArt && String.IsNullOrWhiteSpace(scene.Media)) seconds += 11;
            if (project.Interpolate) seconds += lengths[i] * 0.45;
            if (project.Upscale && still && !scene.Wan) seconds += 8;
        }
        return TimeSpan.FromSeconds(seconds);
    }

    private static string TryHardware(CancellationToken token)
    {
        try { return Hardware(token); }
        catch (FileNotFoundException) { return ""; }
        catch (InvalidOperationException) { return ""; }
        catch (OperationCanceledException) { return ""; }
    }

    private static bool IsHot(string sample, int limit)
    {
        int temperature;
        return Int32.TryParse(sample.Split(',')[0], out temperature) && temperature >= limit;
    }

    private static void WaitForHardware(int limit, Action<string> status, CancellationToken token)
    {
        while (true)
        {
            token.ThrowIfCancellationRequested();
            string sample = TryHardware(token);
            if (!IsHot(sample, limit)) return;
            status("Waiting for the GPU to cool (" + sample.Split(',')[0] + " °C)");
            if (token.WaitHandle.WaitOne(3000)) token.ThrowIfCancellationRequested();
        }
    }

    internal static void Save(Project project, string path)
    {
        SaveJson(project, path);
    }

    internal static void SaveJson(object value, string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        string temporary = path + ".tmp";
        File.WriteAllText(temporary, Json.Serialize(value), Utf8);
        if (File.Exists(path)) File.Replace(temporary, path, path + ".bak");
        else File.Move(temporary, path);
    }

    private static string Number(double value) { return value.ToString("0.######", CultureInfo.InvariantCulture); }
    private static string Hash(string value)
    {
        using (var sha = SHA256.Create())
            return BitConverter.ToString(sha.ComputeHash(Utf8.GetBytes(value))).Replace("-", "");
    }

    private static void Ffmpeg(string ffmpeg, string dir, CancellationToken token, params string[] args)
    {
        var options = new List<string> { "-nostdin", "-hide_banner", "-loglevel", "error", "-y", "-filter_threads", "2" };
        for (int i = 0; i < args.Length; i++)
        {
            string arg = args[i];
            if (arg == "-i") options.AddRange(new[] { "-protocol_whitelist", "file,pipe" });
            if (i == args.Length - 1 && !Path.IsPathRooted(arg)) arg = Path.Combine(dir, arg);
            options.Add(arg);
        }
        Run(ffmpeg, options, dir, token);
    }

    private static string LocalMedia(string value)
    {
        string path = Path.GetFullPath(value);
        string root = Path.GetPathRoot(path);
        if (root.StartsWith("\\\\", StringComparison.Ordinal) || new DriveInfo(root).DriveType == DriveType.Network)
            throw new ArgumentException("Choose media on a local disk.");
        if (!File.Exists(path)) throw new FileNotFoundException("The selected media file is missing.", path);
        return path;
    }

    internal static string Render(Project project, string dir, Action<string> status, CancellationToken token)
    {
        if (project.Scenes == null || project.Scenes.Count == 0 || project.Scenes.Count > project.Duration ||
            project.Duration < 15 || project.Duration > 1800 || !new[] { 480, 720, 1080, 1440, 2160 }.Contains(project.Resolution) ||
            !new[] { 24, 25, 30, 60 }.Contains(project.Fps) || project.ThermalLimit < 45 || project.ThermalLimit > 95)
            throw new ArgumentException("Check the project settings and allow at least one second per scene.");
        Directory.CreateDirectory(dir);
        using (var rendering = new Mutex(false, "Local\\PrivateFilmStudioRender"))
        {
            status("Waiting for the local render queue");
            try
            {
                if (WaitHandle.WaitAny(new WaitHandle[] { token.WaitHandle, rendering }) == 0)
                    token.ThrowIfCancellationRequested();
            }
            catch (AbandonedMutexException) { }
            try
            {
                using (File.Open(Path.Combine(dir, "render.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None))
                    return RenderLocked(project, dir, status, token);
            }
            finally { rendering.ReleaseMutex(); }
        }
    }

    private static int[] SceneLengths(Project project)
    {
        int manual = project.Scenes.Sum(scene => scene.Seconds);
        int automatic = project.Scenes.Count(scene => scene.Seconds == 0);
        int available = project.Duration - manual;
        if (project.Scenes.Any(scene => scene.Seconds < 0 || scene.Seconds > 1800) ||
            (automatic == 0 ? available != 0 : available < automatic))
            throw new ArgumentException("Scene times must fit the project duration. Leave a time blank to share the remaining seconds.");
        int index = 0;
        return project.Scenes.Select(scene => scene.Seconds != 0 ? scene.Seconds :
            available * ++index / automatic - available * (index - 1) / automatic).ToArray();
    }

    private static string RenderLocked(Project project, string dir, Action<string> status, CancellationToken token)
    {
        string ffmpeg = Tool("ffmpeg");
        string probe = Tool("ffprobe");
        string aspect = project.Aspect ?? "16:9";
        if (!new[] { "16:9", "9:16", "1:1", "4:5", "21:9" }.Contains(aspect))
            throw new ArgumentException("Choose a supported aspect ratio.");
        string[] ratio = aspect.Split(':');
        int width = (project.Resolution * Int32.Parse(ratio[0]) / Int32.Parse(ratio[1])) & ~1;
        string size = width + "x" + project.Resolution;
        int[] lengths = SceneLengths(project);
        if (project.Interpolate && lengths.Any(seconds => seconds > 30))
            throw new ArgumentException("RIFE supports scene lengths up to 30 seconds in this build. Add scenes or turn off interpolation.");
        var total = Stopwatch.StartNew();
        var report = new StringBuilder("Local render report\r\n");
        var arabic = new List<string>();
        var german = new List<string>();
        var english = new List<string>();
        var native = new List<string>();
        var concat = new StringBuilder();
        var samples = new List<string>();
        var seenVisuals = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var readings = new List<double>();
        Action<string> record = reading =>
        {
            samples.Add(reading);
            string[] fields = reading.Split(',');
            double watts;
            if (fields.Length >= 5 && Double.TryParse(fields[4].Trim().Split(' ')[0],
                NumberStyles.Float, CultureInfo.InvariantCulture, out watts)) readings.Add(watts);
        };
        string model = "";
        if (project.GenerateArt && project.Scenes.Any(scene => !scene.Wan && String.IsNullOrWhiteSpace(scene.Media)))
        {
            model = Path.Combine(Root, "dependencies", "sd", "sd15-q4.gguf");
            if (!File.Exists(model) || new FileInfo(model).Length < 1000000000)
                throw new FileNotFoundException("The Stable Diffusion 1.5 checkpoint is missing from dependencies\\sd.");
        }
        string[] wanFiles = { "vace-q5.gguf", "umt5-q4.gguf", "wan-vae.safetensors" };
        string wanDir = Path.Combine(Root, "dependencies", "wan");
        string[] wan = wanFiles.Select(file => Path.Combine(wanDir, file)).ToArray();
        if (project.Scenes.Any(scene => scene.Wan) && wan.Any(file => !File.Exists(file)))
            throw new FileNotFoundException("Wan motion requires the three local model files in dependencies\\wan.");
        int from = 0;
        for (int i = 0; i < project.Scenes.Count; i++)
        {
            token.ThrowIfCancellationRequested();
            WaitForHardware(project.ThermalLimit, status, token);
            var timer = Stopwatch.StartNew();
            var scene = project.Scenes[i];
            int seconds = lengths[i];
            int to = from + seconds;
            string name = "scene-" + (i + 1).ToString("00");
            FilmCharacter[] people = ResolveCharacters(project.Library, scene.Characters);
            string reference = scene.Media;
            if (scene.Wan && String.IsNullOrWhiteSpace(reference))
                reference = people.Select(person => person.Reference).FirstOrDefault(path => !String.IsNullOrWhiteSpace(path));
            string media = String.IsNullOrWhiteSpace(reference) ? "" : LocalMedia(reference);
            string original = project.SourceLanguage ?? project.Language;
            string narration = project.Language == original ? scene.Narration :
                Subtitle(scene, project.Language, original);
            if (project.Language != original && String.IsNullOrWhiteSpace(narration) && !String.IsNullOrWhiteSpace(scene.Narration))
                throw new ArgumentException("Scene " + (i + 1) + " is missing " + project.Language + " dialogue. Translate subtitles before dubbing.");
            string prompt = String.IsNullOrWhiteSpace(scene.Prompt) ? scene.Narration : scene.Prompt;
            if (String.IsNullOrWhiteSpace(prompt)) prompt = project.Title;
            foreach (var person in people)
                prompt += ". " + person.Name + ": " + person.Appearance + ". " + person.Personality;
            string voice = people.Select(person => person.Voice).FirstOrDefault(preference => preference == "Male" || preference == "Female");
            bool generate = media.Length == 0 && model.Length != 0 && !scene.Wan;
            string source = scene.Wan ? "Wan VACE 1.3B Q5_K_M motion" + (media.Length > 0 ? ", reference " + media : "") :
                media.Length == 0 ? (generate ? "Stable Diffusion 1.5 Q4_0 artwork" : "procedural artwork") : media;
            if (media.Length > 0 && !scene.Wan && !seenVisuals.Add(media))
                report.AppendLine("Review repeated source in scene " + (i + 1) + "  " + media);
            if (scene.Wan && media.Length > 0 && !IsStill(media))
                throw new ArgumentException("Wan motion accepts a still image as a visual reference. Turn off Wan motion to import a video clip.");
            string inputIdentity = media.Length == 0 ? "" : File.GetLastWriteTimeUtc(media).Ticks + "/" + new FileInfo(media).Length;
            string artworkKey = generate ? Hash("sd15-r2|" + prompt +
                "|" + project.Style + "|" + i + "|" + File.GetLastWriteTimeUtc(model).Ticks) : "";
            string motionKey = scene.Wan ? Hash("wan-r2|" + prompt + "|" +
                project.Style + "|" + i + "|" + media + "|" + inputIdentity + "|" + String.Join(",", wan.Select(file => File.GetLastWriteTimeUtc(file).Ticks))) : "";
            if (!String.IsNullOrWhiteSpace(project.CustomStyle))
            {
                if (artworkKey.Length != 0) artworkKey = Hash(artworkKey + "|" + project.CustomStyle);
                if (motionKey.Length != 0) motionKey = Hash(motionKey + "|" + project.CustomStyle);
            }
            string visualKey = Hash("visual-r3|" + prompt + "|" + media + "|" + inputIdentity + "|" + i + "|" + project.Style +
                "|" + size + "|" + project.Fps + "|" + seconds + "|" + project.Interpolate + "|" + project.Upscale + "|" + artworkKey + "|" + motionKey);
            string key = Hash(visualKey + "|" + project.Language + "|" + narration + "|" + voice + "|" + !String.IsNullOrWhiteSpace(project.MusicPath));
            string checkpoint = Path.Combine(dir, name + ".key");
            bool cached = File.Exists(Path.Combine(dir, name + ".mkv")) && File.Exists(checkpoint) && File.ReadAllText(checkpoint) == key;
            status((cached ? "Reusing" : "Rendering") + " scene " + (i + 1) + " of " + project.Scenes.Count);
            if (!cached)
            {
                if (File.Exists(checkpoint)) File.Delete(checkpoint);
                if (scene.Wan)
                {
                    string clip = Path.Combine(dir, name + "-wan-" + motionKey.Substring(0, 16) + ".webm");
                    if (!File.Exists(clip))
                    {
                        status("Generating Wan motion for scene " + (i + 1));
                        GenerateMotion(project, wan, clip, media, prompt, i, status, record, token);
                    }
                    media = clip;
                }
                if (generate)
                {
                    string imageName = name + "-ai-" + artworkKey.Substring(0, 16) + ".png";
                    media = Path.Combine(dir, imageName);
                    if (!File.Exists(media))
                    {
                        status("Generating AI artwork for scene " + (i + 1));
                        GenerateArtwork(project, model, dir, media, prompt, i, status, record, token);
                        WaitForHardware(project.ThermalLimit, status, token);
                    }
                }
                RenderScene(project, dir, name, visualKey.Substring(0, 16), i, seconds, size, narration, voice, prompt, media, generate || scene.Wan,
                    scene.Wan ? Math.Min(2.0, Math.Max(1, seconds / 2.75)) : 1, ffmpeg, probe,
                    status, record, token);
                File.WriteAllText(checkpoint, key, Utf8);
            }
            concat.Append("file '").Append(name).Append(".mkv'\n");
            concat.Append("duration ").Append(seconds).Append('\n');
            Cue(native, from, to, narration);
            if (project.Language != "Arabic") Cue(arabic, from, to, Subtitle(scene, "Arabic", original));
            if (project.Language != "German") Cue(german, from, to, Subtitle(scene, "German", original));
            if (project.Language != "English") Cue(english, from, to, Subtitle(scene, "English", original));
            from = to;
            report.AppendLine(name + "  " + (cached ? "checkpoint" : timer.Elapsed.TotalSeconds.ToString("F2") + " s") + "  " + source);
            string reading = TryHardware(token);
            if (reading.Length != 0) record(reading + MemorySample());
        }
        WaitForHardware(project.ThermalLimit, status, token);
        status("Assembling and checking export");
        File.WriteAllText(Path.Combine(dir, "scene-list.txt"), concat.ToString(), Utf8);
        var mux = new List<string> { "-f", "concat", "-safe", "1", "-i", "scene-list.txt" };
        var mapping = new List<string> { "-map", "0:v", "-map", "0:a" };
        int track = 0;
        AddSubtitle(dir, "narration", project.Language == "Arabic" ? "ara" : project.Language == "German" ? "deu" : "eng", native, mux, mapping, ref track);
        AddSubtitle(dir, "arabic", "ara", arabic, mux, mapping, ref track);
        AddSubtitle(dir, "german", "deu", german, mux, mapping, ref track);
        AddSubtitle(dir, "english", "eng", english, mux, mapping, ref track);
        if (!String.IsNullOrWhiteSpace(project.MusicPath))
        {
            mux.AddRange(new[] { "-stream_loop", "-1", "-i", LocalMedia(project.MusicPath) });
            mux.AddRange(new[] { "-filter_complex", "[0:a]asplit[voice][side];[" + (track + 1) +
                ":a]aformat=channel_layouts=mono,volume=0.16[bed];[bed][side]sidechaincompress=threshold=0.03:ratio=8[ducked];" +
                "[voice][ducked]amix=inputs=2:duration=first:normalize=0,alimiter=limit=0.7:level=false[audio]" });
            mapping[3] = "[audio]";
            report.AppendLine("Imported music: " + project.MusicPath + ". Rights depend on the imported file.");
        }
        mux.AddRange(mapping);
        mux.AddRange(new[] { "-t", project.Duration.ToString(), "-c:v", "copy", "-c:a", "aac", "-b:a", "160k", "-c:s", "mov_text",
            "-metadata", "title=" + project.Title, "-movflags", "+faststart", "export.partial.mp4" });
        Ffmpeg(ffmpeg, dir, token, mux.ToArray());
        Ffmpeg(ffmpeg, dir, token, "-i", "scene-01.mkv", "-frames:v", "1", "-vf",
            "scale=1280:720:force_original_aspect_ratio=decrease,pad=1280:720:(ow-iw)/2:(oh-ih)/2", "thumbnail-frame.png");
        Cover(Path.Combine(dir, "thumbnail-frame.png"), Path.Combine(dir, "thumbnail.jpg"), project.Title);
        string audit = Run(ffmpeg, new[] { "-nostdin", "-hide_banner", "-v", "info", "-xerror", "-i", "export.partial.mp4",
            "-map", "0:v", "-map", "0:a", "-vf", "blackdetect=d=0.5", "-af", "volumedetect", "-f", "null", "-" }, dir, token);
        string metadata = Run(probe, new[] { "-v", "error", "-show_streams", "-show_format", "-of", "json", "export.partial.mp4" }, dir, token);
        File.WriteAllText(Path.Combine(dir, "metadata.json"), metadata.Replace("export.partial.mp4", "export.mp4"), Utf8);
        report.AppendLine("Output " + size + " at " + project.Fps + " FPS. Export dimensions can exceed source dimensions.");
        if (project.Interpolate) report.AppendLine("Motion interpolation: RIFE v4.6 run on frames up to 640 pixels per side.");
        if (project.Upscale) report.AppendLine("Still-image upscaling: Real-ESRGAN x4 models. Imported video frames use FFmpeg scaling.");
        report.AppendLine("Production seconds " + total.Elapsed.TotalSeconds.ToString("F2"));
        if (readings.Count > 0)
        {
            double energy = readings.Average() * total.Elapsed.TotalSeconds / 3600000;
            report.AppendLine("Estimated GPU-only energy from average sampled board power: " + Number(energy) + " kWh");
            if (project.ElectricityPrice > 0)
                report.AppendLine("Estimated GPU electricity cost: EUR " + Number(energy * (double)project.ElectricityPrice));
        }
        report.AppendLine("GPU samples during model steps and after each scene (°C, %, MiB used, MiB total, W)");
        foreach (string sample in samples) report.AppendLine(sample);
        report.AppendLine("Export video and audio completed a full decode.");
        if (!audit.Contains("black_start")) report.AppendLine("No black segment met the 0.5-second detection threshold.");
        foreach (string line in audit.Split('\n').Where(l => l.Contains("black_start") || l.Contains("max_volume"))) report.AppendLine(line.Trim());
        if (model.Length != 0) report.AppendLine("AI stills: Stable Diffusion 1.5 Q4_0, native 640x384. Weight license: CreativeML Open RAIL-M.");
        if (project.Scenes.Any(scene => scene.Wan))
            report.AppendLine("Wan motion: native 320x192, 33 frames at 12 FPS, Apache-2.0 weights. Longer shots can play up to twice as slowly and hold the final frame.");
        report.AppendLine("Asset provenance: synthesized score and effects, Windows SAPI or eSpeak NG voice, and visual sources identified above.");
        File.WriteAllText(Path.Combine(dir, "quality.txt"), report.ToString(), Utf8);
        File.WriteAllText(Path.Combine(dir, "video-details.txt"),
            project.Title + Environment.NewLine + Environment.NewLine + (project.Description ?? "") + Environment.NewLine, Utf8);
        string partial = Path.Combine(dir, "export.partial.mp4");
        string final = Path.Combine(dir, "export.mp4");
        foreach (string subtitle in new[] { "narration", "arabic", "german", "english" })
        {
            string srt = Path.Combine(dir, subtitle + ".srt");
            foreach (string extension in new[] { ".vtt", ".ass" })
            {
                string destination = Path.Combine(dir, subtitle + extension);
                if (File.Exists(srt)) Ffmpeg(ffmpeg, dir, token, "-i", srt, destination);
                else if (File.Exists(destination)) File.Delete(destination);
            }
        }
        if (File.Exists(final)) File.Replace(partial, final, null); else File.Move(partial, final);
        return final;
    }

    private static FilmCharacter[] ResolveCharacters(List<FilmCharacter> library, string source)
    {
        if (String.IsNullOrWhiteSpace(source)) return new FilmCharacter[0];
        var names = source.Split(',').Select(name => name.Trim()).Where(name => name.Length > 0);
        return names.Select(name =>
        {
            FilmCharacter person = (library ?? new List<FilmCharacter>()).FirstOrDefault(item =>
                String.Equals(name, item.Name, StringComparison.OrdinalIgnoreCase));
            if (person == null) throw new ArgumentException("Save " + name + " in your character library before assigning the scene.");
            return person;
        }).ToArray();
    }

    private static string Subtitle(Scene scene, string target, string original)
    {
        if (target == original) return scene.Narration;
        return target == "Arabic" ? scene.Arabic : target == "German" ? scene.German : scene.English;
    }

    private static void Cover(string frame, string output, string title)
    {
        using (var source = Image.FromFile(frame))
        using (var canvas = new Bitmap(1280, 720))
        using (var painter = Graphics.FromImage(canvas))
        using (var gradient = new LinearGradientBrush(new Point(0, 406), new Point(0, 721),
            Color.FromArgb(0, 2, 8, 17), Color.FromArgb(224, 2, 8, 17)))
        using (var lettering = new Font("Segoe UI Semibold", 55, FontStyle.Bold, GraphicsUnit.Pixel))
        using (var alignment = new StringFormat { LineAlignment = StringAlignment.Far, Trimming = StringTrimming.EllipsisCharacter })
        {
            painter.DrawImageUnscaled(source, 0, 0);
            painter.FillRectangle(gradient, 0, 407, 1280, 313);
            painter.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
            if ((title ?? "").Any(c => c >= '\u0600' && c <= '\u06ff')) alignment.FormatFlags |= StringFormatFlags.DirectionRightToLeft;
            painter.DrawString(title ?? "", lettering, Brushes.White, new RectangleF(66, 465, 1148, 195), alignment);
            canvas.Save(output, System.Drawing.Imaging.ImageFormat.Jpeg);
        }
    }

    private static string ArtDirection(Project project)
    {
        string suffix;
        if (!Styles.TryGetValue(project.Style ?? "", out suffix)) suffix = Styles["Cinematic landscape"];
        return (suffix.Length == 0 ? "" : ", " + suffix) +
            (String.IsNullOrWhiteSpace(project.CustomStyle) ? "" : ", " + project.CustomStyle);
    }

    private static void GenerateMotion(Project project, string[] models, string output, string reference, string prompt, int index,
        Action<string> status, Action<string> sample, CancellationToken token)
    {
        string tool = Tool("sd-cli");
        string temporary = Path.ChangeExtension(output, ".partial.webm");
        if (File.Exists(temporary)) File.Delete(temporary);
        var args = new List<string> { "-M", "vid_gen", "--backend", "te=cpu,diffusion=vulkan0,vae=vulkan0", "--auto-fit", "off",
            "--flash-attn", "off,diffusion=on", "--diffusion-model", models[0], "--t5xxl", models[1], "--vae", models[2],
            "-p", prompt + ArtDirection(project), "-n", "still frame, static, logo, watermark, subtitles, distorted anatomy",
            "-W", "320", "-H", "192", "--video-frames", "33", "--fps", "12", "--seed", (73214 + index).ToString(),
            "--steps", "16", "--cfg-scale", "5", "--flow-shift", "3", "--sampling-method", "euler",
            "--vae-tiling", "-o", Path.GetFileName(temporary) };
        string working = Path.GetDirectoryName(output);
        if (reference.Length != 0)
        {
            string normalized = Path.GetFileNameWithoutExtension(output) + "-reference.png";
            Ffmpeg(Tool("ffmpeg"), working, token, "-i", reference, "-frames:v", "1", "-vf",
                "scale=320:192:force_original_aspect_ratio=increase,crop=320:192", normalized);
            args.AddRange(new[] { "-i", normalized });
        }
        string log = RunGpu(tool, args, working, project.ThermalLimit, status, sample, token);
        File.WriteAllText(Path.ChangeExtension(output, ".log"), log, Utf8);
        if (!File.Exists(temporary) || new FileInfo(temporary).Length == 0)
            throw new InvalidOperationException("Wan produced no video. Check the scene log.");
        File.Move(temporary, output);
    }

    private static void GenerateArtwork(Project project, string model, string dir, string output,
        string prompt, int index, Action<string> status, Action<string> sample, CancellationToken token)
    {
        string tool = Tool("sd-cli");
        string temporary = Path.Combine(dir, Path.GetFileNameWithoutExtension(output) + ".partial.png");
        if (File.Exists(temporary)) File.Delete(temporary);
        string log = RunGpu(tool, new[] { "--backend", "vulkan0", "--auto-fit", "off", "--flash-attn", "off,diffusion=on",
            "-m", model, "-p", prompt + ArtDirection(project), "-n", "text, watermark, logo, blurred, deformed",
            "-W", "640", "-H", "384", "--steps", "12", "--seed", (73214 + index).ToString(), "-o", Path.GetFileName(temporary) },
            dir, project.ThermalLimit, status, sample, token);
        File.WriteAllText(Path.ChangeExtension(output, ".log"), log, Utf8);
        if (!File.Exists(temporary)) throw new InvalidOperationException("Stable Diffusion produced no image. Check the scene log.");
        using (var picture = Image.FromFile(temporary))
            if (picture.Width != 640 || picture.Height != 384) throw new InvalidOperationException("Unexpected Stable Diffusion output dimensions.");
        File.Move(temporary, output);
    }

    private static bool IsStill(string media)
    {
        return new[] { ".png", ".jpg", ".jpeg", ".bmp", ".webp" }.Contains(Path.GetExtension(media).ToLowerInvariant());
    }

    private static void RenderScene(Project project, string dir, string name, string visualKey, int index, int seconds, string size,
        string narration, string voiceChoice, string prompt, string media, bool fill, double stretch, string ffmpeg, string probe,
        Action<string> status, Action<string> sample, CancellationToken token)
    {
        bool still = media.Length == 0 || IsStill(media);
        if (media.Length == 0)
        {
            media = Path.Combine(dir, name + ".png");
            DrawScene(media, project.Style, index, prompt);
        }
        if (still && project.Upscale)
        {
            string esrgan = Tool("realesrgan-ncnn-vulkan");
            string output = Path.Combine(dir, name + "-upscaled-" + visualKey + ".png");
            string model = project.Style == "Anime palette" ? "realesrgan-x4plus-anime" : "realesrgan-x4plus";
            if (!File.Exists(output))
            {
                string temporary = Path.ChangeExtension(output, ".partial.png");
                if (File.Exists(temporary)) File.Delete(temporary);
                RunGpu(esrgan, new[] { "-i", media, "-o", temporary, "-n", model, "-s", "4", "-t", "256", "-f", "png" },
                    Path.GetDirectoryName(esrgan), project.ThermalLimit, status, sample, token);
                if (!File.Exists(temporary)) throw new InvalidOperationException("Real-ESRGAN produced no output.");
                File.Move(temporary, output);
            }
            media = output;
        }
        string[] dimensions = size.Split('x');
        string filter = SceneFilter(still, dimensions[0], dimensions[1], project.Fps, seconds, fill, stretch);
        if (project.Interpolate)
        {
            media = Interpolate(media, still, project, seconds, size, dir, name + "-" + visualKey, ffmpeg, fill, stretch, status, sample, token);
            filter = SceneFilter(false, dimensions[0], dimensions[1], project.Fps, seconds);
        }
        string voice = Path.Combine(dir, name + "-voice.wav");
        if (String.IsNullOrWhiteSpace(narration))
            Ffmpeg(ffmpeg, dir, token, "-f", "lavfi", "-i", "anullsrc=r=44100:cl=mono", "-t", "1", voice);
        else Speak(narration, project.Language, voiceChoice, voice, token);
        string music = Path.Combine(dir, name + "-score.wav");
        Score(music, seconds, index, !String.IsNullOrWhiteSpace(project.MusicPath), token);
        double voiceSeconds = Double.Parse(Run(probe, new[] { "-v", "error", "-show_entries", "format=duration",
            "-of", "default=noprint_wrappers=1:nokey=1", voice }, dir, token).Trim(), CultureInfo.InvariantCulture);
        double tempo = Math.Max(1, voiceSeconds / (seconds - 0.15));
        string voiceFilter = "";
        while (tempo > 2) { voiceFilter += "atempo=2,"; tempo /= 2; }
        Ffmpeg(ffmpeg, dir, token, "-i", media, "-i", voice, "-i", music, "-t", Number(seconds), "-vf", filter,
            "-filter_complex", "[1:a]" + voiceFilter + "atempo=" + Number(tempo) +
            ",aresample=44100,apad[v];[v][2:a]amix=inputs=2:duration=first:normalize=0,alimiter=limit=0.7:level=false[a]",
            "-map", "0:v:0", "-map", "[a]", "-c:v", "libx264", "-threads", "4", "-preset", "ultrafast", "-crf", "20",
            "-pix_fmt", "yuv420p", "-c:a", "pcm_s16le", "-ar", "44100", "-ac", "1", name + ".mkv");
    }

    private static string SceneFilter(bool still, string width, string height, double fps, int seconds, bool fill = false, double stretch = 1)
    {
        string fit = "scale=" + width + ":" + height + ":flags=lanczos:force_original_aspect_ratio=" +
            (fill ? "increase,crop=" + width + ":" + height : "decrease,pad=" + width + ":" + height + ":(ow-iw)/2:(oh-ih)/2") + ",setsar=1";
        int frames = (int)Math.Ceiling(seconds * fps);
        return still ? fit + ",zoompan=z='1+0.12*on/" + frames +
            "':x='iw/2-iw/zoom/2':y='ih/2-ih/zoom/2':d=" + frames + ":s=" + width + "x" + height + ":fps=" + Number(fps)
            : fit + ",setpts=" + Number(stretch) + "*PTS,fps=" + Number(fps) + ",tpad=stop_mode=clone:stop_duration=" + seconds;
    }

    private static string Interpolate(string source, bool still, Project project, int seconds, string size,
        string dir, string name, string ffmpeg, bool fill, double stretch, Action<string> status, Action<string> sample, CancellationToken token)
    {
        int fps = project.Fps;
        string rife = Tool("rife-ncnn-vulkan");
        string work = Path.Combine(dir, "rife-" + Guid.NewGuid().ToString("N"));
        string input = Path.Combine(work, "input");
        string output = Path.Combine(work, "output");
        string enhanced = Path.Combine(dir, name + "-motion.mkv");
        if (File.Exists(enhanced)) return enhanced;
        Directory.CreateDirectory(input);
        Directory.CreateDirectory(output);
        try
        {
            string[] dimensions = size.Split('x');
            double scale = 640.0 / dimensions.Max(d => Int32.Parse(d));
            string width = (((int)Math.Round(Int32.Parse(dimensions[0]) * scale / 2)) * 2).ToString();
            string height = (((int)Math.Round(Int32.Parse(dimensions[1]) * scale / 2)) * 2).ToString();
            Ffmpeg(ffmpeg, dir, token, "-i", source, "-an", "-t", seconds.ToString(),
                "-vf", SceneFilter(still, width, height, fps / 2.0, seconds, fill, stretch), "-start_number", "0",
                Path.Combine(input, "%08d.png"));
            int frames = fps * seconds;
            RunGpu(rife, new[] { "-i", input, "-o", output, "-n", frames.ToString(), "-f", "%08d.png",
                "-m", Path.Combine(Path.GetDirectoryName(rife), "rife-v4.6"), "-j", "2:1:2" },
                Path.GetDirectoryName(rife), project.ThermalLimit, status, sample, token);
            if (Directory.GetFiles(output, "*.png").Length != frames)
                throw new InvalidOperationException("RIFE produced an incomplete frame sequence.");
            string temporary = Path.ChangeExtension(enhanced, ".partial.mkv");
            Ffmpeg(ffmpeg, dir, token, "-framerate", fps.ToString(), "-start_number_range", "2",
                "-i", Path.Combine(output, "%08d.png"), "-c:v", "libx264", "-threads", "4",
                "-preset", "ultrafast", "-crf", "16", "-pix_fmt", "yuv420p", temporary);
            File.Move(temporary, enhanced);
            return enhanced;
        }
        finally
        {
            foreach (string folder in new[] { input, output })
            {
                foreach (string frame in Directory.GetFiles(folder, "*.png")) File.Delete(frame);
                Directory.Delete(folder);
            }
            Directory.Delete(work);
        }
    }

    private static void Cue(List<string> dest, int start, int end, string text)
    {
        if (String.IsNullOrWhiteSpace(text)) return;
        dest.Add((dest.Count + 1) + "\n" + TimeSpan.FromSeconds(start).ToString(@"hh\:mm\:ss") + ",000 --> " +
            TimeSpan.FromSeconds(end).ToString(@"hh\:mm\:ss") + ",000\n" + text.Trim().Replace("\r", "").Replace("\n", " ") + "\n");
    }

    private static void AddSubtitle(string dir, string name, string language, List<string> cues, List<string> mux, List<string> map, ref int track)
    {
        string filename = name + ".srt";
        string path = Path.Combine(dir, filename);
        if (cues.Count == 0)
        {
            if (File.Exists(path)) File.Delete(path);
            return;
        }
        File.WriteAllText(path, String.Join("\n", cues), Utf8);
        mux.AddRange(new[] { "-i", filename });
        map.AddRange(new[] { "-map", (track + 1) + ":s:0", "-metadata:s:s:" + track, "language=" + language });
        track++;
    }

    private static void Speak(string text, string language, string gender, string file, CancellationToken token)
    {
        if (SpeakWindows(text, language, gender, file)) return;
        string exe;
        try { exe = Tool("espeak-ng"); }
        catch (FileNotFoundException)
        {
            throw new InvalidOperationException("No offline Windows SAPI voice or eSpeak NG fallback is available for " + language + ".");
        }
        string dir = Path.GetDirectoryName(exe);
        string input = Path.ChangeExtension(file, ".txt");
        File.WriteAllText(input, text, Utf8);
        if (File.Exists(file)) File.Delete(file);
        string locale = language == "Arabic" ? "ar" : language == "German" ? "de" : "en-us";
        if (gender == "Male") locale += "+m2";
        if (gender == "Female") locale += "+f2";
        Run(exe, new[] { "--path=" + dir, "-b", "1", "-v", locale,
            "-w", Path.GetFileName(file), "-f", Path.GetFileName(input) }, Path.GetDirectoryName(file), token);
        if (!File.Exists(file)) throw new InvalidOperationException("eSpeak NG produced no narration.");
    }

    private static bool SpeakWindows(string text, string language, string gender, string file)
    {
        dynamic voice = Activator.CreateInstance(Type.GetTypeFromProgID("SAPI.SpVoice", true));
        dynamic stream = Activator.CreateInstance(Type.GetTypeFromProgID("SAPI.SpFileStream", true));
        int languageId = language == "Arabic" ? 1 : language == "German" ? 7 : 9;
        try
        {
            dynamic candidates = voice.GetVoices("", "");
            dynamic selected = null;
            for (int i = 0; i < (int)candidates.Count; i++)
            {
                dynamic candidate = candidates.Item(i);
                string lcid = ((string)candidate.GetAttribute("Language")).Split(';')[0];
                int id;
                if (!Int32.TryParse(lcid, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out id) || (id & 0x3ff) != languageId) continue;
                if (selected == null) selected = candidate;
                if (gender == null || String.Equals(gender, (string)candidate.GetAttribute("Gender"), StringComparison.OrdinalIgnoreCase))
                {
                    selected = candidate;
                    break;
                }
            }
            if (selected == null) return false;
            voice.Voice = selected;
            stream.Open(file, 3, false);
            try { voice.AudioOutputStream = stream; voice.Speak(text, 16); }
            finally { stream.Close(); }
            return true;
        }
        finally
        {
            System.Runtime.InteropServices.Marshal.FinalReleaseComObject(stream);
            System.Runtime.InteropServices.Marshal.FinalReleaseComObject(voice);
        }
    }

    private static void Score(string path, int seconds, int scene, bool effectsOnly, CancellationToken token)
    {
        const int rate = 22050;
        int count = seconds * rate;
        double root = new[] { 110.0, 130.81, 98.0, 146.83, 87.31, 110.0 }[scene % 6];
        using (var writer = new BinaryWriter(File.Create(path)))
        {
            writer.Write(Encoding.ASCII.GetBytes("RIFF")); writer.Write(36 + count * 2);
            writer.Write(Encoding.ASCII.GetBytes("WAVEfmt ")); writer.Write(16); writer.Write((short)1);
            writer.Write((short)1); writer.Write(rate); writer.Write(rate * 2); writer.Write((short)2);
            writer.Write((short)16); writer.Write(Encoding.ASCII.GetBytes("data")); writer.Write(count * 2);
            var random = new Random(scene);
            double wind = 0;
            for (int i = 0; i < count; i++)
            {
                if (i % rate == 0) token.ThrowIfCancellationRequested();
                double t = (double)i / rate;
                double fade = Math.Min(1, Math.Min(t * 2, (seconds - t) * 2));
                wind = 0.98 * wind + 0.02 * (random.NextDouble() * 2 - 1);
                double pad = effectsOnly ? 0 : 0.036 * Math.Sin(2 * Math.PI * root * t) + 0.019 * Math.Sin(3 * Math.PI * root * t);
                double bell = t < 2 ? 0.04 * Math.Exp(-3 * t) * Math.Sin(2 * Math.PI * root * 4 * t) : 0;
                writer.Write((short)(32767 * fade * (pad + bell + 0.14 * wind)));
            }
        }
    }

    private static void DrawScene(string path, string style, int scene, string text)
    {
        const int width = 1280, height = 720;
        var random = new Random(733 + scene * 67 + style.Sum(c => c) + (text ?? "").Sum(c => c));
        int horizon = 395 + random.Next(-40, 35);
        Color[] skies = { Color.FromArgb(8, 18, 38), Color.FromArgb(27, 21, 53), Color.FromArgb(7, 37, 51) };
        Color[] glows = { Color.FromArgb(233, 147, 89), Color.FromArgb(207, 114, 139), Color.FromArgb(111, 185, 183) };
        int palette = (scene + (style == "Anime palette" ? 1 : style == "3D cartoon palette" ? 2 : 0)) % 3;
        using (var canvas = new Bitmap(width, height))
        using (var painter = Graphics.FromImage(canvas))
        {
            painter.SmoothingMode = SmoothingMode.AntiAlias;
            using (var sky = new LinearGradientBrush(new Rectangle(0, 0, width, height), skies[palette], glows[palette], 90f))
                painter.FillRectangle(sky, 0, 0, width, height);
            int sun = 280 + random.Next(650);
            using (var light = new SolidBrush(Color.FromArgb(240, 255, 215, 160)))
                painter.FillEllipse(light, sun, horizon - 205, 115, 115);
            using (var stars = new SolidBrush(Color.FromArgb(120, Color.White)))
                for (int i = 0; i < 145; i++)
                    painter.FillEllipse(stars, random.Next(width), random.Next(235), 2, 2);
            for (int layer = 0; layer < 5; layer++)
            {
                var ridge = new List<Point> { new Point(0, height) };
                int baseline = horizon + 48 * layer;
                for (int x = 0; x <= width; x += 16)
                {
                    double curve = Math.Sin(x / (95.0 + layer * 24) + layer + scene * 0.6) * (65 - layer * 5)
                        + Math.Cos(x / 39.0 + scene) * (18 - layer * 2);
                    ridge.Add(new Point(x, baseline + (int)curve + random.Next(11)));
                }
                ridge.Add(new Point(width, height));
                using (var land = new SolidBrush(Color.FromArgb(48 - layer * 9, 66 - layer * 9, 85 - layer * 10)))
                    painter.FillPolygon(land, ridge.ToArray());
            }
            int beacon = (scene % 3) * 145 + 490;
            using (var shadow = new SolidBrush(Color.FromArgb(6, 12, 21)))
            {
                painter.FillPolygon(shadow, new[] { new Point(beacon, 624), new Point(beacon + 17, 422),
                    new Point(beacon + 47, 422), new Point(beacon + 64, 624) });
                painter.FillRectangle(shadow, beacon + 8, 416, 48, 9);
            }
            if (scene % 6 == 3)
            {
                var beam = new[] { new Point(beacon + 34, 403), new Point(width, 319), new Point(width, 465) };
                using (var light = new LinearGradientBrush(new Rectangle(beacon + 33, 310, width - beacon, 161),
                    Color.FromArgb(187, 255, 223, 157), Color.FromArgb(6, 255, 223, 157), 0f))
                    painter.FillPolygon(light, beam);
            }
            if (scene % 6 == 2 || scene % 6 == 4)
            {
                int lights = scene % 6 == 2 ? 3 : 24;
                using (var light = new SolidBrush(Color.FromArgb(246, 202, 139)))
                    for (int i = 0; i < lights; i++)
                        painter.FillEllipse(light, 110 + i * (930 / lights), horizon + 40 + random.Next(75), 6, 6);
            }
            if (scene % 6 != 5)
                using (var glow = new SolidBrush(Color.FromArgb(255, 228, 163)))
                    painter.FillEllipse(glow, beacon + 19, 396, 27, 22);
            canvas.Save(path, System.Drawing.Imaging.ImageFormat.Png);
        }
    }
}
