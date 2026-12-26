using System.Collections;
using UnityEngine;
using UnityEngine.UI;

namespace AbyssalTide
{
    /// <summary>Sleep: the screen goes black, the player heals and becomes bound to this bed, the game is saved, and a small mark says so.</summary>
    public sealed class SleepCurtain : MonoBehaviour
    {
        const float Darken = 0.8f, Dark = 1.4f, Lighten = 1.2f, MarkStays = 2.2f;

        static SleepCurtain s_instance;

        Image _black, _mark;

        public static bool IsSleeping { get; private set; }

        public static void Sleep(PlayerCharacter player, Transform wake, Ship aboard)
        {
            if (IsSleeping) return;
            if (s_instance == null) s_instance = Create();
            s_instance.StartCoroutine(s_instance.Run(player, wake, aboard));
        }

        static SleepCurtain Create()
        {
            Canvas canvas = UiKit.Screen("Sleep", 520);
            var curtain = canvas.gameObject.AddComponent<SleepCurtain>();
            curtain._black = UiKit.Box("Black", canvas.transform, Color.black, false);
            UiKit.Fill(curtain._black.rectTransform);
            curtain._black.raycastTarget = false;
            curtain._mark = UiKit.Box("Saved", canvas.transform, UiKit.Gold, false);
            curtain._mark.sprite = Resources.Load<Sprite>("UI/Saved");
            curtain._mark.preserveAspect = true;
            curtain._mark.raycastTarget = false;
            UiKit.Place(curtain._mark.rectTransform, new Vector2(1f, 0f), new Vector2(-70f, 70f), new Vector2(56f, 56f));
            curtain._black.enabled = curtain._mark.enabled = false;
            return curtain;
        }

        IEnumerator Run(PlayerCharacter player, Transform wake, Ship aboard)
        {
            IsSleeping = true;
            player.StopActing();
            _black.enabled = true;
            for (float t = 0f; t < Darken; t += Time.unscaledDeltaTime)
            {
                _black.color = new Color(0f, 0f, 0f, t / Darken);
                yield return null;
            }
            _black.color = Color.black;

            player.Health.Restore();
            // Slept through: a day's sleep wakes in the evening, a night's in the morning.
            if (WorldClock.Instance != null) WorldClock.Instance.SleepThrough();
            Quaternion facing = Quaternion.Euler(0f, wake.eulerAngles.y, 0f);
            player.Motor.Teleport(wake.position, facing, aboard);
            player.SetSpawn(wake.position, facing, aboard);
            SaveSystem.Save(player, aboard);
            yield return new WaitForSecondsRealtime(Dark);

            for (float t = 0f; t < Lighten; t += Time.unscaledDeltaTime)
            {
                _black.color = new Color(0f, 0f, 0f, 1f - t / Lighten);
                yield return null;
            }
            _black.enabled = false;
            IsSleeping = false;

            if (_mark.sprite == null) yield break;
            _mark.enabled = true;
            for (float t = 0f; t < MarkStays; t += Time.unscaledDeltaTime)
            {
                float a = Mathf.Min(1f, t / 0.3f) * Mathf.Min(1f, (MarkStays - t) / 0.6f);
                _mark.color = new Color(UiKit.Gold.r, UiKit.Gold.g, UiKit.Gold.b, a);
                yield return null;
            }
            _mark.enabled = false;
        }
    }
}
