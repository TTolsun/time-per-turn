using System;
using System.Drawing;
using System.Windows.Forms;

internal sealed partial class TimerWindow {
    Color ink, muted, line, band;
    static readonly Color blue = Color.FromArgb(2,74,216);
    static readonly Color navy = Color.FromArgb(22,31,49);
    void Colors() {
        bool dim = bar || prefs.Theme == "dark";
        BackColor = bar ? navy : dim ? Color.FromArgb(26,27,31) : Color.White;
        ink = dim ? Color.White : Color.FromArgb(26,26,26);
        muted = dim ? Color.FromArgb(185,191,202) : Color.FromArgb(86,96,112);
        line = dim ? Color.FromArgb(64,68,77) : Color.FromArgb(220,224,231);
        band = dim ? Color.FromArgb(34,36,41) : Color.FromArgb(247,249,252);
        MtNative.DarkTitle(Handle, dim);
        foreach (MtButton b in Controls) {
            bool primary = b == run || (b == light && !dim) || (b == dark && dim);
            b.SetColors(primary ? blue : BackColor, primary ? Color.White : ink, primary ? blue : line,
                primary ? Color.RoyalBlue : line, primary ? Color.MidnightBlue : band);
        }
        Invalidate(true);
    }
    const TextFormatFlags Flags = TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter |
        TextFormatFlags.HorizontalCenter | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix;
    void Caption(Graphics g, string text, int px, Color color, int x, int y, int w, int h, bool bold = false) {
        if (w <= 0 || h <= 0) return;
        using (var font = new Font("Segoe UI", S(px), bold ? FontStyle.Bold : FontStyle.Regular, GraphicsUnit.Pixel))
            TextRenderer.DrawText(g, text, font, new Rectangle(x,y,w,h), color, Flags | TextFormatFlags.EndEllipsis);
    }
    void Clock(Graphics g, Rectangle rect) {
        if (rect.Width < 10 || rect.Height < 10) return;
        string value = meeting.Display;
        Color color = meeting.Remaining > -15 ? ink : bar || prefs.Theme == "dark" ?
            Color.FromArgb(255,166,133) : Color.FromArgb(176,65,38);
        using (var sample = new Font("Segoe UI", 100, FontStyle.Bold, GraphicsUnit.Pixel)) {
            Size size = TextRenderer.MeasureText(g, value, sample, Size.Empty, Flags);
            float px = Math.Min(98f * rect.Width / size.Width, 96f * rect.Height / sample.GetHeight(g));
            using (var font = new Font(sample.FontFamily, Math.Max(1, px), FontStyle.Bold, GraphicsUnit.Pixel))
                TextRenderer.DrawText(g, value, font, rect, color, Flags);
        }
    }
    static void Fill(Graphics g, Color color, int x, int y, int w, int h) {
        using (var brush = new SolidBrush(color)) g.FillRectangle(brush, x, y, w, h);
    }
    string Status {
        get {
            if (meeting.Closing) return meeting.Left > 0 ? "Wrap-up" : "Overtime";
            if (!meeting.Started) return "Ready";
            if (!meeting.Running) return "Paused";
            return meeting.Remaining > 0 ? "Running" : "Overtime";
        }
    }
    string Hint {
        get {
            double r = meeting.Remaining;
            if (meeting.Closing && r <= 0) return "Meeting end time reached";
            if (meeting.Finished)
                return "Meeting finished · Ctrl+Z to undo";
            if (meeting.Closing || (meeting.Running && r > 0 && (r <= 60 || r <= meeting.Budget * .3)))
                return r > 60 ? Math.Ceiling(r / 60) + " min left" :
                    r > 59 ? "1 min left" : Math.Ceiling(r) + " sec left";
            if (meeting.Recent) return "Ctrl+Z to undo";
            if (!meeting.Started && meeting.Left <= 0) return "Press Start to track overtime";
            return "Allocated " + Meeting.Format(meeting.Allocation);
        }
    }
    protected override void OnPaint(PaintEventArgs e) {
        base.OnPaint(e);
        if (!ready) return;
        Graphics g = e.Graphics;
        int w = ClientSize.Width, h = ClientSize.Height;
        if (bar) { PaintBar(g,w,h); return; }
        Fill(g,navy,0,0,w,S(38));
        string tail = meeting.Left <= 0 ? "End time reached" : meeting.Overbooked ?
            "May run past end time" : Math.Ceiling(meeting.Left/60) + " min left";
        double delta = meeting.Plan > 0 ? meeting.Allocation - meeting.Plan : 0;
        string plan = (delta > 0 ? "+" : delta < 0 ? "-" : "±") + Meeting.Format(delta);
        Caption(g,"Now  " + DateTime.Now.ToString("HH:mm"),12,Color.White,0,0,S(90),S(38));
        if (!meeting.Closing) Caption(g,plan,13,delta > 0 ? Color.Aquamarine : delta < 0 ?
            Color.PeachPuff : Color.LightSteelBlue,S(90),0,w-S(309),S(38),true);
        Caption(g,"End  " + meeting.End.ToString("HH:mm"),12,Color.White,w-S(219),0,S(78),S(38));
        Caption(g,tail,12,meeting.Overbooked ? Color.PeachPuff : Color.LightSteelBlue,w-S(141),0,S(138),S(38));
        Caption(g,Heading,16,ink,S(12),S(48),S(96),S(28),true);
        using (var path = MtNative.Round(new RectangleF(w-S(105),S(50),S(85),S(24)),S(12)))
        using (var pen = new Pen(line)) g.DrawPath(pen,path);
        Caption(g,Status,12,muted,w-S(105),S(50),S(85),S(24));
        Clock(g, new Rectangle(S(12),S(76),w-S(24),h-S(225)));
        Caption(g,Hint,13,muted,0,h-S(148),w,S(24));
        if (!meeting.Closing) {
            int gap = S(meeting.Count > 12 ? 2 : 4);
            double step = (w-S(40)+gap)/(double)meeting.Count;
            for (int i=0; i<meeting.Count; i++) {
                int x = S(20)+(int)(i*step), width = (int)((i+1)*step)-(int)(i*step)-gap;
                Fill(g,i < meeting.Index ? muted : line,x,h-S(117),width,S(3));
                if (i == meeting.Index && meeting.Started) {
                    double ratio = meeting.Budget > 0 ? Math.Min(1,meeting.Used/meeting.Budget) : 1;
                    Fill(g,muted,x,h-S(117),(int)(width*ratio),S(3));
                }
            }
        }
        Fill(g,band,0,h-S(48),w,S(48));
        Fill(g,line,0,h-S(48),w,1);
    }
    void PaintBar(Graphics g, int w, int h) {
        int end = (run.Visible ? run.Left : next.Left) - S(6);
        bool wide = end >= S(425);
        int left = wide ? S(205) : 0;
        int top = wide ? 0 : S(30);
        int center = wide ? left/2 : end/2;
        if (!meeting.Closing) {
            int n = Math.Min(5,meeting.Count);
            int start = Math.Max(0, Math.Min(meeting.Index-2,meeting.Count-n));
            int x = center - S(13)*n - S(16);
            int y = wide ? (h-S(26))/2 : S(3);
            if (start > 0) Caption(g,"…",12,muted,x-S(16),y,S(16),S(24));
            for (int k=0; k<n; k++,x+=S(26)) {
                if (start+k == meeting.Index) using (var brush = new SolidBrush(blue))
                    g.FillEllipse(brush,x,y,S(24),S(24));
                Caption(g,(start+k+1).ToString(),12,ink,x,y,S(24),S(24),true);
            }
            Caption(g,(start+n < meeting.Count ? "… " : "") + "/ " + meeting.Count,12,muted,x,y,S(48),S(24));
        } else Caption(g,"Wrap-up",14,ink,0,0,center*2,wide ? h : top,true);
        int side = wide ? S(95) : S(86);
        Clock(g,new Rectangle(left,top,end-left-side,h-top));
        string label = meeting.Finished ? "Finished" :
            meeting.Closing ? "End " + meeting.End.ToString("HH:mm") :
            meeting.Running && meeting.Last && meeting.Wrap > 0 ? "Next: wrap-up" :
            meeting.Running && Hint.EndsWith("left") ? Hint : Status;
        Caption(g,label,12,muted,end-side,top,side,h-top);
    }
}
