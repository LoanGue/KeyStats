using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace KeyStats.Dashboard;

/// <summary>
/// Arguments de la ligne de commande d'un autre processus, sans le nom du programme, découpés comme
/// <c>CommandLineToArgvW</c>, qui ne diffère du découpage de .NET que sur des guillemets doublés,
/// absents d'un chemin. Null si le processus est terminé ou inaccessible.
/// </summary>
internal static partial class ProcessArguments
{
    private const uint QueryLimitedInformation = 0x1000;
    private const int ProcessCommandLineInformation = 60;
    private const int InfoLengthMismatch = unchecked((int)0xC0000004);

    public static unsafe string[]? Of(int processId)
    {
        using var handle = OpenProcess(QueryLimitedInformation, false, (uint)processId);
        if (handle.IsInvalid) return null;
        int status = NtQueryInformationProcess(handle, ProcessCommandLineInformation, null, 0, out uint length);
        if (status != InfoLengthMismatch || length < sizeof(UnicodeString)) return null;
        byte[] buffer = new byte[length];
        fixed (byte* start = buffer)
        {
            if (NtQueryInformationProcess(handle, ProcessCommandLineInformation, start, length, out _) != 0) return null;
            var line = (UnicodeString*)start;
            return Split(new string(line->Buffer, 0, line->Length / sizeof(char)));
        }
    }

    private static unsafe string[]? Split(string commandLine)
    {
        nint argv = CommandLineToArgvW(commandLine, out int count);
        if (argv == 0) return null;
        try
        {
            var arguments = new string[Math.Max(count - 1, 0)];
            for (int i = 1; i < count; i++)
                arguments[i - 1] = new string(((char**)argv)[i]);
            return arguments;
        }
        finally
        {
            LocalFree(argv);
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private unsafe struct UnicodeString
    {
        public ushort Length;
        public ushort MaximumLength;
        public char* Buffer;
    }

    [LibraryImport("kernel32.dll", SetLastError = true)]
    private static partial SafeProcessHandle OpenProcess(uint access, [MarshalAs(UnmanagedType.Bool)] bool inherit, uint processId);

    [LibraryImport("ntdll.dll")]
    private static unsafe partial int NtQueryInformationProcess(
        SafeProcessHandle process, int informationClass, byte* information, uint length, out uint returnLength);

    [LibraryImport("shell32.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static partial nint CommandLineToArgvW(string commandLine, out int count);

    [LibraryImport("kernel32.dll")]
    private static partial nint LocalFree(nint memory);
}
