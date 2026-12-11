using System.Net;
using System.Net.Sockets;
using System.Diagnostics;
using SpenTablet.Server.Input;
using SpenTablet.Server.Protocol;

namespace SpenTablet.Server;

public sealed class MainForm : Form
{
    private readonly ComboBox _monitorCombo = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 420 };
    private readonly NumericUpDown _port = new() { Minimum = 1024, Maximum = 65535, Value = 17777, Width = 100 };
    private readonly Button _actionBtn = new() { Text = "Start server + ADB (USB)", Width = 200 };
    private readonly Label _status = new() { AutoSize = true, Text = "Status: stopped" };
    private readonly Label _device = new() { AutoSize = true, Text = "Device: (unknown)" };
    private readonly Label _lastEvent = new() { AutoSize = true, Text = "Last: -" };
    private readonly Label _counters = new() { AutoSize = true, Text = "Packets: 0" };
    private readonly Label _hint = new() { AutoSize = true, Text = "1) Connect phone USB 2) Enable USB debugging 3) Click 'Start server + ADB (USB)' (starts server then maps ADB automatically) 4) Open Android app and Connect. (Minimize hides to tray)" };

    private TcpListener? _listener;
    private CancellationTokenSource? _cts;
    private readonly PenInjector _injector = new();
    private long _packetCount;
    private long _moveCount;
    private DateTime _lastUi = DateTime.MinValue;
    private readonly NotifyIcon _trayIcon;
    private readonly ContextMenuStrip _trayMenu;
    private bool _allowExit;
    private bool _trayTipShown;

    private Screen SelectedScreen => Screen.AllScreens.ElementAtOrDefault(Math.Max(0, _monitorCombo.SelectedIndex)) ?? Screen.PrimaryScreen ?? Screen.AllScreens[0];

    public MainForm()
    {
        Text = "SpenTablet Server (MVP - USB/ADB)";
        Width = 900;
        Height = 340;
        StartPosition = FormStartPosition.CenterScreen;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        Icon = LoadAppIcon();

        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 8, Padding = new Padding(10) };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 170));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        for (int i = 0; i < 8; i++) layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        layout.Controls.Add(new Label { Text = "Monitor:", AutoSize = true }, 0, 0);
        layout.Controls.Add(_monitorCombo, 1, 0);

        layout.Controls.Add(new Label { Text = "Port (TCP):", AutoSize = true }, 0, 1);
        layout.Controls.Add(_port, 1, 1);

        var buttons = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true };
        buttons.Controls.Add(_actionBtn);
        layout.Controls.Add(new Label { Text = "Actions:", AutoSize = true }, 0, 2);
        layout.Controls.Add(buttons, 1, 2);

        layout.Controls.Add(new Label { Text = "Status:", AutoSize = true }, 0, 3);
        layout.Controls.Add(_status, 1, 3);

        layout.Controls.Add(new Label { Text = "ADB device:", AutoSize = true }, 0, 4);
        layout.Controls.Add(_device, 1, 4);

        layout.Controls.Add(new Label { Text = "Last event:", AutoSize = true }, 0, 5);
        layout.Controls.Add(_lastEvent, 1, 5);

        layout.Controls.Add(new Label { Text = "Counters:", AutoSize = true }, 0, 6);
        layout.Controls.Add(_counters, 1, 6);

        layout.Controls.Add(_hint, 0, 7);
        layout.SetColumnSpan(_hint, 2);

        Controls.Add(layout);

        _trayMenu = new ContextMenuStrip();
        _trayMenu.Items.Add("Mostrar", null, (_, _) => ShowFromTray());
        _trayMenu.Items.Add("Iniciar/Detener (servidor + ADB)", null, async (_, _) => await ToggleServerAsync());
        _trayMenu.Items.Add(new ToolStripSeparator());
        _trayMenu.Items.Add("Salir", null, (_, _) => ExitApp());

        _trayIcon = new NotifyIcon
        {
            Icon = Icon ?? SystemIcons.Application,
            Text = "SpenTablet Server",
            Visible = true,
            ContextMenuStrip = _trayMenu
        };
        _trayIcon.DoubleClick += (_, _) => ShowFromTray();

        Load += (_, _) => RefreshScreens();
        _actionBtn.Click += async (_, _) => await ToggleServerAsync();
        Resize += (_, _) => HandleMinimizeToTray();
        FormClosing += OnFormClosing;
    }

    private void HandleMinimizeToTray()
    {
        if (WindowState == FormWindowState.Minimized)
        {
            Hide();
            ShowInTaskbar = false;
            if (!_trayTipShown)
            {
                _trayTipShown = true;
                _trayIcon.ShowBalloonTip(2000, "SpenTablet", "Servidor ejecutándose en el área de notificaciones.", ToolTipIcon.Info);
            }
        }
    }

    private void ShowFromTray()
    {
        Show();
        ShowInTaskbar = true;
        WindowState = FormWindowState.Normal;
        Activate();
    }

    private void ExitApp()
    {
        _allowExit = true;
        Close();
    }

    private void OnFormClosing(object? sender, FormClosingEventArgs e)
    {
        if (!_allowExit)
        {
            // Keep server alive in tray when user closes window.
            e.Cancel = true;
            WindowState = FormWindowState.Minimized;
            Hide();
            ShowInTaskbar = false;
            if (!_trayTipShown)
            {
                _trayTipShown = true;
                _trayIcon.ShowBalloonTip(2000, "SpenTablet", "SpenTablet sigue activo en el área de notificaciones. Usá Salir para cerrar.", ToolTipIcon.Info);
            }
            return;
        }

        StopServer();
        _trayIcon.Visible = false;
        _trayIcon.Dispose();
        _trayMenu.Dispose();
    }

    private void RefreshScreens()
    {
        _monitorCombo.Items.Clear();
        foreach (var s in Screen.AllScreens)
        {
            var primary = s.Primary ? " (Primary)" : "";
            _monitorCombo.Items.Add($"{s.DeviceName} - {s.Bounds.Width}x{s.Bounds.Height} @ {s.Bounds.X},{s.Bounds.Y}{primary}");
        }
        var primaryIndex = Array.FindIndex(Screen.AllScreens, s => s.Primary);
        _monitorCombo.SelectedIndex = primaryIndex >= 0 ? primaryIndex : 0;
    }

    private async Task ToggleServerAsync()
    {
        if (_listener != null)
        {
            StopServer();
            return;
        }

        // Run the two steps in order: first start the TCP server, then map ADB (USB).
        StartServer();
        if (_listener == null) return; // server failed to start, skip ADB setup

        await SetupAdbAsync();
    }

    private void StartServer()
    {
        try
        {
            _cts = new CancellationTokenSource();
            _listener = new TcpListener(IPAddress.Loopback, (int)_port.Value);
            _listener.Start();
            _actionBtn.Text = "Stop server";
            _status.Text = $"Status: listening on 127.0.0.1:{_port.Value}, configuring ADB...";
            _trayIcon.Text = $"SpenTablet Server (:{_port.Value})";
            _ = AcceptLoopAsync(_cts.Token);
            _ = RefreshAdbDeviceAsync();
        }
        catch (Exception ex)
        {
            _listener = null;
            _status.Text = $"Status: error - {ex.Message}";
        }
    }

    private void StopServer()
    {
        try { _cts?.Cancel(); } catch { }
        try { _listener?.Stop(); } catch { }
        _listener = null;
        _cts = null;
        _actionBtn.Text = "Start server + ADB (USB)";
        _status.Text = "Status: stopped";
        _trayIcon.Text = "SpenTablet Server";
        _injector.ReleaseAll(SelectedScreen);
    }

    private async Task AcceptLoopAsync(CancellationToken ct)
    {
        try
        {
            while (!ct.IsCancellationRequested && _listener != null)
            {
                var client = await _listener.AcceptTcpClientAsync(ct);
                _status.Text = "Status: client connected";
                _ = Task.Run(() => HandleClientAsync(client, ct), ct);
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            BeginInvoke(() => _status.Text = $"Status: listen error - {ex.Message}");
        }
    }

    private async Task HandleClientAsync(TcpClient client, CancellationToken ct)
    {
        try
        {
            using (client)
            using (var stream = client.GetStream())
            {
                if (!_injector.Initialize())
                {
                    BeginInvoke(() => _status.Text = $"Status: injector init failed - {_injector.LastError}");
                    return;
                }

                // Read hello first
                var helloBuf = new byte[PacketParser.HelloSize];
                int read = await ReadExactAsync(stream, helloBuf, 0, helloBuf.Length, ct);
                if (read == helloBuf.Length && PacketParser.TryReadHello(helloBuf, out var hello))
                {
                    BeginInvoke(() => _status.Text = $"Status: connected (client v{hello.Version}, caps=0x{hello.Capabilities:X})");
                }
                else
                {
                    // Maybe no hello, treat bytes as part of event stream by falling through with a buffer.
                    // For MVP we require hello; but keep tolerant.
                    BeginInvoke(() => _status.Text = "Status: connected (no/invalid hello, continuing)");
                }

                var buf = new byte[PacketParser.EventSize];
                ushort lastSeq = 0;
                bool hasSeq = false;
                while (!ct.IsCancellationRequested && client.Connected)
                {
                    int n = await ReadExactAsync(stream, buf, 0, buf.Length, ct);
                    if (n == 0) break;
                    if (n != buf.Length) break;
                    if (!PacketParser.TryReadEvent(buf, out var ev)) continue;

                    if (hasSeq)
                    {
                        ushort delta = unchecked((ushort)(ev.Sequence - lastSeq));
                        if (delta == 0 || delta > 60000) continue; // duplicate or old
                    }
                    hasSeq = true;
                    lastSeq = ev.Sequence;

                    _injector.Inject(ev, SelectedScreen);
                    Interlocked.Increment(ref _packetCount);
                    if (ev.Type == PenEventType.Move) Interlocked.Increment(ref _moveCount);

                    var now = DateTime.UtcNow;
                    if ((now - _lastUi).TotalMilliseconds > 50)
                    {
                        _lastUi = now;
                        var snapshot = ev;
                        long pc = Interlocked.Read(ref _packetCount);
                        long mc = Interlocked.Read(ref _moveCount);
                        BeginInvoke(() =>
                        {
                            _lastEvent.Text = $"Last: {snapshot.Type} seq={snapshot.Sequence} x={snapshot.X:F3} y={snapshot.Y:F3} p={snapshot.Pressure:F3} hover={snapshot.InRange && !snapshot.InContact} contact={snapshot.InContact} barrel={snapshot.BarrelButton} eraser={snapshot.Eraser} tilt=({snapshot.TiltX:F1},{snapshot.TiltY:F1})";
                            _counters.Text = $"Packets: {pc} (moves: {mc}) | injector: {(_injector.IsInitialized ? "ok" : "not init")} {_injector.LastError}";
                        });
                    }
                }
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            BeginInvoke(() => _status.Text = $"Status: client error - {ex.Message}");
        }
        finally
        {
            _injector.ReleaseAll(SelectedScreen);
            BeginInvoke(() =>
            {
                if (_listener != null && !(_cts?.IsCancellationRequested ?? true))
                    _status.Text = $"Status: listening on 127.0.0.1:{_port.Value} (client disconnected)";
            });
        }
    }

    private static async Task<int> ReadExactAsync(NetworkStream stream, byte[] buffer, int offset, int count, CancellationToken ct)
    {
        int total = 0;
        while (total < count)
        {
            int n = await stream.ReadAsync(buffer.AsMemory(offset + total, count - total), ct);
            if (n == 0) return total == 0 ? 0 : total;
            total += n;
        }
        return total;
    }

    private async Task SetupAdbAsync()
    {
        try
        {
            _actionBtn.Enabled = false;
            var port = (int)_port.Value;

            // For this architecture the Android app connects to localhost:PORT on the phone.
            // "adb reverse" forwards that phone port to the PC server port (correct).
            // "adb forward" would bind the PC port and conflicts when the server is already listening.
            var removeReverse = await RunProcessAsync("adb", $"reverse --remove tcp:{port}");
            var result = await RunProcessAsync("adb", $"reverse tcp:{port} tcp:{port}");
            await RefreshAdbDeviceAsync();

            var msg = string.IsNullOrWhiteSpace(result.output) ? result.error : result.output;
            if (result.exitCode == 0)
            {
                _status.Text = $"Status: server + ADB ready. adb reverse tcp:{port} -> tcp:{port} OK (phone localhost:{port} -> PC localhost:{port}). {msg.Trim()}";
            }
            else
            {
                _status.Text = $"Status: server listening, but adb reverse failed (code {result.exitCode}). {msg.Trim()} | Tip: close other adb tunnels, ensure USB debugging is authorized, then retry.";
            }

            // Best-effort cleanup of old/conflicting forward rule.
            _ = removeReverse;
        }
        catch (Exception ex)
        {
            _status.Text = $"Status: adb error - {ex.Message}";
        }
        finally
        {
            _actionBtn.Enabled = true;
        }
    }

    private async Task RefreshAdbDeviceAsync()
    {
        try
        {
            var r = await RunProcessAsync("adb", "devices -l");
            var lines = (r.output ?? "").Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            var deviceLine = lines.Skip(1).FirstOrDefault(l => l.Contains("device") || l.Contains("unauthorized"));
            BeginInvoke(() => _device.Text = "Device: " + (deviceLine ?? "none (check USB debugging / cable)"));
        }
        catch (Exception ex)
        {
            BeginInvoke(() => _device.Text = "Device: adb not available - " + ex.Message);
        }
    }

    private static async Task<(int exitCode, string output, string error)> RunProcessAsync(string file, string args)
    {
        var psi = new ProcessStartInfo(file, args)
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true
        };
        using var p = Process.Start(psi) ?? throw new InvalidOperationException($"Failed to start {file}");
        var stdout = await p.StandardOutput.ReadToEndAsync();
        var stderr = await p.StandardError.ReadToEndAsync();
        await p.WaitForExitAsync();
        return (p.ExitCode, stdout, stderr);
    }

    private static Icon? LoadAppIcon()
    {
        try
        {
            var exePath = Application.ExecutablePath;
            if (!string.IsNullOrWhiteSpace(exePath))
            {
                var icon = Icon.ExtractAssociatedIcon(exePath);
                if (icon != null) return icon;
            }
        }
        catch { }

        try
        {
            var processPath = Environment.ProcessPath;
            if (!string.IsNullOrWhiteSpace(processPath))
                return Icon.ExtractAssociatedIcon(processPath);
        }
        catch { }

        return null;
    }
}
