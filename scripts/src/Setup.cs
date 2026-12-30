// Builds the game from the player's own disc image (USA, .iso). Nothing has to be installed first.
//   1. checks the disc image
//   2. downloads ps2-native-recomp at a fixed commit
//   3. downloads the compiler and tools (Tools.cs) and applies .\patches, if there are any
//   4. translates the game's program to C++ and builds it; .pnach files in .\pnach are built in
//   5. plays the first minutes once, without a window or sound, so the code the game loads later is translated now and not
//      during the player's first minutes
// Nothing from the disc leaves the PC. Launchers read the "progress <0..1> <text>" lines.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

class Setup {
    static readonly string[] kept = { @"tools\portable", @"games\ae2\vu0", @"games\ae2\vu1", @"games\ae2\vu1-live", @"games\ae2\ee-live", @"games\ae2\iop-live" };

    readonly string root = Program.Root, realData;
    readonly Action<string> line;
    string disc, data, engine, last = "";
    StreamWriter log;

    public Setup(Options o, Action<string> line) { disc = o.Disc; realData = o.Data; this.line = line; }

    void Say(string text) {
        lock (this) {
            line(text);
            try { if (log != null) log.WriteLine(text); } catch (IOException) { }   // a full drive: the step itself says so
        }
    }

    void Step(double at, string text) {
        string s = "progress " + at.ToString("0.00", CultureInfo.InvariantCulture) + " " + text;
        if (s == last) return;
        last = s;
        Say(s);
    }

