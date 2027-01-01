using System;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace QualityInstaller;

internal static class Program
{
    private const string Help = @"Quality-Installer.exe                 opens the window
  --game <folder>                     the game folder, if it isn't the one Steam uses
  --status                            says what is installed
  --install [--loader modkit|bepinex] [--replace-loader] [--beside-iamgri]
                                      installs or updates Quality, and a mod loader if there is none
                                      without --loader it keeps the one that is there, or installs EM26 ModKit
                                      --replace-loader allows it to switch from another one
  --uninstall [--delete-options] [--remove-loader]";

    [STAThread]
    private static int Main(string[] arguments)
    {
        bool Has(string name) => arguments.Contains(name, StringComparer.OrdinalIgnoreCase);
        string? After(string name) => arguments.SkipWhile(argument => !argument.Equals(name, StringComparison.OrdinalIgnoreCase)).Skip(1).FirstOrDefault();
        var folder = After("--game") ?? Steam.FindGame();
        Loader? loader = After("--loader")?.ToLowerInvariant() switch { "modkit" => Loader.ModKit, "bepinex" => Loader.BepInEx, _ => null };

        if (!new[] { "--status", "--install", "--uninstall", "--help" }.Any(Has))
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new Window(folder, loader));
            return 0;
        }

        if (Has("--help")) { Console.WriteLine(Help); return 0; }
        try
        {
            if (folder == null) throw new Problem("Steam doesn't know where the game is. Add --game and its folder.");
            var game = new Game(folder);
            if (Has("--status"))
            {
                Console.WriteLine($"Game: {(Game.IsGame(folder) ? "found" : "not in this folder")}{(game.IsRunning ? ", open" : "")}");
                Console.WriteLine($"Quality: {game.Quality ?? "none"}");
                Console.WriteLine($"QualityLib: {game.Library ?? "none"}");
                Console.WriteLine($"Loader: {game.Loader} {game.LoaderVersion}".TrimEnd() + (game.IsMixed ? ", mixed with another BepInEx" : "") + (game.IsDamaged ? ", files missing" : ""));
                if (game.HasIamgri) Console.WriteLine("iamgri mod: found, not supported together with Quality");
                return 0;
            }
            if (Has("--loader") && loader == null) throw new Problem("After --loader comes modkit or bepinex.");
            var setup = new Setup(game, _ => { });
            if (Has("--install")) setup.Install(loader, Has("--replace-loader"), Has("--beside-iamgri"));
            else setup.Uninstall(Has("--delete-options"), Has("--remove-loader") || Has("--remove-modkit")); // The second is its name from before there were two loaders.
            foreach (var line in setup.Done) Console.WriteLine(line);
            return 0;
        }
        catch (Exception e) when (e is Problem or NoAccess or IOException or UnauthorizedAccessException)
        {
            Console.WriteLine(e.Message);
            return 1;
        }
    }
}
