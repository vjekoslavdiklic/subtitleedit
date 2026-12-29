// Compiled with the .NET Framework compiler supplied with Windows 10 and 11.
// Only the local Ollama daemon downloads model data. Never forward a request to a proxy.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;

internal static class OllamaModel
{
    internal const string Model = "qwen3.5:latest";
    private const string Endpoint = "http://127.0.0.1:11434/api/";
    private static readonly JavaScriptSerializer Json = new JavaScriptSerializer();
    private static volatile HttpWebRequest active;
    private static volatile bool cancelled;

    private static HttpWebResponse Send(string method, string body)
    {
        if (cancelled) throw new OperationCanceledException();
        var request = (HttpWebRequest)WebRequest.Create(Endpoint + method);
        active = request;
        request.Proxy = null;
        request.AllowAutoRedirect = false;
        request.Timeout = body == null ? 3000 : 120000;
        request.ReadWriteTimeout = request.Timeout;
        if (body != null)
        {
            request.Method = "POST";
            request.ContentType = "application/json";
            var bytes = Encoding.UTF8.GetBytes(body);
            request.ContentLength = bytes.Length;
            using (var stream = request.GetRequestStream()) stream.Write(bytes, 0, bytes.Length);
        }
        var response = (HttpWebResponse)request.GetResponse();
        if (response.StatusCode != HttpStatusCode.OK)
        {
            response.Dispose();
            throw new InvalidDataException("Unexpected response from the local Ollama server.");
        }
        return response;
    }

    private static string Field(IDictionary<string, object> row, string name)
    {
        object value;
        return row.TryGetValue(name, out value) ? Convert.ToString(value) : "";
    }

    // 0 = ready, 2 = server unavailable, 3 = model missing.
    internal static int Probe()
    {
        try
        {
            using (var response = Send("tags", null))
            using (var reader = new StreamReader(response.GetResponseStream()))
            {
                var tags = Json.Deserialize<Dictionary<string, object>>(reader.ReadToEnd());
                foreach (Dictionary<string, object> model in (IEnumerable)tags["models"])
                {
                    if (String.Equals(Model, Field(model, "name"), StringComparison.OrdinalIgnoreCase) ||
                        String.Equals(Model, Field(model, "model"), StringComparison.OrdinalIgnoreCase))
                        return 0;
                }
                return 3;
            }
        }
        catch (WebException e)
        {
            if (e.Response != null)
            {
                e.Response.Dispose();
                throw new IOException("The service on port 11434 did not accept the Ollama model list request.");
            }
            return 2;
        }
    }

    private static void StartOllama(string exe)
    {
        if (String.IsNullOrEmpty(exe) || !File.Exists(exe))
            throw new IOException("Start Ollama on localhost port 11434 and retry.");
        var folder = Path.GetDirectoryName(exe);
        var app = Path.Combine(folder, "ollama app.exe");
        var desktop = File.Exists(app);
        var start = new ProcessStartInfo(desktop ? app : exe, desktop ? "" : "serve")
        {
            WorkingDirectory = folder,
            UseShellExecute = false,
            CreateNoWindow = true,
            WindowStyle = ProcessWindowStyle.Hidden
        };
        start.EnvironmentVariables["OLLAMA_HOST"] = "127.0.0.1:11434";
        using (Process.Start(start)) { }
    }

