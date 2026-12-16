using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using GodotKit;
using Production.Racing;
using Production.Weapons;
using PryingEyes.Deserto;
using PryingEyes.Pista;

namespace DesertPrototype
{
    /// <summary>
    /// Procedural &amp; spatial audio director for Desert mode.
    /// Drives runtime AudioServer buses (Reverb switching 0.45s outdoor &lt;-&gt; 3.6s church/room indoor,
    /// underwater LPF, 12m indoor ceiling silencing), spatial 3D pools via AudioSynth,
    /// surface footsteps &amp; splashes, vehicle RPM synth, campfire/wildlife/island loops,
    /// weapon/gunman/sniper/magic events, and 3-layer adaptive music.
    /// </summary>
    public partial class DesertAudioDirector : Node3D
    {
        public const float IndoorCeilingRay = 12f;
        private const string BusSfx = "DesertSfx";
        private const string BusAmbience = "DesertAmbience";
        private const string BusMusic = "DesertMusic";
        private const string BusMenu = "DesertMenuMusic";

        public AudioSynth Synth { get; set; }
        public IDesertAtmosphereState Atmosphere { get; set; }
        public DesertWildlife Wildlife { get; set; }
        public DesertWeatherVfx WeatherVfx { get; set; }
        public DesertEnemyDirector Enemies { get; set; }
        public Func<Vector3> GetListenerPosition { get; set; }

        public bool IsIndoorActive { get; private set; }
        public bool IsUnderwaterActive { get; private set; }
        public float MusicCombatIntensity { get; private set; }
        public bool MenuMusicActive { get; private set; }

        private DesertMotionEvents _motionEvents;
        private readonly Dictionary<string, string> _weaponSoundById = new(StringComparer.Ordinal);
        private readonly Random _rng = new(20261121);

        // Runtime AudioServer bus & effect tracking (never edits project.godot)
        private int _sfxBusIdx = -1;
        private int _ambBusIdx = -1;
        private int _musBusIdx = -1;
        private AudioEffectReverb _sfxReverb;
        private AudioEffectLowPassFilter _sfxUnderwaterLpf;
        private AudioEffectLowPassFilter _ambUnderwaterLpf;
        private AudioEffectLowPassFilter _musUnderwaterLpf;
        private readonly List<string> _createdBuses = new();

        // Ambient 2D loop players
        private AudioStreamPlayer _windPlayer;
        private AudioStreamPlayer _sandPlayer;
        private AudioStreamPlayer _cricketsPlayer;
        private AudioStreamPlayer _roomTonePlayer;
        private AudioStreamPlayer _organPlayer;
        private AudioStreamPlayer _enginePlayer;
        private AudioStreamPlayer _winchPlayer;

        // Spatial 3D loop players
        private AudioStreamPlayer3D _fireLoop3D;
        private AudioStreamPlayer3D _islandRumble3D;

        // Adaptive Music players
        private AudioStreamPlayer _musExplore;
        private AudioStreamPlayer _musDrums;
        private AudioStreamPlayer _musBass;
        private AudioStreamPlayer _musTension;
        private AudioStreamPlayer _musBoss;
        private AudioStreamPlayer _musSting;
        private AudioStreamPlayer _musMenu;

        private float _cawTimer = 4f;
        private float _howlTimer = 11f;
        private float _engineIdleHold = 0f;
        private string _currentEngineVoice = "";
        private DesertBikeEntry _vehicle;
        private float _vehicleRevs, _vehicleThrottle;

        // split screen: an engine per machine another player is on
        private sealed class OtherEngine
        {
            public AudioStreamPlayer3D Player;
            public string Voice = "";
            public float Hold;
        }
        private readonly Dictionary<Node3D, OtherEngine> _otherEngines = new();
        public int OtherEnginesRunning => _otherEngines.Values.Count(e => IsInstanceValid(e.Player) && e.Player.Playing);
        private bool _wasInCombat = false;
        private float _combatCoolTimer = 0f;
        private int _stepSeed = 1;

        public override void _Ready()
        {
            if (Synth == null)
            {
                Synth = new AudioSynth { Name = "AudioSynth" };
                AddChild(Synth);
            }
            Synth.SetWindEnabled(false); // DesertAudioDirector drives routed wind on DesertAmbience
            // four players' shots, their bullets striking and their brass falling: more voices than the default sixteen
            Synth.EnsurePool(32);

            IndexWeaponSounds();
            SetupRuntimeAudioBuses();
            BuildLoopPlayers();
            PrewarmCommonClips();
        }

        public void BindMotionEvents(DesertMotionEvents events)
        {
            if (_motionEvents != null)
            {
                _motionEvents.OnFootstep -= HandleFootstep;
                _motionEvents.OnLanded -= HandleLanded;
                _motionEvents.OnSwimStroke -= HandleSwimStroke;
                _motionEvents.OnVehicleTick -= HandleVehicleTick;
                _motionEvents.OnVehicleImpact -= HandleVehicleImpact;
            }
            _motionEvents = events;
            if (_motionEvents != null)
            {
                _motionEvents.OnFootstep += HandleFootstep;
                _motionEvents.OnLanded += HandleLanded;
                _motionEvents.OnSwimStroke += HandleSwimStroke;
                _motionEvents.OnVehicleTick += HandleVehicleTick;
                _motionEvents.OnVehicleImpact += HandleVehicleImpact;
            }
        }

        public override void _ExitTree()
        {
            BindMotionEvents(null);
            // Clean up dynamically added buses in reverse index order
            for (int i = _createdBuses.Count - 1; i >= 0; i--)
            {
                int idx = AudioServer.GetBusIndex(_createdBuses[i]);
                if (idx > 0)
                    AudioServer.RemoveBus(idx);
            }
            _createdBuses.Clear();
        }

        private void IndexWeaponSounds()
        {
            var defs = DesertCatalog.WeaponDefinitions;
            for (int i = 0; i < defs.Length; i++)
            {
                WeaponDef d = defs[i];
                if (!string.IsNullOrEmpty(d.id))
                    _weaponSoundById[d.id] = string.IsNullOrEmpty(d.snd) ? "rifle" : d.snd;
            }
        }

