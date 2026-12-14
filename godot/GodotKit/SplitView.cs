using System;
using System.Collections.Generic;
using Godot;

namespace GodotKit
{
    /// <summary>
    /// Local split screen over one shared world: a cell per player (2 side by side, 3 with the third wide below,
    /// 4 in quarters), each a SubViewport whose camera copies that player's own camera every frame, so the rigs stay
    /// where they are in the tree. The cells sit under the other canvas layers (a screen-space grade still applies),
    /// the root viewport stops drawing 3D, and one audio listener follows player 1.
    /// Also the place for each player's 2D overlay (HUD), clipped to the cell.
    /// </summary>
    public partial class SplitView : Node
    {
        public const float Gap = 3f;
        public const float DesignWidth = 960f;
        public const float DesignHeight = 720f;

        private sealed class Cell
        {
            public SubViewportContainer Container;
            public SubViewport Viewport;
            public Camera3D Eye;
            public Control Overlay;
            public Control Design;
            public Func<Camera3D> Source;
        }

        private readonly List<Cell> _cells = new();
        private CanvasLayer _world;
        private CanvasLayer _overlay;
        private AudioListener3D _ears;
        private bool _rootDisabled3D;
        private Vector2 _laidOutFor;

        public int Seats => _cells.Count;
        /// <summary>What each seat's camera draws (render layers); the source camera's own mask when unset.</summary>
        public Func<int, uint> CullMaskOf { get; set; }
        /// <summary>The layer of the per-seat overlays (HUD), above the 3D cells.</summary>
        [Export] public int OverlayLayer { get; set; } = 2;

        public Camera3D Eye(int seat) => _cells[seat].Eye;
        /// <summary>The viewport a seat's world is drawn into.</summary>
        public SubViewport View(int seat) => _cells[seat].Viewport;
        /// <summary>The cell's own full-size overlay (a scope mask belongs here).</summary>
        public Control Overlay(int seat) => _cells[seat].Overlay;
        /// <summary>A canvas of about 960x720 or more scaled into the cell: the HUD controls go here.</summary>
        public Control DesignCanvas(int seat) => _cells[seat].Design;
        public Rect2 CellRect(int seat) => seat >= 0 && seat < _cells.Count ? new Rect2(_cells[seat].Container.Position, _cells[seat].Container.Size) : default;

        public static Rect2[] Cells(int seats, Vector2 screen)
        {
            float w = MathF.Floor((screen.X - Gap) * 0.5f);
            float h = MathF.Floor((screen.Y - Gap) * 0.5f);
            float rx = w + Gap, ry = h + Gap;
            switch (Math.Clamp(seats, 1, 4))
            {
                case 1: return new[] { new Rect2(Vector2.Zero, screen) };
                case 2: return new[] { new Rect2(0, 0, w, screen.Y), new Rect2(rx, 0, screen.X - rx, screen.Y) };
                case 3: return new[] { new Rect2(0, 0, w, h), new Rect2(rx, 0, screen.X - rx, h), new Rect2(0, ry, screen.X, screen.Y - ry) };
                default:
                    return new[] { new Rect2(0, 0, w, h), new Rect2(rx, 0, screen.X - rx, h), new Rect2(0, ry, w, screen.Y - ry), new Rect2(rx, ry, screen.X - rx, screen.Y - ry) };
            }
        }

