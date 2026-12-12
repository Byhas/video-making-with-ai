using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;

internal sealed class StudioSetup : Form
{
    private readonly string target = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "AI Film Studio.exe");
    private readonly string desktop = Shortcut(Environment.SpecialFolder.DesktopDirectory);
    private readonly string menu = Shortcut(Environment.SpecialFolder.Programs);
    private readonly Label status = new Label { Dock = DockStyle.Fill, Padding = new Padding(12) };

    [STAThread]
    private static void Main()
    {
        Application.EnableVisualStyles();
        Application.Run(new StudioSetup());
    }

    private StudioSetup()
    {
        Text = "Film Studio Setup";
        Width = 540;
        Height = 190;
        StartPosition = FormStartPosition.CenterScreen;
        status.Text = "The studio runs from this folder. Install or repair shortcuts for your Windows account.";
        var actions = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 55, Padding = new Padding(8) };
        var install = new Button { Text = "Install / repair shortcuts", AutoSize = true };
        var remove = new Button { Text = "Uninstall shortcuts", AutoSize = true };
        install.Click += (sender, args) => TryAction(Install);
        remove.Click += (sender, args) => TryAction(Remove);
        actions.Controls.Add(install);
        actions.Controls.Add(remove);
        Controls.Add(status);
        Controls.Add(actions);
    }

    private static string Shortcut(Environment.SpecialFolder folder)
    {
        string directory = Environment.GetFolderPath(folder);
        return directory.Length == 0 ? null : Path.Combine(directory, "AI Film Studio.lnk");
    }

    private void TryAction(Action action)
    {
        try { action(); }
        catch (Exception error) { status.Text = error.Message; }
    }

    private void Install()
    {
        if (!File.Exists(target)) throw new FileNotFoundException("Keep Setup next to AI Film Studio.exe.");
        Production.Tool("ffmpeg");
        Production.Tool("ffprobe");
        if (desktop == null || menu == null) throw new InvalidOperationException("Windows could not locate the shortcut folders.");
        dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell", true));
        try
        {
            foreach (string path in new[] { desktop, menu })
            {
                dynamic link = shell.CreateShortcut(path);
                try
                {
                    if (File.Exists(path) && !String.Equals((string)link.TargetPath, target, StringComparison.OrdinalIgnoreCase))
                        throw new IOException("An existing Film Studio shortcut targets a different installation. " + path);
                    link.TargetPath = target;
                    link.WorkingDirectory = Path.GetDirectoryName(target);
                    link.Description = "Open the private local Film Studio";
                    link.Save();
                }
                finally { Marshal.FinalReleaseComObject(link); }
            }
        }
        finally { Marshal.FinalReleaseComObject(shell); }
        status.Text = "Desktop and Start Menu shortcuts are ready.";
    }

    private void Remove()
    {
        dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell", true));
        try
        {
            foreach (string path in new[] { desktop, menu })
            {
                if (!File.Exists(path)) continue;
                dynamic link = shell.CreateShortcut(path);
                try
                {
                    if (String.Equals((string)link.TargetPath, target, StringComparison.OrdinalIgnoreCase)) File.Delete(path);
                }
                finally { Marshal.FinalReleaseComObject(link); }
            }
        }
        finally { Marshal.FinalReleaseComObject(shell); }
        status.Text = "Shortcuts removed. Your workspace and projects are available in their original folder.";
    }
}
