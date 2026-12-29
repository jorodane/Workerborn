using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.Rendering;

namespace Workerborn
{
    // Mesh picking and the display outline use separate render targets.
    [DefaultExecutionOrder(-25)]
    public sealed class PointerTargeting : MonoBehaviour
    {
        public const int HoverAssistLayer = 13;
        private const float PointerDistance = 200f;
        [SerializeField]
        private Material maskMaterial;
        [SerializeField, Range(2f, 5f)]
        private float outlinePixels = 3f;
        private Material silhouetteMaterial;
        private RenderTexture silhouette, outline;
        [SerializeField, Range(256, 1536), Tooltip("GPU readback resolution for mesh picking.")]
        private int maskWidth = 768;
        [SerializeField, Range(10, 60)]
        private float capturesPerSecond = 30;
        [SerializeField]
        private Color highlightColor = new Color(1f, .88f, .36f, 1);
        [SerializeField]
        private TargetLinkView link;
        [SerializeField]
        private Color pressedColor = new Color(1f, .55f, .12f, 1f);
        private WorldTargetReference pressTarget;
        private CameraVisibility visibility;
        private Terrain terrain;
        private Mesh terrainMask;
        private Vector3[] terrainVertices;
        private CapsuleCollider playerCollider;
        private Vector2 worldPointer;
        private bool pointerOnWorld;
        private WorldNameplateView hoveredPlate;
        internal bool IsHoveringPlayer { get; private set; }
        public bool IsPressed => CurrentTarget != null && CurrentTarget == pressTarget.Target && WorkerbornInput.Held("Gameplay/Interact");

        private VillagePrototype game;
        private RenderTexture mask;
        private Texture2D synchronous;
        private bool flipReadback;
        private byte[] pixels;
        private WorldTargetReference[] snapshot;
        private readonly List<WorldTargetReference> frameTargets = new List<WorldTargetReference>();
        private readonly List<RaycastResult> uiHits = new List<RaycastResult>();
        private readonly RaycastHit[] worldHits = new RaycastHit[128];
        private readonly RaycastHit[] hoverHits = new RaycastHit[8];
        private readonly Plane[] maskFrustum = new Plane[6];
        private Renderer[] staticGeometry;
        private readonly List<Renderer> actorGeometry = new List<Renderer>();
        private readonly Dictionary<Renderer, int> targetIds = new Dictionary<Renderer, int>();
        private readonly List<Material> materials = new List<Material>();
        private CommandBuffer drawCommands;
        private MaterialPropertyBlock windOverrides;
        private static readonly int BigWind = Shader.PropertyToID("_Big_Wind_Amount");
        private static readonly int SmallWind = Shader.PropertyToID("_Small_Wind_Amount");
        private static readonly int SelectionWind = Shader.PropertyToID("_SelectionWind");
        private AsyncGPUReadbackRequest request;
        private bool waiting;
        private bool useAsyncReadback;
        private float nextCapture;
        private int capturedWidth, capturedHeight;
        private int generation;
        private WorldTargetReference currentTarget;
        private HeldWorldTarget controlTarget;
        private GameObject hoveredUi;
        public WorldInteractable CurrentTarget
        {
            get
            {
                var target = currentTarget.Target;
                return CanPointAt(target) ? target : null;
            }
        }

        // A walk may reserve normal world actions while allowing a single
        // selectable guide. Keep the regular mesh/outline and nameplate paths.
        private bool CanPickTargets => game.Hud.AllowsGroundItems || game.Worker.DialogueFollowTarget != null;

        // Use the same gate for mouse-down, held targets, nameplates and the
        // render pass. Carry state can change after the GPU mask was captured.
        internal bool CanPointAt(WorldInteractable target)
        {
            if (target == null || !target.CanInteract || game == null || game.Worker == null ||
                game.Hud == null || game.IsAppearanceEditing || game.WorldToolInput ||
                !game.SharesMap(target.transform.position) || game.ObscuredByWeather(target.transform.position)) return false;
            var worker = game.Worker;
            if (!game.Hud.AllowsGroundItems) return target == worker.DialogueFollowTarget;
            if (game.Hud.IsHoldingItem)
                return worker.AcceptsItemTransferCommands && IsItemRecipient(target);
            return target != worker.CurrentMount && worker.CanRequestInteraction(target);
        }

        internal InteractionCursor CursorKind { get; private set; }
        internal GameObject HoveredUi => hoveredUi != null ? hoveredUi : null;
        internal TimberThrowAim ThrowAim { get; private set; }
        internal Vector3 ThrowDestination { get; private set; }

        public void Initialize(VillagePrototype owner, TargetLinkView targetLink)
        {
            game = owner;
            link = targetLink;
            playerCollider = game.Worker.GetComponent<CapsuleCollider>();
            visibility = game.WorldCamera.GetComponent<CameraVisibility>();
            drawCommands = new CommandBuffer();
            if (maskMaterial != null)
                silhouetteMaterial = new Material(maskMaterial);
            terrain = game.GroundTerrain;
            useAsyncReadback = SystemInfo.supportsAsyncGPUReadback;
            RefreshStaticGeometry();
            RebuildTerrainMask();
            TerrainCallbacks.heightmapChanged += TerrainChanged;
        }