        /// <summary>Starts (or restarts) with one cell per source camera.</summary>
        public void Start(IReadOnlyList<Func<Camera3D>> sources)
        {
            Stop();
            ProcessPriority = 1000;                     // after every camera has moved this frame
            ProcessMode = ProcessModeEnum.Always;
            _world = new CanvasLayer { Name = "SplitWorld", Layer = -1 };
            AddChild(_world);
            var back = new ColorRect { Name = "Dividers", Color = Colors.Black, MouseFilter = Control.MouseFilterEnum.Ignore };
            back.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
            _world.AddChild(back);
            _overlay = new CanvasLayer { Name = "SplitOverlays", Layer = OverlayLayer };
            AddChild(_overlay);

            for (int i = 0; i < sources.Count; i++)
            {
                var cell = new Cell { Source = sources[i] };
                cell.Container = new SubViewportContainer { Name = $"SeatView{i}", Stretch = true, MouseFilter = Control.MouseFilterEnum.Ignore };
                _world.AddChild(cell.Container);
                cell.Viewport = new SubViewport { Name = "View", RenderTargetUpdateMode = SubViewport.UpdateMode.Always, HandleInputLocally = false };
                var root = GetTree().Root;
                cell.Viewport.Msaa3D = root.Msaa3D;
                cell.Viewport.ScreenSpaceAA = root.ScreenSpaceAA;
                cell.Viewport.UseTaa = root.UseTaa;
                cell.Container.AddChild(cell.Viewport);
                cell.Eye = new Camera3D { Name = "Eye" };
                cell.Viewport.AddChild(cell.Eye);
                cell.Eye.Current = true;

                cell.Overlay = new Control { Name = $"SeatOverlay{i}", ClipContents = true, MouseFilter = Control.MouseFilterEnum.Ignore };
                _overlay.AddChild(cell.Overlay);
                cell.Design = new Control { Name = "Design", MouseFilter = Control.MouseFilterEnum.Ignore };
                cell.Overlay.AddChild(cell.Design);
                _cells.Add(cell);
            }

            _ears = new AudioListener3D { Name = "SplitEars" };
            AddChild(_ears);
            _ears.MakeCurrent();

            _rootDisabled3D = GetTree().Root.Disable3D;
            GetTree().Root.Disable3D = true;
            _laidOutFor = Vector2.Zero;
            Layout();
            Follow();
        }

        public void Stop()
        {
            if (_cells.Count == 0) return;
            _cells.Clear();
            _world?.QueueFree();
            _overlay?.QueueFree();
            _ears?.QueueFree();
            _world = null;
            _overlay = null;
            _ears = null;
            if (IsInsideTree()) GetTree().Root.Disable3D = _rootDisabled3D;
        }

        public override void _ExitTree()
        {
            if (_cells.Count > 0) GetTree().Root.Disable3D = _rootDisabled3D;
        }

        public override void _Process(double delta)
        {
            if (_cells.Count == 0) return;
            Layout();
            Follow();
        }

        private void Layout()
        {
            Vector2 screen = GetViewport().GetVisibleRect().Size;
            if (screen == _laidOutFor) return;
            _laidOutFor = screen;
            Rect2[] rects = Cells(_cells.Count, screen);
            for (int i = 0; i < _cells.Count; i++)
            {
                Cell c = _cells[i];
                c.Container.Position = c.Overlay.Position = rects[i].Position;
                c.Container.Size = c.Overlay.Size = rects[i].Size;
                // the HUD is drawn as on a 960x720 screen scaled into the cell (the longer side gets the extra room),
                // never so small that it cannot be read nor so large that it is wider than the cell can hold
                float s = MathF.Min(rects[i].Size.X / DesignWidth, rects[i].Size.Y / DesignHeight);
                s = MathF.Min(MathF.Max(s, 0.55f), rects[i].Size.X / 800f);
                c.Design.Scale = new Vector2(s, s);
                c.Design.Position = Vector2.Zero;
                c.Design.Size = rects[i].Size / MathF.Max(0.01f, s);
            }
        }

        private void Follow()
        {
            var picture = GetTree().Root;
            for (int i = 0; i < _cells.Count; i++)
            {
                Cell c = _cells[i];
                // the player's picture settings hold in every view
                if (c.Viewport.ScreenSpaceAA != picture.ScreenSpaceAA) c.Viewport.ScreenSpaceAA = picture.ScreenSpaceAA;
                if (c.Viewport.Msaa3D != picture.Msaa3D) c.Viewport.Msaa3D = picture.Msaa3D;
                if (c.Viewport.Scaling3DScale != picture.Scaling3DScale) c.Viewport.Scaling3DScale = picture.Scaling3DScale;
                Camera3D source = c.Source?.Invoke();
                if (source == null || !IsInstanceValid(source) || !source.IsInsideTree()) continue;
                c.Eye.GlobalTransform = source.GetGlobalTransformInterpolated();
                c.Eye.Projection = source.Projection;
                c.Eye.Fov = source.Fov;
                c.Eye.Size = source.Size;
                c.Eye.Near = source.Near;
                c.Eye.Far = source.Far;
                c.Eye.KeepAspect = source.KeepAspect;
                c.Eye.CullMask = CullMaskOf?.Invoke(i) ?? source.CullMask;
                c.Eye.Attributes = source.Attributes;
                c.Eye.Environment = source.Environment;
            }
            if (_ears != null && _cells.Count > 0) _ears.GlobalTransform = _cells[0].Eye.GlobalTransform;
        }
    }
}
