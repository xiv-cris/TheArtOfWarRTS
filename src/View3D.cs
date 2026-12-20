// Optional 3D view of the same war. It only draws: the rules know nothing about it.
//  - the ground is a height-mapped mesh wearing the 2D map drawing as its texture
//  - trees, houses, the bridge and soldiers are small low-poly meshes
//  - Pick() and Project() convert between screen and map tiles, so all mouse
//    controls are shared with the 2D view
// One world unit = one map tile. World X = map x, world Z = map y.
using System;
using System.Collections.Generic;
using Godot;

namespace ArtOfWar
{
    /// Merges coloured primitive shapes into one mesh.
    public class MeshKit
    {
        readonly List<Vector3> v = new(), n = new(); readonly List<Color> c = new(); readonly List<int> idx = new();
        public MeshKit Add(PrimitiveMesh m, Transform3D t, Color col)
        {
            var a = m.GetMeshArrays(); int b = v.Count;
            foreach (var p in a[(int)Mesh.ArrayType.Vertex].AsVector3Array()) { v.Add(t * p); c.Add(col); }
            foreach (var q in a[(int)Mesh.ArrayType.Normal].AsVector3Array()) n.Add((t.Basis * q).Normalized());
            foreach (int i in a[(int)Mesh.ArrayType.Index].AsInt32Array()) idx.Add(b + i);
            return this;
        }
        public MeshKit Box(Vector3 size, Vector3 at, Color col, float rotY = 0, float rotZ = 0)
            => Add(new BoxMesh { Size = size }, new Transform3D(Basis.FromEuler(new Vector3(0, rotY, rotZ)), at), col);
        public MeshKit Cone(float r, float h, Vector3 baseAt, Color col, int sides = 6, float rotY = 0, float top = 0)
            => Add(new CylinderMesh { TopRadius = top, BottomRadius = r, Height = h, RadialSegments = sides, Rings = 1 }, new Transform3D(new Basis(Vector3.Up, rotY), baseAt + Vector3.Up * h / 2), col);
        public MeshKit Ball(float r, Vector3 at, Color col)
            => Add(new SphereMesh { Radius = r, Height = r * 2, RadialSegments = 6, Rings = 3 }, new Transform3D(Basis.Identity, at), col);
        public ArrayMesh Build(Material mat)
        {
            var a = new Godot.Collections.Array(); a.Resize((int)Mesh.ArrayType.Max);
            a[(int)Mesh.ArrayType.Vertex] = v.ToArray(); a[(int)Mesh.ArrayType.Normal] = n.ToArray();
            a[(int)Mesh.ArrayType.Color] = c.ToArray(); a[(int)Mesh.ArrayType.Index] = idx.ToArray();
            var m = new ArrayMesh(); m.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, a); m.SurfaceSetMaterial(0, mat);
            return m;
        }
    }

    public partial class View3D : Node3D
    {
        const int N = 4;                                   // height samples per tile
        const int GW = Data.W * N + 1, GH = Data.H * N + 1;
        static float[] heights;
        Camera3D cam; SubViewport drape; WorldLayer drapeWorld;
        ShaderMaterial solid;
        Vector2 focus; float dist = 50, yaw, pitch;
        public float Dist => dist;

        // Blends the fog of war over everything, by world position.
        const string ShaderCode = @"
shader_type spatial;
uniform sampler2D fog : filter_linear, repeat_disable;
uniform sampler2D ground : filter_linear, repeat_disable;
uniform bool use_ground = false;
varying vec3 wp;
void vertex() { wp = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz; }
void fragment() {
    vec2 uv = wp.xz / vec2(60.0, 40.0);
    vec3 c = use_ground ? texture(ground, uv).rgb : COLOR.rgb;
    c = mix(c, vec3(0.157, 0.125, 0.094), texture(fog, uv).a);
    ALBEDO = c;   // colours are already display colours in this renderer
    ROUGHNESS = 1.0; SPECULAR = 0.0;
}";

        // ---------------- ground height ----------------
        static float TileHeight(int x, int y) => (Tile)Sim.Map.Tiles[Math.Clamp(y, 0, Data.H - 1) * Data.W + Math.Clamp(x, 0, Data.W - 1)] switch
        {
            Tile.Hills => 0.95f, Tile.Mountain => 1.6f, Tile.River => -0.4f, Tile.Marsh => -0.06f, _ => 0f
        };
        static void BuildHeights()
        {
            if (heights != null) return;
            heights = new float[GW * GH];
            for (int j = 0; j < GH; j++)
                for (int i = 0; i < GW; i++)
                {
                    float x = i / (float)N, y = j / (float)N, sum = 0;
                    for (int a = -2; a <= 2; a++) for (int b = -2; b <= 2; b++) sum += TileHeight(Mathf.FloorToInt(x + a * 0.36f), Mathf.FloorToInt(y + b * 0.36f));
                    float h = sum / 25;
                    if (h > 0.2f) h += ((float)GameMap.Hash(i, j, 5) - 0.5f) * 0.16f * h;
                    float edge = Mathf.Min(Mathf.Min(x, Data.W - x), Mathf.Min(y, Data.H - y));
                    if (h > 0) h *= Mathf.Clamp(edge / 1.2f, 0, 1);
                    heights[j * GW + i] = h;
                }
        }
        static float GroundH(float x, float y)
        {
            float gx = Mathf.Clamp(x * N, 0, GW - 1.001f), gy = Mathf.Clamp(y * N, 0, GH - 1.001f);
            int i = (int)gx, j = (int)gy; float fx = gx - i, fy = gy - j;
            return Mathf.Lerp(Mathf.Lerp(heights[j * GW + i], heights[j * GW + i + 1], fx), Mathf.Lerp(heights[(j + 1) * GW + i], heights[(j + 1) * GW + i + 1], fx), fy);
        }
        static float StandH(float x, float y) => Sim.Map.TileAt(x, y) == Tile.Bridge ? 0.12f : GroundH(x, y);
        static Vector3 On(double x, double y, float up = 0) => new Vector3((float)x, StandH((float)x, (float)y) + up, (float)y);

        // ---------------- setup ----------------
        public void Setup(Texture2D fogTex)
        {
            BuildHeights(); BuildSoldierMeshes();
            var shader = new Shader { Code = ShaderCode };
            solid.Shader = shader; solid.SetShaderParameter("fog", fogTex);

            // the 2D map, drawn to a texture without the unit counters
            drape = new SubViewport { Size = new Vector2I(Data.W * 48, Data.H * 48), Disable3D = true, RenderTargetUpdateMode = SubViewport.UpdateMode.Disabled, GuiDisableInput = true };
            AddChild(drape);
            var paper = new Node2D { Scale = new Vector2(2, 2) }; drape.AddChild(paper);
            paper.AddChild(new TerrainLayer { Part = LayerPart.Ground });
            drapeWorld = new WorldLayer { Part = LayerPart.Ground }; paper.AddChild(drapeWorld);

            var gm = new ShaderMaterial { Shader = shader };
            gm.SetShaderParameter("fog", fogTex); gm.SetShaderParameter("ground", drape.GetTexture()); gm.SetShaderParameter("use_ground", true);
            AddChild(new MeshInstance3D { Mesh = GroundMesh(gm) });
            AddChild(new MeshInstance3D { Mesh = Scenery() });
            AddChild(Trees());

            AddChild(new DirectionalLight3D { RotationDegrees = new Vector3(-48, -38, 0), LightEnergy = 0.5f, LightColor = new Color(1f, 0.96f, 0.86f), ShadowEnabled = true, DirectionalShadowMaxDistance = 110, ShadowOpacity = 0.6f });
            AddChild(new WorldEnvironment
            {
                Environment = new Godot.Environment
                {
                    BackgroundMode = Godot.Environment.BGMode.Color, BackgroundColor = Ink.C(0x3a3128),
                    AmbientLightSource = Godot.Environment.AmbientSource.Color, AmbientLightColor = new Color(0.9f, 0.93f, 1f), AmbientLightEnergy = 0.36f
                }
            });
            cam = new Camera3D { Fov = 38, Near = 0.2f, Far = 250 }; AddChild(cam); cam.MakeCurrent();
            Fit(); SetActive(false);
        }

        public void SetActive(bool on)
        {
            Visible = on; SetProcess(on);
            drape.RenderTargetUpdateMode = on ? SubViewport.UpdateMode.Always : SubViewport.UpdateMode.Disabled;
        }

        static ArrayMesh GroundMesh(Material mat)
        {
            var v = new Vector3[GW * GH]; var n = new Vector3[GW * GH]; var idx = new int[(GW - 1) * (GH - 1) * 6];
            float H(int i, int j) => heights[Math.Clamp(j, 0, GH - 1) * GW + Math.Clamp(i, 0, GW - 1)];
            int k = 0;
            for (int j = 0; j < GH; j++)
                for (int i = 0; i < GW; i++)
                {
                    int p = j * GW + i;
                    v[p] = new Vector3(i / (float)N, H(i, j), j / (float)N);
                    n[p] = new Vector3((H(i - 1, j) - H(i + 1, j)) * N / 2, 1, (H(i, j - 1) - H(i, j + 1)) * N / 2).Normalized();
                    if (i == GW - 1 || j == GH - 1) continue;
                    idx[k++] = p; idx[k++] = p + 1; idx[k++] = p + GW;
                    idx[k++] = p + 1; idx[k++] = p + GW + 1; idx[k++] = p + GW;
                }
            var a = new Godot.Collections.Array(); a.Resize((int)Mesh.ArrayType.Max);
            a[(int)Mesh.ArrayType.Vertex] = v; a[(int)Mesh.ArrayType.Normal] = n; a[(int)Mesh.ArrayType.Index] = idx;
            var m = new ArrayMesh(); m.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, a); m.SurfaceSetMaterial(0, mat);
            return m;
        }

        ArrayMesh Scenery()
        {
            var k = new MeshKit(); var map = Sim.Map;
            Color wood = Ink.C(0x7f5d3a), dark = Ink.C(0x4e3822), red = Ink.C(0x8b1e1e), wall = Ink.C(0xb79a72), roof = Ink.C(0x5b3f2a), rock = Ink.C(0x857c6f), snow = Ink.C(0xeee8dc);
            k.Box(new Vector3(Data.W + 1, 1, Data.H + 1), new Vector3(Data.W / 2f, -1.05f, Data.H / 2f), dark);    // table edge
            for (int y = 0; y < Data.H; y++)
                for (int x = 0; x < Data.W; x++)
                {
                    float h0 = (float)GameMap.Hash(x, y), h1 = (float)GameMap.Hash(y, x, 3);
                    switch ((Tile)map.Tiles[y * Data.W + x])
                    {
                        case Tile.Mountain:
                            {
                                var at = On(x + 0.3 + h0 * 0.4, y + 0.3 + h1 * 0.4, -0.5f); float hh = 1.3f + h0 * 1.1f;
                                k.Cone(0.75f, hh, at, rock, 5, h1 * 6); k.Cone(0.75f * 0.28f, hh * 0.28f + 0.02f, at + Vector3.Up * hh * 0.73f, snow, 5, h1 * 6);
                                break;
                            }
                        case Tile.Town:
                            for (int i = 0; i < 2; i++)
                            {
                                var at = On(x + 0.25 + GameMap.Hash(x, y, i) * 0.5, y + 0.2 + i * 0.5); float r = (float)GameMap.Hash(y, x, i) * 0.6f;
                                k.Box(new Vector3(0.34f, 0.26f, 0.28f), at + Vector3.Up * 0.13f, wall, r);
                                k.Cone(0.31f, 0.2f, at + Vector3.Up * 0.26f, roof, 4, r + Mathf.Pi / 4);
                            }
                            break;
                        case Tile.Shrine:
                            {
                                var at = On(x + 0.5, y + 0.5);
                                k.Box(new Vector3(0.09f, 1, 0.09f), at + new Vector3(-0.35f, 0.5f, 0), red); k.Box(new Vector3(0.09f, 1, 0.09f), at + new Vector3(0.35f, 0.5f, 0), red);
                                k.Box(new Vector3(1.15f, 0.1f, 0.16f), at + new Vector3(0, 1.02f, 0), red); k.Box(new Vector3(0.9f, 0.07f, 0.1f), at + new Vector3(0, 0.8f, 0), red);
                                break;
                            }
                        case Tile.Bridge:
                            k.Box(new Vector3(1.15f, 0.08f, 0.7f), new Vector3(x + 0.5f, 0.07f, y + 0.5f), wood);
                            foreach (float s in new[] { -0.36f, 0.36f })
                            {
                                k.Box(new Vector3(1.15f, 0.05f, 0.05f), new Vector3(x + 0.5f, 0.3f, y + 0.5f + s), dark);
                                for (int i = 0; i < 3; i++) k.Box(new Vector3(0.05f, 0.6f, 0.05f), new Vector3(x + 0.1f + i * 0.4f, 0.02f, y + 0.5f + s), dark);
                            }
                            break;
                    }
                }
            // walls of the enemy capital
            foreach (float d in new[] { 0f, 3f })
            {
                k.Box(new Vector3(0.12f, 0.4f, 3.1f), new Vector3(53 + d, 0.2f, 13.5f), rock);
                k.Box(new Vector3(3.1f, 0.4f, 0.12f), new Vector3(54.5f, 0.2f, 12 + d), rock);
                foreach (float e in new[] { 0f, 3f }) k.Box(new Vector3(0.3f, 0.65f, 0.3f), new Vector3(53 + d, 0.32f, 12 + e), rock);
            }
            return k.Build(solid);
        }

        MultiMeshInstance3D Trees()
        {
            var tree = new MeshKit().Cone(0.05f, 0.25f, Vector3.Zero, Ink.C(0x4a3826), 5, 0, 0.04f)
                .Cone(0.27f, 0.45f, Vector3.Up * 0.16f, Ink.C(0x4d6b42), 7).Cone(0.2f, 0.42f, Vector3.Up * 0.4f, Ink.C(0x5c7a4e), 7).Build(solid);
            var t = new List<Transform3D>();
            for (int y = 0; y < Data.H; y++)
                for (int x = 0; x < Data.W; x++)
                {
                    if ((Tile)Sim.Map.Tiles[y * Data.W + x] != Tile.Forest) continue;
                    for (int i = 0; i < 4; i++)
                    {
                        float s = 0.75f + (float)GameMap.Hash(x, i, y) * 0.6f;
                        t.Add(new Transform3D(new Basis(Vector3.Up, i * 1.7f).Scaled(Vector3.One * s), On(x + 0.1 + GameMap.Hash(x, y, i) * 0.8, y + 0.1 + GameMap.Hash(y, x, i + 3) * 0.8)));
                    }
                }
            var mm = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, Mesh = tree, InstanceCount = t.Count };
            for (int i = 0; i < t.Count; i++) mm.SetInstanceTransform(i, t[i]);
            return new MultiMeshInstance3D { Multimesh = mm };
        }

        // ---------------- soldiers ----------------
        class Squad { public MultiMeshInstance3D Men; public MeshInstance3D Flag; public Vector2 At; public float Face; }
        readonly Dictionary<int, Squad> squads = new();
        readonly Dictionary<string, ArrayMesh> meshes = new();
        readonly Dictionary<int, (MeshInstance3D Node, int Side)> props = new();   // depots and decoy camps
        static readonly Dictionary<string, int> Men = new() { ["spear"] = 30, ["archer"] = 20, ["cavalry"] = 12, ["scout"] = 3, ["general"] = 6 };

        // Models face +X.
        void BuildSoldierMeshes()
        {
            solid = new ShaderMaterial();
            Color skin = Ink.C(0xd9b48c), wood = Ink.C(0x6b4e30), steel = Ink.C(0xd8d8d0), horse = Ink.C(0x6a4a33), mane = Ink.C(0x35251a), hat = Ink.C(0x3a332c), roof = Ink.C(0x5b3f2a), wall = Ink.C(0xcdb68c);
            for (int side = 0; side < 2; side++)
            {
                var cloth = side == 0 ? Ink.C(0x3f78b3) : Ink.C(0xc0403a);
                MeshKit Man(MeshKit k, float up)
                    => k.Cone(0.075f, 0.24f, Vector3.Up * up, cloth, 6, 0, 0.045f).Ball(0.05f, Vector3.Up * (up + 0.28f), skin).Cone(0.065f, 0.05f, Vector3.Up * (up + 0.305f), hat, 6);
                MeshKit Rider()
                {
                    var k = new MeshKit().Box(new Vector3(0.34f, 0.13f, 0.12f), new Vector3(0, 0.21f, 0), horse).Box(new Vector3(0.1f, 0.2f, 0.08f), new Vector3(0.19f, 0.32f, 0), mane, 0, -0.5f);
                    foreach (float x in new[] { -0.13f, 0.13f }) foreach (float z in new[] { -0.04f, 0.04f }) k.Box(new Vector3(0.035f, 0.17f, 0.035f), new Vector3(x, 0.08f, z), mane);
                    return Man(k, 0.25f);
                }
                meshes["spear" + side] = Man(new MeshKit(), 0).Box(new Vector3(0.018f, 0.55f, 0.018f), new Vector3(0.07f, 0.28f, 0.06f), wood).Cone(0.025f, 0.08f, new Vector3(0.07f, 0.55f, 0.06f), steel, 4).Build(solid);
                meshes["archer" + side] = Man(new MeshKit(), 0).Box(new Vector3(0.018f, 0.17f, 0.018f), new Vector3(0.1f, 0.25f, 0.05f), wood, 0, 0.35f).Box(new Vector3(0.018f, 0.17f, 0.018f), new Vector3(0.1f, 0.1f, 0.05f), wood, 0, -0.35f).Build(solid);
                meshes["cavalry" + side] = Rider().Box(new Vector3(0.5f, 0.018f, 0.018f), new Vector3(0.14f, 0.4f, 0.07f), wood).Build(solid);
                meshes["scout" + side] = Rider().Build(solid);
                meshes["general" + side] = Rider().Build(solid);
                meshes["flag" + side] = new MeshKit().Box(new Vector3(0.025f, 0.85f, 0.025f), new Vector3(0, 0.42f, 0), wood).Box(new Vector3(0.015f, 0.2f, 0.3f), new Vector3(0, 0.74f, 0.16f), cloth).Build(solid);
                meshes["depot" + side] = new MeshKit().Box(new Vector3(0.8f, 0.45f, 0.6f), new Vector3(0, 0.22f, 0), wall).Cone(0.68f, 0.35f, Vector3.Up * 0.45f, cloth, 4, Mathf.Pi / 4).Build(solid);
                var camp = new MeshKit();
                for (int i = 0; i < 5; i++) camp.Cone(0.22f, 0.3f, new Vector3((i % 3 - 1) * 0.5f, 0, (i / 3 - 0.5f) * 0.55f), cloth, 4, i);
                meshes["camp" + side] = camp.Build(solid);
            }
        }

        public override void _Process(double delta)
        {
            var S = G.S; if (S == null) return;
            drapeWorld.QueueRedraw();
            float time = Godot.Time.GetTicksMsec() / 1000f, ease = 1 - Mathf.Exp(-(float)delta * 10);
            var alive = new HashSet<int>();
            foreach (var u in S.Units)
            {
                if (!WorldLayer.Seen(S, u)) continue;
                alive.Add(u.Id);
                var p = new Vector2((float)u.X, (float)u.Y);
                if (!squads.TryGetValue(u.Id, out var q))
                {
                    q = new Squad { At = p, Face = (float)u.Facing };
                    q.Men = new MultiMeshInstance3D
                    {
                        Multimesh = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, Mesh = meshes[u.Type + u.Side], InstanceCount = Men[u.Type] },
                        CustomAabb = new Aabb(new Vector3(0, -2, 0), new Vector3(Data.W, 8, Data.H))
                    };
                    q.Flag = new MeshInstance3D { Mesh = meshes["flag" + u.Side] };
                    AddChild(q.Men); AddChild(q.Flag); squads[u.Id] = q;
                }
                q.At = (p - q.At).Length() > 3 ? p : q.At.Lerp(p, ease);
                q.Face = Mathf.LerpAngle(q.Face, (float)u.Facing, ease * 0.5f);
                Place(u, q, time);
            }
            foreach (var id in new List<int>(squads.Keys))
                if (!alive.Contains(id)) { squads[id].Men.QueueFree(); squads[id].Flag.QueueFree(); squads.Remove(id); }

            alive.Clear();
            foreach (var d in S.Depots) if (WorldLayer.DepotKnown(S, d)) { alive.Add(d.Id); Prop(d.Id, d.Side, "depot", On(d.X, d.Y)); }
            foreach (var d in S.Decoys) if (WorldLayer.DecoyShown(S, d) && !d.Exposed) { alive.Add(d.Id); Prop(d.Id, d.Side, "camp", On(d.X, d.Y)); }
            foreach (var id in new List<int>(props.Keys)) if (!alive.Contains(id)) { props[id].Node.QueueFree(); props.Remove(id); }
        }

        void Prop(int id, int side, string kind, Vector3 at)
        {
            if (!props.TryGetValue(id, out var p)) { p = (new MeshInstance3D(), -1); AddChild(p.Node); }
            if (p.Side != side) { p.Node.Mesh = meshes[kind + side]; p.Side = side; }
            p.Node.Position = at; props[id] = p;
        }

        static void Place(Unit u, Squad q, float time)
        {
            int total = Men[u.Type]; double str = u.Fake ? 1 : u.Str / u.MaxStr;
            int n = Math.Clamp((int)Math.Ceiling(str * total), 1, total), files = total >= 20 ? 6 : total >= 12 ? 4 : 3, ranks = (total + files - 1) / files;
            bool run = u.Status == "routing" || u.Feigning, horse = u.Type is "cavalry" or "scout" or "general";
            float gap = horse ? 0.3f : 0.2f, spread = run ? 1.7f : 1f;
            var fwd = new Vector2(Mathf.Cos(q.Face), Mathf.Sin(q.Face)); var side = new Vector2(-fwd.Y, fwd.X);
            var mm = q.Men.Multimesh; mm.VisibleInstanceCount = n;
            for (int i = 0; i < n; i++)
            {
                float jx = (float)GameMap.Hash(i, u.Id, 1) - 0.5f, jy = (float)GameMap.Hash(i, u.Id, 2) - 0.5f, jit = run ? 0.4f : 0.05f;
                var o = fwd * (((ranks - 1) / 2f - i / files) * gap * 1.15f * spread + jx * jit) + side * ((i % files - (files - 1) / 2f) * gap * spread + jy * jit);
                if (u.Engaged) o += fwd * Mathf.Max(0, Mathf.Sin(time * 9 + i * 2.3f)) * 0.07f;
                float bob = (u.Moving && G.S.Phase == "play" && !G.Paused) ? Mathf.Abs(Mathf.Sin(time * (horse ? 9 : 7) + i)) * 0.045f : 0;
                var w = q.At + o;
                mm.SetInstanceTransform(i, new Transform3D(new Basis(Vector3.Up, -q.Face + (run ? jx : 0)), On(w.X, w.Y, bob)));
            }
            q.Flag.Transform = new Transform3D(new Basis(Vector3.Up, -q.Face).Scaled(Vector3.One * (u.Type == "general" ? 1.5f : 1f)), On(q.At.X, q.At.Y));
        }

        // Where the floating counter of a unit sits on screen.
        public Vector2 TagPos(Unit u)
        {
            var p = squads.TryGetValue(u.Id, out var q) ? q.At : new Vector2((float)u.X, (float)u.Y);
            return Project(On(p.X, p.Y, u.Type == "general" ? 1.6f : 1.15f));
        }

        // ---------------- camera ----------------
        public void Fit()
        {
            yaw = 0; pitch = Mathf.DegToRad(62); focus = new Vector2(Data.W / 2f, Data.H / 2f + 0.8f);
            dist = MaxDist() * 0.86f; Apply();
        }
        float MaxDist()
        {
            var vs = GetViewport().GetVisibleRect().Size; float t = Mathf.Tan(Mathf.DegToRad(19)), asp = vs.Y > 1 ? vs.X / vs.Y : 1.4f;
            return Mathf.Max(36 / (t * asp), 19 / t) + 3;
        }
        void Apply()
        {
            focus = focus.Clamp(Vector2.Zero, new Vector2(Data.W, Data.H));
            dist = Mathf.Clamp(dist, 7, MaxDist()); pitch = Mathf.Clamp(pitch, 0.35f, 1.5f);
            var dir = new Vector3(Mathf.Sin(yaw) * Mathf.Cos(pitch), Mathf.Sin(pitch), Mathf.Cos(yaw) * Mathf.Cos(pitch));
            var f = new Vector3(focus.X, 0, focus.Y);
            cam.Position = f + dir * dist; cam.LookAt(f, Vector3.Up);
        }
        public void CenterOn(double x, double y) { focus = new Vector2((float)x, (float)y); Apply(); }
        public void PanBy(Vector2 d, float dt) { focus += d.Rotated(-yaw) * dist * 0.6f * dt; Apply(); }
        public void Turn(Vector2 px) { yaw -= px.X * 0.005f; pitch += px.Y * 0.004f; Apply(); }
        /// Moves the camera so that map point `anchor` is under the cursor.
        public void DragTo(Vector2 anchor, Vector2 screen) { focus += anchor - Flat(screen); Apply(); }
        public void Zoom(float f, Vector2 screen) { var a = Flat(screen); dist *= f; Apply(); DragTo(a, screen); }

        public Vector2 Flat(Vector2 screen)
        {
            var o = cam.ProjectRayOrigin(screen); var d = cam.ProjectRayNormal(screen);
            float t = d.Y < -0.02f ? -o.Y / d.Y : 200; var p = o + d * Mathf.Min(t, 200);
            return new Vector2(p.X, p.Z);
        }
        /// Screen position to map tiles, following the ray down to the hills.
        public Vector2 Pick(Vector2 screen)
        {
            var o = cam.ProjectRayOrigin(screen); var d = cam.ProjectRayNormal(screen);
            if (d.Y > -0.02f) return Flat(screen);
            float t = Mathf.Max(0, (2.5f - o.Y) / d.Y), end = (-0.6f - o.Y) / d.Y;
            for (; t < end; t += 0.1f) { var p = o + d * t; if (p.Y <= StandH(p.X, p.Z)) return new Vector2(p.X, p.Z); }
            return Flat(screen);
        }
        Vector2 Project(Vector3 p) => cam.IsPositionBehind(p) ? new Vector2(-9999, -9999) : cam.UnprojectPosition(p);
        public Vector2 ToScreen(double x, double y) => Project(On(x, y));
    }
}
