using System;
using System.Diagnostics;

// A meeting only needs the current turn. Earlier turns are represented by
// the elapsed wall time and a single undo snapshot.
internal sealed class Meeting {
    internal int Count, Index, Wrap;
    internal DateTime End;
    internal double Reserve, Budget, Plan;
    internal bool Started;
    internal DateTime? WrapStart;
    internal bool Closing { get { return WrapStart.HasValue; } }
    internal bool Last { get { return Index == Count - 1; } }
    internal bool Running { get { return clock.IsRunning; } }
    internal double Left { get { return (End - now()).TotalSeconds; } }
    internal double Used { get { return used + clock.Elapsed.TotalSeconds; } }
    internal double Allocation { get { return Started ? Budget : Share(Left - Reserve, Count - Index); } }
    internal double Remaining { get { return Closing ? Left : Allocation - Used; } }
    internal bool CanUndo { get { return undo != null; } }
    internal bool Finished { get { return Recent && !Started && undo.finished; } }
    internal bool Recent { get { return CanUndo && (now() - undo.saved).TotalSeconds < 10; } }
    internal bool Overbooked {
        get {
            int pending = Count - Index - (Started ? 1 : 0);
            return Wrap == 0 && pending > 0 && Left - (Started ? Math.Max(0, Remaining) : 0) < pending * 60;
        }
    }

    readonly Func<DateTime> now;
    Stopwatch clock = new Stopwatch();
    Meeting undo;
    DateTime saved;
    double used;
    bool resume, finished;
    internal Func<bool> ConfirmOvertime = () => false;
    // null cancels, false keeps the full reserve, true releases time.
    internal Func<int,double,double,bool?> ChooseWrap = (count, keep, reduced) => false;

    internal Meeting(int count, int wrap, Func<DateTime> time) {
        now = time;
        StartOver(count, NextHour(now()), wrap);
    }
    internal static DateTime NextHour(DateTime t) {
        DateTime end = t.Date.AddHours(t.Hour + 1);
        return (end - t).TotalMinutes < 10 ? end.AddHours(1) : end;
    }
    internal static string Format(double seconds) {
        int n = (int)Math.Abs(seconds);
        return String.Format("{0:00}:{1:00}", n / 60, n % 60);
    }
    internal string Display {
        get {
            double r = Remaining;
            return r > 0 ? Format(Math.Ceiling(r)) :
                (!Started || (Closing && r == 0) ? "00:00" : "+" + Format(r));
        }
    }
    internal void StartOver(int count, DateTime end, int wrap) {
        Count = count;
        End = end;
        Wrap = wrap;
        Reserve = wrap * 60;
        WrapStart = null;
        Index = 0;
        Plan = Budget = used = 0;
        Started = false;
        clock.Reset();
        undo = null;
    }
    double Share(double left, int count) {
        return left <= 0 ? 0 : Math.Max(Wrap == 0 ? 60 : 0, Math.Floor(left / count));
    }
    bool Approve(int index, out double reserve) {
        reserve = Reserve;
        if (Left <= 0) return ConfirmOvertime();
        int count = Count - index;
        if (Reserve > 0 && Left - Reserve < count * 60) {
            bool? use = ChooseWrap(count, Math.Max(0, Left - Reserve) / count,
                Math.Min(60, Left / count));
            if (!use.HasValue) return false;
            if (Left <= 0) return ConfirmOvertime();
            if (use.Value) reserve = Math.Min(Reserve, Math.Max(0, Left - count * 60));
        }
        return true;
    }
    void Lock() {
        double left = Left - Reserve;
        Budget = Share(left, Count - Index);
        if (Plan <= 0) Plan = Math.Floor(Math.Max(0, left) / (Count - Index));
        Started = true;
        clock.Start();
    }
    internal void Toggle() {
        if (Closing) return;
        if (Running) clock.Stop();
        else if (Started) clock.Start();
        else {
            double reserve;
            if (!Approve(Index, out reserve)) return;
            Reserve = reserve;
            Lock();
        }
    }
    Meeting Snapshot() {
        Meeting copy = (Meeting)MemberwiseClone();
        copy.finished = false;
        copy.saved = now();
        copy.used = Used;
        copy.resume = Running;
        copy.clock = new Stopwatch();
        if (!Closing) copy.undo = null;
        return copy;
    }
    internal void Next() {
        if (!Running && !Closing) return;
        if (Closing || (Last && Wrap == 0)) {
            Meeting previous = Snapshot();
            previous.finished = true;
            StartOver(Count, NextHour(now()), Wrap);
            undo = previous;
        } else if (Last) {
            undo = Snapshot();
            clock.Reset();
            WrapStart = now();
        } else {
            double reserve;
            if (!Approve(Index + 1, out reserve)) return;
            undo = Snapshot();
            Reserve = reserve;
            Index++;
            used = 0;
            clock.Reset();
            Lock();
        }
    }
    internal void Reset() {
        if (Closing || !Started) return;
        undo = Snapshot();
        clock.Reset();
        used = Budget = 0;
        Started = false;
        if (undo.resume && Left > 0) Lock();
    }
    internal Meeting Restore() {
        if (!CanUndo) return this;
        if (undo.resume) {
            undo.used += Math.Max(0, (now() - undo.saved).TotalSeconds);
            undo.clock.Start();
        }
        return undo;
    }
}
