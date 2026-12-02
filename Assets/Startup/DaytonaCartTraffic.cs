using System;
using System.Collections.Generic;
using UnityEngine;

public sealed partial class TrackPreview
{
    [Serializable]
    private sealed class DaytonaCartRoute
    {
        public string name;
        public Vector3[] points;
        public int cartCount;
    }

    private sealed class DaytonaCartCircuit
    {
        internal readonly Vector3[] Points;
        internal readonly float[] Distances;
        internal readonly Transform[] Carts;
        internal float Station;

        internal DaytonaCartCircuit(Vector3[] points, float[] distances, Transform[] carts)
        {
            Points = points;
            Distances = distances;
            Carts = carts;
        }

        internal Vector3 At(float distance)
        {
            distance = Mathf.Repeat(distance, Distances[^1]);
            int index = Array.BinarySearch(Distances, distance);
            if (index < 0)
                index = ~index - 1;
            index = Mathf.Clamp(index, 0, Points.Length - 1);
            int next = (index + 1) % Points.Length;
            return Vector3.Lerp(Points[index], Points[next],
                Mathf.InverseLerp(Distances[index], Distances[index + 1], distance));
        }
    }

    private List<DaytonaCartCircuit> daytonaCartCircuits;

    private void AddDaytonaCartTraffic(DaytonaCartRoute[] routes, Material[] surfaces, string venue)
    {
        if (routes == null || routes.Length == 0)
            return;

        var model = new IowaRvMesh();
        model.AddGolfCart(Vector3.zero, Quaternion.identity, 0);
        Mesh mesh = model.Build();
        mesh.name = venue + " shared golf cart";
        roadMeshes.Add(mesh);

        daytonaCartCircuits = new List<DaytonaCartCircuit>(routes.Length);
        var root = CreateObject(venue == "Daytona" ? "Daytona road-course golf carts" : venue + " infield golf carts", transform).transform;
        foreach (var route in routes)
        {
            if (route?.points is not { Length: >= 3 } || route.cartCount <= 0)
                continue;
            Vector3[] points = Array.ConvertAll(route.points, customLayout.ToTrackSpace);
            var stations = new float[points.Length + 1];
            for (int i = 0; i < points.Length; i++)
                stations[i + 1] = stations[i] + Vector3.Distance(points[i], points[(i + 1) % points.Length]);
            if (!float.IsFinite(stations[^1]) || stations[^1] < 25f)
                continue;

            var carts = new Transform[Mathf.Min(route.cartCount, 6)];
            for (int i = 0; i < carts.Length; i++)
            {
                GameObject cart = CreateObject($"{route.name} golf cart {i + 1}", root);
                cart.AddComponent<MeshFilter>().sharedMesh = mesh;
                cart.AddComponent<MeshRenderer>().sharedMaterials = surfaces;
                carts[i] = cart.transform;
            }
            daytonaCartCircuits.Add(new DaytonaCartCircuit(points, stations, carts));
        }
        AnimateDaytonaCartTraffic(0f);
    }

    private void AnimateDaytonaCartTraffic(float seconds)
    {
        if (daytonaCartCircuits == null)
            return;
        const float speed = 3.45f;
        foreach (var circuit in daytonaCartCircuits)
        {
            float length = circuit.Distances[^1];
            circuit.Station = Mathf.Repeat(circuit.Station + speed * seconds, length);
            for (int i = 0; i < circuit.Carts.Length; i++)
            {
                float station = circuit.Station + length * (i + .37f) / circuit.Carts.Length;
                Vector3 direction = circuit.At(station + .7f) - circuit.At(station - .7f);
                if (direction.sqrMagnitude > .001f)
                    circuit.Carts[i].SetLocalPositionAndRotation(circuit.At(station),
                        Quaternion.LookRotation(direction, Vector3.up));
            }
        }
    }
}
