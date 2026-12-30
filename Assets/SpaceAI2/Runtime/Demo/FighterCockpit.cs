using UnityEngine;

namespace SpaceAI2.Demo
{
    /// <summary>Defines a seat on the banking model. Only the ship being viewed needs instruments.</summary>
    [DisallowMultipleComponent]
    public sealed class FighterCockpit : MonoBehaviour
    {
        [SerializeField] private Transform eye;
        [SerializeField] private CockpitDisplays interior;
        [SerializeField] private MeshRenderer flightDeck;
        [SerializeField] private MeshRenderer staticDisplays;

        public Transform Eye => eye;
        public CockpitDisplays Interior => interior;
        public MeshRenderer FlightDeck => flightDeck;
        public MeshRenderer StaticDisplays => staticDisplays;
    }
}
