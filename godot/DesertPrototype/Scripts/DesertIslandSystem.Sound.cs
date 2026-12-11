using System;
using System.Collections.Generic;
using Godot;
using PryingEyes.Deserto;

namespace DesertPrototype
{
    /// <summary>The voice of the island on the march: the rock groans as the ropes take the weight, a rope creaks at its cleat
    /// and the haulers call the pull. All of it from where it happens, and only while the island moves.</summary>
    public partial class DesertIslandSystem
    {
        public Func<DesertAudioDirector> GetAudio { get; set; }

        /// <summary>How loud the march is, 0 to 1: it comes and goes over a few seconds.</summary>
        public float MarchBlend { get; private set; }

        /// <summary>Where the rock's own voice comes from, under the plateau.</summary>
        public Vector3 HeartWorld => WorldOf(new Vector3(DesertIsland.PlateauCentreX, -9f, DesertIsland.PlateauCentreZ));

        private bool _marching;
        private float _groanTimer;
        private float _creakTimer;
        private float _callTimer;
        private readonly Random _voiceRng = new(4519);

        private float Between(float lo, float hi) => lo + (float)_voiceRng.NextDouble() * (hi - lo);

        private void TickSound(float dt)
        {
            if (dt <= 0f) return;
            bool going = _speed > 0.02f;
            float target = going ? 0.35f + 0.65f * Mathf.Clamp(_speed / DesertIsland.TargetSpeed(DesertIsland.MaxMen), 0f, 1f) : 0f;
            MarchBlend = Mathf.MoveToward(MarchBlend, target, dt * 0.35f);

            DesertAudioDirector audio = GetAudio?.Invoke();
            if (audio == null) return;
            if (going != _marching)
            {
                _marching = going;
                // the lurch as the ropes take the weight, and the last complaint as it settles
                audio.PlayRockGroan(HeartWorld, going ? 1f : 0.75f, going ? 1f : 0.82f);
                _groanTimer = Between(9f, 18f);
                _creakTimer = Between(0.3f, 0.9f);
                _callTimer = Between(0.4f, 1.2f);
            }
            if (!going) return;
            if ((_groanTimer -= dt) <= 0f)
            {
                _groanTimer = Between(11f, 24f);
                audio.PlayRockGroan(HeartWorld, Between(0.45f, 0.75f), Between(0.85f, 1.12f));
            }
            if ((_creakTimer -= dt) <= 0f)
            {
                _creakTimer = Between(0.7f, 2.2f);
                CreakARope(audio);
            }
            if ((_callTimer -= dt) <= 0f)
            {
                _callTimer = Between(2.8f, 4.4f);
                CallThePull(audio);
            }
        }

        private float NearestPlayerDistance(Vector3 at)
        {
            float best = float.MaxValue;
            IReadOnlyList<Node3D> players = GetPlayers?.Invoke();
            if (players != null)
                foreach (Node3D player in players) best = Mathf.Min(best, player.GlobalPosition.DistanceTo(at));
            return best;
        }

        /// <summary>Of three ropes taken at random, the one whose cleat is nearest to a player complains.</summary>
        private void CreakARope(DesertAudioDirector audio)
        {
            if (_haulers.Count == 0) return;
            Vector3 at = default;
            float near = float.MaxValue;
            for (int i = 0; i < 3; i++)
            {
                int k = _haulers[_voiceRng.Next(_haulers.Count)].Index;
                Vector3 cleat = WorldOf(new Vector3(DesertIsland.AnchorX(k), DesertIsland.AnchorHeight, DesertIsland.AnchorZ));
                float d = NearestPlayerDistance(cleat);
                if (d < near) { near = d; at = cleat; }
            }
            if (near <= 90f) audio.PlayRopeStrain(at, Between(0.45f, 0.8f), Between(0.85f, 1.15f));
        }

        /// <summary>The man nearest to a player calls the pull, and with four men or more others answer with him.</summary>
        private void CallThePull(DesertAudioDirector audio)
        {
            Vector3 mouth = default;
            float near = float.MaxValue;
            foreach (HaulerRuntime h in _haulers)
            {
                Vector3 m = h.WorldPos + Vector3.Up * 1.55f;
                float d = NearestPlayerDistance(m);
                if (d < near) { near = d; mouth = m; }
            }
            if (near <= 450f) audio.PlayHaulCall(mouth, _haulers.Count >= 4 ? 3 : 1, Between(0.93f, 1.07f));
        }
    }
}
