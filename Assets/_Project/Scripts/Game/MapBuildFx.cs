using UnityEngine;

namespace BladePath
{
    /// <summary>
    /// Постройки большой карты Леса теней из атласов владельца (ChatGPT, 2026-11-29): каждая — на своём участке земли с мягким
    /// краем, поэтому встаёт на карту без шва.
    ///   UI/MapObjects/houses_ground  — 5×4: 0 трактир, 1 кузница, 2 лавка, 3 травница, 4 святилище, 5 додзё, 6 онсэн, 7 игорный дом,
    ///                                  8 охотники, 9 святилище клана, 10 тайник, 11 лагерь разбойников, 12 лагерь асигару,
    ///                                  13 разорённый лагерь, 14 привал, 15 вышка, 16 обелиск, 17 часовня, 18 алтарь события, 19 сгоревший дом;
    ///   UI/MapObjects/terrain_builds — 4×3, вписанные в местность: 0 хижина на сваях, 1 святилище на уступе, 2 лавка на подпорной
    ///                                  стенке, 3 сторожка у моста, 4 золотой рудник, 5 пещера кристаллов, 6 лесопилка с колесом,
    ///                                  7 хижина на поляне, 8 горный храм, 9 кузница в скале, 10 рисовые террасы, 11 серная яма.
    /// Точка основания у всех ячеек — (0,5; 0,948) ячейки (спрайты выровнены при нарезке).
    /// Живые эффекты по просьбе владельца: у труб — дым, у костров, жаровен, фонарей и свечей — огонь, над горячей водой — пар;
    /// направление — как у дыма, нарисованного на картинке (нарисованный стёрт со спрайтов, живой стоит ровно на его месте).
    /// Окна и фонари вечером и ночью дают тёплый отсвет (DayCycle.LightK).
    /// </summary>
    public static class MapBuildFx
    {
        public const string Houses = "UI/MapObjects/houses_ground", Terrain = "UI/MapObjects/terrain_builds";
        public const float HouseSize = 96f, TerrainSize = 116f;   // ячейка на карте, точки карты (высота карты — 1024 точки)
        const float BaseY = 0.948f;

        enum K { Light, Fire, Smoke, Steam, Sulfur, Crystal }
        struct Fx
        {
            public K k; public float x, y, s, wind;
            public Fx(K k, float x, float y, float s, float wind = 0f) { this.k = k; this.x = x; this.y = y; this.s = s; this.wind = wind; }
        }
        static Fx L(float x, float y, float s = 0.06f) { return new Fx(K.Light, x, y, s); }
        static Fx F(float x, float y, float w) { return new Fx(K.Fire, x, y, w); }