    internal static void Ensure(string exe, Action<string, int> report)
    {
        var state = Probe();
        if (state == 2)
        {
            report("Starting Ollama…", -1);
            StartOllama(exe);
            var timer = Stopwatch.StartNew();
            while (state == 2 && timer.Elapsed.TotalSeconds < 75)
            {
                Thread.Sleep(1000);
                state = Probe();
            }
            if (state == 2) throw new IOException("Ollama did not start. Open Ollama and retry.");
        }
        if (state == 0) return;

        report("Requesting " + Model + " from Ollama…", -1);
        using (var response = Send("pull", Json.Serialize(new { model = Model, stream = true })))
        using (var reader = new StreamReader(response.GetResponseStream()))
        {
            string line;
            bool success = false;
            while ((line = reader.ReadLine()) != null)
            {
                if (cancelled) throw new OperationCanceledException();
                if (String.IsNullOrWhiteSpace(line)) continue;
                var row = Json.Deserialize<Dictionary<string, object>>(line);
                var error = Field(row, "error");
                if (error.Length != 0) throw new IOException(error);
                var status = Field(row, "status");
                if (status == "success")
                {
                    success = true;
                    break;
                }
                long total, done;
                if (Int64.TryParse(Field(row, "total"), out total) && total > 0 &&
                    Int64.TryParse(Field(row, "completed"), out done))
                {
                    report(String.Format("Current layer   {0:N1} / {1:N1} MB", done / 1e6, total / 1e6),
                        (int)Math.Min(100, Math.Max(0, done * 100.0 / total)));
                }
                else report(status, -1);
            }
            if (!success) throw new IOException("Ollama stopped before the download finished.");
        }
        if (Probe() != 0) throw new IOException("Ollama could not verify " + Model + " after the pull.");
    }