        private void SetupRuntimeAudioBuses()
        {
            _sfxBusIdx = EnsureBus(BusSfx);
            _ambBusIdx = EnsureBus(BusAmbience);
            _musBusIdx = EnsureBus(BusMusic);
            EnsureBus(BusMenu);

            _sfxReverb = new AudioEffectReverb
            {
                RoomSize = 0.25f,
                Damping = 0.55f,
                Spread = 0.8f,
                Wet = 0.08f,
                Dry = 1.0f
            };
            _sfxUnderwaterLpf = new AudioEffectLowPassFilter { CutoffHz = 520f, Resonance = 0.7f };
            AudioServer.AddBusEffect(_sfxBusIdx, _sfxReverb, 0);
            AudioServer.AddBusEffect(_sfxBusIdx, _sfxUnderwaterLpf, 1);
            AudioServer.SetBusEffectEnabled(_sfxBusIdx, 1, false);

            _ambUnderwaterLpf = new AudioEffectLowPassFilter { CutoffHz = 460f, Resonance = 0.7f };
            AudioServer.AddBusEffect(_ambBusIdx, _ambUnderwaterLpf, 0);
            AudioServer.SetBusEffectEnabled(_ambBusIdx, 0, false);

            _musUnderwaterLpf = new AudioEffectLowPassFilter { CutoffHz = 600f, Resonance = 0.7f };
            AudioServer.AddBusEffect(_musBusIdx, _musUnderwaterLpf, 0);
            AudioServer.SetBusEffectEnabled(_musBusIdx, 0, false);
        }

        private int EnsureBus(string name)
        {
            int idx = AudioServer.GetBusIndex(name);
            if (idx >= 0) return idx;
            idx = AudioServer.BusCount;
            AudioServer.AddBus(idx);
            AudioServer.SetBusName(idx, name);
            AudioServer.SetBusSend(idx, "Master");
            _createdBuses.Add(name);
            return idx;
        }

        private void BuildLoopPlayers()
        {
            _windPlayer = Make2DLoop("WindLoop", BusAmbience, Synth.GetOrBuild("wind_loop", () => AudioSynth.BuildWindLoopWav(10)));
            _sandPlayer = Make2DLoop("SandLoop", BusAmbience, Synth.GetOrBuild("sand_loop", () => AudioSynth.BuildSandHissLoopWav(21)));
            _cricketsPlayer = Make2DLoop("CricketsLoop", BusAmbience, Synth.GetOrBuild("crickets_loop", () => AudioSynth.BuildCricketsLoopWav(22)));
            _roomTonePlayer = Make2DLoop("RoomToneLoop", BusAmbience, Synth.GetOrBuild("room_tone", AudioSynth.BuildRoomToneLoopWav));
            _organPlayer = Make2DLoop("OrganDroneLoop", BusAmbience, Synth.GetOrBuild("organ_drone", AudioSynth.BuildOrganDroneLoopWav));
            _winchPlayer = Make2DLoop("WinchLoop", BusSfx, Synth.GetOrBuild("winch_loop", AudioSynth.BuildRopeWinchLoopWav), autoplay: false);

            _enginePlayer = new AudioStreamPlayer
            {
                Name = "VehicleEngineLoop",
                Bus = BusSfx,
                VolumeDb = -80f,
                Autoplay = false
            };
            AddChild(_enginePlayer);

            _fireLoop3D = new AudioStreamPlayer3D
            {
                Name = "Campfire3D",
                Bus = BusAmbience,
                Stream = Synth.GetOrBuild("fire_loop", () => AudioSynth.BuildFireCrackleLoopWav(23)),
                UnitSize = 2.5f,
                MaxDistance = 28f,
                VolumeDb = -80f
            };
            AddChild(_fireLoop3D);

            _islandRumble3D = new AudioStreamPlayer3D
            {
                Name = "IslandRumble3D",
                Bus = BusAmbience,
                Stream = Synth.GetOrBuild("island_rumble", AudioSynth.BuildIslandRumbleLoopWav),
                UnitSize = 40f,
                MaxDistance = 700f,
                VolumeDb = -80f
            };
            AddChild(_islandRumble3D);

            _musExplore = Make2DLoop("MusicExplore", BusMusic, null, autoplay: false);
            _musDrums = Make2DLoop("MusicDrums", BusMusic, null, autoplay: false);
            _musBass = Make2DLoop("MusicBass", BusMusic, null, autoplay: false);
            _musTension = Make2DLoop("MusicTension", BusMusic, null, autoplay: false);
            _musBoss = Make2DLoop("MusicBoss", BusMusic, null, autoplay: false);
            _musSting = new AudioStreamPlayer { Name = "MusicSting", Bus = BusMusic, VolumeDb = -8f };
            AddChild(_musSting);
            _musMenu = Make2DLoop("MusicMenuWaltz", BusMenu, null, autoplay: false);
            bool pirateTheme = PryingEyes.Edition.Pirate;
            System.Threading.Tasks.Task.Run(() => AudioSynth.BuildMenuWaltzLoopWav(pirateTheme)).ContinueWith(t =>
            {
                if (t.IsCompletedSuccessfully) CallDeferred(MethodName.OnMenuMusicReady, t.Result);
            });
            System.Threading.Tasks.Task.Run(() => AudioSynth.BuildMusicExploreLoopWav(pirateTheme)).ContinueWith(t =>
            {
                if (t.IsCompletedSuccessfully) CallDeferred(MethodName.OnExploreMusicReady, t.Result);
            });
            System.Threading.Tasks.Task.Run(() => (
                AudioSynth.BuildMusicDrumsLoopWav(pirateTheme),
                AudioSynth.BuildMusicBassLoopWav(pirateTheme),
                AudioSynth.BuildMusicTensionLoopWav(pirateTheme),
                AudioSynth.BuildMusicBossLoopWav(pirateTheme)
            )).ContinueWith(t =>
            {
                if (t.IsCompletedSuccessfully)
                    CallDeferred(MethodName.OnCombatMusicReady, t.Result.Item1, t.Result.Item2, t.Result.Item3, t.Result.Item4);
            });
        }

        private void OnMenuMusicReady(AudioStreamWav wav)
        {
            if (!IsInstanceValid(_musMenu)) return;
            _musMenu.Stream = wav;
            if (MenuMusicActive && !_musMenu.Playing) _musMenu.Play();
        }

