using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using Godot;
using GodotKit;
using PryingEyes.Deserto;

namespace DesertPrototype
{
    /// <summary>
    /// The frame probe (-perfsplit [players]): straight into split screen (alone with 1), full screen, no vertical sync
    /// and no cap, every player turning slowly on the spot and none of them hurt; after a warm-up it measures the frames
    /// for a while, prints a report (lines that start with PERF) and quits. -perfseconds N measures for N seconds,
    /// -perfwarmup N waits N seconds first, -perfout FILE writes the report as JSON too, -perfplace island|sand|open|sky|guns
    /// chooses where the players stand (guns: hanging in the air before a gun of the sky, and on its deck; open: on the sand
    /// away from holy ground), -perfspawn KIND[,awake][,still][,side][,METRES] puts one of a kind of enemy before each of
    /// them, to look at it (still: held where it was put; side: turned across the view), -perffire S has them all pull the
    /// trigger from S seconds on, -perfwindowed keeps the window as it is, -perfshot FILE saves the last frame, -perfcensus
    /// counts what is drawn by name, -perfoff a,b,... leaves parts of the picture out, and -perfmsaa, -perfshadowscale and
    /// -perfssao try other picture settings. It is an automated run: the saves are the test ones and the settings file
    /// is not read.
    /// </summary>
    public partial class DesertBootstrap
    {
        private int _perfSeats;
        private float _perfSeconds = 12f, _perfWarmup = 10f;
        private string _perfOut = "", _perfPlace = "island";
        // -perfplace guns: where each player is held in the air, if it is
        private Vector3?[] _perfHold = Array.Empty<Vector3?>();
        // ... and the picture is taken this long after the gun's first shot (-perfshotafter S), not at the end of the warm-up
        private float _perfShotAfter = 0.25f, _perfFiredAt = -1f;
        private string _perfSpawn = "";
        private readonly List<(EnemyRig rig, Transform3D at)> _perfShown = new();
        private bool _perfShownStill, _perfShownAwake;
        private float _perfFireFrom = -1f;
        private int _perfFirePulse = -1;
        private bool _perfWindowed, _perfCensus;
        private string _perfShot = "";
        private float _perfTurn = 1f;         // -perfturn 0: the players keep looking where they were put
        private HashSet<string> _perfOff = new();
        private float _perfShadowScale = 0f;
        private int _perfMsaa = -1;           // -perfmsaa 0|2|4|8: the 3D picture's MSAA (0: SMAA instead)
        private float[] _perfSsao;            // -perfssao radius,intensity,power,lightAffect[,full]: the SSAO to weigh

        private PerfProbe _probe;

        private sealed class PerfProbe
        {
            public float Clock;
            public bool Measuring;
            public long Allocated;
            public int Gen0, Gen1, Gen2;
            public SyntheticSeatInputSource[] Inputs;
            public Rid[] Views;
            public readonly List<float> Frame = new(8192), Process = new(8192), Physics = new(8192), Setup = new(8192);
            public readonly List<float> Gpu = new(8192), RenderCpu = new(8192);
            public readonly List<float> Objects = new(8192), Primitives = new(8192), DrawCalls = new(8192);
        }

