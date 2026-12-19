using System;
using System.Collections.Generic;
using System.Linq;
using BadBuilding.Generation;
using BadBuilding.Interior;
using Godot;
using NVec2 = System.Numerics.Vector2;

namespace Mist;

/// <summary>
/// Real models for the furniture Tecton places (Props/Furniture). Tecton says what stands where and how big it is; this picks a
/// model, or puts a small set together (a desk and its chair, a row of kitchen cupboards), inside the same footprint. The same
/// piece always gets the same models, and a flat's chairs and kitchen match. Null: no model suits, Tecton's own shape stays.
/// There are no television sets: Tom doesn't like the pack's.
/// </summary>
public static class Furniture
{
    public sealed record Model(string Name, Mesh Mesh, Vector3 Size, Aabb Box);
    public readonly record struct Piece(string Model, Transform3D At);

    private static readonly Dictionary<string, Model> Models = new();

    /// <summary>A row of kitchen cupboards wider than this has a sink (m).</summary>
    public const float SinkFrom = 1.45f;

    /// <summary>--boxes: Tecton's plain shapes only, to compare looks and speed.</summary>
    public static bool Off;

    /// <summary>Loads the models, once, on the main thread. Afterwards workers only read their sizes.</summary>
    public static void Load()
    {
        if (Models.Count > 0) return;
        const string root = "res://Props/Furniture/";
        foreach (string category in DirAccess.GetDirectoriesAt(root))
            foreach (string file in ResourceLoader.ListDirectory(root + category).Where(f => f.EndsWith(".glb")))
            {
                var scene = GD.Load<PackedScene>($"{root}{category}/{file}").Instantiate<Node3D>();
                var mesh = scene.FindChildren("*", "MeshInstance3D", true, false).Append(scene).OfType<MeshInstance3D>().First().Mesh;
                scene.Free();
                string name = file[..^4];
                Models[name] = new Model(name, mesh, mesh.GetAabb().Size, mesh.GetAabb());
            }
    }

    public static Model Get(string name) => Models[name];
    public static Aabb Box(string name) => Models[name].Box;

    /// <summary>Works in the piece's own frame: across (0 the middle of its width), out (0 the wall, or the near edge), up.</summary>
    private sealed class Set
    {
        public readonly List<Piece> Pieces = new();
        public readonly float W, D;
        private readonly Vector3 _x, _z, _centre;

        public Set(FurnitureItem f, Frame frame)
        {
            // against a wall the piece faces into the room; a free one lies along the building's own axes, as Tecton draws it
            var facing = f.AgainstWall ? f.Facing : new NVec2(0, 1);
            bool alongU = MathF.Abs(facing.Y) > 0.5f;
            float u = f.Max.X - f.Min.X, v = f.Max.Y - f.Min.Y;
            (W, D) = alongU ? (u, v) : (v, u);
            var z = frame.AxisU * facing.X + frame.AxisV * facing.Y;
            _z = new Vector3(z.X, 0, z.Z).Normalized();
            _x = Vector3.Up.Cross(_z);
            var c = frame.P((f.Min.X + f.Max.X) / 2, f.Floor, (f.Min.Y + f.Max.Y) / 2);
            _centre = new Vector3(c.X, c.Y, c.Z);
        }

        /// <summary>A model with its middle at (across, out), turned by quarter turns, scaled.</summary>
        public void Put(string model, float across, float out_, float up = 0, float turn = 0, Vector3? scale = null)
        {
            var basis = new Basis(_x, Vector3.Up, _z) * new Basis(Vector3.Up, Mathf.DegToRad(turn)) * Basis.FromScale(scale ?? Vector3.One);
            Pieces.Add(new Piece(model, new Transform3D(basis, _centre + _x * across + _z * (out_ - D / 2) + Vector3.Up * up)));
        }

        /// <summary>One model with its back to the wall, filling the width and depth given. False if it would look squashed or blown up.</summary>
        public bool Fill(string model, float across, float w, float d, float h = 0, float near = 0, bool sideways = false)
        {
            var s = Models[model].Size;
            if (sideways) s = new Vector3(s.Z, s.Y, s.X);
            float sx = w / s.X, sz = d / s.Z, even = MathF.Min(sx, sz);
            if (even < 0.62f) return false;
            even = MathF.Min(even, 1.12f);
            sx = Math.Clamp(sx, even, even * 1.3f); sz = Math.Clamp(sz, even, even * 1.2f);
            float sy = h > 0 ? Math.Clamp(h / s.Y, even * 0.8f, even * 1.2f) : Math.Clamp(even, 0.9f, 1.05f);
            Put(model, across, near + (near > 0 ? d / 2 : s.Z * sz / 2), 0, sideways ? 90 : 0, sideways ? new Vector3(sz, sy, sx) : new Vector3(sx, sy, sz));
            return true;
        }
    }

    private static string Pick(ulong seed, params string[] of) => of[(int)(seed % (ulong)of.Length)];

