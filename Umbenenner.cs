// Umbenenner – viele Dateien auf einmal umbenennen. Mit Vorschau, bevor irgendwas passiert, und mit Rückgängig.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Windows.Forms;

static class Program
{
    [STAThread]
    static void Main()
    {
        UI.Init();
        string[] a = Environment.GetCommandLineArgs();
        int st = Array.IndexOf(a, "--selbsttest");
        if (st > 0) { File.WriteAllText(Path.Combine(a[st + 1], "ergebnis.txt"), SelfTest(a[st + 1])); return; }
        Application.Run(new Renamer());
    }

    // Prüft das zweistufige Umbenennen mit einem Ringtausch a→b→c→a und Rückgängig.
    static string SelfTest(string dir)
    {
        string[] n = { "a.txt", "b.txt", "c.txt" };
        for (int i = 0; i < 3; i++) File.WriteAllText(Path.Combine(dir, n[i]), n[i]);
        List<KeyValuePair<string, string>> plan = new List<KeyValuePair<string, string>>();
        for (int i = 0; i < 3; i++) plan.Add(new KeyValuePair<string, string>(Path.Combine(dir, n[i]), Path.Combine(dir, n[(i + 1) % 3])));
        List<KeyValuePair<string, string>> done = Renamer.MoveAll(plan);
        bool ok1 = File.ReadAllText(Path.Combine(dir, "b.txt")) == "a.txt" && File.ReadAllText(Path.Combine(dir, "c.txt")) == "b.txt" && File.ReadAllText(Path.Combine(dir, "a.txt")) == "c.txt";
        Renamer.MoveAll(done.Select(p => new KeyValuePair<string, string>(p.Value, p.Key)).ToList());
        bool ok2 = File.ReadAllText(Path.Combine(dir, "a.txt")) == "a.txt" && File.ReadAllText(Path.Combine(dir, "b.txt")) == "b.txt" && File.ReadAllText(Path.Combine(dir, "c.txt")) == "c.txt";
        int leftovers = Directory.GetFiles(dir, ".umbenenner-*").Length;
        return "tausch=" + ok1 + " rueckgaengig=" + ok2 + " reste=" + leftovers;
    }
}

class Entry
{
    public string Path, NewName, Problem;
    public DateTime Date;
    public long Size;
    public string OldName { get { return System.IO.Path.GetFileName(Path); } }
    public bool Changed { get { return NewName != null && NewName != OldName; } }
}

// Zahl mit Minus und Plus.
class Spinner : Control
{
    public int Value, Min, Max;
    public string Caption;
    public event EventHandler Changed;
    int hot;

    public Spinner(string caption, int value, int min, int max)
    {
        Caption = caption; Value = value; Min = min; Max = max;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
        BackColor = Color.Transparent;
    }

    RectangleF Minus { get { float s = 30 * UI.S; return new RectangleF(Width - 2 * s - 50 * UI.S, (Height - s) / 2, s, s); } }
    RectangleF Plus { get { float s = 30 * UI.S; return new RectangleF(Width - s - 1, (Height - s) / 2, s, s); } }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        int h = Minus.Contains(e.Location) ? -1 : Plus.Contains(e.Location) ? 1 : 0;
        if (h != hot) { hot = h; Cursor = h != 0 ? Cursors.Hand : Cursors.Default; Invalidate(); }
    }
    protected override void OnMouseLeave(EventArgs e) { hot = 0; Invalidate(); }
    protected override void OnMouseDown(MouseEventArgs e)
    {
        int d = Minus.Contains(e.Location) ? -1 : Plus.Contains(e.Location) ? 1 : 0;
        if (d == 0) return;
        Value = Math.Max(Min, Math.Min(Max, Value + d));
        Invalidate();
        if (Changed != null) Changed(this, EventArgs.Empty);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics; UI.Hq(g);
        using (StringFormat sf = new StringFormat { LineAlignment = StringAlignment.Center })
        using (Font f = UI.F(10, false)) using (SolidBrush b = new SolidBrush(UI.Text))
            g.DrawString(Caption, f, b, new RectangleF(0, 0, Width, Height), sf);
        foreach (int i in new[] { -1, 1 })
        {
            RectangleF r = i < 0 ? Minus : Plus;
            using (SolidBrush b = new SolidBrush(hot == i ? UI.Mix(UI.Card2, Color.White, 0.15f) : UI.Card2)) g.FillEllipse(b, r);
            using (Font f = UI.F(12, true)) UI.Centered(g, i < 0 ? "−" : "+", f, UI.Text, r);
        }
        using (Font f = UI.F(11, true)) UI.Centered(g, Value.ToString(), f, UI.Text, new RectangleF(Minus.Right, 0, Plus.X - Minus.Right, Height));
    }
}