        private bool ParsePerfArgument(List<string> args, int i)
        {
            string a = args[i];
            string next = i + 1 < args.Count ? args[i + 1] : "";
            switch (a)
            {
                case "-perfsplit":
                    _perfSeats = int.TryParse(next, NumberStyles.Integer, CultureInfo.InvariantCulture, out int seats) ? Math.Clamp(seats, 1, 4) : 4;
                    return true;
                case "-perfseconds":
                    if (float.TryParse(next, NumberStyles.Float, CultureInfo.InvariantCulture, out float seconds)) _perfSeconds = Math.Clamp(seconds, 2f, 600f);
                    return true;
                case "-perfwarmup":
                    if (float.TryParse(next, NumberStyles.Float, CultureInfo.InvariantCulture, out float warm)) _perfWarmup = Math.Clamp(warm, 1f, 300f);
                    return true;
                case "-perfout":
                    _perfOut = next;
                    return true;
                case "-perfplace":
                    _perfPlace = next;
                    return true;
                case "-perfwindowed":
                    _perfWindowed = true;
                    return true;
                case "-perfspawn":
                    _perfSpawn = next;
                    return true;
                case "-perffire":
                    _perfFireFrom = float.TryParse(next, NumberStyles.Float, CultureInfo.InvariantCulture, out float fire) ? fire : 0f;
                    return true;
                case "-perfshotafter":
                    if (float.TryParse(next, NumberStyles.Float, CultureInfo.InvariantCulture, out float after)) _perfShotAfter = Math.Max(0f, after);
                    return true;
                case "-perfshot":
                    _perfShot = next;
                    return true;
                case "-perfturn":
                    _perfTurn = float.Parse(next, System.Globalization.CultureInfo.InvariantCulture);
                    return true;
                case "-perfcensus":
                    _perfCensus = true;
                    return true;
                case "-perfoff":
                    _perfOff = new HashSet<string>(next.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
                    return true;
                case "-perfmsaa":
                    if (int.TryParse(next, out int msaa)) _perfMsaa = msaa;
                    return true;
                case "-perfssao":
                    _perfSsao = next.Split(',').Select(v => float.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out float f) ? f : 0f).ToArray();
                    if (_perfSsao.Length >= 5 && _perfSsao[4] > 0f)
                        RenderingServer.EnvironmentSetSsaoQuality(RenderingServer.EnvironmentSsaoQuality.Medium, false, 0.5f, 2, 50f, 300f);
                    return true;
                case "-perfshadowscale":
                    if (float.TryParse(next, NumberStyles.Float, CultureInfo.InvariantCulture, out float range)) _perfShadowScale = Math.Clamp(range, 0.1f, 2f);
                    return true;
            }
            return false;
        }

        /// <summary>-perfoff a,b,...: what to leave out of the picture, to weigh it (hud, ssao, glow, grade, sunshadow,
        /// banners, scatter). Each frame, since the atmosphere sets some of it again.</summary>
        private void ApplyPerfOff(bool walk)
        {
            if (_perfShadowScale > 0f && _atmosphere != null) _atmosphere.ShadowRangeScale = _perfShadowScale;
            if (_perfOff.Count == 0 && _perfSsao == null) return;
            if (_perfOff.Contains("hud") && IsSplitScreen)
                for (int i = 0; i < _seats.Count; i++) _split.Overlay(i).Visible = false;
            if (_skyRig?.WorldEnvironment?.Environment is Godot.Environment env)
            {
                if (_perfOff.Contains("ssao")) env.SsaoEnabled = false;
                if (_perfSsao is { Length: >= 4 })
                {
                    env.SsaoRadius = _perfSsao[0];
                    env.SsaoIntensity = _perfSsao[1];
                    env.SsaoPower = _perfSsao[2];
                    env.SsaoLightAffect = _perfSsao[3];
                }
                if (_perfOff.Contains("glow")) env.GlowEnabled = false;
            }
            if (_perfOff.Contains("grade") && _skyRig?.WorldEnvironment?.Compositor is Compositor comp)
                foreach (CompositorEffect e in comp.CompositorEffects) e.Enabled = false;
            if (_perfOff.Contains("sunshadow") && _skyRig?.SunLight != null) _skyRig.SunLight.ShadowEnabled = false;
            if (walk && (_perfOff.Contains("banners") || _perfOff.Contains("scatter") || _perfOff.Contains("air")))
            {
                var stack = new Stack<Node>();
                stack.Push(this);
                while (stack.Count > 0)
                {
                    Node n = stack.Pop();
                    foreach (Node c in n.GetChildren()) stack.Push(c);
                    if (_perfOff.Contains("banners") && n is DesertBanner banner && banner.Visible)
                    {
                        banner.Visible = false;
                        banner.ProcessMode = ProcessModeEnum.Disabled;
                    }
                    if (_perfOff.Contains("scatter") && n is MultiMeshInstance3D mm && mm.Name.ToString().StartsWith("Scatter_")) mm.Visible = false;
                    if (_perfOff.Contains("air") && n is DesertSkyIslandSystem.DustColumn or DesertSkyIslandSystem.SkyLine && n is Node3D air)
                    {
                        air.Visible = false;
                        air.ProcessMode = ProcessModeEnum.Disabled;
                    }
                }
            }
        }

