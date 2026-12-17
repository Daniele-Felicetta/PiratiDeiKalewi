using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Godot;
using GodotKit;
using Production.Economy;
using Production.Saves;
using Production.Weapons;
using PryingEyes;
using PryingEyes.Cattedrale;
using PryingEyes.Characters;
using PryingEyes.Combat;
using PryingEyes.Deserto;
using PryingEyes.Multiplayer;
using PryingEyes.Proc;

namespace DesertPrototype
{
    public partial class DesertBootstrap
    {
        // ------------------------------------------------------------------ what Use does, where one stands

        private string BuildNearestPrompt(out Action action) => BuildNearestPrompt(_p1, out action);

        private string BuildNearestPrompt(Seat s, out Action action)
        {
            action = null;
            VehicleRider rider = s.Rider;

            if (rider.IsInAnyVehicle)
            {
                if (rider.IsRidingBike && _island != null && !_dungeonController.InDungeon)
                {
                    PlayerRig bikePlayer = s.Player;
                    Vector3 bEye = bikePlayer.Camera != null ? bikePlayer.Camera.GlobalPosition : bikePlayer.GlobalPosition + Vector3.Up * 1.6f;
                    Vector3 bLook = bikePlayer.Camera != null ? -bikePlayer.Camera.GlobalTransform.Basis.Z : -bikePlayer.GlobalTransform.Basis.Z;
                    if (_island.FindNearestInteractable(bEye, bLook, noRope: true, out IslandPostKind bikePost, out string bikePostPrompt) &&
                        bikePost is IslandPostKind.LiftConsole or IslandPostKind.LiftCall or IslandPostKind.LiftBell or IslandPostKind.SlideLever or IslandPostKind.Recall)
                    {
                        action = () => _island.UseInteractable(bikePost, bikePlayer);
                        return $"[F] {bikePostPrompt}";
                    }
                }
                action = () =>
                {
                    if (rider.IsFlyingPlane) _vehicles.DismountPlane(rider);
                    else _vehicles.DismountOrLeapBike(rider);
                };
                if (rider.IsFlyingPlane) return "Premi F per atterrare/scendere dal Libeccio";
                bool overTheRim = _island != null && rider.Vehicle is VehicleBikeRig ridden && ridden.CurrentSpeed >= DesertIslandYard.EdgeCrawl
                    && _island.RimAhead(ridden.GlobalPosition, ridden.Velocity, 45f);
                return overTheRim ? "Premi F per scendere dalla moto\noltre il bordo si vola giù" : "Premi F per scendere dalla moto";
            }

            PlayerRig player = s.Player;
            Vector3 pPos = player.GlobalPosition;
            Vector3 eyePos = player.Camera != null ? player.Camera.GlobalPosition : pPos + Vector3.Up * 1.6f;
            Vector3 lookDir = player.Camera != null ? -player.Camera.GlobalTransform.Basis.Z : -player.GlobalTransform.Basis.Z;

            // 1. Flying island interactables (lift, slide, haulers, halt, recall, climbing rope)
            if (_island != null && !_dungeonController.InDungeon &&
                _island.FindNearestInteractable(eyePos, lookDir, rider.IsRidingBike || player.Parkour.OnRope, out IslandPostKind postKind, out string postPrompt))
            {
                action = () => _island.UseInteractable(postKind, player);
                return $"[F] {postPrompt}";
            }

            // 1b. The ropes of the other islands of the sky
            if (_skyIslands != null && !_dungeonController.InDungeon && !rider.IsRidingBike && !player.Parkour.OnRope
                && _skyIslands.RopeAt(eyePos, lookDir, out string linePrompt) is { } line)
            {
                action = () => DesertSkyIslandSystem.Climb(line, player);
                return $"[F] {linePrompt}";
            }

            // 1c. Buried treasure mound (Pirati dei Kalewi)
            if (_treasures != null && !_dungeonController.InDungeon && _treasures.IsNear(pPos))
            {
                action = () => _treasures.Dig();
                return "[F] SCAVA IL TESORO SEPOLTO";
            }

            // 1d. Naval deck cannons on the player's island-ship (Pirati dei Kalewi; per-seat ReloadPressed works on keyboard R and pad X)
            if (Edition.Pirate && _island != null && !_dungeonController.InDungeon && _island.Cannons.Count > 0)
            {
                foreach (IslandCannonNode cannon in _island.Cannons)
                {
                    if (!IsInstanceValid(cannon) || cannon.GlobalPosition.DistanceTo(pPos) > 3.2f) continue;
                    cannon.PreviewAim(lookDir);
                    if (s.Input.LastSample.ReloadPressed) cannon.ToggleAmmo();
                    action = () => cannon.TryFire(lookDir);
                    return $"[F] {cannon.Prompt()}  ·  [R] cambia munizione";
                }
            }

            // 2. Biblioteca, Altare and Armoury: the cathedral's outside, the floor's own books and altar underground
            bool below = _dungeonController.InDungeon;
            var library = below ? _dungeonController.Library : _cathedralWorks?.Library;
            var altar = below ? _dungeonController.Altar : _cathedralWorks?.Altar;
            if (library != null)
            {
                BookStandNode bestStand = null;
                float bestD = 3.0f;
                foreach (BookStandNode st in library.Stands)
                {
                    float d = st.GlobalPosition.DistanceTo(pPos);
                    if (d < bestD && !st.Taken)
                    {
                        bestD = d;
                        bestStand = st;
                    }
                }
                if (bestStand != null)
                {
                    action = () => Toast(s, bestStand.TryBuy(_worldRouter, s.Perks)
                        ? Edition.F($"Benedizione acquisita: {bestStand.Perk.Name}")
                        : bestStand.GetPrompt(s.Perks, _worldRouter.RunPoints));
                    return $"[F] {bestStand.GetPrompt(s.Perks, _worldRouter.RunPoints)}";
                }
            }

            if (altar != null && altar.GlobalPosition.DistanceTo(pPos) <= 3.0f)
            {
                bool already = s.Combat.IsConsecrated;
                string wName = s.Combat.ActiveDef.name;
                action = () =>
                {
                    if (altar.TryConsecrate(_worldRouter, already))
                        s.Combat.ConsecrateActiveWeapon();
                    else
                        Toast(s, altar.GetPrompt(wName, already, _worldRouter.RunPoints));
                };
                return $"[F] {altar.GetPrompt(wName, already, _worldRouter.RunPoints)}";
            }

            if (!below && _cathedralWorks != null)
            {
                WallBuyPanelNode nearest = null;
                float best = 0f;
                foreach (WallBuyPanelNode wb in _cathedralWorks.ArmouryPanels)
                    if (LooksAt(player.Camera, wb, out float aim) && aim > best) { best = aim; nearest = wb; }
                if (nearest != null)
                {
                    nearest.Notice();
                    action = () => BuyOrAmmoFromWallPanel(s, nearest);
                    return $"[F] {nearest.GetPrompt(s.Combat.Owns(FindWeaponIndex(nearest.WeaponId)), _worldRouter.RunPoints, CaptainDiscount)}";
                }

                if (_cathedralWorks.FindHubThing(eyePos) is { } thing)
                {
                    action = () =>
                    {
                        // a register opened from here is theirs, in their part of the screen
                        _cathedralWorks.Reader = player;
                        _cathedralWorks.ReaderCell = IsSplitScreen ? _split.Overlay(s.Index) : null;
                        string told = thing.Act();
                        if (!string.IsNullOrEmpty(told)) Toast(s, told);
                    };
                    return $"[F] {thing.Describe()}";
                }
            }

            // 3. Dungeon guns, chest, doors & exit when inside dungeon
            if (_dungeonController.InDungeon)
            {
                bool wares = TryFindNearestInteractable(s, pPos, _dungeonController.FloorRoot, eyePos, out Node ware, out string warePrompt);
                float wareAway = wares ? ((Node3D)ware).GlobalPosition.DistanceTo(pPos) : float.MaxValue;
                foreach (LockedDoorNode door in _dungeonController.LockedDoors)
                {
                    if (!door.Opened && door.GlobalPosition.DistanceTo(pPos) <= MathF.Min(3.2f, wareAway))
                    {
                        action = () =>
                        {
                            if (door.TryUnlock(_worldRouter)) Toast(s, "Porta sbloccata!");
                            else Toast(s, $"Servono {door.Price} punti.");
                        };
                        return $"[F] Sblocca porta ({door.Price} pts)";
                    }
                }
                if (wares)
                {
                    action = () => ExecuteSiteInteractable(s, ware);
                    return warePrompt;
                }
                if (_dungeonController.ExitDoorPosition.DistanceTo(pPos) <= 3.4f)
                {
                    action = () =>
                    {
                        if (_dungeonController.ExitUnlocked)
                            _dungeonController.AdvanceFloor();
                        else
                            ShowToast("Sconfiggi l'ondata / boss per avanzare.");
                    };
                    return _dungeonController.ExitUnlocked ? Edition.T("[F] Scendi / Esci dalle catacombe") : Edition.T("Porta sigillata: elimina i nemici");
                }
            }
            else
            {
                // 4. The chest of the sky island one stands on
                if (_skyIslands?.Under(pPos) is { } aloft && TryFindNearestInteractable(s, pPos, aloft, null, out Node skyTarget, out string skyPrompt))
                {
                    action = () => ExecuteSiteInteractable(s, skyTarget);
                    return skyPrompt;
                }

                // 4b. Site loot / wallbuy / dungeon gates
                if (TryFindNearestInteractable(s, pPos, _siteManager, null, out Node siteTarget, out string sitePrompt))
                {
                    action = () => ExecuteSiteInteractable(s, siteTarget);
                    return sitePrompt;
                }
            }

            // 5. Nearby parked bike or Libeccio plane
            if (!_dungeonController.InDungeon && FindNearestVehiclePrompt(pPos, out string vehPrompt))
            {
                action = () => _vehicles.TryMountNearest(rider);
                return $"[F] {vehPrompt}";
            }

            return "";
        }

