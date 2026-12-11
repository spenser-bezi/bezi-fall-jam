using UnityEngine;

namespace FallIsLife.World
{
    /// <summary>
    /// Picks which hunter sits in this blind: the male body (SM_Hunter_Body) or the female body (SM_Hunter_Body_F) is
    /// shown at random and the other is hidden. Both share the yaw pivot and the shoulder-mounted gun, so aiming works
    /// the same for either. HunterBlind reads <see cref="IsFemale"/> to pick the callout voice.
    /// </summary>
    public class HunterLook : MonoBehaviour
    {
        [SerializeField] private GameObject maleBody;
        [SerializeField] private GameObject femaleBody;
        [Range(0f, 1f)] [SerializeField] private float femaleChance = 0.5f;

        /// <summary>True when this blind's hunter is the female hunter.</summary>
        public bool IsFemale { get; private set; }

        private void Awake()
        {
            IsFemale = femaleBody != null && (maleBody == null || Random.value < femaleChance);
            if (maleBody != null)
            {
                maleBody.SetActive(!IsFemale);
            }
            if (femaleBody != null)
            {
                femaleBody.SetActive(IsFemale);
            }
        }
    }
}