        /// <summary>Called at the end of _Ready when -perfsplit was given.</summary>
        private void StartPerfProbe()
        {
            _probe = new PerfProbe();
            var inputs = new SyntheticSeatInputSource[_perfSeats];
            for (int i = 0; i < inputs.Length; i++) inputs[i] = new SyntheticSeatInputSource(i);
            _probe.Inputs = inputs;
            _testSeatInput = i => inputs[i];
            _p1.Input.Inner = inputs[0];
            if (_perfSeats > 1) StartSplitScreen(_perfSeats, p1Pad: false);

            if (!_perfWindowed) DisplayServer.WindowSetMode(DisplayServer.WindowMode.Fullscreen);
            DisplayServer.WindowSetVsyncMode(DisplayServer.VSyncMode.Disabled);
            Engine.MaxFps = 0;

            for (int i = 0; i < _seats.Count; i++)
            {
                Seat s = _seats[i];
                s.Invulnerable = true;
                if (_perfPlace is "sand" or "open")
                {
                    // on the sand a little way from the cathedral, looking about; or out in the open, off holy ground
                    float x = (_perfPlace == "open" ? 170f : 60f) + i * 2.2f, z = 40f;
                    s.Player.Teleport(new Vector3(x, DesertWorld.Height(x, z) + 1.2f, z));
                }
                else if ((_perfPlace == "sky" ? SkyProbeSpot(i) : _perfPlace == "guns" ? GunProbeSpot(i) : null) is var (spot, look))
                {
                    s.Player.Teleport(spot);
                    Vector3 way = look - spot;
                    s.Player.Rotation = new Vector3(0f, Mathf.Atan2(-way.X, -way.Z), 0f);
                }
            }
            if (_perfSpawn.Length > 0)
            {
                string[] what = _perfSpawn.Split(',');
                _perfShownStill = what.Contains("still");
                _perfShownAwake = what.Contains("awake");
                float away = what.Skip(1).Select(w => float.TryParse(w, System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture, out float m) ? m : 0f).FirstOrDefault(m => m > 0f, 6f);
                foreach (Seat s in _seats)
                {
                    Vector3 ahead = -s.Player.GlobalTransform.Basis.Z;
                    ahead = new Vector3(ahead.X, 0f, ahead.Z).Normalized();
                    Vector3 at = s.Player.GlobalPosition + ahead * away
                        + Vector3.Up * (DesertBestiary.IsFlying(what[0]) ? (_perfShownStill ? 0.2f : 1.2f) : 0f);
                    EnemyRig shown = _enemies.SpawnEnemy(what[0], at, dormant: !_perfShownAwake);
                    if (shown == null)
                    {
                        GD.Print($"PERF {what[0]} before player {s.Index + 1}: refused");
                        continue;
                    }
                    // the model's front is -Z: facing the player, or across the view
                    float turn = Mathf.Atan2(ahead.X, ahead.Z) + (what.Contains("side") ? Mathf.Pi * 0.5f * (s.Index % 2 == 0 ? 1f : -1f) : 0f);
                    shown.Rotation = new Vector3(0f, turn, 0f);
                    _perfShown.Add((shown, shown.GlobalTransform));
                    GD.Print($"PERF {what[0]} before player {s.Index + 1}: {shown.GlobalPosition}");
                }
            }
            if (_perfMsaa >= 0)
            {
                var msaa = _perfMsaa >= 8 ? Viewport.Msaa.Msaa8X : _perfMsaa >= 4 ? Viewport.Msaa.Msaa4X : _perfMsaa >= 2 ? Viewport.Msaa.Msaa2X : Viewport.Msaa.Disabled;
                var pictures = new List<Viewport> { GetTree().Root };
                if (IsSplitScreen) pictures.AddRange(Enumerable.Range(0, _seats.Count).Select(i => (Viewport)_split.View(i)));
                foreach (Viewport v in pictures)
                {
                    v.Msaa3D = msaa;
                    v.ScreenSpaceAA = msaa != Viewport.Msaa.Disabled ? Viewport.ScreenSpaceAAEnum.Disabled : Viewport.ScreenSpaceAAEnum.Smaa;
                }
                GD.Print($"PERF msaa {msaa}");
            }
            _probe.Views = IsSplitScreen
                ? Enumerable.Range(0, _seats.Count).Select(i => _split.View(i).GetViewportRid()).ToArray()
                : new[] { GetViewport().GetViewportRid() };
            foreach (Rid view in _probe.Views) RenderingServer.ViewportSetMeasureRenderTime(view, true);
            GD.Print($"PERF probe: {_perfSeats} player(s) at the {_perfPlace}, warm-up {_perfWarmup:0} s, measuring {_perfSeconds:0} s");
        }

