using System;
using System.Collections.Generic;
using System.Linq;
using BalticDrive.Items;
using Godot;

namespace Mist;

/// <summary>Left of the backpack: your body, where it's hurt, and for each wound the thing you have that would help it most.</summary>
public sealed partial class PackScreen
{
    private const float Wide = 360, Row = 58;
    private static readonly Color Blood = new(0.92f, 0.26f, 0.2f), Sore = new(0.97f, 0.72f, 0.38f), Sick = new(0.72f, 0.85f, 0.36f);

    /// <summary>The figure from the front and from behind (UI/Body): a picture to each part, all laid over each other.</summary>
    private static string Picture(Part p) => "Body/" + p switch
    {
        Part.LeftArm => "left_arm", Part.RightArm => "right_arm", Part.LeftHand => "left_hand", Part.RightHand => "right_hand", Part.LeftLeg => "left_leg", Part.RightLeg => "right_leg",
        _ => p.ToString().ToLowerInvariant(),
    };

    private Rect2 WoundBox => new(PackBox.Position - new Vector2(Wide + 12, 0), new Vector2(Wide, MathF.Max(250, 84 + 170 + Math.Min(5, _stash.You.Wounds.Count) * Row)));
    /// <summary>The worst first.</summary>
    private List<Wound> Shown => _stash.You.Wounds.OrderByDescending(w => (w.Bleeds ? 10 : 0) + (w.Festers ? 5 : 0) + (w.Bandage == "" || w.BandageDirty ? 3 : 0) + (int)w.Kind + w.Open).Take(5).ToList();
    private Rect2 WoundRow(int i) => new(WoundBox.Position + new Vector2(12, 84 + 160 + i * Row), new Vector2(Wide - 24, Row - 6));
    private Rect2 CureButton(int i) => new(WoundRow(i).End - new Vector2(112, Row - 16), new Vector2(104, 32));

    /// <summary>The best thing you have for a wound: a dirty one is cleaned first, then bandaged.</summary>
    private (ItemStack With, string Says)? BestFor(Wound w)
    {
        foreach (var (id, says) in new[] { w.Dirt >= 0.35f ? ("disinfectant", "Clean") : ("", ""), w.Kind == Harm.Scratch ? ("plasters", "Plaster") : ("", ""), ("bandage", "Bandage"), ("makeshift_bandage", "Bandage"), ("rag", "Tie a rag"), ("medkit", "First aid"), ("plasters", "Plaster"), ("disinfectant", "Clean") })
            if (id != "" && Body.Fits(id, w) && _stash.Pack.Stacks.FirstOrDefault(s => s.Id == id) is { Id: not null } have) return (have, says);
        return null;
    }

    /// <summary>The button under the mouse.</summary>
    private (ItemStack With, Wound On)? Remedy()
    {
        var all = Shown;
        for (int i = 0; i < all.Count; i++) if (CureButton(i).HasPoint(_mouse) && BestFor(all[i]) is { } b) return (b.With, all[i]);
        return null;
    }

    /// <summary>The middle of a wound's button, for the self-test's mouse; null when there's nothing to press.</summary>
    public Vector2? ButtonFor(Wound w) { int i = Shown.IndexOf(w); return i < 0 || BestFor(w) == null ? null : CureButton(i).GetCenter(); }

    private void DrawWounds(Font font)
    {
        var you = _stash.You;
        Panel(WoundBox, "You", "", font);
        var at = WoundBox.Position + new Vector2(14, 66);
        DrawTextureRect(Art.Picture("Body/back_outline"), new Rect2(at + new Vector2(78, 0), new Vector2(80, 160)), false, new Color(0.5f, 0.58f, 0.5f, 0.6f));
        foreach (var part in Enum.GetValues<Part>())
        {
            var here = you.Wounds.Where(w => w.At == part).ToList();
            var c = here.Count == 0 ? new Color(0.42f, 0.5f, 0.43f) : here.Any(w => w.Bleeds) ? Blood : here.Any(w => w.Festers) ? Sick : here.Any(w => w.Bandage == "") ? Sore : new Color(0.86f, 0.84f, 0.76f);
            if (here.Any(w => w.Bleeds)) c.A = 0.7f + 0.3f * MathF.Sin(Time.GetTicksMsec() / 160f);
            DrawTextureRect(Art.Picture(Picture(part)), new Rect2(at + new Vector2(part == Part.Back ? 78 : 0, 0), new Vector2(80, 160)), false, c);
        }
        // how it all feels, beside the figure
        float y = 74;
        void Feel(string words, Color c) { if (words == "") return; DrawString(font, WoundBox.Position + new Vector2(184, y), words, HorizontalAlignment.Left, Wide - 194, 16, c); y += 23; }
        Feel(you.Bleeding ? "Bleeding" : "", Blood);
        Feel(Body.Hurting(you.Pain).Word, Sore);
        Feel(Body.Feverish(you.Fever).Word, Sick);
        Feel(you.Painless > 0 ? "The painkillers help" : "", Paper);
        Feel(you.Afraid.Word, Sore);
        Feel(you.Winded.Word, Paper);
        Feel(you.Drowsy.Word, Paper);
        Feel(you.Chilled.Word != "" ? you.Chilled.Word : you.Heated.Word, Paper);
        Feel(you.Legs < 0.9f ? "Hard to walk" : "", Paper);
        Feel(you.Arms < 0.9f ? "Clumsy hands" : "", Paper);
        if (y == 74) Feel("You feel fine", Paper);
        var all = Shown;
        for (int i = 0; i < all.Count; i++)
        {
            var w = all[i]; var r = WoundRow(i);
            this.Frame("slot", r);
            string name = Wound.Name(w.At);
            DrawString(font, r.Position + new Vector2(10, 21), $"{Cap(name)}: {w.Name()}", HorizontalAlignment.Left, r.Size.X - 130, 15, Paper);
            DrawString(font, r.Position + new Vector2(10, 41), Cap(w.Looks()), HorizontalAlignment.Left, r.Size.X - 130, 14, w.Bleeds ? Blood : w.Festers ? Sick : w.Bandage == "" || w.BandageDirty ? Sore : new Color(Paper, 0.7f));
            if (BestFor(w) is not { } cure) continue;
            var b = CureButton(i); bool over = b.HasPoint(_mouse);
            this.Frame(over ? _down ? "button_down" : "button_over" : "button", b);
            DrawString(font, b.Position + new Vector2(0, 21), cure.Says, HorizontalAlignment.Center, b.Size.X, 14, over ? Accent : Paper);
        }
        if (you.Wounds.Count > all.Count) DrawString(font, WoundBox.End - new Vector2(Wide - 14, -18), $"and {you.Wounds.Count - all.Count} more", HorizontalAlignment.Left, -1, 14, Paper);
    }
}
