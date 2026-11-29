using System.Collections.Generic;
using UnityEngine;

namespace ServisMap.Levels
{
    /// <summary>Tüm levellerin sıralı listesi (Assets/ServisMap/Levels/LevelCatalog.asset).</summary>
    [CreateAssetMenu(menuName = "ServisMap/Level Catalog")]
    public class LevelCatalog : ScriptableObject
    {
        public List<LevelData> levels = new List<LevelData>();

        /// <summary>1 tabanlı level numarasıyla erişim.</summary>
        public LevelData Get(int levelNumber) =>
            levelNumber >= 1 && levelNumber <= levels.Count ? levels[levelNumber - 1] : null;

        public int Count => levels.Count;
    }
}
