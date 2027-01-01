using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace QualityInstaller;

/// <summary>The installer's window: which game folder, what is in it now, and buttons to install and uninstall.</summary>
internal sealed class Window : Form
{
    private const string Page = "https://github.com/EskimoDev/Quality";
    private static readonly Color Back = Color.FromArgb(11, 14, 23), Raised = Color.FromArgb(27, 33, 48), Quiet = Color.FromArgb(166, 179, 200), Accent = Color.FromArgb(38, 104, 214);

    private readonly Label _folder = Words(""), _quality = Words(""), _loader = Words("");
    private readonly RadioButton _modKit = Choice("EM26 ModKit: made for this game. Some mods need it."), _bepInEx = Choice("BepInEx: the plain loader. Its first start needs the internet.");
    private readonly FlowLayoutPanel _choice = new() { AutoSize = true, Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false, Margin = new Padding(0, 0, 0, 14) };
    private readonly Button _change = MakeButton("Change..."), _install = MakeButton("Install", Accent), _uninstall = MakeButton("Uninstall...");
    private readonly ProgressBar _progress = new() { Dock = DockStyle.Fill, Height = 8, Visible = false, Margin = new Padding(0, 4, 0, 4) };
    private readonly TextBox _result = new() { Multiline = true, ReadOnly = true, Dock = DockStyle.Fill, BorderStyle = BorderStyle.None, BackColor = Back, ForeColor = Color.White, AccessibleName = "Result", TabStop = false };

    private Game? _game;

    /// <param name="choice">The loader to have chosen, or null for the one that is there.</param>
    public Window(string? folder, Loader? choice)
    {
        SuspendLayout();
        Text = "Quality installer";
        Icon = Icon.ExtractAssociatedIcon(Assembly.GetExecutingAssembly().Location);
        (BackColor, ForeColor) = (Back, Color.White);
        Font = new Font("Segoe UI", 10f);
        AutoScaleDimensions = new SizeF(96f, 96f);
        AutoScaleMode = AutoScaleMode.Dpi;
        ClientSize = new Size(640, 590);
        MinimumSize = new Size(560, 550);
        StartPosition = FormStartPosition.CenterScreen;

        var logo = new PictureBox { Image = Image.FromStream(Assembly.GetExecutingAssembly().GetManifestResourceStream("wordmark.png")!), SizeMode = PictureBoxSizeMode.Zoom, Size = new Size(170, 50), Margin = new Padding(0, 0, 0, 4), AccessibleName = "Quality" };
        var about = Words($"Version {Setup.Version}, for Esports Manager 2026", Quiet);
        var link = new LinkLabel { Text = "Help and source code", AutoSize = true, LinkColor = Quiet, ActiveLinkColor = Color.White, Margin = new Padding(0, 8, 0, 0) };
        link.LinkClicked += (_, _) => Open(Page);

        var facts = new TableLayoutPanel { ColumnCount = 3, AutoSize = true, Dock = DockStyle.Fill, Margin = new Padding(0, 16, 0, 12) };
        facts.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        facts.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        facts.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        foreach (var (name, value) in new[] { ("Game folder", _folder), ("Quality", _quality), ("Mod loader", _loader) })
        {
            var row = facts.RowCount++;
            facts.Controls.Add(Words(name, Quiet), 0, row);
            facts.Controls.Add(value, 1, row);
            if (value == _folder) facts.Controls.Add(_change, 2, row);
            else facts.SetColumnSpan(value, 2);
        }

        (_folder.AutoSize, _folder.AutoEllipsis, _folder.Dock, _folder.TextAlign) = (false, true, DockStyle.Fill, ContentAlignment.MiddleLeft); // A long path is cut off, and pointing at it shows the rest.

        var buttons = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, Margin = Padding.Empty };
        buttons.Controls.AddRange(new Control[] { _install, _uninstall });
        _choice.Controls.AddRange(new Control[] { _modKit, _bepInEx });