        /// <summary>-perfplace sky (Pirati dei Kalewi): by the boom of a line on the higher island, on the sand at the foot of
        /// a column of rising air, by the post of the line on the lower island, and at the foot of another column.</summary>
        private (Vector3 at, Vector3 look)? SkyProbeSpot(int seat)
        {
            if (_skyIslands == null || _skyIslands.SkyLines.Count == 0 || _skyIslands.Thermals.Count < 2) return null;
            DesertSkyIslandSystem.SkyLine line = _skyIslands.SkyLines[0];
            var air = _skyIslands.Thermals[seat == 1 ? 0 : 1];
            Vector3 down = line.RopePointAt(line.RopeLength * 0.5f);
            switch (seat % 4)
            {
                case 0:
                    return (line.LandingWorldPos + Vector3.Up * 0.1f, down);
                case 2:
                    return (line.Lower.WorldOf(new Vector3(line.Plan.postX * 0.8f, DesertIsland.DeckY + 0.1f, line.Plan.postZ * 0.8f)), down);
                default:
                    float x = air.x + 40f, z = air.z + 12f;
                    return (new Vector3(x, DesertWorld.Height(x, z) + 1.2f, z), new Vector3(air.x, air.ground, air.z));
            }
        }

        /// <summary>-perfplace guns (Pirati dei Kalewi): before the first gun of the sky, 35 m out in the air, then from beside
        /// it, on its deck behind it, and from far off.</summary>
        private (Vector3 at, Vector3 look)? GunProbeSpot(int seat)
        {
            if (_skyIslands == null) return null;
            var (isle, gun) = _skyIslands.AllGuns().FirstOrDefault();
            if (gun == null) return null;
            if (_perfHold.Length < _seats.Count) Array.Resize(ref _perfHold, _seats.Count);
            var outwards = new Vector3(gun.Plan.outX, 0f, gun.Plan.outZ);
            var side = new Vector3(-gun.Plan.outZ, 0f, gun.Plan.outX);
            Vector3 at = seat switch
            {
                0 => gun.Pivot + outwards * 35f + Vector3.Up * 3f,
                1 => gun.Pivot + outwards * 9f + side * 8f + Vector3.Up * 1f,
                2 => isle.WorldOf(new Vector3(gun.Plan.GunnerX, DesertIsland.DeckY + 0.1f, gun.Plan.GunnerZ)) - outwards * 6f + side * 2.5f,   // not where the gunner comes out
                _ => gun.Pivot + outwards * 70f + side * 30f + Vector3.Up * 12f
            };
            _perfHold[seat] = seat == 2 ? null : at;
            return (at, gun.Pivot + (seat == 2 ? outwards * 30f : Vector3.Zero));
        }

