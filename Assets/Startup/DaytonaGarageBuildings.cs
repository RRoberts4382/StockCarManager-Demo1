using System;
using UnityEngine;

public sealed partial class TrackPreview
{
    private void AddDaytonaGarageBuildings(IndianapolisTerrainGrid terrain, DaytonaGarageSite[] garages)
    {
        var concreteTexture = BristolPavementTexture(true);
        var materials = new[]
        {
            Finish(new Color32(244, 241, 231, 255), .18f, concreteTexture),
            Finish(new Color32(236, 234, 225, 255), .18f, concreteTexture),
            Finish(new Color32(174, 171, 163, 255), .14f, concreteTexture),
            Finish(new Color32(222, 221, 212, 255), .27f),
            Finish(new Color32(178, 180, 176, 255), .21f),
            Finish(new Color32(86, 91, 93, 255), .31f),
            Finish(new Color32(200, 205, 203, 255), .29f),
            Finish(new Color32(60, 83, 94, 255), .49f),
            Finish(new Color32(176, 178, 170, 255), .18f, concreteTexture),
            Finish(new Color32(244, 202, 49, 255), .22f)
        };
        var font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        Mesh plaque = BuildDaytonaGaragePlaque();
        roadMeshes.Add(plaque);
        float planScale = customLayout.ToTrackSpace(Vector3.right).x - customLayout.ToTrackSpace(Vector3.zero).x;
        for (int i = 0; i < garages.Length; i++)
            AddBuilding(garages[i], i);

        Material Finish(Color color, float smoothness, Texture texture = null)
        {
            var material = MakeMaterial(color);
            material.SetFloat("_Smoothness", smoothness);
            if (texture != null)
                material.SetTexture("_BaseMap", texture);
            return material;
        }

        void AddBuilding(DaytonaGarageSite site, int garageIndex)
        {
            if (site == null || string.IsNullOrWhiteSpace(site.name) || !(site.lengthMetres >= 25f) ||
                !(site.depthMetres >= 5f) || site.doorCount < 1 || site.doorCount > 40 ||
                site.doorFacing.sqrMagnitude < .0001f || Mathf.Abs(site.stairEnd) > 1)
                throw new InvalidOperationException("Daytona GIS has an incomplete garage building.");

            Vector3 face = new Vector3(site.doorFacing.x, 0f, site.doorFacing.y).normalized;
            Quaternion rotation = Quaternion.Euler(0f, site.headingDegrees, 0f);
            if (Vector3.Dot(rotation * Vector3.forward, face) < .999f)
                throw new InvalidOperationException($"Daytona garage {site.name} does not face its hauler row.");
            var origin = customLayout.ToTrackSpace(new Vector3(site.center.x, 0f, site.center.y));
            origin.y = terrain.FinishedSurfaceHeightAt(site.center.x, site.center.y);
            Transform root = CreateObject(site.name, transform).transform;
            root.SetLocalPositionAndRotation(origin, rotation);
            float halfLength = site.lengthMetres * planScale * .5f;
            float halfDepth = site.depthMetres * planScale * .5f;
            float margin = 1.3f * planScale;
            float pitch = (halfLength - margin) * 2f / site.doorCount;
            if (pitch < 3.25f)
                throw new InvalidOperationException($"Daytona garage {site.name} has insufficient room for its roll-up bays.");

            var model = new GarageBuildingMesh();
            float low = 0f;
            float high = 0f;
            for (int row = 0; row < 3; row++)
            for (int col = 0; col <= site.doorCount; col++)
            {
                float ground = Grade(Mathf.Lerp(-halfLength, halfLength, col / (float)site.doorCount),
                    halfDepth * (row - 1));
                low = Mathf.Min(low, ground);
                high = Mathf.Max(high, ground);
            }
            float baseY = low - .24f;
            float deckY = Mathf.Max(4.88f, high + 4.45f);
            float bodyY = deckY - .19f;
            const float core = .32f;
            model.Box(-halfLength, baseY, -halfDepth, halfLength, bodyY, -halfDepth + core, GarageSurface.Concrete);
            model.Box(-halfLength, baseY, -halfDepth + core, -halfLength + core, bodyY, halfDepth, GarageSurface.Concrete);
            model.Box(halfLength - core, baseY, -halfDepth + core, halfLength, bodyY, halfDepth, GarageSurface.AlternateConcrete);
            model.Box(-halfLength, baseY, -halfDepth, halfLength, low + .075f, halfDepth, GarageSurface.Foundation);
            model.Box(-halfLength, bodyY, -halfDepth, halfLength, deckY, halfDepth, GarageSurface.Roof);
            float fascia = deckY - .37f;
            model.Box(-halfLength, fascia, halfDepth - .055f, halfLength, fascia + .08f, halfDepth + .045f,
                GarageSurface.Trim);

            float firstColumn = -halfLength + margin;
            float lastColumn = halfLength - margin;
            Front(-halfLength, baseY, firstColumn, bodyY, -core, 0f, GarageSurface.Concrete);
            Front(lastColumn, baseY, halfLength, bodyY, -core, 0f, GarageSurface.AlternateConcrete);
            for (int bay = 0; bay < site.doorCount; bay++)
            {
                float jambA = firstColumn + bay * pitch;
                float jambB = jambA + pitch;
                float x = (jambA + jambB) * .5f;
                float halfDoor = Mathf.Min(4.25f, pitch - .78f) * .5f;
                float sill = Grade(x, halfDepth) + .025f;
                float header = Mathf.Min(sill + 3.46f, fascia - .79f);
                var concrete = bay % 4 == 1 ? GarageSurface.AlternateConcrete : GarageSurface.Concrete;
                Front(jambA, baseY, x - halfDoor, header, -core, 0f, concrete);
                Front(x + halfDoor, baseY, jambB, header, -core, 0f, concrete);
                Front(jambA, header, jambB, bodyY, -core, 0f, concrete);
                Front(x - halfDoor, baseY, x + halfDoor, sill + .055f, -core, -.12f, GarageSurface.Foundation);
                Front(x - halfDoor, sill, x + halfDoor, header, -.21f, -.16f, GarageSurface.DarkMetal);
                Front(x - halfDoor + .085f, sill, x + halfDoor - .085f, header - .085f,
                    -.16f, -.10f, GarageSurface.Door);
                Front(x - halfDoor, sill, x - halfDoor + .075f, header, -.13f, -.025f, GarageSurface.Trim);
                Front(x + halfDoor - .075f, sill, x + halfDoor, header, -.13f, -.025f, GarageSurface.Trim);
                Front(x - halfDoor, header - .075f, x + halfDoor, header, -.13f, -.025f, GarageSurface.Trim);
                for (float seam = sill + .18f; seam < header - .14f; seam += .18f)
                    Front(x - halfDoor + .09f, seam, x + halfDoor - .09f, seam + .015f,
                        -.10f, -.087f, GarageSurface.DoorRib);
                Front(x - .17f, sill + .24f, x + .17f, sill + .29f, -.085f, -.030f, GarageSurface.DarkMetal);
                float postX = jambA + .10f;
                float postY = Grade(postX, halfDepth);
                Front(postX - .075f, postY - .04f, postX + .075f, postY + .69f,
                    -.01f, .09f, GarageSurface.Bollard);
                AddPlaque(x, Mathf.Lerp(header, fascia, .48f), 2 * bay + garageIndex + 1);
            }

            // A small personnel door on each end reads separately from the team bays.
            PersonnelDoor(-halfLength);
            PersonnelDoor(halfLength);
            float sign = site.stairEnd == 1 ? 1f : -1f;
            float stairEnd = sign * (halfLength - 1.15f);
            float stairTop = stairEnd - sign * 1.75f;
            float stairBottom = stairTop - sign * 7.95f;
            float landingLeft = Mathf.Min(stairEnd, stairTop);
            float landingRight = Mathf.Max(stairEnd, stairTop);
            const float guardInset = .12f;
            float railX = halfLength - guardInset;
            float railZ = halfDepth - guardInset;
            Guard(-railX, railZ, railX, railZ);
            Guard(-railX, -railZ, -railX, railZ);
            Guard(railX, -railZ, railX, railZ);
            Guard(-railX, -railZ, landingLeft, -railZ);
            Guard(landingRight, -railZ, railX, -railZ);

            float outerStairZ = -halfDepth - 2.23f;
            float innerStairZ = -halfDepth - .35f;
            float gradeAtEntry = Grade(stairBottom, (outerStairZ + innerStairZ) * .5f);
            int risers = Mathf.CeilToInt((deckY - gradeAtEntry) / .175f);
            model.Box(landingLeft, deckY - .17f, outerStairZ, landingRight, deckY, -railZ, GarageSurface.DarkMetal);
            Guard(stairEnd, outerStairZ + .06f, stairEnd, -railZ);
            Guard(stairTop, outerStairZ + .06f, stairEnd, outerStairZ + .06f);
            for (int step = 0; step < risers; step++)
            {
                float before = Mathf.Lerp(stairBottom, stairTop, step / (float)risers);
                float after = Mathf.Lerp(stairBottom, stairTop, (step + 1) / (float)risers);
                float y = Mathf.Lerp(gradeAtEntry, deckY, (step + 1) / (float)risers);
                model.Box(Mathf.Min(before, after), y - .19f, outerStairZ, Mathf.Max(before, after), y,
                    innerStairZ, GarageSurface.DarkMetal);
                if (step % 3 == 0)
                {
                    Post(before, outerStairZ + .06f, y - .10f, y + .99f);
                    Post(before, innerStairZ - .06f, y - .10f, y + .99f);
                }
            }
            Post(stairEnd, outerStairZ + .13f, Grade(stairEnd, outerStairZ + .13f) - .11f, deckY);
            Post(stairTop, outerStairZ + .13f, Grade(stairTop, outerStairZ + .13f) - .11f, deckY);
            StairRails(outerStairZ + .06f);
            StairRails(innerStairZ - .06f);

            Mesh geometry = model.Finish(site.name);
            roadMeshes.Add(geometry);
            var building = CreateObject("Garage and roof deck", root);
            building.AddComponent<MeshFilter>().sharedMesh = geometry;
            building.AddComponent<MeshRenderer>().sharedMaterials = materials;

            float Grade(float x, float z)
            {
                Vector3 point = customLayout.ToSourceSpace(origin + rotation * new Vector3(x, 0f, z));
                return terrain.FinishedSurfaceHeightAt(point.x, point.z) - origin.y;
            }

            void Front(float x0, float y0, float x1, float y1, float setback, float offset, GarageSurface surface) =>
                model.Box(x0, y0, halfDepth + setback, x1, y1, halfDepth + offset, surface);

            void PersonnelDoor(float x)
            {
                float grade = Grade(x, 0f);
                float left = x < 0f ? x - .058f : x;
                model.Box(left, grade, -.58f, left + .058f, grade + 2.21f, .58f, GarageSurface.Door);
                float facing = x < 0f ? x - .068f : x + .058f;
                model.Box(facing, grade + 1.49f, -.32f, facing + .011f, grade + 1.96f, .32f, GarageSurface.Glass);
            }

            void AddPlaque(float x, float y, int number)
            {
                var badge = CreateObject($"Garage bay {number:00} plate", root);
                badge.transform.localPosition = new Vector3(x, y, halfDepth + .013f);
                badge.AddComponent<MeshFilter>().sharedMesh = plaque;
                badge.AddComponent<MeshRenderer>().sharedMaterials =
                    new[] { materials[(int)GarageSurface.DarkMetal], materials[(int)GarageSurface.Bollard] };
                if (font == null)
                    return;
                var text = CreateObject("Garage bay number", badge.transform);
                text.transform.SetLocalPositionAndRotation(new Vector3(0f, 0f, .012f), Quaternion.Euler(0f, 180f, 0f));
                var label = text.AddComponent<TextMesh>();
                label.font = font;
                label.anchor = TextAnchor.MiddleCenter;
                label.fontStyle = FontStyle.Bold;
                label.fontSize = 72;
                label.characterSize = 1f;
                label.color = new Color32(32, 32, 30, 255);
                label.text = number.ToString(System.Globalization.CultureInfo.InvariantCulture);
                var renderer = text.GetComponent<MeshRenderer>();
                renderer.sharedMaterial = GetCarDecalMaterial(font);
                Vector3 size = renderer.localBounds.size;
                text.transform.localScale = Vector3.one *
                    Mathf.Min(.40f / Mathf.Max(.01f, size.x), .35f / Mathf.Max(.01f, size.y));
            }

            void Post(float x, float z, float y0, float y1) =>
                model.Box(x - .028f, y0, z - .028f, x + .028f, y1, z + .028f, GarageSurface.Trim);

            void Guard(float x0, float z0, float x1, float z1)
            {
                float span = Mathf.Abs(x1 - x0) + Mathf.Abs(z1 - z0);
                if (span < .025f)
                    return;
                const float halfThickness = .028f;
                model.Box(Mathf.Min(x0, x1) - halfThickness, deckY + 1.05f, Mathf.Min(z0, z1) - halfThickness,
                    Mathf.Max(x0, x1) + halfThickness, deckY + 1.115f, Mathf.Max(z0, z1) + halfThickness,
                    GarageSurface.Trim);
                model.Box(Mathf.Min(x0, x1) - halfThickness, deckY + .12f, Mathf.Min(z0, z1) - halfThickness,
                    Mathf.Max(x0, x1) + halfThickness, deckY + .16f, Mathf.Max(z0, z1) + halfThickness,
                    GarageSurface.Trim);
                int sections = Mathf.CeilToInt(span / .145f);
                for (int post = 0; post <= sections; post++)
                {
                    float t = post / (float)sections;
                    float x = Mathf.Lerp(x0, x1, t), z = Mathf.Lerp(z0, z1, t);
                    float half = post == 0 || post == sections || post % 12 == 0 ? .035f : .016f;
                    model.Box(x - half, deckY, z - half, x + half, deckY + 1.07f, z + half, GarageSurface.Trim);
                }
            }

            void StairRails(float z)
            {
                Beam("Stair side stringer", gradeAtEntry - .11f, deckY - .16f, .16f);
                Beam("Stair handrail", gradeAtEntry + 1.01f, deckY + 1.09f, .065f);
                Beam("Stair midrail", gradeAtEntry + .48f, deckY + .56f, .04f);

                void Beam(string name, float lower, float upper, float thickness)
                {
                    var start = new Vector3(stairBottom, lower, z);
                    var finish = new Vector3(stairTop, upper, z);
                    Vector3 slope = finish - start;
                    var beam = Box(name, root, (start + finish) * .5f,
                        new Vector3(slope.magnitude, thickness, thickness), materials[(int)GarageSurface.Trim]);
                    beam.transform.localRotation = Quaternion.FromToRotation(Vector3.right, slope);
                }
            }
        }
    }

    private static Mesh BuildDaytonaGaragePlaque()
    {
        const int sides = 24;
        var vertices = new Vector3[(sides + 1) * 2];
        var border = new int[sides * 3];
        var face = new int[sides * 3];
        for (int i = 0; i < sides; i++)
        {
            float angle = 2f * Mathf.PI * i / sides;
            var radius = new Vector3(Mathf.Cos(angle), Mathf.Sin(angle), 0f);
            vertices[i + 1] = radius * .327f;
            vertices[i + sides + 2] = radius * .303f + Vector3.forward * .007f;
            border[i * 3 + 1] = i + 1;
            border[i * 3 + 2] = (i + 1) % sides + 1;
            face[i * 3] = sides + 1;
            face[i * 3 + 1] = i + sides + 2;
            face[i * 3 + 2] = (i + 1) % sides + sides + 2;
        }
        vertices[sides + 1] = Vector3.forward * .007f;
        var mesh = new Mesh { name = "Daytona garage bay number plate", vertices = vertices, subMeshCount = 2 };
        mesh.SetTriangles(border, 0);
        mesh.SetTriangles(face, 1);
        mesh.RecalculateNormals();
        return mesh;
    }
}
