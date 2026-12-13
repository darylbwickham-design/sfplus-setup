using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Net;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

[assembly: AssemblyTitle("SFPlus Setup")]
[assembly: System.Runtime.Versioning.TargetFramework(".NETFramework,Version=v4.8")]
[assembly: AssemblyDescription("Installs a separate Satisfactory Plus profile for Windows Steam")]
[assembly: AssemblyCompany("LumiCon")]
[assembly: AssemblyProduct("SFPlus Setup")]
[assembly: AssemblyVersion("1.0.3.0")]
[assembly: AssemblyFileVersion("1.0.3.0")]

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        AppContext.SetSwitch("Switch.System.IO.UseLegacyPathHandling", false);
        AppContext.SetSwitch("Switch.System.IO.BlockLongPaths", false);
        ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12;
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        Application.Run(new SetupForm());
    }
}

internal sealed class SetupForm : Form
{
    private readonly TextBox folder;
    private readonly Button browse;
    private readonly RadioButton withIntegrations;
    private readonly RadioButton withoutIntegrations;
    private readonly CheckBox copySaves;
    private readonly LinkLabel useExisting;
    private readonly Label status;
    private readonly Button install;
    private readonly Button cancel;
    private readonly ProgressBar progress;
    private SetupResult result;
    private CancellationTokenSource cancellation;
    private string existingGame;

    public SetupForm()
    {
        Text = "SFPlus Setup 1.0.3";
        FormBorderStyle = FormBorderStyle.FixedDialog;
        StartPosition = FormStartPosition.CenterScreen;
        AutoScaleMode = AutoScaleMode.Dpi;
        MaximizeBox = false;
        ClientSize = new Size(640, 578);
        Font = new Font("Segoe UI", 10f);
        BackColor = Color.FromArgb(250, 250, 248);
        ForeColor = Color.FromArgb(26, 38, 47);

        Label title = NewLabel("Set up Satisfactory Plus", 28, 24, 584, 42);
        title.Font = new Font("Segoe UI", 24f, FontStyle.Bold);
        NewLabel("Windows Steam  |  Satisfactory 1.2.5.0  |  CL 517554", 30, 69, 580, 26);

        Label folderLabel = NewLabel("Install folder (choose your existing SF+ folder to repair it)", 30, 111, 580, 23);
        folderLabel.Font = new Font("Segoe UI Semibold", 10f);
        folder = new TextBox
        {
            Bounds = new Rectangle(30, 137, 488, 28),
            Text = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SFPlus-517554")
        };
        Controls.Add(folder);
        browse = NewButton("Browse…", 530, 134, 82, false);
        browse.Click += Browse;

        bool hasBundle = File.Exists(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, Setup.FactoryLiveFileName));
        var edition = new GroupBox { Text = "Choose what to install", Bounds = new Rectangle(30, 173, 582, 85) };
        Controls.Add(edition);
        withIntegrations = new RadioButton
        {
            Text = "Satisfactory Plus with stream integrations (Factory Live " + BuildAssets.FactoryLiveVersion + ")",
            Bounds = new Rectangle(12, 24, 554, 24),
            Enabled = hasBundle,
            Checked = hasBundle,
        };
        withoutIntegrations = new RadioButton
        {
            Text = "Satisfactory Plus only",
            Bounds = new Rectangle(12, 52, 554, 24),
            Checked = !hasBundle,
        };
        edition.Controls.Add(withIntegrations);
        edition.Controls.Add(withoutIntegrations);
        copySaves = new CheckBox
        {
            Text = "Copy my local Satisfactory saves into this install",
            Bounds = new Rectangle(30, 265, 584, 25),
            Checked = true,
        };
        Controls.Add(copySaves);

        useExisting = new LinkLabel
        {
            Text = "Use a game copy you already downloaded",
            Bounds = new Rectangle(30, 295, 582, 23),
            LinkColor = Color.FromArgb(20, 92, 122)
        };
        useExisting.LinkClicked += SelectExistingGame;
        Controls.Add(useExisting);

        var steam = new Panel { Bounds = new Rectangle(30, 329, 582, 86), BackColor = Color.FromArgb(238, 240, 240) };
        Controls.Add(steam);
        steam.Controls.Add(new Label
        {
            Text = "If Steam opens its Console tab, paste this command and press Enter.",
            Bounds = new Rectangle(12, 11, 550, 25),
        });
        var command = new TextBox
        {
            ReadOnly = true,
            Text = SteamDepot.ConsoleCommand,
            Font = new Font("Consolas", 10f),
            Bounds = new Rectangle(12, 45, 466, 26),
            BackColor = Color.White,
        };
        steam.Controls.Add(command);
        var copy = new Button
        {
            Text = "Copy",
            Bounds = new Rectangle(488, 41, 82, 32),
            UseVisualStyleBackColor = true
        };
        copy.Click += (sender, args) =>
        {
            try
            {
                Clipboard.SetText(SteamDepot.ConsoleCommand);
                copy.Text = "Copied";
            }
            catch (System.Runtime.InteropServices.ExternalException)
            {
                command.Focus();
                command.SelectAll();
            }
        };
        steam.Controls.Add(copy);

        progress = new ProgressBar { Bounds = new Rectangle(30, 431, 582, 7), Style = ProgressBarStyle.Continuous };
        Controls.Add(progress);
        status = NewLabel(hasBundle
            ? "Setup checks all 17 required mods. Running it again repairs missing or damaged files and keeps backups in .setup."
            : "To enable stream integrations, extract the full download ZIP and run Setup from that folder.", 30, 451, 582, 56);
        status.AccessibleName = "Installation status";

