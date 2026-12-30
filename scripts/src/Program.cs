// Ape Escape 2 Recomp: builds the game from the player's own disc, and starts it.
// ApeEscape2.cmd compiles these files with the C# compiler that is part of Windows (C# 5), twice: scripts\bin\ae2.exe for launchers and the
// command line, and ApeEscape2.exe with a window.
//   --prepare --disc=<iso>                  build the game (Setup.cs)
//   --play, or nothing                      start the built game; without one, ApeEscape2.exe shows the setup window
//   --data=<folder>                         build, saves, logs, patches and HD textures (default: .\data)
// Exit codes: 0 fine, 1 setup failed, 2 wrong use, 120 not built yet, 121 the disc image is missing, 122 built by an older version of this
// package, 123 the game could not be started (see logs\launch.log), others: the game's own.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.Versioning;
using System.Text;
using System.Text.RegularExpressions;

[assembly: AssemblyTitle("Ape Escape 2 Recomp")]
[assembly: AssemblyDescription("Builds the game from your own disc and starts it")]
[assembly: AssemblyCompany("goodshepherd23")]
[assembly: TargetFramework(".NETFramework,Version=v4.6.2")]   // long paths and today's TLS as on that version

// What stops a step and is told to the player as it is.
class Stop : Exception {
    public readonly int Code;
    public Stop(string text, int code = 1) : base(text) { Code = code; }
}

class Options {
    public bool Prepare;
    public string Disc = "", Data = "";
    public readonly List<string> Extra = new List<string>();

    public static Options Read(string[] args, string root) {
        var o = new Options();
        for (int i = 0; i < args.Length; i++) {
            Match m = Regex.Match(args[i], "^--(disc|data)(=(.*))?$", RegexOptions.IgnoreCase | RegexOptions.Singleline);
            if (m.Success) {
                string value = m.Groups[2].Success ? m.Groups[3].Value : (++i < args.Length ? args[i] : "");
                value = value.Trim('"');
                switch (m.Groups[1].Value.ToLowerInvariant()) {
                    case "disc": o.Disc = value; break;
                    default: o.Data = value; break;
                }
            }
            else if (args[i] == "--prepare") o.Prepare = true;
            else if (args[i] != "--play") o.Extra.Add(args[i]);
        }
        if (o.Data == "") o.Data = Path.Combine(root, "data");
        foreach (string v in new[] { o.Data, o.Disc })
            if (v.Contains("\"")) throw new Stop("A quoted folder or file name must not end with a backslash.", 2);
        try { o.Data = Path.GetFullPath(o.Data); } catch (Exception) { throw new Stop("Not a usable folder: " + o.Data, 2); }
        // The build tools read these characters as separators.
        if (o.Data.IndexOfAny(new[] { ';', '%', '[', ']' }) >= 0 || o.Data.StartsWith(@"\\"))
            throw new Stop("Cannot use the folder " + o.Data + " : it must be on a local drive and have none of ; % [ ] in its path.", 2);
        return o;
    }
}

static class Program {
    // The folder of ApeEscape2.cmd.
    public static string Root;

    [STAThread]
    static int Main(string[] args) {
        string here = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location);
#if WINDOW
        Root = here;
        int code;
        if (Outdated(args, out code)) return code;
        return Window.Run(args);
#else
        Root = Path.GetDirectoryName(Path.GetDirectoryName(here));   // from scripts\bin
        if (Console.IsOutputRedirected)   // launchers read UTF-8
            Console.SetOut(new StreamWriter(Console.OpenStandardOutput(), new UTF8Encoding(false)) { AutoFlush = true });
        try {
            Options o = Options.Read(args, Root);
            if (!o.Prepare) return Game.Play(o);
            if (o.Disc == "") throw new Stop("Usage: ApeEscape2.cmd --prepare --disc=\"<your disc .iso>\"", 2);
            try { new Setup(o, Console.WriteLine).Run(); return 0; }
            catch (Exception e) { Console.WriteLine("Setup failed: " + e.Message); return 1; }
        }
        catch (Stop e) { Console.WriteLine(e.Message); return e.Code; }
#endif
    }

