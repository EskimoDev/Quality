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
  --install [--replace-loader] [--beside-iamgri]
                                      installs or updates Quality, and EM26 ModKit if it's missing
  --uninstall [--delete-options] [--remove-modkit]";

    [STAThread]
    private static int Main(string[] arguments)
    {
        bool Has(string name) => arguments.Contains(name, StringComparer.OrdinalIgnoreCase);
        var at = Array.FindIndex(arguments, argument => argument.Equals("--game", StringComparison.OrdinalIgnoreCase));
        var folder = at >= 0 && at + 1 < arguments.Length ? arguments[at + 1] : Steam.FindGame();

        if (!new[] { "--status", "--install", "--uninstall", "--help" }.Any(Has))
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new Window(folder));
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
                Console.WriteLine($"Loader: {game.Loader} {game.ModKitVersion}".TrimEnd());
                if (game.HasIamgri) Console.WriteLine("iamgri mod: found, not supported together with Quality");
                return 0;
            }
            var setup = new Setup(game, _ => { });
            if (Has("--install")) setup.Install(Has("--replace-loader"), Has("--beside-iamgri"));
            else setup.Uninstall(Has("--delete-options"), Has("--remove-modkit"));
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
