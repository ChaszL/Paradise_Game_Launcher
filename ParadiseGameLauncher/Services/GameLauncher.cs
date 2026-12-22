using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;

namespace ParadiseGameLauncher;

// Starts all games in every launcher. Every scanner stores a launch path Windows can open by itself
public class GameLauncher
{
    // Returns true if the game was started, false if Windows couldn't open it.
    public bool Launch(GameInfoInterface game)
    {
        var startInfo = new ProcessStartInfo(game.GameLaunchPath)
        {
            UseShellExecute = true,
        };

        // Games started from an .exe expect to run from their own folder.
        if (game.GameLaunchPath.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
            startInfo.WorkingDirectory = Path.GetDirectoryName(game.GameLaunchPath);

        try
        {
            Process.Start(startInfo);
            return true;
        }
        catch (Exception ex) when (ex is Win32Exception or FileNotFoundException or InvalidOperationException)
        {
            // e.g. the .exe was deleted, or Steam/Ubisoft Connect isn't installed anymore
            Debug.WriteLine($"[GameLauncher] Couldn't start {game.Title}: {ex.Message}");
            return false;
        }
    }
}