        private void OnExploreMusicReady(AudioStreamWav wav)
        {
            if (!IsInstanceValid(_musExplore)) return;
            _musExplore.Stream = wav;
            _musExplore.Play();
        }

        private void OnCombatMusicReady(AudioStreamWav drums, AudioStreamWav bass, AudioStreamWav tension, AudioStreamWav boss)
        {
            if (!IsInstanceValid(_musDrums)) return;
            _musDrums.Stream = drums;
            _musBass.Stream = bass;
            _musTension.Stream = tension;
            _musBoss.Stream = boss;
            // start all four together so they stay sample-locked
            _musDrums.Play(0f);
            _musBass.Play(0f);
            _musTension.Play(0f);
            _musBoss.Play(0f);
        }

        private AudioStreamPlayer Make2DLoop(string name, string bus, AudioStreamWav wav, bool autoplay = true)
        {
            var p = new AudioStreamPlayer
            {
                Name = name,
                Bus = bus,
                Stream = wav,
                VolumeDb = -80f,
                Autoplay = autoplay
            };
            AddChild(p);
            return p;
        }

        private void PrewarmCommonClips()
        {
            Synth.GetOrBuild("hit_tick", AudioSynth.BuildHitTickWav);
            Synth.GetOrBuild("kill_thunk", AudioSynth.BuildKillThunkWav);
            Synth.GetOrBuild("hurt", AudioSynth.BuildHurtWav);
            Synth.GetOrBuild("scope_tone", AudioSynth.BuildScopeToneWav);
            Synth.GetOrBuild("bell", AudioSynth.BuildBellTollWav);
            Synth.GetOrBuild("boss_roar", () => AudioSynth.BuildBossRoarWav(44));
            Synth.GetOrBuild("blast", () => AudioSynth.BuildBlastWav(103));
            if (PryingEyes.Edition.Pirate)
                foreach (string cue in CorsairAudio.Names) CorsairAudio.Get(Synth, cue);
            // a few milliseconds now, so that the first shot at a wall does not stall the game
            for (int i = 0; i < ImpactFx.SurfaceCount; i++) ImpactClip((ImpactSurface)i);
            RicochetClip();
        }

        private readonly AudioStreamWav[][] _impactClips = new AudioStreamWav[ImpactFx.SurfaceCount][];
        private AudioStreamWav[] _ricochetClips;

        /// <summary>One of the three strikes of a family (Unity's seeds: 500 + family * 10 + variant).</summary>
        private AudioStreamWav ImpactClip(ImpactSurface surface)
        {
            int i = Math.Clamp((int)surface, 0, ImpactFx.SurfaceCount - 1);
            if (_impactClips[i] == null)
            {
                var set = new AudioStreamWav[3];
                for (int k = 0; k < 3; k++) set[k] = AudioSynth.BuildSurfaceHitWav((ImpactSurface)i, 500 + i * 10 + k);
                _impactClips[i] = set;
            }
            return _impactClips[i][_rng.Next(0, 3)];
        }

        private AudioStreamWav RicochetClip()
        {
            _ricochetClips ??= new[] { AudioSynth.BuildRicochetWav(600), AudioSynth.BuildRicochetWav(601) };
            return _ricochetClips[_rng.Next(0, 2)];
        }

        /// <summary>How far an event carries (Unity's distances): a bullet's strike 30 m, full within 1.5 m; a ricochet 35 m,
        /// within 2 m; falling brass 14 m, within 1 m; everything else 95 m, within 5 m.</summary>
        private static (float unit, float reach) ReachOf(string id) =>
            id.StartsWith("impact_", StringComparison.Ordinal) ? (1.5f, 30f)
            : id == "ricochet" ? (2f, 35f)
            : id == "casing" || id == "casing_shell" ? (1f, 14f)
            : id == "corsair_macaw" ? (10f, 105f)
            : id is "corsair_bomb_blast" or "corsair_keg_blast" ? (12f, 135f)
            : id is "corsair_fuse" or "corsair_ratchet" ? (7f, 45f)
            : (5f, 95f);

        public void SetMenuMode(bool active)
        {
            MenuMusicActive = active;
            if (active && _musMenu != null && !_musMenu.Playing)
                _musMenu.Play();
        }

        /// <summary>Where the cathedral's own frame sits: zero on the sand, the island's deck while it flies.</summary>
        public Vector3 CathedralOrigin { get; set; }

        private bool NearCathedral(Vector3 listener, float within) =>
            MathF.Abs(listener.Y - CathedralOrigin.Y) < 45f &&
            DesertWorld.DistToCathedral(listener.X - CathedralOrigin.X, listener.Z - CathedralOrigin.Z) < within;

        /// <summary>The rumble of the island on the march, from under the plateau: <paramref name="march"/> is 0 while it stands.</summary>
        public void SetIslandPosition(Vector3 islandPos, float march)
        {
            if (_islandRumble3D == null) return;
            if (march > 0.01f)
            {
                _islandRumble3D.GlobalPosition = islandPos;
                _islandRumble3D.VolumeDb = -5f + LinearToDb(march);
                _islandRumble3D.PitchScale = 0.85f + 0.2f * march;
                if (!_islandRumble3D.Playing) _islandRumble3D.Play();
            }
            else if (_islandRumble3D.Playing)
            {
                _islandRumble3D.Stop();
            }
        }

        public void SetRopeWinchActive(bool active)
        {
            if (_winchPlayer == null) return;
            if (active && !_winchPlayer.Playing)
            {
                _winchPlayer.VolumeDb = -10f;
                _winchPlayer.Play();
            }
            else if (!active && _winchPlayer.Playing)
            {
                _winchPlayer.Stop();
            }
        }

        public void PlayRockGroan(Vector3 pos, float volume, float pitch)
        {
            int k = _rng.Next(0, 3);
            var wav = Synth.GetOrBuild($"rock_groan_{k}", () => AudioSynth.BuildRockGroanWav(810 + k * 4));
            Synth.PlayAt(wav, pos, volumeDb: -2f + LinearToDb(volume), pitch: pitch, unitSize: 55f, maxDistance: 700f, bus: BusSfx);
        }

