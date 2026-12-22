using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;

public static class MtNative {
    [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int val, int size);
    // Dark title bar to match the dark theme (attribute 20 on current Windows 10/11, 19 on early 20H1 builds).
    public static void DarkTitle(IntPtr h, bool on) {
        int v = on ? 1 : 0;
        try {
            if (DwmSetWindowAttribute(h, 20, ref v, 4) != 0) DwmSetWindowAttribute(h, 19, ref v, 4);
        } catch { }
    }

    public static GraphicsPath Round(RectangleF r, float rad) {
        GraphicsPath p = new GraphicsPath();
        if (rad <= 0.5f) { p.AddRectangle(r); return p; }
        float d = rad * 2;
        p.AddArc(r.X, r.Y, d, d, 180, 90);
        p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }
}

public class MtTimerForm : Form {
    public event EventHandler SwitchViewRequested;

    protected override void WndProc(ref Message message) {
        const int WM_SYSCOMMAND = 0x0112, SC_MINIMIZE = 0xF020, SC_MAXIMIZE = 0xF030;
        long command = message.WParam.ToInt64() & 0xFFF0;
        if (message.Msg == WM_SYSCOMMAND && SwitchViewRequested != null &&
            ((MinimizeBox && command == SC_MINIMIZE) || (MaximizeBox && command == SC_MAXIMIZE))) {
            SwitchViewRequested(this, EventArgs.Empty);
            return;
        }
        base.WndProc(ref message);
    }
}

// Flicker-free surface that the timer paints itself.
public class MtCanvas : Panel {
    public MtCanvas() {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                 ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
    }
}

// NumericUpDown otherwise ignores an increment at its limit without feedback.
public class MtSpeakerCount : NumericUpDown {
    public event System.ComponentModel.CancelEventHandler Increasing;
    public override void UpButton() {
        var args = new System.ComponentModel.CancelEventArgs();
        if (Increasing != null) Increasing(this, args);
        if (!args.Cancel) base.UpButton();
    }
}

// Native keyboard and accessibility behavior with custom painting.
public class MtButton : Button {
    public Color Fill = Color.White, Fore = Color.Black, Border = Color.Empty, HoverFill = Color.Empty, PressFill = Color.Empty;
    public string Glyph = "";
    public int Radius = 4;
    public bool RightIsInputKey;

    // Let the timer form's KeyPreview receive Right before focus navigation.
    protected override bool IsInputKey(Keys keyData) {
        return (RightIsInputKey && keyData == Keys.Right) || base.IsInputKey(keyData);
    }
    private bool hover, press;

    public MtButton() {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                 ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        TabStop = true;
        FlatStyle = FlatStyle.Flat;
        FlatAppearance.BorderSize = 0;
        Cursor = Cursors.Hand;
    }

    public void SetColors(Color fill, Color fore, Color border, Color hoverFill, Color pressFill) {
        Fill = fill; Fore = fore; Border = border; HoverFill = hoverFill; PressFill = pressFill;
        Invalidate();
    }

    protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { hover = false; press = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnMouseDown(MouseEventArgs e) { press = true; Invalidate(); base.OnMouseDown(e); }
    protected override void OnMouseUp(MouseEventArgs e) { press = false; Invalidate(); base.OnMouseUp(e); }
    protected override void OnTextChanged(EventArgs e) { Invalidate(); base.OnTextChanged(e); }
    protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
    protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }

    protected override void OnPaint(PaintEventArgs e) {
        Graphics g = e.Graphics;
        g.Clear(Parent != null ? Parent.BackColor : BackColor);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        Color f = Fill;
        if (press && PressFill != Color.Empty) f = PressFill;
        else if (hover && HoverFill != Color.Empty) f = HoverFill;
        if (!Enabled) f = Parent.BackColor;
        RectangleF r = new RectangleF(0.5f, 0.5f, Width - 2f, Height - 2f);
        using (GraphicsPath p = MtNative.Round(r, Math.Min(Radius, Height / 2f - 1))) {
            using (SolidBrush b = new SolidBrush(f)) g.FillPath(b, p);
            if (Border != Color.Empty) using (Pen pen = new Pen(Border, 1f)) g.DrawPath(pen, p);
        }
        g.SmoothingMode = SmoothingMode.None;
        Color ink = Enabled ? Fore : SystemColors.GrayText;
        if (String.IsNullOrEmpty(Glyph)) {
            TextRenderer.DrawText(g, Text, Font, ClientRectangle, ink,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter |
                TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
        } else {
            DrawGlyph(g, ink);
        }
        if (Focused && ShowFocusCues) {
            Rectangle focus = ClientRectangle;
            focus.Inflate(-5, -5);
            ControlPaint.DrawFocusRectangle(g, focus, Fore, f);
        }
    }

    private void DrawGlyph(Graphics g, Color ink) {
        float x = Width / 2f, y = Height / 2f, r = Math.Min(Width, Height) * 0.23f;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using (Pen pen = new Pen(ink, Math.Max(1.5f, Height / 18f)))
        using (SolidBrush brush = new SolidBrush(ink)) {
            pen.StartCap = LineCap.Round;
            pen.EndCap = LineCap.Round;
            switch (Glyph) {
                case "play":
                    g.FillPolygon(brush, new PointF[] { new PointF(x-r*0.65f,y-r), new PointF(x+r,y), new PointF(x-r*0.65f,y+r) });
                    break;
                case "pause":
                    g.FillRectangle(brush, x-r, y-r, r*0.65f, r*2);
                    g.FillRectangle(brush, x+r*0.35f, y-r, r*0.65f, r*2);
                    break;
                case "next":
                    g.FillPolygon(brush, new PointF[] { new PointF(x-r,y-r), new PointF(x+r*0.45f,y), new PointF(x-r,y+r) });
                    g.DrawLine(pen, x+r, y-r, x+r, y+r);
                    break;
                case "stop":
                    g.FillRectangle(brush, x-r, y-r, r*2, r*2);
                    break;
                case "wrap":
                    g.DrawEllipse(pen, x-r, y-r, r*2, r*2);
                    g.DrawLine(pen, x, y-r*0.6f, x, y);
                    g.DrawLine(pen, x, y, x+r*0.5f, y+r*0.3f);
                    break;
                case "undo":
                    g.DrawArc(pen, x-r, y-r*0.3f, r*2, r*1.3f, 180, 250);
                    g.FillPolygon(brush, new PointF[] { new PointF(x-r*1.2f,y+r*0.35f), new PointF(x-r*0.4f,y-r*0.25f), new PointF(x-r*0.4f,y+r*0.95f) });
                    break;
            }
        }
        g.SmoothingMode = SmoothingMode.None;
    }
}
