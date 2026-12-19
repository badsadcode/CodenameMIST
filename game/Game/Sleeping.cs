using System;
using Godot;

namespace Mist;

/// <summary>Sleeping (Z by a bed or a sofa): the night goes by in a few seconds, and everything else in you goes on as in a real one.
/// Anybody after you wakes you, and so does any key.</summary>
public partial class Main
{
    /// <summary>How long a whole night takes on the screen (s).</summary>
    private const float NightOnScreen = 12;
    private bool _asleep, _torchWas;
    private float _healthWas;

    private (string Name, Vector3 At)? Bed()
    {
        if (!Rules.SleepNeeded.On || _stash.You.Rest > 80 || _you!.Frozen || _you.Down) return null;
        if (_rooms.Fixture(_you.GlobalPosition, f => f.Kind is "bed_double" or "bed_single") is { } bed) return ("in the bed", bed.At);
        return _rooms.Fixture(_you.GlobalPosition, f => f.Kind == "sofa") is { } sofa ? ("on the sofa", sofa.At) : null;
    }

    private void LieDown()
    {
        if (_asleep || _you!.Down || _you.Climbing || _rooms.Here == null) return;
        if (Bed() is null) { if (_stash.You.Rest > 80 && _rooms.Fixture(_you.GlobalPosition, f => f.Kind is "bed_double" or "bed_single" or "sofa") != null) Tell("You're not tired."); return; }
        if (_horde.Hunted(25)) { Tell("Not with them after you."); return; }
        if (_stash.You.Bleeding) { Tell("Not while you're bleeding."); return; }
        StopUsing(); _pack.Hide();
        _asleep = true; _healthWas = _stash.You.Health; _torchWas = _you.TorchOn; _you.TorchOn = false;
    }

    private void WakeUp(string why)
    {
        if (!_asleep) return;
        _asleep = false; _you!.TorchOn = _torchWas;
        _signs.Asleep = null;
        Tell(why);
        _stash.Save();
    }

    /// <summary>The night, faster. Returns false when you're awake.</summary>
    private bool Night(double delta)
    {
        if (!_asleep) return false;
        var b = _stash.You;
        float pass = (float)Math.Min(delta, 0.1) * Rules.NightMinutes * 60 / NightOnScreen;
        BalticDrive.Core.WorldClock.Tick(pass);
        b.Tick(pass, 0.6f);
        b.Feel(pass, new Around(0, false, true, false, 0, 0), asleep: true);
        _signs.Asleep = b.Rest;
        if (b.Dead) { _asleep = false; _you!.TorchOn = _torchWas; _signs.Asleep = null; }
        else if (_horde.Hunted(20)) WakeUp("Something woke you.");
        else if (b.Rest >= 100) WakeUp("You slept well.");
        else if (b.Water <= 4) WakeUp("Your dry throat woke you.");
        else if (b.Food <= 4) WakeUp("Your empty stomach woke you.");
        else if (b.Bleeding || b.Health < _healthWas - 20) WakeUp("You wake up feeling worse.");
        return true;
    }
}
