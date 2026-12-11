using System.Threading.Tasks;
using Godot;
using GodotKit;

namespace DesertPrototype
{
    /// <summary>Each player's torch, as Unity's: T (D-pad up) switches it, Y (D-pad up held) changes the battery.</summary>
    public partial class DesertBootstrap
    {
        private void BuildSeatTorch(Seat s)
        {
            uint hands = 0;
            for (int i = 0; i < 4; i++) hands |= RenderLayers.View(i);
            s.Torch = new Flashlight { Name = "Torch" + (s.Index == 0 ? "" : (s.Index + 1).ToString()) };
            // from the head it would burn the weapon half a metre away; the others' bodies it does light
            s.Torch.HideFrom(RenderLayers.View(s.Index) | RenderLayers.Body(s.Index), hands | RenderLayers.Body(s.Index));
            s.Torch.Gaze = () => TorchGaze(s);
            s.Torch.OnEvent = e => OnTorch(s, e);
            AddChild(s.Torch);
        }

        /// <summary>Alone: the hands on a layer of their own (the torch leaves it dark), the body not shown to anyone.</summary>
        private static void OwnHandsLayer(Seat s)
        {
            uint view = RenderLayers.View(s.Index);
            s.Player.SetRenderLayers(view, 0u);
            s.Rider.ViewLayers = view;
            s.Rider.BodyLayers = 0u;
            s.Combat.ViewLayers = view;
            s.Magic.ViewLayers = view;
        }

        private Transform3D TorchGaze(Seat s)
        {
            Camera3D camera = s.Rider.Camera ?? s.Player.Camera;
            Transform3D view = camera.GlobalTransform;
            // seen from outside, the torch stays in the player's hand rather than behind their back
            if (SeenFromOutside(s)) view.Origin = s.Rider.Position + Vector3.Up * 1.5f;
            return view;
        }

        private void TickTorch(Seat s)
        {
            if (s.Dead) s.Torch.SwitchOff();
            s.Torch.Ignore.Clear();
            s.Torch.Ignore.Add(s.Player.GetRid());
            if (s.Rider.IsRidingBike) s.Torch.Ignore.Add(s.Rider.Bike.GetRid());
            s.Hud?.SetTorch(s.Torch.On, s.Torch.Charge, s.Torch.Spares, s.Torch.Swapping, s.Torch.SwapProgress);
        }

        private void OnTorch(Seat s, FlashlightEvent happened)
        {
            Vector3 at = s.Player.GlobalPosition + Vector3.Up * 1.4f;
            void Click(float volume, float pitch) => _audioDirector?.PlayEvent("click", at, volume, pitch);
            switch (happened)
            {
                case FlashlightEvent.On: Click(0.7f, 1.35f); break;
                case FlashlightEvent.Off: Click(0.7f, 1.1f); break;
                case FlashlightEvent.Swapping: Click(0.9f, 0.7f); break;
                case FlashlightEvent.Sputter: Click(0.25f, 1.9f); break;
                case FlashlightEvent.Swapped: Toast(s, $"Pila nuova. Scorte: {s.Torch.Spares}"); break;
                case FlashlightEvent.Empty: Toast(s, "La torcia è scarica. Servono pile."); break;
                case FlashlightEvent.Died:
                    Click(0.8f, 0.5f);
                    Toast(s, "La torcia si è spenta. Nessuna pila di scorta.");
                    break;
                case FlashlightEvent.Low:
                    Toast(s, s.Torch.Spares == 0 ? "La pila sta morendo. Nessuna scorta."
                        : s.OnPad ? "La pila sta morendo. Tieni la croce in su per cambiarla." : "La pila sta morendo. Y per cambiarla.");
                    break;
            }
        }

        /// <summary>The torch follows the eye, drains, takes its spare by itself and then dies out.</summary>
        private async Task CheckTorch()
        {
            Flashlight torch = _p1.Torch;
            torch.Reset();
            torch.Toggle();
            for (int f = 0; f < 3; f++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            float away = torch.GlobalPosition.DistanceTo(_p1.Player.Camera.GlobalPosition);
            bool lit = torch.Lit && away < 0.5f;
            torch.Advance(Flashlight.FullSeconds + 1f);
            bool swapping = torch.Swapping && torch.Spares == 0;
            torch.Advance(Flashlight.SwapSeconds + 0.1f);
            bool fresh = torch.Lit && torch.Charge > 0.95f;
            torch.Advance(Flashlight.FullSeconds + 1f);
            bool spent = !torch.On && !torch.Swapping && torch.Charge <= 0f;
            torch.Reset();
            Require(lit && swapping && fresh && spent && torch.Spares == 1,
                $"The torch: lit {lit} ({away:F2} m from the eye), swap {swapping}, fresh {fresh}, spent {spent}");
            GD.Print("AUTOTEST: the torch lights, takes its spare and dies out");
        }
    }
}