        public void PlayRopeStrain(Vector3 pos, float volume, float pitch)
        {
            int k = _rng.Next(0, 3);
            var wav = Synth.GetOrBuild($"rope_strain_{k}", () => AudioSynth.BuildRopeStrainWav(820 + k * 4));
            Synth.PlayAt(wav, pos, volumeDb: -3f + LinearToDb(volume), pitch: pitch, unitSize: 4f, maxDistance: 100f, bus: BusSfx);
        }

        /// <summary>The haulers' call, one voice or three: faint from the island over them, loud beside them.</summary>
        public void PlayHaulCall(Vector3 pos, int voices, float pitch)
        {
            int k = _rng.Next(0, 3);
            var wav = Synth.GetOrBuild($"haul_call_{voices}_{k}", () => AudioSynth.BuildHaulCallWav(830 + k * 4, voices));
            Synth.PlayAt(wav, pos, volumeDb: -2f, pitch: pitch, unitSize: 26f, maxDistance: 480f, bus: BusSfx);
        }

        // ------------------------------------------------------------------ Event Router
        public void PlayEvent(string id, Vector3 pos, float volume = 1f, float pitch = 1f)
        {
            if (Synth == null || string.IsNullOrEmpty(id)) return;
            float volDb = LinearToDb(Math.Clamp(volume, 0.01f, 2f));
            bool is2D = pos == Vector3.Zero;

            AudioStreamWav wav = ResolveClip(id);
            if (wav == null) return;

            if (is2D)
            {
                Synth.PlayUi(wav, volDb, pitch, BusSfx);
                return;
            }
            (float unit, float reach) = ReachOf(id);
            Synth.PlayAt(wav, pos, volDb, pitch, unitSize: unit, maxDistance: reach, bus: BusSfx);
        }

        /// <summary>A shot far off: it carries further than the other effects, and arrives late.</summary>
        public void PlayDistant(string id, Vector3 pos, float volume, float pitch, float reach, float delay)
        {
            if (Synth == null || string.IsNullOrEmpty(id)) return;
            AudioStreamWav wav = ResolveClip(id);
            if (wav == null) return;
            float volDb = LinearToDb(Math.Clamp(volume, 0.01f, 2f));
            void Play() => Synth.PlayAt(wav, pos, volDb, pitch, unitSize: reach > 200f ? 18f : 7f, maxDistance: reach, bus: BusSfx);
            if (delay <= 0f) Play();
            else GetTree().CreateTimer(delay).Timeout += () =>
            {
                if (IsInstanceValid(this)) Play();
            };
        }

        /// <summary>The settings' volume sliders, 0..1.</summary>
        public void SetVolumes(float master, float effects, float music, float ambience, float menu)
        {
            void Set(int bus, float v)
            {
                if (bus >= 0) AudioServer.SetBusVolumeDb(bus, v <= 0.001f ? -80f : Mathf.LinearToDb(v));
            }
            Set(0, master);
            Set(AudioServer.GetBusIndex(BusSfx), effects);
            Set(AudioServer.GetBusIndex(BusMusic), music);
            Set(AudioServer.GetBusIndex(BusAmbience), ambience);
            Set(AudioServer.GetBusIndex(BusMenu), menu * music);
        }

        public void PlayUiClick() =>
            Synth.PlayUi(Synth.GetOrBuild("mech_click", () => AudioSynth.BuildMechWav("click", 3)), -14f, 1.35f, BusSfx);

        public void PlayUiHover() =>
            Synth.PlayUi(Synth.GetOrBuild("ui_hover", AudioSynth.BuildUiHoverWav), -18f, 0.96f + (float)_rng.NextDouble() * 0.08f, BusSfx);

        public void PlayHitConfirm(bool kill)
        {
            AudioStreamWav wav = kill
                ? Synth.GetOrBuild("kill_thunk", AudioSynth.BuildKillThunkWav)
                : Synth.GetOrBuild("hit_tick", AudioSynth.BuildHitTickWav);
            Synth.PlayUi(wav, kill ? -4f : -6f, kill ? 1f : 1.05f, BusSfx);
        }

        public void PlayPlayerHurt()
        {
            Synth.PlayUi(Synth.GetOrBuild("hurt", AudioSynth.BuildHurtWav), -3f, 0.96f + (float)_rng.NextDouble() * 0.08f, BusSfx);
        }