        /// <summary>The gate, chest or weapon board within reach under 'root'; with an eye given, only what it can see
        /// (no buying through a wall).</summary>
        private bool TryFindNearestInteractable(Seat s, Vector3 pPos, Node root, Vector3? eye, out Node bestNode, out string prompt)
        {
            bestNode = null;
            prompt = "";
            if (root == null) return false;

            float bestD2 = 3.2f * 3.2f;
            WallBuyPanelNode board = null;
            float boardAim = 0f;
            var stack = new Stack<Node>();
            stack.Push(root);
            while (stack.Count > 0)
            {
                Node n = stack.Pop();
                if (n is DungeonGateNode gate)
                {
                    float d2 = gate.GlobalPosition.DistanceSquaredTo(pPos);
                    if (d2 < bestD2)
                    {
                        bestD2 = d2;
                        bestNode = gate;
                        bool isCoopOrSplit = IsSplitScreen || (_coopController?.IsNetworkCoopActive ?? false);
                        prompt = $"[F] {gate.GetPrompt(_dungeonController, isCoopOrSplit, s.Dead, s.Rider.IsInAnyVehicle)}";
                    }
                }
                else if (n is ScrignoChestNode chest && chest.GetPrompt(_worldRouter.RunPoints) is { Length: > 0 } told)
                {
                    float d2 = chest.GlobalPosition.DistanceSquaredTo(pPos);
                    if (d2 < bestD2 && (eye == null || Reaches(eye.Value, chest.GlobalPosition + Vector3.Up * 0.5f, chest)))
                    {
                        bestD2 = d2;
                        bestNode = chest;
                        prompt = $"[F] {told}";
                    }
                }
                else if (n is WallBuyPanelNode wb && LooksAt(s.Player.Camera, wb, out float aim) && aim > boardAim)
                {
                    board = wb;
                    boardAim = aim;
                }

                int count = n.GetChildCount();
                for (int i = 0; i < count; i++)
                    stack.Push(n.GetChild(i));
            }
            // the board being looked at wins over whatever else is farther than it
            if (board != null && board.GlobalPosition.DistanceSquaredTo(pPos) < MathF.Max(bestD2, 3.4f * 3.4f))
            {
                board.Notice();
                bestNode = board;
                prompt = $"[F] {board.GetPrompt(s.Combat.Owns(FindWeaponIndex(board.WeaponId)), _worldRouter.RunPoints, CaptainDiscount)}";
            }
            return bestNode != null;
        }

