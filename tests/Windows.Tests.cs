using System;
using System.Drawing;
using System.IO;
using System.Threading;
using System.Windows.Forms;

internal static class WindowsTests {
    static int checks;
    static void Check(bool ok, string message) {
        if (!ok) throw new Exception(message);
        checks++;
    }
    static void Render(Form f, string directory, string file) {
        if (directory == null) return;
        using (var image = new Bitmap(f.Width, f.Height)) {
            f.DrawToBitmap(image, new Rectangle(Point.Empty,f.Size));
            image.Save(Path.Combine(directory,file + ".png"));
        }
    }
    [STAThread]
    public static void Main(string[] args) {
        Application.EnableVisualStyles();
        if (args.Length > 0 && args[0] == "--weekly") {
            using (var ack = EventWaitHandle.OpenExisting(@"Local\TptTest-" + Path.GetFileNameWithoutExtension(Application.ExecutablePath))) ack.Set();
            return;
        }
        if (args.Length > 0 && args[0] == "--verify-scheduler") {
            string id = "TptTest-" + Path.GetFileNameWithoutExtension(Application.ExecutablePath);
            using (var ack = new EventWaitHandle(false,EventResetMode.AutoReset,@"Local\" + id)) {
                var scheduler = new Scheduler(id);
                var pref = new Schedule { Enabled=true, Days=1 << (int)DateTime.Now.AddDays(3).DayOfWeek };
                try {
                    scheduler.Save(pref,null,ack);
                    var state = scheduler.Read(pref);
                    Check(state.Xml != null && !state.Repair,"Schedule verification");
                    Console.WriteLine("Verified " + state.Next);
                } finally {
                    pref.Enabled = false;
                    var state = scheduler.Read(pref);
                    if (state.Xml != null) scheduler.Save(pref,state.Xml,ack);
                    Check(scheduler.Read(pref).Xml == null,"Removed test schedule");
                }
            }
            return;
        }
        var t = new DateTime(2026,12,21,14,0,0);
        var m = new Meeting(2,5,()=>t);
        Check(m.Allocation == 1650,"Preview");
        m.Toggle();
        t = t.AddMinutes(25);
        Check(m.Allocation == 1650,"Lock");
        m.Next();
        Check(m.Allocation == 1800 && m.Running,"Redistribute");
        m.Toggle();
        m.Next();
        Check(m.Index == 1 && !m.Running,"Pause");
        m.Toggle();
        m.Next();
        Check(m.Closing && m.Display == "35:00","Wrap");
        m.Next();
        Check(!m.Started && m.CanUndo,"Finish");
        m = m.Restore();
        Check(m.Closing,"Undo finish");
        m = m.Restore();
        Check(m.Running && m.Index == 1,"Undo wrap");
        m.Reset();
        Check(m.CanUndo && m.Running,"Reset");
        m.StartOver(2,t.AddSeconds(90),0);
        m.Toggle();
        Check(m.Plan == 45 && m.Budget == 60 && m.Overbooked,"Minimum");
        t = t.AddMinutes(2);
        m.Next();
        Check(m.Index == 0,"Decline overtime");
        m.ConfirmOvertime = () => true;
        m.Next();
        Check(m.Index == 1 && m.Budget == 0,"Accept overtime");
        m.StartOver(2,t.AddMinutes(6),5);
        m.ChooseWrap = (n,a,b) => null;
        m.Toggle();
        Check(!m.Started,"Cancel");
        m.ChooseWrap = (n,a,b) => true;
        m.Toggle();
        Check(m.Reserve == 240 && m.Budget == 60,"Release reserve");
        var schedule = new Schedule { Days=2, Minute=1435 };
        Check(schedule.Due(t.Date.AddDays(1).AddMinutes(10)), "Midnight");
        Check(!schedule.Due(t.Date.AddDays(1).AddMinutes(11)), "Late");
        m.StartOver(1,t.AddMinutes(2),0);
        m.Toggle();
        m.Next();
        Check(m.Finished,"Finish hint");
        m.Toggle();
        Check(!m.Finished,"New turn");
        var dir = Path.GetDirectoryName(Application.ExecutablePath);
        var path = Path.Combine(dir,"config.json");
        File.WriteAllText(path,"{\"Count\":8,\"Theme\":\"dark\",\"Launch\":{\"Enabled\":true,\"Days\":4,\"Minute\":555}}");
        var p = Preferences.Read(path);
        Check(p.Speakers==8 && p.Theme=="dark" && p.Launch.Minute==555 && p.TopMost,"Import");
        File.WriteAllText(path,"{\"Speakers\":999,\"WrapMinutes\":-1}");
        Check(Preferences.Read(path).Speakers==6 && Preferences.Read(path).WrapMinutes==0,"Range");
        p.Write(path);
        Check(Preferences.Read(path).Speakers==8 && Preferences.Read(path).Launch.Enabled,"Saved preferences");
        string dest = args.Length == 0 ? null : args[0];
        using (var signal = new EventWaitHandle(false,EventResetMode.AutoReset))
        using (var f = new TimerWindow(new Preferences(),signal)) {
            f.Persist = delegate {};
            f.Show();
            Application.DoEvents();
            Check(f.Text.Contains("Speaker 1") && f.Icon != null,"Window");
            Render(f,dest,"main");
            f.Act(Keys.Space);
            f.Act(Keys.Right);
            Check(f.meeting.Index == 1 && f.meeting.Running,"Next");
            f.Act(Keys.B);
            Check(f.IsBar && f.TopMost,"Bar");
            Render(f,dest,"bar");
            f.Act(Keys.Control | Keys.Z);
            Check(f.meeting.Index == 0 && f.meeting.Running,"Undo");
            f.Act(Keys.Escape);
            f.Act(Keys.D);
            Check(!f.IsBar && f.BackColor.R < 100,"Dark");
            Render(f,dest,"dark");
            f.BeginInvoke(new Action(delegate {
                Form dialog = Application.OpenForms[Application.OpenForms.Count-1];
                Check(dialog.Text=="Settings","Settings");
                Render(dialog,dest,"settings");
                dialog.Close();
            }));
            f.Act(Keys.S);
            f.Close();
        }
        Console.WriteLine("{0} C# checks passed",checks);
    }
}