        /// <summary>Each frame: the players turn on the spot, and once warm the frame is written down.</summary>
        /// <summary>The probe's pads: a stick held to turn and, from -perffire on, the trigger pulled every 0.3 s. A pull goes in
        /// just before a physics step reads the pads (the render step reads them only when no physics step came between), so
        /// that it is read once and is not cleared unread at the end of the frame.</summary>
        private void PerfPads(bool beforePhysics)
        {
            if (_probe == null) return;
            int pulse = _perfFireFrom >= 0f && _probe.Clock >= _perfFireFrom ? (int)((_probe.Clock - _perfFireFrom) / 0.3f) : -1;
            bool pull = beforePhysics && pulse >= 0 && pulse != _perfFirePulse;
            if (pull) _perfFirePulse = pulse;
            for (int i = 0; i < _probe.Inputs.Length; i++)
            {
                var state = SeatInputState.Empty(i);
                state.LookRate = new Vector2(i % 2 == 0 ? 0.45f : -0.38f, 0f) * _perfTurn;   // a stick held, as on a pad
                state.FireHeld = pulse >= 0;
                state.FirePressed = pull;
                _probe.Inputs[i].SetState(state);
            }
        }

        private void TickPerfProbe(float dt)
        {
            if (_probe == null) return;
            _probe.Clock += dt;
            ApplyPerfOff(walk: !_probe.Measuring);   // the walk of the tree is not free: only before the measure
            for (int i = 0; i < _probe.Inputs.Length; i++)
                if (i < _perfHold.Length && _perfHold[i] is Vector3 held) _seats[i].Player.Teleport(held);
            PerfPads(beforePhysics: false);
            if (_perfShownStill)
                foreach (var (rig, at) in _perfShown)
                {
                    if (!IsInstanceValid(rig) || rig.IsDead) continue;
                    rig.GlobalTransform = at;
                    rig.Velocity = Vector3.Zero;
                    if (_perfShownAwake) rig.SetDormant(false); else rig.Doze();
                }
            if (_perfPlace == "guns" && !string.IsNullOrEmpty(_perfShot) && _skyIslands?.AllGuns().FirstOrDefault().gun is { } gun)
            {
                if (_perfFiredAt < 0f && gun.Shots > 0) _perfFiredAt = _probe.Clock;
                if (_perfFiredAt >= 0f && _probe.Clock >= _perfFiredAt + _perfShotAfter)
                {
                    GetViewport().GetTexture().GetImage().SavePng(_perfShot);
                    GD.Print($"PERF shot {_perfShotAfter:0.00} s after the gun fired, at {_perfFiredAt:0.0} s");
                    _perfShot = "";
                }
            }
            if (_probe.Clock < _perfWarmup) return;
            if (!_probe.Measuring)
            {
                _probe.Measuring = true;
                GD.Print("PERF measuring");
                FrameZones.Enabled = true;
                FrameZones.Clear();
                _probe.Allocated = GC.GetTotalAllocatedBytes();
                _probe.Gen0 = GC.CollectionCount(0);
                _probe.Gen1 = GC.CollectionCount(1);
                _probe.Gen2 = GC.CollectionCount(2);
                if (_perfCensus) PerfCensus();
                if (!string.IsNullOrEmpty(_perfShot)) GetViewport().GetTexture().GetImage().SavePng(_perfShot);
                foreach (var (shown, _) in _perfShown)
                    GD.Print(IsInstanceValid(shown)
                        ? $"PERF shown {shown.Name}: {shown.GlobalPosition}{(shown.IsDead ? " dead" : shown.IsDormant ? " asleep" : " awake")}"
                        : "PERF shown: gone");
                return;   // the first frame after the warm-up carries the warm-up's own work (and the picture's)
            }

            _probe.Frame.Add(dt * 1000f);
            _probe.Process.Add((float)Performance.GetMonitor(Performance.Monitor.TimeProcess) * 1000f);
            _probe.Physics.Add((float)Performance.GetMonitor(Performance.Monitor.TimePhysicsProcess) * 1000f);
            _probe.Setup.Add((float)RenderingServer.GetFrameSetupTimeCpu());
            float gpu = 0f, cpu = 0f;
            foreach (Rid view in _probe.Views)
            {
                gpu += (float)RenderingServer.ViewportGetMeasuredRenderTimeGpu(view);
                cpu += (float)RenderingServer.ViewportGetMeasuredRenderTimeCpu(view);
            }
            _probe.Gpu.Add(gpu);
            _probe.RenderCpu.Add(cpu);
            _probe.Objects.Add((float)Performance.GetMonitor(Performance.Monitor.RenderTotalObjectsInFrame));
            _probe.Primitives.Add((float)Performance.GetMonitor(Performance.Monitor.RenderTotalPrimitivesInFrame));
            _probe.DrawCalls.Add((float)Performance.GetMonitor(Performance.Monitor.RenderTotalDrawCallsInFrame));

            if (_probe.Clock < _perfWarmup + _perfSeconds) return;
            ReportPerfProbe();
            _probe = null;
            GetTree().Quit(0);
        }

