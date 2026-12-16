using System;
using System.Collections.Generic;
using Godot;
using GodotKit;
using PryingEyes.Deserto;
using PryingEyes.Proc;

namespace DesertPrototype
{
    public enum IslandSlideState
    {
        Retracted,
        Deploying,
        Out,
        Retracting
    }

    /// <summary>
    /// Full physical Flying Island Slide implementing PryingEyes.Deserto.DesertSlide:
    /// - 24-degree terrain-matched multi-segment chute (DesertSlide.Choose across Yaws)
    /// - Stone mouth arch + striped barrier arm + deploying winch head
    /// - Visible 1.15m hazard walls + 4.5m invisible safety barrier colliders
    /// - 49 km/h horizontal speed funnel (DesertSlide.LimitAlong)
    /// - IDesertWorldServices.KeepSandClear hook at foot and bike relocation on retract
    /// </summary>
    public partial class DesertIslandSlide : Node3D
    {
        public static readonly Vector3 SlideLeverLocal = new(79.2f, 0f, DesertSlide.MountZ + 5.6f);

        private const float SlideOutSpeed = 45f;
        private const float SlideBackSpeed = 60f;
        private const float IdleOutSeconds = 25f;
        private const float WallThickness = 0.3f;

        public IslandSlideState State { get; private set; } = IslandSlideState.Retracted;
        public bool Asked { get; private set; }
        public bool RetractAsked { get; private set; }
        public bool IsActive => Asked || State != IslandSlideState.Retracted;
        public bool IsReady => State == IslandSlideState.Out && _gateOpen > 0.95f;
        public DesertSlide.Plan Plan => _plan;
        public float TotalLength => _totalLength;
        public float HeadDistance => _headDist;
        public int BuiltPieces => _chunks.Count;

        private Node3D _leverPivot;
        private MeshInstance3D _rimBand;
        private Node3D _worldChuteRoot;
        private Node3D _gateArm;
        private CollisionShape3D _gateArmCollider;
        private Node3D _headNode;

        private readonly List<float> _sections = new();
        private readonly List<Node3D> _chunks = new();
        private readonly List<Site> _siteScratch = new(8);

        private DesertSlide.Plan _plan;
        private float _x0, _z0, _baseY, _totalLength, _headDist, _idleTimer, _gateOpen;
        private float _leverAngleDeg = 38f;
        private float _dirX = 1f, _dirZ;
        private float _headingRad;
        private bool _planned;
        private float _toastTimer;
        private Vector3 _clearFrom, _clearTo;

        private Func<bool> _isLiftBusy;
        private Func<float> _getIslandSpeed;
        private Func<Vector3, Vector3> _toWorld;
        private Func<float, float, float> _getGroundHeight;
        private IDesertWorldServices _worldServices;
        private Action<string> _onNotice;
        private Func<IReadOnlyList<Node3D>> _getPlayers;
        private Func<IReadOnlyList<VehicleBikeRig>> _getBikes;

        public void Initialize(
            Func<bool> isLiftBusy,
            Func<float> getIslandSpeed,
            Func<Vector3, Vector3> toWorld,
            Func<float, float, float> getGroundHeight,
            IDesertWorldServices worldServices,
            Action<string> onNotice,
            Func<IReadOnlyList<Node3D>> getPlayers,
            Func<IReadOnlyList<VehicleBikeRig>> getBikes)
        {
            _isLiftBusy = isLiftBusy;
            _getIslandSpeed = getIslandSpeed;
            _toWorld = toWorld;
            _getGroundHeight = getGroundHeight;
            _worldServices = worldServices;
            _onNotice = onNotice;
            _getPlayers = getPlayers;
            _getBikes = getBikes;

            BuildLeverAndRimBand();
        }