        private void ExecuteSiteInteractable(Seat s, Node target)
        {
            if (target is DungeonGateNode gate)
            {
                bool isCoopOrSplit = IsSplitScreen || (_coopController?.IsNetworkCoopActive ?? false);
                var ckpts = new List<VehicleCheckpoint>();
                foreach (VehicleBikeRig b in _vehicles.AllBikes)
                    ckpts.Add(new VehicleCheckpoint(b.BikeId, b.GlobalPosition, b.Rotation.Y));
                gate.TryUse(_dungeonController, isCoopOrSplit, s.Dead, s.Rider.IsInAnyVehicle, ckpts, out string toast);
                if (!string.IsNullOrEmpty(toast)) Toast(s, toast);
            }
            else if (target is ScrignoChestNode chest)
            {
                bool shut = !chest.IsOffering;
                if (shut && chest.Shut?.Invoke() is { Length: > 0 } why)
                    Toast(s, why);
                else if (shut && _worldRouter.RunPoints < chest.Price)
                    Toast(s, $"Servono {chest.Price} punti.");
                else if (chest.TryInteract(_worldRouter, id => s.Combat.Owns(FindWeaponIndex(id)), out string weaponId) && !string.IsNullOrEmpty(weaponId))
                {
                    int idx = FindWeaponIndex(weaponId);
                    s.Combat.Equip(idx, full: true);
                    Toast(s, $"{DesertCatalog.WeaponDefinitions[idx].name} acquisita");
                }
            }
            else if (target is WallBuyPanelNode wb)
            {
                BuyOrAmmoFromWallPanel(s, wb);
            }
        }

