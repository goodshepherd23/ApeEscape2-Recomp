#if WINDOW
// The setup window: choose the disc, watch the build, play.
using System;
using System.Drawing;
using System.IO;
using System.Threading;
using System.Windows.Forms;

class Window : Form {
    const string Name1 = "Ape Escape 2 Recomp";
    readonly Options options;
    readonly TextBox disc = new TextBox();
    readonly Button choose = new Button();
    readonly Label intro = new Label(), status = new Label();
    readonly ProgressBar bar = new ProgressBar();
    readonly TextBox details = new TextBox();
    readonly Button go = new Button();
    readonly LinkLabel textures = new LinkLabel(), logs = new LinkLabel();
    bool working, ready;

    public static int Run(string[] args) {
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        Options o;
        try { o = Options.Read(args, Program.Root); }
        catch (Stop e) { Tell(e.Message); return e.Code; }
        if (!o.Prepare) {
            try { return Ended(Game.Play(o), o); }
            catch (Stop e) {
                // With arguments a launcher or shortcut started this: it gets the exit code, and the player the reason.
                if (args.Length > 0 || e.Code == 123) { Tell(e.Code == 120 || e.Code == 122 ? e.Message + "\n\nOr start ApeEscape2.exe without anything behind it." : e.Message); return e.Code; }
                var w = new Window(o, e.Code);
                Application.Run(w);
                return 0;
            }
        }
        var setup = new Window(o, 120);
        if (setup.go.Enabled && o.Disc != "") setup.Shown += (s, e) => setup.Build();
        Application.Run(setup);
        return setup.ready ? 0 : 1;
    }

    static int Ended(int code, Options o) {
        if (code != 0) Tell("The game ended with an error (code " + code + "). What it wrote is in\n" + Path.Combine(o.Data, @"logs\game.log"));
        return code;
    }

    static void Tell(string text) { MessageBox.Show(text, Name1, MessageBoxButtons.OK, MessageBoxIcon.Information); }

    Window(Options o, int why) {
        options = o;
        SuspendLayout();
        AutoScaleDimensions = new SizeF(96, 96);
        AutoScaleMode = AutoScaleMode.Dpi;
        Font = SystemFonts.MessageBoxFont;
        Text = Name1;
        ClientSize = new Size(640, 396);
        MinimumSize = new Size(560, 390);
        StartPosition = FormStartPosition.CenterScreen;

        intro.SetBounds(16, 14, 608, 54);
        intro.Text = why == 122 ? "This package was updated, so the game has to be built again. Your saves and settings are kept."
                   : why == 121 ? "Your disc image is no longer where it was. Choose it again."
                   : "The game is built on your PC from your own disc: the USA version (SLUS-20685), as an .iso file. This takes about 15 minutes, needs an internet connection and about 5 GB of free space.";
        intro.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
        Controls.Add(intro);
        var l = new Label { Text = "Disc" };
        l.SetBounds(16, 80, 50, 20);
        disc.SetBounds(70, 76, 444, 24);
        disc.ReadOnly = true;
        disc.AccessibleName = "Disc";
        disc.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
        choose.SetBounds(524, 75, 100, 27);
        choose.Text = "Choose...";
        choose.AccessibleName = "Choose the disc";
        choose.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        choose.Click += (s, e) => Choose();
        Controls.Add(l); Controls.Add(choose); Controls.Add(disc);
        go.SetBounds(16, 116, 140, 32);
        go.Click += (s, e) => { if (ready) Start(); else Build(); };
        status.SetBounds(168, 123, 456, 20);
        status.AutoEllipsis = true;
        status.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
        bar.SetBounds(16, 158, 608, 18);
        bar.Maximum = 100;
        bar.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
        details.SetBounds(16, 188, 608, 168);
        details.Multiline = true; details.ReadOnly = true; details.ScrollBars = ScrollBars.Vertical;
        details.AccessibleName = "Details";
        details.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
        textures.Text = "HD textures folder"; logs.Text = "Logs folder";
        textures.SetBounds(16, 366, 140, 20); logs.SetBounds(164, 366, 140, 20);
        textures.Anchor = logs.Anchor = AnchorStyles.Bottom | AnchorStyles.Left;
        textures.LinkClicked += (s, e) => Open("textures"); logs.LinkClicked += (s, e) => Open("logs");
        Controls.AddRange(new Control[] { go, status, bar, details, textures, logs });
        AcceptButton = go;

        var saved = Json.Read(Path.Combine(o.Data, "built.json"));
        string a = o.Disc != "" ? o.Disc : Json.Text(saved, "disc");
        if (File.Exists(a)) disc.Text = a;
        ResumeLayout(false);
        PerformLayout();
        Refresh(why == 121 ? "" : null);
    }

