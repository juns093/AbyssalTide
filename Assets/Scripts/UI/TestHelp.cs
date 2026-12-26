using UnityEngine;
using UnityEngine.InputSystem;

namespace AbyssalTide
{
    /// <summary>Test help while F1 is held: the keys, and the names of greybox objects.</summary>
    public sealed class TestHelp : MonoBehaviour
    {
        const float ReferenceHeight = 1080f;

        [SerializeField] PlayerCharacter player;
        [SerializeField] Camera view;

        WorldLabel[] _labels;
        GUIStyle _text, _centered;

        void Start() => _labels = FindObjectsByType<WorldLabel>(FindObjectsSortMode.None);

        void OnGUI()
        {
            if (Event.current.type != EventType.Repaint || player.Class == null) return;
            if (Keyboard.current == null || !Keyboard.current.f1Key.isPressed) return;

            _text ??= new GUIStyle(GUI.skin.label) { fontSize = 20 };
            _centered ??= new GUIStyle(_text) { alignment = TextAnchor.MiddleCenter };

            float scale = Screen.height / ReferenceHeight;
            GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1f));
            DrawLabels(scale);
            DrawKeys();
        }

        void DrawKeys()
        {
            GUI.Label(new Rect(40f, 24f, 760f, 200f),
                "WASD 이동 · Space 점프 · Shift 대시\n좌클릭 평타 · 우클릭 와이어/속성 · M 지도 · Tab/I 가방 · Esc 멈춤\n"
                + "F 타륜·선실·상자·해먹(잠자고 저장)·동굴 · F 꾹 닻·구멍 수리(판자)\n"
                + "타륜에서 W/S 돛, A/D 키, 옆을 보고 좌클릭 대포 · 대포 앞에서 F 한 문 발사 · 물에서 배 옆 F 오르기(해적선도)\n[테스트] 1 검사 · 2 거너 · F9 치트(레이드 바로 가기)", _text);
            if (player.Skills == null) return;
            float y = 200f;
            foreach (SkillSlotView slot in player.Skills.Slots)
            {
                GUI.Label(new Rect(40f, y, 480f, 30f), $"{slot.Key}  {slot.Name}", _text);
                y += 28f;
            }
        }

        void DrawLabels(float scale)
        {
            foreach (WorldLabel label in _labels)
            {
                if (label == null) continue;
                Vector3 screen = view.WorldToScreenPoint(label.transform.position);
                if (screen.z <= 0f || screen.z > label.VisibleDistance) continue;
                GUI.Label(new Rect(screen.x / scale - 150f, (Screen.height - screen.y) / scale - 16f, 300f, 32f), label.Text, _centered);
            }
        }
    }
}
