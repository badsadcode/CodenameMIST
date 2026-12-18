using Godot;

// What Baltic Drive's borrowed files mention but this test doesn't use.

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
    /// <summary>Baltic Drive remembers each building's shell here to furnish it when you walk in. Not in this test yet.</summary>
    public static class Interiors
    {
        public static void Register(BadBuilding.Interior.Shell shell, double x, double z) { }
    }
}
