using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace MBExtreme.Core.Windows;

/// <summary>
/// Roda um programa de linha de comando num console oculto do Windows (ConPTY, Windows 10 1809 ou mais novo) e entrega o que ele mostra.
/// Existe porque alguns programas, como o winget, só mostram o andamento quando a saída é um console.
/// </summary>
[SupportedOSPlatform("windows10.0.17763")]
public static class PseudoConsole
{
    public static bool IsSupported => OperatingSystem.IsWindowsVersionAtLeast(10, 0, 17763);

    /// <summary>Roda até o fim e devolve o código de saída. <paramref name="output"/> é chamado em outra thread.</summary>
    public static int Run(string file, IReadOnlyList<string> args, short columns, short rows, Action<string> output)
    {
        IntPtr console = IntPtr.Zero, attributes = IntPtr.Zero;
        bool attributesReady = false;
        SafeFileHandle? inRead = null, inWrite = null, outRead = null, outWrite = null;
        Thread? reader = null;
        try
        {
            Check(CreatePipe(out inRead, out inWrite, IntPtr.Zero, 0));
            Check(CreatePipe(out outRead, out outWrite, IntPtr.Zero, 0));
            int hr = CreatePseudoConsole(new Coord { X = columns, Y = rows }, inRead, outWrite, 0, out console);
            if (hr != 0) throw new Win32Exception(hr);
            // o console ficou com as cópias dele: fechar as nossas faz a leitura terminar quando ele fechar
            inRead.Dispose();
            outWrite.Dispose();

            nint size = 0;
            InitializeProcThreadAttributeList(IntPtr.Zero, 1, 0, ref size);
            attributes = Marshal.AllocHGlobal(size);
            Check(InitializeProcThreadAttributeList(attributes, 1, 0, ref size));
            attributesReady = true;
            Check(UpdateProcThreadAttribute(attributes, 0, 0x00020016, console, IntPtr.Size, IntPtr.Zero, IntPtr.Zero));   // PROC_THREAD_ATTRIBUTE_PSEUDOCONSOLE

            var source = outRead;
            reader = new Thread(() => Read(source, output)) { IsBackground = true, Name = "Console oculto" };
            reader.Start();

            var startup = new StartupInfoEx { AttributeList = attributes };
            startup.Info.Size = Marshal.SizeOf<StartupInfoEx>();
            startup.Info.Flags = 0x100;   // STARTF_USESTDHANDLES com zeros: não herda as saídas do MB Extreme
            var command = new StringBuilder(CommandLine(file, args));
            Check(CreateProcessW(null, command, IntPtr.Zero, IntPtr.Zero, false, 0x00080000 | 0x00000400, IntPtr.Zero, null, ref startup, out var process));   // EXTENDED_STARTUPINFO | UNICODE_ENVIRONMENT
            CloseHandle(process.Thread);
            try
            {
                WaitForSingleObject(process.Process, 0xFFFFFFFF);
                Check(GetExitCodeProcess(process.Process, out uint code));
                return unchecked((int)code);
            }
            finally { CloseHandle(process.Process); }
        }
        finally
        {
            if (console != IntPtr.Zero) ClosePseudoConsole(console);   // solta o resto da saída e termina a leitura
            outWrite?.Dispose();
            reader?.Join(3000);
            outRead?.Dispose();
            inRead?.Dispose();
            inWrite?.Dispose();
            if (attributesReady) DeleteProcThreadAttributeList(attributes);
            if (attributes != IntPtr.Zero) Marshal.FreeHGlobal(attributes);
        }
    }

    private static void Read(SafeFileHandle handle, Action<string> output)
    {
        try
        {
            using var stream = new FileStream(handle, FileAccess.Read, 1);
            var decoder = Encoding.UTF8.GetDecoder();   // um caractere pode vir cortado entre duas leituras
            var bytes = new byte[4096];
            var chars = new char[4096];
            int n;
            while ((n = stream.Read(bytes, 0, bytes.Length)) > 0)
            {
                int c = decoder.GetChars(bytes, 0, n, chars, 0);
                if (c > 0) output(new string(chars, 0, c));
            }
        }
        catch (Exception ex) when (ex is IOException or ObjectDisposedException or OperationCanceledException) { }   // o console fechou
    }

    /// <summary>Linha de comando com aspas no padrão do Windows.</summary>
    public static string CommandLine(string file, IEnumerable<string> args)
    {
        var text = new StringBuilder();
        foreach (string arg in args.Prepend(file))
        {
            if (text.Length > 0) text.Append(' ');
            if (arg.Length > 0 && !arg.Any(c => c is ' ' or '\t' or '"')) { text.Append(arg); continue; }
            text.Append('"');
            int slashes = 0;
            foreach (char c in arg)
            {
                if (c == '\\') { slashes++; continue; }
                text.Append('\\', c == '"' ? slashes * 2 + 1 : slashes).Append(c);
                slashes = 0;
            }
            text.Append('\\', slashes * 2).Append('"');
        }
        return text.ToString();
    }

    private static void Check(bool ok) { if (!ok) throw new Win32Exception(Marshal.GetLastWin32Error()); }

    [StructLayout(LayoutKind.Sequential)] private struct Coord { public short X, Y; }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct StartupInfo
    {
        public int Size;
        public IntPtr Reserved, Desktop, Title;
        public int X, Y, XSize, YSize, XCountChars, YCountChars, FillAttribute, Flags;
        public short ShowWindow, Reserved2Size;
        public IntPtr Reserved2, StdInput, StdOutput, StdError;
    }

    [StructLayout(LayoutKind.Sequential)] private struct StartupInfoEx { public StartupInfo Info; public IntPtr AttributeList; }

    [StructLayout(LayoutKind.Sequential)] private struct ProcessInfo { public IntPtr Process, Thread; public int ProcessId, ThreadId; }

    [DllImport("kernel32.dll", SetLastError = true)] private static extern bool CreatePipe(out SafeFileHandle read, out SafeFileHandle write, IntPtr security, int size);
    [DllImport("kernel32.dll")] private static extern int CreatePseudoConsole(Coord size, SafeFileHandle input, SafeFileHandle output, uint flags, out IntPtr console);
    [DllImport("kernel32.dll")] private static extern void ClosePseudoConsole(IntPtr console);
    [DllImport("kernel32.dll", SetLastError = true)] private static extern bool InitializeProcThreadAttributeList(IntPtr list, int count, int flags, ref nint size);
    [DllImport("kernel32.dll", SetLastError = true)] private static extern bool UpdateProcThreadAttribute(IntPtr list, uint flags, nint attribute, IntPtr value, nint size, IntPtr previous, IntPtr returned);
    [DllImport("kernel32.dll")] private static extern void DeleteProcThreadAttributeList(IntPtr list);
    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern bool CreateProcessW(string? app, StringBuilder command, IntPtr processSecurity, IntPtr threadSecurity, bool inherit, uint flags, IntPtr environment, string? folder, ref StartupInfoEx startup, out ProcessInfo info);
    [DllImport("kernel32.dll", SetLastError = true)] private static extern uint WaitForSingleObject(IntPtr handle, uint milliseconds);
    [DllImport("kernel32.dll", SetLastError = true)] private static extern bool GetExitCodeProcess(IntPtr process, out uint code);
    [DllImport("kernel32.dll")] private static extern bool CloseHandle(IntPtr handle);
}