        private AudioStreamWav ResolveClip(string id)
        {
            if (id.StartsWith("corsair_", StringComparison.Ordinal)) return CorsairAudio.Get(Synth, id);
            if (id.EndsWith("_sup", StringComparison.Ordinal))
            {
                string set = id[..^4];
                return Synth.GetOrBuild($"gun_{set}_sup", () => AudioSynth.BuildGunshotWav(set, 42, suppressed: true));
            }
            if (_weaponSoundById.TryGetValue(id, out string gunSet))
                return Synth.GetOrBuild($"gun_{gunSet}", () => AudioSynth.BuildGunshotWav(gunSet, 42, suppressed: false));

            switch (id)
            {
                case "pistol":
                case "pistol45":
                case "revolver":
                case "magnum":
                case "smg":
                case "smg45":
                case "ak":
                case "br":
                case "lever":
                case "sniper":
                case "amr":
                case "shotgun":
                case "lmg":
                case "flame":
                case "beam":
                case "spine":
                case "rifle":
                    return Synth.GetOrBuild($"gun_{id}", () => AudioSynth.BuildGunshotWav(id, 42, suppressed: false));

                case "draw":
                case "holster":
                case "magout":
                case "magin":
                case "boltfwd":
                case "slidefwd":
                case "boltup":
                case "boltback":
                case "pumpback":
                case "leverdown":
                case "shellin":
                case "dry":
                case "click":
                case "reload":
                case "book_no":
                    return Synth.GetOrBuild($"mech_{id}", () => AudioSynth.BuildMechWav(id, 17));

                case "knife_swish":
                    return Synth.GetOrBuild("knife_swish", () => AudioSynth.BuildKnifeSwishWav(101));
                case "knife_stab":
                    return Synth.GetOrBuild("knife_stab", () => AudioSynth.BuildKnifeStabWav(102));
                case "blast":
                    return Synth.GetOrBuild("blast", () => AudioSynth.BuildBlastWav(103));
                case "whizz":
                    return Synth.GetOrBuild($"whizz_{_rng.Next(0, 4)}", () => AudioSynth.BuildWhizzWav(910 + _rng.Next(0, 8)));
                case "scope_tone":
                case "scope_glint":
                case "sniper_lock":
                    return Synth.GetOrBuild("scope_tone", AudioSynth.BuildScopeToneWav);
                case "bell":
                    return Synth.GetOrBuild("bell", AudioSynth.BuildBellTollWav);
                case "whistle":
                    return Synth.GetOrBuild("whistle", BuildWhistleWav);
                case "boss_roar":
                    return Synth.GetOrBuild("boss_roar", () => AudioSynth.BuildBossRoarWav(44));
                case "rattle":
                    return Synth.GetOrBuild($"rattle_{_rng.Next(0, 3)}", () => AudioSynth.BuildThroatRattleWav(940 + _rng.Next(0, 9)));
                case "casing":
                    return Synth.GetOrBuild("casing_brass", () => AudioSynth.BuildCasingDropWav("rifle", 11));
                case "casing_shell":
                    return Synth.GetOrBuild("casing_shell", () => AudioSynth.BuildCasingDropWav("shell", 12));

                // bullets striking the world (ImpactFx.SoundOf) and glancing off it
                case "impact_plaster": return ImpactClip(ImpactSurface.Plaster);
                case "impact_stone": return ImpactClip(ImpactSurface.Stone);
                case "impact_tile": return ImpactClip(ImpactSurface.Tile);
                case "impact_wood": return ImpactClip(ImpactSurface.Wood);
                case "impact_metal": return ImpactClip(ImpactSurface.Metal);
                case "impact_fabric": return ImpactClip(ImpactSurface.Fabric);
                case "impact_glass": return ImpactClip(ImpactSurface.Glass);
                case "impact_sand": return ImpactClip(ImpactSurface.Sand);
                case "impact_earth": return ImpactClip(ImpactSurface.Earth);
                case "impact_water": return ImpactClip(ImpactSurface.Water);
                case "ricochet": return RicochetClip();

                case "magia_gesto":
                case "magia_scintille":
                    return Synth.GetOrBuild("magia_gesto", () => AudioSynth.BuildMagicElementWav("magia_gesto"));
                case "pickup_essence":
                    return Synth.GetOrBuild("pickup_essence", () => AudioSynth.BuildPickupChimeWav("pickup_essence"));
                case "magia_fuoco":
                case "magia_fulmine":
                case "magia_gelo":
                case "magia_sangue":
                case "magia_essenza":
                    return Synth.GetOrBuild(id, () => AudioSynth.BuildMagicElementWav(id));

                case "pickup_relic":
                case "pickup_med":
                case "powerup":
                    return Synth.GetOrBuild(id, () => AudioSynth.BuildPickupChimeWav(id));

                default:
                    return Synth.GetOrBuild("mech_click", () => AudioSynth.BuildMechWav("click", 3));
            }
        }

        /// <summary>The usher's brass whistle (Unity SoundGen.Whistle): two blasts, the second longer, the pea trilling,
        /// some breath and the echo of a hall.</summary>
        private static AudioStreamWav BuildWhistleWav()
        {
            const int rate = AudioSynth.SampleRate;
            var rng = new Random(41);
            var s = new float[(int)(1.5f * rate)];
            AudioSynth.Biquad breath = AudioSynth.Biquad.BandPass(3300f, 1.4f);
            double ph = 0, ph2 = 0;
            foreach (var (start, length) in new[] { (0.02f, 0.30f), (0.42f, 0.62f) })
            {
                int first = (int)(start * rate), n = (int)(length * rate);
                for (int k = 0; k < n && first + k < s.Length; k++)
                {
                    float t = (float)k / rate;
                    float env = Mathf.SmoothStep(0f, 0.015f, t) * (1f - Mathf.SmoothStep(length - 0.06f, length, t));
                    float trill = 0.55f + 0.45f * MathF.Sin(MathF.Tau * 36f * t);
                    float f = 2850f + 120f * MathF.Sin(MathF.Tau * 36f * t + 1f) + 90f * MathF.Min(1f, t / 0.12f);
                    ph += f / rate;
                    ph2 += f * 2.01f / rate;
                    float tone = MathF.Sin(MathF.Tau * (float)(ph - Math.Floor(ph))) + 0.28f * MathF.Sin(MathF.Tau * (float)(ph2 - Math.Floor(ph2)));
                    float air = breath.Run((float)(rng.NextDouble() * 2.0 - 1.0)) * 0.6f;
                    s[first + k] += (tone * trill * 0.5f + air * (0.5f + 0.5f * trill)) * env;
                }
            }
            var dry = (float[])s.Clone();
            foreach (var (delay, gain) in new[] { (0.09f, 0.32f), (0.21f, 0.16f) })
            {
                int d = (int)(delay * rate);
                for (int i = d; i < s.Length; i++) s[i] += dry[i - d] * gain;
            }
            AudioSynth.Normalize(s, 0.75f);
            return AudioSynth.ToWav(s);
        }

        // ------------------------------------------------------------------ Per-Frame Update
        public override void _Process(double delta)
        {
            float dt = (float)delta;
            if (dt <= 0f) return;

            Vector3 listener = GetListenerPosition != null ? GetListenerPosition() : Vector3.Zero;
            UpdateAtmosphereAndEffects(listener, dt);
            UpdateSpatialLoops(listener, dt);
            UpdateVehicleDecay(dt);
            UpdateAdaptiveMusic(dt);
        }

