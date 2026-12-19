using Godot;

// What Baltic Drive's borrowed files mention but this test doesn't use.

namespace BalticDrive
{
    /// <summary>What Baltic Drive's items, language and clock ask of its game: the command line and the world's name.</summary>
    public static class Main
    {
        public static readonly System.Collections.Generic.Dictionary<string, string> Args = new();
        public const string SaveWorld = "mist";
    }
}

namespace BalticDrive.OnFoot
{
    /// <summary>Baltic Drive's stand-in walk for characters without clips. Ours always have clips.</summary>
    public sealed class WalkCycle
    {
        public WalkCycle(Skeleton3D _) { }
    }
}

namespace BalticDrive.World
{
    /// <summary>Where the map's workers report each building that can have an inside; ours are kept in Mist.Rooms.</summary>
    public static class Interiors
    {
        public static void Register(BadBuilding.Interior.Shell shell, double x, double z) => Mist.Rooms.Known[shell.Id] = (shell, x, z);
    }
}