        /// <summary>Unity's WallBuy.Find: a board is used by looking at it, from its front and from close by.</summary>
        private bool LooksAt(Camera3D camera, WallBuyPanelNode board, out float aim)
        {
            aim = 0f;
            if (camera == null || !board.IsVisibleInTree()) return false;
            Vector3 to = board.GlobalPosition - camera.GlobalPosition;
            float distance = to.Length();
            if (distance > 3.4f || board.GlobalBasis.Z.Dot(to) >= 0f) return false;
            aim = (-camera.GlobalBasis.Z).Normalized().Dot(to / MathF.Max(distance, 0.01f));
            return aim >= 0.55f && Reaches(camera.GlobalPosition, board.GlobalPosition + board.GlobalBasis.Z * 0.1f, board);
        }

        /// <summary>Whether nothing but the thing itself lies between the eye and a point of it.</summary>
        private bool Reaches(Vector3 eye, Vector3 point, Node thing)
        {
            var query = PhysicsRayQueryParameters3D.Create(eye, point);
            for (int i = 0; i < 4; i++)
            {
                var hit = GetWorld3D().DirectSpaceState.IntersectRay(query);
                if (hit.Count == 0) return true;
                var collider = hit["collider"].AsGodotObject() as Node;
                if (collider != null && thing.IsAncestorOf(collider)) return true;
                if (collider is not CharacterBody3D body) return false;
                query.Exclude = new Godot.Collections.Array<Rid>(query.Exclude) { body.GetRid() };
            }
            return false;
        }

        private void BuyOrAmmoFromWallPanel(Seat s, WallBuyPanelNode wb)
        {
            int idx = FindWeaponIndex(wb.WeaponId);
            float disc = CaptainDiscount;
            if (!wb.TryBuy(_worldRouter, s.Combat.Owns(idx), out bool ammo, disc))
            {
                int need = ammo ? WallBuyPanelNode.Discounted(wb.AmmoPrice, disc) : WallBuyPanelNode.Discounted(wb.Price, disc);
                Toast(s, ammo ? $"Servono {need} punti per le munizioni." : $"Servono {need} punti.");
                return;
            }
            s.Combat.Equip(idx, full: true);   // a gun you already carry is simply refilled
            Toast(s, ammo ? $"Munizioni per {wb.DisplayName}!" : $"Equipaggiata: {wb.DisplayName}");
        }

        private static int FindWeaponIndex(string id)
        {
            var defs = DesertCatalog.WeaponDefinitions;
            for (int i = 0; i < defs.Length; i++)
                if (string.Equals(defs[i].id, id, StringComparison.Ordinal)) return i;
            return 0;
        }

        private bool FindNearestVehiclePrompt(Vector3 pPos, out string prompt)
        {
            prompt = "";
            if (_vehicles == null) return false;
            if (_vehicles.Plane != null && !_vehicles.Plane.IsPiloted && _vehicles.Plane.GlobalPosition.DistanceTo(pPos) <= 5.7f)
            {
                prompt = "Pilota Libeccio";
                return true;
            }
            float best = 4.2f;
            VehicleBikeRig nearest = null;
            foreach (VehicleBikeRig b in _vehicles.AllBikes)
            {
                if (b == null || b.IsMounted || b.IsCoasting) continue;
                float d = b.GlobalPosition.DistanceTo(pPos);
                if (d < best) { best = d; nearest = b; }
            }
            if (nearest != null)
            {
                prompt = $"Sali su {nearest.DisplayName}";
                return true;
            }
            return false;
        }
    }
}
