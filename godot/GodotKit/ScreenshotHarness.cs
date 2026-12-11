using System;
using System.Collections.Generic;
using Godot;

namespace GodotKit
{
    public readonly struct AuditShot
    {
        public readonly string FileName;
        public readonly Vector3 CameraPos;
        public readonly Vector3 LookTarget;
        public readonly float HourOverride;
        public readonly Action SetupAction;

        public AuditShot(string fileName, Vector3 cameraPos, Vector3 lookTarget, float hourOverride = -1f, Action setupAction = null)
        {
            FileName = fileName;
            CameraPos = cameraPos;
            LookTarget = lookTarget;
            HourOverride = hourOverride;
            SetupAction = setupAction;
        }
    }

    /// <summary>
    /// Reusable automated visual screenshot harness triggered by `--desertshots`.
    /// Steps through registered camera views, waits for terrain chunks to load, saves PNGs
    /// into `./audit/` (relative to the executable directory), and quits cleanly.
    /// </summary>
    public partial class ScreenshotHarness : Node3D
    {
        public static bool Requested => Array.IndexOf(OS.GetCmdlineArgs(), "--desertshots") >= 0;

        public Action<Vector3> OnMoveFocus { get; set; }
        public Action<float> OnSetHour { get; set; }
        public Func<bool> IsWorldReady { get; set; }
        public Action OnAllFinished { get; set; }
        /// <summary>How many frames a shot waits for the world at most.</summary>
        public int MaxWaitFrames { get; set; } = 90;

        private readonly List<AuditShot> _shots = new();
        private Camera3D _cam;
        private int _index = 0;
        private int _settleFrames = 0;
        private bool _active = false;
        private string _outDir = "audit";

        public void Begin(IEnumerable<AuditShot> shots, string outputDir = "audit")
        {
            _shots.Clear();
            _shots.AddRange(shots);
            _outDir = outputDir;
            DirAccess.MakeDirRecursiveAbsolute(System.IO.Path.GetFullPath(_outDir));

            _cam = new Camera3D { Name = "AuditCamera", Current = true, Far = 1600f, Scale = Handedness.Mirror };
            AddChild(_cam);

            _index = 0;
            _settleFrames = 0;
            _active = _shots.Count > 0;
            if (_active) PositionForCurrentShot();
        }

        private void PositionForCurrentShot()
        {
            AuditShot s = _shots[_index];
            if (s.HourOverride >= 0f) OnSetHour?.Invoke(s.HourOverride);
            OnMoveFocus?.Invoke(s.CameraPos);
            s.SetupAction?.Invoke();
            Vector3 up = Mathf.Abs((s.LookTarget - s.CameraPos).Normalized().Y) > 0.98f ? Vector3.Right : Vector3.Up;
            // not LookAt: on a mirrored node it reads the scale back from the basis and turns the picture upside down
            _cam.GlobalTransform = new Transform3D(Basis.LookingAt(s.LookTarget - s.CameraPos, up) * Basis.FromScale(Handedness.Mirror), s.CameraPos);
            _cam.Current = true;
            _settleFrames = 0;
        }

        public override void _Process(double delta)
        {
            if (!_active) return;

            _settleFrames++;
            bool ready = IsWorldReady == null || IsWorldReady();
            // Wait enough frames for chunks, lighting, and viewport to render cleanly
            if (_settleFrames < 18 || (!ready && _settleFrames < MaxWaitFrames))
                return;

            AuditShot shot = _shots[_index];
            if (!ready) GD.Print($"[ScreenshotHarness] {shot.FileName}: the world was not ready after {_settleFrames} frames");
            string fullPath = System.IO.Path.Combine(System.IO.Path.GetFullPath(_outDir), shot.FileName);
            Image img = GetViewport().GetTexture().GetImage();
            if (img != null)
            {
                Error err = img.SavePng(fullPath);
                GD.Print($"[ScreenshotHarness] Saved {shot.FileName} ({img.GetWidth()}x{img.GetHeight()}) -> {err}");
            }

            _index++;
            if (_index >= _shots.Count)
            {
                _active = false;
                OnAllFinished?.Invoke();
                GetTree().Quit(0);
                return;
            }

            PositionForCurrentShot();
        }
    }
}
