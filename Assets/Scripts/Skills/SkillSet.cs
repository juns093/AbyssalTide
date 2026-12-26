using System;
using UnityEngine;

namespace AbyssalTide
{
    [Serializable]
    public struct SkillIcon
    {
        public SkillButton Button;
        public Sprite Icon;
    }

    /// <summary>
    /// Numbers for one class's skills. Each class derives its own set and pairs it with a
    /// <see cref="SkillRunner"/>, so shared character code never mentions a specific class.
    /// </summary>
    public abstract class SkillSet : ScriptableObject
    {
        [SerializeField] SkillIcon[] icons = Array.Empty<SkillIcon>();

        public Sprite IconOf(SkillButton button)
        {
            foreach (SkillIcon entry in icons)
                if (entry.Button == button) return entry.Icon;
            return null;
        }

        public abstract SkillRunner CreateRunner(PlayerCharacter owner);
    }
}