        // точки сняты с картинок по сетке 0,1 (координаты — доли ячейки); s у огня — ширина пламени, у дыма — масштаб струи
        static readonly Fx[][] HouseFx =
        {
            new[] { L(0.89f, 0.55f, 0.07f), L(0.42f, 0.51f), L(0.67f, 0.49f), L(0.36f, 0.70f) },                        // 0 трактир: фонарь, окна
            new[] { F(0.49f, 0.69f, 0.10f), new Fx(K.Smoke, 0.31f, 0.27f, 0.6f, 0.65f) },                               // 1 кузница: горн, дым трубы вправо-вверх
            new[] { L(0.52f, 0.61f), L(0.56f, 0.69f) },                                                                 // 2 лавка
            new[] { L(0.34f, 0.61f) },                                                                                  // 3 травница
            new[] { F(0.36f, 0.70f, 0.035f), F(0.83f, 0.65f, 0.035f), L(0.51f, 0.64f) },                                 // 4 святилище: огонь в каменных фонарях
            new[] { L(0.66f, 0.57f), L(0.56f, 0.57f), L(0.59f, 0.69f) },                                                // 5 додзё
            new[] { new Fx(K.Steam, 0.47f, 0.70f, 0.45f, 0.1f), new Fx(K.Steam, 0.60f, 0.68f, 0.4f, 0.12f) },             // 6 онсэн: пар над купальней
            new[] { L(0.87f, 0.59f, 0.07f), L(0.49f, 0.67f, 0.07f), L(0.59f, 0.46f), L(0.72f, 0.43f) },                  // 7 игорный дом: фонари, окна
            new[] { F(0.46f, 0.83f, 0.10f), new Fx(K.Steam, 0.44f, 0.71f, 0.22f, 0.08f) },                               // 8 охотники: костёр, пар над котлом
            new[] { F(0.36f, 0.68f, 0.035f), F(0.69f, 0.68f, 0.035f), L(0.54f, 0.46f) },                                 // 9 святилище клана: фонари
            new[] { L(0.56f, 0.62f, 0.05f) },                                                                           // 10 тайник: отблеск золота
            new[] { F(0.56f, 0.79f, 0.10f) },                                                                           // 11 лагерь разбойников: костёр
            new Fx[0],                                                                                                  // 12 лагерь асигару
            new[] { new Fx(K.Smoke, 0.36f, 0.52f, 0.55f, 0.62f) },                                                       // 13 разорённый лагерь: тлеет, дым вправо-вверх
            new[] { F(0.76f, 0.69f, 0.13f) },                                                                           // 14 привал: костёр
            new[] { F(0.43f, 0.32f, 0.045f), F(0.54f, 0.32f, 0.045f) },                                                  // 15 вышка: жаровни
            new[] { F(0.53f, 0.73f, 0.03f), F(0.58f, 0.73f, 0.03f), F(0.64f, 0.71f, 0.03f) },                            // 16 обелиск: свечи
            new Fx[0],                                                                                                  // 17 часовня
            new[] { F(0.26f, 0.73f, 0.03f), F(0.32f, 0.72f, 0.03f), F(0.44f, 0.66f, 0.03f), F(0.55f, 0.66f, 0.03f) },     // 18 алтарь: свечи
            new[] { new Fx(K.Smoke, 0.40f, 0.50f, 0.58f, 0.65f), F(0.53f, 0.71f, 0.05f), F(0.62f, 0.70f, 0.045f) },       // 19 сгоревший дом: дым, угли
        };
        static readonly Fx[][] TerrainFx =
        {
            new[] { L(0.57f, 0.46f) },                                                                                  // 0 хижина на сваях
            new[] { F(0.45f, 0.37f, 0.035f), F(0.72f, 0.40f, 0.035f), L(0.61f, 0.34f) },                                 // 1 святилище на уступе: фонари
            new[] { F(0.34f, 0.45f, 0.04f), L(0.61f, 0.46f), L(0.79f, 0.60f) },                                          // 2 лавка на стенке: фонарь, окна
            new[] { L(0.48f, 0.45f) },                                                                                  // 3 сторожка у моста
            new[] { F(0.37f, 0.59f, 0.035f), F(0.62f, 0.53f, 0.035f) },                                                  // 4 рудник: фонари на крепи
            new[] { new Fx(K.Crystal, 0.30f, 0.62f, 0.09f), new Fx(K.Crystal, 0.62f, 0.72f, 0.07f) },                     // 5 пещера кристаллов
            new[] { L(0.63f, 0.45f) },                                                                                  // 6 лесопилка
            new[] { L(0.60f, 0.49f) },                                                                                  // 7 хижина на поляне
            new[] { F(0.40f, 0.68f, 0.035f), F(0.85f, 0.67f, 0.035f), L(0.54f, 0.43f), L(0.65f, 0.58f) },                 // 8 горный храм: фонари, окна
            new[] { F(0.54f, 0.65f, 0.10f) },                                                                           // 9 кузница в скале: горн
            new[] { L(0.35f, 0.22f, 0.04f) },                                                                           // 10 террасы: сторожка
            new[] { new Fx(K.Sulfur, 0.51f, 0.60f, 0.8f, -0.03f), new Fx(K.Sulfur, 0.56f, 0.62f, 0.55f, 0.02f) },          // 11 серная яма: жёлтый дым отвесно
        };