    void Refresh(string text) {
        bool have = disc.Text != "";
        go.Text = ready ? "Play" : "Set up";
        go.Enabled = !working && (ready || have);
        choose.Enabled = !working;
        if (text != null) status.Text = text;
        else status.Text = have ? "Ready to set up." : "Choose your disc image.";
    }

    void Choose() {
        using (var d = new OpenFileDialog { Title = "Your disc of Ape Escape 2 (USA)", Filter = "Disc images (*.iso)|*.iso", CheckFileExists = true }) {
            if (d.ShowDialog(this) != DialogResult.OK) return;
            bool fits;
            try { fits = Setup.IsDisc(d.FileName); } catch (Exception) { fits = false; }
            if (!fits) {
                Tell(d.FileName + "\n\nThis is not a disc of the USA version (SLUS-20685) as a plain .iso file.");
                return;
            }
            ready = false;
            disc.Text = d.FileName;
            Refresh(null);
        }
    }

    void Build() {
        working = true;
        options.Disc = disc.Text;
        details.Clear();
        Refresh("Starting");
        var t = new Thread(() => {
            string error = null;
            try { new Setup(options, line => Post(() => Line(line))).Run(); } catch (Exception e) { error = e.Message; }
            Post(() => Finished(error));
        });
        t.IsBackground = true;
        t.Start();
    }

    void Post(Action what) { try { BeginInvoke(what); } catch (InvalidOperationException) { } }   // the window is closed already

    void Line(string line) {
        if (line.StartsWith("progress ") && line.Length > 14) {
            double at;
            if (double.TryParse(line.Substring(9, 4), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out at)) bar.Value = Math.Max(0, Math.Min(100, (int)(at * 100)));
            status.Text = line.Substring(14);
            return;
        }
        if (details.TextLength > 200000) details.Text = details.Text.Substring(100000);
        details.AppendText(line.Replace("\n", "\r\n") + "\r\n");
    }

    void Finished(string error) {
        working = false;
        ready = error == null;
        if (error != null) {
            Line("Setup failed: " + error);
            Refresh("Setup stopped. You can try again.");
            MessageBox.Show(this, error, Name1, MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
        else Refresh("Done. Have fun!");
        go.Focus();
    }

    void Start() {
        Hide();
        var t = new Thread(() => {   // the hidden window goes on answering Windows meanwhile
            int code = 0;
            string error = null;
            try { code = Game.Play(options); } catch (Stop e) { error = e.Message; }
            Post(() => {
                if (error != null) { Show(); Tell(error); }
                else { Ended(code, options); Close(); }
            });
        });
        t.IsBackground = true;
        t.Start();
    }

    void Open(string folder) {
        try {
            string path = Path.Combine(options.Data, folder);
            Directory.CreateDirectory(path);
            System.Diagnostics.Process.Start("explorer.exe", "\"" + path + "\"");
        } catch (Exception e) { Tell(e.Message); }
    }

    protected override void OnFormClosing(FormClosingEventArgs e) {
        if (working && e.CloseReason == CloseReason.UserClosing &&
            MessageBox.Show(this, "Setup is not finished. Stop it? Next time it goes on with what is there.", Name1, MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) e.Cancel = true;
        base.OnFormClosing(e);
    }
}
#endif
