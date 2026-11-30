#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
using System;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

// Keep Windows speech outside the Unity player so a missing voice or a failed
// speech engine cannot interrupt the simulation.
internal sealed class DriverRadioSpeech : IDisposable
{
    private const string SpeechScript = @"
$ErrorActionPreference = 'Stop'
$voice = New-Object -ComObject SAPI.SpVoice
if ($voice.GetVoices().Count -eq 0) { exit }
$inputStream = [Console]::OpenStandardInput()
$reader = [IO.StreamReader]::new($inputStream, [Text.Encoding]::UTF8)
$reading = $reader.ReadLineAsync()
$speaking = ''
while ($true) {
    if ($reading.IsCompleted) {
        $line = $reading.Result
        if ($null -eq $line) { break }
        $reading = $reader.ReadLineAsync()
        $separator = $line.IndexOf(':')
        $id = $line.Substring(0, $separator)
        $payload = $line.Substring($separator + 1)
        if ($payload -eq '!') {
            [void]$voice.Speak('', 19)
        } else {
            $voice.Volume = [int]$payload.Substring(0, 3)
            $text = [Text.Encoding]::UTF8.GetString([Convert]::FromBase64String($payload.Substring(3)))
            [void]$voice.Speak($text, 17)
        }
        $speaking = $id
    }
    if ($speaking -ne '' -and $voice.WaitUntilDone(0)) {
        [Console]::WriteLine($speaking)
        $speaking = ''
    }
    Start-Sleep -Milliseconds 15
}
[void]$voice.Speak('', 19)
";

    private readonly BlockingCollection<string> commands = new(8);
    private int commandSequence;
    private int speakingCommand;
    private volatile bool workerUnavailable;

    internal bool IsSpeaking => !workerUnavailable && Volatile.Read(ref speakingCommand) != 0;

    internal DriverRadioSpeech()
    {
        _ = Task.Run(RunSpeech);
    }

    internal void Speak(string text, int volume)
    {
        if (workerUnavailable || IsSpeaking)
            return;

        string payload = Convert.ToBase64String(Encoding.UTF8.GetBytes(text));
        string level = volume.ToString("D3", System.Globalization.CultureInfo.InvariantCulture);
        SendCommand(level + payload);
    }

    internal void Stop()
    {
        if (!IsSpeaking)
            return;

        ClearPending();
        SendCommand("!");
    }

    private void SendCommand(string payload)
    {
        int id = Interlocked.Increment(ref commandSequence);
        Volatile.Write(ref speakingCommand, id);
        if (!commands.TryAdd($"{id}:{payload}"))
            Interlocked.CompareExchange(ref speakingCommand, 0, id);
    }

    private void ClearPending()
    {
        while (commands.TryTake(out _)) { }
    }

    public void Dispose()
    {
        Stop();
        commands.CompleteAdding();
    }

    private void RunSpeech()
    {
        Process process = null;
        try
        {
            string systemDirectory = Environment.GetFolderPath(Environment.SpecialFolder.System);
            string executable = Path.Combine(systemDirectory, "WindowsPowerShell", "v1.0", "powershell.exe");
            string script = Convert.ToBase64String(Encoding.Unicode.GetBytes(SpeechScript));
            var start = new ProcessStartInfo(executable, "-NoLogo -NoProfile -NonInteractive -EncodedCommand " + script)
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardInput = true,
                RedirectStandardOutput = true
            };
            process = Process.Start(start);
            if (process == null)
                return;

            process.EnableRaisingEvents = true;
            process.Exited += (_, _) => workerUnavailable = true;
            process.OutputDataReceived += (_, args) =>
            {
                if (int.TryParse(args.Data, out int id))
                    Interlocked.CompareExchange(ref speakingCommand, 0, id);
            };
            process.BeginOutputReadLine();
            if (process.HasExited)
                workerUnavailable = true;

            using var input = process.StandardInput;
            foreach (string command in commands.GetConsumingEnumerable())
                input.WriteLine(command);
        }
        catch (Exception)
        {
            // Speech is optional. The caller has already displayed the message.
        }
        finally
        {
            workerUnavailable = true;
            if (process != null)
            {
                try
                {
                    if (!process.WaitForExit(500))
                        process.Kill();
                }
                catch (Exception)
                {
                    // The worker may have already exited or become inaccessible.
                }
                process.Dispose();
            }
        }
    }
}
#endif
