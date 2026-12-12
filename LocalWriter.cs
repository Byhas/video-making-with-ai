using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;

internal static class LocalWriter
{
    private sealed class DraftResult
    {
        public string Title { get; set; }
        public string Description { get; set; }
        public List<Scene> Scenes { get; set; }
    }

    private const string DraftSchema = @"{
        ""type"":""object"", ""additionalProperties"":false, ""required"":[""Title"",""Description"",""Scenes""],
        ""properties"":{
            ""Title"":{""type"":""string""}, ""Description"":{""type"":""string""},
            ""Scenes"":{""type"":""array"",""minItems"":3,""maxItems"":3,""items"":{
                ""type"":""object"",""additionalProperties"":false,""required"":[""Narration"",""Prompt""],
                ""properties"":{""Narration"":{""type"":""string""},""Prompt"":{""type"":""string""}}
            }}
        }
    }";

    internal static Project Draft(Project project, string topic, CancellationToken token)
    {
        string language = project.Language;
        if (language != "English") topic = Translate(new[] { topic }, language, "English", token)[0];
        string instruction = "Create a short, original film storyboard from the user's idea. Exactly three connected scenes: " +
            "opening, development and ending. Use one concise spoken sentence per scene. Write title, description, narration, " +
            "and each visual Prompt in English. Describe a concrete shot in each Prompt. Output the requested JSON only.";
        var result = Complete<DraftResult>(instruction, topic, DraftSchema, 720, token);
        if (result == null || String.IsNullOrWhiteSpace(result.Title) || result.Scenes == null ||
            result.Scenes.Count != 3 || result.Scenes.Any(scene => String.IsNullOrWhiteSpace(scene.Narration) || String.IsNullOrWhiteSpace(scene.Prompt)))
            throw new InvalidOperationException("The local writer returned an incomplete draft. Try a more specific story idea.");
        string[] fields = new[] { result.Title, result.Description ?? "" }.Concat(result.Scenes.Select(scene => scene.Narration)).ToArray();
        string[] localized = Translate(fields, "English", language, token);
        project.Title = localized[0];
        project.Description = localized[1];
        project.SourceLanguage = language;
        project.Scenes = result.Scenes;
        for (int i = 0; i < project.Scenes.Count; i++)
        {
            if (language != "English") project.Scenes[i].English = fields[i + 2];
            project.Scenes[i].Narration = localized[i + 2];
        }
        return project;
    }

    internal static string[] Translate(string[] texts, string from, string to, CancellationToken token)
    {
        if (from == to || texts.Length == 0) return texts;
        string python = Path.Combine(Production.Root, "dependencies", "translation", "python", "python.exe");
        string backend = Path.Combine(Production.Root, "local_translate.py");
        if (!File.Exists(python) || !File.Exists(backend))
            throw new FileNotFoundException("The offline translation runtime is missing.");
        string temp = Path.Combine(Production.Root, "projects", "translate-" + Guid.NewGuid().ToString("N") + ".tmp");
        Directory.CreateDirectory(Path.GetDirectoryName(temp));
        try
        {
            var serializer = new System.Web.Script.Serialization.JavaScriptSerializer();
            File.WriteAllText(temp, serializer.Serialize(texts), new UTF8Encoding(false));
            string response = Production.Run(python, new[] { backend, temp, Locale(from), Locale(to) },
                Production.Root, token, includeErrors: false);
            string[] translated = serializer.Deserialize<string[]>(response.Trim());
            if (translated == null || translated.Length != texts.Length)
                throw new InvalidOperationException("The local translator returned incomplete subtitles.");
            return translated;
        }
        finally
        {
            if (File.Exists(temp)) File.Delete(temp);
        }
    }

    private static string Locale(string language)
    {
        return language == "Arabic" ? "ar" : language == "German" ? "de" : "en";
    }

    private static T Complete<T>(string instruction, string content, string schema, int tokens, CancellationToken token)
    {
        string cli = Production.Tool("llama-completion");
        string model = Path.Combine(Production.Root, "dependencies", "writer", "qwen-q4.gguf");
        if (!File.Exists(model)) throw new FileNotFoundException("The Qwen writing model is missing from dependencies\\writer.");
        if (content.Length > 8000) throw new ArgumentException("Limit AI writing input to 8,000 characters.");
        string temp = Path.Combine(Production.Root, "projects", "writer-" + Guid.NewGuid().ToString("N") + ".tmp");
        Directory.CreateDirectory(Path.GetDirectoryName(temp));
        string prompt = "<|im_start|>system\n" + instruction + "<|im_end|>\n<|im_start|>user\n" +
            content.Replace("<|im_start|>", "").Replace("<|im_end|>", "") + "<|im_end|>\n<|im_start|>assistant\n";
        try
        {
            File.WriteAllText(temp, prompt, new UTF8Encoding(false));
            string response = Production.Run(cli, new[] { "-m", model, "-f", temp, "-n", tokens.ToString(),
                "-c", "4096", "-t", "6", "--no-conversation", "--no-display-prompt",
                "--temp", "0.35", "--seed", "73214", "--json-schema", schema }, Path.GetDirectoryName(cli), token, includeErrors: false);
            int begin = response.IndexOf('{');
            int end = response.LastIndexOf('}');
            if (begin < 0 || end < begin) throw new InvalidOperationException("The writing model did not return valid JSON.");
            return new System.Web.Script.Serialization.JavaScriptSerializer().Deserialize<T>(response.Substring(begin, end - begin + 1));
        }
        finally
        {
            if (File.Exists(temp)) File.Delete(temp);
        }
    }
}