#if WINDOW
    // An update of the package brings new source files: ApeEscape2.cmd then makes this program anew, which goes on with the same arguments.
    static bool Outdated(string[] args, out int code) {
        code = 0;
        try {
            string scripts = Path.Combine(Root, "scripts"), cmd = Path.Combine(Root, "ApeEscape2.cmd");
            if (Environment.GetEnvironmentVariable("AE2_FRESH") != null || !File.Exists(cmd)) return false;
            if (Directory.GetFiles(Path.Combine(scripts, "src")).All(f => {
                string made = Path.Combine(scripts, @"bin\window.src", Path.GetFileName(f));   // copies of what it was made from
                return File.Exists(made) && File.ReadAllBytes(made).SequenceEqual(File.ReadAllBytes(f));
            })) return false;
            Environment.SetEnvironmentVariable("AE2_FRESH", "1");   // once is enough, however it ends
            Environment.SetEnvironmentVariable("AE2_MAKE", "1");
            var make = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "cmd.exe"), "/d /s /c \"\"" + cmd + "\"\"") { WorkingDirectory = Root, UseShellExecute = false, CreateNoWindow = true };
            using (Process p = Process.Start(make)) { p.WaitForExit(); code = p.ExitCode; }
            Environment.SetEnvironmentVariable("AE2_MAKE", null);
            if (code != 0) return false;
            var again = new ProcessStartInfo(Path.Combine(Root, "ApeEscape2.exe"), string.Join(" ", args.Select(Child.Quote))) { UseShellExecute = false };
            using (Process p = Process.Start(again)) {
                if (args.Length > 0) { p.WaitForExit(); code = p.ExitCode; }
            }
            return true;
        } catch (Exception) { return false; }   // this version still works
    }
#endif
}

static class Game {
    public static string Exe(string data) { return Path.Combine(data, @"engine\build\native-ae2\ps2run.exe"); }

    // 0: ready to play, otherwise the exit code that says why not. disc: the one given, or else the one it was built from.
    public static int State(string data, ref string disc, out string why) {
        string builtFile = Path.Combine(data, "built.json"), stampFile = Path.Combine(data, @"engine\ae2-stamp.txt");
        why = "";
        if (!File.Exists(builtFile) || !File.Exists(Exe(data))) { why = "The game is not built yet."; return 120; }
        if (!File.Exists(stampFile) || File.ReadAllText(stampFile).Trim() != Paths.Stamp(Program.Root)) {
            why = "This package was updated after the game was built. Run setup again (saves are kept).";
            return 122;
        }
        Dictionary<string, object> saved = Json.Read(builtFile);
        if (disc == "") disc = Json.Text(saved, "disc");
        if (!File.Exists(disc)) { why = "Disc image not found: " + disc + "\nSet the game up again with your disc image."; return 121; }
        disc = Path.GetFullPath(disc);   // the game starts in another folder
        return 0;
    }

    public static int Play(Options o) {
        string data = o.Data;
        try { if (Directory.Exists(data)) data = Paths.Short(data); } catch (Exception) { }   // no short way: a built game starts from its own folder
        string why;
        int state = State(data, ref o.Disc, out why);
        if (state != 0) {
            if (state != 121) why += "\nApeEscape2.cmd --prepare --disc=\"<your disc .iso>\"";
            throw new Stop(why, state);
        }
        string engine = Path.Combine(data, "engine"), saves = Path.Combine(data, "saves"), logs = Path.Combine(data, "logs"), textures = Path.Combine(data, "textures");
        try {
            Directory.CreateDirectory(saves);
            Directory.CreateDirectory(logs);
            // HD textures made for PCSX2: whatever the player unpacks into this folder, subfolders included. PS2_TEX_PACK set by hand goes first.
            // The game must also start when the folder cannot be made or read.
            try {
                Directory.CreateDirectory(textures);
                if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable("PS2_TEX_PACK")) && Directory.EnumerateFileSystemEntries(textures).Any())
                    Environment.SetEnvironmentVariable("PS2_TEX_PACK", textures);
            } catch (Exception) { }
            // keys.ini holds the controls and picture settings (F1 in the game changes them). The first line lets the engine add its commented
            // defaults; the second picks PCSX2's renderer.
            string keys = Path.Combine(saves, "keys.ini");
            try { if (!File.Exists(keys)) File.WriteAllText(keys, "# written by the app before the first start\r\nrenderer = pcsx2\r\n"); }
            catch (IOException) { if (!File.Exists(keys)) throw; }   // a second start at the same moment writes it
            var list = new List<string> { "--disc", o.Disc, "--window", "--game-dir", Path.Combine(engine, @"games\ae2"),
                                          "--memcard", Path.Combine(saves, "ApeEscape2.ps2"), "--no-record" };
            list.AddRange(o.Extra);
            using (var game = new Child(Exe(data), list, engine, Path.Combine(logs, "game-out.log"), Path.Combine(logs, "game.log"))) {
                game.Wait(-1);
                return game.ExitCode;
            }
        }
        catch (Exception e) {
            try { File.WriteAllText(Path.Combine(logs, "launch.log"), e.ToString()); } catch (Exception) { }
            throw new Stop("The game could not be started: " + e.Message, 123);
        }
    }
}