        internal void RefreshStaticGeometry()
        {
            var geometry = new List<Renderer>();
            foreach (var renderer in FindObjectsByType<Renderer>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (renderer.gameObject.scene == game.gameObject.scene && renderer.gameObject.layer != VillageWeather.SkyLayer &&
                    renderer is MeshRenderer && renderer.GetComponentInParent<WorldInteractable>(true) == null &&
                    renderer.GetComponentInParent<HarvestWorker>(true) == null &&
                    renderer.GetComponentInParent<VillageEffects>(true) == null)
                    geometry.Add(renderer);
            staticGeometry = geometry.ToArray();
            InvalidatePicking();
        }

        internal void InvalidatePicking()
        {
            generation++;
            pixels = null;
            nextCapture = 0f;
        }

        private void TerrainChanged(Terrain changed, RectInt region, bool synced)
        {
            if (changed != terrain || terrain == null || terrain.terrainData == null) return;
            var data = terrain.terrainData;
            int intervals = data.heightmapResolution - 1, steps = Mathf.Min(128, intervals), side = steps + 1;
            if (terrainMask == null || terrainVertices?.Length != side * side ||
                terrainVertices[steps].x != data.size.x || terrainVertices[steps * side].z != data.size.z)
            {
                RebuildTerrainMask();
                return;
            }

            // Reuse the depth proxy during a thaw. A small patch normally
            // touches only one or two samples of the coarse selection mesh.
            float ratio = (float)steps / intervals;
            bool moved = false;
            int x0 = Mathf.Max(0, Mathf.FloorToInt(region.xMin * ratio)), x1 = Mathf.Min(steps, Mathf.CeilToInt(region.xMax * ratio));
            int z0 = Mathf.Max(0, Mathf.FloorToInt(region.yMin * ratio)), z1 = Mathf.Min(steps, Mathf.CeilToInt(region.yMax * ratio));
            for (int z = z0; z <= z1; z++)
            for (int x = x0; x <= x1; x++)
            {
                int index = z * side + x;
                float height = data.GetInterpolatedHeight((float)x / steps, (float)z / steps);
                if (terrainVertices[index].y == height) continue;
                terrainVertices[index].y = height;
                moved = true;
            }
            if (!moved) return;
            terrainMask.vertices = terrainVertices;
            terrainMask.RecalculateBounds();
            InvalidatePicking();
        }

        // Selection-only depth proxy, derived from the authored Terrain. It never creates map objects.
        private void RebuildTerrainMask()
        {
            if (terrainMask != null)
                Destroy(terrainMask);
            if (terrain == null || terrain.terrainData == null)
                return;
            var data = terrain.terrainData;
            int steps = Mathf.Min(128, data.heightmapResolution - 1), side = steps + 1;
            var vertices = new Vector3[side * side];
            var uv = new Vector2[vertices.Length];
            var triangles = new int[steps * steps * 6];
            for (int z = 0; z <= steps; z++)
                for (int x = 0; x <= steps; x++)
                {
                    float u = (float)x / steps, v = (float)z / steps;
                    int i = z * side + x;
                    vertices[i] = new Vector3(u * data.size.x, data.GetInterpolatedHeight(u, v), v * data.size.z);
                    uv[i] = new Vector2(u, v);
                }

            int t = 0;
            for (int z = 0; z < steps; z++)
                for (int x = 0; x < steps; x++)
                {
                    int a = z * side + x, b = a + side;
                    triangles[t++] = a;
                    triangles[t++] = b;
                    triangles[t++] = a + 1;
                    triangles[t++] = a + 1;
                    triangles[t++] = b;
                    triangles[t++] = b + 1;
                }

            terrainVertices = vertices;
            terrainMask = new Mesh
            {
                name = "Authored terrain selection depth",
                hideFlags = HideFlags.HideAndDontSave,
                vertices = vertices,
                uv = uv,
                triangles = triangles
            };
            terrainMask.RecalculateBounds();
        }

        private WorldTargetReference rightTarget;
        private Vector3? rightGround;

        public bool OverUi(Vector2 position) => UiAt(position) != null;
        internal bool IsOverNameplate(WorldNameplateView view) => pointerOnWorld && view.isActiveAndEnabled &&
            RectTransformUtility.RectangleContainsScreenPoint(view.Rect, worldPointer);

        public GameObject UiAt(Vector2 position)
        {
            if (EventSystem.current == null || !WorkerbornInput.IsFinite(position))
                return null;
            uiHits.Clear();
            EventSystem.current.RaycastAll(new PointerEventData(EventSystem.current) { position = position }, uiHits);
            foreach (var hit in uiHits)
                if (hit.gameObject != null)
                    return hit.gameObject;
            return null;
        }

        internal bool TryPlacementPoint(Vector2 screen, out Vector3 point, out VillageFacility facility)
        {
            facility = null;
            point = default;
            if (!WorkerbornInput.IsInView(game.WorldCamera, screen) || OverUi(screen) ||
                !TryWorldHit(game.WorldCamera.ScreenPointToRay(screen), out var hit, includeFacilities: true))
                return false;
            point = hit.point;
            facility = hit.collider.GetComponentInParent<VillageFacility>();
            return facility != null || game.IsGround(hit.collider);
        }

        public bool TryDropPoint(Vector2 screen, out Vector3 point)
        {
            point = default;
            if (game == null || !WorkerbornInput.IsInView(game.WorldCamera, screen))
                return false;
            GameObject ui = UiAt(screen);
            if ((ui != null && InteractiveNameplate(ui) == null) ||
                !TryWorldHit(screen, out var hit) || !game.IsGround(hit.collider))
                return false;
            point = hit.point;
            return true;
        }

        internal WorldInteractable HeldItemTarget(Vector2 screen)
        {
            if (game == null || !WorkerbornInput.IsInView(game.WorldCamera, screen))
                return null;
            var ui = UiAt(screen);
            var plate = InteractiveNameplate(ui);
            if (ui != null && plate == null)
                return null;
            var target = plate != null ? plate.Target : PickTarget(screen, control: false);
            // For direct clicks use the same mesh picking as ordinary interactions. A physics
            // fallback also makes authored receivers usable while a fresh mask is being captured.
            if (target == null && ui == null)
                target = PickReceiverCollider(screen);
            return IsItemRecipient(target) && game.SharesMap(target.transform.position) ? target : null;
        }

        private bool IsItemRecipient(WorldInteractable target) => target != null && target.CanInteract &&
            target.gameObject.scene == game.gameObject.scene && (target is VillageFacilityStock or CampfireView or CampWorkSpot { MaterialPile: true } ||
                target.TryGetComponent<HarvestWorker>(out var recipient) && recipient != game.Worker);

        private WorldInteractable PickReceiverCollider(Vector2 screen)
        {
            Ray ray = game.WorldCamera.ScreenPointToRay(screen);
            int layers = VillageMapProp.PointerLayers | (1 << HoverAssistLayer);
            int count = Physics.RaycastNonAlloc(ray, worldHits, PointerDistance, layers, QueryTriggerInteraction.Collide);
            var hits = worldHits;
            if (count == worldHits.Length)
            {
                hits = Physics.RaycastAll(ray, PointerDistance, layers, QueryTriggerInteraction.Collide);
                count = hits.Length;
            }
            float closest = PointerDistance;
            WorldInteractable result = null;
            for (int i = 0; i < count; i++)
            {
                var hit = hits[i];
                if (hit.distance >= closest || visibility != null && visibility.IgnorePointerCollider(hit.collider))
                    continue;
                var target = hit.collider.GetComponentInParent<WorldInteractable>();
                if (target == null && hit.collider.isTrigger)
                    continue;
                closest = hit.distance;
                result = IsItemRecipient(target) ? target : null;
            }
            return result;
        }

        private static WorldNameplateView InteractiveNameplate(GameObject ui)
        {
            var plate = ui != null ? ui.GetComponentInParent<WorldNameplateView>() : null;
            return plate != null && !plate.IsQuestLabel(ui) ? plate : null;
        }

        private void Update()
        {
            pointerOnWorld = IsHoveringPlayer = false;
            hoveredPlate = null;
            hoveredUi = null;
            ThrowAim = TimberThrowAim.None;
            if (!WorkerbornInput.Held("Gameplay/Target"))
            {
                controlTarget.Release();
            }
            if (game == null)
                return;
            if (!WorkerbornInput.TryGetPointerPosition(out var cursor) || !WorkerbornInput.IsInView(game.WorldCamera, cursor))
            {
                currentTarget = pressTarget = rightTarget = default;
                rightGround = null;
                ShowCursor(InteractionCursor.Default);
                return;
            }

            var ui = hoveredUi = UiAt(cursor);
            bool canPick = CanPickTargets;
            if (game.IsAppearanceEditing || game.DialogueBlocksInput && !canPick || game.WorldToolInput)
            {
                // A walk can reserve world interactions without taking over steering.
                // Placement still owns its confirmation click.
                bool steer = game.WorldToolInput ? game.CanMoveDuringTool && !game.PlacementInput : game.PresentedWalk != null;
                if (!game.IsAppearanceEditing && steer && ui == null && WorkerbornInput.Pressed("Gameplay/Interact"))
                    MoveOnGround(cursor);
                currentTarget = pressTarget = rightTarget = default;
                rightGround = null;
                ShowCursor(game.CameraRig.IsOrbiting ? InteractionCursor.Orbit : InteractionCursor.Default);
                return;
            }
            var plate = InteractiveNameplate(ui);
            hoveredPlate = plate;
            bool overUi = ui != null && plate == null;
            var worker = game.Worker;
            bool aimingThrow = worker.AimingTimberThrow && worker.CanPerformWorldActions && !game.ControlsBlocked;
            worldPointer = cursor;
            pointerOnWorld = !overUi && !aimingThrow && canPick && !game.Hud.IsHoldingItem;
            bool control = WorkerbornInput.Held("Gameplay/Target");
            bool pressed = WorkerbornInput.Pressed("Gameplay/Interact");
            bool rightPressed = WorkerbornInput.Pressed("Camera/OrbitRight");
            WorldInteractable target = null;
            if (aimingThrow && !overUi && !game.CameraRig.IsOrbiting)
                UpdateThrowAim(cursor, worker);
            bool holding = game.Hud.IsHoldingItem;
            if (!aimingThrow && canPick)
            {
                if (holding)
                    target = HeldItemTarget(cursor);
                else if (control && !game.ControlsBlocked)
                {
                    // A Ctrl acquisition belongs to this held key, not to each
                    // GPU mask readback. A dead/recycled target stays lost
                    // until the player releases Ctrl and searches again.
                    if (!controlTarget.Acquired && !overUi)
                    {
                        var found = plate != null && plate.Target != null && plate.Target.CanTarget
                            ? plate.Target : PickTarget(cursor, control: true);
                        if (CanPointAt(found))
                        {
                            controlTarget.TryAcquire(found);
                        }
                    }
                    if (!overUi)
                        target = controlTarget.Target;
                }
                else if (plate != null)
                    target = plate.Target;
                else if (!overUi)
                    target = PickTarget(cursor, control: false);
            }

            if (!CanPointAt(target))
                target = null;
            if (rightPressed)
            {
                rightTarget = new WorldTargetReference(holding ? null : target);
                rightGround = null;
                if (pointerOnWorld && ui == null && !game.Hud.MeasuringVessel && !rightTarget.IsAssigned &&
                    TryPlacementPoint(cursor, out var ground, out var facility) && facility == null)
                    rightGround = ground;
                game.Hud.CloseWorldContext();
            }
            ShowCursor(game.CameraRig.IsOrbiting ? InteractionCursor.Orbit :
                ThrowAim != TimberThrowAim.None ? InteractionCursor.Throw :
                target == null ? InteractionCursor.Default :
                holding ? InteractionCursor.Manage : target.CursorFor(worker));
            if (pointerOnWorld && target == null && playerCollider != null)
            {
                Ray ray = game.WorldCamera.ScreenPointToRay(cursor);
                IsHoveringPlayer = playerCollider.Raycast(ray, out var playerHit, PointerDistance) &&
                    (!TryWorldHit(ray, out var cover) || cover.distance >= playerHit.distance);
            }
            if (WorkerbornInput.Released("Camera/OrbitRight"))
            {
                if (game.CameraRig.RightClickThisFrame)
                {
                    if (rightTarget.Target != null)
                        game.Hud.OpenWorldContext(rightTarget.Target, cursor);
                    else if (!rightTarget.IsAssigned && !overUi && game.Hud.AllowsGroundItems && !game.Hud.HasQuantityPrompt)
                    {
                        if (!rightGround.HasValue || !pointerOnWorld || ui != null ||
                            !game.Hud.TryOpenGroundContext(rightGround.Value, cursor))
                            worker.Cancel();
                    }
                }
                rightTarget = default;
                rightGround = null;
            }

            if (pressed)
                pressTarget = new WorldTargetReference(target);
            if (!WorkerbornInput.Held("Gameplay/Interact"))
                pressTarget = default;
            currentTarget = new WorldTargetReference(target);
            if (!pressed)
                return;

            if (ui == null || ui.GetComponentInParent<WorldContextView>() == null)
                game.Hud.CloseWorldContext();
            if (worker.RidingPerson && !overUi && TryMovementPoint(cursor, out _))
            {
                worker.LeavePiggyback();
                return;
            }
            if (!canPick)
                return;
            if (game.Hud.IsHoldingItem)
            {
                if (!overUi)
                    game.Hud.DropHeldOnGround(cursor);
                return;
            }
            if (aimingThrow)
            {
                if (ThrowAim != TimberThrowAim.None)
                    worker.ThrowLogs(ThrowAim, ThrowDestination);
                return;
            }
            if (!overUi && worker.HandleTimberClick(target))
                return;
            if (target != null)
                target.RequestInteraction(game.Worker, game.WorldCamera.ScreenPointToRay(cursor));
            else if (!overUi && !control)
                MoveOnGround(cursor);
        }

        private void MoveOnGround(Vector2 cursor)
        {
            if (game.Worker.AcceptsDirectMovement && TryMovementPoint(cursor, out var point))
                game.Worker.CommandMove(point, WorkerbornInput.Held("Gameplay/Walk"));
        }

        private void UpdateThrowAim(Vector2 screen, HarvestWorker worker)
        {
            ThrowAim = TimberThrowAim.NoGround;
            if (!TryWorldHit(screen, out var hit) || !game.IsGround(hit.collider))
                return;
            var destination = TimberLocation.Planar(hit.point);
            if (!game.IsTimberGround(destination))
                return;
            ThrowDestination = hit.point;
            ThrowAim = TimberWork.WithinThrowRange(TimberLocation.Planar(worker.StandingPosition), destination, worker.CharacterState.ThrowRange)
                ? TimberThrowAim.Ready : TimberThrowAim.OutOfRange;
        }

        private WorldInteractable SnapshotTarget(int id) => snapshot != null && id > 0 && id < snapshot.Length ? snapshot[id].Target : null;

        private WorldInteractable PickTarget(Vector2 cursor, bool control)
        {
            if (!HasMask)
                return control ? null : PickHoverAssist(cursor, fallbackOnly: true);
            if (!control)
            {
                int id = TargetMaskGeometry.IdAtScreen(pixels, mask.width, mask.height, flipReadback,
                    cursor.x, cursor.y, Screen.width, Screen.height);
                var target = id != 0 ? SnapshotTarget(id) : null;
                if (target is VillageMount mount && !mount.CoversPointer(game.WorldCamera.ScreenPointToRay(cursor)))
                    target = null;
                // The async ID belongs to a previous pose, including on hover.
                if (target != null &&
                    !TargetBoundsCover(target, game.WorldCamera.ScreenPointToRay(cursor), PointerDistance))
                    target = null;
                return target ?? PickHoverAssist(cursor);
            }
            if (TargetMaskGeometry.Closest(pixels, mask.width, mask.height, flipReadback, cursor.x, cursor.y,
                Screen.width, Screen.height, out var closest, IsLivingTarget))
                return SnapshotTarget(closest.Id);
            return null;
        }

        private bool IsLivingTarget(int id)
        {
            var target = SnapshotTarget(id);
            return target != null && target.CanTarget && CanPointAt(target);
        }

        private WorldInteractable PickHoverAssist(Vector2 cursor, bool fallbackOnly = false)
        {
            Ray ray = game.WorldCamera.ScreenPointToRay(cursor);
            const int layer = 1 << HoverAssistLayer;
            var hits = hoverHits;
            int count = Physics.RaycastNonAlloc(ray, hits, PointerDistance, layer, QueryTriggerInteraction.Collide);
            if (count == hits.Length)
            {
                hits = Physics.RaycastAll(ray, PointerDistance, layer, QueryTriggerInteraction.Collide);
                count = hits.Length;
            }
            if (count == 0)
                return null;

            float nearest = TryWorldHit(ray, out var blocker) ? blocker.distance : PointerDistance;
            WorldInteractable candidate = null;
            for (int i = 0; i < count; i++)
            {
                var hit = hits[i];
                if (hit.distance >= nearest || !hit.collider.isTrigger)
                    continue;
                var target = hit.collider.GetComponentInParent<WorldInteractable>();
                if (target == null || !target.CanInteract || target.gameObject.scene != game.gameObject.scene ||
                    !game.SharesMap(target.transform.position) || !CanPointAt(target))
                    continue;
                if (fallbackOnly && target != game.Worker.DialogueFollowTarget && target is not
                    (VillageBuildingDoor or VillageBed or VillageMount or CampfireView or VillageInteractable { IsRemotePlayer: true }))
                    continue;

                target.GetComponentsInChildren(false, actorGeometry);
                foreach (var renderer in actorGeometry)
                {
                    if (!IsPickVisible(renderer))
                        continue;
                    nearest = hit.distance;
                    candidate = target;
                    break;
                }
            }
            return candidate;
        }

        private bool TryWorldHit(Vector2 cursor, out RaycastHit nearest) =>
            TryWorldHit(game.WorldCamera.ScreenPointToRay(cursor), out nearest);

        internal bool TryMovementPoint(Vector2 cursor, out Vector3 point)
        {
            point = default;
            if (game == null || game.IsAppearanceEditing || !WorkerbornInput.IsInView(game.WorldCamera, cursor))
                return false;
            var ground = game.CurrentGroundCollider;
            if (ground == null || !ground.enabled || !ground.gameObject.activeInHierarchy)
                return false;
            var ray = game.WorldCamera.ScreenPointToRay(cursor);
            float distance;
            if (ground is BoxCollider box)
            {
                if (!GroundClickProjection.TryFlatPoint(ray, box.bounds, game.Worker.StandingPosition,
                    game.InRebirthZone, PointerDistance, out point, out distance))
                    return false;
                if (game.InRebirthZone)
                    point = game.Worker.LimitToWalkableEdge(point);
            }
            else
            {
                if (!ground.Raycast(ray, out var hit, PointerDistance))
                    return false;
                point = hit.point;
                distance = hit.distance;
            }

            // The actual current map floor is independent of GPU picking.
            // Keep real meshes in front of it as blockers, as for item drops.
            if (TryWorldHit(ray, out var blocker) && blocker.collider != ground && blocker.distance <= distance)
                return false;
            // Interactive hits were handled by PickTarget before movement.
            // An unavailable mask is not evidence of a hit. In particular,
            // a canopy's bounding box can cover a whole stretch of clear trail.
            return true;
        }

        private bool TargetBoundsCover(WorldInteractable target, Ray ray, float maxDistance)
        {
            target.GetComponentsInChildren(false, actorGeometry);
            foreach (var renderer in actorGeometry)
            {
                if (!IsPickVisible(renderer))
                    continue;
                var bounds = renderer.bounds;
                bounds.Expand(.05f); // account for a reduced-resolution mask edge
                if (bounds.IntersectRay(ray, out float distance) && distance <= maxDistance)
                    return true;
            }
            return false;
        }

        private bool TryWorldHit(Ray ray, out RaycastHit nearest, bool includeFacilities = false)
        {
            int count = Physics.RaycastNonAlloc(ray, worldHits, PointerDistance, VillageMapProp.PointerLayers, QueryTriggerInteraction.Ignore);
            var hits = worldHits;
            if (count == worldHits.Length)
            {
                hits = Physics.RaycastAll(ray, PointerDistance, VillageMapProp.PointerLayers, QueryTriggerInteraction.Ignore);
                count = hits.Length;
            }

            nearest = default;
            float distance = float.MaxValue;
            bool found = false;
            for (int i = 0; i < count; i++)
            {
                if (hits[i].distance >= distance ||
                    (hits[i].collider.GetComponentInParent<WorldInteractable>() != null &&
                     (!includeFacilities || hits[i].collider.GetComponentInParent<VillageFacility>() == null)) ||
                    visibility != null && visibility.IgnorePointerCollider(hits[i].collider))
                    continue;
                nearest = hits[i];
                distance = hits[i].distance;
                found = true;
            }

            return found;
        }

        private bool HasMask => pixels != null && mask != null && capturedWidth == Screen.width && capturedHeight == Screen.height;

        private void LateUpdate()
        {
            if (game == null)
                return;
            var selected = CurrentTarget;
            if (selected == null || !selected.CanInteract || silhouetteMaterial == null || !CanPickTargets || game.IsAppearanceEditing)
            {
                link?.Hide();
                game.Hud.SetSelectionOutline(null);
                return;
            }

            var camera = game.WorldCamera;
            if (camera.pixelWidth < 1 || camera.pixelHeight < 1)
                return;
            EnsureOutlineTextures(camera.pixelWidth, camera.pixelHeight);
            ShowTargetLink(selected, IsPressed ? pressedColor : highlightColor);
        }

        private void OnEnable() => RenderPipelineManager.beginCameraRendering += RenderForWorldCamera;

        private void RenderForWorldCamera(ScriptableRenderContext context, Camera camera)
        {
            if (CharacterCreationFlow.IsOpen || game == null || game.IsAppearanceEditing || camera != game.WorldCamera || maskMaterial == null ||
                Screen.width < 1 || Screen.height < 1 || !CanPickTargets)
                return;

            var active = RenderTexture.active;
            try
            {
                if (!waiting && Time.unscaledTime >= nextCapture)
                {
                    EnsureTexture();
                    DrawMask(mask);
                    Capture();
                }
                var selected = CurrentTarget;
                if (selected != null && selected.CanInteract && silhouette != null && silhouetteMaterial != null &&
                    silhouette.width == camera.pixelWidth && silhouette.height == camera.pixelHeight)
                {
                    if (selected is VillageMount mount && !(controlTarget.Acquired && controlTarget.Target == selected) && (hoveredPlate == null || hoveredPlate.Target != selected) &&
                        !mount.CoversPointer(camera.ScreenPointToRay(worldPointer)))
                        game.Hud.SetSelectionOutline(null);
                    else
                    {
                        DrawOutline(selected, IsPressed ? pressedColor : highlightColor);
                        game.Hud.SetSelectionOutline(outline);
                    }
                }
                else game.Hud.SetSelectionOutline(null);
            }
            finally
            {
                RenderTexture.active = active;
            }
        }

        private void DrawOutline(WorldInteractable selected, Color tint)
        {
            // Use the camera and animated meshes for this frame. Only picking waits for readback.
            DrawMask(silhouette, selected);
            // One replacement pass from the current binary mask. A camera
            // colour buffer or a previous edge image must never be an input.
            silhouetteMaterial.SetColor("_OutlineTint", tint);
            silhouetteMaterial.SetVector("_SelectionOffsets", new Vector4(-Mathf.Floor(outlinePixels * .5f),
                Mathf.Ceil(outlinePixels * .5f), 0, 0));
            outline.DiscardContents();
            Graphics.Blit(silhouette, outline, silhouetteMaterial, 1);
        }

        private void EnsureOutlineTextures(int width, int height)
        {
            if (silhouette != null && silhouette.width == width && silhouette.height == height)
                return;
            ReleaseOutlineTextures();
            silhouette = NewOutlineTexture(width, height, 24, FilterMode.Point, "Selection coverage");
            outline = NewOutlineTexture(width, height, 0, FilterMode.Bilinear, "Visible selection edges");
        }

        private static RenderTexture NewOutlineTexture(int width, int height, int depth, FilterMode filter, string label)
        {
            var result = new RenderTexture(width, height, depth, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear)
            {
                name = label, filterMode = filter, wrapMode = TextureWrapMode.Clamp
            };
            result.Create();
            return result;
        }

        private void ReleaseOutlineTextures()
        {
            foreach (var texture in new[] { silhouette, outline })
                if (texture != null)
                {
                    texture.Release();
                    Destroy(texture);
                }
        }

        private void ShowTargetLink(WorldInteractable selected, Color tint)
        {
            if (link == null)
                return;
            if (selected == null || !selected.CanInteract)
            {
                link.Hide();
                return;
            }
            if (selected.CanTarget && WorkerbornInput.Held("Gameplay/Target"))
            {
                Vector3 center = game.WorldCamera.WorldToScreenPoint(selected.TargetCenter);
                if (center.z > 0)
                {
                    link.SetSilhouetteMask(silhouette, SystemInfo.graphicsUVStartsAtTop);
                    link.Show(game.Hud.CanvasRect, WorkerbornInput.Point, center, tint);
                    return;
                }
            }
            link.Hide();
        }

        private void EnsureTexture()
        {
            int w = Mathf.Min(maskWidth, Screen.width), h = Mathf.Max(1, Mathf.RoundToInt(w * (float)Screen.height / Screen.width));
            if (mask != null && mask.width == w && mask.height == h)
                return;
            if (waiting)
                return;
            if (mask != null)
            {
                mask.Release();
                Destroy(mask);
            }

            mask = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear)
            {
                name = "Target silhouettes",
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp,
                antiAliasing = 1
            };
            mask.Create();
            pixels = null;
        }

