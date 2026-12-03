using System;
using System.Collections.Generic;
using UnityEngine;

internal sealed class TrackParkedCarDetail : MonoBehaviour
{
    private const string ResourceRoot = "Startup/CityCars/";
    private const string RecreationalVehicleResourceRoot = "Startup/CGTraderIowa/";
    private const float EnterDistance = 44f;
    private const float ExitDistance = 49f;
    private const float RecreationalVehicleEnterDistance = 90f;
    private const float RecreationalVehicleExitDistance = 105f;
    private const float RefreshInterval = .1f;
    private const int DetailLimit = 14;
    private static readonly int BaseMap = Shader.PropertyToID("_BaseMap");
    // The six source cars present their taillights on the positive-Z end after import.
    private static readonly Quaternion FacingForward = Quaternion.Euler(0f, 180f, 0f);

    internal sealed class Placement
    {
        internal readonly Vector3 Position;
        internal readonly Quaternion Heading;
        internal readonly float HalfLength;
        internal readonly float HalfWidth;
        internal readonly float RoofHeight;
        internal readonly int[] FirstIndex;
        internal readonly int[] EndIndex;

        internal Placement(Vector3 position, Quaternion heading, float halfLength, float halfWidth,
            int[] firstIndex, int[] endIndex, float roofHeight = 0f)
        {
            Position = position;
            Heading = heading;
            HalfLength = halfLength;
            HalfWidth = halfWidth;
            RoofHeight = roofHeight;
            FirstIndex = firstIndex;
            EndIndex = endIndex;
        }
    }

    private sealed class Batch
    {
        internal MeshRenderer Renderer;
        internal Mesh Mesh;
        internal List<int>[] OriginalIndices;
        internal readonly List<Slot> Slots = new();
        internal bool Dirty;
    }

    private sealed class Slot
    {
        internal Batch Batch;
        internal Placement Placement;
        internal Model Model;
        internal Texture2D Paint;
        internal Instance Detail;
        internal float Priority;
        internal bool Wanted;
    }

    private sealed class Model
    {
        internal GameObject Prefab;
        internal Bounds FacingBounds;
    }

    private sealed class Instance
    {
        internal GameObject Root;
        internal Model Model;
        internal Renderer[] Renderers;
        internal (Renderer Renderer, int Slot)[] PaintSlots;
    }

    private readonly List<Model> models = new();
    private readonly List<Batch> batches = new();
    private readonly List<Slot> slots = new();
    private readonly List<Slot> active = new(DetailLimit);
    private readonly List<Slot> candidates = new();
    private readonly List<Instance> idle = new(DetailLimit);
    private readonly List<int> visibleIndices = new();
    private MaterialPropertyBlock paintProperties;
    private Camera view;
    private Texture2D[] paints;
    private System.Random parkedPaint;
    private bool recreationalVehicles;
    private float nextRefresh;

    internal void Initialize(Camera camera, int? paintSeed = null)
    {
        paintProperties = new MaterialPropertyBlock();
        view = camera;
        parkedPaint = paintSeed.HasValue ? new System.Random(paintSeed.Value) : null;
        var prefabs = Resources.LoadAll<GameObject>(ResourceRoot + "Models");
        Array.Sort(prefabs, (a, b) => string.CompareOrdinal(a.name, b.name));
        foreach (var prefab in prefabs)
        {
            if (!prefab.TryGetComponent<LODGroup>(out var group) || group.lodCount != 5)
                continue;

            if (TryMeasure(prefab.transform, group.GetLODs()[0].renderers, FacingForward, out var bounds))
                models.Add(new Model { Prefab = prefab, FacingBounds = bounds });
        }

        paints = Resources.LoadAll<Texture2D>(ResourceRoot + "Paints");
        Array.Sort(paints, (a, b) => string.CompareOrdinal(a.name, b.name));
    }

    internal void InitializeRecreationalVehicles(Camera camera)
    {
        view = camera;
        recreationalVehicles = true;
        foreach (string resource in new[] { "RV_1", "RV_2_Motorhome", "RV_3_Camper_Van" })
        {
            var prefab = Resources.Load<GameObject>(RecreationalVehicleResourceRoot + resource);
            if (prefab == null || !prefab.TryGetComponent<LODGroup>(out var group) || group.lodCount == 0)
                continue;

            if (TryMeasure(prefab.transform, group.GetLODs()[0].renderers, Quaternion.identity, out var bounds))
                models.Add(new Model { Prefab = prefab, FacingBounds = bounds });
        }
    }