        /// <summary>Рамка ячейки на экране по точке основания (экранные точки) и размеру ячейки.</summary>
        public static Rect CellRect(Vector2 basePt, float size) { return new Rect(basePt.x - size * 0.5f, basePt.y - size * BaseY, size, size); }

        /// <summary>
        /// Постройка: terrain — из атласа вписанных, иначе — из домиков на участке. lightPass=false — сама картинка, дым и пар;
        /// lightPass=true — огонь и свет (после фильтра времени суток: огонь горит всегда, окна — вечером и ночью).
        /// </summary>
        public static void Draw(bool terrain, int cell, Rect r, bool dim, int seed, bool lightPass)
        {
            if (Event.current.type != EventType.Repaint || cell < 0) return;
            Texture2D atlas = UiKit.Tex(terrain ? Terrain : Houses);
            int cols = terrain ? 4 : 5, rows = terrain ? 3 : 4;
            Fx[][] table = terrain ? TerrainFx : HouseFx;
            if (atlas == null || cell >= cols * rows) return;
            float size = r.width;
            Color oc = GUI.color;
            if (!lightPass)
            {
                GUI.color = dim ? new Color(0.68f, 0.66f, 0.64f, 0.92f) : Color.white;
                GUI.DrawTextureWithTexCoords(r, atlas, new Rect((cell % cols) / (float)cols, 1f - (cell / cols + 1) / (float)rows, 1f / cols, 1f / rows));
                GUI.color = oc;
                if (cell < table.Length)
                    for (int i = 0; i < table[cell].Length; i++)
                    {
                        Fx f = table[cell][i];
                        if (f.k == K.Smoke) MapScreen.MapSmoke(r, size, new Vector2(f.x, f.y), false, dim, seed + i * 5, f.s, f.wind, null);
                        else if (f.k == K.Steam) MapScreen.MapSmoke(r, size, new Vector2(f.x, f.y), true, dim, seed + i * 5, f.s, f.wind, null);
                        else if (f.k == K.Sulfur) MapScreen.MapSmoke(r, size, new Vector2(f.x, f.y), false, dim, seed + i * 5, f.s, f.wind, new Color(0.86f, 0.8f, 0.36f));
                    }
                return;
            }
            if (cell >= table.Length) return;
            Texture2D glow = UiKit.Tex("FX/glow_pool");
            for (int i = 0; i < table[cell].Length; i++)
            {
                Fx f = table[cell][i];
                Vector2 c = new Vector2(r.x + f.x * size, r.y + f.y * size);
                if (f.k == K.Fire)
                {
                    if (glow != null) MapScreen.WarmLight(glow, new Vector2(c.x, c.y - f.s * size * 0.5f), f.s * size * 1.4f, seed * 3.1f + i * 1.7f, true, dim);
                    MapScreen.MapFire(r, size, new Vector3(f.x, f.y - 0.035f, f.s), dim, seed + i * 7);
                }
                else if (f.k == K.Light && glow != null) MapScreen.WarmLight(glow, c, f.s * size, seed * 3.1f + i * 1.7f, false, dim);
                else if (f.k == K.Crystal && glow != null)
                {   // кристаллы светятся сами (и днём слабо): холодный пульс
                    float pulse = 0.55f + 0.45f * Mathf.Sin(Time.unscaledTime * 1.6f + seed + i * 2.3f);
                    float g = f.s * size * (1.4f + 0.25f * pulse);
                    GUI.color = new Color(0.55f, 0.85f, 1f, (0.18f + 0.22f * Mathf.Max(DayCycle.LightK, 0.35f)) * pulse * (dim ? 0.5f : 1f));
                    GUI.DrawTexture(new Rect(c.x - g, c.y - g, g * 2f, g * 2f), glow);
                    GUI.color = oc;
                }
            }
        }
    }
}
