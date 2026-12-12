using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web;
using System.Windows.Forms;

internal sealed class YouTube : Form
{
    private static readonly string Settings = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PrivateFilmStudio");
    private static readonly string Credentials = Path.Combine(Settings, "youtube-client.dat");
    private static readonly byte[] Entropy = Encoding.UTF8.GetBytes("AI Film Studio YouTube OAuth");
    private const string TokenEndpoint = "https://oauth2.googleapis.com/token";
    private readonly string video;
    private readonly TextBox videoTitle = new TextBox { Dock = DockStyle.Top, MaxLength = 100 };
    private readonly TextBox description = new TextBox { Dock = DockStyle.Top, Multiline = true, Height = 90, MaxLength = 5000 };
    private readonly TextBox tags = new TextBox { Dock = DockStyle.Top, MaxLength = 500 };
    private readonly CheckBox synthetic = new CheckBox { Text = "Disclose realistic altered or synthetic media", AutoSize = true };
    private readonly CheckBox kids = new CheckBox { Text = "Made for kids", AutoSize = true };
    private readonly CheckBox includeThumb = new CheckBox { Text = "Include local thumbnail", AutoSize = true };
    private readonly Label status = new Label { Dock = DockStyle.Fill, AutoEllipsis = true };
    private readonly FlowLayoutPanel controls = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 86, WrapContents = true };
    private bool busy;

    private sealed class Connection
    {
        public string Id { get; set; }
        public string Secret { get; set; }
        public string Refresh { get; set; }
        public string Channel { get; set; }
    }

    internal YouTube(string video, string title, string details)
    {
        this.video = video;
        Text = "YouTube Studio";
        Width = 650;
        Height = 450;
        StartPosition = FormStartPosition.CenterParent;
        videoTitle.Text = title;
        description.Text = details;
        AddButton("Connect channel", Connect);
        AddButton("Private upload", () => Upload(null));
        AddButton("Schedule publication", Schedule);
        AddButton("Export analytics JSON", Analytics);
        Controls.Add(status);
        Controls.Add(controls);
        var choices = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 35 };
        choices.Controls.Add(synthetic);
        choices.Controls.Add(kids);
        choices.Controls.Add(includeThumb);
        Controls.Add(choices);
        Controls.Add(tags);
        Controls.Add(new Label { Text = "Tags, separated by commas", Dock = DockStyle.Top });
        Controls.Add(description);
        Controls.Add(new Label { Text = "Description", Dock = DockStyle.Top });
        Controls.Add(videoTitle);
        Controls.Add(new Label { Text = "Video title", Dock = DockStyle.Top });
        status.Text = File.Exists(Credentials) ? "A local account connection is saved." : "Connect with a Google Desktop OAuth client JSON to enable YouTube actions.";
        FormClosing += (sender, args) => { if (busy) args.Cancel = true; };
    }

    private void AddButton(string label, Func<Task> command)
    {
        var button = new Button { Text = label, AutoSize = true };
        button.Click += async (sender, args) =>
        {
            if (busy) return;
            busy = true;
            controls.Enabled = false;
            try { await command(); }
            catch (Exception error) { status.Text = error.Message; }
            finally { controls.Enabled = true; busy = false; }
        };
        controls.Controls.Add(button);
    }

    private static HttpClient Client()
    {
        ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12;
        return new HttpClient(new HttpClientHandler { AllowAutoRedirect = false }) { Timeout = TimeSpan.FromMinutes(8) };
    }

    private async Task Connect()
    {
        using (var dialog = new OpenFileDialog { Filter = "Google Desktop OAuth client|*.json" })
        {
            if (dialog.ShowDialog(this) != DialogResult.OK) return;
            var file = Production.Json.DeserializeObject(File.ReadAllText(dialog.FileName)) as Dictionary<string, object>;
            object settings;
            if (file == null || !file.TryGetValue("installed", out settings))
                throw new InvalidOperationException("Choose the Desktop app client JSON issued by Google Cloud.");
            var config = (Dictionary<string, object>)settings;
            var connection = new Connection { Id = Field(config, "client_id"), Secret = Field(config, "client_secret") };
            if (String.IsNullOrWhiteSpace(connection.Id))
                throw new InvalidOperationException("The selected file has no OAuth client ID.");
            status.Text = "Complete authorization in your browser. The callback closes after three minutes.";
            string verifier = Secret();
            string state = Secret();
            string redirect;
            string code;
            using (var wait = new CancellationTokenSource(TimeSpan.FromMinutes(3)))
            {
                var server = new TcpListener(IPAddress.Loopback, 0);
                server.Start();
                try
                {
                    redirect = "http://127.0.0.1:" + ((IPEndPoint)server.LocalEndpoint).Port + "/";
                    string challenge;
                    using (var sha = SHA256.Create()) challenge = Base64Url(sha.ComputeHash(Encoding.ASCII.GetBytes(verifier)));
                    string url = "https://accounts.google.com/o/oauth2/v2/auth?" + Query(new Dictionary<string, string> {
                        { "client_id", connection.Id }, { "redirect_uri", redirect }, { "response_type", "code" },
                        { "access_type", "offline" }, { "prompt", "consent" }, { "state", state },
                        { "code_challenge", challenge }, { "code_challenge_method", "S256" },
                        { "scope", "https://www.googleapis.com/auth/youtube.upload https://www.googleapis.com/auth/youtube.readonly https://www.googleapis.com/auth/yt-analytics.readonly" }
                    });
                    Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
                    code = await Task.Run(() => ReadCallback(server, redirect, state, wait.Token));
                }
                finally { server.Stop(); }
            }
            using (var client = Client())
            {
                var token = await RequestToken(client, connection, new Dictionary<string, string> {
                    { "grant_type", "authorization_code" }, { "code", code }, { "redirect_uri", redirect }, { "code_verifier", verifier }
                });
                connection.Refresh = Field(token, "refresh_token");
                client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", Field(token, "access_token"));
                using (var response = await client.GetAsync("https://www.googleapis.com/youtube/v3/channels?part=snippet&mine=true"))
                {
                    await EnsureSuccess(response);
                    var list = Production.Json.Deserialize<Dictionary<string, object>>(await response.Content.ReadAsStringAsync());
                    var items = list["items"] as System.Collections.IList;
                    if (items == null || items.Count != 1)
                        throw new InvalidOperationException("The selected Google identity did not return one YouTube channel.");
                    var channel = (Dictionary<string, object>)items[0];
                    var snippet = (Dictionary<string, object>)channel["snippet"];
                    connection.Channel = Field(snippet, "title") + " (" + Field(channel, "id") + ")";
                }
            }
            if (String.IsNullOrWhiteSpace(connection.Refresh))
                throw new InvalidOperationException("Google did not issue an offline token.");
            Directory.CreateDirectory(Settings);
            byte[] data = Encoding.UTF8.GetBytes(Production.Json.Serialize(connection));
            File.WriteAllBytes(Credentials, ProtectedData.Protect(data, Entropy, DataProtectionScope.CurrentUser));
            status.Text = "Connected · " + connection.Channel;
        }
    }

    private static string ReadCallback(TcpListener server, string redirect, string state, CancellationToken token)
    {
        while (!token.WaitHandle.WaitOne(100))
        {
            if (!server.Pending()) continue;
            using (var peer = server.AcceptTcpClient())
            using (var stream = peer.GetStream())
            {
                peer.ReceiveTimeout = 2000;
                var line = new StringBuilder();
                try
                {
                    while (line.Length < 8192)
                    {
                        int value = stream.ReadByte();
                        if (value < 0 || value == '\n') break;
                        if (value != '\r') line.Append((char)value);
                    }
                }
                catch (IOException) { continue; }
                string[] request = line.ToString().Split(' ');
                if (request.Length != 3 || request[0] != "GET" || !request[1].StartsWith("/?", StringComparison.Ordinal)) continue;
                var query = HttpUtility.ParseQueryString(new Uri(redirect.TrimEnd('/') + request[1]).Query);
                if (query["state"] != state) continue;
                string code = query["code"];
                string message = String.IsNullOrEmpty(code) ? "Authorization cancelled." : "Authorization received. Return to Film Studio.";
                var response = Encoding.ASCII.GetBytes("HTTP/1.1 200 OK\r\nContent-Type: text/plain\r\nConnection: close\r\nContent-Length: " +
                    message.Length + "\r\n\r\n" + message);
                stream.Write(response, 0, response.Length);
                if (String.IsNullOrEmpty(code)) throw new InvalidOperationException("Google authorization was declined or cancelled.");
                return code;
            }
        }
        throw new TimeoutException("YouTube authorization timed out.");
    }

    private async Task Schedule()
    {
        using (var dialog = new Form { Text = "Schedule publication", Width = 470, Height = 145,
            StartPosition = FormStartPosition.CenterParent })
        {
            var date = new DateTimePicker { Format = DateTimePickerFormat.Custom, CustomFormat = "yyyy-MM-dd HH:mm",
                Value = DateTime.Now.AddDays(1), Dock = DockStyle.Top };
            var submit = new Button { Dock = DockStyle.Bottom, Text = "Review scheduled upload", DialogResult = DialogResult.OK };
            dialog.Controls.Add(date);
            dialog.Controls.Add(new Label { Text = "Publication time on this PC", Dock = DockStyle.Top });
            dialog.Controls.Add(submit);
            if (dialog.ShowDialog(this) != DialogResult.OK) return;
            if (date.Value < DateTime.Now.AddMinutes(10))
                throw new InvalidOperationException("Set the publication time at least ten minutes ahead.");
            await Upload(date.Value.ToUniversalTime());
        }
    }

    private async Task Upload(DateTime? publishAt)
    {
        if (String.IsNullOrWhiteSpace(video) || !File.Exists(video))
            throw new InvalidOperationException("Generate a local MP4 before opening private upload.");
        if (String.IsNullOrWhiteSpace(videoTitle.Text))
            throw new InvalidOperationException("Enter a title for this upload.");
        Connection account = LoadConnection();
        if (String.IsNullOrWhiteSpace(account.Channel))
            throw new InvalidOperationException("Reconnect on this build to verify the channel before approving an upload.");
        using (var input = File.Open(video, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            Process.Start(new ProcessStartInfo(video) { UseShellExecute = true });
            string visibility = publishAt.HasValue ? "publish it publicly at " + publishAt.Value.ToLocalTime().ToString("g")
                : "keep it private";
            if (MessageBox.Show(this, "Review the local preview. Select Yes only when you approve uploading this file to the connected channel and asking YouTube to " +
                visibility + ".\n\nChannel    " + account.Channel + "\n" + videoTitle.Text + "\n" + video, "Approve YouTube upload", MessageBoxButtons.YesNo,
                MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
            var snippet = new {
                title = videoTitle.Text, description = description.Text, categoryId = "22",
                tags = tags.Text.Split(',').Select(tag => tag.Trim()).Where(tag => tag.Length > 0).ToArray()
            };
            var requested = new Dictionary<string, object> { { "privacyStatus", "private" },
                { "selfDeclaredMadeForKids", kids.Checked }, { "containsSyntheticMedia", synthetic.Checked } };
            if (publishAt.HasValue)
            {
                if (publishAt.Value < DateTime.UtcNow.AddMinutes(10))
                    throw new InvalidOperationException("The selected time is now less than ten minutes ahead. Choose a new schedule.");
                requested.Add("publishAt", publishAt.Value.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture));
            }
            var metadata = new { snippet, status = requested };
            string folder = Path.GetDirectoryName(video);
            string thumbnail = Path.Combine(folder, "thumbnail.jpg");
            bool uploadThumbnail = includeThumb.Checked && File.Exists(thumbnail);
            using (var client = Client())
            {
                await Authorize(client, account);
                status.Text = "Uploading the approved file.";
                Uri session;
                using (var request = new HttpRequestMessage(HttpMethod.Post, "https://www.googleapis.com/upload/youtube/v3/videos?uploadType=resumable&part=snippet,status"))
                {
                    request.Headers.Add("X-Upload-Content-Type", "video/mp4");
                    request.Headers.Add("X-Upload-Content-Length", input.Length.ToString(CultureInfo.InvariantCulture));
                    request.Content = new StringContent(Production.Json.Serialize(metadata), Encoding.UTF8, "application/json");
                    using (var response = await client.SendAsync(request))
                    {
                        await EnsureSuccess(response);
                        session = response.Headers.Location;
                    }
                }
                if (session == null || session.Scheme != "https" ||
                    !new[] { "www.googleapis.com", "youtube.googleapis.com" }.Contains(session.Host, StringComparer.OrdinalIgnoreCase))
                    throw new InvalidOperationException("The upload API did not return a Google upload session.");
                string videoId;
                string resultJson;
                using (var content = new StreamContent(input))
                {
                    content.Headers.ContentType = new MediaTypeHeaderValue("video/mp4");
                    content.Headers.ContentLength = input.Length;
                    using (var response = await client.PutAsync(session, content))
                    {
                        await EnsureSuccess(response);
                        resultJson = await response.Content.ReadAsStringAsync();
                        var result = Production.Json.Deserialize<Dictionary<string, object>>(resultJson);
                        videoId = Field(result, "id");
                    }
                }
                File.WriteAllText(Path.Combine(folder, "youtube-upload.json"), resultJson, Encoding.UTF8);
                status.Text = "Upload finished · Video ID " + videoId + (publishAt.HasValue ? " · Check schedule in YouTube Studio." : " · Private requested.");
                if (uploadThumbnail && !String.IsNullOrWhiteSpace(videoId))
                    await UploadThumbnail(client, thumbnail, videoId);
            }
        }
    }

    private async Task UploadThumbnail(HttpClient client, string path, string videoId)
    {
        using (var file = File.OpenRead(path))
        using (var content = new StreamContent(file))
        {
            content.Headers.ContentType = new MediaTypeHeaderValue("image/jpeg");
            string endpoint = "https://www.googleapis.com/upload/youtube/v3/thumbnails/set?uploadType=media&videoId=" + Uri.EscapeDataString(videoId);
            using (var response = await client.PostAsync(endpoint, content))
                status.Text += response.IsSuccessStatusCode ? " Thumbnail saved." : " Thumbnail upload returned HTTP " + (int)response.StatusCode + ".";
        }
    }

    private async Task Analytics()
    {
        using (var file = new SaveFileDialog { Filter = "JSON report|*.json", FileName = "youtube-analytics-30-days.json" })
        {
            if (file.ShowDialog(this) != DialogResult.OK) return;
            using (var client = Client())
            {
                await Authorize(client, LoadConnection());
                string query = Query(new Dictionary<string, string> {
                    { "ids", "channel==MINE" }, { "startDate", DateTime.Today.AddDays(-30).ToString("yyyy-MM-dd") },
                    { "endDate", DateTime.Today.AddDays(-1).ToString("yyyy-MM-dd") }, { "dimensions", "day" },
                    { "metrics", "views,estimatedMinutesWatched,averageViewDuration,averageViewPercentage,subscribersGained,likes,comments" }
                });
                using (var response = await client.GetAsync("https://youtubeanalytics.googleapis.com/v2/reports?" + query))
                {
                    await EnsureSuccess(response);
                    File.WriteAllText(file.FileName, await response.Content.ReadAsStringAsync(), Encoding.UTF8);
                    status.Text = "Analytics saved locally.";
                }
            }
        }
    }

    private static Connection LoadConnection()
    {
        if (!File.Exists(Credentials)) throw new InvalidOperationException("Connect a YouTube channel first.");
        byte[] clear = ProtectedData.Unprotect(File.ReadAllBytes(Credentials), Entropy, DataProtectionScope.CurrentUser);
        try { return Production.Json.Deserialize<Connection>(Encoding.UTF8.GetString(clear)); }
        finally { Array.Clear(clear, 0, clear.Length); }
    }

    private static async Task Authorize(HttpClient client, Connection connection)
    {
        var token = await RequestToken(client, connection, new Dictionary<string, string> {
            { "grant_type", "refresh_token" }, { "refresh_token", connection.Refresh }
        });
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", Field(token, "access_token"));
    }

    private static async Task<Dictionary<string, object>> RequestToken(HttpClient client, Connection connection, Dictionary<string, string> fields)
    {
        fields.Add("client_id", connection.Id);
        if (!String.IsNullOrEmpty(connection.Secret)) fields.Add("client_secret", connection.Secret);
        using (var body = new FormUrlEncodedContent(fields))
        using (var response = await client.PostAsync(TokenEndpoint, body))
        {
            await EnsureSuccess(response);
            return Production.Json.Deserialize<Dictionary<string, object>>(await response.Content.ReadAsStringAsync());
        }
    }

    private static Task EnsureSuccess(HttpResponseMessage response)
    {
        if (!response.IsSuccessStatusCode)
            throw new InvalidOperationException("Google returned HTTP " + (int)response.StatusCode + ". Check the channel connection and API permissions.");
        return Task.FromResult(0);
    }

    private static string Field(Dictionary<string, object> values, string key)
    {
        object field;
        return values.TryGetValue(key, out field) ? Convert.ToString(field) : "";
    }

    private static string Query(Dictionary<string, string> values)
    {
        return String.Join("&", values.Select(pair => Uri.EscapeDataString(pair.Key) + "=" + Uri.EscapeDataString(pair.Value)));
    }

    private static string Secret()
    {
        byte[] value = new byte[32];
        using (var generator = RandomNumberGenerator.Create()) generator.GetBytes(value);
        return Base64Url(value);
    }

    private static string Base64Url(byte[] value) { return Convert.ToBase64String(value).TrimEnd('=').Replace('+', '-').Replace('/', '_'); }
}