    internal void AddBatch(MeshRenderer renderer, Mesh mesh, List<int>[] indices, List<Placement> placements)
    {
        if (view == null || models.Count == 0 || (!recreationalVehicles && paints.Length == 0))
            return;

        var batch = new Batch { Renderer = renderer, Mesh = mesh, OriginalIndices = indices };
        foreach (var placement in placements)
        {
            int index = slots.Count;
            var slot = new Slot
            {
                Batch = batch,
                Placement = placement,
                Model = models[index % models.Count],
                Paint = recreationalVehicles ? null :
                    paints[parkedPaint?.Next(paints.Length) ?? ((index + index / models.Count) % paints.Length)]
            };
            batch.Slots.Add(slot);
            slots.Add(slot);
        }
        batches.Add(batch);
    }

    private void LateUpdate()
    {
        if (view == null || Time.unscaledTime < nextRefresh)
            return;
        nextRefresh = Time.unscaledTime + RefreshInterval;

        candidates.Clear();
        Vector3 viewPosition = view.transform.position;
        float enterDistance = recreationalVehicles ? RecreationalVehicleEnterDistance : EnterDistance;
        float exitDistance = recreationalVehicles ? RecreationalVehicleExitDistance : ExitDistance;
        foreach (var slot in slots)
        {
            slot.Wanted = false;
            Vector3 position = transform.TransformPoint(slot.Placement.Position + Vector3.up * .75f);
            float squareDistance = (position - viewPosition).sqrMagnitude;
            float limit = slot.Detail == null ? enterDistance : exitDistance;
            if (squareDistance > limit * limit)
                continue;

            Vector3 screen = view.WorldToViewportPoint(position);
            if (screen.z <= 0f || screen.x is < -.08f or > 1.08f || screen.y is < -.08f or > 1.08f)
                continue;

            // Prefer keeping an already visible car when an adjacent bay is about as close.
            slot.Priority = squareDistance - (slot.Detail == null ? 0f : 40f);
            candidates.Add(slot);
        }

        candidates.Sort((a, b) => a.Priority.CompareTo(b.Priority));
        int count = Mathf.Min(DetailLimit, candidates.Count);
        for (int i = 0; i < count; i++)
            candidates[i].Wanted = true;

        for (int i = active.Count - 1; i >= 0; i--)
        {
            var slot = active[i];
            if (slot.Wanted)
                continue;
            slot.Detail.Root.SetActive(false);
            idle.Add(slot.Detail);
            slot.Detail = null;
            slot.Batch.Dirty = true;
            active.RemoveAt(i);
        }

        for (int i = 0; i < count; i++)
        {
            var slot = candidates[i];
            if (slot.Detail != null)
                continue;
            slot.Detail = TakeInstance(slot.Model);
            Show(slot);
            slot.Batch.Dirty = true;
            active.Add(slot);
            // Apply one close-car swap per rendered frame so prefab setup and index uploads are spread out.
            break;
        }
        if (active.Count < count)
            nextRefresh = Time.unscaledTime;

        foreach (var batch in batches)
        {
            if (!batch.Dirty)
                continue;
            RebuildOriginalIndices(batch);
            batch.Dirty = false;
        }
    }

    private Instance TakeInstance(Model model)
    {
        int match = idle.FindIndex(instance => instance.Model == model);
        if (match >= 0)
        {
            var instance = idle[match];
            idle.RemoveAt(match);
            return instance;
        }

        if (idle.Count + active.Count >= DetailLimit)
        {
            Destroy(idle[0].Root);
            idle.RemoveAt(0);
        }

        var root = Instantiate(model.Prefab, transform, false);
        root.name = "Close parked " + model.Prefab.name;
        var group = root.GetComponent<LODGroup>();
        group.ForceLOD(0);
        var renderers = group.GetLODs()[0].renderers;
        var slotsToPaint = new List<(Renderer, int)>();
        foreach (var renderer in renderers)
        {
            renderer.gameObject.layer = gameObject.layer;
            var materials = renderer.sharedMaterials;
            for (int slot = 0; slot < materials.Length; slot++)
            {
                var material = materials[slot];
                if (material != null && (material.name.StartsWith("RandomCars_Car_Body_Color", StringComparison.Ordinal) ||
                    material.name.StartsWith("RandomCars_JB_LP_Vehicle_Pack_01_Color", StringComparison.Ordinal)))
                    slotsToPaint.Add((renderer, slot));
            }
        }
        return new Instance { Root = root, Model = model, Renderers = renderers, PaintSlots = slotsToPaint.ToArray() };
    }

