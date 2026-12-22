using System.Collections.Generic;

namespace ParadiseGameLauncher;

// Blueprint for a game's core details 
// Interface used so every launcher produces game objects with the same information.
public interface GameInfoInterface
{
    string Id { get; }
    string Title { get; }
    GameSource Source { get; }
    string GameLaunchPath { get; }
    string? ArtPath { get; }
    bool IsInstalled { get; }
}

// Fixed list of supported game launchers so that names can stay consistent across scanners and launchers.
public enum GameSource { Steam, Epic, Gog, Ubisoft, Microsoft, Manual }

// Blueprint for a single launcher scanner to find games and return a list of GameInfoInterface objects. 
// Interface used so that launchers can implement their own game scanning classes.
public interface GameLibraryInterface
{
    GameSource Source { get; }
    IEnumerable<GameInfoInterface> GetGames();
}