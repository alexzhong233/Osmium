using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.System.Threading;

internal static class Program
{
    private static unsafe int Main(string[] args)
    {
        string[]? launch = args.Length == 1
            ? JsonSerializer.Deserialize<string[]>(Convert.FromBase64String(args[0]))
            : null;
        if (launch is not { Length: >= 2 })
        {
            return 1;
        }

        string executable = launch[0];
        string workingDirectory = launch[1];
        string arguments = string.Join(' ', launch.Skip(2).Select(QuoteArgument));
        char[] commandLine = (QuoteArgument(executable) + " " + arguments + '\0').ToCharArray();
        string environment = GetCleanEnvironment();
        var startup = new STARTUPINFOW { cb = (uint)sizeof(STARTUPINFOW) };
        PROCESS_INFORMATION process = default;

        fixed (char* application = executable)
        fixed (char* directory = workingDirectory)
        fixed (char* command = commandLine)
        fixed (char* block = environment)
        {
            if (!PInvoke.CreateProcessW(new PCWSTR(application), new PWSTR(command), null, null, true,
                    PROCESS_CREATION_FLAGS.CREATE_UNICODE_ENVIRONMENT, block, new PCWSTR(directory),
                    &startup, &process))
            {
                throw new Win32Exception(Marshal.GetLastWin32Error());
            }
        }

        try
        {
            if (PInvoke.WaitForSingleObject(process.hProcess, uint.MaxValue) == WAIT_EVENT.WAIT_FAILED ||
                !PInvoke.GetExitCodeProcess(process.hProcess, out uint exitCode))
            {
                throw new Win32Exception(Marshal.GetLastWin32Error());
            }

            return unchecked((int)exitCode);
        }
        finally
        {
            PInvoke.CloseHandle(process.hThread);
            PInvoke.CloseHandle(process.hProcess);
        }
    }

    private static unsafe string GetCleanEnvironment()
    {
        PWSTR original = PInvoke.GetEnvironmentStringsW();
        char* position = original.Value;
        if (position == null)
        {
            throw new Win32Exception(Marshal.GetLastWin32Error());
        }

        try
        {
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var block = new StringBuilder();
            while (*position != '\0')
            {
                string entry = new(position);
                int separator = entry.IndexOf('=', entry[0] == '=' ? 1 : 0);
                string name = separator < 0 ? entry : entry[..separator];
                if (names.Add(name))
                {
                    block.Append(entry).Append('\0');
                }

                position += entry.Length + 1;
            }

            // The pinned string contributes the last null in the empty environment case.
            return block.Append('\0').ToString();
        }
        finally
        {
            PInvoke.FreeEnvironmentStringsW(new PZZWSTR(original.Value));
        }
    }

    private static string QuoteArgument(string argument)
    {
        var quoted = new StringBuilder().Append('"');
        int backslashes = 0;
        foreach (char character in argument)
        {
            if (character == '\\')
            {
                backslashes++;
                continue;
            }

            quoted.Append('\\', character == '"' ? backslashes * 2 + 1 : backslashes).Append(character);
            backslashes = 0;
        }

        return quoted.Append('\\', backslashes * 2).Append('"').ToString();
    }
}