        private void UpdateAtmosphereAndEffects(Vector3 listener, float dt)
        {
            bool indoor = Atmosphere != null ? Atmosphere.Indoor : ProbeIndoorCeiling(listener);
            bool underwater = Atmosphere != null && Atmosphere.Underwater;
            IsIndoorActive = indoor;
            IsUnderwaterActive = underwater;

            // Underwater LPF across buses
            if (_sfxBusIdx >= 0) AudioServer.SetBusEffectEnabled(_sfxBusIdx, 1, underwater);
            if (_ambBusIdx >= 0) AudioServer.SetBusEffectEnabled(_ambBusIdx, 0, underwater);
            if (_musBusIdx >= 0) AudioServer.SetBusEffectEnabled(_musBusIdx, 0, underwater);

            // Dynamic Reverb Switching: 0.45s outdoor <-> 3.6s cathedral / 1.2s room hum
            if (_sfxReverb != null)
            {
                bool nearCathedral = NearCathedral(listener, 60f);
                float targetRoom = indoor ? (nearCathedral ? 0.88f : 0.56f) : 0.25f;
                float targetWet = indoor ? (nearCathedral ? 0.28f : 0.16f) : 0.08f;
                float targetDamp = indoor ? (nearCathedral ? 0.35f : 0.48f) : 0.58f;

                float k = Math.Clamp(dt * 4f, 0f, 1f);
                _sfxReverb.RoomSize = Mathf.Lerp(_sfxReverb.RoomSize, targetRoom, k);
                _sfxReverb.Wet = Mathf.Lerp(_sfxReverb.Wet, targetWet, k);
                _sfxReverb.Damping = Mathf.Lerp(_sfxReverb.Damping, targetDamp, k);
            }

            // 12m indoor ceiling silencing of outdoor ambience
            float wind = Atmosphere != null ? Atmosphere.WindIntensity : 0.25f;
            float storm = Atmosphere != null ? Atmosphere.StormIntensity : 0f;
            float night = Atmosphere != null ? Atmosphere.Night : 0f;

            BiomeMix biome = DesertBiomes.At(listener.X, listener.Z, DesertWorld.Seed);
            float outdoorGain = indoor || underwater ? 0f : 1f;
            float targetWindDb = outdoorGain > 0f ? Mathf.Lerp(-24f, -8f, Math.Clamp(wind * 0.65f + storm * 0.5f, 0f, 1f)) : -80f;
            float targetSandDb = outdoorGain > 0f && biome.Desert > 0.05f && (wind > 0.2f || storm > 0.05f)
                ? Mathf.Lerp(-34f, -12f, Math.Clamp(wind * 0.4f + storm * 0.7f, 0f, 1f)) + LinearToDb(biome.Desert)
                : -80f;
            float cricketLevel = outdoorGain * Math.Clamp(night * (1f - storm * 1.4f), 0f, 1f) * (1f - 0.6f * wind) * (1f - biome.Ice);
            float targetCrickDb = cricketLevel > 0.05f ? Mathf.Lerp(-32f, -14f, cricketLevel) : -80f;

            bool nearCathedralRoom = !PryingEyes.Edition.Pirate && NearCathedral(listener, 65f);
            float targetRoomDb = indoor && !nearCathedralRoom ? -16f : -80f;
            float targetOrganDb = indoor && nearCathedralRoom ? -15f : -80f;

            SmoothVolume(_windPlayer, targetWindDb, dt * 3f);
            SmoothVolume(_sandPlayer, targetSandDb, dt * 3f);
            SmoothVolume(_cricketsPlayer, targetCrickDb, dt * 2f);
            SmoothVolume(_roomTonePlayer, targetRoomDb, dt * 2.5f);
            SmoothVolume(_organPlayer, targetOrganDb, dt * 1.8f);
        }

        private void UpdateSpatialLoops(Vector3 listener, float dt)
        {
            // Nearest campfire crackle
            if (_fireLoop3D != null)
            {
                if (!IsIndoorActive && WeatherVfx != null && WeatherVfx.NearestBurningFire(listener, out Vector3 firePos, out float fireInt) && fireInt > 0.04f)
                {
                    _fireLoop3D.GlobalPosition = firePos;
                    SmoothVolume3D(_fireLoop3D, Mathf.Lerp(-20f, -6f, fireInt), dt * 4f);
                    if (!_fireLoop3D.Playing) _fireLoop3D.Play();
                }
                else
                {
                    SmoothVolume3D(_fireLoop3D, -80f, dt * 4f);
                    if (_fireLoop3D.VolumeDb <= -72f && _fireLoop3D.Playing) _fireLoop3D.Stop();
                }
            }

            if (IsIndoorActive || IsUnderwaterActive) return;

            float daylight = Atmosphere != null ? Atmosphere.Daylight : 1f;
            float night = Atmosphere != null ? Atmosphere.Night : 0f;
            float storm = Atmosphere != null ? Atmosphere.StormIntensity : 0f;

            // Daytime circling vulture caws, now and then, never in a storm
            if (daylight > 0.3f && storm < 0.25f && Wildlife != null)
            {
                _cawTimer -= dt;
                if (_cawTimer <= 0f)
                {
                    _cawTimer = 13f + (float)_rng.NextDouble() * 21f;
                    if (Wildlife.NearestFlock(listener, bats: false, out Vector3 flockPos, out float alt) &&
                        new Vector2(flockPos.X - listener.X, flockPos.Z - listener.Z).Length() <= 240f)
                    {
                        var wav = Synth.GetOrBuild($"caw_{_rng.Next(0, 3)}", () => AudioSynth.BuildCawWav(500 + _rng.Next(0, 9)));
                        Synth.PlayAt(wav, flockPos + Vector3.Up * alt, -7f, 0.88f + (float)_rng.NextDouble() * 0.2f, 14f, 190f, BusAmbience);
                    }
                }
            }

            // A coyote far off in the dead of night, rarely
            if (night > 0.8f && storm < 0.3f)
            {
                _howlTimer -= dt;
                if (_howlTimer <= 0f)
                {
                    _howlTimer = 75f + (float)_rng.NextDouble() * 95f;
                    float a = (float)_rng.NextDouble() * MathF.Tau;
                    float dist = 120f + (float)_rng.NextDouble() * 90f;
                    Vector3 howlPos = listener + new Vector3(MathF.Cos(a) * dist, 2f, MathF.Sin(a) * dist);
                    var wav = Synth.GetOrBuild($"howl_{_rng.Next(0, 3)}", () => AudioSynth.BuildHowlWav(600 + _rng.Next(0, 9)));
                    Synth.PlayAt(wav, howlPos, -9f, 0.92f + (float)_rng.NextDouble() * 0.14f, 40f, 320f, BusAmbience);
                }
            }
        }

