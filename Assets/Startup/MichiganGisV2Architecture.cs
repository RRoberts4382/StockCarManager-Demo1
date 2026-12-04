using System.Collections.Generic;
using UnityEngine;
using Part = IowaPitWorkMesh.Part;

public sealed partial class TrackPreview
{
    private void AddMichiganContinuousStand(MichiganDetailSite[] sites, GrandstandAttendance attendance,
        List<(Vector3 Seat, Vector3 Facing, int Seed)> practiceSeats, Material grass)
    {
        const int baseDecks = 3, rows = 16;
        const float tread = .56f, rise = .40f, setback = 3.35f, rearWalkway = 1.7f;
        const float deckRun = rows * tread;
        float start = float.PositiveInfinity, end = float.NegativeInfinity;
        foreach (var site in sites)
        {
            if (site.kind != "standRun")
                continue;
            float low = site.lapRange[0], high = site.lapRange[1];
            if (low > .5f)
            {
                low -= 1f;
                high -= 1f;
            }
            start = Mathf.Min(start, low * lapLength);
            end = Mathf.Max(end, high * lapLength);
        }
        if (!(end > start))
        {
            AddLevelOvalBankShoulder(grass);
            return;
        }

        AddMichiganGrandstandPad(start, end, setback + (baseDecks + 1) * deckRun + rearWalkway, grass);

        var shape = new IowaPitWorkMesh();
        int bays = Mathf.CeilToInt((end - start) / 13f);
        float bay = (end - start) / bays;
        const float halfAisle = .80f;
        for (int section = 0; section < bays; section++)
        {
            float a = start + section * bay;
            float b = start + (section + 1) * bay;
            float middle = (a + b) * .5f;
            float stationFraction = middle / lapLength;
            Part seatColor = section % 2 == 0 ? Part.Primary : Part.Accent;
            // The central stand carries through beneath the press box. A higher tier rises on either wing.
            int decks = stationFraction < -.035f || stationFraction > .117f ? baseDecks + 1 : baseDecks;
            for (int deck = 0; deck < decks; deck++)
            {
                float deckOffset = deck * deckRun;
                float baseHeight = deck * rows * rise;
                for (int row = 0; row < rows; row++)
                {
                    float depth = deckOffset + row * tread;
                    float height = baseHeight + (row + 1) * rise;
                    Surface(a, middle - halfAisle, depth, depth + tread, height, Part.Metal);
                    Surface(middle + halfAisle, b, depth, depth + tread, height, Part.Metal);
                    Surface(middle - halfAisle, middle + halfAisle, depth, depth + .5f * tread,
                        height - .5f * rise, Part.Secondary);
                    Surface(middle - halfAisle, middle + halfAisle, depth + .5f * tread, depth + tread,
                        height, Part.Secondary);
                    Riser(a, middle - halfAisle, depth, height - rise, height, true, Part.DarkMetal);
                    Riser(middle + halfAisle, b, depth, height - rise, height, true, Part.DarkMetal);
                    Riser(middle - halfAisle, middle + halfAisle, depth, height - rise, height - .5f * rise, true, Part.DarkMetal);
                    Riser(middle - halfAisle, middle + halfAisle, depth + .5f * tread,
                        height - .5f * rise, height, true, Part.DarkMetal);
                    Bench(a, middle - halfAisle, depth, height, seatColor);
                    Bench(middle + halfAisle, b, depth, height, seatColor);

                    if ((row is 4 or 12) && (section + deck) % 3 == 0)
                    {
                        var edge = SampleOutsideEdge(Mathf.Repeat(middle, lapLength));
                        practiceSeats.Add((StandPoint(middle + 2f, depth + .30f, height), -edge.Outward,
                            section * 137 + deck * rows + row));
                    }
                }

                float tierRear = deckOffset + deckRun;
                float tierTop = baseHeight + rows * rise;
                if (deck == decks - 1)
                {
                    Surface(a, b, tierRear, tierRear + rearWalkway, tierTop, Part.Secondary);
                    Riser(a, b, tierRear + rearWalkway, tierTop - 1.25f, tierTop, false, Part.DarkMetal);
                }

                if (section % 2 == 0)
                {
                    var edge = SampleOutsideEdge(Mathf.Repeat(a, lapLength));
                    Quaternion rotation = Quaternion.LookRotation(edge.Outward);
                    Vector3 foot = StandPoint(a, tierRear - .20f, 0f);
                    Vector3 head = foot + Vector3.up * (tierTop - .30f);
                    shape.Box((foot + head) * .5f, new Vector3(.44f, head.y - foot.y, .48f),
                        rotation, Part.DarkMetal);
                    shape.Cylinder(head, StandPoint(a, deckOffset, Mathf.Max(0f, baseHeight - .25f)),
                        .11f, .11f, Part.DarkMetal, 4);
                    if (deck > 0 && section + 2 < bays)
                        shape.Cylinder(head, StandPoint(b + bay, tierRear - .20f, tierTop * .33f),
                            .075f, .075f, Part.DarkMetal, 4);
                }
            }

            float rear = decks * deckRun;
            float top = decks * rows * rise;
            Vector3 railA = StandPoint(a, rear + 1.56f, top);
            Vector3 railB = StandPoint(b, rear + 1.56f, top);
            for (int post = 0; post < 4; post++)
            {
                Vector3 foot = Vector3.Lerp(railA, railB, post * .25f);
                shape.Cylinder(foot, foot + Vector3.up * 1.06f, .027f, .027f, Part.DarkMetal, 6);
            }
            shape.Cylinder(railA + Vector3.up * 1.05f, railB + Vector3.up * 1.05f,
                .03f, .03f, Part.DarkMetal, 6);
            shape.Cylinder(railA + Vector3.up * .54f, railB + Vector3.up * .54f,
                .022f, .022f, Part.DarkMetal, 6);
        }

        var steel = IowaFlagStandPalette("Michigan grandstand steel and red and yellow benches", 0f,
            new Color32(171, 57, 58, 255), new Color32(159, 161, 167, 255),
            new Color32(229, 200, 91, 255), new Color32(65, 70, 77, 255),
            new Color32(189, 193, 197, 255), new Color32(83, 90, 98, 255));
        IowaFlagStandMesh("Michigan continuous frontstretch grandstand", grandstandScenery.transform, shape, steel);
        const float centralRear = baseDecks * deckRun;
        float boothStation = .994f * lapLength;
        var boothEdge = SampleOutsideEdge(boothStation);
        AddMichiganPressBox(StandPoint(boothStation, centralRear + 4.7f, 0f), boothEdge.Outward, baseDecks * rows * rise);

        void Bench(float left, float right, float depth, float height, Part finish)
        {
            left += .07f;
            right -= .07f;
            float width = right - left;
            int count = Mathf.Max(0, Mathf.FloorToInt(width / .54f));
            if (count == 0)
                return;
            Surface(left, right, depth + .16f, depth + .43f, height + .41f, finish);
            Surface(left, right, depth + .16f, depth + .43f, height + .35f, finish, false);
            Riser(left, right, depth + .16f, height + .35f, height + .41f, true, finish);
            Riser(left, right, depth + .43f, height + .35f, height + .41f, false, finish);
            float supportDepth = depth + .34f;
            for (int i = 1; i <= 2; i++)
            {
                float station = Mathf.Lerp(left, right, i / 3f);
                Vector3 foot = StandPoint(station, supportDepth, height);
                shape.Cylinder(foot, foot + Vector3.up * .36f, .036f, .036f, Part.DarkMetal, 3);
            }

            var firstEdge = SampleOutsideEdge(Mathf.Repeat(left, lapLength));
            var lastEdge = SampleOutsideEdge(Mathf.Repeat(right, lapLength));
            var strip = new GrandstandMeshBuilder.SeatStrip(new Vector3(-(count - 1) * .27f, height + .41f, 0f),
                count, .54f);
            attendance.Register("Michigan frontstretch", strip,
                StandPoint(left, depth + .30f, 0f), StandPoint(right, depth + .30f, 0f),
                firstEdge.Outward, lastEdge.Outward, width);
        }

        Vector3 StandPoint(float distance, float depth, float height)
        {
            var edge = SampleOutsideEdge(Mathf.Repeat(distance, lapLength));
            Vector3 point = edge.Position + edge.Outward * (setback + depth);
            point.y = MichiganGrandstandPadElevation + height;
            return point;
        }

        void Surface(float a, float b, float near, float far, float y, Part part, bool faceUp = true)
        {
            Vector3 p = StandPoint(a, near, y), q = StandPoint(b, near, y);
            Vector3 r = StandPoint(b, far, y), s = StandPoint(a, far, y);
            if ((Vector3.Cross(q - p, r - p).y > 0f) == faceUp) shape.Face(p, q, r, s, part);
            else shape.Face(s, r, q, p, part);
        }

        void Riser(float a, float b, float depth, float low, float high, bool faceTrack, Part part)
        {
            Vector3 p = StandPoint(a, depth, low), q = StandPoint(b, depth, low);
            Vector3 r = StandPoint(b, depth, high), s = StandPoint(a, depth, high);
            Vector3 trackward = -SampleOutsideEdge(Mathf.Repeat((a + b) * .5f, lapLength)).Outward;
            if ((Vector3.Dot(Vector3.Cross(q - p, r - p), trackward) > 0f) == faceTrack)
                shape.Face(p, q, r, s, part);
            else
                shape.Face(s, r, q, p, part);
        }
    }

