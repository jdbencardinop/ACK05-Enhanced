using System.Diagnostics;
using System.Text.RegularExpressions;
using Ack05Enhanced.Core;

namespace Ack05Enhanced.MacOS;

/// <summary>
/// Opens Open Target actions with /usr/bin/open, without a shell, so targets
/// cannot inject commands.
/// </summary>
public sealed partial class OpenCommandTargetLauncher : IAck05TargetLauncher
{
    internal const string OpenCommand = "/usr/bin/open";

    private readonly Action<ProcessStartInfo> _start;
    private readonly Func<string, bool> _exists;

    public OpenCommandTargetLauncher()
        : this(
            startInfo => Process.Start(startInfo)?.Dispose(),
            path => File.Exists(path) || Directory.Exists(path))
    {
    }

    internal OpenCommandTargetLauncher(
        Action<ProcessStartInfo> start,
        Func<string, bool> exists)
    {
        _start = start;
        _exists = exists;
    }

    public void Open(string target)
    {
        _start(CreateStartInfo(target));
    }

    internal ProcessStartInfo CreateStartInfo(string target)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(target);
        var expanded = ExpandWindowsStyleVariables(target.Trim());
        var startInfo = new ProcessStartInfo(OpenCommand)
        {
            UseShellExecute = false,
        };

        if (Uri.TryCreate(expanded, UriKind.Absolute, out var uri) &&
            (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps))
        {
            startInfo.ArgumentList.Add(expanded);
            return startInfo;
        }

        if (!expanded.StartsWith('/'))
        {
            throw new ArgumentException(
                $"Open Target '{target}' is not an absolute macOS path; it may be a Windows path from a shared configuration.",
                nameof(target));
        }

        if (!_exists(expanded))
        {
            throw new FileNotFoundException($"Open Target '{expanded}' does not exist.", expanded);
        }

        // "--" stops open(1) from treating a leading '-' in the path as an option.
        startInfo.ArgumentList.Add("--");
        startInfo.ArgumentList.Add(expanded);
        return startInfo;
    }

    /// <summary>
    /// Matches the Windows launcher: %NAME% expands from the environment and
    /// unknown variables stay as written.
    /// </summary>
    internal static string ExpandWindowsStyleVariables(string value) =>
        WindowsVariable().Replace(value, match =>
            Environment.GetEnvironmentVariable(match.Groups[1].Value) ?? match.Value);

    [GeneratedRegex("%([A-Za-z_][A-Za-z0-9_]*)%")]
    private static partial Regex WindowsVariable();
}
