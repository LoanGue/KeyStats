using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Security.Principal;
using Microsoft.Win32.SafeHandles;

namespace KeyStats.Agent.Interop;

/// <summary>
/// Tube de commande créé par <c>CreateNamedPipeW</c> : <see cref="NamedPipeServerStream"/> ne sait pas poser
/// <c>PIPE_REJECT_REMOTE_CLIENTS</c>, qui refuse toute connexion venue du réseau (règle 6). Il garde les
/// garanties de <c>PipeOptions.CurrentUserOnly</c> et <c>FirstPipeInstance</c>.
/// </summary>
internal static unsafe partial class PipeApi
{
    private const uint PIPE_ACCESS_DUPLEX = 0x3;
    private const uint FILE_FLAG_FIRST_PIPE_INSTANCE = 0x0008_0000;
    private const uint FILE_FLAG_OVERLAPPED = 0x4000_0000;
    // PIPE_TYPE_BYTE, PIPE_READMODE_BYTE et PIPE_WAIT valent 0.
    internal const uint PIPE_REJECT_REMOTE_CLIENTS = 0x8;
    private const uint SDDL_REVISION_1 = 1;
    private const nint INVALID_HANDLE_VALUE = -1;

    [StructLayout(LayoutKind.Sequential)]
    private struct SECURITY_ATTRIBUTES
    {
        public uint nLength;
        public void* lpSecurityDescriptor;
        public int bInheritHandle;
    }

    [LibraryImport("kernel32.dll", EntryPoint = "CreateNamedPipeW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    private static partial nint CreateNamedPipe(string name, uint openMode, uint pipeMode, uint maxInstances,
        uint outBufferSize, uint inBufferSize, uint defaultTimeoutMs, SECURITY_ATTRIBUTES* attributes);

    [LibraryImport("advapi32.dll", EntryPoint = "ConvertStringSecurityDescriptorToSecurityDescriptorW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    private static partial int ConvertStringSecurityDescriptor(string sddl, uint revision, void** descriptor, uint* size);

    [LibraryImport("kernel32.dll")]
    private static partial nint LocalFree(void* memory);

    /// <summary>
    /// Mêmes droits que <c>CurrentUserOnly</c> : le propriétaire par défaut du jeton seul, en contrôle total,
    /// et propriétaire du tube, ce que vérifie le client ouvert avec <c>CurrentUserOnly</c>.
    /// </summary>
    internal static string Sddl(string ownerSid) => $"O:{ownerSid}D:P(A;;FA;;;{ownerSid})";

    /// <exception cref="IOException">Nom déjà pris (première instance refusée) ou création impossible : code Win32 dans <c>HResult</c>.</exception>
    public static NamedPipeServerStream Create(string pipeName)
    {
        string owner;
        using (var identity = WindowsIdentity.GetCurrent())
            owner = identity.Owner?.Value ?? throw new IOException("Jeton sans propriétaire.");
        void* descriptor = null;
        if (ConvertStringSecurityDescriptor(Sddl(owner), SDDL_REVISION_1, &descriptor, null) == 0) throw LastError("ConvertStringSecurityDescriptor");
        nint handle;
        try
        {
            var attributes = new SECURITY_ATTRIBUTES { nLength = (uint)sizeof(SECURITY_ATTRIBUTES), lpSecurityDescriptor = descriptor };
            handle = CreateNamedPipe(@"\\.\pipe\" + pipeName,
                PIPE_ACCESS_DUPLEX | FILE_FLAG_FIRST_PIPE_INSTANCE | FILE_FLAG_OVERLAPPED,
                PIPE_REJECT_REMOTE_CLIENTS, 1, 0, 0, 0, &attributes);
            if (handle == INVALID_HANDLE_VALUE) throw LastError("CreateNamedPipe");
        }
        finally
        {
            _ = LocalFree(descriptor);
        }
        var safe = new SafePipeHandle(handle, ownsHandle: true);
        try
        {
            return new NamedPipeServerStream(PipeDirection.InOut, isAsync: true, isConnected: false, safe);
        }
        catch
        {
            safe.Dispose();
            throw;
        }
    }

    // Le code seul, sans nom de tube : il finit dans agent.log (ControlBridge).
    private static IOException LastError(string call)
    {
        int error = Marshal.GetLastPInvokeError();
        return new IOException(call + " " + error, unchecked((int)0x8007_0000) | (error & 0xFFFF));
    }
}
