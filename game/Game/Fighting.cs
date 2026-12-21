using System;
using System.Linq;
using BalticDrive.Items;
using Godot;

namespace Mist;

/// <summary>Hitting back: the left button swings the best thing in the backpack, or shoves with bare hands; Space shoves when one is
/// right in front of you; one that's down gets the boot.</summary>
public partial class Main
{
    /// <param name="Tires">The breath a blow takes, of 100.</param>
    /// <param name="Stagger">How long one that's hit reels (s): long enough for the next blow, or a slow weapon loses to bare hands.</param>
    /// <param name="Heavy">It drives back whoever stands beside the one it hits.</param>
    /// <param name="Of">The skill it belongs to.</param>
    /// <param name="Most">How many one swing can hit.</param>
    public sealed record Arm(string Id, Rule Damage, float Reach, string Clip, float Speed, float Tires, float Stagger = 0.55f, bool Heavy = false, int Most = 1, Skill Of = Skill.Brawling);

    /// <summary>The best first.</summary>
    private static readonly Arm[] Arms =
    {
        new("axe", Rules.Axe, 1.6f, "SwordOverhead", 0.9f, 9, 1.1f, true, 2, Skill.Axes), new("hammer", Rules.Hammer, 1.35f, "SwordOverhead", 1.2f, 6, 1, true, Of: Skill.Blunt), new("kitchen_knife", Rules.Knife, 1.2f, "FightCross", 0.9f, 3, Of: Skill.Blades),
        new("saucepan", Rules.Saucepan, 1.35f, "SwordSlash", 1.1f, 5, 0.95f, true, Of: Skill.Blunt), new("screwdriver", Rules.Screwdriver, 1.2f, "FightCross", 0.9f, 3, Of: Skill.Blades), new("scissors", Rules.Scissors, 1.15f, "FightCross", 0.9f, 2.5f, Of: Skill.Blades),
    };
    private static readonly Arm Hands = new("", Rules.ShoveHurts, 1.3f, "PunchRightMid", 1, 4, Most: 2), Boot = new("boot", Rules.BootHurts, 1.4f, "KickRightLow", 1, 4);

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
        float slow = 1 / (arm.Speed * (arm == Boot ? MathF.Sqrt(_stash.You.Legs) : 1) * _stash.You.Quick * _stash.You.Can.Pace(arm.Of));
        if (_feels) _stash.You.Swung(arm.Tires, arm.Of);
        _swing = (arm, length * slow * 0.9, length * slow * 0.5, false);
        _you.Busy = true; _sounds.Swing();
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
            {
                _sounds.Landed(i.GlobalPosition, s.With.Id, hands, s.With.Of is Skill.Blades or Skill.Axes);
                var can = _stash.You.Can;
                can.Learn(s.With.Of, hands ? 1.5f : 3); can.Learn(Skill.Strength, 0.6f); can.Learn(Skill.Fitness, 0.3f);
                if (i.Take(s.With.Damage * _stash.You.Might * can.Damage(s.With.Of), _you!.GlobalPosition, hands ? 4.2f : 2.6f, s.With.Stagger, _luck.NextDouble() < (hands ? Rules.ShoveFalls : Rules.BlowFalls) + 0.01f * can.Level(s.With.Of))) { _stash.You.Kills++; can.Learn(s.With.Of, 5); if (i.WasYou) _horde.Report(i, down: true); else _stash.Kill(i.Key); }
            }
            // (measured with --duels: without this and the longer stagger, a hammer against four was worse than bare hands)
            if (s.With.Heavy && hit.Count > 0 && Rules.Several.On)
                foreach (var next in _horde.InFront(s.With.Reach).Where(i => !hit.Contains(i) && i.Now != Infected.State.Down).Take(1)) next.Take(0, _you!.GlobalPosition, 2.6f, s.With.Stagger, false);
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
        bool behind = _you.Facing.Dot(((by.GlobalPosition - _you.GlobalPosition) with { Y = 0 }).Normalized()) < -0.3f;
        int wounds = _stash.You.Wounds.Count;
        if (_stash.You.Struck(_luck, behind, Mathf.Lerp(Rules.HitLeast, Rules.HitMost, _luck.NextSingle())) is { Length: > 0 } wound) Tell(wound);
        _sounds.Struck(_stash.You.Wounds.Count > wounds && _stash.You.Wounds[^1].At == Part.Head);
        _signs.Flash();
        if (_swing == null) _you.WithHands("HitTorsoFront");
    }
}