    private void Show(Slot slot)
    {
        var model = slot.Model;
        var placement = slot.Placement;
        var bounds = model.FacingBounds;
        var detail = slot.Detail;
        // Bounds are measured after FacingForward, in the parking slot's frame.
        // Fit mirrors and bumpers to the original, reserved vehicle footprint.
        float footprintScale = Mathf.Min(1f, Mathf.Min(2f * placement.HalfWidth / bounds.size.x,
            2f * placement.HalfLength / bounds.size.z));
        Vector3 scale = Vector3.one * footprintScale;
        Vector3 offset = new(bounds.center.x, bounds.min.y, bounds.center.z);
        Quaternion facing = FacingForward;
        if (recreationalVehicles)
        {
            // Keep the lightweight model's roof deck and rear banner anchors through each camera swap.
            scale.y = placement.RoofHeight / bounds.size.y;
            offset.z = bounds.min.z + placement.HalfLength / footprintScale;
            facing = Quaternion.identity;
        }

        detail.Root.transform.localScale = scale;
        detail.Root.transform.SetLocalPositionAndRotation(
            placement.Position - placement.Heading * Vector3.Scale(offset, scale), placement.Heading * facing);

        foreach (var renderer in detail.Renderers)
            renderer.renderingLayerMask = slot.Batch.Renderer.renderingLayerMask;
        if (slot.Paint != null)
        {
            paintProperties.SetTexture(BaseMap, slot.Paint);
            foreach (var (renderer, materialSlot) in detail.PaintSlots)
                renderer.SetPropertyBlock(paintProperties, materialSlot);
        }
        detail.Root.SetActive(true);
    }

    private void RebuildOriginalIndices(Batch batch)
    {
        // All original scenery remains in its pre-existing material batches.
        // Remove only the triangle ranges belonging to cars currently replaced by a close model.
        for (int material = 0; material < batch.OriginalIndices.Length; material++)
        {
            List<int> original = batch.OriginalIndices[material];
            visibleIndices.Clear();
            int cursor = 0;
            foreach (var slot in batch.Slots)
            {
                if (slot.Detail == null)
                    continue;
                for (; cursor < slot.Placement.FirstIndex[material]; cursor++)
                    visibleIndices.Add(original[cursor]);
                cursor = slot.Placement.EndIndex[material];
            }
            for (; cursor < original.Count; cursor++)
                visibleIndices.Add(original[cursor]);
            batch.Mesh.SetTriangles(visibleIndices, material, false);
        }
    }

    private static bool TryMeasure(Transform root, Renderer[] renderers, Quaternion facing, out Bounds bounds)
    {
        bounds = default;
        bool measured = false;
        foreach (var renderer in renderers)
        {
            if (renderer == null)
                continue;
            var intoModel = root.worldToLocalMatrix * renderer.localToWorldMatrix;
            var meshBounds = renderer.localBounds;
            for (int corner = 0; corner < 8; corner++)
            {
                var point = meshBounds.center + Vector3.Scale(meshBounds.extents, new Vector3(
                    (corner & 1) == 0 ? -1f : 1f, (corner & 2) == 0 ? -1f : 1f, (corner & 4) == 0 ? -1f : 1f));
                point = facing * intoModel.MultiplyPoint3x4(point);
                if (!measured)
                    bounds = new Bounds(point, Vector3.zero);
                else
                    bounds.Encapsulate(point);
                measured = true;
            }
        }
        return measured && bounds.size.x > .1f && bounds.size.y > .1f && bounds.size.z > .1f;
    }
}