        private void UpdateAdaptiveMusic(float dt)
        {
            if (MenuMusicActive)
            {
                if (_musMenu != null && _musMenu.Stream != null && !_musMenu.Playing) _musMenu.Play();
                SmoothVolume(_musMenu, -11f, dt * 2.5f);
                SmoothVolume(_musExplore, -80f, dt * 3f);
                SmoothVolume(_musDrums, -80f, dt * 3f);
                SmoothVolume(_musBass, -80f, dt * 3f);
                SmoothVolume(_musTension, -80f, dt * 3f);
                SmoothVolume(_musBoss, -80f, dt * 3f);
                return;
            }
            SmoothVolume(_musMenu, -80f, dt * 3f);
            if (_musMenu != null && _musMenu.VolumeDb <= -72f && _musMenu.Playing) _musMenu.Stop();

            bool inCombat = Enemies != null && Enemies.AwakeEnemyCount > 0;
            bool bossActive = Enemies != null && Enemies.CurrentHudBoss.Visible;
            if (inCombat || bossActive) _combatCoolTimer = 3.5f;
            else if (_combatCoolTimer > 0f) _combatCoolTimer -= dt;

            bool combatActive = inCombat || bossActive || _combatCoolTimer > 0f;
            if (_wasInCombat && !combatActive)
            {
                if (_musSting != null)
                {
                    bool pirate = PryingEyes.Edition.Pirate;
                    _musSting.Stream = Synth.GetOrBuild(pirate ? "mus_cleared_pirate" : "mus_cleared",
                        () => AudioSynth.BuildMusicClearedStingWav(pirate));
                    _musSting.VolumeDb = -9f;
                    _musSting.Play();
                }
            }
            _wasInCombat = combatActive;

            float target = combatActive
                ? Math.Clamp((bossActive ? 0.85f : 0.45f) + (Enemies != null ? Enemies.AwakeEnemyCount * 0.12f : 0f), 0f, 1f)
                : 0f;
            MusicCombatIntensity = Mathf.MoveToward(MusicCombatIntensity, target, dt * 0.7f);

            float exploreDb = MusicCombatIntensity < 0.35f
                ? Mathf.Lerp(IsIndoorActive ? -23f : -16f, -38f, MusicCombatIntensity / 0.35f)
                : -80f;
            SmoothVolume(_musExplore, exploreDb, dt * 1.8f);
            SmoothVolume(_musDrums, MusicCombatIntensity > 0.08f ? Mathf.Lerp(-36f, -12f, MusicCombatIntensity) : -80f, dt * 2.5f);
            SmoothVolume(_musBass, MusicCombatIntensity > 0.24f ? Mathf.Lerp(-36f, -13f, MusicCombatIntensity) : -80f, dt * 2.5f);
            SmoothVolume(_musTension, MusicCombatIntensity > 0.48f ? Mathf.Lerp(-34f, -13.5f, MusicCombatIntensity) : -80f, dt * 2.5f);
            SmoothVolume(_musBoss, bossActive || MusicCombatIntensity > 0.85f ? -12.5f : -80f, dt * 2.0f);
        }

        /// <summary>What the rider sits on and how hard it is revving, for the engine's voice.</summary>
        public void SetVehicle(DesertBikeEntry vehicle, float revs, float throttle)
        {
            _vehicle = vehicle;
            _vehicleRevs = revs;
            _vehicleThrottle = throttle;
        }

        // ------------------------------------------------------------------ Motion & Vehicle Handlers
        public void PlayHookShot(Vector3 at) =>
            Synth.PlayAt(Synth.GetOrBuild("hook_shot", () => AudioSynth.BuildKnifeSwishWav(7)), at, -7f, 1.26f, unitSize: 3f, maxDistance: 40f, bus: BusSfx);

        public void PlayHookBite(Vector3 at) =>
            Synth.PlayAt(Synth.GetOrBuild("hook_bite", () => AudioSynth.BuildHookBiteWav()), at, -3f, 0.95f + (float)_rng.NextDouble() * 0.1f, unitSize: 16f, maxDistance: 110f, bus: BusSfx);

        private void HandleFootstep(Vector3 pos, DesertSurfaceKind surface, bool sprinting, bool crouched)
        {
            int surfIdx = surface switch
            {
                DesertSurfaceKind.Sand => 3,
                DesertSurfaceKind.Meadow => 1,
                DesertSurfaceKind.Forest => 1,
                DesertSurfaceKind.Wood => 2,
                DesertSurfaceKind.Water => 4,
                DesertSurfaceKind.Ice => 5,
                DesertSurfaceKind.Metal => 6,
                DesertSurfaceKind.Carpet => 7,
                _ => 0
            };
            int variant = _stepSeed++ & 7;
            var wav = Synth.GetOrBuild($"step_{surfIdx}_{variant}", () => AudioSynth.BuildFootstepWav(surfIdx, 1 + variant));
            // under everything else: heard when listened for. One foot sounds a shade lower than the other.
            float level = (sprinting ? -17f : crouched ? -27f : -21f) + (float)_rng.NextDouble() * 2.5f - 1.25f;
            float pitch = (variant % 2 == 0 ? 0.97f : 1.03f) + (float)_rng.NextDouble() * 0.1f - 0.05f;
            Synth.PlayAt(wav, pos, level, pitch, unitSize: 2.5f, maxDistance: 24f, bus: BusSfx);
        }

        private void HandleLanded(Vector3 pos, DesertSurfaceKind surface, float impactSpeed)
        {
            if (impactSpeed < 1.8f) return;
            HandleFootstep(pos, surface, true, false);
            if (surface != DesertSurfaceKind.Water && impactSpeed > 5.5f)
            {
                var thud = Synth.GetOrBuild("kill_thunk", AudioSynth.BuildKillThunkWav);
                Synth.PlayAt(thud, pos, Mathf.Lerp(-16f, -6f, Math.Clamp(impactSpeed / 15f, 0f, 1f)), 0.85f, 3f, 28f, BusSfx);
            }
        }

        private void HandleSwimStroke(Vector3 pos, bool underwater)
        {
            int v = _stepSeed++ & 1;
            var wav = Synth.GetOrBuild($"splash_stroke_{v}_{(underwater ? 1 : 0)}", () => AudioSynth.BuildSplashWav(700 + v, stroke: true));
            Synth.PlayAt(wav, pos, underwater ? -11f : -8f, (underwater ? 0.82f : 0.94f) + (float)_rng.NextDouble() * 0.12f, 3f, 30f, BusSfx);
        }

