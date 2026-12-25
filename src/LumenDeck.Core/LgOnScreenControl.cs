using System.Diagnostics;
using System.Text.RegularExpressions;

namespace LumenDeck;

/// <summary>Documented vendor CLI only; no guessed opcodes, firmware or factory resets.</summary>
internal sealed class LgOnScreenControl
{
    private readonly Func<string[], string> _run;
    public LgOnScreenControl(Func<string[], string> run = null) => _run = run ?? RunInstalled;
    internal static bool ValidMode(string value) => value != null &&
        Regex.IsMatch(value, @"\A[A-Za-z0-9][A-Za-z0-9 ._-]{0,63}\z");

    internal static string ResolveId(string listing, string name)
    {
        var matches = Regex.Matches(listing ?? "", @"^[ \t]*(\d+)[ \t]+([^\r\n]+)\r?$", RegexOptions.Multiline)
            .Cast<Match>().Where(m => m.Groups[2].Value.Trim() == name).ToArray();
        if (matches.Length != 1)
            throw new InvalidOperationException("LG display identity is missing or ambiguous. Reconnect or use OnScreen Control.");
        return matches[0].Groups[1].Value;
    }
    private string Id(string name) => ResolveId(_run(["-c", "list"]), name);
    internal static string ParseValue(string text, string label)
    {
        string prefix = label + " value is : ";
        if (!(text ?? "").Trim().StartsWith(prefix, StringComparison.Ordinal))
            throw new InvalidOperationException("OnScreen Control did not return a readable " + label + ".");
        var value = text.Trim()[prefix.Length..].Trim();
        if (!ValidMode(value)) throw new InvalidOperationException("OnScreen Control returned an unexpected value.");
        return value;
    }
    public (string Mode, string[] Modes) Read(string name)
    {
        string id = Id(name);
        string mode = ParseValue(_run(["-c", "picturemode", "-t", id, "-o", "get"]), "PictureMode");
        var modes = _run(["-c", "picturemode", "-t", id, "-o", "list"])
            .Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries).Select(s => s.Trim()).ToArray();
        if (modes.Length == 0 || modes.Any(s => !ValidMode(s)) || !modes.Contains(mode) || Id(name) != id)
            throw new InvalidOperationException("LG mode choices or display identity changed. Read again.");
        return (mode, modes.Distinct(StringComparer.Ordinal).ToArray());
    }
    public void Set(string name, string mode)
    {
        if (!ValidMode(mode)) throw new ArgumentException("Invalid picture mode.", nameof(mode));
        var available = Read(name);
        if (!available.Modes.Contains(mode)) throw new InvalidOperationException("Picture mode is unavailable.");
        string id = Id(name);
        _run(["-c", "picturemode", "-t", id, "-o", "set", mode]);
        string actual = ParseValue(_run(["-c", "picturemode", "-t", id, "-o", "get"]), "PictureMode");
        if (Id(name) != id || actual != mode)
            throw new InvalidOperationException("LG picture-mode change did not verify. Settings may have changed; read again.");
    }
    private static string RunInstalled(string[] arguments)
    {
        string file = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
            "LG Electronics", "OnScreen Control", "bin", "OSCCLI.exe");
        if (!File.Exists(file)) throw new InvalidOperationException("Install and open LG OnScreen Control to include its picture mode.");
        var start = new ProcessStartInfo(file) { UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (string argument in arguments) start.ArgumentList.Add(argument);
        using var process = Process.Start(start) ?? throw new InvalidOperationException("Could not start the LG command interface.");
        var output = process.StandardOutput.ReadToEndAsync();
        var error = process.StandardError.ReadToEndAsync();
        if (!process.WaitForExit(25_000))
        {
            try { process.Kill(); } catch (InvalidOperationException) { }
            throw new TimeoutException("LG did not respond in time. A request may have reached the display; read again.");
        }
        if (process.ExitCode != 0) throw new InvalidOperationException("LG command failed. Open OnScreen Control and read again.");
        string result = output.GetAwaiter().GetResult().Trim();
        if (result.Length == 0 || error.GetAwaiter().GetResult().Length > 0)
            throw new InvalidOperationException("LG command did not return a usable response.");
        return result;
    }
}