        private void DrawMask(RenderTexture destination, WorldInteractable selected = null)
        {
            bool forOutline = selected != null;
            if (!forOutline)
            {
                frameTargets.Clear();
                frameTargets.Add(default);
            }
            targetIds.Clear();
            foreach (var item in WorldInteractable.Active)
            {
                if (item == null || item.gameObject.scene != game.gameObject.scene || !game.SharesMap(item.transform.position))
                    continue;
                int id = item == selected ? 1 : 0;
                if (!forOutline && item.CanInteract)
                {
                    id = frameTargets.Count;
                    frameTargets.Add(new WorldTargetReference(item));
                }
                item.GetComponentsInChildren(false, actorGeometry);
                foreach (var renderer in actorGeometry)
                    if (renderer.enabled)
                        targetIds[renderer] = id;
            }

            var command = PrepareMask(destination, forOutline ? "Selection coverage and visibility" : "Workerborn visible target mask");
            // Keep coverage in red. Draw the entire subject first,
            // then let nearer surfaces erase only its visibility in alpha.
            int occluderPass = forOutline ? 2 : 0;
            if (forOutline)
                foreach (var pair in targetIds)
                    if (pair.Value == 1)
                        Draw(command, pair.Key, Vector4.one, includeFaded: true);

            if (terrainMask != null && terrain != null)
            {
                command.SetGlobalTexture("_SelectionBaseMap", Texture2D.whiteTexture);
                command.SetGlobalVector("_SelectionMapST", new Vector4(1, 1, 0, 0));
                command.SetGlobalFloat("_SelectionCutoff", 0);
                command.SetGlobalVector("_SelectionId", Vector4.zero);
                command.SetGlobalVector(SelectionWind, Vector4.zero);
                command.DrawMesh(terrainMask, terrain.transform.localToWorldMatrix, maskMaterial, 0, occluderPass);
            }

            foreach (var renderer in staticGeometry)
                if (renderer != null && !targetIds.ContainsKey(renderer))
                    Draw(command, renderer, Vector4.zero, occluderPass);
            game.Worker.GetComponentsInChildren(false, actorGeometry);
            foreach (var renderer in actorGeometry)
                if (!targetIds.ContainsKey(renderer))
                    Draw(command, renderer, Vector4.zero, occluderPass);
            foreach (var pair in targetIds)
            {
                int id = pair.Value;
                if (forOutline && id != 0) continue;
                var color = forOutline ? Vector4.zero
                    : new Vector4((id & 255) / 255f, ((id >> 8) & 255) / 255f, ((id >> 16) & 255) / 255f,
                        id > 0 && frameTargets[id].Target?.CanTarget == true ? 1f : 0f);
                Draw(command, pair.Key, color, occluderPass);
            }
            Graphics.ExecuteCommandBuffer(command);
        }

