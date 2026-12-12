using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

internal sealed class Studio : Form
{
    private readonly TextBox title = new TextBox { Width = 260 };
    private string description;
    private string sourceLanguage;
    private string musicPath;
    private string customStyle;
    private List<FilmCharacter> characters = new List<FilmCharacter>();
    private readonly ComboBox language = Options("English", "Arabic", "German");
    private readonly ComboBox style = Options(Production.Styles.Keys.ToArray());
    private readonly ComboBox resolution = Options("480", "720", "1080", "1440", "2160");
    private readonly ComboBox fps = Options("24", "25", "30", "60");
    private readonly ComboBox aspect = Options("16:9", "9:16", "1:1", "4:5", "21:9");
    private readonly NumericUpDown duration = new NumericUpDown { Minimum = 15, Maximum = 1800, Value = 60, Width = 70 };
    private readonly NumericUpDown thermal = new NumericUpDown { Minimum = 45, Maximum = 95, Value = 82, Width = 60 };
    private readonly NumericUpDown electricity = new NumericUpDown { Minimum = 0, Maximum = 5, DecimalPlaces = 2,
        Increment = 0.01M, Value = 0, Width = 64 };
    private readonly CheckBox interpolate = new CheckBox { Text = "RIFE motion interpolation", AutoSize = true };
    private readonly CheckBox upscale = new CheckBox { Text = "Real-ESRGAN stills", AutoSize = true };
    private readonly CheckBox generateArt = new CheckBox { Text = "Stable Diffusion artwork", AutoSize = true };
    private readonly DataGridView storyboard = new DataGridView {
        Dock = DockStyle.Fill, RowHeadersVisible = false, MultiSelect = false,
        AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
        AutoSizeRowsMode = DataGridViewAutoSizeRowsMode.AllCells, SelectionMode = DataGridViewSelectionMode.CellSelect
    };
    private readonly Label status = new Label { Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, AutoEllipsis = true };
    private readonly Button render = new Button { Text = "Generate MP4", AutoSize = true };
    private readonly Button stop = new Button { Text = "Cancel", AutoSize = true, Enabled = false };
    private readonly Button preview = new Button { Text = "Preview MP4", AutoSize = true };
    private readonly Panel editor = new Panel { Dock = DockStyle.Fill };
    private string projectFile;
    private CancellationTokenSource job;
    private bool automated;
    private bool dark;