    private void AddMichiganPressBox(Vector3 ground, Vector3 outward, float standHeight)
    {
        var root = CreateObject("Michigan press box", grandstandScenery.transform).transform;
        root.SetLocalPositionAndRotation(ground, Quaternion.LookRotation(outward, Vector3.up));
        var mesh = new IowaPitWorkMesh();
        const float halfWidth = 10.8f, back = 3.4f, front = -3.4f, windowOverhang = .93f;
        float floor = standHeight + .26f;
        float split = floor + 2.64f;
        float ceiling = split + 2.58f;

        Box(0f, floor - .38f, -.06f, 2f * halfWidth, .76f, 6.88f, Part.Primary);
        Box(0f, split - .10f, -.30f, 2f * halfWidth, .20f, 7.44f, Part.Primary);
        Box(0f, ceiling + .16f, -.44f, 22.38f, .32f, 8.04f, Part.DarkMetal);
        Box(0f, floor + 2.58f, back - .12f, 2f * halfWidth, 5.16f, .24f, Part.Secondary);

        for (int level = 0; level < 2; level++)
        {
            float low = level == 0 ? floor : split;
            float high = level == 0 ? split : ceiling;
            float lowerFace = level == 0 ? front : front - .45f;
            float upperFace = level == 0 ? front - .45f : front - windowOverhang;
            for (int column = 0; column < 12; column++)
            {
                float a = Mathf.Lerp(-halfWidth, halfWidth, column / 12f);
                float b = Mathf.Lerp(-halfWidth, halfWidth, (column + 1) / 12f);
                mesh.Face(new Vector3(b, low + .10f, lowerFace), new Vector3(a + .06f, low + .10f, lowerFace),
                    new Vector3(a + .06f, high - .09f, upperFace), new Vector3(b, high - .09f, upperFace), Part.Accent);
                mesh.Cylinder(new Vector3(a, low, lowerFace - .02f), new Vector3(a, high, upperFace - .02f),
                    .040f, .040f, Part.Metal, 4);
            }
            for (int side = -1; side <= 1; side += 2)
            {
                float x = side * halfWidth;
                var a = new Vector3(x, low, lowerFace);
                var b = new Vector3(x, low, back);
                var c = new Vector3(x, high, back);
                var d = new Vector3(x, high, upperFace);
                if (side < 0) mesh.Face(a, b, c, d, Part.Primary);
                else mesh.Face(d, c, b, a, Part.Primary);
                Box(x + side * .035f, (low + high) * .5f, -1.8f, .08f, 1.42f, 2.16f, Part.Accent);
            }
        }

        // The stepped service tower, open steel bracing and stair flights sit beside the glazed main booth.
        const float towerX = -13.05f;
        Box(towerX, floor + 2.8f, .55f, 4.42f, 5.60f, 5.24f, Part.Secondary);
        Box(towerX, ceiling + 1.18f, .80f, 4.12f, 2.35f, 4.52f, Part.Light);
        Box(towerX, ceiling + 2.40f, .80f, 4.60f, .18f, 4.95f, Part.Metal);
        Box(towerX, ceiling + .93f, -1.48f, 3.48f, .93f, .08f, Part.Accent);
        for (int column = 0; column < 3; column++)
        {
            float x = -8.8f + column * 8.8f;
            for (int side = -1; side <= 1; side += 2)
            {
                float z = side * 2.87f;
                Box(x, floor * .5f, z, .29f, floor, .34f, Part.DarkMetal);
                if (column == 2)
                    continue;
                for (int level = 0; level < 4; level++)
                {
                    float low = floor * level / 4f;
                    float high = floor * (level + 1) / 4f;
                    mesh.Cylinder(new Vector3(x, low, z), new Vector3(x + 8.8f, high, z),
                        .069f, .069f, Part.DarkMetal, 4);
                    mesh.Cylinder(new Vector3(x + 8.8f, low, z), new Vector3(x, high, z),
                        .069f, .069f, Part.DarkMetal, 4);
                }
            }
        }
        Box(towerX - 2.48f, floor * .5f, 2.96f, .28f, floor, .33f, Part.DarkMetal);
        Box(towerX + 2.32f, floor * .5f, 2.96f, .28f, floor, .33f, Part.DarkMetal);
        for (int flight = 0; flight < 8; flight++)
        {
            const int treads = 16;
            float low = floor * flight / 8f;
            float high = floor * (flight + 1) / 8f;
            float direction = flight % 2 == 0 ? 1f : -1f;
            float depth = 3.37f + flight % 2 * 1.26f;
            for (int step = 0; step < treads; step++)
            {
                float fraction = (step + 1f) / treads;
                Box(towerX + direction * (fraction - .5f) * 4.62f,
                    Mathf.Lerp(low, high, fraction) - .06f, depth, .32f, .12f, 1.19f, Part.Metal);
            }
            Box(towerX + direction * 2.41f, high - .08f, 4.0f, .67f, .16f, 2.50f, Part.Metal);
            Vector3 railTop = new(towerX + direction * 2.22f, high + 1f, depth + .56f);
            Vector3 railBase = new(towerX - direction * 2.22f, low + 1f, depth + .56f);
            mesh.Cylinder(railBase, railTop, .032f, .032f, Part.Metal, 6);
            mesh.Cylinder(railTop - Vector3.up, railTop, .028f, .028f, Part.Metal, 6);
            mesh.Cylinder(railBase - Vector3.up, railBase, .028f, .028f, Part.Metal, 6);
        }
        Box(7.6f, standHeight - .11f, -3.55f, 2.2f, .22f, 2.52f, Part.Metal);

        var finish = IowaFlagStandPalette("Michigan press box glazing and cladding", 0f,
            new Color32(42, 59, 75, 255), new Color32(155, 161, 167, 255),
            new Color32(25, 48, 65, 255), new Color32(64, 71, 79, 255),
            new Color32(131, 144, 153, 255), new Color32(85, 96, 104, 255),
            new Color32(218, 224, 226, 255));
        IowaFlagStandMesh("Michigan glazed press box and stair tower", root, mesh, finish);

        void Box(float x, float y, float z, float width, float height, float depth, Part part)
        {
            mesh.Box(new Vector3(x, y, z), new Vector3(width, height, depth), Quaternion.identity, part);
        }
    }
}