        // The colour and depth attachments both belong to one camera pose.
        // Clear commands as well as pixels before reusing the capture target.
        internal static void BeginMask(CommandBuffer command, RenderTexture destination)
        {
            command.Clear();
            command.SetRenderTarget(destination, RenderBufferLoadAction.DontCare, RenderBufferStoreAction.Store);
            command.DisableScissorRect();
            command.SetViewport(new Rect(0, 0, destination.width, destination.height));
            command.ClearRenderTarget(true, true, Color.clear);
        }

        private CommandBuffer PrepareMask(RenderTexture destination, string label)
        {
            var command = drawCommands;
            command.name = label;
            BeginMask(command, destination);
            command.SetGlobalMatrix("_SelectionViewProjection", GL.GetGPUProjectionMatrix(game.WorldCamera.projectionMatrix, false) * game.WorldCamera.worldToCameraMatrix);
            GeometryUtility.CalculateFrustumPlanes(game.WorldCamera, maskFrustum);
            return command;
        }

        // Reuse the mesh/cutout path with the actual animated visual. This
        // mask is GPU-only; it does not replace or read back the player's image.
        internal bool DrawAppearancePlayerCoverage(RenderTexture destination)
        {
            var visual = game?.PlayerActor?.VisualRoot;
            if (visual == null || maskMaterial == null || drawCommands == null)
                return false;
            var active = RenderTexture.active;
            try
            {
                var command = PrepareMask(destination, "Appearance player coverage");
                visual.GetComponentsInChildren(false, actorGeometry);
                foreach (var renderer in actorGeometry)
                    Draw(command, renderer, Vector4.one);
                Graphics.ExecuteCommandBuffer(command);
                return true;
            }
            finally
            {
                RenderTexture.active = active;
            }
        }

