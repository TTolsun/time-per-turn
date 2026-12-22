using System;
using System.IO;
using System.Reflection;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Threading;
using System.Windows.Forms;

[assembly: AssemblyTitle("Time per Turn")]
[assembly: AssemblyProduct("Time per Turn")]
[assembly: AssemblyVersion("1.8.0.0")]

[DataContract]
internal sealed class Preferences {
    [DataMember] public int Speakers = 6;
    [DataMember] public bool TopMost = true;
    [DataMember] public bool Bar;
    [DataMember] public string Theme = "light";
    [DataMember] public int WrapMinutes;
    [DataMember] public Schedule Launch = new Schedule();
    [DataMember(EmitDefaultValue=false)] int Count;
    [OnDeserializing]
    void Defaults(StreamingContext context) { TopMost = true; }

    static readonly string path = Path.Combine(Environment.GetFolderPath(
        Environment.SpecialFolder.LocalApplicationData), "TimePerTurn", "config.json");
    internal static Preferences Load() {
        return Read(File.Exists(path) ? path :
            Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "config.json"));
    }
    internal static Preferences Read(string file) {
        try {
            if (!File.Exists(file) || new FileInfo(file).Length > 4096) return new Preferences();
            using (Stream input = File.OpenRead(file)) {
                var p = (Preferences)new DataContractJsonSerializer(typeof(Preferences)).ReadObject(input);
                if (p == null) return new Preferences();
                if (p.Speakers == 0) p.Speakers = p.Count;
                p.Count = 0;
                if (p.Speakers < 1 || p.Speakers > 50) p.Speakers = 6;
                if (p.WrapMinutes < 0 || p.WrapMinutes > 59) p.WrapMinutes = 0;
                if (p.Theme != "dark") p.Theme = "light";
                if (p.Launch == null || !p.Launch.Valid) p.Launch = new Schedule();
                return p;
            }
        } catch (Exception) { return new Preferences(); }
    }
    internal void Save() { Write(path); }
    internal void Write(string path) {
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        string temp = path + Guid.NewGuid().ToString("N");
        try {
            using (Stream output = File.Create(temp))
                new DataContractJsonSerializer(typeof(Preferences)).WriteObject(output, this);
            if (File.Exists(path)) File.Replace(temp, path, null);
            else File.Move(temp, path);
        } finally { if (File.Exists(temp)) File.Delete(temp); }
    }
}

internal static class Program {
    [STAThread]
    static void Main(string[] args) {
        try {
            bool first;
            using (var signal = new EventWaitHandle(false, EventResetMode.AutoReset,
                @"Local\TimePerTurn-" + Scheduler.User, out first)) {
                if (args.Length != 0) {
                    var s = new Schedule();
                    if (args.Length != 3 || args[0] != "--weekly" ||
                        !Int32.TryParse(args[1], out s.Days) ||
                        !Int32.TryParse(args[2], out s.Minute) || !s.Valid) return;
                    if (!first) { signal.Set(); return; }
                    if (!s.Due(DateTime.Now)) return;
                }
                MtNative.SetProcessDPIAware();
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                using (var form = new TimerWindow(Preferences.Load(), signal))
                    Application.Run(form);
            }
        } catch (Exception ex) {
            MessageBox.Show(ex.Message, "Time per Turn", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }
}
