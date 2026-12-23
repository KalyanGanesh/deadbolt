using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using DeadBolt.Contracts;
using DeadBolt.Core;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace DeadBolt.Panel;

/// <summary>
/// Lightweight WebView2 shell + System Tray host.
/// Closing this window hides it to the tray; DeadBolt.Service keeps running headlessly.
/// </summary>
public sealed class TrayAppContext : ApplicationContext
{
    private readonly NotifyIcon _trayIcon;
    private readonly Form _window;
    private readonly WebView2 _webView;
    private readonly Icon _iconOnline;
    private readonly Icon _iconOffline;
    private readonly Icon _iconLocked;
    private readonly CancellationTokenSource _cts = new();

    public TrayAppContext()
    {
        var assetsDir = Path.Combine(AppContext.BaseDirectory, "assets");
        _iconOnline = LoadIcon(Path.Combine(assetsDir, "tray-online.ico"));
        _iconOffline = LoadIcon(Path.Combine(assetsDir, "tray-offline.ico"));
        _iconLocked = LoadIcon(Path.Combine(assetsDir, "tray-locked.ico"));

        _window = new Form
        {
            Text = "DeadBolt Control Panel",
            Width = 1280,
            Height = 820,
            MinimumSize = new Size(920, 620),
            StartPosition = FormStartPosition.CenterScreen,
            BackColor = Color.FromArgb(11, 18, 32),
            Icon = LoadIcon(Path.Combine(assetsDir, "deadbolt.ico")),
        };

        _webView = new WebView2 { Dock = DockStyle.Fill };
        _window.Controls.Add(_webView);

        _window.FormClosing += (_, e) =>
        {
            if (e.CloseReason == CloseReason.UserClosing)
            {
                e.Cancel = true;
                _window.Hide();
            }
        };

        var menu = new ContextMenuStrip();
        menu.Items.Add("Open Control Panel", null, (_, _) => ShowWindow());
        menu.Items.Add("Status: Standby", null, null)!.Enabled = false;
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Close Panel (Engine Stays Active)", null, (_, _) => ExitThread());

        _trayIcon = new NotifyIcon
        {
            Icon = _iconOffline,
            Text = "DeadBolt — Connecting...",
            ContextMenuStrip = menu,
            Visible = true,
        };
        _trayIcon.DoubleClick += (_, _) => ShowWindow();

        _ = InitializeWebViewAsync();
        _ = RunDesktopActionListenerAsync(_cts.Token);
        ShowWindow();
    }

    private async Task InitializeWebViewAsync()
    {
        var userData = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "DeadBolt",
            "WebView2");
        Directory.CreateDirectory(userData);

        var env = await CoreWebView2Environment.CreateAsync(userDataFolder: userData);
        await _webView.EnsureCoreWebView2Async(env);