        var all = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, Padding = new Padding(28, 22, 28, 18) };
        all.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        foreach (var control in new Control[] { logo, about, facts, _choice, buttons, _progress, _result, link })
        {
            all.RowStyles.Add(control == _result ? new RowStyle(SizeType.Percent, 100) : new RowStyle(SizeType.AutoSize));
            all.Controls.Add(control, 0, all.RowCount++);
        }
        Controls.Add(all);
        AcceptButton = _install;

        _change.Click += (_, _) => ChooseFolder();
        _install.Click += async (_, _) => await Install();
        _uninstall.Click += async (_, _) => await Uninstall();
        FormClosing += (_, e) => e.Cancel = _progress.Visible && e.CloseReason == CloseReason.UserClosing; // Closing during the work would leave it half done. Windows may still shut down.
        ResumeLayout();
        Describe(folder);
        if (choice != null) Choose(choice.Value);
        if (folder == null) _result.Text = "The game wasn't found in your Steam libraries. Click Change and choose the folder with EsportsManager.exe in it.";
    }

    private static Label Words(string text, Color? color = null) => new() { Text = text, AutoSize = true, ForeColor = color ?? Color.White, Margin = new Padding(0, 6, 16, 6), UseMnemonic = false };

    private static RadioButton Choice(string text) => new() { Text = text, AutoSize = true, Margin = new Padding(0, 2, 0, 2) };

    private static Button MakeButton(string text, Color? color = null)
    {
        var button = new Button { Text = text, AutoSize = true, FlatStyle = FlatStyle.Flat, BackColor = color ?? Raised, ForeColor = Color.White, Padding = new Padding(10, 3, 10, 3), Margin = new Padding(0, 0, 10, 0) };
        button.FlatAppearance.BorderColor = Color.FromArgb(70, 84, 112);
        return button;
    }

    private void Describe(string? folder)
    {
        _game = folder != null && Game.IsGame(folder) ? new Game(folder) : null;
        _folder.Text = _game?.Folder ?? "Not chosen yet";
        _choice.Visible = _install.Visible = _uninstall.Visible = _game != null;
        (_quality.Text, _loader.Text, _install.Text) = ("", "", "Install");
        if (_game == null) return;

        var installed = _game.Quality;
        _quality.Text = installed == null ? "Not installed" : installed == Setup.Version ? $"{installed} is installed" : $"{installed} is installed, this installer has {Setup.Version}";
        _install.Text = installed == null ? "Install" : installed == Setup.Version ? "Install again" : Game.IsNewer(installed, Setup.Version) ? $"Go back to {Setup.Version}" : $"Update to {Setup.Version}";
        _uninstall.Visible = installed != null || _game.Library != null;
        var loader = _game.Loader;
        Choose(loader);
        _loader.Text = loader switch
        {
            Loader.None => "None yet, will be downloaded from its author (about 40 MB)",
            Loader.Other => "A different or older mod loader is installed",
            _ when _game.IsMixed => $"{Download.For(loader).Name} is mixed with another BepInEx, will be replaced (about 40 MB)",
            _ when _game.IsDamaged => $"{Download.For(loader).Name} has files missing, will be downloaded again (about 40 MB)",
            _ => $"{Download.For(loader).Name} {_game.LoaderVersion} is installed",
        };
    }

    private Loader Chosen => _bepInEx.Checked ? Loader.BepInEx : Loader.ModKit;

    private void Choose(Loader loader) => (_bepInEx.Checked, _modKit.Checked) = (loader == Loader.BepInEx, loader != Loader.BepInEx);

    private void ChooseFolder()
    {
        using var dialog = new OpenFileDialog { Title = "Choose EsportsManager.exe in the game folder", Filter = $"Esports Manager 2026|{Game.Exe}", InitialDirectory = _game?.Folder ?? "" };
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        _result.Text = "";
        Describe(Path.GetDirectoryName(dialog.FileName));
        if (_game == null) _result.Text = "That isn't the game's folder.";
    }

    private async Task Install()
    {
        var beside = _game!.HasIamgri;
        if (beside && MessageBox.Show(this, "The iamgri mod is in the game folder. Using it together with Quality isn't supported, because they do many of the same things. Quality doesn't touch the other mod.\n\nTo use only Quality, click Cancel, remove the iamgri mod and install again.\nTo use only the iamgri mod, click Cancel. If Quality is already installed, uninstall it.\n\nClick OK to go on with both anyway.", Text, MessageBoxButtons.OKCancel, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.OK) return;
        var (loader, wanted, mixed) = (_game.Loader, Chosen, _game.IsMixed);
        var (replace, next) = (loader != Loader.None && loader != wanted || mixed, Download.For(wanted));
        var byName = wanted == Loader.BepInEx ? " Some mods ask for ModKit by name, and those may not work on plain BepInEx." : "";
        var question = loader == Loader.Other
            ? $"There is a different or older mod loader in the game folder. Quality needs EM26 ModKit or a newer BepInEx, so {next.Name} {next.Version} has to replace it.\n\nYour other mods and their settings stay, but a mod made for the old loader may need an update.{byName} Replace the loader?"
            : mixed ? $"Another BepInEx was copied over {Download.For(loader).Name}, and such a mixture may not work. {next.Name} {next.Version} will replace it.\n\nYour mods and their settings stay.{byName} The old loader and its settings are first copied to a backup folder in the game folder. Replace the loader?"
            : $"Quality already works with {Download.For(loader).Name}, the mod loader you have. You chose {next.Name} {next.Version} instead.\n\nYour mods and their settings stay.{byName} The old loader and its settings are first copied to a backup folder in the game folder. Switch the loader?";
        if (replace && MessageBox.Show(this, question, Text, MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
        var isNew = loader != wanted || mixed || _game.IsDamaged;
        await Work(setup => setup.Install(wanted, replace, beside), "Start the game through Steam. Your options are under Settings, then Quality."
            + (!isNew ? "" : " The first start takes about a minute or more, and the game shows nothing meanwhile. Let it finish. "
                + (wanted == Loader.BepInEx ? "BepInEx needs the internet this once, and its console window shows what it is doing." : "ModKit opens a console window next to the game. That's normal.")));
    }

    private async Task Uninstall()
    {
        var keepsLoader = new Setup(_game!, _ => { }).KeepsLoader;
        using var dialog = new Form { Text = "Uninstall Quality", Font = Font, BackColor = Back, ForeColor = Color.White, AutoScaleDimensions = new SizeF(96f, 96f), AutoScaleMode = AutoScaleMode.Dpi, ClientSize = new Size(500, 260), FormBorderStyle = FormBorderStyle.FixedDialog, MaximizeBox = false, MinimizeBox = false, ShowInTaskbar = false, StartPosition = FormStartPosition.CenterParent };
        CheckBox Choice(string text, bool enabled = true) => new() { Text = text, AutoSize = true, Enabled = enabled, Margin = new Padding(0, 6, 0, 0), MaximumSize = new Size(440, 0) };
        var options = Choice("Also delete my Quality options");
        var loader = Choice(keepsLoader == null ? $"Also remove {Download.For(_game!.Loader).Name}, the mod loader" : "Also remove the mod loader", keepsLoader == null);
        var (yes, no) = (MakeButton("Uninstall", Accent), MakeButton("Cancel"));
        (yes.DialogResult, no.DialogResult) = (DialogResult.OK, DialogResult.Cancel);
        var buttons = new FlowLayoutPanel { AutoSize = true, Margin = new Padding(0, 18, 0, 0) };
        buttons.Controls.AddRange(new Control[] { yes, no });
        var all = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false, Padding = new Padding(24, 18, 24, 12) };
        var text = Words("This removes Quality from the game. Your careers and your other mods stay.");
        text.MaximumSize = new Size(440, 0);
        all.Controls.AddRange(new Control[] { text, options, loader });
        if (keepsLoader != null)
        {
            var reason = Words(keepsLoader, Quiet);
            (reason.MaximumSize, reason.Margin) = (new Size(420, 0), new Padding(18, 0, 0, 0));
            all.Controls.Add(reason);
        }
        all.Controls.Add(buttons);
        dialog.Controls.Add(all);
        (dialog.AcceptButton, dialog.CancelButton) = (yes, no);
        if (dialog.ShowDialog(this) == DialogResult.OK) await Work(setup => setup.Uninstall(options.Checked, loader.Checked), null);
    }

    private async Task Work(Action<Setup> work, string? next)
    {
        var (folder, chosen) = (_game!.Folder, Chosen);
        _change.Visible = _choice.Visible = _install.Visible = _uninstall.Visible = false;
        (_progress.Value, _progress.Visible, _result.Text) = (0, true, "Working...");
        IProgress<int> progress = new Progress<int>(percent =>
        {
            _progress.Value = Math.Min(100, percent);
            if (_progress.Visible) _result.Text = percent < 100 ? $"Downloading the mod loader: {percent}%" : "Installing...";
        });
        var lines = new List<string>();
        var (failed, needsRights, last) = (false, false, -1);
        try
        {
            var setup = new Setup(new Game(folder), percent => { if (percent != last) progress.Report(last = percent); });
            await Task.Run(() => work(setup));
            lines.AddRange(setup.Done);
            if (next != null) lines.AddRange(new[] { "", next });
        }
        catch (Exception e)
        {
            (failed, needsRights) = (true, e is NoAccess);
            lines.Add(e is Problem or NoAccess ? e.Message : $"Something went wrong, and everything was put back. {e.Message}");
        }
        _progress.Visible = false;
        _change.Visible = true;
        _result.Lines = lines.ToArray();
        Describe(folder);
        if (failed) Choose(chosen); // So that trying again does the same.
        if (needsRights && MessageBox.Show(this, "Windows doesn't let the installer change the game folder. Start it again as administrator?", Text, MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes) StartAsAdministrator(folder);
    }

    private void StartAsAdministrator(string folder)
    {
        try { Process.Start(new ProcessStartInfo(Assembly.GetExecutingAssembly().Location, $"--game \"{folder.TrimEnd('\\')}\" --loader {Chosen}") { Verb = "runas", UseShellExecute = true }); }
        catch (System.ComponentModel.Win32Exception) { return; } // The player said no to Windows.
        Close();
    }

    private static void Open(string page) => Process.Start(new ProcessStartInfo(page) { UseShellExecute = true });
}
