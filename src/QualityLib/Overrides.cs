using System;
using System.Linq;

namespace QualityLib;

/// <summary>Asks every subscriber of an event. One that throws is logged and skipped, so it can't break the game's own code.</summary>
internal static class Ask
{
    internal static TAnswer First<TAsk, TAnswer>(TAsk? asked, Func<TAsk, TAnswer> ask, TAnswer none) where TAsk : Delegate
    {
        if (asked == null) return none;
        foreach (var one in asked.GetInvocationList().Cast<TAsk>())
        {
            try
            {
                var answer = ask(one);
                if (answer is not null && !answer.Equals(none)) return answer;
            }
            catch (Exception e) { Plugin.Logger.LogError($"{one.Method.DeclaringType?.FullName}: a rule failed. {e}"); }
        }
        return none;
    }

    internal static bool Any<T>(Func<T, bool>? asked, T about) => First(asked, one => one(about), false);

    internal static bool Any(Func<bool>? asked) => First(asked, one => one(), false);
}
