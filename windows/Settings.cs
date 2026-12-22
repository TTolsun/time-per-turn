using System;
using System.Drawing;
using System.Threading.Tasks;
using System.Windows.Forms;

internal sealed partial class TimerWindow {
    void EditSettings() {
        using (var dlg = new Form { Text = "Settings", BackColor = Color.White, Font = Font,
            ShowInTaskbar = false, FormBorderStyle = FormBorderStyle.FixedDialog, ShowIcon = false,
            StartPosition = FormStartPosition.CenterParent, MaximizeBox = false, MinimizeBox = false,
            ClientSize = new Size(S(390),S(466)) }) {
            Action<Control,int,int,int,int> add = (control,x,y,w,h) => {
                control.SetBounds(S(x),S(y),S(w),S(h));
                dlg.Controls.Add(control);
            };
            var end = new DateTimePicker { Format = DateTimePickerFormat.Custom, CustomFormat = "HH:mm",
                ShowUpDown = true, Value = meeting.End, AccessibleName = "Meeting end" };
            var count = new MtSpeakerCount { Minimum = 1, Maximum = 50, Value = meeting.Count, AccessibleName = "Speakers" };
            var wrap = new NumericUpDown { Minimum = 0, Maximum = 59, Value = meeting.Wrap, AccessibleName = "Wrap-up minutes" };
            var top = new CheckBox { Text = "Always on top", Checked = prefs.TopMost };
            var hint = new Label { ForeColor = Color.DimGray };
            add(new Label { Text = "Meeting end" },22,24,180,24);
            add(end,230,20,136,28);
            add(new Label { Text = "Speakers" },22,64,180,24);
            add(count,230,60,136,28);
            add(new Label { Text = "Wrap-up (min)" },22,104,180,24);
            add(wrap,230,100,136,28);
            add(hint,22,136,350,38);
            add(top,22,175,340,26);
            Func<DateTime> selected = () => {
                DateTime t = DateTime.Today.AddHours(end.Value.Hour).AddMinutes(end.Value.Minute);
                if (t.TimeOfDay == meeting.End.TimeOfDay) return meeting.End;
                return t <= DateTime.Now ? t.AddDays(1) : t;
            };
            Action update = () => {
                DateTime t = selected();
                int minutes = Math.Max(0,(int)(t-DateTime.Now).TotalMinutes);
                hint.Text = (t.Date > DateTime.Today ? "Tomorrow" : "Today") + " · " + minutes +
                    " min left · Up to " + Math.Min(50,minutes) + " speakers\nAllow at least 1 minute per speaker.";
            };
            end.ValueChanged += delegate { update(); };
            count.Increasing += delegate(object sender, System.ComponentModel.CancelEventArgs e) {
                update();
                if (count.Value >= 50 || count.Value + 1 > (decimal)(selected()-DateTime.Now).TotalMinutes) {
                    e.Cancel = true;
                    MessageBox.Show(dlg,hint.Text,"Speaker limit");
                }
            };
            update();
            ScheduleState state;
            string error = null;
            try { state = new Scheduler().Read(prefs.Launch); }
            catch (Exception ex) {
                state = new ScheduleState { Value = prefs.Launch };
                error = ex.Message;
            }
            var old = state.Value;
            var enable = new CheckBox { Text = "Auto launch", Checked = old.Enabled, Enabled = error == null };
            var time = new DateTimePicker { Format = DateTimePickerFormat.Custom, CustomFormat = "HH:mm",
                ShowUpDown = true, Value = DateTime.Today.AddMinutes(old.Minute), AccessibleName = "Launch time" };
            var days = new CheckBox[7];
            add(enable,22,224,190,26);
            add(time,230,224,136,28);
            string[] names = { "Sun","Mon","Tue","Wed","Thu","Fri","Sat" };
            for (int i=0; i<7; i++) {
                int day = (i+1)%7;
                days[day] = new CheckBox { Text = names[day], Appearance = Appearance.Button,
                    TextAlign = ContentAlignment.MiddleCenter, Checked = (old.Days & (1 << day)) != 0 };
                add(days[day],22+i*50,264,46,34);
            }
            var info = new Label { ForeColor = Color.DimGray };
            var repair = new Button { Text = "Repair", Visible = state.Repair };
            var save = new Button { Text = "Save", BackColor = blue, ForeColor = Color.White, FlatStyle = FlatStyle.Flat };
            var cancel = new Button { Text = "Cancel", DialogResult = DialogResult.Cancel };
            add(info,22,314,346,65);
            add(repair,22,406,92,36);
            add(cancel,166,406,96,36);
            add(save,270,406,96,36);
            dlg.AcceptButton = save;
            dlg.CancelButton = cancel;
            Action showSchedule = () => {
                time.Enabled = enable.Enabled && enable.Checked;
                foreach (var day in days) day.Enabled = time.Enabled;
                info.Text = error != null ? "Task Scheduler unavailable. " + error :
                    !enable.Checked ? "Off · Runs only while signed in." :
                    state.Repair ? "Schedule missing or moved. Repair to use this EXE." :
                    old.Enabled ? "Scheduled · Next launch: " + state.Next.ToString("ddd, MMM d HH:mm") :
                    "Save to schedule and verify the launch.";
                repair.Visible = state.Repair && enable.Checked;
            };
            enable.CheckedChanged += delegate { showSchedule(); };
            showSchedule();
            bool busy = false;
            dlg.FormClosing += (sender,e) => { if (busy) e.Cancel = true; };
            EventHandler accept = async (sender,e) => {
                if (busy) return;
                var draft = new Schedule { Enabled = enable.Checked, Days = 0,
                    Minute = time.Value.Hour*60 + time.Value.Minute };
                for (int i=0; i<7; i++) if (days[i].Checked) draft.Days |= 1 << i;
                if (!draft.Enabled && draft.Days == 0) draft.Days = old.Days;
                if (!draft.Valid) { MessageBox.Show(dlg,"Select at least one weekday."); return; }
                DateTime until = selected();
                bool restart = count.Value != meeting.Count || wrap.Value != meeting.Wrap || until != meeting.End;
                if (restart && (until-DateTime.Now).TotalMinutes < (double)count.Value) {
                    update();
                    MessageBox.Show(dlg,hint.Text + "\nChoose a later end or fewer speakers.","Meeting duration");
                    return;
                }
                if (restart && (meeting.Started || meeting.CanUndo) &&
                    MessageBox.Show(dlg,"Start a new meeting and clear previous turns?","Settings",
                        MessageBoxButtons.YesNo,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
                if (error == null && (draft.Enabled != old.Enabled || draft.Enabled &&
                    (state.Repair || draft.Arguments != old.Arguments))) {
                    busy = true;
                    dlg.Enabled = false;
                    save.Text = "Saving...";
                    try { await Task.Run(() => new Scheduler().Save(draft,state.Xml,signal)); }
                    catch (Exception ex) { MessageBox.Show(dlg,ex.Message,"Schedule verification"); return; }
                    finally { busy = false; dlg.Enabled = true; save.Text = "Save"; }
                }
                prefs.Launch = draft;
                prefs.TopMost = top.Checked;
                TopMost = bar || prefs.TopMost;
                if (restart) meeting.StartOver((int)count.Value,until,(int)wrap.Value);
                prefs.Speakers = meeting.Count;
                prefs.WrapMinutes = meeting.Wrap;
                Save();
                dlg.DialogResult = DialogResult.OK;
            };
            save.Click += accept;
            repair.Click += accept;
            dlg.ShowDialog(this);
        }
    }
}
