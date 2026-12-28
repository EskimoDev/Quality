using System;
using System.Reflection;
using HarmonyLib;
using static QualityLib.TestTools.TrainingPageTests;

namespace QualityLib.TestTools;

/// <summary>
/// Quality Plus asks in each career whether to use it. While tests run, this says yes in every career that opens, before Quality hears of it, so that
/// tests only have to turn on the switches. The answer isn't saved, and nothing else changes.
/// </summary>
internal sealed class PlusAnswer : IDisposable
{
    private static readonly FieldInfo Opened = AccessTools.Field(typeof(GameEvents), nameof(GameEvents.CareerOpened));
    private static readonly Action First = () =>
    {
        if (!IsLeftToTest && OtherMods.IsLoaded(PlusTests.Mod)) Ask("PlusCareer", "Give", true);
    };

    /// <summary>For the tests about the question itself.</summary>
    internal static bool IsLeftToTest { get; set; }

    internal PlusAnswer() => Opened.SetValue(null, Delegate.Combine(First, (Action?)Opened.GetValue(null)));

    public void Dispose() => GameEvents.CareerOpened -= First;

    /// <summary>The same for a command, in the career that is open already.</summary>
    internal static void Yes()
    {
        if (!IsLeftToTest && GameEvents.IsCareerOpen) Ask("QualityPlus", "Answer", true);
    }
}