        /// <summary>What there is to draw: the triangles of everything shown, by mesh, the near ones apart (200 m from a
        /// player), and the lamps that cast a shadow. Each view draws what it sees of it, and the casters again for the shadows.</summary>
        private void PerfCensus()
        {
            var eyes = _seats.Select(s => s.Player.GlobalPosition).ToList();
            var byMesh = new Dictionary<string, (long tris, long near, int count, bool shadow)>();
            var example = new Dictionary<string, string>();
            int shadowedLamps = 0, lamps = 0, geometry = 0;
            var stack = new Stack<Node>();
            stack.Push(this);
            while (stack.Count > 0)
            {
                Node n = stack.Pop();
                foreach (Node c in n.GetChildren()) stack.Push(c);
                if (n is Light3D light && light is not DirectionalLight3D && light.IsVisibleInTree())
                {
                    lamps++;
                    if (light.ShadowEnabled) shadowedLamps++;
                    continue;
                }
                if (n is not GeometryInstance3D g || !g.IsVisibleInTree()) continue;
                Mesh mesh = null;
                long instances = 1;
                if (g is MeshInstance3D mi) mesh = mi.Mesh;
                else if (g is MultiMeshInstance3D mm && mm.Multimesh != null)
                {
                    mesh = mm.Multimesh.Mesh;
                    instances = mm.Multimesh.VisibleInstanceCount >= 0 ? mm.Multimesh.VisibleInstanceCount : mm.Multimesh.InstanceCount;
                }
                if (mesh == null) continue;
                geometry++;
                long tris = 0;
                for (int sIdx = 0; sIdx < mesh.GetSurfaceCount(); sIdx++)
                {
                    var arrays = mesh.SurfaceGetArrays(sIdx);
                    int indices = arrays[(int)Mesh.ArrayType.Index].AsInt32Array()?.Length ?? 0;
                    int verts = arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array()?.Length ?? 0;
                    tris += (indices > 0 ? indices : verts) / 3;
                }
                tris *= instances;
                Vector3 at = g.GlobalPosition;
                bool near = eyes.Any(e => e.DistanceTo(at) < 200f);
                // nameless nodes say little: the first named ancestor tells whose they are
                Node owner = g.GetParent();
                while (owner != null && owner.Name.ToString().StartsWith('@')) owner = owner.GetParent();
                string key = !string.IsNullOrEmpty(mesh.ResourcePath) ? mesh.ResourcePath : $"{owner?.Name}/{g.GetParent()?.Name}/{g.Name}";
                key = System.Text.RegularExpressions.Regex.Replace(key, "[0-9]+", "#");
                if (!example.ContainsKey(key)) example[key] = g.GetPath().ToString();
                byMesh.TryGetValue(key, out var e0);
                byMesh[key] = (e0.tris + tris, e0.near + (near ? tris : 0), e0.count + 1, e0.shadow || g.CastShadow != GeometryInstance3D.ShadowCastingSetting.Off);
            }
            long total = byMesh.Values.Sum(v => v.tris), nearTotal = byMesh.Values.Sum(v => v.near);
            GD.Print($"PERF census geometry={geometry} triangles={total} near={nearTotal} lamps={lamps} shadowed_lamps={shadowedLamps}");
            foreach (var kv in byMesh.OrderByDescending(kv => kv.Value.near).Take(40))
                GD.Print($"PERF census {kv.Value.near,10} near {kv.Value.tris,10} all x{kv.Value.count,-5} {(kv.Value.shadow ? "shadow" : "      ")} {kv.Key}");
            // what makes the most objects (each one is culled and drawn in every view and every shadow pass)
            foreach (var kv in byMesh.Where(kv => !kv.Key.StartsWith("Scatter/")).OrderByDescending(kv => kv.Value.count).Take(40))
                GD.Print($"PERF census count x{kv.Value.count,-5} {(kv.Value.shadow ? "shadow" : "      ")} {kv.Value.tris / Math.Max(1, kv.Value.count),8} tris each  {kv.Key}  e.g. {example[kv.Key]}");
        }

