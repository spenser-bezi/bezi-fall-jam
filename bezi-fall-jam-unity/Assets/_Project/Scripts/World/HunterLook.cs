using UnityEngine;

namespace FallIsLife.World
{
    /// <summary>
    /// Picks which hunter sits in this blind: one of the body variants (male SM_Hunter_Body, female
    /// SM_Hunter_Body_F) is shown at random and the others are hidden. All variants share the yaw pivot and the
    /// shoulder-mounted gun, so aiming works the same for every hunter.
    /// </summary>
    public class HunterLook : MonoBehaviour
    {
        [SerializeField] private GameObject[] bodies = new GameObject[0];

        private void Awake()
        {
            if (bodies.Length == 0)
            {
                return;
            }
            int chosen = Random.Range(0, bodies.Length);
            for (int i = 0; i < bodies.Length; i++)
            {
                if (bodies[i] != null)
                {
                    bodies[i].SetActive(i == chosen);
                }
            }
        }
    }
}