    // Large GitHub assets may take more than a minute to return the first byte.
    // Continue an interrupted transfer only when the server accepts the byte range.
    private static void Download(string url, string path, string digest, Action<string, int> report)
    {
        ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12;
        if (new Uri(url).Scheme != Uri.UriSchemeHttps) throw new InvalidDataException("HTTPS is required.");
        var buffer = new byte[128 * 1024];
        for (int attempt = 1; attempt <= 4; attempt++)
        {
            if (cancelled) throw new OperationCanceledException();
            try
            {
                report(attempt == 1 ? "Connecting…" : "Reconnecting, attempt " + attempt + " of 4…", -1);
                var request = (HttpWebRequest)WebRequest.Create(url);
                active = request;
                request.UserAgent = "SubtitleEdit-MKV-Queue-Setup/1.1";
                request.Timeout = 300000;
                request.ReadWriteTimeout = 120000;
                long offset = File.Exists(path) ? new FileInfo(path).Length : 0;
                if (offset > 0) request.AddRange(offset);
                using (var response = (HttpWebResponse)request.GetResponse())
                {
                    if (response.ResponseUri.Scheme != Uri.UriSchemeHttps)
                        throw new InvalidDataException("Unexpected non-HTTPS redirect.");
                    if (response.StatusCode == HttpStatusCode.OK) offset = 0;
                    else if (response.StatusCode != HttpStatusCode.PartialContent ||
                        !(response.Headers["Content-Range"] ?? "").StartsWith("bytes " + offset + "-", StringComparison.Ordinal))
                        throw new InvalidDataException("The server returned an invalid byte range.");
                    long total = response.ContentLength < 0 ? -1 : offset + response.ContentLength;
                    var clock = Stopwatch.StartNew();
                    using (var input = response.GetResponseStream())
                    using (var output = new FileStream(path, offset > 0 ? FileMode.Append : FileMode.Create, FileAccess.Write, FileShare.None))
                    {
                        int count;
                        while ((count = input.Read(buffer, 0, buffer.Length)) > 0)
                        {
                            if (cancelled) throw new OperationCanceledException();
                            output.Write(buffer, 0, count);
                            offset += count;
                            if (clock.ElapsedMilliseconds < 150) continue;
                            clock.Restart();
                            if (total > 0)
                                report(String.Format("{0:N1} / {1:N1} MB", offset / 1e6, total / 1e6),
                                    (int)Math.Min(100, 100.0 * offset / total));
                            else report(String.Format("{0:N1} MB received", offset / 1e6), -1);
                        }
                    }
                    if (total >= 0 && total != offset) throw new IOException("Incomplete transfer.");
                }
                break;
            }
            catch (Exception ex)
            {
                var web = ex as WebException;
                if (web != null && web.Response != null)
                {
                    var response = (HttpWebResponse)web.Response;
                    if (response.StatusCode == HttpStatusCode.RequestedRangeNotSatisfiable && File.Exists(path))
                        File.Delete(path);
                    response.Dispose();
                }
                if (cancelled || attempt == 4 || !(ex is IOException || ex is WebException)) throw;
                Thread.Sleep(1500 * attempt);
            }
        }
        report("Checking SHA-256…", -1);
        using (var sha = SHA256.Create())
        using (var input = File.OpenRead(path))
        {
            var actual = BitConverter.ToString(sha.ComputeHash(input)).Replace("-", "");
            if (!String.Equals(actual, digest, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("The downloaded file failed SHA-256 verification. Setup will not use it.");
        }
    }

    private static void Interactive(string caption, Action<Action<string, int>> work)
    {
        Application.EnableVisualStyles();
        Exception failure = null;
        using (var form = new Form
        {
            Text = "Subtitle Edit MKV Queue Setup", StartPosition = FormStartPosition.CenterScreen,
            FormBorderStyle = FormBorderStyle.FixedDialog, MaximizeBox = false, MinimizeBox = false,
            AutoScaleMode = AutoScaleMode.Dpi, ClientSize = new Size(490, 174), Font = SystemFonts.MessageBoxFont
        })
        {
            var title = new Label { Left = 20, Top = 18, Width = 450, Text = caption, AutoEllipsis = true };
            var label = new Label { Left = 20, Top = 50, Width = 450, AutoEllipsis = true, Text = "Preparing…" };
            var bar = new ProgressBar { Left = 20, Top = 80, Width = 450, Height = 18, Style = ProgressBarStyle.Marquee };
            var cancel = new Button { Left = 370, Top = 119, Width = 100, Height = 30, Text = "Cancel" };
            form.Controls.AddRange(new Control[] { title, label, bar, cancel });
            var finished = false;
            cancel.Click += delegate { form.Close(); };
            form.FormClosing += delegate(object sender, FormClosingEventArgs e)
            {
                if (finished) return;
                e.Cancel = true;
                cancelled = true;
                cancel.Enabled = false;
                label.Text = "Stopping…";
                var request = active;
                if (request != null) request.Abort();
            };
            form.Shown += async delegate
            {
                try
                {
                    await Task.Run(delegate
                    {
                        work((message, percent) => form.BeginInvoke(new Action(delegate
                        {
                            if (cancelled) return;
                            label.Text = message;
                            bar.Style = percent < 0 ? ProgressBarStyle.Marquee : ProgressBarStyle.Continuous;
                            if (percent >= 0) bar.Value = percent;
                        })));
                    });
                }
                catch (Exception ex) { failure = ex; }
                finished = true;
                form.Close();
            };
            Application.Run(form);
        }
        if (cancelled) throw new OperationCanceledException("Setup was cancelled.");
        if (failure != null) throw failure;
    }

    [STAThread]
    private static int Main(string[] args)
    {
        try
        {
            if (args.Length == 1 && args[0] == "probe") return Probe();
            if ((args.Length != 3 && args.Length != 5) || (args[0] != "silent" && args[0] != "install")) return 5;
            Action<Action<string, int>> work;
            string caption;
            if (args.Length == 5)
            {
                caption = "Downloading  ·  " + Path.GetFileName(args[2]);
                work = report => Download(args[1], args[2], args[3], report);
            }
            else
            {
                caption = "Local translation  ·  " + Model;
                work = report => Ensure(args[1], report);
            }
            if (args[0] == "silent") work(delegate { });
            else Interactive(caption, work);
            return 0;
        }
        catch (Exception e)
        {
            if (args.Length == 3 || args.Length == 5)
                File.WriteAllText(args[args.Length - 1], e.Message, new UTF8Encoding(false));
            return 4;
        }
    }
}
