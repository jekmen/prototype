using UnityEngine;

namespace SpaceAI2.Demo
{
    /// <summary>Defines a seat on the banking model. Only the ship being viewed needs instruments.</summary>
    [DisallowMultipleComponent]
    public sealed class FighterCockpit : MonoBehaviour
    {
        [SerializeField] private Transform eye;
        [SerializeField] private CockpitDisplays interior;

        public Transform Eye => eye;
        public CockpitDisplays Interior => interior;
    }
}