        private void HandleVehicleTick(float speedMps, bool boosting, bool crashing)
        {
            if (_enginePlayer == null || _vehicle == null) return;
            string voice = VoiceOf(_vehicle);
            if (_currentEngineVoice != voice || _enginePlayer.Stream == null)
            {
                _currentEngineVoice = voice;
                _enginePlayer.Stream = EngineStream(_vehicle);
            }
            if (!_enginePlayer.Playing) _enginePlayer.Play();

            _engineIdleHold = 0.25f;
            _enginePlayer.PitchScale = EnginePitch(_vehicle, _vehicleRevs);
            _enginePlayer.VolumeDb = EngineVolume(_vehicleRevs, _vehicleThrottle);
        }

        /// <summary>Split screen: the engine under another player, from where it is. Call it each frame they ride.</summary>
        public void SetOtherEngine(Node3D machine, DesertBikeEntry vehicle, float revs, float throttle)
        {
            if (machine == null || vehicle == null || !IsInstanceValid(machine)) return;
            if (!_otherEngines.TryGetValue(machine, out OtherEngine e) || !IsInstanceValid(e.Player))
            {
                e = new OtherEngine { Player = new AudioStreamPlayer3D { Name = "OtherEngine", Bus = BusSfx, UnitSize = 9f, MaxDistance = 260f } };
                machine.AddChild(e.Player);
                _otherEngines[machine] = e;
            }
            string voice = VoiceOf(vehicle);
            if (e.Voice != voice)
            {
                e.Voice = voice;
                e.Player.Stream = EngineStream(vehicle);
            }
            e.Player.PitchScale = EnginePitch(vehicle, revs);
            e.Player.VolumeDb = EngineVolume(revs, throttle) + 4f;
            if (!e.Player.Playing) e.Player.Play();
            e.Hold = 0.25f;
        }

        // Unity's voices: Ruggine keeps its own loop, the others sound like their engine and run at rpm / 4800.
        private static string VoiceOf(DesertBikeEntry v) => v.Id == DesertCatalog.StarterBikeId ? "ruggine" : v.Engine.ToString();

        private AudioStreamWav EngineStream(DesertBikeEntry v)
        {
            bool starter = v.Id == DesertCatalog.StarterBikeId;
            EngineKind kind = v.Engine;
            return Synth.GetOrBuild($"eng_{VoiceOf(v)}", () => BuildEngineLoop(starter, kind));
        }

        private static float EnginePitch(DesertBikeEntry v, float revs) => v.Id == DesertCatalog.StarterBikeId
            ? Mathf.Lerp(0.62f, 2.3f, revs)
            : Mathf.Clamp(Mathf.Lerp(v.IdleRpm, v.RedlineRpm * 0.95f, revs) / 4800f, 0.3f, 3.3f);

        private static float EngineVolume(float revs, float throttle) =>
            Mathf.Lerp(-18f, -7f, Math.Clamp(revs * 0.65f + throttle * 0.35f, 0f, 1f));

        private static AudioStreamWav BuildEngineLoop(bool starter, EngineKind kind)
        {
            if (starter) return AudioSynth.BuildEngineLoopWav("inline4", 31);
            EngineSynth.Voice voice = kind switch
            {
                EngineKind.V2 => EngineSynth.Twin(47),
                EngineKind.Triple => EngineSynth.Triple(48),
                EngineKind.TwoStroke125 => EngineSynth.TwoStrokeSingle(49),
                EngineKind.TwoStroke500 => EngineSynth.TwoStrokeV4(50),
                _ => null
            };
            return voice == null
                ? AudioSynth.BuildSportEngineLoopWav(41)
                : AudioSynth.ToWav(EngineSynth.Render(voice), EngineSynth.Rate, loop: true);
        }

        private void HandleVehicleImpact(Vector3 pos, float intensity)
        {
            var wav = Synth.GetOrBuild("bike_crash", () => AudioSynth.BuildBikeCrashWav(32));
            Synth.PlayAt(wav, pos, Mathf.Lerp(-14f, -2f, Math.Clamp(intensity / 20f, 0f, 1f)), 0.92f + (float)_rng.NextDouble() * 0.16f, 6f, 65f, BusSfx);
        }

        private void UpdateVehicleDecay(float dt)
        {
            foreach (var (machine, e) in _otherEngines.ToArray())
            {
                if (!IsInstanceValid(machine) || !IsInstanceValid(e.Player))
                {
                    _otherEngines.Remove(machine);
                    continue;
                }
                if (e.Hold > 0f) e.Hold -= dt;
                else if (e.Player.Playing) e.Player.Stop();
            }
            if (_enginePlayer == null || !_enginePlayer.Playing) return;
            if (_engineIdleHold > 0f)
            {
                _engineIdleHold -= dt;
                return;
            }
            SmoothVolume(_enginePlayer, -80f, dt * 6f);
            if (_enginePlayer.VolumeDb <= -72f) _enginePlayer.Stop();
        }

        // ------------------------------------------------------------------ Helpers
        private bool ProbeIndoorCeiling(Vector3 pos)
        {
            World3D w3d = GetWorld3D();
            if (w3d == null) return false;
            using var query = PhysicsRayQueryParameters3D.Create(pos + Vector3.Up * 0.6f, pos + Vector3.Up * IndoorCeilingRay);
            query.CollideWithBodies = true;
            query.CollideWithAreas = false;
            return w3d.DirectSpaceState.IntersectRay(query).Count > 0;
        }

        private static void SmoothVolume(AudioStreamPlayer p, float targetDb, float step)
        {
            if (p == null) return;
            p.VolumeDb = Mathf.Lerp(p.VolumeDb, targetDb, Math.Clamp(step, 0f, 1f));
        }

        private static void SmoothVolume3D(AudioStreamPlayer3D p, float targetDb, float step)
        {
            if (p == null) return;
            p.VolumeDb = Mathf.Lerp(p.VolumeDb, targetDb, Math.Clamp(step, 0f, 1f));
        }

        private static float LinearToDb(float lin) => lin <= 0.001f ? -80f : 20f * MathF.Log10(lin);
    }
}
