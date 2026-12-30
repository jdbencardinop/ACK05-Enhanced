using System.Diagnostics;
using Ack05Enhanced.Core;

namespace Ack05Enhanced.Windows;

public sealed class ShellAck05TargetLauncher : IAck05TargetLauncher
{
    public void Open(string target)
    {
        Process.Start(CreateStartInfo(target))?.Dispose();
    }

    internal static ProcessStartInfo CreateStartInfo(string target)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(target);
        var expandedTarget = Environment.ExpandEnvironmentVariables(target);
        var isWebUrl = Uri.TryCreate(expandedTarget, UriKind.Absolute, out var uri) &&
            (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps);
        if (!isWebUrl && !Path.IsPathFullyQualified(expandedTarget))
        {
            throw new ArgumentException(
                "Open Target requires an absolute Windows path or an HTTP/HTTPS URL on this host.",
                nameof(target));
        }

        return new ProcessStartInfo
        {
            FileName = expandedTarget,
            UseShellExecute = true,
            Verb = "open",
        };
    }
}