class Renamer : Form
{
    [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)] static extern int SetWindowTheme(IntPtr h, string app, string id);

    static readonly string[] CaseLabels = { "Wie es ist", "klein", "GROSS", "Wie Titel" };
    static readonly string[] SortLabels = { "Name", "Datum", "Größe" };

    readonly List<Entry> entries = new List<Entry>();
    readonly List<RectangleF> fieldRects = new List<RectangleF>();
    readonly TextBox pattern, find, replace;
    readonly Toggle regex = new Toggle("Regulärer Ausdruck");
    readonly Btn[] caseBtns = new Btn[4], sortBtns = new Btn[3];
    readonly Spinner start = new Spinner("Nummer ab", 1, 0, 9999), digits = new Spinner("Stellen", 2, 1, 6);
    readonly Btn add = new Btn("Dateien hinzufügen"), clear = new Btn("Leeren"), go = new Btn("Umbenennen"), undo = new Btn("Rückgängig");
    readonly ListBox list = new ListBox();
    List<KeyValuePair<string, string>> lastRun;
    int caseMode, sortMode;
    string status;

    public Renamer()
    {
        Text = "Umbenenner";
        Icon = UI.AppIcon();
        BackColor = UI.Bg;
        ClientSize = new Size(UI.P(860), UI.P(700));
        FormBorderStyle = FormBorderStyle.FixedSingle;
        MaximizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        DoubleBuffered = true;
        AllowDrop = true;
        KeyPreview = true;

        pattern = Field(104, "{name}");
        find = Field(196, "");
        replace = Field(270, "");
        regex.Size = new Size(UI.P(310), UI.P(32));
        regex.Location = new Point(UI.P(22), UI.P(314));
        regex.Font = UI.F(9.5f, false);
        regex.Changed += delegate { Preview(); };
        Controls.Add(regex);
        for (int i = 0; i < 4; i++)
        {
            int idx = i;
            Btn b = new Btn(CaseLabels[i]) { Font = UI.F(9, true), Size = new Size(UI.P(74), UI.P(34)) };
            b.Location = new Point(UI.P(22) + i * UI.P(79), UI.P(382));
            b.Click += delegate { caseMode = idx; Preview(); };
            caseBtns[i] = b; Controls.Add(b);
        }
        start.Size = digits.Size = new Size(UI.P(310), UI.P(38));
        start.Location = new Point(UI.P(22), UI.P(448));
        digits.Location = new Point(UI.P(22), UI.P(490));
        start.Changed += delegate { Preview(); };
        digits.Changed += delegate { Preview(); };
        Controls.Add(start); Controls.Add(digits);
        for (int i = 0; i < 3; i++)
        {
            int idx = i;
            Btn b = new Btn(SortLabels[i]) { Font = UI.F(9, true), Size = new Size(UI.P(100), UI.P(34)) };
            b.Location = new Point(UI.P(22) + i * UI.P(105), UI.P(562));
            b.Click += delegate { sortMode = idx; Preview(); };
            sortBtns[i] = b; Controls.Add(b);
        }

        list.Location = new Point(UI.P(352), UI.P(84));
        list.Size = new Size(UI.P(486), UI.P(512));
        list.BorderStyle = BorderStyle.None;
        list.BackColor = UI.Card;
        list.DrawMode = DrawMode.OwnerDrawFixed;
        list.ItemHeight = UI.P(46);
        list.IntegralHeight = false;
        list.DrawItem += DrawRow;
        list.HandleCreated += delegate { SetWindowTheme(list.Handle, "DarkMode_Explorer", null); };
        list.KeyDown += delegate(object s, KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Delete && list.SelectedIndex >= 0) { entries.RemoveAt(list.SelectedIndex); Preview(); }
        };
        Controls.Add(list);

        add.Size = new Size(UI.P(170), UI.P(46));
        clear.Size = undo.Size = new Size(UI.P(120), UI.P(46));
        go.Size = new Size(UI.P(200), UI.P(46));
        add.Location = new Point(UI.P(22), UI.P(630));
        clear.Location = new Point(UI.P(200), UI.P(630));
        undo.Location = new Point(UI.P(510), UI.P(630));
        go.Location = new Point(UI.P(638), UI.P(630));
        go.Accent = Color.FromArgb(0, 184, 148);
        go.Font = UI.F(12, true);
        add.Click += delegate { Browse(); };
        clear.Click += delegate { entries.Clear(); Preview(); };
        go.Click += delegate { Apply(); };
        undo.Click += delegate { Undo(); };
        Controls.AddRange(new Control[] { add, clear, go, undo });

        AddPaths(Environment.GetCommandLineArgs().Skip(1).Where(a => !a.StartsWith("--")));
        int demo = Array.IndexOf(Environment.GetCommandLineArgs(), "--muster");
        if (demo > 0) pattern.Text = Environment.GetCommandLineArgs()[demo + 1];
        Shown += delegate { pattern.Select(pattern.Text.Length, 0); };
        Preview();
    }

    TextBox Field(int y, string text)
    {
        RectangleF box = new RectangleF(22 * UI.S, y * UI.S, 310 * UI.S, 40 * UI.S);
        fieldRects.Add(box);
        TextBox t = new TextBox
        {
            BorderStyle = BorderStyle.None, BackColor = UI.Card2, ForeColor = UI.Text, Font = UI.F(11, false), Text = text,
            Location = new Point(UI.P(36), UI.P(y + 10)), Width = UI.P(282)
        };
        t.TextChanged += delegate { Preview(); };
        Controls.Add(t);
        return t;
    }

    protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); UI.Dark(this); }
    protected override void OnKeyDown(KeyEventArgs e) { if (e.KeyCode == Keys.Escape) Close(); base.OnKeyDown(e); }

    protected override void OnDragEnter(DragEventArgs e)
    {
        if (e.Data.GetDataPresent(DataFormats.FileDrop)) { e.Effect = DragDropEffects.Copy; list.BackColor = UI.Card2; }
    }
    protected override void OnDragLeave(EventArgs e) { list.BackColor = UI.Card; }
    protected override void OnDragDrop(DragEventArgs e)
    {
        list.BackColor = UI.Card;
        AddPaths((string[])e.Data.GetData(DataFormats.FileDrop));
        Preview();
    }

    void Browse()
    {
        using (OpenFileDialog d = new OpenFileDialog { Multiselect = true, Title = "Dateien zum Umbenennen" })
            if (d.ShowDialog(this) == DialogResult.OK) { AddPaths(d.FileNames); Preview(); }
    }

    void AddPaths(IEnumerable<string> paths)
    {
        foreach (string p in paths)
        {
            if (Directory.Exists(p)) { foreach (string f in Directory.GetFiles(p)) AddFile(f); }
            else if (File.Exists(p)) AddFile(p);
        }
    }

    void AddFile(string f)
    {
        if (entries.Any(e => string.Equals(e.Path, f, StringComparison.OrdinalIgnoreCase))) return;
        FileInfo fi = new FileInfo(f);
        entries.Add(new Entry { Path = f, Size = fi.Length, Date = TakenDate(f, fi.LastWriteTime) });
    }

    // Bei Fotos das Aufnahmedatum, sonst das Änderungsdatum
    static DateTime TakenDate(string f, DateTime fallback)
    {
        string ext = Path.GetExtension(f).ToLowerInvariant();
        if (ext != ".jpg" && ext != ".jpeg" && ext != ".tif" && ext != ".tiff") return fallback;
        try
        {
            using (FileStream fs = new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.Read))
            using (Image img = Image.FromStream(fs, false, false))
            {
                if (!img.PropertyIdList.Contains(0x9003)) return fallback;
                string s = System.Text.Encoding.ASCII.GetString(img.GetPropertyItem(0x9003).Value).Trim('\0', ' ');
                DateTime d;
                if (DateTime.TryParseExact(s, "yyyy:MM:dd HH:mm:ss", null, System.Globalization.DateTimeStyles.None, out d)) return d;
            }
        }
        catch { }
        return fallback;
    }

    static string ApplyCase(string s, int mode)
    {
        if (mode == 1) return s.ToLowerInvariant();
        if (mode == 2) return s.ToUpperInvariant();
        if (mode == 3) return Regex.Replace(s.ToLowerInvariant(), @"(^|[\s_\-\.])(\p{L})", m => m.Groups[1].Value + m.Groups[2].Value.ToUpperInvariant());
        return s;
    }

    void Preview()
    {
        IEnumerable<Entry> ordered = sortMode == 1 ? entries.OrderBy(e => e.Date) : sortMode == 2 ? entries.OrderBy(e => e.Size) : entries.OrderBy(e => e.OldName, StringComparer.CurrentCultureIgnoreCase);
        List<Entry> sorted = ordered.ToList();
        entries.Clear(); entries.AddRange(sorted);
        string regexError = null;
        Regex rx = null;
        if (regex.On && find.Text.Length > 0)
        {
            try { rx = new Regex(find.Text, RegexOptions.IgnoreCase); } catch (Exception ex) { regexError = ex.Message; }
        }
        char[] bad = Path.GetInvalidFileNameChars();
        int n = start.Value;
        foreach (Entry e in entries)
        {
            string baseName = Path.GetFileNameWithoutExtension(e.Path), ext = Path.GetExtension(e.Path);
            string folder = Path.GetFileName(Path.GetDirectoryName(e.Path));
            string name = pattern.Text.Length == 0 ? "{name}" : pattern.Text;
            name = name.Replace("{name}", baseName).Replace("{nr}", n.ToString(new string('0', digits.Value)))
                       .Replace("{datum}", e.Date.ToString("yyyy-MM-dd")).Replace("{zeit}", e.Date.ToString("HH-mm-ss")).Replace("{ordner}", folder);
            if (find.Text.Length > 0)
            {
                if (rx != null) name = rx.Replace(name, replace.Text);
                else if (!regex.On) name = Regex.Replace(name, Regex.Escape(find.Text), replace.Text.Replace("$", "$$"), RegexOptions.IgnoreCase);
            }
            name = ApplyCase(name, caseMode).Trim();
            e.NewName = name + (caseMode == 1 ? ext.ToLowerInvariant() : caseMode == 2 ? ext.ToUpperInvariant() : ext);
            e.Problem = null;
            if (name.Length == 0) e.Problem = "Name ist leer";
            else if (e.NewName.IndexOfAny(bad) >= 0) e.Problem = "Ungültiges Zeichen";
            n++;
        }
        // Doppelte Namen und schon vorhandene Dateien
        foreach (var grp in entries.GroupBy(e => Path.Combine(Path.GetDirectoryName(e.Path), e.NewName).ToLowerInvariant()))
            if (grp.Count() > 1) foreach (Entry e in grp) if (e.Problem == null) e.Problem = "Name doppelt";
        HashSet<string> own = new HashSet<string>(entries.Select(e => e.Path.ToLowerInvariant()));
        foreach (Entry e in entries)
        {
            if (e.Problem != null || !e.Changed) continue;
            string target = Path.Combine(Path.GetDirectoryName(e.Path), e.NewName);
            if (File.Exists(target) && !own.Contains(target.ToLowerInvariant()) && !string.Equals(target, e.Path, StringComparison.OrdinalIgnoreCase)) e.Problem = "Gibt es schon";
        }
        status = regexError != null ? "Fehler im regulären Ausdruck" : null;

        int sel = list.SelectedIndex;
        list.BeginUpdate();
        list.Items.Clear();
        foreach (Entry e in entries) list.Items.Add(e.OldName);
        if (sel >= 0 && sel < list.Items.Count) list.SelectedIndex = sel;
        list.EndUpdate();
        for (int i = 0; i < 4; i++) caseBtns[i].Accent = i == caseMode ? Color.FromArgb(108, 92, 231) : Color.Empty;
        for (int i = 0; i < 3; i++) sortBtns[i].Accent = i == sortMode ? Color.FromArgb(108, 92, 231) : Color.Empty;
        list.Visible = entries.Count > 0;
        go.Enabled = entries.Any(e => e.Changed) && entries.All(e => e.Problem == null) && regexError == null;
        undo.Enabled = lastRun != null;
        Invalidate();
    }

    // Zweistufig umbenennen, damit auch Tauschen (a→b, b→a) klappt.
    public static List<KeyValuePair<string, string>> MoveAll(List<KeyValuePair<string, string>> plan)
    {
        List<KeyValuePair<string, string>> done = new List<KeyValuePair<string, string>>();
        List<KeyValuePair<string, string>> temp = new List<KeyValuePair<string, string>>();
        try
        {
            foreach (var p in plan)
            {
                string t = Path.Combine(Path.GetDirectoryName(p.Key), ".umbenenner-" + Guid.NewGuid().ToString("N").Substring(0, 8) + Path.GetExtension(p.Key));
                File.Move(p.Key, t);
                temp.Add(new KeyValuePair<string, string>(t, p.Value));
                done.Add(new KeyValuePair<string, string>(p.Key, t));
            }
            List<KeyValuePair<string, string>> result = new List<KeyValuePair<string, string>>();
            for (int i = 0; i < temp.Count; i++)
            {
                File.Move(temp[i].Key, temp[i].Value);
                result.Add(new KeyValuePair<string, string>(plan[i].Key, temp[i].Value));
            }
            return result;
        }
        catch
        {
            // Bei Problemen alles zurück an den alten Platz
            foreach (var d in done) { try { if (File.Exists(d.Value)) File.Move(d.Value, d.Key); } catch { } }
            for (int i = 0; i < temp.Count; i++) { try { if (!File.Exists(plan[i].Key) && File.Exists(temp[i].Value)) File.Move(temp[i].Value, plan[i].Key); } catch { } }
            throw;
        }
    }

    void Apply()
    {
        List<KeyValuePair<string, string>> plan = entries.Where(e => e.Changed)
            .Select(e => new KeyValuePair<string, string>(e.Path, Path.Combine(Path.GetDirectoryName(e.Path), e.NewName))).ToList();
        if (plan.Count == 0) return;
        try
        {
            lastRun = MoveAll(plan);
            Dictionary<string, string> map = lastRun.ToDictionary(p => p.Key, p => p.Value, StringComparer.OrdinalIgnoreCase);
            foreach (Entry e in entries) { string nw; if (map.TryGetValue(e.Path, out nw)) e.Path = nw; }
            pattern.Text = "{name}"; find.Text = ""; replace.Text = ""; caseMode = 0;
            Preview();
            status = plan.Count + (plan.Count == 1 ? " Datei" : " Dateien") + " umbenannt.";
        }
        catch (Exception ex) { status = "Hat nicht geklappt, nichts wurde geändert: " + ex.Message; }
        Invalidate();
    }

    void Undo()
    {
        if (lastRun == null) return;
        try
        {
            List<KeyValuePair<string, string>> back = lastRun.Select(p => new KeyValuePair<string, string>(p.Value, p.Key)).ToList();
            MoveAll(back);
            Dictionary<string, string> map = back.ToDictionary(p => p.Key, p => p.Value, StringComparer.OrdinalIgnoreCase);
            foreach (Entry e in entries) { string old; if (map.TryGetValue(e.Path, out old)) e.Path = old; }
            status = "Rückgängig gemacht. Alles heißt wieder wie vorher.";
            lastRun = null;
            Preview();
            status = "Rückgängig gemacht. Alles heißt wieder wie vorher.";
        }
        catch (Exception ex) { status = "Rückgängig ging nicht: " + ex.Message; }
        Invalidate();
    }

    void DrawRow(object sender, DrawItemEventArgs e)
    {
        if (e.Index < 0 || e.Index >= entries.Count) return;
        Entry it = entries[e.Index];
        Graphics g = e.Graphics; UI.Hq(g);
        float u = UI.S;
        Rectangle b = e.Bounds;
        bool sel = (e.State & DrawItemState.Selected) != 0;
        using (SolidBrush bg = new SolidBrush(sel ? UI.Card2 : UI.Card)) g.FillRectangle(bg, b);
        using (Pen line = new Pen(Color.FromArgb(14, 255, 255, 255))) g.DrawLine(line, b.X, b.Bottom - 1, b.Right, b.Bottom - 1);
        using (StringFormat sf = new StringFormat { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap })
        {
            using (Font f = UI.F(8.5f, false)) using (SolidBrush tb = new SolidBrush(UI.Dim))
                g.DrawString(it.OldName, f, tb, new RectangleF(b.X + 14 * u, b.Y + 5 * u, b.Width - 28 * u, 18 * u), sf);
            Color c = it.Problem != null ? Color.FromArgb(255, 120, 120) : it.Changed ? Color.FromArgb(120, 230, 170) : UI.Text;
            string text = (it.Changed || it.Problem != null ? "→  " : "") + it.NewName + (it.Problem != null ? "   (" + it.Problem + ")" : "");
            using (Font f = UI.F(10.5f, it.Changed)) using (SolidBrush tb = new SolidBrush(c))
                g.DrawString(text, f, tb, new RectangleF(b.X + 14 * u, b.Y + 21 * u, b.Width - 28 * u, 22 * u), sf);
        }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics; UI.Hq(g);
        float u = UI.S;
        using (Font f = UI.F(18, true)) using (SolidBrush b = new SolidBrush(UI.Text)) g.DrawString("Umbenenner", f, b, 20 * u, 16 * u);
        using (Font f = UI.F(9.5f, false)) using (SolidBrush b = new SolidBrush(UI.Dim)) g.DrawString("Dateien rechts reinziehen. Du siehst sofort, wie sie heißen werden. Umbenannt wird erst beim Klick.", f, b, 23 * u, 52 * u);

        foreach (RectangleF r in fieldRects)
            using (GraphicsPath p = UI.Round(r, 12 * u)) using (SolidBrush b = new SolidBrush(UI.Card2)) g.FillPath(b, p);
        using (Font f = UI.F(9, true)) using (SolidBrush b = new SolidBrush(UI.Dim))
        {
            g.DrawString("NEUER NAME", f, b, 22 * u, 84 * u);
            g.DrawString("SUCHEN", f, b, 22 * u, 176 * u);
            g.DrawString("ERSETZEN DURCH", f, b, 22 * u, 250 * u);
            g.DrawString("SCHREIBWEISE", f, b, 22 * u, 360 * u);
            g.DrawString("NUMMERIERUNG", f, b, 22 * u, 428 * u);
            g.DrawString("REIHENFOLGE", f, b, 22 * u, 540 * u);
        }
        using (Font f = UI.F(8.5f, false)) using (SolidBrush b = new SolidBrush(Color.FromArgb(120, 120, 145)))
            g.DrawString("Platzhalter:  {name}  {nr}  {datum}  {zeit}  {ordner}", f, b, 22 * u, 148 * u);

        if (entries.Count == 0)
        {
            RectangleF r = new RectangleF(352 * u, 84 * u, 486 * u, 512 * u);
            using (GraphicsPath p = UI.Round(r, 16 * u)) using (Pen pen = new Pen(Color.FromArgb(70, 255, 255, 255), 2 * u) { DashStyle = DashStyle.Dash }) g.DrawPath(pen, p);
            using (Font f = UI.F(12, true)) UI.Centered(g, "Dateien oder einen Ordner hier reinziehen", f, UI.Text, new RectangleF(r.X, r.Y + r.Height / 2 - 30 * u, r.Width, 30 * u));
            using (Font f = UI.F(9.5f, false)) UI.Centered(g, "oder unten auf „Dateien hinzufügen“ klicken", f, UI.Dim, new RectangleF(r.X, r.Y + r.Height / 2, r.Width, 26 * u));
        }
        int changed = entries.Count(x => x.Changed), problems = entries.Count(x => x.Problem != null);
        string s = status ?? (entries.Count == 0 ? "" : entries.Count + " Dateien  ·  " + changed + " bekommen einen neuen Namen" + (problems > 0 ? "  ·  " + problems + " Probleme" : ""));
        using (Font f = UI.F(9.5f, false)) using (SolidBrush b = new SolidBrush(problems > 0 && status == null ? Color.FromArgb(255, 140, 140) : UI.Dim))
            g.DrawString(s, f, b, 352 * u, 602 * u);
    }
}
