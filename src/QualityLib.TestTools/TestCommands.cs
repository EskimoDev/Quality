using System;
using System.Collections.Generic;
using System.Linq;

namespace QualityLib.TestTools;

/// <summary>Something a command or test waits for before it goes on. Yield one of these from your steps.</summary>
public readonly struct Wait
{
    internal readonly Func<bool>? Done;
    internal readonly float Seconds;
    internal readonly string For;

    private Wait(Func<bool>? done, float seconds, string what) => (Done, Seconds, For) = (done, seconds, what);

    /// <summary>Goes on as soon as this is true. Fails after the given number of seconds.</summary>
    public static Wait Until(Func<bool> done, string what, float seconds = 30f) => new(done, seconds, what);

    /// <summary>Goes on after a fixed time. Prefer Until, which is faster and notices when something never happens.</summary>
    public static Wait Pause(float seconds) => new(null, seconds, "");
}

/// <summary>Thrown when a command or test finds something wrong.</summary>
public sealed class TestFailed : Exception
{
    public TestFailed(string message) : base(message) { }
}

/// <summary>Ends a test that doesn't apply here, such as when another mod has taken over what it checks.</summary>
public sealed class TestSkipped : Exception
{
    public TestSkipped(string reason) : base(reason) { }
}

/// <summary>Commands for BepInEx/test-commands.txt, one per line. Results go to BepInEx/test-output.txt.</summary>
public static class TestCommands
{
    internal static readonly SortedDictionary<string, (string Help, Func<string[], IEnumerable<Wait>> Run)> All = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Adds a command that is finished as soon as it returns. The words after its name are passed in.</summary>
    public static void Register(string name, string help, Action<string[]> run) => Register(name, help, words => Once(run, words));

    /// <summary>Adds a command that waits for the game. It is finished when your steps are.</summary>
    public static void Register(string name, string help, Func<string[], IEnumerable<Wait>> run) =>
        Add(name, help, run, message => Plugin.Logger.LogError(message));

    internal static void Add(string name, string help, Func<string[], IEnumerable<Wait>> run, Action<string> error)
    {
        if (!All.TryAdd(name, (help, run))) error($"The command {name} is already registered. Keeping the first one.");
    }

    /// <summary>Writes a result line.</summary>
    public static void Print(string line) => Runner.Write("  " + line);

    /// <summary>Stops the command and reports it as failed.</summary>
    public static void Fail(string reason) => throw new TestFailed(reason);

    internal static IEnumerable<Wait> Run(string line)
    {
        var words = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (!All.TryGetValue(words[0], out var command)) throw new TestFailed($"there is no command called {words[0]}. Try help");
        return command.Run(words[1..]);
    }

    private static IEnumerable<Wait> Once(Action<string[]> run, string[] words)
    {
        run(words);
        yield break;
    }
}