        private void Capture()
        {
            nextCapture = Time.unscaledTime + 1f / capturesPerSecond;
            if (!useAsyncReadback)
            {
                ReadWholeMask();
                return;
            }
            int screenWidth = Screen.width, screenHeight = Screen.height, version = generation;
            var targets = frameTargets.ToArray();
            waiting = true;
            request = AsyncGPUReadback.Request(mask, 0, TextureFormat.RGBA32, result =>
            {
                waiting = false;
                if (this == null || version != generation)
                    return;
                if (result.hasError)
                {
                    useAsyncReadback = false;
                    return;
                }
                var data = result.GetData<byte>();
                if (pixels == null || pixels.Length != data.Length)
                    pixels = new byte[data.Length];
                data.CopyTo(pixels);
                PublishMask(targets, screenWidth, screenHeight, SystemInfo.graphicsUVStartsAtTop);
            });
        }

        private void ReadWholeMask()
        {
            if (synchronous == null || synchronous.width != mask.width || synchronous.height != mask.height)
            {
                if (synchronous != null)
                    Destroy(synchronous);
                synchronous = new Texture2D(mask.width, mask.height, TextureFormat.RGBA32, false, true);
            }

            var before = RenderTexture.active;
            RenderTexture.active = mask;
            synchronous.ReadPixels(new Rect(0, 0, mask.width, mask.height), 0, 0, false);
            RenderTexture.active = before;
            var data = synchronous.GetRawTextureData<byte>();
            if (pixels == null || pixels.Length != data.Length)
                pixels = new byte[data.Length];
            data.CopyTo(pixels);
            generation++;
            PublishMask(frameTargets.ToArray(), Screen.width, Screen.height, false);
        }