    // The names in the top folder of an ISO 9660 image.
    static List<string> DiscFiles(string path) {
        var names = new List<string>();
        using (var f = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite)) {
            var b = new byte[2048];
            f.Position = 16 * 2048;
            if (f.Read(b, 0, 2048) != 2048 || Encoding.ASCII.GetString(b, 1, 5) != "CD001") return null;
            var d = new byte[Math.Min(BitConverter.ToUInt32(b, 166), 65536)];
            f.Position = BitConverter.ToUInt32(b, 158) * 2048L;
            int have = 0, n;
            while (have < d.Length && (n = f.Read(d, have, d.Length - have)) > 0) have += n;
            for (int at = 0; at + 33 < have; ) {
                if (d[at] == 0) { at = (at / 2048 + 1) * 2048; continue; }
                if (at + 33 + d[at + 32] > have) break;
                names.Add(Encoding.ASCII.GetString(d, at + 33, d[at + 32]));
                at += d[at];
            }
        }
        return names;
    }

    public const string Boot = "SLUS_206.85";

    // Is it a USA disc of the game?
    public static bool IsDisc(string path) {
        List<string> names = DiscFiles(path);
        return names != null && names.Any(n => n.StartsWith(Boot, StringComparison.OrdinalIgnoreCase));
    }

    static string CheckDisc(string path) {
        if (!File.Exists(path)) throw new Stop("Disc image not found: " + path);
        path = Path.GetFullPath(path);
        if (DiscFiles(path) == null) throw new Stop(path + " is not a plain .iso disc image.");
        if (!IsDisc(path)) throw new Stop(path + " is not Ape Escape 2 (USA): it has no " + Boot + ".");
        return path;
    }

    public void Run() {
        Child.EndWithMe();
        Step(0.00, "Checking the disc image");
        disc = CheckDisc(disc);
        Directory.CreateDirectory(realData);
        data = Paths.Short(realData);
        string logs = Path.Combine(data, "logs");
        Directory.CreateDirectory(logs);
        FileStream only;   // two at once would undo each other's work
        try { only = new FileStream(Path.Combine(data, "setup.lock"), FileMode.Create, FileAccess.Write, FileShare.None, 1, FileOptions.DeleteOnClose); }
        catch (IOException) { throw new Stop("Setup is already running for this folder."); }
        using (only)
        using (log = new StreamWriter(Path.Combine(logs, "setup.log"), false, new UTF8Encoding(false)) { AutoFlush = true }) {
            try {
                if (data != realData) Say("The data folder has a long path, so it is used through " + data);
                Build(logs);
            }
            catch (Exception e) { try { log.WriteLine(e); } catch (IOException) { } throw; }
            finally { log = null; }
        }
    }

    void Build(string logs) {
        engine = Path.Combine(data, "engine");
        string stamp = Paths.Stamp(root), stampFile = Path.Combine(engine, "ae2-stamp.txt");
        bool have = File.Exists(stampFile) && File.ReadAllText(stampFile).Trim() == stamp;
        long free = new DriveInfo(Path.GetPathRoot(realData)).AvailableFreeSpace;
        if (!have && free < 5L << 30)
            throw new Stop("Setup needs about 5 GB free on that drive; " + (free / 1073741824.0).ToString("0.0", CultureInfo.InvariantCulture) + " GB are free.");

        // What an earlier setup configured holds the paths of its time: made by another way to this folder, it starts over.
        string wayFile = Path.Combine(data, "way.txt"), way = File.Exists(wayFile) ? File.ReadAllText(wayFile) : realData;
        if (!way.TrimEnd('\\').Equals(data.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase)) Paths.DeleteTree(Path.Combine(engine, "build"));
        File.WriteAllText(wayFile, data);

        // What an earlier setup made of the disc image: see DeleteSecondName.
        string game = Path.Combine(engine, @"games\ae2"), builtFile = Path.Combine(data, "built.json"), entries = Path.Combine(game, "entries.txt");
        string second = Path.Combine(game, "disc.iso");
        Paths.DeleteSecondName(second, disc, Json.Text(Json.Read(builtFile), "disc"));

        if (!have) FetchEngine();
        string tools = Path.Combine(engine, @"tools\portable");
        new Tools(tools, Path.Combine(data, "downloads"), Say, (at, text) => Step(0.08 + 0.22 * at, "Getting the compiler and tools (300 MB): " + text)).Install();
        if (!have) {
            Step(0.30, "Applying this port's changes");
            foreach (string p in Paths.Patches(root)) {
                var git = new ProcessStartInfo(Path.Combine(tools, @"mingit\cmd\git.exe"), "apply --whitespace=nowarn " + Child.Quote(p)) { WorkingDirectory = engine };
                git.EnvironmentVariables["GIT_CEILING_DIRECTORIES"] = data + ";" + realData;   // never treat a repository around this folder as the target
                if (Output(git, Say) != 0) throw new Stop(Path.GetFileName(p) + " does not apply.");
            }
            File.WriteAllText(stampFile, stamp);
        }

        Directory.CreateDirectory(game);
        // code the first pass does not find by itself; this game needs no such list so far
        if (File.Exists(Path.Combine(root, @"scripts\entries.txt"))) File.Copy(Path.Combine(root, @"scripts\entries.txt"), entries, true);
        // The build script keeps the image and program of an earlier setup when it finds them: this one may use another image.
        // disc.iso, only a second name of the player's file, is gone already.
        Paths.DeleteTree(Path.Combine(game, "disc"));
        File.Delete(builtFile);   // written again when this setup is through

        // Their scripts take the zip away last: one still there means a setup that was stopped while unpacking, and half a library.
        foreach (string z in new[] { @"wgpu-native\wgpu.zip", @"sdl2\sdl2.zip", @"dxc\dxc.zip" }) {
            string zip = Path.Combine(engine, "third_party", z);
            if (File.Exists(zip)) Paths.DeleteTree(Path.GetDirectoryName(zip));
        }

        Step(0.32, "Translating and building the game (several minutes)");
        Compile(tools, Path.Combine(logs, "build.log"));
        if (!File.Exists(Game.Exe(data))) throw new Stop("The build made no program; see " + Path.Combine(logs, "build.log"));
        Paths.DeleteSecondName(second, disc);   // the game plays from the player's own file

        WarmUp(stamp, game, logs);
        Json.Write(builtFile, new Dictionary<string, object> { { "disc", disc }, { "engine", stamp } });
        try { Directory.CreateDirectory(Path.Combine(data, "textures")); } catch (Exception) { }   // for the player's HD textures; Game.Play makes it as well
        Step(1.00, "Done");
    }

    void FetchEngine() {
        Step(0.02, "Downloading ps2-native-recomp");
        string zip = Path.Combine(data, "engine.zip"), fresh = Path.Combine(data, "engine-new"), wait = Path.Combine(data, "engine-kept");
        Paths.DeleteTree(fresh);
        Tools.Download("https://github.com/exoteric33/ps2-native-recomp/archive/" + Paths.Commit(root) + ".zip", zip, 0,
            n => Step(0.02, "Downloading ps2-native-recomp (" + n / 5000000 * 5 + " MB)"), Say);
        Step(0.05, "Unpacking ps2-native-recomp");
        try { Tools.Unpack(zip, fresh, 1); }
        catch (InvalidDataException) { File.Delete(zip); throw new Stop("The download of ps2-native-recomp was damaged. Run setup again."); }
        Paths.Retry(() => File.Delete(zip));
        // An older version of this port: keep its downloaded tools and what was translated while playing, replace the rest (saves are not in
        // this folder). The game checks that each piece fits the new version and leaves out what does not. They wait in a folder of their
        // own, so nothing is lost when a step fails here (a file still in use, for example) and setup is run again.
        if (Directory.Exists(engine)) {
            MoveKept(engine, wait);
            Paths.DeleteTree(engine);
        }
        Paths.MoveTree(fresh, engine);
        if (Directory.Exists(wait)) {
            MoveKept(wait, engine);
            Paths.DeleteTree(wait);
        }
    }

    static void MoveKept(string from, string to) {
        foreach (string k in kept) {
            string a = Path.Combine(from, k), b = Path.Combine(to, k);
            if (!Directory.Exists(a) || Directory.Exists(b)) continue;
            Directory.CreateDirectory(Path.GetDirectoryName(b));
            Paths.MoveTree(a, b);
        }
    }

    // Runs a program and hands on each line it writes.
    static int Output(ProcessStartInfo p, Action<string> each) {
        p.UseShellExecute = false; p.CreateNoWindow = true;
        p.RedirectStandardInput = p.RedirectStandardOutput = p.RedirectStandardError = true;
        p.StandardOutputEncoding = p.StandardErrorEncoding = new UTF8Encoding(false);
        using (var run = new Process { StartInfo = p }) {
            // An error in here (a full drive) must stop the setup, not the whole program: it is kept until the end.
            Exception bad = null;
            DataReceivedEventHandler got = (s, e) => {
                if (e.Data == null || bad != null) return;
                try { each(e.Data); } catch (Exception x) { bad = x; }
            };
            run.OutputDataReceived += got; run.ErrorDataReceived += got;
            run.Start();
            run.StandardInput.Close();
            run.BeginOutputReadLine(); run.BeginErrorReadLine();
            run.WaitForExit();
            if (bad != null) throw new Stop(bad.Message);
            return run.ExitCode;
        }
    }

    // .pnach files (PCSX2 patches) the player put into .\pnach: built into the game. Their paths reach the script as variables, so any
    // character in them is safe.
    void Compile(string tools, string logFile) {
        string extra = "";
        var files = new Dictionary<string, string>();
        foreach (string f in Paths.Pnach(root)) {
            string name = "AE2_PNACH" + files.Count;
            files[name] = f.Replace('\\', '/');
            extra += " --pnach \"$" + name + "\"";
            Say("Building in " + Path.GetFileName(f));
        }
        var p = new ProcessStartInfo(Path.Combine(tools, @"mingit\usr\bin\bash.exe"),
            "-c " + Child.Quote("exec bash scripts/port.sh ae2 \"$AE2_DISC\" --native-only --no-explore" + extra)) { WorkingDirectory = engine };
        // Only Windows itself and the tools: a CXX or PYTHONHOME of this PC must not reach the build.
        string[] allowed = { "SystemRoot", "SystemDrive", "windir", "ComSpec", "PATHEXT", "TEMP", "TMP", "USERNAME", "USERPROFILE", "APPDATA", "LOCALAPPDATA", "ProgramData",
            "ProgramFiles", "ProgramFiles(x86)", "ProgramW6432", "CommonProgramFiles", "CommonProgramFiles(x86)", "CommonProgramW6432", "ALLUSERSPROFILE", "PUBLIC",
            "HOMEDRIVE", "HOMEPATH", "OS", "NUMBER_OF_PROCESSORS", "PROCESSOR_ARCHITECTURE", "PROCESSOR_IDENTIFIER", "PROCESSOR_LEVEL", "PROCESSOR_REVISION",
            "COMPUTERNAME", "DriverData", "PS2_JOBS" };
        p.EnvironmentVariables.Clear();
        foreach (DictionaryEntry v in Environment.GetEnvironmentVariables())
            if (allowed.Contains((string)v.Key, StringComparer.OrdinalIgnoreCase)) p.EnvironmentVariables[(string)v.Key] = (string)v.Value;
        p.EnvironmentVariables["PATH"] = string.Join(";", new[] { @"llvm-mingw\bin", @"cmake\bin", "ninja", "python", @"mingit\cmd", @"mingit\usr\bin", "busybox" }
            .Select(d => Path.Combine(tools, d)).Concat(new[] { Environment.SystemDirectory }));
        p.EnvironmentVariables["AE2_DISC"] = disc.Replace('\\', '/');
        foreach (KeyValuePair<string, string> v in files) p.EnvironmentVariables[v.Key] = v.Value;

        double at = 0.32;
        int code;
        using (var build = new StreamWriter(logFile, false, new UTF8Encoding(false)) { AutoFlush = true })
            code = Output(p, text => {
                lock (build) {
                    build.WriteLine(text);
                    Say(text);
                    Match m = Regex.Match(text, @"^\[(\d+)/(\d+)\]");
                    if (!m.Success) return;
                    double n = Math.Round(0.33 + 0.27 * int.Parse(m.Groups[1].Value) / Math.Max(1, int.Parse(m.Groups[2].Value)), 2);
                    if (n != at) Step(at = n, "Building the game");
                }
            });
        if (code != 0) throw new Stop("The build failed; see " + logFile);
    }

    // It only fills the translation cache: when it fails or runs out of time, the game translates the rest while it is played.
    void WarmUp(string stamp, string game, string logs) {
        const string text = "Preparing the first level (a few minutes)";
        string mark = Path.Combine(engine, "ae2-warm.txt"), route = Path.Combine(root, @"scripts\warmup.txt");
        if (!File.Exists(route)) return;
        string warmStamp = stamp + " " + Paths.Hash(route);
        if (File.Exists(mark) && File.ReadAllText(mark).Trim() == warmStamp) return;
        Step(0.62, text);
        string card = Path.Combine(logs, "warmup.ps2"), shaders = Path.Combine(logs, "gs-cache"), own = Path.Combine(data, @"saves\gs-cache");
        // warmup.txt: the buttons from the title into the first level, one "frame:button" a line; "axis frame:stick:value:frames" moves a stick
        var list = new List<string> { "--disc", disc, "--game-dir", game, "--memcard", card, "--frames", "15000", "--no-record" };
        foreach (string each in File.ReadAllLines(route)) {
            string press = each.Trim();
            if (press == "") continue;
            if (press.StartsWith("axis ")) { list.Add("--axis"); list.Add(press.Substring(5).Trim()); }
            else { list.Add("--press"); list.Add(press); }
        }
        var set = new Dictionary<string, string> { { "PS2_EE_LIVE", "1" }, { "PS2_VU_LIVE", "1" }, { "PS2_IOP_LIVE", "1" }, { "PS2_GS", "pcsx2" }, { "PS2_TEX_PACK", null } };
        Dictionary<string, string> old = set.Keys.ToDictionary(k => k, k => Environment.GetEnvironmentVariable(k));
        try {
            if (Directory.Exists(own)) {
                Paths.DeleteTree(shaders);
                Directory.CreateDirectory(shaders);
                foreach (string f in Directory.GetFiles(own)) File.Copy(f, Path.Combine(shaders, Path.GetFileName(f)));
            }
            foreach (KeyValuePair<string, string> v in set) Environment.SetEnvironmentVariable(v.Key, v.Value);
            using (var run = new Child(Game.Exe(data), list, engine, Path.Combine(logs, "warmup-out.log"), Path.Combine(logs, "warmup.log"))) {
                Stopwatch clock = Stopwatch.StartNew();
                bool late = false;
                while (!run.Wait(5000)) {
                    double s = clock.Elapsed.TotalSeconds;
                    if (s > 900) { late = true; run.Kill(); break; }   // a slow PC: what is done by now is kept, that will do
                    Step(0.62 + 0.35 * (1 - Math.Exp(-s / 250)), text);
                }
                if (late || run.ExitCode == 0) File.WriteAllText(mark, warmStamp);
                else Say("The warm-up stopped early (code " + run.ExitCode + "); the game will translate the rest while you play. See " + Path.Combine(logs, "warmup.log"));
            }
        }
        catch (Exception e) { Say("The warm-up did not run: " + e.Message); }
        finally { foreach (KeyValuePair<string, string> v in old) Environment.SetEnvironmentVariable(v.Key, v.Value); }
        try { File.Delete(card); File.Delete(card + ".lock"); } catch (Exception) { }
        // The shaders made on the way are of use in the game as well: the new file holds the player's own ones, too (copied before the start).
        try {
            if (!Directory.Exists(shaders)) return;
            Directory.CreateDirectory(own);
            foreach (string f in Directory.GetFiles(shaders)) {
                string to = Path.Combine(own, Path.GetFileName(f));
                string from = f;
                Paths.Retry(() => File.Copy(from, own + ".new", true));   // the game or a virus scanner may hold it for a moment longer
                File.Delete(to);
                File.Move(own + ".new", to);
            }
        } catch (Exception e) { Say("The shaders were not copied: " + e.Message); }
    }
}
