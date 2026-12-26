using UnityEngine;

namespace AbyssalTide
{
    /// <summary>Sheaths worn at the hip. A hilt shows only while its sword is put away.</summary>
    public sealed class Scabbard : MonoBehaviour
    {
        [SerializeField] GameObject mainHilt;
        [SerializeField] GameObject skillHilt;

        /// <summary>The long sword as it sits put away: exactly where its blade lies in the sheath.</summary>
        public Transform MainHilt => mainHilt.transform;

        /// <param name="drawn">The sword in the hand, so its hilt is not shown here. None shows both.</param>
        public void Show(HeldWeapon drawn)
        {
            mainHilt.SetActive(drawn != HeldWeapon.Main);
            skillHilt.SetActive(drawn != HeldWeapon.Skill);
        }
    }
}