        private void PublishMask(WorldTargetReference[] targets, int width, int height, bool flip)
        {
            snapshot = targets;
            capturedWidth = width;
            capturedHeight = height;
            flipReadback = flip;
        }

        private bool IsPickVisible(Renderer renderer, bool includeFaded = false) => renderer != null && renderer.enabled && !renderer.forceRenderingOff &&
            renderer.gameObject.activeInHierarchy && (renderer is MeshRenderer || renderer is SkinnedMeshRenderer) &&
            renderer.shadowCastingMode != ShadowCastingMode.ShadowsOnly &&
            renderer.gameObject.layer != VillageWeather.SkyLayer && renderer.gameObject.layer != HoverAssistLayer &&
            (game.WorldCamera.cullingMask & (1 << renderer.gameObject.layer)) != 0 &&
            (includeFaded || visibility == null || visibility.Opacity(renderer) > .2f);

        private void Draw(CommandBuffer command, Renderer renderer, Vector4 idColor, int pass = 0, bool includeFaded = false)
        {
            if (!IsPickVisible(renderer, includeFaded) || !GeometryUtility.TestPlanesAABB(maskFrustum, renderer.bounds))
                return;
            renderer.GetSharedMaterials(materials);
            for (int index = 0; index < materials.Count; index++)
            {
                var material = materials[index];
                if (material == null)
                    continue;
                string property = "_BaseMap";
                foreach (string candidate in SurfaceTextures)
                    if (material.HasProperty(candidate) && material.GetTexture(candidate) != null)
                    {
                        property = candidate;
                        break;
                    }

                Texture texture = material.HasProperty(property) ? material.GetTexture(property) : null;
                float cutoff = SelectionCutoff(material);
                // A fully covered surface can render after opaque geometry to read camera textures.
                if (material.renderQueue >= (int)RenderQueue.Transparent && cutoff == 0f &&
                    material.GetTag("WorkerbornSelectionCoverage", false) != "Opaque")
                {
                    if (idColor == Vector4.zero || texture == null)
                        continue;
                    cutoff = .5f;
                }
                var scale = material.HasProperty(property) ? material.GetTextureScale(property) : Vector2.one;
                var offset = material.HasProperty(property) ? material.GetTextureOffset(property) : Vector2.zero;
                command.SetGlobalTexture("_SelectionBaseMap", texture != null ? texture : Texture2D.whiteTexture);
                command.SetGlobalVector("_SelectionMapST", new Vector4(scale.x, scale.y, offset.x, offset.y));
                command.SetGlobalFloat("_SelectionCutoff", cutoff);
                command.SetGlobalVector("_SelectionId", idColor);
                ApplySelectionWind(command, renderer, material, index);
                command.DrawRenderer(renderer, maskMaterial, index, pass);
            }
        }

