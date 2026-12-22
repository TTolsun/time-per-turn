using System;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Runtime.Serialization;
using System.Security.Principal;
using System.Threading;
using System.Windows.Forms;

[DataContract]
internal sealed class Schedule {
    [DataMember] public bool Enabled;
    [DataMember] public int Days = 2;
    [DataMember] public int Minute = 905;
    internal bool Valid { get { return Days > 0 && Days < 128 && Minute >= 0 && Minute < 1440; } }
    internal string Arguments { get { return "--weekly " + Days + " " + Minute; } }
    internal bool Due(DateTime now) {
        DateTime due = now.Date.AddMinutes(Minute);
        if (due > now) due = due.AddDays(-1);
        return (Days & (1 << (int)due.DayOfWeek)) != 0 && (now - due).TotalMinutes <= 15;
    }
}

internal sealed class ScheduleState {
    internal Schedule Value;
    internal bool Repair;
    internal DateTime Next;
    internal string Xml;
}

// Keep the v1.7 task identity so Repair migrates an existing schedule in place.
internal sealed class Scheduler {
    internal static readonly string User = WindowsIdentity.GetCurrent().User.Value;
    readonly string name;
    const string Source = "Time per Turn/WeeklyLaunch";
    readonly dynamic service, root;
    internal Scheduler(string testName = null) {
        name = testName ?? "Time per Turn - " + User;
        service = Activator.CreateInstance(Type.GetTypeFromProgID("Schedule.Service", true));
        service.Connect();
        root = service.GetFolder(@"\");
    }
    dynamic Find() {
        dynamic task;
        try { task = root.GetTask(name); }
        catch (System.IO.FileNotFoundException) { return null; }
        catch (COMException ex) {
            if (ex.ErrorCode == unchecked((int)0x80070002)) return null;
            throw;
        }
        if (task.Definition.RegistrationInfo.Source != Source)
            throw new InvalidOperationException("A different app owns this task name.");
        return task;
    }
    internal ScheduleState Read(Schedule fallback) {
        dynamic task = Find();
        if (task == null) return new ScheduleState { Value = fallback, Repair = fallback.Enabled };
        var s = new Schedule { Enabled = true, Days = fallback.Days, Minute = fallback.Minute };
        var state = new ScheduleState { Value = s, Repair = true, Xml = task.Xml };
        dynamic d = task.Definition;
        if (d.Triggers.Count != 1 || d.Actions.Count != 1) return state;
        dynamic w = d.Triggers[1], a = d.Actions[1];
        DateTime start = default(DateTime);
        if (w.Type != 3 || w.DaysOfWeek < 1 || w.DaysOfWeek > 127 ||
            !DateTime.TryParseExact((string)w.StartBoundary, "yyyy-MM-ddTHH:mm:ss",
                CultureInfo.InvariantCulture, DateTimeStyles.None, out start)) return state;
        s.Days = w.DaysOfWeek;
        s.Minute = start.Hour * 60 + start.Minute;
        state.Next = task.NextRunTime;
        state.Repair = !task.Enabled || !w.Enabled || w.WeeksInterval != 1 || start.Second != 0 ||
            !String.IsNullOrEmpty((string)w.EndBoundary) || !String.IsNullOrEmpty((string)w.Repetition.Interval) ||
            a.Type != 0 || !String.Equals((string)a.Path, Application.ExecutablePath, StringComparison.OrdinalIgnoreCase) ||
            a.Arguments != s.Arguments || !String.IsNullOrEmpty((string)a.WorkingDirectory) ||
            d.Principal.LogonType != 3 || d.Principal.RunLevel != 0 || !d.Settings.StartWhenAvailable ||
            d.Settings.DisallowStartIfOnBatteries || d.Settings.StopIfGoingOnBatteries ||
            !d.Settings.AllowDemandStart || state.Next < DateTime.Now;
        return state;
    }
    dynamic Definition(Schedule s) {
        dynamic d = service.NewTask(0);
        d.RegistrationInfo.Source = Source;
        d.RegistrationInfo.Description = "Open Time per Turn for the signed-in user.";
        d.Principal.UserId = User;
        d.Principal.LogonType = 3;
        d.Principal.RunLevel = 0;
        d.Settings.StartWhenAvailable = true;
        d.Settings.DisallowStartIfOnBatteries = false;
        d.Settings.StopIfGoingOnBatteries = false;
        d.Settings.ExecutionTimeLimit = "PT0S";
        d.Settings.MultipleInstances = 0;
        dynamic w = d.Triggers.Create(3);
        w.DaysOfWeek = (short)s.Days;
        w.WeeksInterval = (short)1;
        w.StartBoundary = DateTime.Today.AddMinutes(s.Minute).ToString("yyyy-MM-ddTHH:mm:ss", CultureInfo.InvariantCulture);
        dynamic a = d.Actions.Create(0);
        a.Path = Application.ExecutablePath;
        a.Arguments = s.Arguments;
        return d;
    }
    internal void Save(Schedule s, string expected, EventWaitHandle signal) {
        if (!s.Valid) throw new ArgumentException("Select at least one weekday.");
        if (Read(s).Xml != expected) throw new InvalidOperationException("Schedule changed. Reopen Settings.");
        string written = null;
        if (s.Enabled) {
            dynamic task = root.RegisterTaskDefinition(name, Definition(s), expected == null ? 2 : 4, User, null, 3, null);
            written = task.Xml;
        } else if (expected != null) root.DeleteTask(name, 0);
        try {
            ScheduleState check = Read(s);
            if (check.Xml != written || check.Repair || check.Value.Arguments != s.Arguments)
                throw new InvalidOperationException("Windows did not save the requested schedule.");
            if (s.Enabled) {
                signal.Reset();
                Find().Run(null);
                if (!signal.WaitOne(12000)) throw new TimeoutException("No response from scheduled launch.");
            }
        } catch (Exception error) {
            try {
                string current = Read(s).Xml;
                if (current != expected) {
                    if (current != written) throw new InvalidOperationException("Task changed during verification.");
                    if (expected == null) root.DeleteTask(name, 0);
                    else root.RegisterTask(name, expected, 32 | (current == null ? 2 : 4), User, null, 3, null);
                }
            } catch (Exception recovery) {
                throw new InvalidOperationException(error.Message + "\nCheck Task Scheduler. " + recovery.Message);
            }
            throw new InvalidOperationException(error.Message + "\nPrevious schedule restored.");
        }
    }
}
