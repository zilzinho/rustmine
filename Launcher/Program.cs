using System.Diagnostics;
using System.Runtime.InteropServices;

string? projectRoot = FindProjectRoot(AppContext.BaseDirectory);
if (projectRoot is null)
{
    ShowError("Não encontrei o projeto LumiCraft. Extraia a pasta completa antes de abrir o jogo.");
    return;
}

string localGodot = Path.Combine(
    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
    "LumiCraftTools", "Godot-4.7.2-mono", "Godot_v4.7.2-stable_mono_win64",
    "Godot_v4.7.2-stable_mono_win64.exe");

string executable = File.Exists(localGodot) ? localGodot : "godot";
try
{
    Process.Start(new ProcessStartInfo
    {
        FileName = executable,
        WorkingDirectory = projectRoot,
        UseShellExecute = false,
        ArgumentList = { "--path", projectRoot }
    });
}
catch (Exception error)
{
    ShowError($"Não consegui iniciar o Godot .NET. Instale o Godot 4.7.2 .NET e o .NET 8.\n\n{error.Message}");
}

static string? FindProjectRoot(string start)
{
    var directory = new DirectoryInfo(start);
    while (directory is not null)
    {
        if (File.Exists(Path.Combine(directory.FullName, "project.godot")) &&
            File.Exists(Path.Combine(directory.FullName, "LumiCraft.csproj")))
            return directory.FullName;
        directory = directory.Parent;
    }
    return null;
}

static void ShowError(string message) => Native.MessageBox(IntPtr.Zero, message, "LumiCraft", 0x10);

internal static class Native
{
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    internal static extern int MessageBox(IntPtr window, string text, string caption, uint type);
}