        // Match the two vertex offsets of CameraFadeTrees at the same frame
        // time, including the disabled wind on sawn timber.
        private void ApplySelectionWind(CommandBuffer command, Renderer renderer, Material material, int index)
        {
            if (!material.HasProperty(BigWind) || !material.HasProperty(SmallWind) ||
                !material.HasProperty("_Tree_Noise_Texture") || !material.HasProperty("_Leaves_Noise_Texture"))
            {
                command.SetGlobalVector(SelectionWind, Vector4.zero);
                return;
            }
            var overrides = windOverrides ??= new MaterialPropertyBlock();
            overrides.Clear();
            if (renderer.HasPropertyBlock())
            {
                renderer.GetPropertyBlock(overrides, index);
                if (overrides.isEmpty) renderer.GetPropertyBlock(overrides);
            }
            float Amount(int id) => overrides.HasFloat(id) ? overrides.GetFloat(id) : material.GetFloat(id);
            float Phase(string speed, string wave)
            {
                float period = 1f - material.GetFloat(wave);
                return Mathf.Abs(period) < .00001f ? 0f : Time.time * material.GetFloat(speed) / period;
            }
            command.SetGlobalTexture("_SelectionTreeNoise", material.GetTexture("_Tree_Noise_Texture") ?? Texture2D.whiteTexture);
            command.SetGlobalTexture("_SelectionLeafNoise", material.GetTexture("_Leaves_Noise_Texture") ?? Texture2D.whiteTexture);
            command.SetGlobalVector(SelectionWind, new Vector4(Amount(BigWind), Amount(SmallWind),
                Phase("_Big_Wind_Speed", "_Big_Wave"), Phase("_Small_Wind_Speed", "_Small_Wave")));
        }

