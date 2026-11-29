namespace ServisMap.Levels
{
    /// <summary>Level'in oyun modu.</summary>
    public enum LevelMode
    {
        /// <summary>Öğrencileri evden okula ya da okuldan eve götür.</summary>
        SchoolService = 0,
        /// <summary>İşçileri/personeli evden işe ya da işten eve götür.</summary>
        StaffService = 1,
        /// <summary>Misafirleri bir etkinliğe götür (her 10. level).</summary>
        Organization = 2,
    }

    /// <summary>Gidiş: evlerden hedefe (okul/iş/etkinlik). Dönüş: hedeften evlere.</summary>
    public enum TripDirection
    {
        Outbound = 0, // Gidiş
        Return = 1,   // Dönüş
    }

    /// <summary>Organizasyon modundaki etkinlik türü. Diğer modlarda None.</summary>
    public enum EventKind
    {
        None = 0,
        Match = 1,      // Maç (stadyum)
        Concert = 2,    // Konser (stadyum / kongre merkezi)
        Wedding = 3,    // Düğün (düğün salonu)
        Congress = 4,   // Kongre (kongre merkezi)
        Fair = 5,       // Fuar (fuar alanı)
    }

    /// <summary>Yol üzerindeki engel türleri. Sıra = açılma sırası.</summary>
    public enum ObstacleType
    {
        Pothole = 0,     // Çukur         (level 1+)
        SpeedBump = 1,   // Tümsek        (level 4+)
        Barricade = 2,   // Barikat       (level 8+)  -> şeridi kapatır
        RumbleStrip = 3, // Kasis         (level 12+)
        RoadWork = 4,    // Yol çalışması (level 18+) -> şerit daralır
        SlipperyRoad = 5 // Kaygan zemin  (level 30+)
    }

    public enum TrafficDensity
    {
        Low = 0,
        Medium = 1,
        High = 2,
        RushHour = 3,
    }

    public enum Weather
    {
        Clear = 0,
        Rain = 1,
        HeavyRain = 2,
    }

    public enum TimeOfDay
    {
        Morning = 0, // Sabah
        Noon = 1,    // Öğle
        Evening = 2, // Akşam / gün batımı
        Night = 3,   // Gece
    }
}