    /// <summary>The models for a piece, in building space, or null to keep Tecton's shape. Safe on worker threads.</summary>
    public static List<Piece>? Arrange(FurnitureItem f, Frame frame, Room? room)
    {
        if (Off) return null;
        var s = new Set(f, frame);
        string where = room?.Kind ?? "";
        ulong own = Rng.Fnv1a(f.Id), home = Rng.Fnv1a(room?.Flat ?? f.Room);       // its own choice; one shared by a whole flat
        bool lived = room?.Flat != null || where is "living" or "bedroom" or "kitchen";
        bool tallShape = f.Shape.Positions.Count > 0 && f.Shape.Positions.Max(p => p.Y) - f.Floor > 1.3f;      // Tecton hangs something over it
        bool ok = f.Kind switch
        {
            "bed_double" => s.Fill("bed_double_upholstered", 0, s.W, s.D),
            "bed_single" => s.Fill(where == "bedroom" ? Pick(own, "bed_single_pine", "bed_single_pine", "bed_daybed_wood", "bed_bunk_pine_ladder") : "bed_single_pine", 0, s.W, s.D),
            "nightstand" => s.Fill("nightstand_two_drawer", 0, s.W, s.D),
            "wardrobe" => s.Fill(s.W > 1.65f ? "wardrobe_sliding_two_tone" : Pick(own, "wardrobe_classic_double_panel", "wardrobe_classic_double_panel", "wardrobe_open_hanging"), 0, s.W, s.D, f.Height),
            "sofa" => s.Fill(Pick(home, "sofa_three_seat", "sofa_three_seat", "futon_metal_frame"), 0, s.W, s.D),
            "armchair" => s.Fill("armchair_retro_wood_arms", 0, s.W, s.D),
            "tv_unit" => s.Fill(Pick(home, "living_media_console_asymmetric", "sideboard_midcentury"), 0, s.W, s.D),
            "coffee_table" => s.Fill("table_coffee_glass_style", 0, s.W, s.D, f.Height, sideways: s.D > s.W),
            "shoe_cabinet" => s.Fill(Pick(home, "dresser_four_drawer", "bookcase_cube_storage"), 0, s.W, s.D, f.Height),
            "bookshelf" => Bookshelf(),
            "shelves" => Row(Pick(own, where == "shop" ? new[] { "retail_wall_shelving", "retail_wire_shelving" } : new[] { "office_archive_shelving", "retail_wire_shelving" })),
            "locker" => Row("office_locker_bank"),
            "bench" => s.Fill("bench_plank_backless", 0, s.W, s.D, f.Height),
            "bath" => s.Fill("bath_tub_open_enamel", 0, s.W, s.D),
            "shower" => s.Fill("bath_shower_corner_open", 0, s.W, s.D),
            "toilet" => s.Fill("bath_toilet_cistern_oval", 0, s.W, s.D),
            "washer" => s.Fill("bath_washing_machine_front_load", 0, s.W, s.D),
            "fridge" => s.Fill(Pick(home, "fridge_freezer_top", "fridge_freezer_top", "fridge_retro_round"), 0, s.W, s.D),
            "basin" => Basin(),
            "desk" => Desk(),
            "dining_table" or "kitchen_table" => Table(),
            "counter" => Kitchen(),
            "workbench" => s.Fill("table_workshop_vise", 0, s.W, s.D, f.Height, sideways: s.D > s.W),
            "shop_shelf" => Aisle(),
            "shop_counter" => Row("retail_pastry_display"),
            "checkout" => s.Fill("retail_checkout_counter", 0, s.W, s.D, sideways: s.D > s.W),
            _ => false,
        };
        return ok && s.Pieces.Count > 0 ? s.Pieces : null;

        // the same thing side by side until the width is full
        bool Row(string model)
        {
            int n = Math.Max(1, (int)MathF.Round(s.W / Models[model].Size.X));
            for (int i = 0; i < n; i++) if (!s.Fill(model, (i + 0.5f) * s.W / n - s.W / 2, s.W / n, s.D, f.Height)) return false;
            return true;
        }

        bool Bookshelf()
        {
            if (lived) return s.Fill(Pick(own, "bookcase_tall_five_shelf", "bookcase_tall_five_shelf", "display_cabinet_tall_open", "bookcase_cube_storage"), 0, s.W, s.D);
            if (where == "classroom") return s.Fill(Pick(own, "bookcase_tall_five_shelf", "bookcase_cube_storage", "office_supply_cabinet"), 0, s.W, s.D);
            return Row(Pick(own, "office_archive_shelving", "office_archive_shelving", "bookcase_tall_five_shelf", "office_filing_tall"));
        }

        bool Basin()
        {
            if (!s.Fill(lived ? Pick(home, "bath_pedestal_sink", "bath_vanity_drawer_compact", "bath_vanity_shaker") : "bath_pedestal_sink", 0, s.W, s.D)) return false;
            if (tallShape) s.Put("bath_mirror_medicine_cabinet", 0, 0.1f, 1.25f, scale: new Vector3(0.9f, 0.9f, 0.8f));
            return true;
        }

        // Tecton keeps 0.6 m for the desk and the rest of the depth for its chair
        bool Desk()
        {
            if (s.D < 1.0f) return s.Fill("office_desk_computer", 0, s.W, s.D);
            bool school = where == "classroom";
            string desk = school ? "office_desk_computer" : lived ? Pick(own, "office_desk_drawer", "office_desk_computer") : Pick(home, "office_desk_drawer", "office_desk_computer");
            if (!s.Fill(desk, 0, s.W, 0.62f, f.Height)) return false;
            string chair = school ? "chair_molded_stackable" : lived ? Pick(own / 7, "chair_bent_plywood", "chair_spindle_back", "office_chair_swivel") : Pick(home / 7, "office_chair_swivel", "office_chair_swivel", "office_chair_visitor");
            Chair(chair, (own % 5 - 2f) * 0.04f, chair == "office_chair_swivel" ? 0.76f : 0.83f, 180, own);
            return true;
        }

        // chairs stand along both long sides, half a metre for each row
        bool Table()
        {
            float deep = s.D - 1.0f;
            if (deep < 0.5f) return false;
            bool low = f.Height < 0.65f, round = s.W < 1.0f || !low && s.W < 1.5f && home % 3 == 0;
            string table = round ? s.W < 1.0f ? "table_bistro_round" : "table_pedestal_round"
                : s.W > 2.1f ? "office_meeting_table" : s.W > 1.3f ? Pick(home, "table_farm_trestle", "table_dining_extended") : "table_kitchen_laminate";
            float w = round ? MathF.Min(s.W, deep + 0.15f) : s.W;
            if (!s.Fill(table, 0, w, round ? w : deep, f.Height, near: 0.5f - (round ? (w - deep) / 2 : 0), sideways: table == "office_meeting_table")) return false;
            string chair = where == "meeting" ? "office_chair_visitor" : where == "playroom" ? "chair_molded_stackable" : Pick(home / 5, "chair_spindle_back", "chair_country_ladderback", "chair_bent_plywood", "chair_folding_steel");
            int n = Math.Max(1, (int)(w / 0.68f));
            for (int i = 0; i < n; i++)
            {
                float at = ((i + 0.5f) / n - 0.5f) * w;
                Chair(chair, at, 0.27f, 0, own + (ulong)i, low ? 0.72f : 1);
                Chair(chair, at, s.D - 0.27f, 180, own / 3 + (ulong)i, low ? 0.72f : 1);
            }
            return true;
        }

        // nobody pushes a chair in quite straight
        void Chair(string model, float across, float out_, float turn, ulong seed, float size = 1) =>
            s.Put(model, across, out_, 0, turn + seed % 23 - 11f, Vector3.One * size);

        bool Kitchen()
        {
            var row = new List<string>();
            float used = 0;
            void Add(string m) { row.Add(m); used += Models[m].Size.X; }
            if (s.W > SinkFrom) Add("kitchen_sink_draining_counter");
            string stove = Pick(home, "range_gas_white", "range_gas_white", "range_electric_black");
            Add(stove);
            var more = home % 2 == 0 ? new[] { "kitchen_base_cabinet_double", "kitchen_drawers_counter", "kitchen_base_cabinet_narrow" }
                : new[] { "kitchen_drawers_counter", "kitchen_base_cabinet_double", "dishwasher_freestanding" };
            for (int i = 0; i < 9 && s.W - used > 0.36f; i++)
            {
                string m = more[i % more.Length];
                if (Models[m].Size.X > (s.W - used) * 1.2f) m = "kitchen_base_cabinet_narrow";
                Add(m);
            }
            if (home / 2 % 2 == 0) row.Reverse();
            float k = s.W / used, at = -s.W / 2;
            foreach (string m in row)
            {
                var size = Models[m].Size;
                float w = size.X * k, mid = at + w / 2;
                s.Put(m, mid, size.Z / 2, scale: new Vector3(k, 1, s.D / MathF.Max(s.D, size.Z)));
                if (tallShape && m == stove) s.Put("cooktop_hood_chimney", mid, 0.26f, 1.55f, scale: new Vector3(w / 0.8f, 1, 1));
                else if (tallShape && w > 0.45f && m != "kitchen_sink_draining_counter") s.Put("kitchen_wall_cabinet_pair", mid, 0.17f, 1.45f, scale: new Vector3(w / 0.83f, 1, 1));
                if (m == "kitchen_drawers_counter" && home % 5 < 2) s.Put(Pick(home, "microwave_dial_retro", "microwave_digital_flat"), mid, 0.28f, 0.91f);
                at += w;
            }
            return true;
        }

        // a shop's double shelf: gondolas end to end along its length
        bool Aisle()
        {
            bool deep = s.D > s.W;
            float length = deep ? s.D : s.W, across = deep ? s.W : s.D;
            var size = Models["retail_gondola_double"].Size;
            int n = Math.Max(1, (int)MathF.Round(length / size.X));
            var scale = new Vector3(length / n / size.X, 1, across / size.Z);
            for (int i = 0; i < n; i++)
            {
                float t = (i + 0.5f) * length / n;
                if (deep) s.Put("retail_gondola_double", 0, t, turn: 90, scale: scale);
                else s.Put("retail_gondola_double", t - length / 2, s.D / 2, scale: scale);
            }
            return true;
        }
    }
}
