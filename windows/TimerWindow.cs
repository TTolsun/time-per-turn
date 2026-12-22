using System;
using System.Drawing;
using System.Threading;
using System.Windows.Forms;

internal sealed partial class TimerWindow : MtTimerForm {
    readonly Preferences prefs;
    readonly EventWaitHandle signal;
    internal Meeting meeting;
    readonly System.Windows.Forms.Timer pulse = new System.Windows.Forms.Timer { Interval = 150 };
    readonly MtButton run = Button("Start"), next = Button("Next"), undo = Button("Undo"),
        settings = Button("Settings"), light = Button("☀"), dark = Button("☾");
    readonly float scale;
    Size normal;
    bool bar, dragging, ready;
    Point drag;
    internal Action Persist;
    internal bool IsBar { get { return bar; } }
    static MtButton Button(string text) {
        return new MtButton { Text = text, RightIsInputKey = true };
    }
    int S(double v) { return (int)Math.Round(v * scale); }
    internal TimerWindow(Preferences options, EventWaitHandle launchSignal) {
        prefs = options;
        Persist = prefs.Save;
        signal = launchSignal;
        meeting = new Meeting(prefs.Speakers, prefs.WrapMinutes, () => DateTime.Now);
        meeting.ConfirmOvertime = () => Confirm("The meeting end time has passed. Track overtime?");
        meeting.ChooseWrap = ChooseWrap;
        using (Graphics g = CreateGraphics()) scale = g.DpiX / 96f;
        DoubleBuffered = true;
        ResizeRedraw = true;
        KeyPreview = true;
        MaximizeBox = false;
        Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        Font = new Font("Segoe UI", S(13), FontStyle.Regular, GraphicsUnit.Pixel);
        light.Font = dark.Font = new Font("Segoe UI Symbol", S(18), FontStyle.Regular, GraphicsUnit.Pixel);
        light.AccessibleName = "Light theme";
        dark.AccessibleName = "Dark theme";
        Controls.AddRange(new Control[] { run, next, undo, settings, light, dark });
        run.Click += delegate { Act(Keys.Space); };
        next.Click += delegate { Act(Keys.N); };
        undo.Click += delegate { Act(Keys.Control | Keys.Z); };
        settings.Click += delegate { Act(Keys.S); };
        light.Click += delegate { Theme("light"); };
        dark.Click += delegate { Theme("dark"); };
        SwitchViewRequested += delegate { Act(Keys.B); };
        MouseDoubleClick += delegate { if (bar) Act(Keys.B); };
        MouseDown += delegate(object sender, MouseEventArgs e) {
            if (bar && e.Button == MouseButtons.Left) { dragging = Capture = true; drag = e.Location; }
        };
        MouseMove += delegate {
            if (dragging && Capture) Location = Point.Subtract(Cursor.Position, new Size(drag));
        };
        MouseUp += delegate { dragging = Capture = false; };
        StartPosition = FormStartPosition.Manual;
        ClientSize = new Size(S(380), S(328));
        normal = Size;
        ready = true;
        View(prefs.Bar);
        Rectangle area = Screen.FromPoint(Cursor.Position).WorkingArea;
        Location = new Point(area.Right - Width - S(16), area.Top + S(16));
        Shown += delegate { Colors(); RefreshState(); };
        pulse.Tick += delegate { RefreshState(); };
        pulse.Start();
        FormClosed += delegate { pulse.Dispose(); Save(); };
    }
    void Save() {
        try { Persist(); }
        catch (Exception ex) { MessageBox.Show("Could not save settings.\n" + ex.Message, "Time per Turn"); }
    }
    void Theme(string name) {
        prefs.Theme = name;
        Colors();
        Save();
    }
    void View(bool value) {
        Point location = Location;
        if (!bar && value) normal = Size;
        bar = prefs.Bar = value;
        MinimumSize = Size.Empty;
        MinimizeBox = !bar;
        MaximizeBox = bar;
        TopMost = bar || prefs.TopMost;
        MinimumSize = SizeFromClientSize(new Size(S(360), S(bar ? 82 : 295)));
        Size = bar ? new Size(normal.Width, MinimumSize.Height) : normal;
        Location = location;
        settings.Visible = light.Visible = dark.Visible = !bar;
        Colors();
        RefreshState();
    }
    internal void Act(Keys key) {
        switch (key) {
            case Keys.Space: meeting.Toggle(); break;
            case Keys.N: case Keys.Right: meeting.Next(); break;
            case Keys.Control | Keys.Z: meeting = meeting.Restore(); break;
            case Keys.R:
                if (meeting.Started && !meeting.Closing && Confirm("Reset this speaker's timer?")) meeting.Reset();
                break;
            case Keys.S: EditSettings(); break;
            case Keys.D: Theme(prefs.Theme == "dark" ? "light" : "dark"); break;
            case Keys.B: View(!bar); Save(); break;
            case Keys.Escape: if (bar) { View(false); Save(); } break;
        }
        RefreshState();
    }
    protected override bool ProcessCmdKey(ref Message msg, Keys key) {
        switch (key) {
            case Keys.Space: case Keys.N: case Keys.Right: case Keys.Control | Keys.Z:
            case Keys.R: case Keys.S: case Keys.D: case Keys.B: case Keys.Escape:
                Act(key); return true;
            default: return base.ProcessCmdKey(ref msg, key);
        }
    }
    bool Confirm(string text) {
        return MessageBox.Show(this, text, "Time per Turn", MessageBoxButtons.YesNo,
            MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) == DialogResult.Yes;
    }
    bool? ChooseWrap(int n, double keep, double use) {
        var choice = MessageBox.Show(this, String.Format(
            "Use wrap-up time for {0} remaining speaker(s)?\n\nYes — Use wrap-up time ({1} each)\nNo — Keep wrap-up ({2} each)",
            n, Meeting.Format(use), Meeting.Format(keep)), "Wrap-up", MessageBoxButtons.YesNoCancel,
            MessageBoxIcon.Question, MessageBoxDefaultButton.Button2);
        if (choice == DialogResult.Cancel) return null;
        return choice == DialogResult.Yes;
    }
    string Heading { get { return meeting.Closing ? "Wrap-up" : "Speaker " + (meeting.Index + 1); } }
    void RefreshState() {
        string title = meeting.Display + " · " + Heading + " · Time per Turn";
        if (Text != title) Text = title;
        run.Visible = !meeting.Closing;
        next.Visible = meeting.Running || meeting.Closing;
        undo.Enabled = meeting.CanUndo;
        undo.Visible = !bar || meeting.CanUndo;
        run.Text = meeting.Running ? "Pause" : meeting.Started ? "Resume" : "Start";
        next.Text = meeting.Closing || (meeting.Last && meeting.Wrap == 0) ? "Finish" :
            meeting.Last ? "Wrap-up" : "Next";
        run.AccessibleName = run.Text;
        next.AccessibleName = next.Text;
        run.Glyph = bar ? (meeting.Running ? "pause" : "play") : "";
        next.Glyph = bar ? (next.Text == "Next" ? "next" : next.Text == "Finish" ? "stop" : "wrap") : "";
        undo.Glyph = bar ? "undo" : "";
        Arrange();
        Invalidate();
    }
    protected override void OnResize(EventArgs e) { base.OnResize(e); if (ready) Arrange(); }
    void Arrange() {
        int w = ClientSize.Width, h = ClientSize.Height;
        if (bar) {
            int x = w - S(8);
            foreach (var b in new[] { undo, next, run }) if (b.Visible) {
                x -= S(34);
                b.SetBounds(x, (h - S(30)) / 2, S(30), S(30));
            }
            return;
        }
        int width = (w - S(56)) / 3;
        int y = h - S(101);
        bool both = meeting.Running;
        run.SetBounds(S(20), y, both ? width : width * 2 + S(8), S(40));
        next.SetBounds(meeting.Closing ? S(20) : S(28) + width, y,
            meeting.Closing ? width * 2 + S(8) : width, S(40));
        undo.SetBounds(w - S(20) - width, y, width, S(40));
        settings.SetBounds(S(16), h - S(39), S(86), S(30));
        light.SetBounds(w - S(82), h - S(39), S(32), S(30));
        dark.SetBounds(w - S(48), h - S(39), S(32), S(30));
    }
}
