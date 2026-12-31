using System.Runtime.InteropServices;
using System.Text;

namespace Ack05Enhanced.MacOS.Native;

internal static class LibProc
{
    private const string Library = "/usr/lib/libproc.dylib";
    private const int MaximumPathLength = 4 * 1024;

    [DllImport(Library)]
    private static extern int proc_pidpath(int pid, byte[] buffer, uint bufferSize);

    internal static string? GetExecutablePath(int pid)
    {
        var buffer = new byte[MaximumPathLength];
        var length = proc_pidpath(pid, buffer, (uint)buffer.Length);
        return length <= 0 ? null : Encoding.UTF8.GetString(buffer, 0, length);
    }
}
