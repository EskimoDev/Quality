using System;
using BepInEx;
using BepInEx.Unity.IL2CPP;
using QualityLib.TestTools;

namespace MyMod;

[BepInDependency(QualityLib.TestTools.Plugin.Id, BepInDependency.DependencyFlags.SoftDependency)]
public partial class Plugin
{
    static partial void RegisterTests()
    {
        if (IL2CPPChainloader.Instance.Plugins.ContainsKey(QualityLib.TestTools.Plugin.Id)) RegisterWinTest();
    }

    // Keep calls to the test tools in a method we only run when they are installed.
    private static void RegisterWinTest() => Tests.Register("my mod: which wins count", Id, () =>
    {
        var us = GlobalValues.TeamId;
        Tests.Check(WeWon(us, "A", 2, 1), "missed a win as the first team");
        Tests.Check(WeWon("A", us, 1, 2), "missed a win as the second team");
        Tests.Check(!WeWon(us, "A", 1, 2), "counted a loss as a win");
        Tests.Check(!WeWon("A", "B", 2, 1), "counted another team's win");
        return Array.Empty<Wait>();
    });
}
