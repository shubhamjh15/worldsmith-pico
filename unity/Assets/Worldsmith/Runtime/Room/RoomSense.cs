using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;
using Worldsmith.App;
using Worldsmith.Core.Room;
#if WS_PICO_XR && UNITY_ANDROID && !UNITY_EDITOR
using ByteDance.PICO.XR;
#endif

namespace Worldsmith.World
{
    /// <summary>
    /// Builds the villagers' map of the real room. On a PICO headset (or emulator with scene data) it
    /// reads the room the player captured in PICO room setup, using the same calls as the SDK's own
    /// PXR_SceneCaptureManager: start the SceneCapture provider, query scene anchors, then turn each
    /// table, sofa or chair Box3D into a walkable top surface. It never launches room capture itself,
    /// so a demo is never interrupted; with no scan, or without the spatial-data permission, it uses
    /// RoomMap.VirtualFallback around the book.
    /// </summary>
    public sealed class RoomSense : MonoBehaviour
    {
        [Tooltip("Room space: the XR Origin. Room y = 0 is the floor with floor-level tracking.")]
        public Transform roomSpace;
        [Tooltip("Tracking space the anchors are reported in: the XR Origin's Camera Offset.")]
        public Transform trackingSpace;
        [Tooltip("Seconds to wait for scene data before using the fallback, counted once the spatial-data permission is settled.")]
        public float timeoutSeconds = 4f;
        [Tooltip("Seconds to wait for the player to answer the spatial-data permission dialog.")]
        public float permissionWaitSeconds = 60f;

        /// <summary>Raised once, with a real room or the fallback.</summary>
        public event Action<RoomMap> Ready;
        public RoomMap Map { get; private set; }

        private bool _started;
        private bool _providerRunning;

        /// <summary>Find the room around a book lying at <paramref name="bookTopWorld"/>.</summary>
        public void Sense(Vector3 bookTopWorld)
        {
            if (_started) { if (Map != null) Ready?.Invoke(Map); return; }
            _started = true;
            var bookTop = ToRoom(bookTopWorld);
#if WS_PICO_XR && UNITY_ANDROID && !UNITY_EDITOR
            _ = SenseRealRoom(bookTop);
#else
            Finish(RoomMap.VirtualFallback(bookTop), "no PICO scene data in this build");
#endif
        }

        /// <summary>A room-space point back to world space, for placing outposts.</summary>
        public Vector3 ToWorld(Vec3 room) =>
            roomSpace != null ? roomSpace.TransformPoint(new Vector3(room.x, room.y, room.z)) : new Vector3(room.x, room.y, room.z);

        private Vec3 ToRoom(Vector3 world)
        {
            var p = roomSpace != null ? roomSpace.InverseTransformPoint(world) : world;
            return new Vec3(p.x, p.y, p.z);
        }

        private void OnDisable() => StopProvider();

        /// <summary>
        /// The scene provider is only needed while anchors are read; left running it keeps the headset's
        /// scene service busy for nothing. PXR_MixedReality.StopSenseDataProvider(PxrSenseDataProviderType)
        /// is the call PICO's own PXR_Loader makes on shutdown (checked against PICO-Unity-SDK 6.3.2 at the
        /// commit pinned in Packages/manifest.json).
        /// </summary>
        private void StopProvider()
        {
            if (!_providerRunning) return;
            _providerRunning = false;
#if WS_PICO_XR && UNITY_ANDROID && !UNITY_EDITOR
            try { PXR_MixedReality.StopSenseDataProvider(PxrSenseDataProviderType.SceneCapture); }
            catch (Exception e) { Debug.LogWarning($"[Worldsmith] Could not stop the scene provider: {e.Message}"); }
#endif
        }