        cancel = NewButton("Close", 383, 520, 95, false);
        cancel.Click += (sender, args) =>
        {
            if (cancellation == null) Close();
            else
            {
                cancel.Enabled = false;
                status.Text = "Stopping setup. Downloaded files are available for a later retry.";
                cancellation.Cancel();
            }
        };
        install = NewButton("Install SF+", 490, 520, 122, true);
        install.Click += InstallOrLaunch;
        AcceptButton = install;
        FormClosing += OnClosing;
    }

    private Label NewLabel(string text, int x, int y, int width, int height)
    {
        var label = new Label { Text = text, Bounds = new Rectangle(x, y, width, height) };
        Controls.Add(label);
        return label;
    }

    private Button NewButton(string text, int x, int y, int width, bool primary)
    {
        var button = new Button
        {
            Text = text,
            Bounds = new Rectangle(x, y, width, 36),
            UseVisualStyleBackColor = !primary
        };
        if (primary)
        {
            button.FlatStyle = FlatStyle.Flat;
            button.FlatAppearance.BorderSize = 0;
            button.BackColor = Color.FromArgb(162, 61, 8);
            button.ForeColor = Color.White;
            button.Font = new Font("Segoe UI Semibold", 10f);
        }
        Controls.Add(button);
        return button;
    }

    private void Browse(object sender, EventArgs args)
    {
        using (var dialog = new FolderBrowserDialog { Description = "Choose an empty folder or the folder where SFPlus Setup previously installed SF+." })
        {
            if (Directory.Exists(folder.Text))
                dialog.SelectedPath = folder.Text;
            if (dialog.ShowDialog(this) == DialogResult.OK)
                folder.Text = dialog.SelectedPath;
        }
    }

    private void SelectExistingGame(object sender, LinkLabelLinkClickedEventArgs args)
    {
        if (existingGame != null)
        {
            existingGame = null;
            useExisting.Text = "Use a game copy you already downloaded";
            status.Text = "Setup will check Steam for a matching copy.";
            return;
        }
        using (var dialog = new FolderBrowserDialog
        {
            Description = "Choose the CL 517554 folder containing FactoryGameSteam.exe.",
            ShowNewFolderButton = false
        })
        {
            if (dialog.ShowDialog(this) != DialogResult.OK)
                return;
            existingGame = dialog.SelectedPath;
            useExisting.Text = "Use Steam download instead";
            status.Text = "Selected game copy: " + existingGame;
        }
    }

    private async void InstallOrLaunch(object sender, EventArgs args)
    {
        if (result != null)
        {
            try
            {
                Process.Start(new ProcessStartInfo
                {
                    FileName = Path.Combine(result.GameDirectory, "FactoryGameSteam.exe"),
                    WorkingDirectory = result.GameDirectory,
                    Arguments = Setup.LaunchArguments(result.UserDirectory),
                    UseShellExecute = true
                });
            }
            catch (Exception error) { ShowError(error); }
            return;
        }

        string target = folder.Text;
        bool withFactoryLive = withIntegrations.Checked;
        bool withSaves = copySaves.Checked;
        string sourceGame = existingGame;
        var operation = new CancellationTokenSource();
        cancellation = operation;
        var reporter = new Progress<string>(message =>
        {
            if (cancellation == operation && !operation.IsCancellationRequested)
                status.Text = message;
        });
        SetWorking(true);
        status.Text = "Preparing the separate game install...";
        try
        {
            result = await Task.Run(() => Setup.Install(target, withFactoryLive, withSaves, sourceGame,
                message => ((IProgress<string>)reporter).Report(message), operation.Token));
            status.Text = "Setup complete. Desktop shortcut created: " + Path.GetFileNameWithoutExtension(result.Shortcut);
            install.Text = "Launch SF+";
        }
        catch (OperationCanceledException)
        {
            status.Text = "Setup stopped. Choose the same folder to resume.";
        }
        catch (Exception error) { ShowError(error); }
        finally
        {
            cancellation = null;
            operation.Dispose();
            SetWorking(false);
        }
    }

    private void SetWorking(bool working)
    {
        install.Enabled = !working;
        cancel.Enabled = true;
        cancel.Text = working ? "Cancel" : "Close";
        folder.Enabled = !working && result == null;
        browse.Enabled = folder.Enabled;
        copySaves.Enabled = folder.Enabled;
        useExisting.Enabled = folder.Enabled;
        withoutIntegrations.Enabled = folder.Enabled;
        withIntegrations.Enabled = folder.Enabled && File.Exists(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, Setup.FactoryLiveFileName));
        progress.Style = working ? ProgressBarStyle.Marquee : ProgressBarStyle.Continuous;
        progress.Value = result != null ? 100 : 0;
    }

    private void ShowError(Exception error)
    {
        status.Text = "Setup could not finish. See the error for details.";
        MessageBox.Show(this, ErrorDetails(error) + "\r\n\r\nPress Ctrl+C to copy this message.",
            "SFPlus Setup 1.0.3", MessageBoxButtons.OK, MessageBoxIcon.Warning);
    }

    internal static string ErrorDetails(Exception error)
    {
        var messages = new System.Collections.Generic.List<string>();
        for (Exception cause = error; cause != null; cause = cause.InnerException)
            if (!String.IsNullOrWhiteSpace(cause.Message) && !messages.Contains(cause.Message))
                messages.Add(cause.Message);
        return String.Join("\r\n\r\n", messages);
    }

    private void OnClosing(object sender, FormClosingEventArgs args)
    {
        if (cancellation == null)
            return;
        args.Cancel = true;
        if (!cancellation.IsCancellationRequested)
        {
            cancel.Enabled = false;
            status.Text = "Stopping setup. Close this window when the current step finishes.";
            cancellation.Cancel();
        }
    }
}