        private static readonly string[] SurfaceTextures =
        {
            "_BaseMap",
            "_Main_Texture",
            "_MainTex",
            "_Texture_Map"
        };
        public static float SelectionCutoff(Material material)
        {
            if (material == null || !(material.IsKeywordEnabled("_ALPHATEST_ON") ||
                material.HasProperty(BigWind) && material.HasProperty("_Cutoff") ||
                material.HasProperty("_AlphaClip") && material.GetFloat("_AlphaClip") > .5f ||
                material.GetTag("RenderType", false) == "TransparentCutout"))
                return 0;
            // Shader Graph foliage can use a constant threshold without exposing _Cutoff.
            if (material.HasProperty("_Cutoff"))
                return material.GetFloat("_Cutoff");
            if (material.HasProperty("_AlphaClipThreshold"))
                return material.GetFloat("_AlphaClipThreshold");
            return .5f;
        }

        private void ShowCursor(InteractionCursor kind)
        {
            if (CursorKind == kind)
                return;
            CursorKind = kind;
            Vector2 hotspot = Vector2.zero;
            var texture = kind == InteractionCursor.Default ? null : game?.Settings.Cursors?.Find(kind, out hotspot);
            if (SystemInfo.graphicsDeviceType != GraphicsDeviceType.Null)
                Cursor.SetCursor(texture, hotspot, CursorMode.Auto);
        }

        private void OnApplicationFocus(bool focused)
        {
            if (!focused)
                ShowCursor(InteractionCursor.Default);
        }

        private void OnDisable()
        {
            ShowCursor(InteractionCursor.Default);
            RenderPipelineManager.beginCameraRendering -= RenderForWorldCamera;
            generation++;
            currentTarget = pressTarget = rightTarget = default;
            rightGround = null;
            game?.Hud.SetSelectionOutline(null);
            pixels = null;
            if (link != null)
                link.Hide();
        }

        private void OnDestroy()
        {
            TerrainCallbacks.heightmapChanged -= TerrainChanged;
            drawCommands?.Release();
            ReleaseOutlineTextures();
            if (silhouetteMaterial != null) Destroy(silhouetteMaterial);
            if (terrainMask != null)
                Destroy(terrainMask);
            if (waiting)
                request.WaitForCompletion();
            if (mask != null)
            {
                mask.Release();
                Destroy(mask);
            }

            if (synchronous != null)
                Destroy(synchronous);
        }
    }
}
