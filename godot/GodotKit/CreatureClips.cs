using System;
using System.Collections.Generic;
using Godot;

namespace GodotKit
{
    /// <summary>
    /// The authored clips of a creature (the monk's skeleton, which the abbot and the theme monks share):
    /// idle and walk that loop, and the one-shot blow, cast, hit and death.
    /// </summary>
    public sealed class CreatureClips
    {
        private readonly AnimationPlayer _player;
        private readonly Dictionary<string, string> _names = new(StringComparer.Ordinal);
        private readonly float _pace;
        private string _oneShot;
        private float _rate = 1f;
        private static readonly Dictionary<string, Animation> Extra = new(StringComparer.Ordinal);

        public bool CanStrike => _names.ContainsKey("mischia");
        public bool Dies => _names.ContainsKey("morte");
        /// <summary>A blow or a cast is still playing.</summary>
        public bool Swinging => (_oneShot is "mischia" or "attacco") && _player.IsPlaying();

        /// <summary>Null for a model without an idle and a walk of its own.</summary>
        public static CreatureClips For(Node3D model, string blowPath, float pace)
        {
            if (model?.FindChild("AnimationPlayer", true, false) is not AnimationPlayer player) return null;
            var clips = new CreatureClips(player, pace);
            if (!clips._names.ContainsKey("fermo") || !clips._names.ContainsKey("cammina")) return null;
            clips.AddBlow(blowPath);
            clips.Move(0f);
            return clips;
        }

        private CreatureClips(AnimationPlayer player, float pace)
        {
            _player = player;
            _pace = pace;
            foreach (string name in player.GetAnimationList())
            {
                string clip = name[(name.LastIndexOf('|') + 1)..];
                _names[clip] = name;
                if (clip is "fermo" or "cammina") player.GetAnimation(name).LoopMode = Animation.LoopModeEnum.Linear;
            }
        }

        /// <summary>The blow lives in a file of bones only: its tracks are moved onto this model's skeleton.</summary>
        private void AddBlow(string path)
        {
            if (string.IsNullOrEmpty(path)) return;
            if (!Extra.TryGetValue(path, out Animation blow))
            {
                Node3D source = AssetLoader.InstantiateOrFallback(path, () => null);
                if (source?.FindChild("AnimationPlayer", true, false) is AnimationPlayer from && from.GetAnimationList().Length > 0)
                {
                    blow = (Animation)from.GetAnimation(from.GetAnimationList()[0]).Duplicate();
                    for (int track = 0; track < blow.GetTrackCount(); track++)
                    {
                        string at = blow.TrackGetPath(track).ToString();
                        int skeleton = at.IndexOf("Skeleton3D", StringComparison.Ordinal);
                        // keep the last node above the skeleton, which the model has too
                        int start = skeleton > 1 ? at.LastIndexOf('/', skeleton - 2) + 1 : 0;
                        if (start > 0) blow.TrackSetPath(track, at[start..]);
                    }
                }
                source?.Free();
                Extra[path] = blow;
            }
            if (blow == null) return;
            AnimationLibrary library = _player.GetAnimationLibrary("");
            if (library == null) return;
            if (!library.HasAnimation("mischia")) library.AddAnimation("mischia", blow);
            _names["mischia"] = "mischia";
        }

        public void Play(string clip, float speed = 1f)
        {
            if (!_names.TryGetValue(clip, out string name)) return;
            _oneShot = clip;
            if (_player.CurrentAnimation == name) _player.Seek(0.0, true);
            else _player.Play(name, 0.08);
            _player.SpeedScale = _rate = speed * _pace;
        }

        /// <summary>Idle or walk, once no one-shot is playing. 'speed' is in metres per second at the model's own size.</summary>
        public void Move(float speed)
        {
            if (_oneShot != null && _player.IsPlaying())
            {
                _player.SpeedScale = _rate;
                return;
            }
            _oneShot = null;
            bool walking = speed > 0.15f;
            string name = _names[walking ? "cammina" : "fermo"];
            if (_player.CurrentAnimation != name) _player.Play(name, 0.2);
            _player.SpeedScale = _rate = (walking ? Mathf.Clamp(speed, 0.6f, 2.4f) : 1f) * _pace;
        }

        /// <summary>Holds the pose (a statue that is watched, a shocked body).</summary>
        public void Freeze() => _player.SpeedScale = 0f;
    }
}
