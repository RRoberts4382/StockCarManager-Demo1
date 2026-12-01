using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

public sealed partial class TrackPreview
{
    private const string IndianapolisBakedResource = "Startup/IndianapolisRacewayParkBaked";

    [Serializable]
    private sealed class IndianapolisBakedLayout
    {
        public IndianapolisBakedMesh[] renderers;
        public IndianapolisBakedFinish[] finishes;
        public IndianapolisBakedBuilding[] buildings;
    }

    [Serializable]
    private sealed class IndianapolisBakedMesh
    {
        public string name, unitySourceName, category;
        public bool castsShadow;
    }

    [Serializable]
    private sealed class IndianapolisBakedFinish
    {
        public string name;
        public string artworkResource;
        public float[] color, emission;
        public float metallic, roughness;
    }

    [Serializable]
    private sealed class IndianapolisBakedBuilding
    {
        public string name;
        public Vector3 footing;
    }

    private bool AddIndianapolisBakedVenue(Material grass)
    {
        var model = Resources.Load<GameObject>(IndianapolisBakedResource);
        var manifest = Resources.Load<TextAsset>(IndianapolisBakedResource + "RenderData");
        var layout = manifest == null ? null : JsonUtility.FromJson<IndianapolisBakedLayout>(manifest.text);
        if (model == null || layout?.renderers == null || layout.finishes == null || layout.buildings == null)
        {
            Debug.LogError("Indianapolis baked venue is missing the FBX or its render and placement data.", this);
            return false;
        }

        var axisMarker = Array.Find(model.GetComponentsInChildren<Transform>(true),
            child => child.name == "Indianapolis import orientation");
        Vector3 axes = axisMarker == null ? Vector3.zero : model.transform.InverseTransformPoint(axisMarker.position);
        // The one-metre source axes may be reflected by the FBX import. The asymmetric marker
        // also verifies that the importer kept the source scale and put elevation on Unity Y.
        if (Mathf.Abs(Mathf.Abs(axes.x) - 1f) > .01f || Mathf.Abs(axes.y - 3f) > .01f ||
            Mathf.Abs(Mathf.Abs(axes.z) - 2f) > .01f)
        {
            Debug.LogError($"Indianapolis baked venue has an invalid FBX orientation marker ({axes}).", this);
            return false;
        }

        var palette = new Dictionary<string, Material>(StringComparer.Ordinal);
        foreach (var finish in layout.finishes)
        {
            if (finish.name == "Grass")
            {
                palette.Add(finish.name, grass);
                continue;
            }

            if (!string.IsNullOrEmpty(finish.artworkResource))
            {
                var texture = Resources.Load<Texture2D>(finish.artworkResource);
                sponsorBillboardShader ??= Resources.Load<Shader>("Startup/ContingencyDecal");
                if (texture == null || sponsorBillboardShader == null)
                {
                    Debug.LogError($"Indianapolis baked venue could not load sponsor artwork {finish.artworkResource} or its shader.", this);
                    return false;
                }

                if (!sponsorBillboardArtMaterials.TryGetValue(texture, out var artwork) || artwork == null)
                {
                    artwork = new Material(sponsorBillboardShader) { name = finish.name, mainTexture = texture };
                    materials.Add(artwork);
                    sponsorBillboardArtMaterials[texture] = artwork;
                }
                palette.Add(finish.name, artwork);
                continue;
            }

            var color = finish.color;
            var paint = MakeMaterial(new Color(color[0], color[1], color[2], color[3]).gamma);
            paint.name = finish.name;
            paint.SetFloat("_Metallic", finish.metallic);
            paint.SetFloat("_Smoothness", 1f - finish.roughness);
            var emission = finish.emission;
            if (emission[0] > 0f || emission[1] > 0f || emission[2] > 0f)
            {
                paint.SetColor("_EmissionColor", new Color(emission[0], emission[1], emission[2], emission[3]));
                paint.EnableKeyword("_EMISSION");
            }
            palette.Add(finish.name, paint);
        }

        var venue = Instantiate(model, transform, false);
        venue.name = "Indianapolis Raceway Park baked venue";
        Vector3 origin = customLayout.ToTrackSpace(Vector3.zero);
        float planScale = customLayout.ToTrackSpace(Vector3.right).x - origin.x;
        venue.transform.localPosition = origin;
        venue.transform.localScale = new Vector3(Mathf.Sign(axes.x) * planScale, 1f, Mathf.Sign(axes.z) * planScale);
        foreach (var child in venue.GetComponentsInChildren<Transform>(true))
            child.gameObject.layer = PreviewLayer;

        var meshes = new Dictionary<string, IndianapolisBakedMesh>(StringComparer.Ordinal);
        foreach (var entry in layout.renderers)
            meshes.Add(entry.name, entry);

        grandstandScenery = CreateObject("IRP Grandstands", venue.transform);
        foreach (var renderer in venue.GetComponentsInChildren<MeshRenderer>(true))
        {
            if (!meshes.TryGetValue(renderer.name, out var mesh))
            {
                Debug.LogError($"Indianapolis baked mesh {renderer.name} is missing its render data.", this);
                continue;
            }
            // The preview already has the same background grass. Keep only the surveyed terrain here.
            if (mesh.unitySourceName == "Grass")
            {
                renderer.gameObject.SetActive(false);
                continue;
            }
            if (mesh.category == "Grandstands")
                renderer.transform.SetParent(grandstandScenery.transform, true);
            if (!mesh.castsShadow)
                renderer.shadowCastingMode = ShadowCastingMode.Off;

            var slots = renderer.sharedMaterials;
            for (int index = 0; index < slots.Length; index++)
            {
                var slot = slots[index];
                if (slot != null && palette.TryGetValue(slot.name, out var finish))
                    slots[index] = finish;
                else
                    Debug.LogError($"Indianapolis baked mesh {renderer.name} has an unmapped finish {slot?.name}.", this);
            }
            renderer.sharedMaterials = slots;
        }

        AddIndianapolisBakedBuildings(layout.buildings);
        return true;
    }

    private void AddIndianapolisBakedBuildings(IndianapolisBakedBuilding[] buildings)
    {
        var asset = Resources.Load<TextAsset>("Startup/IndianapolisRacewayScenery");
        var scenery = asset == null ? null : JsonUtility.FromJson<IndianapolisSceneryLayout>(asset.text);
        if (scenery?.features == null || scenery.modelFinishes == null)
        {
            Debug.LogError("Indianapolis baked venue is missing the building placement controls.", this);
            return;
        }

        var venue = CreateObject("Indianapolis Raceway Park measured scenery", transform).transform;
        var finishes = new Dictionary<string, IndianapolisBuildingFinish>(StringComparer.Ordinal);
        foreach (var finish in scenery.modelFinishes)
            finishes.Add(finish.name, finish);
        var palette = new Dictionary<string, Material>(StringComparer.Ordinal);
        foreach (var building in buildings)
        {
            var feature = Array.Find(scenery.features, item => "IRP " + item.name == building.name);
            if (string.IsNullOrEmpty(feature?.model?.resource))
            {
                Debug.LogError($"Indianapolis baked building {building.name} is missing its model controls.", this);
                continue;
            }
            AddIndianapolisBuildingModel(feature, venue, null, finishes, palette,
                new Vector3(building.footing.x, building.footing.z, building.footing.y));
        }
    }
}