    [STAThread]
    private static int Main(string[] args)
    {
        if (args.Length != 0 && args[0] == "--gui-smoke")
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            return Smoke();
        }
        if (args.Length != 0)
        {
            string dir = args.Length == 2 ? Path.GetFullPath(args[1]) : Path.Combine(Production.Root, "projects", "The Last Beacon");
            try
            {
                if (args[0] == "--benchmark" || args[0] == "--benchmark-wan")
                {
                    Benchmark(dir, args[0] == "--benchmark-wan");
                    return 0;
                }
                if (args[0] == "--writer-smoke")
                {
                    Directory.CreateDirectory(dir);
                    Project draft = LocalWriter.Draft(Blank(), "An observatory rediscovers the first star after a long storm.", CancellationToken.None);
                    draft.Scenes[0].German = LocalWriter.Translate(new[] { draft.Scenes[0].Narration }, "English", "German", CancellationToken.None)[0];
                    draft.Scenes[0].Arabic = LocalWriter.Translate(new[] { draft.Scenes[0].Narration }, "English", "Arabic", CancellationToken.None)[0];
                    Production.Save(draft, Path.Combine(dir, "writer-test.json"));
                    var germanDraft = Blank();
                    germanDraft.Language = "German";
                    LocalWriter.Draft(germanDraft, "Zwei Freunde sehen nach einem Sturm den ersten Stern.", CancellationToken.None);
                    Production.Save(germanDraft, Path.Combine(dir, "german-draft.json"));
                    var arabicDraft = Blank();
                    arabicDraft.Language = "Arabic";
                    LocalWriter.Draft(arabicDraft, "صديقان يراقبان النجوم بعد العاصفة.", CancellationToken.None);
                    Production.Save(arabicDraft, Path.Combine(dir, "arabic-draft.json"));
                    string stale = Path.Combine(dir, "error.log");
                    if (File.Exists(stale)) File.Delete(stale);
                    return 0;
                }
                bool sample = args[0] == "--sample" || args[0] == "--sample-ai" || args[0] == "--sample-wan";
                if (!sample && args[0] != "--render") return 2;
                Directory.CreateDirectory(dir);
                string path = Path.Combine(dir, "project.json");
                Project project = sample ? Demo()
                    : Production.Json.Deserialize<Project>(File.ReadAllText(path));
                if (args[0] == "--sample-ai" || args[0] == "--sample-wan")
                {
                    project.GenerateArt = true;
                    project.Interpolate = true;
                }
                if (args[0] == "--sample-wan")
                {
                    project.Scenes[3].Wan = true;
                    project.Scenes[3].Seconds = 5;
                    project.Scenes[3].Prompt += ", the beam sweeps slowly from left to right across moving fog";
                    project.Scenes[3].Media = Directory.GetFiles(dir, "scene-04-ai-*.png")
                        .FirstOrDefault(candidate => !candidate.EndsWith(".partial.png", StringComparison.OrdinalIgnoreCase));
                }
                if (sample) Production.Save(project, path);
                string log = Path.Combine(dir, "production.log");
                File.WriteAllText(log, "");
                Production.Render(project, dir, message => File.AppendAllText(log, message + Environment.NewLine), CancellationToken.None);
                string oldError = Path.Combine(dir, "error.log");
                if (File.Exists(oldError)) File.Delete(oldError);
                return 0;
            }
            catch (Exception error)
            {
                Console.Error.WriteLine(error);
                if (Directory.Exists(dir)) File.WriteAllText(Path.Combine(dir, "error.log"), error.ToString());
                return 1;
            }
        }
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        Application.Run(new Studio());
        return 0;
    }

    private static void Benchmark(string dir, bool motion)
    {
        Directory.CreateDirectory(dir);
        const string prompt = "At dawn a small red sailboat glides past a stone lighthouse on a misty mountain lake, close shore at left, wide shot.";
        foreach (string preset in new[] { "Cinematic landscape", "Anime palette", "3D cartoon palette" })
        {
            var project = Blank();
            project.Title = "Lighthouse benchmark";
            project.Style = preset;
            project.Duration = 15;
            project.Resolution = 480;
            project.GenerateArt = !motion;
            project.Scenes.Add(new Scene { Prompt = prompt, Wan = motion });
            string folder = Path.Combine(dir, preset);
            Production.Save(project, Path.Combine(folder, "project.json"));
            string log = Path.Combine(folder, "production.log");
            File.WriteAllText(log, "");
            Production.Render(project, folder, message => File.AppendAllText(log, message + Environment.NewLine), CancellationToken.None);
        }
    }

    private static int Smoke()
    {
        string folder = Path.Combine(Production.Root, "projects", "validation", "editor");
        Directory.CreateDirectory(folder);
        string log = Path.Combine(folder, "smoke.log");
        int result = 1;
        using (var studio = new Studio())
        using (var timer = new System.Windows.Forms.Timer { Interval = 200 })
        {
            studio.automated = true;
            studio.Shown += (sender, args) =>
            {
                var test = Demo();
                test.Duration = 15;
                test.Resolution = 480;
                test.Aspect = "9:16";
                test.Style = "Anime palette";
                test.Interpolate = true;
                test.Upscale = true;
                test.Scenes = test.Scenes.Take(2).ToList();
                test.Scenes[0].Seconds = 6;
                test.Library = new List<FilmCharacter> { new FilmCharacter { Name = "Mara", Appearance = "red hood", Voice = "Female" } };
                test.Scenes[0].Characters = "Mara";
                test.Scenes[1].Media = Path.Combine(Production.Root, "projects", "The Last Beacon", "export.mp4");
                studio.SetProject(test, Path.Combine(folder, "project.json"));
                studio.ToggleTheme();
                studio.ToggleTheme();
                using (var library = new CharacterLibrary(test.Library))
                    if (!library.Items.Any(item => item.Name == "Mara")) throw new InvalidOperationException("The character library lost the project character.");
                using (var youtube = new YouTube(null, test.Title, test.Description))
                    if (youtube.Text != "YouTube Studio") throw new InvalidOperationException("The YouTube dialog did not initialize.");
                studio.storyboard.CurrentCell = studio.storyboard.Rows[1].Cells[0];
                studio.MoveScene(-1);
                studio.MoveScene(1);
                if (Cell(studio.storyboard.Rows[1], 1) != test.Scenes[1].Media)
                    throw new InvalidOperationException("Reordering the storyboard changed its scene data.");
                studio.render.PerformClick();
                timer.Start();
            };
            timer.Tick += (sender, args) =>
            {
                if (studio.job != null) return;
                timer.Stop();
                File.WriteAllText(log, studio.status.Text);
                result = studio.status.Text.StartsWith("Export ready", StringComparison.Ordinal) ? 0 : 1;
                studio.Close();
            };
            Application.Run(studio);
        }
        return result;
    }

    private Studio()
    {
        Text = "AI Film & YouTube Studio";
        Width = 1180;
        Height = 720;
        MinimumSize = new Size(920, 580);
        Font = new Font("Segoe UI", 10);
        BackColor = Color.FromArgb(244, 246, 250);
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(20), ColumnCount = 1, RowCount = 5 };
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 59));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 75));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 78));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 35));
        Controls.Add(layout);
        layout.Controls.Add(new Label { Text = "Film Studio", Font = new Font("Segoe UI Semibold", 25), AutoSize = true, ForeColor = Color.FromArgb(19, 34, 60) }, 0, 0);

        var settings = Bar();
        settings.Controls.Add(Field("Project title", title));
        settings.Controls.Add(Field("Narration", language));
        settings.Controls.Add(Field("Artwork preset", style));
        settings.Controls.Add(Field("Seconds", duration));
        settings.Controls.Add(Field("Export height", resolution));
        settings.Controls.Add(Field("FPS", fps));
        settings.Controls.Add(Field("Aspect", aspect));
        settings.Controls.Add(Field("GPU limit °C", thermal));
        settings.Controls.Add(Field("€/kWh", electricity));
        layout.Controls.Add(settings, 0, 1);
        layout.Controls.Add(editor, 0, 2);
        var editorLayout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3 };
        editorLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 34));
        editorLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        editorLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 43));
        editor.Controls.Add(editorLayout);
        editorLayout.Controls.Add(new Label {
            Text = "Storyboard   ·   One row per scene. Attach media or generate artwork from a visual prompt.",
            AutoSize = true, ForeColor = Color.FromArgb(52, 65, 87)
        }, 0, 0);
        storyboard.Columns.Add("narration", "Narration / script");
        storyboard.Columns.Add("media", "Local image or video");
        storyboard.Columns.Add("arabic", "Arabic subtitle");
        storyboard.Columns.Add("german", "German subtitle");
        storyboard.Columns.Add("prompt", "Visual prompt");
        storyboard.Columns.Add(new DataGridViewCheckBoxColumn { Name = "wan", HeaderText = "Wan motion", FillWeight = 32 });
        storyboard.Columns.Add("english", "English subtitle");
        storyboard.Columns.Add("seconds", "Scene sec.");
        storyboard.Columns["seconds"].FillWeight = 30;
        storyboard.Columns.Add("characters", "Characters");
        storyboard.Columns["characters"].FillWeight = 50;
        storyboard.Columns["arabic"].DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;
        storyboard.EditingControlShowing += (sender, args) =>
        {
            string column = storyboard.CurrentCell.OwningColumn.Name;
            args.Control.RightToLeft = column == "arabic" || (column == "narration" &&
                (sourceLanguage ?? (string)language.SelectedItem) == "Arabic") ? RightToLeft.Yes : RightToLeft.No;
        };
        storyboard.DefaultCellStyle.WrapMode = DataGridViewTriState.True;
        storyboard.BackgroundColor = Color.White;
        storyboard.BorderStyle = BorderStyle.FixedSingle;
        storyboard.RowTemplate.Height = 40;
        editorLayout.Controls.Add(storyboard, 0, 1);
        var editing = Bar();
        editing.Controls.Add(Action("Paste script", PasteScript));
        editing.Controls.Add(Action("Attach media", Attach));
        editing.Controls.Add(Action("Move up", () => MoveScene(-1)));
        editing.Controls.Add(Action("Move down", () => MoveScene(1)));
        editing.Controls.Add(Action("Delete scene", DeleteScene));
        editing.Controls.Add(interpolate);
        editing.Controls.Add(upscale);
        editing.Controls.Add(generateArt);
        editorLayout.Controls.Add(editing, 0, 2);
        var actions = Bar();
        actions.WrapContents = true;
        actions.Controls.Add(Action("New", () => { if (job == null && ConfirmReplace()) SetProject(Blank(), null); }));
        actions.Controls.Add(Action("Open project", OpenProject));
        actions.Controls.Add(Action("Save", () => TryAction(SaveProject)));
        actions.Controls.Add(Action("Load sample", () => { if (job == null && ConfirmReplace()) SetProject(Demo(), null); }));
        actions.Controls.Add(Action("Draft from idea", () => DraftFromIdea(false)));
        actions.Controls.Add(Action("Quick film", () => DraftFromIdea(true)));
        actions.Controls.Add(Action("Translate subtitles", TranslateSubtitles));
        render.BackColor = Color.FromArgb(37, 75, 186);
        render.ForeColor = Color.White;
        render.FlatStyle = FlatStyle.Flat;
        render.Click += RenderClicked;
        actions.Controls.Add(render);
        stop.Click += (sender, args) => { if (job != null) job.Cancel(); };
        actions.Controls.Add(stop);
        preview.Click += (sender, args) => OpenExport(false);
        actions.Controls.Add(preview);
        actions.Controls.Add(Action("Open exports", () => OpenExport(true)));
        actions.Controls.Add(Action("Models", ShowModels));
        actions.Controls.Add(Action("Music", ChooseMusic));
        actions.Controls.Add(Action("YouTube", OpenYouTube));
        actions.Controls.Add(Action("Characters", OpenCharacters));
        actions.Controls.Add(Action("Style prompt", EditStyle));
        actions.Controls.Add(Action("Description", () =>
        {
            if (job != null) return;
            string value = TextInput("Video description", "This text is saved with the export.", "Apply description", description);
            if (value != null) description = value.Trim();
        }));
        actions.Controls.Add(Action("Estimate", () => TryAction(() =>
        {
            if (job != null) return;
            Project project = ReadProject();
            if (project.Scenes.Count == 0) throw new ArgumentException("Add storyboard scenes before estimating a render.");
            TimeSpan time = Production.Estimate(project);
            status.Text = "Rough first-render estimate  ·  " + ((int)time.TotalMinutes) + "m " + time.Seconds + "s  ·  completed scenes can be reused";
        })));
        actions.Controls.Add(Action("Light / dark", ToggleTheme));
        actions.Controls.Add(Action("Hardware", () => TryAction(() =>
        {
            MessageBox.Show(this, Production.HardwareOverview(),
                "Local hardware", MessageBoxButtons.OK, MessageBoxIcon.Information);
        })));
        layout.Controls.Add(actions, 0, 3);
        layout.Controls.Add(status, 0, 4);
        SetProject(Blank(), null);
        FormClosing += (sender, args) =>
        {
            if (job == null) return;
            job.Cancel();
            args.Cancel = true;
            status.Text = "Cancelling. Close the window once the current step has stopped.";
        };
        Shown += (sender, args) => TryAction(() => { Production.Tool("ffmpeg"); Production.Tool("ffprobe"); });
    }

    private static ComboBox Options(params string[] values)
    {
        var result = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = values.Max(v => v.Length) * 7 + 34 };
        result.Items.AddRange(values);
        result.SelectedIndex = 0;
        return result;
    }

    private static FlowLayoutPanel Bar()
    {
        return new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = false, AutoScroll = true };
    }

    private static Control Field(string label, Control input)
    {
        var field = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.TopDown, WrapContents = false };
        field.Controls.Add(new Label { Text = label, AutoSize = true });
        field.Controls.Add(input);
        return field;
    }

    private Button Action(string label, Action click)
    {
        var button = new Button { Text = label, AutoSize = true };
        button.Click += (sender, args) => click();
        return button;
    }

    private void TryAction(Action action)
    {
        try { action(); }
        catch (Exception error)
        {
            status.Text = error.Message;
            if (!automated) MessageBox.Show(this, error.Message, "Film Studio", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private bool ConfirmReplace()
    {
        return !storyboard.Rows.Cast<DataGridViewRow>().Any(row => !row.IsNewRow) ||
            MessageBox.Show(this, "Open a different storyboard? Save any changes you want to keep first.", "Replace storyboard",
                MessageBoxButtons.OKCancel, MessageBoxIcon.Question) == DialogResult.OK;
    }

    private void SetProject(Project project, string path)
    {
        title.Text = project.Title;
        description = project.Description;
        sourceLanguage = project.SourceLanguage;
        musicPath = project.MusicPath;
        if (project.Library != null) characters = project.Library;
        else TryAction(() => characters = CharacterLibrary.Read());
        language.SelectedItem = project.Language;
        style.SelectedItem = project.Style;
        customStyle = project.CustomStyle;
        duration.Value = project.Duration;
        resolution.SelectedItem = project.Resolution.ToString();
        fps.SelectedItem = project.Fps.ToString();
        aspect.SelectedItem = project.Aspect ?? "16:9";
        thermal.Value = project.ThermalLimit;
        electricity.Value = project.ElectricityPrice;
        interpolate.Checked = project.Interpolate;
        upscale.Checked = project.Upscale;
        generateArt.Checked = project.GenerateArt;
        storyboard.Rows.Clear();
        foreach (var scene in project.Scenes)
            storyboard.Rows.Add(scene.Narration, scene.Media, scene.Arabic, scene.German, scene.Prompt, scene.Wan, scene.English,
                scene.Seconds == 0 ? "" : scene.Seconds.ToString(), scene.Characters);
        projectFile = path;
        status.Text = path == null ? "Add a scene or load the sample to get started." : Path.GetDirectoryName(path);
    }

    private Project ReadProject()
    {
        storyboard.EndEdit();
        return new Project {
            Title = String.IsNullOrWhiteSpace(title.Text) ? "Untitled film" : title.Text.Trim(),
            Language = (string)language.SelectedItem, Style = (string)style.SelectedItem, Duration = (int)duration.Value,
            Description = description, SourceLanguage = sourceLanguage ?? (string)language.SelectedItem, MusicPath = musicPath, CustomStyle = customStyle,
            Library = characters,
            Resolution = Int32.Parse((string)resolution.SelectedItem), Fps = Int32.Parse((string)fps.SelectedItem),
            Aspect = (string)aspect.SelectedItem,
            Interpolate = interpolate.Checked, Upscale = upscale.Checked,
            GenerateArt = generateArt.Checked,
            ElectricityPrice = electricity.Value,
            ThermalLimit = (int)thermal.Value, Scenes = storyboard.Rows.Cast<DataGridViewRow>().Where(row => !row.IsNewRow)
                .Select(row => new Scene { Narration = Cell(row, 0), Media = Cell(row, 1), Arabic = Cell(row, 2), German = Cell(row, 3),
                    Prompt = Cell(row, 4), Wan = Object.Equals(row.Cells[5].Value, true), English = Cell(row, 6),
                    Seconds = SceneSeconds(row), Characters = Cell(row, 8) }).ToList()
        };
    }

    private static string Cell(DataGridViewRow row, int i) { return Convert.ToString(row.Cells[i].Value); }

    private static int SceneSeconds(DataGridViewRow row)
    {
        string value = Cell(row, 7).Trim();
        if (value.Length == 0) return 0;
        int seconds;
        if (!Int32.TryParse(value, out seconds) || seconds < 1 || seconds > 1800)
            throw new ArgumentException("Scene " + (row.Index + 1) + " needs a whole number of seconds between 1 and 1800.");
        return seconds;
    }

    private void SaveProject()
    {
        if (job != null) return;
        var data = ReadProject();
        if (projectFile == null)
        {
            string folder = Path.Combine(Production.Root, "projects", Guid.NewGuid().ToString("N"));
            projectFile = Path.Combine(folder, "project.json");
        }
        Production.Save(data, projectFile);
        sourceLanguage = data.SourceLanguage;
        status.Text = "Saved project  ·  " + Path.GetDirectoryName(projectFile);
    }

    private void OpenProject()
    {
        if (job != null || !ConfirmReplace()) return;
        using (var dialog = new OpenFileDialog { Filter = "Studio project|project.json|Project backup|project.json.bak" })
            if (dialog.ShowDialog(this) == DialogResult.OK)
                TryAction(() => SetProject(Production.Json.Deserialize<Project>(File.ReadAllText(dialog.FileName)),
                    Path.Combine(Path.GetDirectoryName(dialog.FileName), "project.json")));
    }

    private void Attach()
    {
        storyboard.EndEdit();
        using (var dialog = new OpenFileDialog { Filter = "Images and videos|*.png;*.jpg;*.jpeg;*.bmp;*.webp;*.mp4;*.mov;*.mkv;*.webm" })
        {
            if (dialog.ShowDialog(this) != DialogResult.OK) return;
            var row = storyboard.CurrentRow;
            if (row == null || row.IsNewRow) storyboard.Rows.Add("", dialog.FileName, "", "");
            else row.Cells[1].Value = dialog.FileName;
        }
    }

    private void PasteScript()
    {
        string script = TextInput("Paste script", "Separate scenes with a blank line. Scene time is shared unless you set it in the storyboard.",
            "Add scenes");
        if (String.IsNullOrWhiteSpace(script)) return;
        foreach (string paragraph in Regex.Split(script.Trim(), @"\r?\n[ \t]*\r?\n"))
            if (!String.IsNullOrWhiteSpace(paragraph)) storyboard.Rows.Add(paragraph.Trim(), "", "", "");
    }

    private string TextInput(string caption, string instructions, string confirm, string initialText = null)
    {
        using (var dialog = new Form { Text = caption, StartPosition = FormStartPosition.CenterParent,
            ClientSize = new Size(640, 345), MinimizeBox = false, MaximizeBox = false })
        {
            var input = new TextBox { Multiline = true, Dock = DockStyle.Fill, ScrollBars = ScrollBars.Vertical,
                Text = initialText ?? "",
                RightToLeft = (string)language.SelectedItem == "Arabic" ? RightToLeft.Yes : RightToLeft.No };
            var add = new Button { Text = confirm, Dock = DockStyle.Bottom, Height = 36, DialogResult = DialogResult.OK };
            var label = new Label { Text = instructions, Dock = DockStyle.Top, Height = 26 };
            dialog.Controls.Add(input);
            dialog.Controls.Add(add);
            dialog.Controls.Add(label);
            return dialog.ShowDialog(this) == DialogResult.OK ? input.Text : null;
        }
    }

    private async void DraftFromIdea(bool renderDraft)
    {
        if (job != null || !ConfirmReplace()) return;
        string idea = TextInput(renderDraft ? "Quick film" : "Draft from idea",
            "Enter a topic or story idea. The project uses the language, style, duration and resolution selected on the dashboard.",
            renderDraft ? "Generate film" : "Draft storyboard");
        if (String.IsNullOrWhiteSpace(idea)) return;
        bool ready = await RunWriter("Drafting a three-scene storyboard on this PC", (project, token) =>
        {
            LocalWriter.Draft(project, idea, token);
            if (renderDraft)
                project.GenerateArt = Availability("sd-cli", Path.Combine(Production.Root, "dependencies", "sd", "sd15-q4.gguf")) == "Installed";
            return project;
        }, null);
        if (ready && renderDraft) render.PerformClick();
    }

    private async void TranslateSubtitles()
    {
        if (job != null) return;
        await RunWriter("Translating missing subtitles on this PC", (project, token) =>
        {
            FillTranslation(project, "Arabic", scene => scene.Arabic, (scene, value) => scene.Arabic = value, token);
            FillTranslation(project, "German", scene => scene.German, (scene, value) => scene.German = value, token);
            FillTranslation(project, "English", scene => scene.English, (scene, value) => scene.English = value, token);
            return project;
        }, projectFile);
    }

    private static void FillTranslation(Project project, string target, Func<Scene, string> read,
        Action<Scene, string> write, CancellationToken token)
    {
        if (project.SourceLanguage == target) return;
        Scene[] missing = project.Scenes.Where(scene => String.IsNullOrWhiteSpace(read(scene)) &&
            !String.IsNullOrWhiteSpace(scene.Narration)).ToArray();
        string[] translated = LocalWriter.Translate(missing.Select(scene => scene.Narration).ToArray(),
            project.SourceLanguage, target, token);
        for (int i = 0; i < missing.Length; i++) write(missing[i], translated[i]);
    }

    private async Task<bool> RunWriter(string message, Func<Project, CancellationToken, Project> work, string path)
    {
        try
        {
            var project = ReadProject();
            BeginJob(message);
            project = await Task.Run(() => work(project, job.Token));
            SetProject(project, path);
            status.Text = "Review and save the updated storyboard.";
            return true;
        }
        catch (OperationCanceledException) { status.Text = "Writing cancelled."; }
        catch (Exception error) { TryAction(() => { throw new InvalidOperationException(error.Message, error); }); }
        finally { EndJob(); }
        return false;
    }

    private void MoveScene(int offset)
    {
        storyboard.EndEdit();
        var row = storyboard.CurrentRow;
        if (row == null || row.IsNewRow) return;
        int next = row.Index + offset;
        if (next < 0 || next >= storyboard.NewRowIndex) return;
        storyboard.Rows.Remove(row);
        storyboard.Rows.Insert(next, row);
        storyboard.CurrentCell = row.Cells[0];
    }

    private void DeleteScene()
    {
        if (storyboard.CurrentRow != null && !storyboard.CurrentRow.IsNewRow) storyboard.Rows.Remove(storyboard.CurrentRow);
    }

    private async void RenderClicked(object sender, EventArgs args)
    {
        if (job != null) return;
        try
        {
            SaveProject();
            var project = ReadProject();
            string folder = Path.GetDirectoryName(projectFile);
            BeginJob("Preparing render");
            var progress = new Progress<string>(message => status.Text = message);
            string output = await Task.Run(() => Production.Render(project, folder, ((IProgress<string>)progress).Report, job.Token));
            status.Text = "Export ready  ·  " + output;
        }
        catch (OperationCanceledException) { status.Text = "Cancelled. Generate again to reuse completed scenes."; }
        catch (Exception error)
        {
            if (projectFile != null)
                TryAction(() => File.WriteAllText(Path.Combine(Path.GetDirectoryName(projectFile), "error.log"), error.ToString()));
            TryAction(() => { throw new InvalidOperationException(error.Message, error); });
        }
        finally
        {
            EndJob();
        }
    }

    private void BeginJob(string message)
    {
        job = new CancellationTokenSource();
        render.Enabled = false;
        stop.Enabled = true;
        editor.Enabled = false;
        status.Text = message;
    }

    private void EndJob()
    {
        if (job != null) job.Dispose();
        job = null;
        render.Enabled = true;
        stop.Enabled = false;
        editor.Enabled = true;
    }

    private void OpenExport(bool folder)
    {
        TryAction(() => {
            if (projectFile == null) throw new InvalidOperationException("Save or generate the project first.");
            string directory = Path.GetDirectoryName(projectFile);
            string path = folder ? directory : Path.Combine(directory, "export.mp4");
            if (!folder && !File.Exists(path)) throw new InvalidOperationException("Generate an MP4 first.");
            Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
        });
    }

    private void ChooseMusic()
    {
        if (job != null) return;
        if (!String.IsNullOrWhiteSpace(musicPath) && MessageBox.Show(this, "Clear the current music file and return to the synthesized score?",
            "Music", MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes)
        {
            musicPath = null;
            status.Text = "Synthesized score selected.";
            return;
        }
        using (var dialog = new OpenFileDialog { Filter = "Local audio|*.wav;*.mp3;*.m4a;*.aac;*.flac;*.ogg;*.opus" })
            if (dialog.ShowDialog(this) == DialogResult.OK)
            {
                musicPath = dialog.FileName;
                status.Text = "Music selected  ·  " + Path.GetFileName(musicPath);
            }
    }

    private void OpenYouTube()
    {
        if (job != null) return;
        string video = projectFile == null ? null : Path.Combine(Path.GetDirectoryName(projectFile), "export.mp4");
        using (var online = new YouTube(video, title.Text, description)) online.ShowDialog(this);
    }

    private void OpenCharacters()
    {
        if (job != null) return;
        TryAction(() =>
        {
            using (var library = new CharacterLibrary(characters))
                if (library.ShowDialog(this) == DialogResult.OK) characters = library.Items;
        });
    }

    private void EditStyle()
    {
        if (job != null) return;
        string text = TextInput("Project style prompt", "Add lighting, color, camera or visual style instructions to every AI scene.",
            "Apply style prompt", customStyle);
        if (text == null) return;
        customStyle = text.Trim();
        status.Text = "Style prompt applied to the project.";
    }

    private void ShowModels()
    {
        string deps = Path.Combine(Production.Root, "dependencies");
        string statusText = String.Join("\n", new[] {
            "Stable Diffusion 1.5 artwork  ·  " + Availability("sd-cli", Path.Combine(deps, "sd", "sd15-q4.gguf")),
            "Wan VACE 1.3B motion  ·  " + Availability("sd-cli", Path.Combine(deps, "wan", "vace-q5.gguf"),
                Path.Combine(deps, "wan", "umt5-q4.gguf"), Path.Combine(deps, "wan", "wan-vae.safetensors")),
            "Qwen 2.5 writing  ·  " + Availability("llama-completion", Path.Combine(deps, "writer", "qwen-q4.gguf")),
            "Argos translation  ·  " + (Directory.Exists(Path.Combine(deps, "translation", "models")) &&
                Directory.GetFiles(Path.Combine(deps, "translation", "models"), "metadata.json", SearchOption.AllDirectories).Length >= 4 ? "Installed" : "Model packages incomplete"),
            "Real-ESRGAN still upscaling  ·  " + Availability("realesrgan-ncnn-vulkan"),
            "RIFE motion interpolation  ·  " + Availability("rife-ncnn-vulkan"),
            "eSpeak NG fallback narration  ·  " + Availability("espeak-ng")
        });
        MessageBox.Show(this, statusText + "\n\nModel folder\n" + deps, "Local model availability", MessageBoxButtons.OK, MessageBoxIcon.Information);
    }

    private static string Availability(string tool, params string[] assets)
    {
        if (assets.Any(asset => !File.Exists(asset))) return "Weights unavailable";
        try { Production.Tool(tool); return "Installed"; }
        catch (FileNotFoundException) { return "Runtime unavailable"; }
    }

    private void ToggleTheme()
    {
        dark = !dark;
        var foreground = dark ? Color.FromArgb(230, 234, 243) : Color.FromArgb(19, 34, 60);
        var background = dark ? Color.FromArgb(31, 39, 55) : Color.FromArgb(244, 246, 250);
        var field = dark ? Color.FromArgb(43, 53, 72) : Color.White;
        ApplyTheme(this, foreground, background, field);
        storyboard.BackgroundColor = field;
        storyboard.GridColor = dark ? Color.FromArgb(62, 76, 97) : Color.Gainsboro;
        storyboard.EnableHeadersVisualStyles = !dark;
        storyboard.ColumnHeadersDefaultCellStyle.BackColor = background;
        storyboard.ColumnHeadersDefaultCellStyle.ForeColor = foreground;
        storyboard.DefaultCellStyle.BackColor = field;
        storyboard.DefaultCellStyle.ForeColor = foreground;
        render.ForeColor = Color.White;
        render.BackColor = Color.FromArgb(37, 75, 186);
    }

    private static void ApplyTheme(Control control, Color foreground, Color background, Color field)
    {
        control.ForeColor = foreground;
        control.BackColor = control is TextBox || control is ComboBox || control is NumericUpDown || control is Button ? field : background;
        foreach (Control child in control.Controls) ApplyTheme(child, foreground, background, field);
    }

    private static Project Blank()
    {
        return new Project { Title = "Untitled film", Language = "English", Style = "Cinematic landscape",
            Duration = 60, Resolution = 1080, Fps = 24, Aspect = "16:9", ThermalLimit = 82, Scenes = new List<Scene>() };
    }

    private static Project Demo()
    {
        var demo = Blank();
        demo.Title = "The Last Beacon";
        demo.Description = "When her father fails to return before nightfall, Mara climbs to an old signal tower above the valley.";
        demo.SourceLanguage = "English";
        demo.Scenes.AddRange(new[] {
            new Scene { Narration = "By the time the valley lost its last light, Mara knew someone was still on the mountain.",
                Prompt = "Ultra wide view of a remote alpine valley at blue hour, a distant stone beacon tower in silhouette, thin layers of fog, dusk light",
                Arabic = "حين فقد الوادي آخر ضوء فيه، أدركت مارا أن أحدًا ما لا يزال على الجبل.",
                German = "Als im Tal das letzte Licht erlosch, wusste Mara, dass noch jemand auf dem Berg war." },
            new Scene { Narration = "She carried a small lantern up the old trail, shielding its flame from the wind.",
                Prompt = "Close view from behind a lone hiker with a red hood and a glowing lantern on a rugged alpine trail, dusk wind, low camera angle",
                Arabic = "حملت فانوسًا صغيرًا وصعدت الدرب القديم، تحمي شعلته من الريح.",
                German = "Sie trug eine kleine Laterne den alten Pfad hinauf und schützte die Flamme vor dem Wind." },
            new Scene { Narration = "At the ridge, three faint flashes broke through the mist. It was the signal her father had taught her.",
                Prompt = "Long lens view over a rocky mountain ridge into blue fog, three tiny amber glimmers far across a dark valley, deep silhouettes",
                Arabic = "عند القمة اخترقت الضباب ثلاث ومضات خافتة. كانت الإشارة التي علّمها إياها أبوها.",
                German = "Am Grat durchbrachen drei schwache Lichtblitze den Nebel. Es war das Zeichen, das ihr Vater ihr beigebracht hatte." },
            new Scene { Narration = "Mara opened the tower and set her lantern behind the lens. One flame became a beam across the valley.",
                Prompt = "An old stone alpine signal tower at night with a vivid golden lighthouse beam shining sideways through heavy fog, wide composition",
                Arabic = "فتحت مارا البرج ووضعت فانوسها خلف العدسة. فتحولت الشعلة إلى حزمة ضوء تعبر الوادي.",
                German = "Mara öffnete den Turm und stellte ihre Laterne hinter die Linse. Aus einer Flamme wurde ein Lichtstrahl über dem Tal." },
            new Scene { Narration = "Far below, a light answered. Then another. By dawn, dozens of lanterns marked the safe way home.",
                Prompt = "High angle over a winding valley path marked by tiny golden lanterns, mist over alpine trees, first pink dawn light",
                Arabic = "في الأسفل البعيد أجاب ضوء، ثم آخر. ومع الفجر رسمت عشرات الفوانيس طريق العودة الآمن.",
                German = "Tief unten antwortete ein Licht. Dann noch eines. Im Morgengrauen markierten Dutzende Laternen den sicheren Heimweg." },
            new Scene { Narration = "When her father arrived, the tower was dark again. The valley no longer needed it.",
                Prompt = "Distant stone alpine beacon tower in daylight with a dark lantern room, two hikers in silhouette on a rocky path in foreground, calm dawn",
                Arabic = "عندما وصل أبوها، كان البرج قد أظلم من جديد. فالوادي لم يعد بحاجة إليه.",
                German = "Als ihr Vater ankam, war der Turm wieder dunkel. Das Tal brauchte ihn nicht mehr." }
        });
        return demo;
    }
}
