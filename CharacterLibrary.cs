using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows.Forms;

public sealed class FilmCharacter
{
    public string Name { get; set; }
    public string Appearance { get; set; }
    public string Personality { get; set; }
    public string Reference { get; set; }
    public string Voice { get; set; }
}

internal sealed class CharacterLibrary : Form
{
    private static readonly string FilePath = Path.Combine(Production.Root, "projects", "characters.json");
    private readonly DataGridView characters = new DataGridView { Dock = DockStyle.Fill, RowHeadersVisible = false,
        AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill };
    private readonly Label status = new Label { Dock = DockStyle.Bottom, Height = 28 };
    internal List<FilmCharacter> Items { get; private set; }

    internal CharacterLibrary(IEnumerable<FilmCharacter> projectCharacters)
    {
        Text = "Character Library";
        Width = 900;
        Height = 500;
        StartPosition = FormStartPosition.CenterParent;
        Items = Read();
        foreach (FilmCharacter item in projectCharacters ?? Enumerable.Empty<FilmCharacter>())
            if (!Items.Any(other => String.Equals(other.Name, item.Name, StringComparison.OrdinalIgnoreCase))) Items.Add(item);
        characters.Columns.Add("name", "Character name");
        characters.Columns.Add("appearance", "Appearance, hair, clothing and proportions");
        characters.Columns.Add("personality", "Personality / expression");
        characters.Columns.Add("reference", "Local reference image");
        characters.Columns.Add(new DataGridViewComboBoxColumn { Name = "voice", HeaderText = "Voice preference",
            DataSource = new[] { "Default", "Female", "Male" } });
        foreach (FilmCharacter item in Items)
            characters.Rows.Add(item.Name, item.Appearance, item.Personality, item.Reference, item.Voice ?? "Default");
        var actions = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 42 };
        var attach = new Button { Text = "Attach reference", AutoSize = true };
        var save = new Button { Text = "Save library", AutoSize = true };
        attach.Click += (sender, args) =>
        {
            using (var file = new OpenFileDialog { Filter = "Reference image|*.png;*.jpg;*.jpeg;*.bmp;*.webp" })
                if (file.ShowDialog(this) == DialogResult.OK)
                {
                    if (characters.CurrentRow == null || characters.CurrentRow.IsNewRow)
                        characters.Rows.Add("", "", "", file.FileName, "Default");
                    else characters.CurrentRow.Cells[3].Value = file.FileName;
                }
        };
        save.Click += (sender, args) => Save();
        actions.Controls.Add(attach);
        actions.Controls.Add(save);
        Controls.Add(characters);
        Controls.Add(status);
        Controls.Add(actions);
        status.Text = "Enter the saved character names in a storyboard row's Characters cell. Separate multiple names with commas.";
    }

    internal static List<FilmCharacter> Read()
    {
        return File.Exists(FilePath) ? Production.Json.Deserialize<List<FilmCharacter>>(File.ReadAllText(FilePath)) :
            new List<FilmCharacter>();
    }

    private void Save()
    {
        try
        {
            characters.EndEdit();
            var items = characters.Rows.Cast<DataGridViewRow>().Where(row => !row.IsNewRow).Select(row => new FilmCharacter {
                Name = Value(row, 0), Appearance = Value(row, 1), Personality = Value(row, 2),
                Reference = Value(row, 3), Voice = Value(row, 4)
            }).ToList();
            if (items.Any(item => String.IsNullOrWhiteSpace(item.Name) || item.Name.Contains(",")) ||
                items.Select(item => item.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count() != items.Count)
                throw new ArgumentException("Choose a unique, nonempty character name without commas for each row.");
            Production.SaveJson(items, FilePath);
            Items = items;
            DialogResult = DialogResult.OK;
        }
        catch (Exception error) { status.Text = error.Message; }
    }

    private static string Value(DataGridViewRow row, int i) { return Convert.ToString(row.Cells[i].Value).Trim(); }
}
