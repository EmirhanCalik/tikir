using System;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.Text;
using Tikir.Core;
using Xunit;

namespace Tikir.Tests;

/// <summary>
/// A window of another program that reports where it is clicked. It has to be another program,
/// because Tıkır never presses its own windows.
/// </summary>
internal sealed class ClickTarget : IDisposable
{
    private const string Script = """
        $ErrorActionPreference = 'Stop'
        Add-Type -ReferencedAssemblies System.Windows.Forms, System.Drawing -TypeDefinition @'
        using System;
        using System.Drawing;
        using System.Runtime.InteropServices;
        using System.Windows.Forms;
        public class Target : Form
        {
            [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
            public Target()
            {
                FormBorderStyle = FormBorderStyle.None;
                StartPosition = FormStartPosition.Manual;
                ShowInTaskbar = false;
                TopMost = true;
                Bounds = new Rectangle(LEFT, TOP, 900, 600);
            }
            protected override bool ShowWithoutActivation { get { return true; } }
            protected override void OnShown(EventArgs e) { base.OnShown(e); Console.WriteLine(Handle); }
            protected override void OnMouseDown(MouseEventArgs e)
            {
                Point at = PointToScreen(e.Location);
                Console.WriteLine(at.X + "," + at.Y);
            }
        }
        '@
        [void][Target]::SetProcessDPIAware()
        [Windows.Forms.Application]::Run((New-Object Target))
        """;

    private readonly ConcurrentQueue<string> _lines = new();
    private readonly Process _process;

    public ClickTarget(int left, int top)
    {
        var script = Script.Replace("LEFT", left.ToString(CultureInfo.InvariantCulture)).Replace("TOP", top.ToString(CultureInfo.InvariantCulture));
        _process = new Process
        {
            StartInfo = new ProcessStartInfo("powershell.exe")
            {
                Arguments = "-NoProfile -STA -EncodedCommand " + Convert.ToBase64String(Encoding.Unicode.GetBytes(script)),
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
            },
        };
        _process.OutputDataReceived += (_, e) =>
        {
            if (e.Data is { } line)
            {
                _lines.Enqueue(line);
            }
        };
        _process.Start();
        _process.BeginOutputReadLine();
        try
        {
            Until.True(() => !_lines.IsEmpty, "target window open", 30000);
            Assert.True(_lines.TryDequeue(out var handle)); // the first line, printed once the window is open
            Window = new IntPtr(long.Parse(handle, CultureInfo.InvariantCulture));
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    /// <summary>Clicks so far, each as "x,y" in screen pixels.</summary>
    public string Clicks => string.Join(" ", _lines);

    public IntPtr Window { get; }

    public static string At(ScreenPoint place) => place.X + "," + place.Y;

    public void Dispose()
    {
        if (!_process.HasExited)
        {
            _process.Kill();
            _process.WaitForExit();
        }

        _process.Dispose();
    }
}