        var activePatchDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
            DeadBoltConstants.ProgramDataSubdir,
            "ui-active");
        var bundledDir = Path.Combine(AppContext.BaseDirectory, "wwwroot");
        var uiRoot = Directory.Exists(activePatchDir) && File.Exists(Path.Combine(activePatchDir, "index.html"))
            ? activePatchDir
            : bundledDir;

        if (Directory.Exists(uiRoot))
        {
            _webView.CoreWebView2.SetVirtualHostNameToFolderMapping(
                "deadbolt.local",
                uiRoot,
                CoreWebView2HostResourceAccessKind.DenyCors);
            _webView.Source = new Uri("https://deadbolt.local/index.html");
        }
        else
        {
            _webView.Source = new Uri("http://localhost:5173");
        }

        _webView.CoreWebView2.WebMessageReceived += async (_, args) =>
        {
            var raw = args.WebMessageAsJson;
            await ForwardToPipeAsync(raw);
        };

        UpdateTrayState("online");
    }

    private async Task ForwardToPipeAsync(string json)
    {
        string? reqId = null;
        try
        {
            using (var doc = JsonDocument.Parse(json))
            {
                if (doc.RootElement.TryGetProperty("id", out var idProp) && idProp.ValueKind == JsonValueKind.String)
                {
                    reqId = idProp.GetString();
                }
            }

            using var pipe = new NamedPipeClientStream(".", DeadBoltConstants.IpcPipeName, PipeDirection.InOut, PipeOptions.Asynchronous);
            await pipe.ConnectAsync(3000, _cts.Token);
            await IpcFraming.WriteFrameAsync(pipe, json, _cts.Token);

            // Read frames until the matching response arrives (forwarding any interleaved events).
            while (!_cts.IsCancellationRequested)
            {
                var reply = await IpcFraming.ReadFrameAsync(pipe, _cts.Token);
                if (reply is null) break;
                _webView.CoreWebView2?.PostWebMessageAsJson(reply);

                try
                {
                    using var replyDoc = JsonDocument.Parse(reply);
                    if (replyDoc.RootElement.TryGetProperty("kind", out var k) &&
                        k.GetString() == "response")
                    {
                        break;
                    }
                }
                catch
                {
                    break;
                }
            }
            UpdateTrayState("online");
        }
        catch (Exception ex)
        {
            UpdateTrayState("offline");
            if (!string.IsNullOrEmpty(reqId) && _webView.CoreWebView2 is not null)
            {
                var err = IpcResponse.Failure(reqId, "pipe_error", ex.Message);
                var errJson = JsonSerializer.Serialize(err, DeadBoltJsonContext.Default.IpcResponse);
                _webView.CoreWebView2.PostWebMessageAsJson(errJson);
            }
        }
    }

    public void UpdateTrayState(string state)
    {
        (_trayIcon.Icon, _trayIcon.Text) = state switch
        {
            "online" => (_iconOnline, "DeadBolt — Protected"),
            "locked" => (_iconLocked, "DeadBolt — Locked"),
            _ => (_iconOffline, "DeadBolt — Engine Offline"),
        };
    }

    private void ShowWindow()
    {
        _window.Show();
        if (_window.WindowState == FormWindowState.Minimized)
        {
            _window.WindowState = FormWindowState.Normal;
        }
        _window.Activate();
    }

    private async Task RunDesktopActionListenerAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            try
            {
                using var pipe = new NamedPipeClientStream(".", DeadBoltConstants.IpcPipeName, PipeDirection.InOut, PipeOptions.Asynchronous);
                await pipe.ConnectAsync(3000, ct).ConfigureAwait(false);
                var subJson = """{"kind":"request","id":"host-sub","method":"subscribe_desktop_actions","params":{}}""";
                await IpcFraming.WriteFrameAsync(pipe, subJson, ct).ConfigureAwait(false);

                while (pipe.IsConnected && !ct.IsCancellationRequested)
                {
                    var raw = await IpcFraming.ReadFrameAsync(pipe, ct).ConfigureAwait(false);
                    if (raw is null) break;

                    using var doc = JsonDocument.Parse(raw);
                    var root = doc.RootElement;
                    if (!root.TryGetProperty("kind", out var k) || k.GetString() != "event") continue;
                    if (!root.TryGetProperty("event", out var ev)) continue;
                    var eventName = ev.GetString();

                    if (eventName == "desktop_lock_now")
                    {
                        LockWorkStation();
                    }
                    else if (eventName == "desktop_capture_screen" &&
                             root.TryGetProperty("data", out var data) &&
                             data.TryGetProperty("requestId", out var reqIdProp))
                    {
                        var reqId = reqIdProp.GetString() ?? string.Empty;
                        var result = CaptureDesktopJpegBase64();
                        var resParams = new DesktopActionResultParams(reqId, result.Ok, result.Message, result.Data);
                        var resReq = new IpcRequest(
                            "request",
                            Guid.NewGuid().ToString("D"),
                            "desktop_action_result",
                            JsonSerializer.SerializeToElement(resParams, DeadBoltJsonContext.Default.DesktopActionResultParams));
                        await IpcFraming.WriteFrameAsync(
                            pipe,
                            JsonSerializer.Serialize(resReq, DeadBoltJsonContext.Default.IpcRequest),
                            ct).ConfigureAwait(false);
                    }
                }
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                break;
            }
            catch
            {
                try { await Task.Delay(2500, ct).ConfigureAwait(false); } catch { break; }
            }
        }
    }

    private static (bool Ok, string Message, JsonElement? Data) CaptureDesktopJpegBase64()
    {
        try
        {
            var bounds = Screen.PrimaryScreen?.Bounds ?? new Rectangle(0, 0, 1280, 720);
            using var raw = new Bitmap(bounds.Width, bounds.Height, PixelFormat.Format24bppRgb);
            using (var g = Graphics.FromImage(raw))
            {
                g.CopyFromScreen(bounds.Location, Point.Empty, bounds.Size);
            }

            var targetW = Math.Min(raw.Width, 1024);
            var targetH = (int)Math.Round(raw.Height * (targetW / (double)raw.Width));
            using var scaled = new Bitmap(targetW, targetH);
            using (var g2 = Graphics.FromImage(scaled))
            {
                g2.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g2.DrawImage(raw, 0, 0, targetW, targetH);
            }

            var codec = ImageCodecInfo.GetImageEncoders().FirstOrDefault(c => c.FormatID == ImageFormat.Jpeg.Guid);
            using var ms = new MemoryStream();
            if (codec is not null)
            {
                using var ep = new EncoderParameters(1);
                ep.Param[0] = new EncoderParameter(System.Drawing.Imaging.Encoder.Quality, 60L);
                scaled.Save(ms, codec, ep);
            }
            else
            {
                scaled.Save(ms, ImageFormat.Jpeg);
            }

            var bytes = ms.ToArray();
            var sha = Convert.ToHexStringLower(SHA256.HashData(bytes));
            var b64 = Convert.ToBase64String(bytes);
            var json = $$"""{"width":{{targetW}},"height":{{targetH}},"format":"jpeg","byteLength":{{bytes.Length}},"sha256":"{{sha}}","captured":true,"dataBase64":"{{b64}}"}""";
            return (true, $"Captured desktop screenshot ({targetW}x{targetH}, {bytes.Length / 1024} KB).", JsonDocument.Parse(json).RootElement.Clone());
        }
        catch (Exception ex)
        {
            return (false, $"Desktop capture failed: {ex.Message}", null);
        }
    }

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool LockWorkStation();

    private static Icon LoadIcon(string path) =>
        File.Exists(path) ? new Icon(path) : SystemIcons.Shield;

    protected override void ExitThreadCore()
    {
        _cts.Cancel();
        _trayIcon.Visible = false;
        _trayIcon.Dispose();
        _window.Dispose();
        base.ExitThreadCore();
    }
}
