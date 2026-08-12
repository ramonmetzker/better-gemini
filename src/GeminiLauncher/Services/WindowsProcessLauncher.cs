using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text;

namespace GeminiLauncher.Services;

public static class WindowsProcessLauncher
{
    private const uint CreateNewConsole = 0x00000010;
    private const uint CreateUnicodeEnvironment = 0x00000400;
    private const string TargetEnvironmentVariable = "GEMINI_LAUNCHER_TARGET";

    public static void Launch(string executablePath, string workspace)
    {
        var extension = Path.GetExtension(executablePath);
        var isScript = extension.Equals(".cmd", StringComparison.OrdinalIgnoreCase) ||
                       extension.Equals(".bat", StringComparison.OrdinalIgnoreCase);

        var application = isScript ? GeminiCliService.GetCommandProcessor() : executablePath;
        var commandLine = BuildCommandLine(executablePath, isScript);
        var environment = isScript ? BuildEnvironmentBlock(executablePath) : IntPtr.Zero;
        var startupInfo = new StartupInfo { Size = Marshal.SizeOf<StartupInfo>() };

        try
        {
            if (!CreateProcess(
                    application,
                    commandLine,
                    IntPtr.Zero,
                    IntPtr.Zero,
                    false,
                    CreateNewConsole | (isScript ? CreateUnicodeEnvironment : 0),
                    environment,
                    workspace,
                    ref startupInfo,
                    out var processInformation))
            {
                throw new Win32Exception(Marshal.GetLastWin32Error(), "Windows could not create the Gemini console process.");
            }

            CloseHandle(processInformation.ThreadHandle);
            CloseHandle(processInformation.ProcessHandle);
        }
        finally
        {
            if (environment != IntPtr.Zero)
            {
                Marshal.FreeHGlobal(environment);
            }
        }
    }

    public static string BuildCommandLine(string executablePath, bool isScript)
    {
        if (!isScript)
        {
            return $"{QuoteArgument(executablePath)} --skip-trust";
        }

        var commandProcessor = GeminiCliService.GetCommandProcessor();
        return $"{QuoteArgument(commandProcessor)} /d /s /c \"\"%{TargetEnvironmentVariable}%\" --skip-trust\"";
    }

    public static string QuoteArgument(string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        if (value.Length > 0 && !value.Any(character => char.IsWhiteSpace(character) || character == '"'))
        {
            return value;
        }

        var builder = new StringBuilder(value.Length + 2).Append('"');
        var backslashes = 0;
        foreach (var character in value)
        {
            if (character == '\\')
            {
                backslashes++;
                continue;
            }

            if (character == '"')
            {
                builder.Append('\\', backslashes * 2 + 1).Append('"');
                backslashes = 0;
                continue;
            }

            builder.Append('\\', backslashes).Append(character);
            backslashes = 0;
        }

        return builder.Append('\\', backslashes * 2).Append('"').ToString();
    }

    private static IntPtr BuildEnvironmentBlock(string target)
    {
        var environment = Environment.GetEnvironmentVariables()
            .Cast<System.Collections.DictionaryEntry>()
            .ToDictionary(
                entry => (string)entry.Key,
                entry => entry.Value?.ToString() ?? string.Empty,
                StringComparer.OrdinalIgnoreCase);
        environment[TargetEnvironmentVariable] = target;

        var block = string.Join('\0', environment
            .OrderBy(pair => pair.Key, StringComparer.OrdinalIgnoreCase)
            .Select(pair => $"{pair.Key}={pair.Value}")) + "\0\0";
        return Marshal.StringToHGlobalUni(block);
    }

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CreateProcess(
        string applicationName,
        StringBuilder commandLine,
        IntPtr processAttributes,
        IntPtr threadAttributes,
        [MarshalAs(UnmanagedType.Bool)] bool inheritHandles,
        uint creationFlags,
        IntPtr environment,
        string currentDirectory,
        ref StartupInfo startupInfo,
        out ProcessInformation processInformation);

    private static bool CreateProcess(
        string applicationName,
        string commandLine,
        IntPtr processAttributes,
        IntPtr threadAttributes,
        bool inheritHandles,
        uint creationFlags,
        IntPtr environment,
        string currentDirectory,
        ref StartupInfo startupInfo,
        out ProcessInformation processInformation) =>
        CreateProcess(
            applicationName,
            new StringBuilder(commandLine),
            processAttributes,
            threadAttributes,
            inheritHandles,
            creationFlags,
            environment,
            currentDirectory,
            ref startupInfo,
            out processInformation);

    [DllImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CloseHandle(IntPtr handle);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct StartupInfo
    {
        public int Size;
        public string? Reserved;
        public string? Desktop;
        public string? Title;
        public int X;
        public int Y;
        public int XSize;
        public int YSize;
        public int XCountChars;
        public int YCountChars;
        public int FillAttribute;
        public int Flags;
        public short ShowWindow;
        public short Reserved2;
        public IntPtr Reserved2Pointer;
        public IntPtr StandardInput;
        public IntPtr StandardOutput;
        public IntPtr StandardError;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct ProcessInformation
    {
        public IntPtr ProcessHandle;
        public IntPtr ThreadHandle;
        public int ProcessId;
        public int ThreadId;
    }
}
