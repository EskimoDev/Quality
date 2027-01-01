namespace QualityInstaller;

/// <summary>EM26 ModKit, the mod loader a new player gets. Its author doesn't allow others to share the file, so it is fetched from their own release and checked.</summary>
internal static class ModKit
{
    public const string Manifest = "BepInEx/WSM-ModKit/manifest.json"; // ModKit's list of its own files.
    public const string Branding = "EM2026.ModKit.Branding.dll"; // Its plugin for the console window.

    public static readonly Download Download = new("EM26 ModKit", "2.3.0", "EM26-ModKit-2.3.0.zip",
        "https://github.com/XLG-WSM/BepInEx/releases/download/em26-modkit-v2.3.0/EM26-ModKit-2.3.0.zip",
        "its author's GitHub page", "d0c76e1a5eac89dfd114810350bacf7b5fbc6a2328d84d5260ad60fa176cabb6", 43457973);

    /// <summary>Files ModKit adds that its own list leaves out. Except for the manifest and doorstop_config.ini, removed only if they are still exactly as ModKit made them.</summary>
    public static readonly (string Path, string Sha256)[] Unlisted =
    {
        (".doorstop_version", "75a2f501000d4fe28f74bc7ee66dae5581959d28b6c44f0c1b0c05cd5ba261e6"),
        ("BepInEx/core/BepInEx.Core.xml", "6093581edd3f53f496d0ebdc1505199b3c88e7c8a965d506cf4305bc1173862a"),
        ("BepInEx/core/BepInEx.Preloader.Core.xml", "f7e68941a96a6bbb42237b428f0b38077ac139597ac24c7cbb51e661f51ae3f1"),
        ("BepInEx/core/BepInEx.Unity.Common.xml", "d3164c64d07fffbd4e5a28dd4a7201d4971bf15f5d471fc919d4707009fc9114"),
        ("BepInEx/core/BepInEx.Unity.IL2CPP.dll.config", "ea4436344d4cc4c29f3382655c99828ace3df659107cb2e6b985227027e48cd6"),
        ("BepInEx/core/BepInEx.Unity.IL2CPP.xml", "9ff8fa972a053b2be0c5b6c0a7da9c2267d2dfb9656be353c07355b07a26ccf1"),
        (Manifest, "8336beaa5503060f5d3e15c984b43de69b54736e186d495f9c94c8a81f9c3551"),
        ("changelog.txt", "097b7f226a4fe2303d14b800eb8aad9ed5068bdd3d2fdd6ab61449fac25d09cb"),
        ("doorstop_config.ini", "7daebb02054747faee66c875a778e0e8d54dad24dd460e1fb69aa31378d9ea8f"),
        ("dotnet/.version", "4052ab33b00d0411fc9ce103ac9d51564cf8630fddb7464d82ddcc168d4d302c"),
        ("LICENSE-Il2CppInterop.txt", "9d399e473c1be4462d3fb1151f247c04b4c56be6eada4d6716e6538b86c64e25"),
        ("README.txt", "b018d7e88f442354572a07e5dcfb1860b1ac19207b36b89a1a7b93f75c297d87"),
    };
}