        private void BuildLeverAndRimBand()
        {
            // weathered wood, rusted iron and desert stone (matching PE's 3 Dec overhaul)
            var stoneMat = new StandardMaterial3D { AlbedoColor = new Color(0.46f, 0.40f, 0.32f), Roughness = 0.88f };
            var darkStoneMat = new StandardMaterial3D { AlbedoColor = new Color(0.34f, 0.29f, 0.24f), Roughness = 0.90f };
            var ironMat = new StandardMaterial3D { AlbedoColor = new Color(0.28f, 0.21f, 0.17f), Metallic = 0.52f, Roughness = 0.68f };
            var woodMat = new StandardMaterial3D { AlbedoColor = new Color(0.36f, 0.24f, 0.14f), Roughness = 0.84f };
            var hazardMat = new StandardMaterial3D { AlbedoColor = new Color(0.56f, 0.38f, 0.20f), Roughness = 0.78f };
            var asphaltMat = new StandardMaterial3D { AlbedoColor = new Color(0.40f, 0.33f, 0.25f), Roughness = 0.90f };
            var redMat = new StandardMaterial3D { AlbedoColor = new Color(0.68f, 0.22f, 0.14f), Roughness = 0.62f, Metallic = 0.15f };

            float top = DesertIsland.FloorY + DesertIsland.DeckY;
            var post = new StaticBody3D { Name = "SlideLeverPost", Position = new Vector3(SlideLeverLocal.X, top, SlideLeverLocal.Z) };
            post.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(0.8f, 1.0f, 0.8f) }, MaterialOverride = stoneMat, Position = new Vector3(0f, 0.5f, 0f) });
            post.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(0.96f, 0.08f, 0.96f) }, MaterialOverride = darkStoneMat, Position = new Vector3(0f, 1.04f, 0f) });
            post.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(0.16f, 0.05f, 0.62f) }, MaterialOverride = ironMat, Position = new Vector3(0f, 1.1f, 0f) });
            post.AddChild(new CollisionShape3D { Position = new Vector3(0f, 0.55f, 0f), Shape = new BoxShape3D { Size = new Vector3(0.8f, 1.1f, 0.8f) } });

            _leverPivot = new Node3D { Name = "LeverArm", Position = new Vector3(0f, 1.1f, 0f), Rotation = new Vector3(Mathf.DegToRad(_leverAngleDeg), 0f, 0f) };
            _leverPivot.AddChild(new MeshInstance3D { Mesh = new CylinderMesh { TopRadius = 0.05f, BottomRadius = 0.06f, Height = 1.2f, RadialSegments = 8 }, MaterialOverride = woodMat, Position = new Vector3(0f, 0.6f, 0f) });
            _leverPivot.AddChild(new MeshInstance3D { Mesh = new SphereMesh { Radius = 0.11f }, MaterialOverride = redMat, Position = new Vector3(0f, 1.26f, 0f) });
            post.AddChild(_leverPivot);
            AddChild(post);

            // Hazard strip on the east rim marking the slide mount
            var bandRoot = new Node3D { Name = "SlideRimBand", Position = new Vector3(DesertSlide.MountX - 0.55f, top + 0.015f, DesertSlide.MountZ) };
            float half = DesertSlide.Width * 0.5f;
            float stripeW = (2f * half - 0.5f) / 8f;
            for (int k = 0; k < 9; k++)
            {
                bandRoot.AddChild(new MeshInstance3D
                {
                    Mesh = new BoxMesh { Size = new Vector3(1.0f, 0.02f, stripeW) },
                    MaterialOverride = (k & 1) == 0 ? hazardMat : asphaltMat,
                    Position = new Vector3(0f, 0f, -half + 0.25f + k * stripeW)
                });
            }
            _rimBand = new MeshInstance3D { Name = "RimHolder" };
            _rimBand.AddChild(bandRoot);
            AddChild(_rimBand);
        }

        public Vector3 MountWorld => _toWorld != null
            ? _toWorld(new Vector3(DesertSlide.MountX, DesertIsland.DeckY, DesertSlide.MountZ))
            : GlobalPosition + new Vector3(DesertSlide.MountX, DesertIsland.FloorY + DesertIsland.DeckY, DesertSlide.MountZ);

        public bool SlideOpenAtLocal(float localX, float localZ)
        {
            if (State != IslandSlideState.Out || _gateOpen < 0.5f) return false;
            DesertSlide.ToChute(localX, localZ, DesertSlide.MountX, DesertSlide.MountZ, _plan.yaw, out float s, out float t);
            return s >= -3.5f && s <= _totalLength + 1f && Mathf.Abs(t) <= DesertSlide.Width * 0.5f + 0.2f;
        }

        public bool OnSlide(Vector3 world, float grow = 0.8f, float height = 4.0f)
        {
            if (State == IslandSlideState.Retracted) return false;
            DesertSlide.ToChute(world.X, world.Z, _x0, _z0, _plan.yaw, out float s, out float t);
            if (s < -DesertSlide.PadBack || s > _totalLength + 1f || Mathf.Abs(t) > DesertSlide.Width * 0.5f + grow)
                return false;
            float y = _baseY + DesertSlide.SurfaceLift + DesertSlide.Drop(Mathf.Max(0f, s));
            return world.Y >= y - 1.2f && world.Y <= y + height;
        }

        public Vector3 LimitBikeVelocity(Vector3 world, Vector3 velocity, float dt)
        {
            if (State != IslandSlideState.Out) return velocity;
            DesertSlide.ToChute(world.X, world.Z, _x0, _z0, _plan.yaw, out float s, out float t);
            float along = velocity.X * _dirX + velocity.Z * _dirZ;
            float to = DesertSlide.LimitAlong(s, t, _totalLength, along, dt);
            if (Mathf.IsEqualApprox(to, along)) return velocity;
            velocity.X += (to - along) * _dirX;
            velocity.Z += (to - along) * _dirZ;
            return velocity;
        }

        public string RequestDeploy()
        {
            if (State == IslandSlideState.Out || State == IslandSlideState.Deploying) return "Lo scivolo è già calato.";
            if (State == IslandSlideState.Retracting) return "Lo scivolo si sta ritirando: aspetta che sia su.";
            if (Asked) return "Lo scivolo si sta già preparando: l'isola si ferma.";
            if (_isLiftBusy != null && _isLiftBusy()) return "Lo scivolo è bloccato: l'ascensore è fuori.";
            Asked = true;
            RetractAsked = false;
            _planned = false;
            return null;
        }

        public string RequestRetract()
        {
            if (State != IslandSlideState.Out)
                return State == IslandSlideState.Deploying ? "Lo scivolo si sta calando: aspetta che sia giù." : "Lo scivolo non è calato.";
            if (RetractAsked) return "Lo scivolo si sta già ritirando.";
            if (SlideOccupied()) return "Sullo scivolo (o sotto l'arco) c'è qualcuno: aspetta che scenda.";
            RetractAsked = true;
            return null;
        }

        public string LeverUse()
        {
            string err = State == IslandSlideState.Out ? RequestRetract() : RequestDeploy();
            if (err != null) return err;
            return State == IslandSlideState.Out
                ? "Lo scivolo si ritira: l'isola riparte appena è su."
                : "L'isola si ferma, poi lo scivolo si cala fino alla sabbia.";
        }

        public string LeverPrompt() => State switch
        {
            IslandSlideState.Retracted => Asked
                ? "L'ISOLA SI FERMA… LO SCIVOLO SI CALA"
                : (_isLiftBusy?.Invoke() ?? false)
                    ? "LO SCIVOLO È BLOCCATO: L'ASCENSORE È FUORI"
                    : "CALA LO SCIVOLO\nLunga discesa a 24° fino alla sabbia (max 49 km/h)",
            IslandSlideState.Deploying => $"LO SCIVOLO SI CALA… {Mathf.RoundToInt(_headDist)} / {Mathf.RoundToInt(_totalLength)} m",
            IslandSlideState.Out => RetractAsked
                ? "LO SCIVOLO SI RITIRA…"
                : _gateOpen < 0.95f ? "LO SCIVOLO È QUASI PRONTO…"
                : SlideOccupied() ? "LO SCIVOLO È IN USO"
                : $"RITIRA LO SCIVOLO\nSi ritira da solo dopo {Mathf.RoundToInt(IdleOutSeconds)} s",
            _ => "LO SCIVOLO SI RITIRA…"
        };

        public void Tick(float dt)
        {
            dt = Mathf.Min(dt, 0.1f);
            _leverAngleDeg = Mathf.MoveToward(_leverAngleDeg, IsActive ? -38f : 38f, 160f * dt);
            if (_leverPivot != null)
                _leverPivot.Rotation = new Vector3(Mathf.DegToRad(_leverAngleDeg), 0f, 0f);
            _toastTimer -= dt;

            switch (State)
            {
                case IslandSlideState.Retracted:
                    TickRetracted();
                    break;
                case IslandSlideState.Deploying:
                    TickDeploying(dt);
                    break;
                case IslandSlideState.Out:
                    TickOut(dt);
                    break;
                default:
                    TickRetracting(dt);
                    break;
            }

            PoseGate(dt);

            if (State != IslandSlideState.Retracted && _worldServices != null)
            {
                Vector3 foot = SurfacePoint(_plan.length);
                _worldServices.KeepSandClear(foot + new Vector3(_dirX, 0f, _dirZ) * 8f, DesertSlide.Width + 6f);
            }
        }

        private void TickRetracted()
        {
            if (!Asked) return;
            if ((_getIslandSpeed?.Invoke() ?? 0f) > 0.001f) return;
            if (_isLiftBusy != null && _isLiftBusy())
            {
                Asked = false;
                _onNotice?.Invoke("Lo scivolo è bloccato: l'ascensore è fuori.");
                return;
            }
            if (!_planned)
            {
                if (!PlanSlide(out string why))
                {
                    Asked = false;
                    _onNotice?.Invoke(why);
                    return;
                }
                _planned = true;
            }
            if (MouthOccupied())
            {
                if (_toastTimer <= 0f)
                {
                    _toastTimer = 4f;
                    _onNotice?.Invoke("Libera l'imbocco dello scivolo: c'è qualcuno sotto l'arco.");
                }
                return;
            }

            BeginChute();
            State = IslandSlideState.Deploying;
            Asked = false;
            _headDist = 0f;
            _idleTimer = 0f;
            _gateOpen = 0f;
        }

        private void TickDeploying(float dt)
        {
            _headDist = Mathf.Min(_totalLength, _headDist + SlideOutSpeed * dt);
            RevealChunks(_headDist);
            if (_headDist < _totalLength - 1e-3f) return;

            State = IslandSlideState.Out;
            _idleTimer = 0f;
            _onNotice?.Invoke($"Lo scivolo è giù ({Mathf.RoundToInt(_plan.length)} m, max {Mathf.RoundToInt(DesertSlide.HorizontalLimit * 3.6f)} km/h).");
        }

        private void TickOut(float dt)
        {
            if (SlideOccupied() || AnyoneNear(MountWorld, 40f))
                _idleTimer = 0f;
            else
                _idleTimer += dt;

            if (!RetractAsked && _idleTimer >= IdleOutSeconds)
                RetractAsked = true;

            if (!RetractAsked) return;
            if (SlideOccupied())
            {
                RetractAsked = false;
                _idleTimer = 0f;
                return;
            }
            if (_gateOpen > 0.02f) return;

            RelocateBikesOnChute();
            State = IslandSlideState.Retracting;
        }

        private void TickRetracting(float dt)
        {
            if (SlideOccupied())
            {
                State = IslandSlideState.Deploying;
                RetractAsked = false;
                _onNotice?.Invoke("Qualcuno è salito sullo scivolo: lo scivolo torna fuori.");
                return;
            }

            _headDist = Mathf.Max(0f, _headDist - SlideBackSpeed * dt);
            RevealChunks(_headDist);
            if (_headDist > 0f) return;

            EndChute();
            _onNotice?.Invoke("Lo scivolo è su: l'isola riparte.");
        }

        private bool PlanSlide(out string why)
        {
            why = null;
            Vector3 mount = MountWorld;
            Func<float, float, float> groundFn = _getGroundHeight ?? DesertWorld.Height;
            DesertSlide.Plan plan = DesertSlide.Choose(mount.X, mount.Z, mount.Y, groundFn, BuildingTop, WaterAt);
            if (!plan.ok)
            {
                why = $"Qui lo scivolo non si cala: {plan.why}.";
                return false;
            }

            _plan = plan;
            _x0 = mount.X;
            _z0 = mount.Z;
            _baseY = mount.Y;
            double a = plan.yaw * Math.PI / 180.0;
            _dirX = (float)Math.Cos(a);
            _dirZ = (float)Math.Sin(a);
            // Godot rotation around Y where -Z is forward: align local -Z with (_dirX, 0, _dirZ)
            _headingRad = Mathf.Atan2(-_dirX, -_dirZ);
            _totalLength = DesertSlide.BuriedLength(plan.length);
            return true;
        }

        private float BuildingTop(float x, float z)
        {
            DesertWorld.SitesNear(x, z, 6f, _siteScratch);
            float top = -1e9f;
            for (int q = 0; q < _siteScratch.Count; q++)
                top = Mathf.Max(top, _siteScratch[q].padY + (_siteScratch[q].IsTower ? _siteScratch[q].Height : 12f) + 5f);
            return top;
        }

        private static bool WaterAt(float x, float z) => DesertWorld.LakeAt(x, z, out _, out _);

        private Vector3 SurfacePoint(float s, float lateral = 0f)
        {
            float y = _baseY + DesertSlide.SurfaceLift + DesertSlide.Drop(s);
            return new Vector3(_x0 + _dirX * s - _dirZ * lateral, y, _z0 + _dirZ * s + _dirX * lateral);
        }

        private void BeginChute()
        {
            EndChute();
            // World-anchored root (sibling of IslandSystem in parent world space so chute doesn't drift)
            _worldChuteRoot = new Node3D { Name = "WorldSlideChute" };
            Node parent = GetParent()?.GetParent() ?? GetTree().Root;
            parent.AddChild(_worldChuteRoot);

            DesertSlide.Sections(_totalLength, _sections);
            BuildGate();
            BuildHead();

            float low = _plan.length;
            while (low > 3f)
            {
                Vector3 q = SurfacePoint(low - 3f);
                float gy = _getGroundHeight?.Invoke(q.X, q.Z) ?? DesertWorld.Height(q.X, q.Z);
                if (q.Y - gy > 9f) break;
                low -= 3f;
            }
            _clearFrom = SurfacePoint(low);
            _clearTo = SurfacePoint(_plan.length) + new Vector3(_dirX, 0f, _dirZ) * 22f;
            _gateOpen = 0f;
            if (_rimBand != null) _rimBand.Visible = false;
            RevealChunks(0f);
        }

        public void EndChute()
        {
            if (_worldChuteRoot != null && GodotObject.IsInstanceValid(_worldChuteRoot))
                _worldChuteRoot.QueueFree();
            _worldChuteRoot = null;
            _gateArm = null;
            _gateArmCollider = null;
            _headNode = null;
            _chunks.Clear();
            _sections.Clear();
            if (_rimBand != null) _rimBand.Visible = true;
            State = IslandSlideState.Retracted;
            Asked = false;
            RetractAsked = false;
            _headDist = 0f;
            _gateOpen = 0f;
            _idleTimer = 0f;
        }

        private int ChunkCount => Mathf.Max(0, _sections.Count - 11);
        private int ChunkFirst(int k) => k == 0 ? 0 : 10 + k;
        private int ChunkLast(int k) => 11 + k;
        private float ChunkMid(int k) => 0.5f * (_sections[ChunkFirst(k)] + _sections[ChunkLast(k)]);

        private void RevealChunks(float h)
        {
            int count = ChunkCount;
            while (_chunks.Count < count && h >= ChunkMid(_chunks.Count))
                BuildChunk(_chunks.Count);
            while (_chunks.Count > 0 && h < ChunkMid(_chunks.Count - 1) - 0.01f)
            {
                Node3D last = _chunks[^1];
                _chunks.RemoveAt(_chunks.Count - 1);
                if (last != null && GodotObject.IsInstanceValid(last)) last.QueueFree();
            }

            if (_headNode != null)
            {
                float slopePitch = Mathf.Atan(DesertSlide.Slope(Mathf.Max(0f, h)));
                _headNode.GlobalPosition = SurfacePoint(h);
                _headNode.Rotation = new Vector3(slopePitch, _headingRad, 0f);
                _headNode.Visible = h > 0.01f && h < _totalLength - 0.01f;
            }
        }

        private void BuildChunk(int k)
        {
            if (_worldChuteRoot == null) return;
            int i0 = ChunkFirst(k);
            int i1 = ChunkLast(k);
            float s0 = _sections[i0];
            float drop0 = DesertSlide.Drop(s0);
            float hw = DesertSlide.Width * 0.5f;
            float ww = WallThickness;
            float wh = DesertSlide.WallHeight;
            float th = DesertSlide.Thickness;
            float rail = DesertSlide.RailHeight;

            var chunk = new StaticBody3D
            {
                Name = $"SlideChunk_{k + 1}",
                Position = SurfacePoint(s0),
                Rotation = new Vector3(0f, _headingRad, 0f)
            };

            var deckMat = new StandardMaterial3D { AlbedoColor = new Color(0.14f, 0.14f, 0.15f), Roughness = 0.78f };
            var steelMat = new StandardMaterial3D { AlbedoColor = new Color(0.22f, 0.23f, 0.25f), Metallic = 0.6f, Roughness = 0.45f };
            var hazardMat = new StandardMaterial3D { AlbedoColor = new Color(0.84f, 0.65f, 0.10f), Roughness = 0.55f };

            for (int i = i0; i < i1; i++)
            {
                float za = -(_sections[i] - s0);
                float zb = -(_sections[i + 1] - s0);
                float ya = DesertSlide.Drop(_sections[i]) - drop0;
                float yb = DesertSlide.Drop(_sections[i + 1]) - drop0;

                Vector3 a = new(0f, ya, za);
                Vector3 b = new(0f, yb, zb);
                Vector3 mid = (a + b) * 0.5f;
                float chord = a.DistanceTo(b);
                float pitch = Mathf.Atan2(yb - ya, -(zb - za));
                float cos = Mathf.Cos(pitch);
                Basis rot = Basis.FromEuler(new Vector3(pitch, 0f, 0f));
                Vector3 up = rot * Vector3.Up;

                Vector3 deckCenter = mid - up * (th * 0.5f);
                var deckMi = new MeshInstance3D
                {
                    Mesh = new BoxMesh { Size = new Vector3(DesertSlide.Width + 2f * ww, th, chord + 0.08f) },
                    MaterialOverride = deckMat,
                    Position = deckCenter,
                    Basis = rot
                };
                chunk.AddChild(deckMi);
                chunk.AddChild(new CollisionShape3D
                {
                    Position = deckCenter,
                    Basis = rot,
                    Shape = new BoxShape3D { Size = new Vector3(DesertSlide.Width + 2f * ww, th, chord + 0.08f) }
                });

                if (_sections[i] < -1e-3f) continue;

                for (int sg = -1; sg <= 1; sg += 2)
                {
                    Vector3 visWallPos = mid + new Vector3(sg * (hw + ww * 0.5f), 0f, 0f) + up * ((wh * cos - th) * 0.5f);
                    chunk.AddChild(new MeshInstance3D
                    {
                        Mesh = new BoxMesh { Size = new Vector3(ww, wh * cos + th, chord + 0.08f) },
                        MaterialOverride = steelMat,
                        Position = visWallPos,
                        Basis = rot
                    });
                    chunk.AddChild(new MeshInstance3D
                    {
                        Mesh = new BoxMesh { Size = new Vector3(ww + 0.02f, 0.10f, chord + 0.06f) },
                        MaterialOverride = hazardMat,
                        Position = mid + new Vector3(sg * (hw + ww * 0.5f), 0f, 0f) + up * (wh * cos + 0.04f),
                        Basis = rot
                    });

                    // 4.5 m invisible safety barrier collider so leaps/climbers stay inside the chute
                    Vector3 colWallPos = mid + new Vector3(sg * (hw + ww * 0.5f), 0f, 0f) + up * ((rail * cos - th) * 0.5f);
                    chunk.AddChild(new CollisionShape3D
                    {
                        Position = colWallPos,
                        Basis = rot,
                        Shape = new BoxShape3D { Size = new Vector3(ww, rail * cos + th, chord + 0.08f) }
                    });
                }
            }

            _worldChuteRoot.AddChild(chunk);
            _chunks.Add(chunk);
        }

        private void BuildGate()
        {
            if (_worldChuteRoot == null) return;
            float hw = DesertSlide.Width * 0.5f;
            float ww = WallThickness;
            float px = hw + ww + 0.55f;

            var stoneMat = new StandardMaterial3D { AlbedoColor = new Color(0.44f, 0.39f, 0.32f), Roughness = 0.88f };
            var darkStoneMat = new StandardMaterial3D { AlbedoColor = new Color(0.32f, 0.28f, 0.24f), Roughness = 0.90f };
            var hazardMat = new StandardMaterial3D { AlbedoColor = new Color(0.84f, 0.65f, 0.10f), Roughness = 0.55f };
            var ironMat = new StandardMaterial3D { AlbedoColor = new Color(0.18f, 0.18f, 0.20f), Metallic = 0.65f, Roughness = 0.45f };

            var arch = new StaticBody3D
            {
                Name = "SlideGateArch",
                Position = SurfacePoint(-1f),
                Rotation = new Vector3(0f, _headingRad, 0f)
            };

            for (int sg = -1; sg <= 1; sg += 2)
            {
                Vector3 p = new(sg * px, 2.25f, 0f);
                arch.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(0.6f, 4.7f, 0.6f) }, MaterialOverride = stoneMat, Position = p });
                arch.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(0.78f, 0.1f, 0.78f) }, MaterialOverride = darkStoneMat, Position = new Vector3(sg * px, 4.65f, 0f) });
                arch.AddChild(new CollisionShape3D { Position = p, Shape = new BoxShape3D { Size = new Vector3(0.6f, 4.7f, 0.6f) } });
            }
            arch.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(2f * px + 0.9f, 0.5f, 0.6f) }, MaterialOverride = darkStoneMat, Position = new Vector3(0f, 4.95f, 0f) });

            // Striped barrier arm
            float armLen = 2f * (hw + ww + 0.25f);
            var armBody = new StaticBody3D { Name = "BarrierArm", Position = new Vector3(-(hw + ww + 0.25f), 1.0f, 0f) };
            for (int i = 0; i < 10; i++)
            {
                armBody.AddChild(new MeshInstance3D
                {
                    Mesh = new BoxMesh { Size = new Vector3(armLen / 10f, 0.14f, 0.14f) },
                    MaterialOverride = (i & 1) == 0 ? hazardMat : ironMat,
                    Position = new Vector3((i + 0.5f) * armLen / 10f, 0f, 0f)
                });
            }
            _gateArmCollider = new CollisionShape3D { Position = new Vector3(armLen * 0.5f, 0f, 0f), Shape = new BoxShape3D { Size = new Vector3(armLen, 0.2f, 0.2f) } };
            armBody.AddChild(_gateArmCollider);
            arch.AddChild(armBody);
            _gateArm = armBody;

            _worldChuteRoot.AddChild(arch);
        }

        private void BuildHead()
        {
            if (_worldChuteRoot == null) return;
            float hw = DesertSlide.Width * 0.5f;
            var hazardMat = new StandardMaterial3D { AlbedoColor = new Color(0.84f, 0.65f, 0.10f), Roughness = 0.55f };
            var redMat = new StandardMaterial3D { AlbedoColor = new Color(1f, 0.22f, 0.10f), EmissionEnabled = true, Emission = new Color(1f, 0.2f, 0.1f), EmissionEnergyMultiplier = 1.6f };

            _headNode = new Node3D { Name = "SlideDeployHead", Visible = false };
            _headNode.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(2f * hw + 0.8f, 0.3f, 0.3f) }, MaterialOverride = hazardMat, Position = new Vector3(0f, 0.5f, 0f) });
            for (int sg = -1; sg <= 1; sg += 2)
                _headNode.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(0.22f, 0.22f, 0.22f) }, MaterialOverride = redMat, Position = new Vector3(sg * (hw + 0.4f), 0.75f, 0f) });
            _worldChuteRoot.AddChild(_headNode);
        }

        private void PoseGate(float dt)
        {
            if (_gateArm == null) return;
            float target = State == IslandSlideState.Out && !RetractAsked ? 1f : 0f;
            _gateOpen = Mathf.MoveToward(_gateOpen, target, dt / 0.8f);
            float ease = Mathf.SmoothStep(0f, 1f, Mathf.Clamp(_gateOpen, 0f, 1f));
            _gateArm.Rotation = new Vector3(0f, 0f, Mathf.DegToRad(85f * ease));
            if (_gateArmCollider != null) _gateArmCollider.Disabled = _gateOpen >= 0.5f;
        }

        private bool MouthOccupied()
        {
            IReadOnlyList<Node3D> players = _getPlayers?.Invoke();
            if (players == null) return false;
            for (int i = 0; i < players.Count; i++)
            {
                Node3D p = players[i];
                if (p == null) continue;
                DesertSlide.ToChute(p.GlobalPosition.X, p.GlobalPosition.Z, _x0, _z0, _plan.yaw, out float s, out float t);
                if (s >= -DesertSlide.PadBack - 1f && s <= 3f && Mathf.Abs(t) <= DesertSlide.Width * 0.5f + 1.2f && Mathf.Abs(p.GlobalPosition.Y - _baseY) < 3f)
                    return true;
            }
            return false;
        }

        public bool SlideOccupied()
        {
            IReadOnlyList<Node3D> players = _getPlayers?.Invoke();
            if (players == null) return false;
            for (int i = 0; i < players.Count; i++)
            {
                Node3D p = players[i];
                if (p != null && OnSlide(p.GlobalPosition, 0.8f, 3.5f))
                    return true;
            }
            return false;
        }

        private bool AnyoneNear(Vector3 center, float radius)
        {
            float r2 = radius * radius;
            IReadOnlyList<Node3D> players = _getPlayers?.Invoke();
            if (players != null)
            {
                for (int i = 0; i < players.Count; i++)
                    if (players[i] != null && players[i].GlobalPosition.DistanceSquaredTo(center) <= r2) return true;
            }
            return false;
        }

        private void RelocateBikesOnChute()
        {
            IReadOnlyList<VehicleBikeRig> bikes = _getBikes?.Invoke();
            if (bikes == null) return;
            int n = 0;
            for (int i = 0; i < bikes.Count; i++)
            {
                VehicleBikeRig b = bikes[i];
                if (b == null || b.IsMounted || !OnSlide(b.GlobalPosition, 1.2f, 4f)) continue;
                DesertSlide.ToChute(b.GlobalPosition.X, b.GlobalPosition.Z, _x0, _z0, _plan.yaw, out float onAxis, out _);
                if (onAxis < -0.2f)
                {
                    Vector3 down = b.GlobalPosition;
                    down.Y = _baseY + 0.02f;
                    b.Park(down, b.Rotation.Y);
                    continue;
                }
                float s = _plan.length + 10f + 3.2f * n++;
                Vector3 at = SurfacePoint(s, ((n & 1) == 0 ? 1f : -1f) * 1.6f);
                at.Y = (_getGroundHeight?.Invoke(at.X, at.Z) ?? DesertWorld.Height(at.X, at.Z)) + 0.05f;
                b.Park(at, _headingRad);
            }
        }
    }
}
