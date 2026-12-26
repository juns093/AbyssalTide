using UnityEngine;

namespace AbyssalTide
{
    /// <summary>One cave or great dungeon: what it is called and how hard and how big it is.</summary>
    public readonly struct DungeonInfo
    {
        public readonly int Index;
        public readonly string Name;
        public readonly bool IsRaid;
        /// <summary>1 near home up to 5 far out.</summary>
        public readonly int Level;
        public readonly int Rooms;
        public readonly int Seed;

        public DungeonInfo(int index, string name, bool raid, int level, int rooms, int seed)
        {
            Index = index;
            Name = name;
            IsRaid = raid;
            Level = level;
            Rooms = rooms;
            Seed = seed;
        }
    }

    /// <summary>
    /// The thirty caves and five great dungeons of the sea. The world builder numbers the entrances 0 to 29 for caves
    /// and 30 to 34 for the great ones, in island order; their level comes from how far out they lie.
    /// </summary>
    public static class DungeonCatalog
    {
        public const int CaveCount = 30;
        public const int RaidCount = 5;
        public const int Count = CaveCount + RaidCount;

        static readonly string[] CaveNames =
        {
            "소금 동굴", "까마귀 굴", "안개 굴", "산호 동굴", "난파 동굴", "등대 밑 굴", "갈매기 굴", "쌍둥이 굴 하나", "쌍둥이 굴 둘",
            "봉우리 굴", "검은 바위 굴", "서쪽 바위 굴", "벼랑 굴", "물개 굴", "남쪽 암초 굴", "썰물 굴", "잿빛 굴", "송곳니 굴",
            "빈 굴", "메아리 굴", "불씨 굴", "떠돌이 굴", "뼈 굴", "뼈 굴 깊은 곳", "가시 굴", "어스름 굴", "폭풍 굴",
            "이끼 굴", "박쥐 굴", "고래뼈 굴",
        };

        static readonly string[] RaidNames = { "봉우리 지하 성채", "벼랑 해적 요새", "잿빛 무덤", "해골섬 심연", "어둠 숲 대신전" };

        public static DungeonInfo Get(int index)
        {
            index = Mathf.Clamp(index, 0, Count - 1);
            bool raid = index >= CaveCount;
            string name = raid ? RaidNames[index - CaveCount] : CaveNames[index];
            int seed = 9100 + index * 131;
            int level = 1 + Mathf.Clamp(index * 5 / CaveCount, 0, 4);
            if (raid) level = 3 + (index - CaveCount) % 3;
            int rooms = raid ? 10 + (index - CaveCount) : 4 + (seed / 7) % 4;
            return new DungeonInfo(index, name, raid, level, rooms, seed);
        }
    }
}