        private void ReportPerfProbe()
        {
            static float Mean(List<float> v) => v.Count == 0 ? 0f : v.Average();
            static float Pct(List<float> v, float p)
            {
                if (v.Count == 0) return 0f;
                var sorted = v.OrderBy(x => x).ToList();
                return sorted[Math.Clamp((int)MathF.Round(p * (sorted.Count - 1)), 0, sorted.Count - 1)];
            }

            List<float> f = _probe.Frame;
            float seconds = f.Sum() / 1000f;
            float fps = seconds > 0f ? f.Count / seconds : 0f;
            Vector2I size = DisplayServer.WindowGetSize();
            var lines = new List<(string key, float value)>
            {
                ("fps", fps),
                ("frame_ms_mean", Mean(f)),
                ("frame_ms_p50", Pct(f, 0.5f)),
                ("frame_ms_p95", Pct(f, 0.95f)),
                ("frame_ms_p99", Pct(f, 0.99f)),
                ("low1_fps", 1000f / MathF.Max(0.001f, Pct(f, 0.99f))),
                ("process_ms", Mean(_probe.Process)),
                ("physics_ms", Mean(_probe.Physics)),
                ("frame_setup_ms", Mean(_probe.Setup)),
                ("views_cpu_ms", Mean(_probe.RenderCpu)),
                ("views_gpu_ms", Mean(_probe.Gpu)),
                ("objects", Mean(_probe.Objects)),
                ("primitives", Mean(_probe.Primitives)),
                ("draw_calls", Mean(_probe.DrawCalls)),
            };
            lines.Add(("nodes", (float)Performance.GetMonitor(Performance.Monitor.ObjectNodeCount)));
            lines.Add(("alloc_mb_per_s", (GC.GetTotalAllocatedBytes() - _probe.Allocated) / 1048576f / MathF.Max(0.001f, seconds)));
            lines.Add(("gc0_per_s", (GC.CollectionCount(0) - _probe.Gen0) / MathF.Max(0.001f, seconds)));
            lines.Add(("gc1", GC.CollectionCount(1) - _probe.Gen1));
            lines.Add(("gc2", GC.CollectionCount(2) - _probe.Gen2));
            GD.Print($"PERF players={_perfSeats} place={_perfPlace} window={size.X}x{size.Y} frames={f.Count} seconds={seconds:0.0}");
            foreach (var (key, value) in lines)
                GD.Print($"PERF {key}={value.ToString("0.###", CultureInfo.InvariantCulture)}");
            FrameZones.Enabled = false;
            foreach (var (name, ms, calls) in FrameZones.Read().OrderByDescending(z => z.ms))
                GD.Print($"PERF zone {ms / Math.Max(1, f.Count),8:0.000} ms/frame {calls / (double)Math.Max(1, f.Count),7:0.0} calls/frame  {name}");

            if (string.IsNullOrEmpty(_perfOut)) return;
            var json = new StringBuilder();
            json.Append("{\n");
            json.Append($"  \"players\": {_perfSeats},\n  \"place\": \"{_perfPlace}\",\n  \"window\": \"{size.X}x{size.Y}\",\n  \"frames\": {f.Count},\n");
            for (int i = 0; i < lines.Count; i++)
                json.Append($"  \"{lines[i].key}\": {lines[i].value.ToString("0.###", CultureInfo.InvariantCulture)}{(i + 1 < lines.Count ? "," : "")}\n");
            json.Append("}\n");
            try
            {
                File.WriteAllText(_perfOut, json.ToString(), new UTF8Encoding(false));
            }
            catch (Exception ex)
            {
                GD.PrintErr($"PERF could not write {_perfOut}: {ex.Message}");
            }
        }
    }
}
