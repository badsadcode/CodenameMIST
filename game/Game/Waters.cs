using System;
using BalticDrive.Map;
using BalticDrive.Power;
using BalticDrive.World;
using Godot;

namespace Mist;

/// <summary>
/// Where there's water (or a cooker to boil it on) in front of you, and what G would do there. Taps give what stayed in the
/// pipes; wells, hand pumps and springs are the real map's, clean and endless; rivers and lakes are endless and need boiling. Only
/// looks: the <see cref="Stash"/> changes things.
/// </summary>
public sealed class Waters
{
    public enum What { Nothing, Boil, Fill, Drink }

    /// <param name="Place">Which source it is: what you do there goes on while this stays the same.</param>
    /// <param name="Tap">The tap's name in the world, or null where water never ends.</param>
    /// <param name="Says">The line for the screen; null: nothing worth saying.</param>
    /// <param name="Why">What to say when there's nothing to do and you ask anyway.</param>
    public sealed record Source(string Place, string? Tap, bool Clean, Vector3 At, What Does, string? Says, string Why = "");

    private readonly Stash _stash;
    private readonly Rooms _rooms;
    private readonly MapWorld _world;
    private double _next;

    public Source? Now { get; private set; }

    public Waters(Stash stash, Rooms rooms, MapWorld world) { _stash = stash; _rooms = rooms; _world = world; }

    /// <summary>Looks about, a few times a second.</summary>
    public void Look(Figure you, double dt)
    {
        if ((_next -= dt) > 0) return;
        _next = 0.15;
        Now = _rooms.Here != null ? Inside(you.GlobalPosition) : Outside(you);
    }

    private Source? Inside(Vector3 at)
    {
        if (_stash.Pack.Count("dirty_water") > 0 && _rooms.Fixture(at, f => f.Kind == "counter") is { } cooker)
        {
            if (_stash.HasFire) return new Source("cooker " + cooker.Key, null, true, cooker.At, What.Boil, "G  boil the river water");
            if (_rooms.Fixture(at, Rooms.HasTap) == null) return new Source("cooker " + cooker.Key, null, true, cooker.At, What.Nothing, "boiling needs matches or a lighter", "Nothing to light the cooker with.");
        }
        if (_rooms.Fixture(at, Rooms.HasTap) is not { } tap) return null;
        int? left = _stash.TapLeft(tap.Key);
        if (left == 0) return new Source(tap.Key, tap.Key, true, tap.At, What.Nothing, "the tap is dry", "Dry.");
        return Choose(tap.Key, tap.Key, true, tap.At, left == null ? "try the tap" : "the tap", left == null ? "try the tap" : null, canFill: left is null or >= 2);
    }

    private Source? Outside(Figure you)
    {
        var at = you.GlobalPosition;
        var (x, _, z) = WorldOrigin.ToWorld(at);
        if (Wells.Nearest(_world, x, z) is { } kind)
            return Choose("well", null, true, at + you.Facing * 0.8f + Vector3.Up, kind == MapPointKind.Pump ? "the hand pump" : kind == MapPointKind.Spring ? "the spring" : "the well");
        foreach (float k in new[] { 0.5f, 1.1f, 1.7f })
        {
            var p = at + you.Facing * k;
            var (wx, _, wz) = WorldOrigin.ToWorld(p);
            float level = _world.Water(wx, wz);       // not a number on dry land
            if (at.Y - level < 1.3f && level > _world.Height(wx, wz)) return Choose("river", null, false, p with { Y = level }, "the water's edge");
        }
        return null;
    }

    /// <summary>A bottle first, else a drink, else nothing.</summary>
    private Source Choose(string place, string? tap, bool clean, Vector3 at, string name, string? instead = null, bool canFill = true)
    {
        int empty = _stash.EmptyBottles;
        if (empty > 0 && canFill) return new Source(place, tap, clean, at, What.Fill, "G  " + (instead ?? $"fill a bottle at {name}") + (empty > 1 ? $" ({empty} empty)" : ""));
        if (_stash.You.Water < 95) return new Source(place, tap, clean, at, What.Drink, "G  " + (instead ?? (clean ? $"drink from {name}" : $"drink at {name} (not boiled)")));
        return new Source(place, tap, clean, at, What.Nothing, null, empty > 0 ? "Only a trickle is left in it." : "You're not thirsty, and you have no empty bottle.");
    }
}
