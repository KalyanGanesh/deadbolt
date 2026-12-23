using System.Drawing;
using System.IO.Pipes;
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