        private void Finish(RoomMap map, string why)
        {
            StopProvider(); // every path that reads the room ends here, with or without a scan
            if (this == null) return; // destroyed while the room was being read: nobody is listening
            if (Map != null) return;
            Map = map;
            Debug.Log($"[Worldsmith] Room: {(map.IsRealRoom ? "real room" : "fallback")} with {map.Surfaces.Count} surfaces ({why}).");
            Ready?.Invoke(map);
        }

#if WS_PICO_XR && UNITY_ANDROID && !UNITY_EDITOR
        private async Task SenseRealRoom(Vec3 bookTop)
        {
            var fallback = RoomMap.VirtualFallback(bookTop);
            try
            {
                // Scene anchors need PICO's spatial-data permission. The SDK would ask from inside
                // StartSenseDataProvider, but then the dialog eats the timeout below; ask first and wait for
                // the answer (normally already given at launch, see HeadsetPermissions).
                if (!HeadsetPermissions.IsGranted(HeadsetPermissions.SpatialData))
                {
                    if (HeadsetPermissions.SpatialDataAnswer != HeadsetPermissions.Answer.Waiting)
                        HeadsetPermissions.Request(HeadsetPermissions.SpatialData);
                    for (var waited = 0f; HeadsetPermissions.SpatialDataAnswer == HeadsetPermissions.Answer.Waiting && waited < permissionWaitSeconds; waited += 0.25f)
                    {
                        await Task.Delay(250);
                        if (this == null) return;
                    }
                    if (!HeadsetPermissions.IsGranted(HeadsetPermissions.SpatialData))
                    {
                        Finish(fallback, $"spatial data permission {HeadsetPermissions.SpatialDataAnswer.ToString().ToLowerInvariant()}");
                        return;
                    }
                }
                Debug.Log("[Worldsmith] Room: spatial data permission granted, reading the scan.");

                var timeout = Task.Delay(TimeSpan.FromSeconds(timeoutSeconds));
                var start = PXR_MixedReality.StartSenseDataProvider(PxrSenseDataProviderType.SceneCapture);
                _providerRunning = true;
                var startedFirst = await Task.WhenAny(start, timeout) == start;
                if (this == null) return; // destroyed meanwhile; OnDisable already stopped the provider
                if (!startedFirst || start.Result != PxrResult.SUCCESS)
                {
                    Finish(fallback, startedFirst ? $"scene provider did not start ({start.Result})" : "scene provider did not start in time");
                    return;
                }
                var query = PXR_MixedReality.QuerySceneAnchorAsync(default(System.Threading.CancellationToken));
                var queriedFirst = await Task.WhenAny(query, timeout) == query;
                if (this == null) return;
                if (!queriedFirst || query.Result.result != PxrResult.SUCCESS || query.Result.anchorDictionary.Count == 0)
                {
                    Finish(fallback, "no captured room");
                    return;
                }

                var surfaces = new List<RoomSurface>();
                float? floorY = null;
                foreach (var handle in query.Result.anchorDictionary.Keys)
                {
                    if (PXR_MixedReality.GetSceneSemanticLabel(handle, out var label) != PxrResult.SUCCESS) continue;
                    if (PXR_MixedReality.LocateAnchor(handle, out var anchorPos, out var anchorRot) != PxrResult.SUCCESS) continue;
                    if (label == PxrSemanticLabel.Floor)
                    {
                        floorY = TrackingToRoom(anchorPos).y;
                        continue;
                    }
                    var kind = RoomSurface.KindFromLabel(label.ToString());
                    if (kind == SurfaceKind.Other) continue; // lamps, plants and fridges are not places to live
                    if (PXR_MixedReality.GetSceneBox3DData(handle, out var boxPos, out var boxRot, out var extent) != PxrResult.SUCCESS) continue;
                    if (TryTopOf(anchorPos, anchorRot, boxPos, boxRot, extent, out var centre, out var hx, out var hz))
                        surfaces.Add(new RoomSurface("anchor-" + handle, kind, centre, hx, hz));
                }

                // The book's own patch of table is home, even if the scan merged it into a bigger desk.
                surfaces.Add(new RoomSurface("table", SurfaceKind.Table, bookTop, 0.35f, 0.25f));
                surfaces.Add(new RoomSurface("floor", SurfaceKind.Floor, new Vec3(bookTop.x, floorY ?? 0f, bookTop.z), 3f, 3f));
                var map = new RoomMap(surfaces, "table", isRealRoom: true);
                Finish(map.TryNextFrontier(new HashSet<string> { "table" }, out _, out _, out _) ? map : fallback,
                       $"{surfaces.Count - 2} scanned surfaces");
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[Worldsmith] Room sensing failed, using the fallback: {e.Message}");
                Finish(fallback, "error");
            }
        }

        /// <summary>
        /// The walkable top of a scene box: transform all eight corners into room space, take the highest
        /// y as the top and their footprint as an axis-aligned rectangle. Works whatever axis order the
        /// box uses, as long as the furniture stands upright.
        /// </summary>
        private bool TryTopOf(Vector3 anchorPos, Quaternion anchorRot, Vector3 boxPos, Quaternion boxRot, Vector3 extent,
                              out Vec3 centre, out float halfX, out float halfZ)
        {
            centre = default; halfX = halfZ = 0f;
            if (extent.x <= 0f || extent.y <= 0f || extent.z <= 0f) return false;
            var min = new Vector3(float.MaxValue, float.MaxValue, float.MaxValue);
            var max = new Vector3(float.MinValue, float.MinValue, float.MinValue);
            var half = extent * 0.5f;
            for (var i = 0; i < 8; i++)
            {
                var local = new Vector3((i & 1) == 0 ? -half.x : half.x, (i & 2) == 0 ? -half.y : half.y, (i & 4) == 0 ? -half.z : half.z);
                var tracking = anchorPos + anchorRot * (boxPos + boxRot * local);
                var room = TrackingToRoom(tracking);
                min = Vector3.Min(min, room);
                max = Vector3.Max(max, room);
            }
            centre = new Vec3((min.x + max.x) * 0.5f, max.y, (min.z + max.z) * 0.5f);
            halfX = (max.x - min.x) * 0.5f;
            halfZ = (max.z - min.z) * 0.5f;
            return max.y > 0.05f; // anything flush with the floor is just floor
        }

        private Vector3 TrackingToRoom(Vector3 tracking)
        {
            var world = trackingSpace != null ? trackingSpace.TransformPoint(tracking) : tracking;
            return roomSpace != null ? roomSpace.InverseTransformPoint(world) : world;
        }
#endif
    }
}
