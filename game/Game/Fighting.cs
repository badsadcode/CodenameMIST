using System;
using System.Linq;
using BalticDrive.Items;
using Godot;

namespace Mist;

/// <summary>Hitting back: the left button swings the best thing in the backpack, or shoves with bare hands; Space shoves when one is
/// right in front of you; one that's down gets the boot.</summary>
public partial class Main
{
    /// <param name="Most">How many one swing can hit.</param>
    public sealed record Arm(string Id, Rule Damage, float Reach, string Clip, float Speed, int Most = 1);

    /// <summary>The best first.</summary>
    private static readonly Arm[] Arms =
    {
        new("axe", Rules.Axe, 1.6f, "SwordOverhead", 0.9f, 2), new("hammer", Rules.Hammer, 1.35f, "SwordOverhead", 1.2f), new("kitchen_knife", Rules.Knife, 1.2f, "FightCross", 0.9f),
        new("saucepan", Rules.Saucepan, 1.35f, "SwordSlash", 1.1f), new("screwdriver", Rules.Screwdriver, 1.2f, "FightCross", 0.9f), new("scissors", Rules.Scissors, 1.15f, "FightCross", 0.9f),
    };
    private static readonly Arm Hands = new("", Rules.ShoveHurts, 1.3f, "PunchRightMid", 1, 2), Boot = new("boot", Rules.BootHurts, 1.4f, "KickRightLow", 1);

    private (Arm With, double Left, double At, bool Done)? _swing;
    private readonly Random _luck = new();

    private Arm BestArm => Arms.FirstOrDefault(a => _stash.Pack.Count(a.Id) > 0) ?? Hands;

    private void Strike(bool shove = false)
    {
        if (_you!.Frozen || _you.Down || _you.Climbing || _swing != null) return;
        StopUsing();
        var front = _horde.InFront(Boot.Reach);
        var arm = front.Count > 0 && front.All(i => i.Now == Infected.State.Down) ? Boot : shove ? Hands : BestArm;
        float length = arm == Boot ? _you.Act(arm.Clip) : _you.WithHands(arm.Clip);
        if (length <= 0) length = 1;
        _swing = (arm, length / arm.Speed * 0.9, length / arm.Speed * 0.5, false);
        _you.Busy = true;
    }

    private void Fight(double delta)
    {
        if (_swing is not { } s) return;
        s.Left -= delta;
        if (!s.Done && s.Left < s.At)
        {
            s.Done = true;
            bool hands = s.With == Hands;
            var hit = _horde.InFront(s.With.Reach).Where(i => (s.With == Boot) == (i.Now == Infected.State.Down)).Take(Rules.Several.On ? s.With.Most : 1).ToList();
            foreach (var i in hit)
                if (i.Take(s.With.Damage, _you!.GlobalPosition, hands ? 4.2f : 2.6f, _luck.NextDouble() < (hands ? Rules.ShoveFalls : Rules.BlowFalls))) _stash.Kill(i.Key);
            if (hit.Count > 0) _horde.Noise(_you!.GlobalPosition, hands ? 5 : 9);
        }
        _swing = s.Left > 0 && !_you!.Down ? s : null;
        if (_swing == null && _using == null) _you!.Busy = false;
    }

    /// <summary>One of them got hold of you.</summary>
    private void Caught(Infected by)
    {
        if (_you!.Down || _you.Climbing) return;
        StopUsing();
        _stash.You.Hit(Mathf.Lerp(Rules.HitLeast, Rules.HitMost, _luck.NextSingle()));
        _signs.Flash();
        if (_swing == null) _you.WithHands("HitTorsoFront");
    }
}
