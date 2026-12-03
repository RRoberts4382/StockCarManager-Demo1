using UnityEngine;

internal sealed class TeamHaulerLibrary : ScriptableObject
{
    [SerializeField] private GameObject[] tractors;
    internal GameObject Tractor(int variant) => tractors[variant];
}
